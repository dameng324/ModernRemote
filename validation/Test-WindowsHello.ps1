#Requires -Version 7.2

[CmdletBinding(DefaultParameterSetName = 'Interactive')]
param(
    [Parameter(Mandatory)]
    [string]$Executable,
    [Parameter(ParameterSetName = 'Locked', Mandatory)]
    [switch]$WhileLocked,
    [Parameter(ParameterSetName = 'Interactive')]
    [switch]$IncludeClipboard,
    [Parameter(ParameterSetName = 'Export', Mandatory)]
    [switch]$ExportOnly
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne 'X64') {
    throw 'Run the Windows Hello check in x64 PowerShell under the Windows account being tested.'
}

Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

public static class HelloTestWindows
{
    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    private static extern bool QuerySession(IntPtr server, int session, int kind, out IntPtr buffer, out uint bytes);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr buffer);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr window);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string format);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr data);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr data);

    public static bool IsLocked(int session)
    {
        const int infoEx = 25;
        if (!QuerySession(IntPtr.Zero, session, infoEx, out var buffer, out var bytes))
            throw new Win32Exception();
        try
        {
            // WTSINFOEX_LEVEL1 starts at byte 8 on x64. SessionFlags is its third field.
            if (bytes < 20 || Marshal.ReadInt32(buffer) != 1 || Marshal.ReadInt32(buffer, 8) != session)
                throw new InvalidOperationException("Could not read the lock state of the current Windows session.");
            return Marshal.ReadInt32(buffer, 16) == 0;
        }
        finally { WTSFreeMemory(buffer); }
    }

    public static void VerifyAndClearCopy(IntPtr owner, string expected)
    {
        if (GetClipboardOwner() != owner)
            throw new InvalidOperationException("The test application does not own the clipboard.");
        if (!OpenClipboard(IntPtr.Zero))
            throw new Win32Exception();
        try
        {
            if (GetClipboardOwner() != owner)
                throw new InvalidOperationException("Clipboard ownership changed during the test.");
            const uint unicodeText = 13;
            var data = GetClipboardData(unicodeText);
            var pointer = data == IntPtr.Zero ? IntPtr.Zero : GlobalLock(data);
            if (pointer == IntPtr.Zero)
                throw new InvalidOperationException("The copy has no Unicode text.");
            try
            {
                if (Marshal.PtrToStringUni(pointer) != expected)
                    throw new InvalidOperationException("The copied text differs from the synthetic password.");
            }
            finally { GlobalUnlock(data); }
            var exclusion = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
            var excluded = exclusion != 0 && GetClipboardData(exclusion) != IntPtr.Zero;
            if (!EmptyClipboard())
                throw new Win32Exception();
            if (!excluded)
                throw new InvalidOperationException("The copy has no Windows clipboard history and sync exclusion format.");
        }
        finally { CloseClipboard(); }
    }
}
'@

$sessionId = (Get-Process -Id $PID).SessionId
if ([HelloTestWindows]::IsLocked($sessionId) -ne [bool]$WhileLocked) {
    throw 'Use -WhileLocked for a locked session. For interactive approval, unlock Windows first.'
}
$exe = (Resolve-Path -LiteralPath $Executable).Path
$id = [Guid]::NewGuid()
$synthetic = 'Fixture 口令 ' + [Guid]::NewGuid().ToString('N') + ' '
$profile = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot "../artifacts/hello-test-$($id.ToString('N'))")).FullName
$config = Join-Path $profile 'connections.json'
$export = Join-Path $profile 'connections-with-passwords.json'
$dataDirectory = $env:MODERNREMOTE_DATA_DIR
$platform = $env:AWAUI_PLATFORM
$app = $null

function Get-Element([string]$name) {
    $root = [Windows.Automation.AutomationElement]::FromHandle($window)
    $match = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
    $root.FindFirst('Descendants', $match)
}

function Wait-For([scriptblock]$condition, [string]$description, [int]$seconds = 12) {
    $deadline = [DateTime]::UtcNow.AddSeconds($seconds)
    while ($true) {
        try { if (& $condition) { return } }
        catch [Windows.Automation.ElementNotAvailableException] { }
        if ($app.HasExited) { throw "The test app exited while waiting for $description." }
        if ([DateTime]::UtcNow -ge $deadline) { throw "Timed out waiting for $description." }
        Start-Sleep -Milliseconds 150
    }
}

