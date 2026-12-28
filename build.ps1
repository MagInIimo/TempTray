$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$assets = Join-Path $root 'assets'
$dist = Join-Path $root 'dist'
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'

if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null

$csFiles = @(
    (Join-Path $src 'AssemblyInfo.cs'),
    (Join-Path $src 'Loc.cs'),
    (Join-Path $src 'Config.cs'),
    (Join-Path $src 'CustomPortrait.cs'),
    (Join-Path $src 'GpuBackends.cs'),
    (Join-Path $src 'Sensors.cs'),
    (Join-Path $src 'TaskbarInterop.cs'),
    (Join-Path $src 'Theme.cs'),
    (Join-Path $src 'SelfSetup.cs'),
    (Join-Path $src 'WidgetWindow.cs'),
    (Join-Path $src 'PopupWindow.cs'),
    (Join-Path $src 'Program.cs')
)

$resources = @(
    "/resource:$(Join-Path $assets 'IntelMSR.bin'),TempTray.IntelMSR.bin",
    "/resource:$(Join-Path $assets 'AMDFamily17.bin'),TempTray.AMDFamily17.bin",
    "/resource:$(Join-Path $assets 'AMDFamily10.bin'),TempTray.AMDFamily10.bin",
    "/resource:$(Join-Path $assets 'COPYING'),TempTray.COPYING"
)

$refs = @(
    "/r:$wpf\PresentationFramework.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\WindowsBase.dll",
    "/r:$fw\System.Xaml.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.ServiceProcess.dll",
    "/r:$fw\System.Web.Extensions.dll"
)

$exePath = Join-Path $dist 'TempTray.exe'
$icoPath = Join-Path $assets 'app.ico'
$manifestPath = Join-Path $assets 'app.manifest'

# First pass compile (without requireAdministrator manifest) to generate crisp multi-size app.ico
Write-Output 'Building initial executable...'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$exePath" @refs @resources @csFiles
if ($LASTEXITCODE -ne 0) { throw "csc failed (pass 1) with exit code $LASTEXITCODE" }

Write-Output 'Generating app.ico...'
$p = Start-Process -FilePath $exePath -ArgumentList @('--gen-icon', $icoPath) -Wait -PassThru -NoNewWindow
if ($p.ExitCode -ne 0 -or -not (Test-Path $icoPath)) {
    throw "Icon generation failed"
}

# Final pass with embedded Win32 icon + requireAdministrator manifest
Write-Output 'Building final TempTray.exe with icon and admin manifest...'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/win32icon:$icoPath" "/win32manifest:$manifestPath" "/out:$exePath" @refs @resources @csFiles
if ($LASTEXITCODE -ne 0) { throw "csc failed (pass 2) with exit code $LASTEXITCODE" }

# Copy runtime assets and installer scripts
Copy-Item (Join-Path $assets 'IntelMSR.bin') (Join-Path $dist 'IntelMSR.bin') -Force
Copy-Item (Join-Path $assets 'AMDFamily17.bin') (Join-Path $dist 'AMDFamily17.bin') -Force
Copy-Item (Join-Path $assets 'AMDFamily10.bin') (Join-Path $dist 'AMDFamily10.bin') -Force
Copy-Item (Join-Path $assets 'COPYING') (Join-Path $dist 'COPYING') -Force
Copy-Item (Join-Path $root 'Install.ps1') (Join-Path $dist 'Install.ps1') -Force
Copy-Item (Join-Path $root 'Uninstall.ps1') (Join-Path $dist 'Uninstall.ps1') -Force

$sizeKb = [math]::Round((Get-Item $exePath).Length / 1KB, 1)
Write-Output "Build succeeded: $exePath ($sizeKb KB)"
