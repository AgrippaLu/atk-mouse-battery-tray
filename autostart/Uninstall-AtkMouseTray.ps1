param([switch]$Force)
$ErrorActionPreference = 'Continue'
# One-click uninstall: stop the tray app, remove the HKCU Run autostart value,
# clean legacy scheduled task / self-signed certs if present, delete the
# installed program folder. Does NOT touch the source folder in the workspace.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$exeName = [string][char]0x9F20 + [char]0x6807 + [char]0x7535 + [char]0x91CF + '.exe'
$procName = [string][char]0x9F20 + [char]0x6807 + [char]0x7535 + [char]0x91CF
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\AtkMouseBatteryTray'
$taskName = 'AtkMouseBatteryTray'
$log = Join-Path $env:TEMP 'atk-mouse-tray-uninstall.log'
Start-Transcript -Path $log -Force | Out-Null

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $pr = New-Object Security.Principal.WindowsPrincipal($id)
    return $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

Write-Host ''
Write-Host '=== ATK mouse battery tray - uninstall ==='
Write-Host ('installed program folder: ' + $installDir)
Write-Host 'This will:'
Write-Host '  1. stop the tray app'
Write-Host '  2. remove the HKCU Run autostart entry (AtkMouseBatteryTray)'
Write-Host '  3. remove legacy scheduled task / self-signed certs if still present'
Write-Host '  4. delete the installed program folder'
Write-Host ''

if (-not $Force) {
    $answer = Read-Host 'Type Y and press Enter to confirm uninstall, anything else cancels'
    if ($answer -notmatch '^[Yy]') {
        Write-Host 'Cancelled, nothing changed.'
        Stop-Transcript | Out-Null
        return
    }
}

Write-Host '[1/4] stop tray app'
Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -eq $procName } | ForEach-Object {
    try { $_.Kill(); Write-Host ('  killed pid ' + $_.Id) } catch { Write-Host ('  kill failed: ' + $_.Exception.Message) }
}
Start-Sleep -Milliseconds 800

Write-Host '[2/4] remove autostart (HKCU Run)'
try { Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'AtkMouseBatteryTray' -ErrorAction SilentlyContinue } catch { }
Write-Host '  HKCU Run value AtkMouseBatteryTray removed (if it existed)'

Write-Host '[3/4] legacy cleanup (scheduled task / self-signed certs)'
$taskGone = $false
try {
    $q = & schtasks.exe /Query /TN $taskName 2>&1 | Out-String
    if ($LASTEXITCODE -eq 0) {
        & schtasks.exe /Delete /TN $taskName /F 2>&1 | Out-Host
        $taskGone = ($LASTEXITCODE -eq 0)
        if (-not $taskGone) { Write-Host '  NOTE: legacy scheduled task still exists; delete it as administrator if you care.' }
    } else {
        Write-Host '  no legacy scheduled task found'
    }
} catch { Write-Host ('  task check failed: ' + $_.Exception.Message) }
if (Test-Admin) {
    foreach ($store in @('Cert:\LocalMachine\Root', 'Cert:\LocalMachine\TrustedPublisher', 'Cert:\CurrentUser\My')) {
        try {
            Get-ChildItem -Path $store -ErrorAction SilentlyContinue |
                Where-Object { $_.Subject -like '*ATK Mouse Battery Tray*' } |
                ForEach-Object {
                    Write-Host ('  remove cert ' + $store + ' ' + $_.Thumbprint)
                    Remove-Item -LiteralPath $_.PSPath -Force -ErrorAction SilentlyContinue
                }
        } catch { }
    }
} else {
    Write-Host '  not elevated: skipping certificate store check (only relevant for old signed installs)'
}

Write-Host '[4/4] delete installed program folder'
if (Test-Path -LiteralPath $installDir) {
    $ok = $false
    for ($i = 0; $i -lt 8 -and -not $ok; $i++) {
        try {
            Remove-Item -LiteralPath $installDir -Recurse -Force -ErrorAction Stop
            $ok = $true
        } catch {
            Start-Sleep -Milliseconds 500
        }
    }
    if ($ok) { Write-Host ('  removed ' + $installDir) }
    else { Write-Host ('  WARNING: could not delete ' + $installDir + ' (still locked?) - close the app and delete manually') }
} else {
    Write-Host '  folder not present, nothing to do'
}

Write-Host ''
Write-Host 'Uninstall finished.' -ForegroundColor Green
Write-Host ('Log: ' + $log) -ForegroundColor Gray
Stop-Transcript | Out-Null
