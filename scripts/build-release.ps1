param(
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$version = ([xml](Get-Content (Join-Path $root "Directory.Build.props"))).Project.PropertyGroup.Version
Write-Host "=== Building Denon BT WinVol v$version ===" -ForegroundColor Cyan

$distRoot = Join-Path $root "dist"
$appDir = Join-Path $distRoot "app"
$portableDir = Join-Path $distRoot "portable"
$releaseDir = Join-Path $distRoot "release"

if (Test-Path $distRoot) { Remove-Item $distRoot -Recurse -Force }
New-Item -ItemType Directory -Path $appDir, $portableDir, $releaseDir -Force | Out-Null

Write-Host "`n[1/4] Publishing self-contained app for Installer (win-x64)..." -ForegroundColor Cyan
dotnet publish (Join-Path $root "src\DenonBTWinVol\DenonBTWinVol.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true `
    -o $appDir -nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (app) failed" }
Get-ChildItem $appDir -Filter *.pdb -ErrorAction SilentlyContinue | Remove-Item -Force

Write-Host "`n[2/4] Publishing single-file Portable executable (win-x64)..." -ForegroundColor Cyan
dotnet publish (Join-Path $root "src\DenonBTWinVol\DenonBTWinVol.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $portableDir -nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (portable) failed" }
Get-ChildItem $portableDir -Filter *.pdb -ErrorAction SilentlyContinue | Remove-Item -Force

@"
Denon BT WinVol v$version (Portable Edition)
=============================================
1. Pair your Denon AVR (e.g., AVR-S540BT / S530BT) in Windows Settings -> Bluetooth & devices.
2. Double-click DenonBTWinVol.exe — it runs quietly in your lower-right Windows taskbar tray.
3. Left-click the Obsidian D-Dial tray icon for the Master Volume Knob flyout.
4. Right-click the tray icon to switch audio outputs, open the Full Studio Console, or open Settings.

Source & latest releases: https://github.com/deansouth8/denon-bt-winvol
"@ | Set-Content -Path (Join-Path $portableDir "README-Portable.txt") -Encoding UTF8

$portableZip = Join-Path $releaseDir "DenonBTWinVol-win-Portable.zip"
Compress-Archive -Path (Join-Path $portableDir "*") -DestinationPath $portableZip -CompressionLevel Optimal
Write-Host "  -> Created $portableZip" -ForegroundColor Green

if (-not $SkipInstaller) {
    Write-Host "`n[3/4] Compiling Inno Setup 6 Windows Installer (Program Files)..." -ForegroundColor Cyan
    $isccCandidates = @(
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe",
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    )
    $iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) {
        $cmd = Get-Command iscc -ErrorAction SilentlyContinue
        if ($cmd) { $iscc = $cmd.Source }
    }
    if (-not $iscc) {
        throw "Inno Setup 6 (ISCC.exe) not found. Install via: winget install JRSoftware.InnoSetup"
    }

    & $iscc "/DMyAppVersion=$version" (Join-Path $root "installer\DenonBTWinVol.iss")
    if ($LASTEXITCODE -ne 0) { throw "ISCC.exe failed" }
}

Write-Host "`n[4/4] Generating SHA256SUMS.txt..." -ForegroundColor Cyan
$sumLines = @()
Get-ChildItem $releaseDir -File | Where-Object { $_.Name -ne "SHA256SUMS.txt" } | Sort-Object Name | ForEach-Object {
    $h = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $sumLines += "$h  $($_.Name)"
}
$sumLines | Set-Content -Path (Join-Path $releaseDir "SHA256SUMS.txt") -Encoding UTF8

Write-Host "`n=== Release Artifacts Ready in dist\release ===" -ForegroundColor Green
Get-ChildItem $releaseDir | Select-Object Name, @{N='SizeMB';E={[math]::Round($_.Length/1MB, 2)}} | Format-Table -AutoSize
