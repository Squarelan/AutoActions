# Default invocation prints a plan. Opt in with -NativeOnly or -Publish.
[CmdletBinding(DefaultParameterSetName = 'Plan')]
param(
    [ValidateNotNullOrEmpty()]
    [ValidateSet('x64', 'x86')]
    [string[]] $Platforms = @('x64', 'x86'),
    [string] $OutputRoot,
    [ValidatePattern('^v[0-9]{3}$')]
    [string] $PlatformToolset = 'v143',
    [Parameter(Mandatory = $true, ParameterSetName = 'Publish')]
    [switch] $Publish,
    [Parameter(Mandatory = $true, ParameterSetName = 'NativeOnly')]
    [switch] $NativeOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [System.IO.Path]::GetFullPath($PSScriptRoot)
$Platforms = @($Platforms | ForEach-Object { $_.ToLowerInvariant() } | Select-Object -Unique)
if ([string]::IsNullOrWhiteSpace($OutputRoot)) { $OutputRoot = Join-Path $repoRoot 'Releases' }
elseif ($OutputRoot -match '^[A-Za-z]:($|[^\\/])|^[\\/][^\\/]') { throw 'Use a fully qualified or repository-relative OutputRoot.' }
elseif (-not [System.IO.Path]::IsPathRooted($OutputRoot)) { $OutputRoot = Join-Path $repoRoot $OutputRoot }
$OutputRoot = [System.IO.Path]::GetFullPath($OutputRoot)
$layoutScript = Join-Path $repoRoot 'scripts\verify_release_layout.ps1'
$assemblyInfo = Join-Path $repoRoot 'Source\AutoActions\Properties\AssemblyInfo.cs'
$assemblyInfoText = [System.IO.File]::ReadAllText($assemblyInfo)
$match = [regex]::Match($assemblyInfoText, 'AssemblyFileVersion\("([0-9]+\.[0-9]+\.[0-9]+)')
if (-not $match.Success) { throw "Cannot read AssemblyFileVersion from $assemblyInfo" }
$version = $match.Groups[1].Value
$asmMatch = [regex]::Match($assemblyInfoText, 'AssemblyVersion\("([0-9]+\.[0-9]+\.[0-9]+)')
if (-not $asmMatch.Success -or $asmMatch.Groups[1].Value -ne $version) {
    throw "AssemblyVersion ($($asmMatch.Groups[1].Value)) does not match AssemblyFileVersion ($version) in $assemblyInfo"
}
Write-Host "Repository: $repoRoot"
Write-Host "Version: $version; platforms: $($Platforms -join ', '); toolset: $PlatformToolset; output: $OutputRoot"
if (-not $Publish -and -not $NativeOnly) {
    Write-Host 'Plan only: no build, publish, copy, or cleanup was executed.'
    Write-Host 'Use -NativeOnly -Platforms x64 -OutputRoot <temporary directory> for native validation.'
    Write-Host 'Use -Publish explicitly for the native -> self-contained publish -> layout -> ZIP pipeline.'
    return
}
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) { throw 'Windows is required for the native C++ build.' }
if (-not (Test-Path -LiteralPath $layoutScript -PathType Leaf)) { throw "Missing layout verifier: $layoutScript" }

