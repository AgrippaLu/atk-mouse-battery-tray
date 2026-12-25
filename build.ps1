# Build script for ATK Mouse Battery Tray.
# Requires .NET Framework 4.x csc.exe (ships with Windows 10/11).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }

$appExe = 'dist\' + [string][char]0x9F20 + [char]0x6807 + [char]0x7535 + [char]0x91CF + '.exe'
$diagExe = 'dist\' + [string][char]0x8BCA + [char]0x65AD + [char]0x8BFB + [char]0x53D6 + '.exe'
$setupExe = 'dist\ATK' + [char]0x9F20 + [char]0x6807 + [char]0x7535 + [char]0x91CF + '-' + [char]0x5B89 + [char]0x88C5 + [char]0x5305 + '.exe'
$doc = [string][char]0x4F7F + [char]0x7528 + [char]0x8BF4 + [char]0x660E + '.md'
$uninstaller = 'installer\build\payload-uninstaller.exe'
$common = @('/nologo', '/codepage:65001', '/optimize+', '/r:System.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll')

function Invoke-Csc([string]$label, [string[]]$arguments) {
    Write-Host "== $label"
    & $csc @arguments
    if ($LASTEXITCODE -ne 0) { throw "$label failed (csc exit $LASTEXITCODE)" }
}

New-Item -ItemType Directory -Path 'installer\build' -Force | Out-Null
$outApp = '/out:' + $appExe
$outDiag = '/out:' + $diagExe
$outUninstaller = '/out:' + $uninstaller
$outSetup = '/out:' + $setupExe
$resUninstaller = '/resource:' + $uninstaller + ',payload-uninstaller.exe'
$resApp = '/resource:' + $appExe + ',payload.exe'
$resDoc = '/resource:' + $doc + ',payload.md'
Invoke-Csc 'tray app' (@('/target:winexe', $outApp) + $common + @('src\MouseBatteryTray.cs'))
Invoke-Csc 'diagnostic reader' (@('/target:exe', $outDiag) + $common + @('src\MouseBatteryTray.cs'))
Invoke-Csc 'uninstaller' (@('/target:winexe', '/win32manifest:installer\app.manifest', $outUninstaller) + $common + @('installer\Uninstaller.cs'))
Invoke-Csc 'installer' (@('/target:winexe', '/win32manifest:installer\app.manifest', $outSetup) + $common + @(
    $resUninstaller,
    $resApp,
    $resDoc,
    'installer\Installer.cs'))

Write-Host 'Build complete.'