function Invoke-Button([string]$name) {
    Wait-For { ($button = Get-Element $name) -and $button.Current.IsEnabled } $name
    $element = Get-Element $name
    $pattern = $null
    if ($element.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) { $pattern.Invoke(); return }
    if ($element.TryGetCurrentPattern([Windows.Automation.TogglePattern]::Pattern, [ref]$pattern)) { $pattern.Toggle(); return }
    throw "The test control $name exposes neither Invoke nor Toggle."
}

function Set-Field([string]$name, [string]$value) {
    Wait-For { Get-Element $name } $name
    (Get-Element $name).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($value)
}

function Assert-Hidden {
    if (Is-PasswordVisible) { throw 'The synthetic password is visible before or after a consent request that should keep it hidden.' }
}

function Is-PasswordVisible {
    (Get-Element $synthetic) -or (Get-Element $synthetic.TrimEnd())
}

function Get-GateStatus {
    foreach ($label in @(
        '等待 Windows Hello 验证…', '当前无法使用 Windows Hello 验证。', '已取消 Windows Hello 验证。',
        '请在 Windows 登录选项中设置 Windows Hello。', '系统策略禁止使用 Windows Hello 验证。',
        'Windows Hello 正忙，请稍后再试。', 'Windows Hello 验证次数已用完。', 'Windows Hello 报告当前没有可用的验证设备。'
    )) {
        if (Get-Element $label) { return $label }
    }
    $root = [Windows.Automation.AutomationElement]::FromHandle($window)
    $root.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) |
        ForEach-Object { $_.Current.Name } | Where-Object { $_ -match '^Windows Hello (验证失败|已通过，.+失败)（' } | Select-Object -First 1
}

function Wait-ForGateOutcome([scriptblock]$success, [string]$description) {
    Wait-For {
        if (& $success) { return $true }
        $status = Get-GateStatus
        if ($status -and $status -ne '等待 Windows Hello 验证…') { throw "${description} · $status" }
        return $false
    } $description 90
}

function Test-AbandonedRequest([string]$button) {
    if (-not [HelloTestWindows]::IsLocked($sessionId)) { throw 'The session unlocked during the locked-session check.' }
    Invoke-Button $button
    Wait-For { Get-GateStatus } 'a pending or denied system request'
    Write-Output "$button · $(Get-GateStatus)"
    Assert-Hidden
    if (Get-Element '密码已复制。') { throw 'The app reported copying without approval.' }
    Invoke-Button '取消'
    Wait-For { -not (Get-Element '连接属性') } 'the discarded properties dialog'
    Invoke-Button 'Windows Hello Fixture的更多操作'
    Invoke-Button '编辑'
    Wait-For { ($view = Get-Element '查看') -and $view.Current.IsEnabled } 'the verification controls after reopening'
    Assert-Hidden
}

