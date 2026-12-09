$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (!(Test-Path $csc)) {
    throw 'Cannot find the .NET Framework 4.x C# compiler (csc.exe). Windows 10 or later is required.'
}

$app = Join-Path $root 'dist\ClipboardWin.exe'
if (!(Test-Path $app)) {
    throw "Cannot find $app. Build the app first with build.ps1."
}

$out = Join-Path $root 'dist\Setup-ClipboardWin.exe'
$icon = Join-Path $root 'assets\app.ico'
$manifest = Join-Path $root 'app.manifest'
$source = Join-Path $root 'installer\Setup.cs'

$args = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/codepage:65001',
    "/out:$out",
    "/win32manifest:$manifest",
    "/win32icon:$icon",
    "/resource:$app,ClipboardWin.exe",
    '/r:System.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Drawing.dll',
    $source
)

Write-Host 'Compiling installer...'
& $csc $args
if ($LASTEXITCODE -ne 0) {
    throw "Installer build failed with exit code $LASTEXITCODE"
}

Write-Host "Built: $out"
