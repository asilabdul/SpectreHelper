$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc" }

$outDir = Join-Path $root "bin"
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }
$outExe = Join-Path $outDir "SpectreHelper.exe"

$sources = Get-ChildItem -Path (Join-Path $root "src") -Recurse -Filter "*.cs" | Select-Object -ExpandProperty FullName
$manifest = Join-Path $root "app.manifest"
$appConfig = Join-Path $root "app.config"
$appIcon = Join-Path $root "assets\SpectreHelper.ico"

$args = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/out:$outExe",
    "/win32manifest:$manifest"
)
if (Test-Path $appIcon) {
    $args += "/win32icon:$appIcon"
}
$args += @(
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Management.dll",
    "/r:System.ServiceProcess.dll"
) + $sources

Write-Host "Building SpectreHelper.exe ($($sources.Count) source files)..."
& $csc @args
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

if (Test-Path $appConfig) {
    Copy-Item -Path $appConfig -Destination ($outExe + ".config") -Force
}

$info = Get-Item $outExe
Write-Host ("Build succeeded: {0} ({1:N0} bytes)" -f $info.FullName, $info.Length)
