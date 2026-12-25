#Requires -Version 7.2

[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [ValidatePattern('\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Build this Windows NativeAOT package on Windows with the Visual Studio C++ tools installed.' }

$repository = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repository 'artifacts' }
$output = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$output = [IO.Path]::TrimEndingDirectorySeparator((Resolve-Path -LiteralPath $output).ProviderPath)
$stage = (New-Item -ItemType Directory -Path (Join-Path $output ('.modernremote-package-' + [Guid]::NewGuid().ToString('N')))).FullName
$zipName = if ($Version) { "ModernRemote-$Version-win-x64.zip" } else { 'ModernRemote-win-x64-validation.zip' }

Push-Location -LiteralPath $repository
try {
    $payload = (New-Item -ItemType Directory -Path (Join-Path $stage 'payload')).FullName
    $project = Join-Path $repository 'src/ModernRemote.Windows/ModernRemote.Windows.csproj'
    $build = Join-Path $stage 'build'
    $publishArgs = @($project, '-c', 'Release', '-r', 'win-x64', '-p:PublishAot=true', '--artifacts-path', $build)
    if ($Version) { $publishArgs += "-p:Version=$Version" }
    & dotnet publish @publishArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

    $executables = @(Get-ChildItem -LiteralPath (Join-Path $build 'publish') -Filter ModernRemote.exe -File -Recurse)
    if ($executables.Count -ne 1) { throw 'Expected one published ModernRemote.exe.' }
    $publish = $executables[0].Directory
    foreach ($file in Get-ChildItem -LiteralPath $publish.FullName -Recurse -File | Where-Object Extension -ne '.pdb') {
        $relativePath = [IO.Path]::GetRelativePath($publish.FullName, $file.FullName)
        $destination = Join-Path $payload $relativePath
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $destination
    }

    $assetsFile = Join-Path $build 'obj/ModernRemote.Windows/project.assets.json'
    $assets = Get-Content -LiteralPath $assetsFile -Raw | ConvertFrom-Json -AsHashtable
    $awaui = $assets.libraries.Keys | Where-Object { $_ -like 'AwAUI.Desktop.Windows/*' } | Select-Object -First 1
    $terminalEngine = $assets.libraries.Keys | Where-Object { $_ -like 'XTerm.NET/*' } | Select-Object -First 1
    $framework = $assets.project.frameworks.Values | Select-Object -First 1
    $runtimeName = 'Microsoft.NETCore.App.Runtime.NativeAOT.win-x64'
    $runtime = $framework.downloadDependencies | Where-Object name -eq $runtimeName | Select-Object -First 1
    if (-not $runtime -or $runtime.version -notmatch '^\[([^,]+),\s*\1\]$') {
        throw 'Could not identify the restored .NET NativeAOT runtime for its license and notices.'
    }
    $runtimeVersion = $Matches[1]
    $runtimePath = "$($runtimeName.ToLowerInvariant())/$runtimeVersion"
    $runtimeDirectory = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ $runtimePath } |
        Where-Object { Test-Path -LiteralPath (Join-Path $_ 'LICENSE.TXT') -PathType Leaf } | Select-Object -First 1
    if (-not $runtimeDirectory) { throw "Could not locate the restored .NET NativeAOT runtime package $runtimeVersion." }

    $notices = Join-Path $payload 'ThirdParty'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'third-party') -Destination $notices -Recurse
    $terminalDirectory = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ $terminalEngine.ToLowerInvariant() } |
        Where-Object { Test-Path -LiteralPath (Join-Path $_ 'LICENSE') -PathType Leaf } | Select-Object -First 1
    if (-not $terminalDirectory) { throw 'Could not locate the restored XTerm.NET license.' }
    Copy-Item -LiteralPath (Join-Path $terminalDirectory 'LICENSE') -Destination (Join-Path $notices 'XTerm.NET-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $terminalDirectory 'THIRD-PARTY-NOTICES.txt') -Destination (Join-Path $notices 'XTerm.NET-THIRD-PARTY-NOTICES.txt')
    Copy-Item -LiteralPath (Join-Path $runtimeDirectory 'LICENSE.TXT') -Destination (Join-Path $notices 'DotNet-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $runtimeDirectory 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $notices 'DotNet-THIRD-PARTY-NOTICES.txt')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WindowsPackage.md') -Destination (Join-Path $payload 'README.md')

    $sdkVersion = & dotnet --version
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the .NET SDK version.' }
    $commit = $null
    $dirty = $null
    if ((Get-Command git -ErrorAction SilentlyContinue) -and (Test-Path -LiteralPath (Join-Path $repository '.git'))) {
        $commit = & git rev-parse HEAD
        if ($LASTEXITCODE -ne 0) { throw 'Could not read the source revision.' }
        $localChanges = & git status --porcelain
        if ($LASTEXITCODE -ne 0) { throw 'Could not read the source worktree status.' }
        $dirty = [bool]$localChanges
    }
    [ordered]@{
        SourceCommit = $commit
        SourceHasLocalChanges = $dirty
        ReleaseVersion = if ($Version) { $Version } else { $null }
        Target = 'win-x64'
        TargetFramework = $framework.targetAlias
        DotNetSdk = $sdkVersion
        NativeAotRuntime = $runtimeVersion
        AwAUI = ($awaui -split '/', 2)[-1]
        TerminalEngine = ($terminalEngine -split '/', 2)[-1]
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $payload 'build-info.json') -Encoding utf8

    $temporaryZip = Join-Path $stage $zipName
    [IO.Compression.ZipFile]::CreateFromDirectory($payload, $temporaryZip)
    $finalZip = Join-Path $output $zipName
    [IO.File]::Move($temporaryZip, $finalZip, $true)
    [pscustomobject]@{
        Path = $finalZip
        Bytes = (Get-Item -LiteralPath $finalZip).Length
        SHA256 = (Get-FileHash -LiteralPath $finalZip -Algorithm SHA256).Hash
    }
} finally {
    Pop-Location
    $resolvedStage = (Resolve-Path -LiteralPath $stage).ProviderPath
    if ([IO.Path]::GetDirectoryName($resolvedStage) -eq $output -and [IO.Path]::GetFileName($resolvedStage) -like '.modernremote-package-*') {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
