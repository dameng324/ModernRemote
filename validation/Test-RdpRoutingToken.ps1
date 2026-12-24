#Requires -Version 7.2

[CmdletBinding()]
param([Parameter(Mandatory)][string]$Executable)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe = (Resolve-Path -LiteralPath $Executable).Path
$profile = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ('../artifacts/rdp-route-' + [Guid]::NewGuid().ToString('N')))).FullName
$previousDirectory = $env:MODERNREMOTE_DATA_DIR
$previousPlatform = $env:AWAUI_PLATFORM
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$app = $null

function Wait-For([scriptblock]$check, [string]$step) {
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while (-not (& $check)) {
        if ([DateTime]::UtcNow -ge $deadline) { throw "Timed out waiting for $step." }
        Start-Sleep -Milliseconds 150
    }
}

function Find-Buttons([string]$name) {
    $root = [Windows.Automation.AutomationElement]::FromHandle($window)
    $filter = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
    $root.FindAll('Descendants', $filter) | Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::Button }
}

function Read-InitialRoute([Net.Sockets.NetworkStream]$stream) {
    $stream.ReadTimeout = 10000
    $header = [byte[]]::new(4)
    $stream.ReadExactly($header, 0, $header.Length)
    $length = ([int]$header[2] -shl 8) -bor $header[3]
    if ($header[0] -ne 3 -or $length -lt 11 -or $length -gt 260) { throw 'Expected one initial RDP TPKT frame.' }
    $body = [byte[]]::new($length - 4)
    $stream.ReadExactly($body, 0, $body.Length)
    if ($body[1] -ne 0xE0 -or $body[0] -ne $body.Length - 1) { throw 'Expected an X.224 Connection Request.' }
    for ($index = 7; $index -lt $body.Length - 1; $index++) {
        if ($body[$index] -eq 13 -and $body[$index + 1] -eq 10) {
            return [Text.UTF8Encoding]::new($false, $true).GetString($body, 7, $index - 7)
        }
    }
    throw 'No CRLF-terminated routing field is present.'
}

try {
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $cases = @(
        @{ Name = 'Default'; Configured = ''; Expected = 'Cookie: mstshash=fixture' }
        @{ Name = 'Even UTF-8'; Configured = 'tsv://fixture1'; Expected = 'tsv://fixture1' }
        @{ Name = 'Odd UTF-8 with Unicode'; Configured = 'tsv://测试A'; Expected = 'tsv://测试A' }
        @{ Name = 'Maximum configured length'; Configured = 'tsv://' + ('x' * 197); Expected = 'tsv://' + ('x' * 197) }
    )
    $entries = foreach ($case in $cases) {
        @{ Id = [Guid]::NewGuid(); Name = $case.Name; Protocol = 'RDP'; Host = '127.0.0.1'; Port = $port
            User = 'fixture'; RdpLoadBalanceInfo = $case.Configured; RedirectClipboard = $false }
    }
    @{ Entries = @($entries) } | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath (Join-Path $profile 'connections.json') -Encoding utf8
    $env:MODERNREMOTE_DATA_DIR = $profile
    $env:AWAUI_PLATFORM = $null
    $app = Start-Process -FilePath $exe -PassThru
    Wait-For { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'the main window'
    $window = $app.MainWindowHandle
    Wait-For { @(Find-Buttons '打开').Count -eq $cases.Count } 'the synthetic connections'
    for ($index = 0; $index -lt $cases.Count; $index++) {
        $case = $cases[$index]
        $accept = $listener.AcceptTcpClientAsync()
        @(Find-Buttons '打开')[$index].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        if (-not $accept.Wait(12000)) { throw "No loopback RDP connection for $($case.Name)." }
        $client = $accept.GetAwaiter().GetResult()
        try {
            $received = Read-InitialRoute ($client.GetStream())
            if ($received -cne $case.Expected) {
                throw "The initial RDP packet did not contain the expected synthetic route for $($case.Name)."
            }
        } finally { $client.Dispose() }
        Write-Output "PASS $($case.Name), exact UTF-8 routing field in the first packet"
    }
    (Find-Buttons '关闭窗口' | Select-Object -First 1).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    if (-not $app.WaitForExit(10000)) { throw 'ModernRemote did not close after the test.' }
} finally {
    $listener.Stop()
    if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id -ErrorAction SilentlyContinue }
    $env:MODERNREMOTE_DATA_DIR = $previousDirectory
    $env:AWAUI_PLATFORM = $previousPlatform
}