function Find-NativeMSBuild {
    param([string] $Toolset, [string[]] $RequestedPlatforms)
    $needX64 = $RequestedPlatforms -contains 'x64'
    $needX86 = $RequestedPlatforms -contains 'x86'
    $programFiles = [Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFilesX86)
    $vswhere = Join-Path $programFiles 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path -LiteralPath $vswhere -PathType Leaf)) { throw 'vswhere.exe was not found; cannot locate the installed Visual Studio toolchain.' }
    $installations = @(& $vswhere -products '*' -version '[17.0,)' -requires Microsoft.Component.MSBuild -property installationPath)
    if ($LASTEXITCODE -ne 0) { throw "vswhere failed with exit code $LASTEXITCODE" }
    foreach ($installation in $installations) {
        if ([string]::IsNullOrWhiteSpace($installation)) { continue }
        $installation = $installation.Trim()
        $vcRoot = Join-Path $installation 'MSBuild\Microsoft\VC'
        if (-not (Test-Path -LiteralPath $vcRoot -PathType Container)) { continue }
        $matchingTargets = @(Get-ChildItem -LiteralPath $vcRoot -Directory | Where-Object {
            ((-not $needX64) -or (Test-Path -LiteralPath (Join-Path $_.FullName "Platforms\x64\PlatformToolsets\$Toolset\Toolset.props") -PathType Leaf)) -and
            ((-not $needX86) -or (Test-Path -LiteralPath (Join-Path $_.FullName "Platforms\Win32\PlatformToolsets\$Toolset\Toolset.props") -PathType Leaf))
        })
        if ($matchingTargets.Count -eq 0) { continue }
        $auxiliary = Join-Path $installation 'VC\Auxiliary\Build'
        $versionFile = Join-Path $auxiliary "Microsoft.VCToolsVersion.$Toolset.default.txt"
        if (-not (Test-Path -LiteralPath $versionFile -PathType Leaf)) {
            $versionFile = Join-Path $auxiliary 'Microsoft.VCToolsVersion.default.txt'
        }
        if (-not (Test-Path -LiteralPath $versionFile -PathType Leaf)) { continue }
        $toolsVersion = [System.IO.File]::ReadAllText($versionFile).Trim()
        $compilerRoot = Join-Path $installation "VC\Tools\MSVC\$toolsVersion\bin\Hostx64"
        if (($needX64 -and -not (Test-Path -LiteralPath (Join-Path $compilerRoot 'x64\cl.exe') -PathType Leaf)) -or
                ($needX86 -and -not (Test-Path -LiteralPath (Join-Path $compilerRoot 'x86\cl.exe') -PathType Leaf))) { continue }
        foreach ($relative in @('MSBuild\Current\Bin\amd64\MSBuild.exe', 'MSBuild\Current\Bin\MSBuild.exe')) {
            $candidate = Join-Path $installation $relative
            if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                Write-Host "Using requested toolset $Toolset (MSVC $toolsVersion) from $installation"
                return $candidate
            }
        }
    }
    throw "No installed MSBuild/C++ toolchain matches $Toolset. Select an already installed -PlatformToolset explicitly; nothing is installed automatically."
}

function Invoke-BuildTool {
    param([string] $FilePath, [string[]] $Arguments)
    Write-Host ("Running {0} {1}" -f $FilePath, ($Arguments -join ' '))
    $start = [System.Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $FilePath
    $start.WorkingDirectory = $repoRoot
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $quoted = foreach ($argument in $Arguments) {
        '"' + [regex]::Replace([regex]::Replace($argument, '(\\*)"', '$1$1\"'), '(\\+)$', '$1$1') + '"'
    }
    $start.Arguments = $quoted -join ' '
    # PATH/Path duplicates can break MSBuild. Normalize this child only, not the parent environment.
    $normalized = [System.Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in [Environment]::GetEnvironmentVariables([EnvironmentVariableTarget]::Process).GetEnumerator()) {
        $key = [string]$entry.Key
        if (-not $key.StartsWith('=')) { $normalized[$key] = [string]$entry.Value }
    }
    if ($null -ne $start.PSObject.Properties['Environment']) { $childEnvironment = $start.Environment }
    else { $childEnvironment = $start.EnvironmentVariables }
    $childEnvironment.Clear()
    foreach ($entry in $normalized.GetEnumerator()) { $childEnvironment[$entry.Key] = $entry.Value }
    $process = [System.Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw "Could not start $FilePath" }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $process.WaitForExit()
        $output = $stdout.GetAwaiter().GetResult()
        $errors = $stderr.GetAwaiter().GetResult()
        if ($output) { Write-Host $output }
        if ($errors) { Write-Host $errors }
        if ($process.ExitCode -ne 0) { throw "$FilePath failed with exit code $($process.ExitCode)" }
    }
    finally { $process.Dispose() }
}

