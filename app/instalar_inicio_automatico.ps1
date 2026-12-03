param(
    [switch]$Desinstalar
)

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$exePath = Join-Path $scriptDir "HeyJiro.exe"
$startupDir = [Environment]::GetFolderPath("Startup")
if ([string]::IsNullOrWhiteSpace($startupDir)) {
    $startupDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Startup"
}
$shortcutPath = Join-Path $startupDir "HeyJiro.lnk"

if ($Desinstalar) {
    if (Test-Path $shortcutPath) {
        Remove-Item $shortcutPath -Force
        Write-Host "Inicio automático desactivado (se eliminó $shortcutPath)." -ForegroundColor Yellow
    } else {
        Write-Host "El inicio automático no estaba instalado." -ForegroundColor Gray
    }
    exit 0
}

if (-not (Test-Path $exePath)) {
    Write-Host "HeyJiro.exe no encontrado. Compilando primero..." -ForegroundColor Cyan
    & (Join-Path $scriptDir "compilar.ps1")
}

$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $scriptDir
$shortcut.Description = "Escucha 'Hey Jiro' en segundo plano para activar el modo voz de Antigravity"
$shortcut.Save()

Write-Host "Inicio automático instalado correctamente en:" -ForegroundColor Green
Write-Host "  $shortcutPath"
Write-Host "Para quitarlo en el futuro, ejecuta: .\instalar_inicio_automatico.ps1 -Desinstalar" -ForegroundColor Gray
