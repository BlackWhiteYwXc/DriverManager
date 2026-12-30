param([string]$Repository = '')
$ErrorActionPreference = 'Stop'
if ($Repository -and $Repository -cnotmatch '^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_-][A-Za-z0-9_.-]*$') {
    throw 'Expected -Repository owner/repository'
}
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts'))
$stagingDirectory = Join-Path $artifactsRoot ('setup-' + [Guid]::NewGuid().ToString('N'))
$releaseDirectory = Join-Path $projectRoot 'release'
$appProject = Join-Path $projectRoot 'HardwareHub.csproj'
$setupProject = Join-Path $PSScriptRoot 'HardwareHubInstaller.csproj'
$version = ([xml][IO.File]::ReadAllText($appProject)).Project.PropertyGroup.Version | Where-Object { $_ }
$setupVersion = ([xml][IO.File]::ReadAllText($setupProject)).Project.PropertyGroup.Version | Where-Object { $_ }
if ($version -ne $setupVersion -or $version -notmatch '^\d+\.\d+\.\d+$') {
    throw 'Set matching major.minor.patch versions in both projects.'
}
$setupStub = Join-Path $PSScriptRoot 'bin\Release\net48\驱动管理器-Setup.exe'

New-Item -ItemType Directory -Force $stagingDirectory, $releaseDirectory | Out-Null

try {
    $publishDirectory = Join-Path $stagingDirectory 'publish'
    dotnet publish $appProject -c Release -p:Platform=x64 -r win-x64 `
        -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true `
        -p:EnableMsixTooling=true -p:PublishSingleFile=false `
        -p:SelfContained=true -p:PublishTrimmed=false `
        "-p:UpdateRepository=$Repository" -p:DebugSymbols=false -p:DebugType=None -o $publishDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Driver Manager publish failed.' }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $payload = Join-Path $artifactsRoot 'HardwareHub.zip'
    $archive = Join-Path $stagingDirectory 'HardwareHub.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($publishDirectory, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
    [IO.File]::Copy($archive, $payload, $true)
    dotnet build $setupProject -c Release "-p:PayloadPath=$payload"
    if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }

    $setupExecutable = Join-Path $stagingDirectory '驱动管理器-Setup.exe'
    [IO.File]::Copy($setupStub, $setupExecutable)

    $app = Join-Path $releaseDirectory '驱动管理器'
    $installer = Join-Path $releaseDirectory '驱动管理器-Setup.exe'
    $oldApp = Join-Path $stagingDirectory 'previous'
    if ([IO.Directory]::Exists($app)) { [IO.Directory]::Move($app, $oldApp) }
    try {
        [IO.Directory]::Move($publishDirectory, $app)
        if ([IO.File]::Exists($installer)) { [IO.File]::Replace($setupExecutable, $installer, "$setupExecutable.previous") }
        else { [IO.File]::Move($setupExecutable, $installer) }
    }
    catch {
        if ([IO.Directory]::Exists($app)) { [IO.Directory]::Move($app, $publishDirectory) }
        if ([IO.Directory]::Exists($oldApp)) { [IO.Directory]::Move($oldApp, $app) }
        throw
    }
    Write-Host "Created $app (multi-file, win-x64)"
    Write-Host "Created $installer"
}
finally {
    $resolvedStage = (Resolve-Path -LiteralPath $stagingDirectory).Path
    $stagePrefix = $artifactsRoot + [IO.Path]::DirectorySeparatorChar + 'setup-'
    if ($resolvedStage.StartsWith($stagePrefix, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
