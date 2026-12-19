![Carrij](docs/images/banner.png)

# Carrij

**English** · [한국어](README.ko.md)

Carrij is a dictation app for Windows: hold a shortcut, speak, and it pastes the transcript into the window you were typing in.
It was built for speaking prompts to AI agents (Claude Code and the like), but it works anywhere you type: chat, email, documents, search boxes.

- Transcription uses [Cohere Transcribe 2](https://huggingface.co/CohereLabs/cohere-transcribe-2.0). You can mix Korean and English in one sentence
- Speech recognition runs on this PC or another computer on your home network. Recordings are never sent to an internet service

## Supported systems

| Role | Windows | macOS |
|---|---|---|
| **Carrij app** (the PC where you press the shortcut and speak) | Windows 10/11, 64-bit | Not released yet (waiting on code signing) |
| **Remote server** (a computer that transcribes for other PCs) | Windows 10/11, 64-bit, using "Share on this network" in the Carrij app | macOS 14 or later on Apple Silicon, installed with one Terminal command |

- Transcription runs either on the Windows PC with the Carrij app (This PC) or on a remote server on the same network
- Transcription runs on the GPU when there is one (Vulkan on Windows, Metal on a Mac). On Windows the GPU driver needs Vulkan support; without a usable GPU, Carrij transcribes on the CPU
- Intel Macs and Linux are not supported

## Install

Download `carrij-app-windows-Setup.exe` from [GitHub Releases](https://github.com/LOONACIA/Carrij/releases/latest) and run it.

- No administrator rights or .NET install needed
- The installer isn't signed, so Windows shows a "Windows protected your PC" screen the first time. Select **More info → Run anyway**
- When a new version is out, Carrij lets you know. It only updates when you select **Update** in Settings
- To uninstall: Windows Settings → Apps → Installed apps → Carrij. Your settings and models (`%LOCALAPPDATA%\carrij`) stay behind; delete them yourself if you don't need them
- To run without installing, unzip `carrij-app-windows-Portable.zip` and run `carrij.exe`

On first launch, Settings asks **Where should Carrij transcribe?** Nothing is downloaded until you choose.
- **On this PC**: transcribes on the GPU if there is one, otherwise on the CPU. Pick a model to download: `2.0` (2B, about 1.7 GB for GPU or 2.3 GB for CPU, most accurate) or `nano` (450M, light and fast). Hover over the tray icon to see progress; once it says "Ready", you're set
- **Connect to a Carrij server**: connect to a Carrij server on your network, or install a new one (see "Remote mode" below). No model is downloaded to this PC

## Remote mode

Run the speech recognition server on another computer and let the Carrij apps on several PCs share it. Even a laptop without a GPU can use the large model (2.0). The server can be a Mac or a Windows PC.

|  | Mac server | Windows server |
|---|---|---|
| Install | One Terminal command (registers a service) | Install the Carrij app on that PC and turn on "Share on this network" |
| Transcribes on | GPU (Metal) | GPU (Vulkan), or CPU without one |
| Available | While the user who installed it is logged in to the Mac (a locked screen is fine; restarted if it crashes) | Only while the Carrij app is running on that PC |
| Pairing a PC | Automatic (the install command carries a one-time pairing value), or a command in the server's Terminal | Six-digit code shown in the server PC's Settings |
| Server updates | **Update server** in the PC's Settings | Update the Carrij app on the server PC |

Either way, once the tray on your PC shows "Ready (<model>, <device>, <server name>)", you're connected. Carrij remembers the connection, so switching to "This PC" and back doesn't require pairing again.

### A Mac as the server

1. In Carrij Settings on your PC, set **Speech recognition server** to "Remote server", then select **Copy command** under "Install on a Mac"
2. Paste it into Terminal on the Mac (or over SSH). It installs the server and registers it as a service. When it finishes, your PC finds the server and connects on its own. The command works only once and expires after 30 minutes
   - For a server that's already installed, select **Find**, then **Connect**, and paste the short command shown into the Mac's Terminal
   - Details: [`server/deploy/macos/README.md`](server/deploy/macos/README.md). To run the server from the command line yourself: [`server/README.md`](server/README.md)
3. Updates: when the server is older than Carrij on your PC, a notice appears at the top of Settings. Select **Update server** and the server downloads the new version and restarts. Settings, paired PCs, and models are kept. If the server was started by hand rather than installed as a service, the button becomes **Copy command**; paste the copied command into the Mac's Terminal

### A Windows PC as the server

1. Install Carrij on the PC you want to use as the server and turn on **Share on this network** in Settings. Windows asks for administrator approval once to add a firewall rule
2. On another PC, go to "Remote server" → **Find**, choose that PC, and enter the six-digit code shown under **Pair PC** on the server PC
3. The server runs inside the Carrij app on that PC, so closing the app stops the server. A Windows computer that only serves other PCs works the same way: install Carrij and share (the shortcut and tray icon run there too)
4. If Windows treats the current network as "Public", other PCs can't reach it (Settings shows a warning). Change it to "Private network" in Windows Settings → Network & internet
5. Updates: when another PC asks for an update, the server PC gets a notification. Updating Carrij on the server PC updates the server too

### Notes

- The server talks plain HTTP: recordings, transcripts, and each PC's access token travel unencrypted. Use it only on a private network you trust
- In remote mode, changing the model applies to every PC that uses that server

## Usage

| Action | Result |
|---|---|
| Hold the shortcut, speak, release | Transcribes and pastes |
| Tap the shortcut → speak → tap again | Hands-free dictation (up to 5 minutes) |
| Esc while recording | Cancels (Esc isn't passed to the app you're typing in) |
| Press another key while holding the shortcut | Cancels the recording; that key combination (a Windows shortcut, say) works as usual |

The default shortcut is Ctrl+Win. Change it in Settings by pressing the combination you want (for example Alt+Caps Lock, or F13–F24).

- Carrij never presses Enter. Check the pasted text and send it yourself
- Carrij can't paste into windows running as administrator, so it puts the text on the clipboard instead. Press Ctrl+V to paste
- Your clipboard is restored after pasting, and transcripts don't show up in the Win+V history

### Tray and Settings

- Recording, transcribing, and errors appear in a small window at the bottom of the screen (the overlay). It never takes focus
- Hover over the tray icon to see the current status. Click it for the Settings and Quit menu; double-click to open Settings
- In Settings you can change the shortcut, microphone, model, language, dictation mode, start with Windows, and more. Changes apply right away
- Carrij shows its screens in Korean if your Windows display language is Korean, and in English otherwise. Change it under Advanced → Display language (applies after Carrij restarts)
- Settings are saved to `%LOCALAPPDATA%\carrij\settings.json`. For values not in Settings (server folder, timeouts, and so on), open this file from Advanced, edit it, and restart Carrij
- Logs are written to `%LOCALAPPDATA%\carrij\logs\`. Transcripts are never logged. Log messages are in Korean

## Development

For building, testing, making release files, and the folder layout, see [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) (in Korean).

## License

Carrij is licensed under the MIT License ([LICENSE](LICENSE)). Licenses for the bundled components and fonts are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The speech recognition model (Cohere Transcribe 2.0) isn't included in the release files. Carrij downloads it from Hugging Face on first run, and it is licensed under the Apache License 2.0.

## Fonts

These fonts ship with the app unmodified. Full license texts are in `app/Carrij.Ui/Fonts/OFL-*.txt`.

| Font | Copyright | License |
|---|---|---|
| MaruBuri Regular | © NAVER Corp., NAVER Cultural Foundation ([hangeul.naver.com/font](https://hangeul.naver.com/font)) | SIL Open Font License 1.1 |
| Courier Prime Regular, Bold | © 2015 The Courier Prime Project Authors ([github.com/quoteunquoteapps/CourierPrime](https://github.com/quoteunquoteapps/CourierPrime)) | SIL Open Font License 1.1 |
