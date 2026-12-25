param(
    [Parameter(Mandatory)]
    [string]$Executable,
    [ValidateSet('Always', 'Detect')]
    [string]$GatewayMode = 'Always',
    [switch]$WaitForDismissal
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class GatewayShutdownNative
{
    [DllImport("user32.dll", ExactSpelling = true)]
    public static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
'@

function Wait-For([scriptblock]$condition, [string]$description) {
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while (-not (& $condition)) {
        if ([DateTime]::UtcNow -gt $deadline) { throw "Timed out waiting for $description" }
        Start-Sleep -Milliseconds 100
    }
}

function Reserve-Port([Net.IPAddress]$address, [int]$port) {
    $socket = [Net.Sockets.Socket]::new('InterNetwork', 'Stream', 'Tcp')
    try {
        $socket.ExclusiveAddressUse = $true
        $socket.Bind([Net.IPEndPoint]::new($address, $port))
        return $socket
    } catch {
        $socket.Dispose()
        throw
    }
}

$exe = (Resolve-Path -LiteralPath $Executable).Path
$artifactRoot = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot '../artifacts')
$profileDirectory = Join-Path $artifactRoot.FullName ("gateway-shutdown-" + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $profileDirectory
$previousDataDirectory = $env:MODERNREMOTE_DATA_DIR
$app = $gatewayPort = $targetPort = $null

try {
    $gatewayAddress = [Net.IPAddress]::Parse('127.0.0.2')
    $gatewayPort = Reserve-Port $gatewayAddress 443
    $targetPort = Reserve-Port ([Net.IPAddress]::Loopback) 0
    @{
        Entries = @(@{
            Id = [Guid]::NewGuid()
            Name = 'Gateway shutdown fixture'
            Protocol = 'RDP'
            Host = '127.0.0.1'
            Port = $targetPort.LocalEndPoint.Port
            User = 'probe'
            Gateway = $gatewayAddress.ToString()
            GatewayMode = $GatewayMode
        })
    } | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 (Join-Path $profileDirectory 'connections.json')

    $env:MODERNREMOTE_DATA_DIR = $profileDirectory
    $app = Start-Process -FilePath $exe -PassThru
    Wait-For { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'the test application'
    $window = $app.MainWindowHandle
    $element = [Windows.Automation.AutomationElement]::FromHandle($window)
    $trigger = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'Gateway shutdown fixture的更多操作')
    Wait-For { $element.FindFirst('Descendants', $trigger) } 'the test connection menu'
    $element.FindFirst('Descendants', $trigger).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $name = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, '打开')
    Wait-For { $element.FindFirst('Descendants', $name) } 'the test connection'
    $element.FindFirst('Descendants', $name).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-For { -not [GatewayShutdownNative]::IsWindowEnabled($window) } 'Windows to open the gateway authentication prompt'
    if (-not [GatewayShutdownNative]::PostMessageW($window, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)) {
        throw [ComponentModel.Win32Exception]::new([Runtime.InteropServices.Marshal]::GetLastWin32Error())
    }
    $notice = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::NameProperty, '关闭将在 Windows 的远程桌面验证结束后继续。')
    Wait-For { $element.FindFirst('Descendants', $notice) } 'the deferred close notice'
    $app.Refresh()
    if ($app.MainWindowHandle -ne $window) { throw 'The credential prompt lost its owning window during close' }
    Write-Output "PASS close remains queued while the native credential prompt owns the window ($GatewayMode)"

    if ($WaitForDismissal) {
        Write-Output 'Cancel the Windows gateway prompt in the test window to verify process exit.'
        if (-not $app.WaitForExit(150000)) { throw 'The test application is still running after the wait for prompt dismissal' }
        if ($app.ExitCode -ne 0) { throw "The test application exited with code $($app.ExitCode)" }
        Write-Output 'PASS the process exited after Windows closed the credential prompt'
    }
} finally {
    if ($null -ne $app -and -not $app.HasExited) { Stop-Process -Id $app.Id }
    if ($null -ne $gatewayPort) { $gatewayPort.Dispose() }
    if ($null -ne $targetPort) { $targetPort.Dispose() }
    $env:MODERNREMOTE_DATA_DIR = $previousDataDirectory
}
