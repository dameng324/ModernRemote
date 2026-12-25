#Requires -Version 7.2

[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$InitialInstaller,
    [Parameter(Mandatory)] [string]$UpdateInstaller
)

$ErrorActionPreference = 'Stop'
$registry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{F80B3DF4-173D-4C04-BDD1-ECCC5ADE8CF3}_is1'
if (Test-Path -LiteralPath $registry) { throw 'Run this test in a profile without an existing ModernRemote installation.' }
$initial = (Resolve-Path -LiteralPath $InitialInstaller).ProviderPath
$upgrade = (Resolve-Path -LiteralPath $UpdateInstaller).ProviderPath
$folder = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot "../artifacts/installer-test-$([Guid]::NewGuid().ToString('N'))")).FullName
$installation = Join-Path $folder 'app'
$profile = (New-Item -ItemType Directory -Path (Join-Path $folder 'profile')).FullName
$profilePath = Join-Path $profile 'connections.json'
$exe = Join-Path $installation 'ModernRemote.exe'
$marker = Join-Path $installation 'ModernRemote.install.ini'
$uninstall = Join-Path $installation 'unins000.exe'
$savedProfile = $env:MODERNREMOTE_DATA_DIR
$flags = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/SP-', '/NORESTART')

Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class InstallerTestWindows
{
    delegate bool EnumWindowProc(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowProc callback, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder title, int count);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    public static IntPtr FindAppWindow(int processId)
    {
        IntPtr match = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out int owner);
            if (owner != processId) return true;
            var title = new StringBuilder(64);
            GetWindowText(window, title, title.Capacity);
            if (title.ToString() != "ModernRemote") return true;
            match = window;
            return false;
        }, IntPtr.Zero);
        return match;
    }

    public static bool Close(int processId)
    {
        var window = FindAppWindow(processId);
        return window != IntPtr.Zero && PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
    }
}
'@

function Wait-For([scriptblock]$condition, [string]$description) {
    $deadline = [DateTime]::UtcNow.AddSeconds(35)
    while (-not (& $condition)) {
        if ([DateTime]::UtcNow -gt $deadline) { throw "Timed out waiting for $description." }
        Start-Sleep -Milliseconds 150
    }
}

try {
    $env:MODERNREMOTE_DATA_DIR = $profile
    Set-Content -LiteralPath $profilePath -Value '{"Entries":[],"Dark":false,"IndependentConnections":true}' -Encoding utf8
    $profileHash = (Get-FileHash -LiteralPath $profilePath).Hash
    $setup = Start-Process -FilePath $initial -ArgumentList ($flags + "/DIR=`"$installation`"") -PassThru -WindowStyle Hidden
    if (-not $setup.WaitForExit(45000) -or $setup.ExitCode -ne 0) { throw 'The initial Inno Setup installation failed.' }
    foreach ($path in @($exe, $marker, $uninstall)) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "The installer omitted $path." }
    }
    $oldVersion = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
    $oldTerminal = Join-Path $installation 'PuTTYNG.exe'
    $bundledPuTTY = (Test-Path -LiteralPath $oldTerminal) -and (Get-FileHash -LiteralPath $oldTerminal).Hash -eq 'ac8ec80e2317e458c594be2a96bb944b311a64402a6e088a14b1f1dc10ca8577'
    $application = Start-Process -FilePath $exe -PassThru -WindowStyle Hidden
    Wait-For { -not $application.HasExited -and [InstallerTestWindows]::FindAppWindow($application.Id) -ne [IntPtr]::Zero } 'the installed app'

    $update = Start-Process -FilePath $upgrade -ArgumentList ($flags + "/WAITPID=$($application.Id)") -PassThru -WindowStyle Hidden
    Start-Sleep -Milliseconds 500
    if ($update.HasExited) { throw 'The upgrade stopped before ModernRemote closed.' }
    if (-not [InstallerTestWindows]::Close($application.Id) -or -not $application.WaitForExit(12000)) { throw 'The old app could not close.' }
    if (-not $update.WaitForExit(45000) -or $update.ExitCode -ne 0) { throw 'The Inno Setup upgrade failed.' }
    $newVersion = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
    if ($newVersion -ceq $oldVersion) { throw 'The running installation was not upgraded.' }
    if ($bundledPuTTY -and (Test-Path -LiteralPath $oldTerminal)) { throw 'The update left the old bundled terminal in place.' }
    Wait-For { Get-Process ModernRemote -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe -and $_.Id -ne $application.Id } } 'ModernRemote restarting after the upgrade'
    if ((Get-FileHash -LiteralPath $profilePath).Hash -cne $profileHash) { throw 'The upgrade modified the existing connection file.' }
    Write-Output "PASS per-user installation, upgrade from $oldVersion to $newVersion, app restart, and connection file preservation"
} finally {
    $installed = Get-Process ModernRemote -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
    foreach ($process in $installed) {
        [void][InstallerTestWindows]::Close($process.Id)
        if (-not $process.WaitForExit(10000)) { Stop-Process -Id $process.Id }
    }
    if (Test-Path -LiteralPath $uninstall -PathType Leaf) {
        $cleanup = Start-Process -FilePath $uninstall -ArgumentList $flags -PassThru -WindowStyle Hidden
        if (-not $cleanup.WaitForExit(30000) -or $cleanup.ExitCode -ne 0) { throw 'Could not uninstall the test installation.' }
        if (Test-Path -LiteralPath $marker) { throw 'The uninstaller left the installation marker.' }
    }
    $env:MODERNREMOTE_DATA_DIR = $savedProfile
}
