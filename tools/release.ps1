<#
Carrij 릴리스 파일을 만든다 (설계 §7.2). 올리지는 않는다.

  pwsh tools/release.ps1                 # 버전은 app/Carrij.WinApp/Carrij.WinApp.csproj의 <Version>
  pwsh tools/release.ps1 -Version 0.2.0  # 앱·서버 csproj의 <Version>도 이 값으로 맞춰 두고 부른다

out/release/dist에 만든다:
  carrij-app-windows-Setup.exe                 Windows 설치 파일 (관리자 권한 없이 %LOCALAPPDATA%\carrij-app에 설치, 시작 메뉴, 제거)
  carrij-app-windows-Portable.zip              설치 없이 풀어 쓰는 묶음
  carrij-app-<버전>-windows-full.nupkg, releases.windows.json, RELEASES-windows   앱이 새 버전을 확인·받는 데 쓴다 (함께 올린다)
  carrij-server-macos-arm64.tar.gz(.sha256), carrij-server-setup.sh   Mac 원격 서버와 한 줄 설치 스크립트

올리기 (GitHub Release, 태그 v<버전>): gh release create v<버전> out/release/dist/* --title "Carrij <버전>" --notes-file <노트>
#>
param([string]$Version)

$ErrorActionPreference = 'Stop'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

function Get-CsprojVersion([string]$path) { ([xml](Get-Content $path -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1 }
$appVersion = Get-CsprojVersion 'app/Carrij.WinApp/Carrij.WinApp.csproj'
$serverVersion = Get-CsprojVersion 'server/Carrij.Server/Carrij.Server.csproj'
if (-not $Version) { $Version = $appVersion }
if ($appVersion -ne $Version -or $serverVersion -ne $Version) {
    throw "버전이 맞지 않습니다: 앱 $appVersion, 서버 $serverVersion, 릴리스 $Version. 두 csproj의 <Version>을 먼저 맞추세요"
}

$out = Join-Path $root 'out/release'
$win = Join-Path $out 'win'
$mac = Join-Path $out 'mac'
$dist = Join-Path $out 'dist'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $win, $mac, $dist | Out-Null

function Invoke-Checked([string]$what, [scriptblock]$block) {
    Write-Host "== $what"
    & $block
    if ($LASTEXITCODE -ne 0) { throw "$what 실패 (종료 코드 $LASTEXITCODE)" }
}

# 1. Windows: 앱과 서버를 따로 publish해서 앱 옆 server\에 둔다 (빌드와 같은 배치, app/BundleServer.targets)
Invoke-Checked '앱 publish (win-x64)' { dotnet publish app/Carrij.WinApp -c Release -r win-x64 --self-contained -p:CarrijSkipServer=true -o $win -nologo -v quiet }
Invoke-Checked '서버 publish (win-x64)' { dotnet publish server/Carrij.Server -c Release -r win-x64 --self-contained -o (Join-Path $win 'server') -nologo -v quiet }

# 2. Mac 서버 (launchd 스크립트 포함, Carrij.Server.csproj)
Invoke-Checked '서버 publish (osx-arm64)' { dotnet publish server/Carrij.Server -c Release -r osx-arm64 --self-contained -o $mac -nologo -v quiet }

# 개발용 파일은 뺀다: 링크용 .lib(ONNX Runtime 패키지가 넣는다, 수십 MB)와 디버그 기호 .pdb
Get-ChildItem $win, $mac -Recurse -File -Include *.lib, *.pdb | Remove-Item

# 3. 라이선스
$ortNotices = Get-ChildItem (Join-Path (dotnet nuget locals global-packages -l).Split(': ', 2)[1].Trim() 'microsoft.ml.onnxruntime') -Directory |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1 | ForEach-Object { Join-Path $_.FullName 'ThirdPartyNotices.txt' }
foreach ($dir in $win, $mac) {
    Copy-Item LICENSE, THIRD-PARTY-NOTICES.md $dir
}
Copy-Item $ortNotices (Join-Path $win 'server/ThirdPartyNotices-onnxruntime.txt')
Copy-Item $ortNotices (Join-Path $mac 'ThirdPartyNotices-onnxruntime.txt')
# 맥 묶음은 서버만 들어 있으니 고지의 경로를 맞춘다
(Get-Content (Join-Path $mac 'THIRD-PARTY-NOTICES.md') -Raw).Replace('`server/ThirdPartyNotices-onnxruntime.txt`', '`ThirdPartyNotices-onnxruntime.txt`') |
    Set-Content (Join-Path $mac 'THIRD-PARTY-NOTICES.md') -NoNewline

# 4. 들어 있어야 할 파일
$required = @{
    $win = 'carrij.exe', 'Velopack.dll', 'Fonts/OFL-CourierPrime.txt', 'Fonts/OFL-MaruBuri.txt', 'Icons/LICENSE-FluentSystemIcons.txt', 'LICENSE', 'THIRD-PARTY-NOTICES.md',
        'server/carrij-server.exe', 'server/onnxruntime.dll', 'server/ThirdPartyNotices-onnxruntime.txt'
    $mac = 'carrij-server', 'libonnxruntime.dylib', 'install.sh', 'messages.sh', 'pair.sh', 'run-server.sh', 'uninstall.sh', 'LICENSE',
        'THIRD-PARTY-NOTICES.md', 'ThirdPartyNotices-onnxruntime.txt'
}
foreach ($dir in $required.Keys) {
    $missing = $required[$dir] | Where-Object { -not (Test-Path (Join-Path $dir $_)) }
    if ($missing) { throw "빠진 파일 ($dir): $($missing -join ', ')" }
}
foreach ($bad in 'build.sh', 'setup.sh') {
    if (Test-Path (Join-Path $mac $bad)) { throw "Mac 묶음에 $bad가 들어가면 안 됩니다" }
}
$serverReported = & (Join-Path $win 'server/carrij-server.exe') --version
if ($serverReported -notmatch [regex]::Escape($Version)) { throw "서버 --version이 $Version이 아닙니다: $serverReported" }

# 5. Windows 설치 파일 (Velopack). 시작 메뉴에만 바로 가기 (트레이 앱이라 바탕 화면은 두지 않는다).
#    packId가 설치 폴더 이름이고 제거하면 그 폴더를 통째로 지운다: 설정·모델이 있는 %LOCALAPPDATA%\carrij와 겹치지 않게 carrij-app.
#    한번 배포하면 바꾸지 않는다 (바꾸면 업데이트가 끊긴다)
#    채널은 기본값 win이 아닌 windows: 옛 이름 voxt 0.2.0이 보는 releases.win.json과 겹치지 않게 (옛 앱이 Carrij를 자기 업데이트로 받지 않음)
Invoke-Checked 'Windows 설치 파일 (vpk pack)' {
    dotnet tool restore | Out-Null
    dotnet vpk pack --packId carrij-app --packVersion $Version --packDir $win --mainExe carrij.exe --packTitle Carrij --packAuthors LOONACIA --channel windows `
        --icon app/Carrij.WinApp/carrij.ico --shortcuts StartMenuRoot --outputDir $dist --yes
}

# 6. Mac 묶음과 한 줄 설치 스크립트. 실행 파일에 실행 권한(755)을 붙여 묶는다 (Windows의 tar로는 권한을 정할 수 없다)
$tarName = 'carrij-server-macos-arm64.tar.gz'
Write-Host '== Mac 묶음 (tar.gz)'
$executables = 'carrij-server', 'createdump'
$tarFile = [IO.File]::Create((Join-Path $dist $tarName))
$gzip = [IO.Compression.GZipStream]::new($tarFile, [IO.Compression.CompressionLevel]::Optimal)
$tar = [Formats.Tar.TarWriter]::new($gzip, [Formats.Tar.TarEntryFormat]::Pax, $false)
try {
    foreach ($file in Get-ChildItem $mac -Recurse -File) {
        $name = [IO.Path]::GetRelativePath($mac, $file.FullName).Replace('\', '/')
        $entry = [Formats.Tar.PaxTarEntry]::new([Formats.Tar.TarEntryType]::RegularFile, $name)
        $exec = $executables -contains $name -or $name.EndsWith('.sh')
        $entry.Mode = [IO.UnixFileMode]$(if ($exec) { 0x1ED } else { 0x1A4 }) # 755 | 644
        $entry.ModificationTime = $file.LastWriteTimeUtc
        $stream = $file.OpenRead()
        try {
            $entry.DataStream = $stream
            $tar.WriteEntry($entry)
        }
        finally { $stream.Dispose() }
    }
}
finally { $tar.Dispose(); $gzip.Dispose(); $tarFile.Dispose() }
$hash = (Get-FileHash (Join-Path $dist $tarName) -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $dist "$tarName.sha256"), "$hash  $tarName`n")
# 줄 끝은 LF로 (sh가 CR을 명령의 일부로 읽는다)
$setup = (Get-Content server/deploy/macos/setup.sh -Raw).Replace("`r`n", "`n")
[IO.File]::WriteAllText((Join-Path $dist 'carrij-server-setup.sh'), $setup)

Write-Host ''
Write-Host "Carrij $Version 릴리스 파일: $dist"
Get-ChildItem $dist | ForEach-Object { '  {0,-45} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) } | Write-Host
