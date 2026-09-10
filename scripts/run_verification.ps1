#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('x64', 'x86')][string[]]$Platforms = @('x64'),
    [ValidateSet('Debug', 'Release')][string[]]$Configurations = @('Release'),
    [string]$OutputRoot,
    [string]$PackageCache,
    [switch]$Offline,
    [switch]$BuildOnly,
    [switch]$CheckLocalization
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$project = Join-Path $repo 'tests/AutoActions.RegressionTests/AutoActions.RegressionTests.csproj'
if (-not $OutputRoot) {
    $OutputRoot = Join-Path ([IO.Path]::GetTempPath()) ('AutoActions-verification-' + [Guid]::NewGuid().ToString('N'))
}
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
if ($OutputRoot -eq [IO.Path]::GetPathRoot($OutputRoot) -or $OutputRoot.TrimEnd('\', '/') -eq $repo.TrimEnd('\', '/')) {
    throw 'Use a dedicated verification output directory, not a drive or repository root.'
}
if ($Offline -and (-not $PackageCache -or -not (Test-Path -LiteralPath $PackageCache -PathType Container))) {
    throw '-Offline requires an existing -PackageCache directory.'
}
New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null
$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
$results = [System.Collections.Generic.List[object]]::new()
Push-Location $repo
try {
    & (Join-Path $PSScriptRoot 'merge_xaml_resources.ps1')
    & (Join-Path $PSScriptRoot 'test_fluent_contract.ps1')
    & (Join-Path $PSScriptRoot 'test_updater_ui_contract.ps1')
    & (Join-Path $PSScriptRoot 'test_icon_assets.ps1')
    & (Join-Path $PSScriptRoot 'verify_action_safety.ps1')
    & (Join-Path $PSScriptRoot 'test_release_layout.ps1')
    & (Join-Path $PSScriptRoot 'test_runtime_merge.ps1')
    if ($CheckLocalization) { & (Join-Path $PSScriptRoot 'test_localization.ps1') }
    foreach ($platform in $Platforms) {
        foreach ($configuration in $Configurations) {
            $area = Join-Path $OutputRoot "$platform/$configuration"
            $bin = (Join-Path $area 'bin') + [IO.Path]::DirectorySeparatorChar
            $properties = @(
                "-p:Platform=$platform", "-p:Configuration=$configuration", '-p:SkipLegacyBuildSteps=true',
                '-p:UseArtifactsOutput=true', "-p:ArtifactsPath=$(Join-Path $area 'artifacts')", "-p:OutputPath=$bin"
            )
            $restore = @('restore', $project) + $properties
            if ($PackageCache) { $restore += @('--packages', [IO.Path]::GetFullPath($PackageCache)) }
            if ($Offline) { $restore += @('--source', [IO.Path]::GetFullPath($PackageCache)) }
            & $dotnet @restore
            if ($LASTEXITCODE -ne 0) { throw "Restore failed for $platform/$configuration." }
            & $dotnet build $project --no-restore @properties -v:minimal
            if ($LASTEXITCODE -ne 0) { throw "Build failed for $platform/$configuration." }
            $testLog = Join-Path $area 'regression.log'
            if (-not $BuildOnly) {
                $hostPath = $dotnet
                if ($platform -eq 'x86') {
                    $hostPath = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'dotnet/dotnet.exe'
                    if (-not (Test-Path -LiteralPath $hostPath -PathType Leaf)) {
                        throw 'Running x86 tests requires the x86 .NET 10 Desktop Runtime; -BuildOnly only checks compilation.'
                    }
                }
                & $hostPath (Join-Path $bin 'AutoActions.RegressionTests.dll') *> $testLog
                $testExitCode = $LASTEXITCODE
                Get-Content -LiteralPath $testLog
                if ($testExitCode -ne 0) { throw "Regression tests failed for $platform/$configuration. See $testLog" }
            }
            $results.Add([pscustomobject]@{
                Platform = $platform; Configuration = $configuration; Build = 'passed'
                Tests = $(if ($BuildOnly) { 'not-run' } else { 'passed' }); Log = $testLog
            })
        }
    }
    $results | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $OutputRoot 'verification.json') -Encoding utf8
    Write-Host "Verification output: $OutputRoot"
}
finally { Pop-Location }