try {
    $env:MODERNREMOTE_DATA_DIR = $profile
    $env:AWAUI_PLATFORM = $null
    $app = Start-Process -FilePath $exe -PassThru
    Wait-For { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'the credential test app'
    $window = $app.MainWindowHandle
    Invoke-Button '添加连接、目录或临时连接'
    Invoke-Button '新建连接'
    Set-Field '显示名称' 'Windows Hello Fixture'
    Invoke-Button '记住新密码'
    Set-Field '新密码将保存到 Windows 凭据管理器' $synthetic
    Invoke-Button '保存'
    Wait-For { (Test-Path -LiteralPath $config) -and -not (Get-Element '保存') } 'the saved credential'
    $settings = Get-Content -LiteralPath $config -Raw | ConvertFrom-Json
    if (-not $settings.Entries[0].Credential -or ($settings | ConvertTo-Json -Depth 10).Contains($synthetic)) {
        throw 'The connection did not store the expected Windows credential reference.'
    }
    if ($ExportOnly) {
        $storedConfig = [IO.File]::ReadAllText($config)
        Invoke-Button '导出'
        Set-Field 'JSON 文件的完整路径' $export
        Invoke-Button '包含明文密码'
        Write-Host '请取消这次明文导出的 Windows Hello 弹窗。'
        Invoke-Button '验证并导出'
        Wait-ForGateOutcome { Get-Element '已取消 Windows Hello 验证。' } 'canceled plaintext export'
        if (Test-Path -LiteralPath $export) { throw 'Canceled export created a file.' }

        Write-Host '请在第二次系统弹窗中输入 PIN 批准导出。'
        Invoke-Button '验证并导出'
        Wait-ForGateOutcome { (Test-Path -LiteralPath $export) -and (Get-Element '已导出连接及明文密码。') } 'approved plaintext export'
        $contents = Get-Content -LiteralPath $export -Raw | ConvertFrom-Json
        if ($contents.Format -ne 'ModernRemote.PlaintextBackup.v1' -or $contents.Passwords.Count -ne 1 -or
            $contents.Passwords[0].EntryId -ne $settings.Entries[0].Id -or $contents.Passwords[0].Password -cne $synthetic) {
            throw 'The approved backup did not contain the matching fixture password.'
        }
        if ([IO.File]::ReadAllText($config) -cne $storedConfig) { throw 'The plaintext export modified the active workspace profile.' }
        Write-Output 'PASS Windows Hello cancellation wrote no file; one PIN approval exported the exact synthetic password'
        return
    }
    Invoke-Button 'Windows Hello Fixture的更多操作'
    Invoke-Button '编辑'
    Assert-Hidden

    if ($WhileLocked) {
        Test-AbandonedRequest '查看'
        Test-AbandonedRequest '复制'
        Write-Output 'PASS the locked session kept the synthetic password hidden and recovered both controls after abandoning the requests'
    } else {
        Write-Host '请在 Windows Hello 弹窗中取消这次查看。'
        Invoke-Button '查看'
        Wait-ForGateOutcome { Get-Element '已取消 Windows Hello 验证。' } 'operator cancellation in Windows Hello'
        Assert-Hidden
        if ($IncludeClipboard) {
            $before = [HelloTestWindows]::GetClipboardSequenceNumber()
            Write-Host '请取消这次复制。'
            Invoke-Button '复制'
            Wait-ForGateOutcome { Get-Element '已取消 Windows Hello 验证。' } 'operator cancellation before copying'
            if ($before -ne [HelloTestWindows]::GetClipboardSequenceNumber()) { throw 'The clipboard changed during the canceled copy.' }
        }
        Write-Host '请在 Windows Hello 弹窗中用 PIN 完成这次查看。'
        Invoke-Button '查看'
        Wait-ForGateOutcome { Is-PasswordVisible } 'the synthetic password revealed after Windows Hello approval'
        Wait-For { Get-Element '密码已隐藏。' } 'the reveal timeout' 20
        Assert-Hidden
        Write-Output 'PASS Windows Hello cancellation, approved reveal and automatic concealment'

        if ($IncludeClipboard) {
            Invoke-Button '复制'
            Wait-ForGateOutcome { Get-Element '密码已复制。' } 'a copy reusing the approved verification'
            [HelloTestWindows]::VerifyAndClearCopy($window, $synthetic)
            Assert-Hidden
            Write-Output 'PASS canceling copy left the clipboard unchanged. Copy reused verification and contained the expected text and exclusion format.'
        }
    }

    Invoke-Button '取消'
    Invoke-Button '关闭窗口'
    if (-not $app.WaitForExit(10000)) { throw 'The credential test app did not close.' }
} finally {
    if (Test-Path -LiteralPath $export) { Remove-Item -LiteralPath $export }
    if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id -ErrorAction SilentlyContinue }
    $env:MODERNREMOTE_DATA_DIR = $dataDirectory
    $env:AWAUI_PLATFORM = $platform
    if (Test-Path -LiteralPath $config) {
        $entry = (Get-Content -LiteralPath $config -Raw | ConvertFrom-Json).Entries | Select-Object -First 1
        if ($entry.Credential -and $entry.Name -eq 'Windows Hello Fixture') {
            $vaultName = "ModernRemote/$(([Guid]$entry.Credential).ToString('N'))"
            & cmdkey.exe "/delete:$vaultName" | Out-Null
        }
    }
}
