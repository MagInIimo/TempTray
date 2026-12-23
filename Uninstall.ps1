$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Start-Process -FilePath 'powershell.exe' -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`"" -Verb RunAs -Wait
    exit 0
}

Write-Output 'Stopping TempTray...'
$installDir = Join-Path $env:ProgramFiles 'TempTray'
$installedExe = Join-Path $installDir 'TempTray.exe'
if (Test-Path $installedExe) {
    try { & $installedExe --exit | Out-Null } catch {}
    Start-Sleep -Milliseconds 400
}
Get-Process -Name 'TempTray' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

Write-Output 'Removing Scheduled Task and Task Manager startup entries...'
Unregister-ScheduledTask -TaskName 'TempTray' -Confirm:$false -ErrorAction SilentlyContinue
Remove-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name 'TempTray' -ErrorAction SilentlyContinue
Remove-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' -Name 'TempTray' -ErrorAction SilentlyContinue

Write-Output 'Removing Start Menu shortcut and Apps & Features entry...'
$lnk = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'TempTray.lnk'
if (Test-Path $lnk) { Remove-Item -Force $lnk -ErrorAction SilentlyContinue }
Remove-Item -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TempTray' -Recurse -Force -ErrorAction SilentlyContinue

if (Test-Path $installDir) {
    Write-Output "Removing $installDir..."
    Remove-Item -Recurse -Force $installDir -ErrorAction SilentlyContinue
}

Write-Output 'Готово! TempTray удалён.'
