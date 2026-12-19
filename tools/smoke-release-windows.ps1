param([Parameter(Mandatory)][string]$Version)

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'Run this installer smoke test only on a GitHub-hosted Windows runner.'
}

$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$dist = Join-Path $root 'out/release/dist'
$packageName = "carrij-app-$Version-windows-full.nupkg"
$package = Join-Path $dist $packageName
$manifest = Get-Content (Join-Path $dist 'releases.windows.json') -Raw | ConvertFrom-Json
$asset = @($manifest.Assets | Where-Object { $_.FileName -eq $packageName -and $_.Version -eq $Version -and $_.Type -eq 'Full' })
if ($asset.Count -ne 1 -or $asset[0].PackageId -ne 'carrij-app' -or
    $asset[0].Size -ne (Get-Item $package).Length -or
    $asset[0].SHA256 -ne (Get-FileHash $package -Algorithm SHA256).Hash) {
    throw 'Update manifest does not match the release package.'
}

$temp = Join-Path $env:RUNNER_TEMP ("carrij-smoke-" + [guid]::NewGuid())
$installed = Join-Path $temp 'installed'
$oldDist = Join-Path $temp 'old-dist'
New-Item -ItemType Directory $temp, $oldDist | Out-Null
$update = Join-Path $installed 'Update.exe'

function Invoke-Installer([string]$exe, [string[]]$arguments) {
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "$exe failed with exit code $($process.ExitCode)" }
}

function Assert-InstalledVersion([string]$expected) {
    $xml = [xml](Get-Content (Join-Path $installed 'current/sq.version') -Raw)
    if ($xml.package.metadata.version -ne $expected) {
        throw "Installed package version is not $expected."
    }
    if (-not (Test-Path (Join-Path $installed 'current/carrij.exe'))) { throw 'Installed app is missing.' }
}

try {
    Invoke-Installer (Join-Path $dist 'carrij-app-windows-Setup.exe') @('--silent', '--installto', "`"$installed`"")
    Assert-InstalledVersion $Version
    & node tools/smoke-release-server.cjs (Join-Path $installed 'current/server/carrij-server.exe') $Version
    if ($LASTEXITCODE -ne 0) { throw 'Installed server smoke test failed.' }
    Invoke-Installer $update @('--silent', 'uninstall')

    $installed = Join-Path $temp 'updated'
    $update = Join-Path $installed 'Update.exe'
    & dotnet vpk pack --packId carrij-app --packVersion 0.0.0 --packDir (Join-Path $root 'out/release/win') `
        --mainExe carrij.exe --packTitle Carrij --packAuthors LOONACIA --channel windows `
        --icon app/Carrij.WinApp/carrij.ico --shortcuts StartMenuRoot --outputDir $oldDist --yes
    if ($LASTEXITCODE -ne 0) { throw 'Could not build the old-version update fixture.' }
    Invoke-Installer (Join-Path $oldDist 'carrij-app-windows-Setup.exe') @('--silent', '--installto', "`"$installed`"")
    Assert-InstalledVersion '0.0.0'
    Invoke-Installer $update @('--silent', 'apply', '--norestart', '--package', "`"$package`"")
    Assert-InstalledVersion $Version
    & node tools/smoke-release-server.cjs (Join-Path $installed 'current/server/carrij-server.exe') $Version
    if ($LASTEXITCODE -ne 0) { throw 'Updated server smoke test failed.' }
}
finally {
    if (Test-Path $update) { Invoke-Installer $update @('--silent', 'uninstall') }
}
