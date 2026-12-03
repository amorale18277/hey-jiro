$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$frameworkDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpfDir = Join-Path $frameworkDir "WPF"
$winMetaDir = "C:\Windows\System32\WinMetadata"

if (-not (Test-Path $csc)) {
    throw "No se encontró el compilador C# de .NET Framework en: $csc"
}

$source = Join-Path $scriptDir "HeyJiro.cs"
$outTray = Join-Path $scriptDir "HeyJiro.exe"
$outCli = Join-Path $scriptDir "HeyJiroCLI.exe"

$commonArgs = @(
    "/nologo",
    "/optimize+",
    "/platform:x64",
    "/codepage:65001",
    "/r:$frameworkDir\System.Windows.Forms.dll",
    "/r:$frameworkDir\System.Drawing.dll",
    "/r:$frameworkDir\System.Web.Extensions.dll",
    "/r:$frameworkDir\System.Runtime.WindowsRuntime.dll",
    "/r:$frameworkDir\System.Runtime.InteropServices.WindowsRuntime.dll",
    "/r:$frameworkDir\System.Runtime.dll",
    "/r:$frameworkDir\System.Threading.Tasks.dll",
    "/r:$wpfDir\UIAutomationClient.dll",
    "/r:$wpfDir\UIAutomationTypes.dll",
    "/r:$winMetaDir\Windows.Foundation.winmd",
    "/r:$winMetaDir\Windows.Globalization.winmd",
    "/r:$winMetaDir\Windows.Media.winmd",
    $source
)

Write-Host "Compilando HeyJiro.exe (modo bandeja del sistema)..." -ForegroundColor Cyan
& $csc "/target:winexe" "/out:$outTray" @commonArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Compilando HeyJiroCLI.exe (modo consola y diagnóstico)..." -ForegroundColor Cyan
& $csc "/target:exe" "/out:$outCli" @commonArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Compilación completada correctamente:" -ForegroundColor Green
Write-Host "  - $outTray"
Write-Host "  - $outCli"
