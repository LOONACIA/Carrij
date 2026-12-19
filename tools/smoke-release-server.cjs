const { spawn } = require('node:child_process');
const assert = require('node:assert/strict');

const [executable, version] = process.argv.slice(2);
if (!executable || !version) throw new Error('Usage: node smoke-release-server.cjs <server> <version>');

const child = spawn(executable, ['--model', 'fake', '--no-auth', '--host', '127.0.0.1', '--port', '0'], {
  stdio: ['ignore', 'pipe', 'pipe'],
});
let stdout = '';
let stderr = '';
child.stdout.setEncoding('utf8').on('data', data => { stdout += data; });
child.stderr.setEncoding('utf8').on('data', data => { stderr += data; });
let spawnError;
child.on('error', error => { spawnError = error; });

async function main() {
  const deadline = Date.now() + 30000;
  let base;
  while (Date.now() < deadline) {
    if (spawnError) throw spawnError;
    if (child.exitCode !== null) throw new Error(`Server exited ${child.exitCode}: ${stderr}`);
    const port = stdout.match(/CARRIJ_LISTENING port=(\d+)/)?.[1];
    if (port) {
      base = `http://127.0.0.1:${port}`;
      const response = await fetch(`${base}/health`, { signal: AbortSignal.timeout(2000) });
      if (!response.ok) throw new Error(`Health returned ${response.status}`);
      const health = await response.json();
      if (health.status === 'ready') {
        assert.equal(health.model, 'fake');
        assert.equal(health.version.split('+')[0], version);
        break;
      }
      if (health.status === 'error') throw new Error(`Server failed to load: ${health.error}`);
    }
    await new Promise(resolve => setTimeout(resolve, 200));
  }
  if (!base || Date.now() >= deadline) throw new Error(`Server not ready: ${stdout}\n${stderr}`);

  const samples = 16000;
  const wav = Buffer.alloc(44 + samples * 2);
  wav.write('RIFF', 0); wav.writeUInt32LE(wav.length - 8, 4); wav.write('WAVEfmt ', 8);
  wav.writeUInt32LE(16, 16); wav.writeUInt16LE(1, 20); wav.writeUInt16LE(1, 22);
  wav.writeUInt32LE(16000, 24); wav.writeUInt32LE(32000, 28); wav.writeUInt16LE(2, 32);
  wav.writeUInt16LE(16, 34); wav.write('data', 36); wav.writeUInt32LE(samples * 2, 40);
  const form = new FormData();
  form.append('file', new Blob([wav], { type: 'audio/wav' }), 'sample.wav');
  form.append('language', 'ko');
  const response = await fetch(`${base}/v1/audio/transcriptions`, {
    method: 'POST', body: form, signal: AbortSignal.timeout(10000),
  });
  if (!response.ok) throw new Error(`Transcription returned ${response.status}: ${await response.text()}`);
  const result = await response.json();
  assert.match(result.text, /1\.0초 \(ko, clean, fake\)/);
  console.log(`Packaged server ${version}: health and transcription passed`);
}

main().catch(error => {
  console.error(error);
  process.exitCode = 1;
}).finally(() => {
  if (child.exitCode === null && child.pid) child.kill();
});
