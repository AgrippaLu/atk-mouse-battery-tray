param([switch]$NoStart)
$ErrorActionPreference = 'Stop'
# Deploy the tray app to a normal user folder (never run it in place from a
# sandbox/restricted workspace folder: such folders may carry a Low mandatory
# integrity label, so anything started there runs at Low IL and the shell
# rejects its tray icon via UIPI).
# No admin rights and no UAC prompt needed.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
$exeName = [string][char]0x9F20 + [char]0x6807 + [char]0x7535 + [char]0x91CF + '.exe'
$docName = [string][char]0x4F7F + [char]0x7528 + [char]0x8BF4 + [char]0x660E + '.md'
$procName = [string][char]0x9F20 + [char]0x6807 + [char]0x7535 + [char]0x91CF
$srcExe = Join-Path $root ('dist\' + $exeName)
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\AtkMouseBatteryTray'
$dstExe = Join-Path $installDir $exeName
$log = Join-Path $here 'last-deploy.log'
Start-Transcript -Path $log -Force | Out-Null

Write-Host '=== Deploy ATK mouse battery tray ==='
Write-Host ('source : ' + $srcExe)
Write-Host ('target : ' + $installDir)
if (-not (Test-Path -LiteralPath $srcExe)) {
    Write-Host ('source exe not found: ' + $srcExe)
    Stop-Transcript | Out-Null
    exit 2
}

New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -eq $procName } | ForEach-Object {
    try { $_.Kill() } catch { }
}
Start-Sleep -Milliseconds 500
Copy-Item -LiteralPath $srcExe -Destination $dstExe -Force
$docSrc = Join-Path $root $docName
if (Test-Path -LiteralPath $docSrc) { Copy-Item -LiteralPath $docSrc -Destination $installDir -Force }
try { Unblock-File -LiteralPath $dstExe -ErrorAction SilentlyContinue } catch { }

# autostart via HKCU Run (current user, ordinary privileges, no UAC at logon)
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Set-ItemProperty -Path $run -Name 'AtkMouseBatteryTray' -Value ('"' + $dstExe + '"')
Write-Host ('Run value: ' + (Get-ItemProperty -Path $run -Name 'AtkMouseBatteryTray').AtkMouseBatteryTray)

# sanity: no Low mandatory label on the deployed exe
$ic = (& icacls.exe $dstExe 2>&1 | Out-String)
if ($ic -match 'Low Mandatory Level') { Write-Host 'WARNING: deployed exe still has a Low integrity label!' }
else { Write-Host 'integrity label on exe: OK (no Low label)' }

if (-not $NoStart) {
    Start-Process -FilePath $dstExe
    Write-Host ('started: ' + $dstExe)
}
Write-Host 'deploy done'
Stop-Transcript | Out-Null
