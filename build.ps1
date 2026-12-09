$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root 'src'
$distDir = Join-Path $root 'dist'
$assetsDir = Join-Path $root 'assets'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpfDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
if (!(Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    $wpfDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\WPF'
}
if (!(Test-Path $csc)) {
    throw 'Cannot find the .NET Framework 4.x C# compiler (csc.exe). Windows 10 or later is required.'
}

$systemXaml = Get-ChildItem (Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Xaml') -Recurse -Filter 'System.Xaml.dll' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($null -eq $systemXaml) {
    throw 'Cannot find System.Xaml.dll (WPF runtime).'
}

if (!(Test-Path $distDir)) { New-Item -ItemType Directory -Path $distDir | Out-Null }

$refs = @(
    (Join-Path $wpfDir 'PresentationFramework.dll'),
    (Join-Path $wpfDir 'PresentationCore.dll'),
    (Join-Path $wpfDir 'WindowsBase.dll'),
    $systemXaml.FullName
)

$sources = Get-ChildItem $srcDir -Filter '*.cs' | ForEach-Object { $_.FullName }
$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/codepage:65001',
    '/warn:4',
    "/out:$distDir\ClipboardWin.exe",
    "/win32manifest:$root\app.manifest",
    "/win32icon:$assetsDir\app.ico"
)
foreach ($r in $refs) { $cscArgs += "/r:$r" }
$cscArgs += $sources

Write-Host "Compiling $($sources.Count) source files..."
& $csc $cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

Copy-Item -Path (Join-Path $root 'README.md') -Destination $distDir -Force -ErrorAction SilentlyContinue
Write-Host "Built: $distDir\ClipboardWin.exe"