function Copy-UpdaterPayload {
    param([string] $UpdaterPath, [string] $ApplicationPath)
    $sourceRoot = [IO.Path]::GetFullPath($UpdaterPath).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $targetRoot = [IO.Path]::GetFullPath($ApplicationPath).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    foreach ($item in Get-ChildItem -LiteralPath $UpdaterPath -File -Recurse -Force) {
        $relative = $item.FullName.Substring($sourceRoot.Length)
        $target = [IO.Path]::GetFullPath((Join-Path $ApplicationPath $relative))
        if (-not $target.StartsWith($targetRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Updater merge escaped its staging directory.' }
        $updaterOwned = $item.Name.StartsWith('AutoActions.Updater.', [StringComparison]::OrdinalIgnoreCase)
        if ($updaterOwned -or -not (Test-Path -LiteralPath $target)) {
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
            Copy-Item -LiteralPath $item.FullName -Destination $target -Force
        }
    }
}

function Remove-StagedPath {
    param([string] $LiteralPath, [string] $StageRoot)
    if (-not (Test-Path -LiteralPath $LiteralPath)) { return }
    $root = [System.IO.Path]::GetFullPath((Resolve-Path -LiteralPath $StageRoot).ProviderPath).TrimEnd([char[]]'\/')
    $target = [System.IO.Path]::GetFullPath((Resolve-Path -LiteralPath $LiteralPath).ProviderPath)
    $prefix = $root + [System.IO.Path]::DirectorySeparatorChar
    if ([System.IO.Path]::GetFileName($root) -notmatch '^AutoActions-stage-[0-9a-f]{32}$' -or
            ($target -ne $root -and -not $target.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase))) {
        throw "Refusing cleanup outside the owned absolute staging root: $target"
    }
    # Never follow a junction/symlink while checking or recursively deleting staging.
    $pending = [System.Collections.Generic.Stack[string]]::new()
    $pending.Push($target)
    while ($pending.Count -gt 0) {
        $item = Get-Item -LiteralPath ($pending.Pop()) -Force
        if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Refusing cleanup through a reparse point: $($item.FullName)"
        }
        if ($item.PSIsContainer) {
            foreach ($child in Get-ChildItem -LiteralPath $item.FullName -Force) { $pending.Push($child.FullName) }
        }
    }
    Remove-Item -LiteralPath $target -Recurse -Force
}

