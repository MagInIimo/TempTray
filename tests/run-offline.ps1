# Compile production sources with an alternate isolated entry point.
# This never starts TempTray, installs a driver, elevates, contacts an updater or uses the user's settings.
param([switch]$Native)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $fw WPF
$refs = @("/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll","/r:$fw\System.Xaml.dll","/r:$fw\System.Drawing.dll","/r:$fw\System.Windows.Forms.dll","/r:$fw\System.ServiceProcess.dll","/r:$fw\System.Web.Extensions.dll")
$work = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('temptray-offline-' + [guid]::NewGuid().ToString('N'))))
$exe = Join-Path $work.FullName 'offline-checks.exe'
try {
    $sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object {$_.FullName})
    & (Join-Path $fw 'csc.exe') /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /main:TempTray.OfflineChecks "/out:$exe" @refs @sources (Join-Path $PSScriptRoot 'OfflineChecks.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Offline test build failed.' }
    if ($Native) { & $exe $work.FullName '--native-hidden' }
    else { & $exe $work.FullName }
    if ($LASTEXITCODE -ne 0) { throw 'Offline checks failed.' }
    if ($Native) {
        $scrollExe = Join-Path $work.FullName 'native-scroll-checks.exe'
        & (Join-Path $fw 'csc.exe') /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /main:TempTray.ScrollReview "/out:$scrollExe" @refs @sources (Join-Path $PSScriptRoot 'NativeScrollChecks.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Native scroll fixture build failed.' }
        & $scrollExe
        if ($LASTEXITCODE -ne 0) { throw 'Native scroll checks failed.' }
    }
} finally {
    # Delete only fixture names written by this invocation, never recurse.
    foreach ($name in @('offline-checks.exe','native-scroll-checks.exe','portrait-source.png','portrait-saved.png','portrait-saved.png.tmp','portrait-saved.png.bak','portrait-invalid.png','portrait-large.png','portrait-big-dimensions.png','portrait-source.jpg')) {
        $path = Join-Path $work.FullName $name
        if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
    }
    if ($work.Exists -and @(Get-ChildItem -LiteralPath $work.FullName -Force).Count -eq 0) { $work.Delete($false) }
}
