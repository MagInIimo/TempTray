param(
    [switch]$Silent
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch {}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($Silent) { $argList += ' -Silent' }
    Start-Process -FilePath 'powershell.exe' -ArgumentList $argList -Verb RunAs -Wait
    exit 0
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$distDir = if (Test-Path (Join-Path $scriptDir 'TempTray.exe')) { $scriptDir } else { Join-Path $scriptDir 'dist' }
$installDir = Join-Path $env:ProgramFiles 'TempTray'
$srcExe = Join-Path $distDir 'TempTray.exe'
$srcMod = Join-Path $distDir 'IntelMSR.bin'

if (-not (Test-Path $srcExe)) {
    throw "TempTray.exe not found in $distDir"
}
if (-not (Test-Path $srcMod)) {
    throw "IntelMSR.bin not found in $distDir"
}

$sameDir = ([System.IO.Path]::GetFullPath($distDir).TrimEnd('\') -ieq [System.IO.Path]::GetFullPath($installDir).TrimEnd('\'))

if (-not $sameDir) {
    Write-Output 'Stopping any running TempTray instance...'
    Get-Process -Name 'TempTray' -ErrorAction SilentlyContinue | ForEach-Object {
        try { & $srcExe --exit | Out-Null } catch {}
    }
    Start-Sleep -Milliseconds 500
    Get-Process -Name 'TempTray' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300

    Write-Output "Installing files to $installDir..."
    New-Item -ItemType Directory -Force -Path $installDir | Out-Null
    Copy-Item $srcExe (Join-Path $installDir 'TempTray.exe') -Force
    Copy-Item $srcMod (Join-Path $installDir 'IntelMSR.bin') -Force
    if (Test-Path (Join-Path $distDir 'AMDFamily17.bin')) {
        Copy-Item (Join-Path $distDir 'AMDFamily17.bin') (Join-Path $installDir 'AMDFamily17.bin') -Force
    }
    if (Test-Path (Join-Path $distDir 'AMDFamily10.bin')) {
        Copy-Item (Join-Path $distDir 'AMDFamily10.bin') (Join-Path $installDir 'AMDFamily10.bin') -Force
    }
    if (Test-Path (Join-Path $distDir 'COPYING')) {
        Copy-Item (Join-Path $distDir 'COPYING') (Join-Path $installDir 'COPYING') -Force
    }
    if (Test-Path (Join-Path $distDir 'Install.ps1')) {
        Copy-Item (Join-Path $distDir 'Install.ps1') (Join-Path $installDir 'Install.ps1') -Force
    }
    if (Test-Path (Join-Path $distDir 'Uninstall.ps1')) {
        Copy-Item (Join-Path $distDir 'Uninstall.ps1') (Join-Path $installDir 'Uninstall.ps1') -Force
    }
} else {
    Write-Output "Running in-place from $installDir; skipping self-copy."
}

$targetExe = Join-Path $installDir 'TempTray.exe'

# Determine interactive logged-in user (falls back to current user)
$userId = "$env:USERDOMAIN\$env:USERNAME"
try {
    $csUser = (Get-CimInstance Win32_ComputerSystem -ErrorAction SilentlyContinue).UserName
    if (-not [string]::IsNullOrWhiteSpace($csUser)) { $userId = $csUser }
} catch {}

Write-Output "Registering on-demand elevated task 'TempTray' for $userId and Task Manager Startup entry..."
Unregister-ScheduledTask -TaskName 'TempTray' -Confirm:$false -ErrorAction SilentlyContinue

$action = New-ScheduledTaskAction -Execute $targetExe -WorkingDirectory $installDir
$principal = New-ScheduledTaskPrincipal -UserId $userId -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -MultipleInstances IgnoreNew `
    -RestartCount 3 `
    -RestartInterval (New-TimeSpan -Minutes 1)

Register-ScheduledTask -TaskName 'TempTray' -Action $action -Principal $principal -Settings $settings -Description 'Виджет температуры CPU и GPU в панели задач (с правами администратора для PawnIO)' | Out-Null

$runKey = 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'
$approvedKey = 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
New-Item -Path $runKey -Force | Out-Null
Set-ItemProperty -Path $runKey -Name 'TempTray' -Value "`"$targetExe`" --startup" -Type String
New-Item -Path $approvedKey -Force | Out-Null
[byte[]]$enabledBytes = 2,0,0,0,0,0,0,0,0,0,0,0
Set-ItemProperty -Path $approvedKey -Name 'TempTray' -Value $enabledBytes -Type Binary

# Ensure PawnIO driver is installed and running (needed for real Intel CPU temps)
$pawnDll = Join-Path $env:ProgramFiles 'PawnIO\PawnIOLib.dll'
$pawnSvc = Get-Service -Name 'PawnIO' -ErrorAction SilentlyContinue
if (-not (Test-Path $pawnDll) -and -not $pawnSvc) {
    Write-Output 'PawnIO не найден. Попытка установки через winget (для точной температуры Intel CPU)...'
    if (Get-Command 'winget' -ErrorAction SilentlyContinue) {
        try {
            winget install -e --id namazso.PawnIO --accept-package-agreements --accept-source-agreements
            $pawnSvc = Get-Service -Name 'PawnIO' -ErrorAction SilentlyContinue
        } catch {
            Write-Output "Не удалось установить PawnIO автоматически: $($_.Exception.Message)"
        }
    }
    if (-not (Test-Path $pawnDll) -and -not (Get-Service -Name 'PawnIO' -ErrorAction SilentlyContinue)) {
        Write-Output 'Установите драйвер PawnIO вручную с https://pawnio.eu/ — без него будет показываться только GPU.'
    }
}
$pawnSvc = Get-Service -Name 'PawnIO' -ErrorAction SilentlyContinue
if ($pawnSvc -and $pawnSvc.Status -ne 'Running') {
    Write-Output 'Starting PawnIO driver...'
    Start-Service -Name 'PawnIO' -ErrorAction SilentlyContinue
}

Write-Output 'Starting TempTray via Scheduled Task...'
Start-ScheduledTask -TaskName 'TempTray'
Start-Sleep -Seconds 2

# Run diagnostic check and save result next to installer log
$diagFile = Join-Path $installDir 'last_diag.txt'
try {
    $diagOut = & $targetExe --diag 2>&1
    $diagOut | Set-Content -Path $diagFile -Encoding UTF8
    $diagOut | ForEach-Object { Write-Output $_ }
} catch {
    Write-Output "Diag warning: $($_.Exception.Message)"
}

if (-not $Silent) {
    Write-Output ''
    Write-Output 'Готово! TempTray установлен и добавлен в автозапуск Windows.'
}
