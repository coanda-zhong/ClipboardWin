$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist'

powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw "build.ps1 failed with exit code $LASTEXITCODE" }
powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build-installer.ps1')
if ($LASTEXITCODE -ne 0) { throw "build-installer.ps1 failed with exit code $LASTEXITCODE" }

$stage = Join-Path $dist 'portable'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Path $stage | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stage 'assets') | Out-Null

Copy-Item (Join-Path $dist 'ClipboardWin.exe') (Join-Path $stage 'ClipboardWin.exe') -Force
Copy-Item (Join-Path $root 'README.md') (Join-Path $stage 'README.md') -Force
Copy-Item (Join-Path $root 'assets\preview.png') (Join-Path $stage 'assets\preview.png') -Force

$noteName = ([string][char]0x4F7F) + ([char]0x7528) + ([char]0x8BF4) + ([char]0x660E) + '.txt'
$note = Join-Path $root $noteName
if (Test-Path -LiteralPath $note) {
    Copy-Item -LiteralPath $note -Destination (Join-Path $stage $noteName) -Force
}

$zip = Join-Path $dist 'ClipboardWin-portable.zip'
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
Remove-Item -Recurse -Force $stage

Write-Host "Packaged: $zip"
Write-Host "Installer: $(Join-Path $dist 'Setup-ClipboardWin.exe')"