$destinations = @{}
foreach ($platform in $Platforms) {
    $relative = if ($NativeOnly) { "Native_$platform\HDRController.dll" } else { "Release_AutoActions_$($version)_$platform.zip" }
    $destinations[$platform] = Join-Path $OutputRoot $relative
    if (Test-Path -LiteralPath $destinations[$platform]) {
        throw "Refusing to overwrite an existing artifact: $($destinations[$platform]). Choose another OutputRoot."
    }
}
$msbuild = Find-NativeMSBuild -Toolset $PlatformToolset -RequestedPlatforms $Platforms
$dotnet = if ($Publish) { (Get-Command dotnet -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source } else { $null }
$tempRoot = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
$stageRoot = [System.IO.Path]::GetFullPath((Join-Path $tempRoot ('AutoActions-stage-' + [Guid]::NewGuid().ToString('N'))))
if (-not $stageRoot.StartsWith($tempRoot.TrimEnd([char[]]'\/') + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Invalid staging root.'
}
New-Item -ItemType Directory -Path $stageRoot -ErrorAction Stop | Out-Null
Write-Host "Owned temporary staging root: $stageRoot"
$locationPushed = $false
try {
    Push-Location -LiteralPath $repoRoot
    $locationPushed = $true
    if ($Publish) { & (Join-Path $repoRoot 'scripts/merge_xaml_resources.ps1') }
    $nativeProject = Join-Path $repoRoot 'Source\HDRController\HDRController\HDRController.vcxproj'
    $nativeDlls = @{}
    $artifacts = [System.Collections.Generic.List[object]]::new()

    # Finish every requested native architecture before any managed publish starts.
    foreach ($platform in $Platforms) {
        $nativePlatform = if ($platform -eq 'x86') { 'Win32' } else { 'x64' }
        $nativeOut = Join-Path $stageRoot "native-build\$platform\out"
        $nativeObj = Join-Path $stageRoot "native-build\$platform\obj"
        $nativeCopy = Join-Path $stageRoot "native-copy\$platform\HDRController.dll"
        [System.IO.Directory]::CreateDirectory($nativeOut) | Out-Null
        [System.IO.Directory]::CreateDirectory($nativeObj) | Out-Null
        [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($nativeCopy)) | Out-Null
        $arguments = @($nativeProject, '/nologo', '/m:1', '/nr:false', '/t:Build', '/p:Configuration=Release',
            "/p:Platform=$nativePlatform", "/p:PlatformToolset=$PlatformToolset", '/p:PreferredToolArchitecture=x64',
            ('/p:OutDir=' + $nativeOut.Replace('\', '/') + '/'),
            ('/p:IntDir=' + $nativeObj.Replace('\', '/') + '/'),
            ('/p:SolutionDir=' + (Join-Path $repoRoot 'Source\HDRController').Replace('\', '/') + '/'))
        Invoke-BuildTool $msbuild $arguments
        Copy-Item -LiteralPath (Join-Path $nativeOut 'HDRController.dll') -Destination $nativeCopy
        & $layoutScript -ReleasePath $nativeCopy -Platform $platform -NativeOnly | Out-Host
        $nativeDlls[$platform] = $nativeCopy
        if ($NativeOnly) { $artifacts.Add([pscustomobject]@{ Source = $nativeCopy; Destination = $destinations[$platform] }) }
    }

    if ($Publish) {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        foreach ($platform in $Platforms) {
            $payload = Join-Path $stageRoot "payload\$platform"
            $updaterPayload = Join-Path $stageRoot "updater-publish\$platform"
            foreach ($projectName in @('AutoActions', 'AutoActions.Updater')) {
                $project = Join-Path $repoRoot "Source\$projectName\$projectName.csproj"
                $publishPath = if ($projectName -eq 'AutoActions') { $payload } else { $updaterPayload }
                $managedArtifacts = Join-Path $stageRoot "managed\$platform\$projectName"
                $managedOut = Join-Path $managedArtifacts 'bin'
                $arguments = @('publish', $project, '-c', 'Release', '-r', "win-$platform", '--self-contained', 'true',
                    '--disable-build-servers', '--artifacts-path', $managedArtifacts, '-o', $publishPath,
                    "-p:Platform=$platform", '-p:SkipLegacyBuildSteps=true',
                    ('-p:OutputPath=' + $managedOut.Replace('\', '/') + '/'),
                    ('-p:OutDir=' + $managedOut.Replace('\', '/') + '/'))
                Invoke-BuildTool $dotnet $arguments
            }
            Copy-UpdaterPayload -UpdaterPath $updaterPayload -ApplicationPath $payload
            $copiedNative = Join-Path $payload 'HDRController.dll'
            Copy-Item -LiteralPath $nativeDlls[$platform] -Destination $copiedNative -Force
            & $layoutScript -ReleasePath $copiedNative -Platform $platform -NativeOnly | Out-Host
            $privateItems = @(& $layoutScript -ReleasePath $payload -Platform $platform -ListUserData)
            foreach ($item in ($privateItems | Sort-Object { $_.FullName.Length } -Descending)) {
                Remove-StagedPath -LiteralPath $item.FullName -StageRoot $stageRoot
            }
            & $layoutScript -ReleasePath $payload -Platform $platform | Out-Host
            $zip = Join-Path $stageRoot ([System.IO.Path]::GetFileName($destinations[$platform]))
            [System.IO.Compression.ZipFile]::CreateFromDirectory($payload, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
            & $layoutScript -ReleasePath $zip -Platform $platform | Out-Host
            $artifacts.Add([pscustomobject]@{ Source = $zip; Destination = $destinations[$platform] })
        }
    }

    # Copy only verified new artifacts; never overwrite/delete a user's Releases.
    foreach ($artifact in $artifacts) {
        [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($artifact.Destination)) | Out-Null
        [System.IO.File]::Copy($artifact.Source, $artifact.Destination, $false)
        Write-Host "Created $($artifact.Destination)" -ForegroundColor Green
    }
}
finally {
    if ($locationPushed) { Pop-Location }
    try { Remove-StagedPath -LiteralPath $stageRoot -StageRoot $stageRoot }
    catch { Write-Warning "Staging was retained at $stageRoot because safe cleanup failed: $($_.Exception.Message)" }
}
