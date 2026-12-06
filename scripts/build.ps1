param(
    [switch]$SkipIconBuild,
    [switch]$RunTests,
    [switch]$KeepBuildTmp
)

$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path $csc)) {
    throw "csc.exe (.NET Framework 4) not found."
}

$icoPath = Join-Path $root 'assets\app.ico'
$manifestPath = Join-Path $root 'assets\app.manifest'
$appConfigSrc = Join-Path $root 'assets\App.config'

if (-not $SkipIconBuild -or -not (Test-Path $icoPath)) {
    & (Join-Path $PSScriptRoot 'BuildIcon.ps1') -OutIcoPath $icoPath -OutPreviewPng (Join-Path $root 'assets\icon_preview.png')
}

$buildTmp = Join-Path $root 'build_tmp'
if (-not (Test-Path $buildTmp)) { New-Item -ItemType Directory -Path $buildTmp -Force | Out-Null }

# 1. Stop any running MultiSpeaker instance cleanly so MultiSpeaker.exe isn't locked
$running = Get-Process -Name 'MultiSpeaker' -ErrorAction SilentlyContinue
if ($running) {
    Write-Output "Stopping running MultiSpeaker instance..."
    try {
        $ev = $null
        if ([System.Threading.EventWaitHandle]::TryOpenExisting('Local\MultiSpeakerSync_Exit', [ref]$ev)) {
            $ev.Set() | Out-Null
            $ev.Dispose()
            Start-Sleep -Milliseconds 900
        }
    } catch {}
    Get-Process -Name 'MultiSpeaker' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400
}

$sharedAsmInfo = Join-Path $root 'src\AssemblyInfoShared.cs'
$appAsmMeta = Join-Path $buildTmp 'AppMeta.cs'
$uninstAsmMeta = Join-Path $buildTmp 'UninstMeta.cs'
$setupAsmMeta = Join-Path $buildTmp 'SetupMeta.cs'

@"
using System.Reflection;
[assembly: AssemblyTitle("Multi-Speaker Sync")]
[assembly: AssemblyDescription("Simultaneous multi-speaker audio synchronization for Windows")]
"@ | Set-Content -Path $appAsmMeta -Encoding UTF8

@"
using System.Reflection;
[assembly: AssemblyTitle("Multi-Speaker Sync Uninstaller")]
[assembly: AssemblyDescription("Removes Multi-Speaker Sync cleanly from Windows")]
"@ | Set-Content -Path $uninstAsmMeta -Encoding UTF8

@"
using System.Reflection;
[assembly: AssemblyTitle("Multi-Speaker Sync Setup")]
[assembly: AssemblyDescription("Universal offline installer for Multi-Speaker Sync")]
"@ | Set-Content -Path $setupAsmMeta -Encoding UTF8

# 2. Compile MultiSpeaker.exe (Domain + Infrastructure + UI + Program)
$domainFiles = Get-ChildItem (Join-Path $root 'src\Domain') -Filter '*.cs' | Select-Object -ExpandProperty FullName
$infraFiles = Get-ChildItem (Join-Path $root 'src\Infrastructure') -Filter '*.cs' | Select-Object -ExpandProperty FullName
$uiFiles = Get-ChildItem (Join-Path $root 'src\UI') -Filter '*.cs' | Select-Object -ExpandProperty FullName
$programFile = Join-Path $root 'src\Program.cs'

$appSources = @($sharedAsmInfo, $appAsmMeta) + $domainFiles + $infraFiles + $uiFiles + $programFile
$appExeOut = Join-Path $root 'MultiSpeaker.exe'

$cscAppArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/warn:4',
    '/utf8output',
    "/win32icon:$icoPath",
    "/win32manifest:$manifestPath",
    "/out:$appExeOut",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Runtime.Serialization.dll',
    '/r:System.Xml.dll'
) + $appSources

Write-Output "Compiling MultiSpeaker.exe..."
& $csc @cscAppArgs
if ($LASTEXITCODE -ne 0) { throw "Failed to compile MultiSpeaker.exe (exit=$LASTEXITCODE)" }

Copy-Item -Path $appConfigSrc -Destination (Join-Path $root 'MultiSpeaker.exe.config') -Force

# 3. Compile Uninstall.exe
$uninstallExeOut = Join-Path $buildTmp 'Uninstall.exe'
$localizationSrc = Join-Path $root 'src\Domain\Localization.cs'
$installerCommon = Join-Path $root 'src\Installer\InstallerCommon.cs'
$uninstallSrc = Join-Path $root 'src\Installer\UninstallApp.cs'

$cscUninstArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/warn:4',
    '/utf8output',
    "/win32icon:$icoPath",
    "/win32manifest:$manifestPath",
    "/out:$uninstallExeOut",
    '/r:System.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    $sharedAsmInfo,
    $uninstAsmMeta,
    $localizationSrc,
    $installerCommon,
    $uninstallSrc
)

