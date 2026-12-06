$ErrorActionPreference = 'Stop'

function Normalize-LongPath([string]$pathValue) {
    if ([string]::IsNullOrWhiteSpace($pathValue)) { return '' }
    $trimmed = $pathValue.Trim().TrimEnd('\', '/')
    if (Test-Path -LiteralPath $trimmed) {
        return [System.IO.Path]::GetFullPath((Get-Item -LiteralPath $trimmed -Force).FullName).TrimEnd('\', '/')
    }
    return [System.IO.Path]::GetFullPath($trimmed).TrimEnd('\', '/')
}

$root = Split-Path $PSScriptRoot -Parent
$setupExe = Join-Path $root 'MultiSpeaker-Setup.exe'
$mainExe = Join-Path $root 'MultiSpeaker.exe'
if (-not (Test-Path $setupExe)) { throw "MultiSpeaker-Setup.exe not found at $setupExe" }
if (-not (Test-Path $mainExe)) { throw "MultiSpeaker.exe not found at $mainExe" }

Write-Output "=== Step 0: Verify PE VersionInfo Metadata ==="
foreach ($exe in @($mainExe, $setupExe)) {
    $vi = (Get-Item $exe).VersionInfo
    if ($vi.FileVersion -ne '2.0.0.0' -or $vi.ProductName -ne 'Multi-Speaker Sync' -or $vi.CompanyName -ne 'Moein Eshaghian' -or ($vi.LegalCopyright -notmatch 'Moein Eshaghian')) {
        throw "Invalid VersionInfo on $($exe): Ver=$($vi.FileVersion) Prod=$($vi.ProductName) Co=$($vi.CompanyName) Copy=$($vi.LegalCopyright)"
    }
}
Write-Output "[PASS] PE VersionInfo verified (2.0.0.0 / Multi-Speaker Sync / Moein Eshaghian)."

$testInstallDir = Join-Path $env:TEMP ("MultiSpeakerInstallTest_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
$startMenuDir = Join-Path ([Environment]::GetFolderPath('Programs')) 'Multi-Speaker Sync'
$regUninstall = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\MultiSpeakerSync'

Write-Output "=== Step 1: Clean Silent Install -> $testInstallDir ==="
$p = Start-Process -FilePath $setupExe -ArgumentList "/SILENT", "/DIR=`"$testInstallDir`"", "/DESKTOP=0", "/STARTMENU=1", "/AUTOSTART=0", "/RUN=0" -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Setup failed with exit code $($p.ExitCode)" }

$expectedFiles = @('MultiSpeaker.exe', 'MultiSpeaker.exe.config', 'Uninstall.exe', 'USER_GUIDE.txt')
foreach ($f in $expectedFiles) {
    $fp = Join-Path $testInstallDir $f
    if (-not (Test-Path $fp)) { throw "Missing installed file: $fp" }
}
$unVi = (Get-Item (Join-Path $testInstallDir 'Uninstall.exe')).VersionInfo
if ($unVi.FileVersion -ne '2.0.0.0' -or $unVi.CompanyName -ne 'Moein Eshaghian') { throw "Uninstall.exe missing VersionInfo metadata: Ver=$($unVi.FileVersion) Co=$($unVi.CompanyName)" }
Write-Output "[PASS] All 4 expected files extracted and verified."

$arp = Get-ItemProperty $regUninstall -ErrorAction Stop
$actualInstallPath = Normalize-LongPath $arp.InstallLocation
$expectedInstallPath = Normalize-LongPath $testInstallDir
if ($actualInstallPath -ine $expectedInstallPath) { throw "ARP InstallLocation mismatch: $($arp.InstallLocation) vs $testInstallDir" }
if ($arp.Publisher -ne 'Moein Eshaghian') { throw "ARP Publisher mismatch: $($arp.Publisher)" }
if (-not (Test-Path (Join-Path $startMenuDir 'Multi-Speaker Sync.lnk'))) { throw "Missing Start Menu shortcut." }
if (-not (Test-Path (Join-Path $startMenuDir 'Uninstall Multi-Speaker Sync.lnk'))) { throw "Missing Start Menu Uninstall shortcut." }
Write-Output "[PASS] Registry ARP entry & Start Menu shortcuts verified."

Write-Output "=== Step 2: Launch Installed App + Verify Graceful IPC Upgrade Over Running Instance ==="
$installedMain = Join-Path $testInstallDir 'MultiSpeaker.exe'
$appProc = Start-Process -FilePath $installedMain -ArgumentList '--minimized' -PassThru
Start-Sleep -Milliseconds 1500
if ($appProc.HasExited) { throw "Installed MultiSpeaker.exe exited unexpectedly with $($appProc.ExitCode)" }

$pUpg = Start-Process -FilePath $setupExe -ArgumentList "/SILENT", "/DIR=`"$testInstallDir`"", "/DESKTOP=0", "/STARTMENU=1", "/AUTOSTART=0", "/RUN=0" -Wait -PassThru
if ($pUpg.ExitCode -ne 0) { throw "Upgrade Setup failed with exit code $($pUpg.ExitCode)" }
Start-Sleep -Milliseconds 400
if (-not $appProc.HasExited) { throw "Upgrade Setup did not stop previously running instance!" }
Write-Output "[PASS] Upgrade-while-running cleanly stopped running instance via IPC and reinstalled."

Write-Output "=== Step 3: Windows Defender CLI Scan ==="
$mpCmd = 'C:\Program Files\Windows Defender\MpCmdRun.exe'
$wdSvc = Get-Service -Name 'WinDefend' -ErrorAction SilentlyContinue
if ((Test-Path $mpCmd) -and $wdSvc -and ($wdSvc.Status -eq 'Running')) {
    foreach ($scanTarget in @($installedMain, $setupExe, (Join-Path $testInstallDir 'Uninstall.exe'))) {
        & $mpCmd -Scan -ScanType 3 -File $scanTarget | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Defender scan flagged or failed on $scanTarget (exit=$LASTEXITCODE)" }
    }
    Write-Output "[PASS] Windows Defender MpCmdRun clean scan on MultiSpeaker.exe, MultiSpeaker-Setup.exe, and Uninstall.exe."
} else {
    Write-Output "[WARN] MpCmdRun.exe/WinDefend unavailable; skipped Defender scan."
}

Write-Output "=== Step 4: Clean Silent Uninstall + Verify Zero Leftovers ==="
$uninstallExe = Join-Path $testInstallDir 'Uninstall.exe'
$pUn = Start-Process -FilePath $uninstallExe -ArgumentList '/SILENT', '/PURGE' -Wait -PassThru
if ($pUn.ExitCode -ne 0) { throw "Uninstall failed with exit code $($pUn.ExitCode)" }

for ($i = 0; $i -lt 15; $i++) {
    if (-not (Test-Path $testInstallDir)) { break }
    Start-Sleep -Milliseconds 350
}

if (Test-Path $regUninstall) { throw "ARP uninstall registry key still exists!" }
if (Test-Path $startMenuDir) { throw "Start Menu folder still exists!" }
if (Test-Path $testInstallDir) { throw "Install directory still exists after uninstall: $testInstallDir" }
Write-Output "[PASS] Clean uninstall verified: 0 files, 0 shortcuts, 0 registry leftovers."

Write-Output "=== Step 5: Unicode + Spaces Path Install & Clean Uninstall ==="
$uniParent = Join-Path $env:TEMP ("تست نصب_" + [Guid]::NewGuid().ToString("N").Substring(0, 6))
$uniDir = Join-Path $uniParent 'MultiSpeaker Sync'
$pUniIn = Start-Process -FilePath $setupExe -ArgumentList "/SILENT", "/DIR=`"$uniDir`"", "/DESKTOP=0", "/STARTMENU=0", "/AUTOSTART=0", "/RUN=0" -Wait -PassThru
if ($pUniIn.ExitCode -ne 0) { throw "Unicode install failed with $($pUniIn.ExitCode)" }
if (-not (Test-Path (Join-Path $uniDir 'MultiSpeaker.exe'))) { throw "Unicode install missing MultiSpeaker.exe" }
$pUniOut = Start-Process -FilePath (Join-Path $uniDir 'Uninstall.exe') -ArgumentList '/SILENT' -Wait -PassThru
if ($pUniOut.ExitCode -ne 0) { throw "Unicode uninstall failed with $($pUniOut.ExitCode)" }
for ($i = 0; $i -lt 15; $i++) {
    if (-not (Test-Path $uniDir)) { break }
    Start-Sleep -Milliseconds 350
}
if (Test-Path $uniDir) { throw "Unicode install folder remained after uninstall: $uniDir" }
Remove-Item $uniParent -Recurse -Force -ErrorAction SilentlyContinue
Write-Output "[PASS] Unicode + spaces install/uninstall lifecycle verified cleanly."
