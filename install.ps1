# Установка «Обеды» на рабочий ПК (Windows)
$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Start-Process powershell.exe -Verb RunAs -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File',"`"$PSCommandPath`""
    exit
}

$src = Split-Path -Parent $MyInvocation.MyCommand.Path
$dst = 'C:\Obedy'

Write-Host 'Ставлю «Обеды» в C:\Obedy ...'
Get-Process Obedy -ErrorAction SilentlyContinue | Stop-Process -Force
New-Item -ItemType Directory -Force -Path $dst | Out-Null
Copy-Item -LiteralPath (Join-Path $src 'Obedy.exe') -Destination $dst -Force
$wwwSrc = Join-Path $src 'www'
if (Test-Path $wwwSrc) {
    $wwwDst = Join-Path $dst 'www'
    New-Item -ItemType Directory -Force -Path $wwwDst | Out-Null
    Copy-Item -Path (Join-Path $wwwSrc '*') -Destination $wwwDst -Recurse -Force
}

# правило брандмауэра для порта 8787
$rule = Get-NetFirewallRule -DisplayName 'Obedy Server 8787' -ErrorAction SilentlyContinue
if ($rule) { Remove-NetFirewallRule -DisplayName 'Obedy Server 8787' -ErrorAction SilentlyContinue }
New-NetFirewallRule -DisplayName 'Obedy Server 8787' -Direction Inbound -Protocol TCP -LocalPort 8787 -Action Allow -Profile Any | Out-Null

# ярлык на рабочем столе
$desktop = [Environment]::GetFolderPath('Desktop')
$lnk = Join-Path $desktop 'Обеды.lnk'
$shell = New-Object -ComObject WScript.Shell
$sc = $shell.CreateShortcut($lnk)
$sc.TargetPath = Join-Path $dst 'Obedy.exe'
$sc.WorkingDirectory = $dst
$sc.Description = 'Приём обеденных заказов'
$sc.Save()

Write-Host 'Готово. Запускаю программу...'
Start-Process -FilePath (Join-Path $dst 'Obedy.exe') -WorkingDirectory $dst
Write-Host ''
Write-Host 'В окне программы — адрес для коллег и код страницы сводки.'
Read-Host 'Нажми Enter, чтобы закрыть это окно'