Write-Output "Compiling Uninstall.exe..."
& $csc @cscUninstArgs
if ($LASTEXITCODE -ne 0) { throw "Failed to compile Uninstall.exe (exit=$LASTEXITCODE)" }

# 4. Pack verified GZip payload (MultiSpeaker.exe, MultiSpeaker.exe.config, Uninstall.exe, USER_GUIDE.txt)
$payloadPath = Join-Path $buildTmp 'payload.gz'
$payloadEntries = @(
    @{ Name = 'MultiSpeaker.exe'; Path = $appExeOut },
    @{ Name = 'MultiSpeaker.exe.config'; Path = (Join-Path $root 'MultiSpeaker.exe.config') },
    @{ Name = 'Uninstall.exe'; Path = $uninstallExeOut },
    @{ Name = 'USER_GUIDE.txt'; Path = (Join-Path $root 'USER_GUIDE.txt') }
)

$fs = New-Object System.IO.FileStream($payloadPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$gz = New-Object System.IO.Compression.GZipStream($fs, [System.IO.Compression.CompressionMode]::Compress)
$bw = New-Object System.IO.BinaryWriter($gz, [System.Text.Encoding]::UTF8)
$sha256 = [System.Security.Cryptography.SHA256]::Create()

$bw.Write([Int32]$payloadEntries.Count)
foreach ($entry in $payloadEntries) {
    $bytes = [System.IO.File]::ReadAllBytes($entry.Path)
    $hashBytes = $sha256.ComputeHash($bytes)
    $hashHex = ([System.BitConverter]::ToString($hashBytes)).Replace('-', '').ToLowerInvariant()
    $bw.Write([String]$entry.Name)
    $bw.Write([String]$hashHex)
    $bw.Write([Int32]$bytes.Length)
    $bw.Write($bytes)
}
$sha256.Dispose()
$bw.Flush()
$bw.Dispose()
$gz.Dispose()
$fs.Dispose()

# 5. Compile MultiSpeaker-Setup.exe with embedded payload & icon
$setupExeOut = Join-Path $root 'MultiSpeaker-Setup.exe'
$setupSrc = Join-Path $root 'src\Installer\SetupApp.cs'

$cscSetupArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/warn:4',
    '/utf8output',
    "/win32icon:$icoPath",
    "/win32manifest:$manifestPath",
    "/resource:$payloadPath,MultiSpeakerSetup.payload.gz",
    "/out:$setupExeOut",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    $sharedAsmInfo,
    $setupAsmMeta,
    $localizationSrc,
    $installerCommon,
    $setupSrc
)

Write-Output "Compiling MultiSpeaker-Setup.exe..."
& $csc @cscSetupArgs
if ($LASTEXITCODE -ne 0) { throw "Failed to compile MultiSpeaker-Setup.exe (exit=$LASTEXITCODE)" }

Remove-Item (Join-Path $root 'MultiSpeaker-Setup.exe.config') -Force -ErrorAction SilentlyContinue

if ($RunTests) {
    $testSuiteSrc = Join-Path $root 'tests\TestSuite.cs'
    $testExeOut = Join-Path $buildTmp 'TestSuite.exe'
    $cscTestArgs = @(
        '/nologo',
        '/target:exe',
        '/platform:anycpu',
        '/optimize+',
        '/warn:4',
        '/utf8output',
        '/main:MultiSpeakerSync.Tests.TestSuite',
        "/out:$testExeOut",
        '/r:System.dll',
        '/r:System.Core.dll',
        '/r:System.Drawing.dll',
        '/r:System.Windows.Forms.dll',
        '/r:System.Runtime.Serialization.dll',
        '/r:System.Xml.dll',
        $sharedAsmInfo
    ) + $domainFiles + $infraFiles + $uiFiles + @($programFile, $installerCommon, $setupSrc, $uninstallSrc, $testSuiteSrc)

    Write-Output "Compiling TestSuite.exe..."
    & $csc @cscTestArgs
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile TestSuite.exe (exit=$LASTEXITCODE)" }

    Copy-Item -Path $appConfigSrc -Destination ($testExeOut + '.config') -Force
    Write-Output "Running TestSuite.exe..."
    & $testExeOut
    if ($LASTEXITCODE -ne 0) { throw "TestSuite.exe failed (exit=$LASTEXITCODE)" }
}

if (-not $KeepBuildTmp -and (Test-Path $buildTmp)) {
    Remove-Item $buildTmp -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Output "Build succeeded:"
Get-Item $appExeOut, $setupExeOut | Format-Table Name, Length, LastWriteTime
