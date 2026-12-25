#Requires -Version 7.2

[CmdletBinding()]
param(
    [string]$Version = '0.0.0-preview',
    [string]$PuTTYPath,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '../artifacts/release'),
    [string]$CompilerPath
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Build the ModernRemote installer on Windows.' }
if (-not $CompilerPath) {
    $CompilerPath = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    if (-not $CompilerPath) {
        $roots = @(${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs'))
        $CompilerPath = $roots | ForEach-Object {
            Get-ChildItem -Path (Join-Path ([WildcardPattern]::Escape($_)) 'Inno Setup*/ISCC.exe') -File -ErrorAction SilentlyContinue
        } | Select-Object -First 1 -ExpandProperty FullName
    }
}
if (-not $CompilerPath -or -not (Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw 'Install Inno Setup 6 or supply -CompilerPath pointing to ISCC.exe.'
}

$output = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$stage = (New-Item -ItemType Directory -Path (Join-Path $output ('.modernremote-installer-' + [Guid]::NewGuid().ToString('N')))).FullName
$payload = Join-Path $stage 'payload'
$name = "ModernRemote-$Version-win-x64-setup.exe"
try {
    $package = & (Join-Path $PSScriptRoot 'Build-WindowsPackage.ps1') -Version $Version -PuTTYPath $PuTTYPath -OutputDirectory $stage
    Expand-Archive -LiteralPath $package.Path -DestinationPath $payload
    & $CompilerPath /Qp "/DAppVersion=$Version" "/DPayloadDir=$payload" "/O$stage" (Join-Path $PSScriptRoot 'ModernRemote.iss') | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed with exit code $LASTEXITCODE." }
    $installer = Join-Path $output $name
    [IO.File]::Move((Join-Path $stage $name), $installer, $true)
    $hash = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath (Join-Path $output 'SHA256SUMS.txt') -Value "$hash  $name`n" -Encoding ascii -NoNewline
    [pscustomobject]@{ Path = $installer; Bytes = (Get-Item -LiteralPath $installer).Length; SHA256 = $hash }
} finally {
    $resolvedStage = (Resolve-Path -LiteralPath $stage).ProviderPath
    if ([IO.Path]::GetDirectoryName($resolvedStage) -eq $output -and [IO.Path]::GetFileName($resolvedStage) -like '.modernremote-installer-*') {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
