function PublishRelease
{
    param
    (
        [parameter(Mandatory=$true)]
        [String] $rid,

        [parameter(Mandatory=$true)]
        [String] $platform
    )
    process
    {
        # Main app, self-contained: ships its own .NET 10 desktop runtime so the
        # zip runs on machines without any runtime installed (net48 was inbox,
        # modern .NET is not - this keeps the download-and-run experience).
        Write-Host "Publishing main app ($platform, self-contained)" -foregroundcolor green
        dotnet publish .\Source\AutoActions\AutoActions.csproj -c Release -p:Platform=$platform -r $rid --self-contained true -o ".\Source\Release_$platform"
        if ($LASTEXITCODE -ne 0) { throw "$platform main app publish failed (exit code $LASTEXITCODE) - aborting so no stale files get packaged." }

        # The updater must be self-contained as well: it runs on the same machine
        # before any runtime exists system-wide, and it must replace the
        # framework-dependent copy that the main project reference copied over.
        Write-Host "Publishing updater ($platform, self-contained)" -foregroundcolor green
        dotnet publish .\Source\AutoActions.Updater\AutoActions.Updater.csproj -c Release -p:Platform=$platform -r $rid --self-contained true -o ".\Source\Release_$platform"
        if ($LASTEXITCODE -ne 0) { throw "$platform updater publish failed (exit code $LASTEXITCODE) - aborting so no stale files get packaged." }

        $zip = ".\Releases\Release_AutoActions_$($version)_$($platform).zip"
        New-Item -ItemType Directory -Force -Path ".\Releases" | Out-Null
        if (Test-Path $zip -PathType leaf) { del $zip }

        Write-Host "Creating Zip $zip" -foregroundcolor green
        # Self-contained output IS the deployable set - zip everything.
        Get-ChildItem -Path ".\Source\Release_$platform" | Compress-Archive -DestinationPath $zip
    }
}

# Read the version (first three segments) from AssemblyInfo.cs
$assemblyInfo = ".\Source\AutoActions\Properties\AssemblyInfo.cs"
$verLine = Select-String -Path $assemblyInfo -Pattern 'AssemblyFileVersion\("([0-9]+\.[0-9]+\.[0-9]+)' | Select-Object -First 1
if (-not $verLine) { Write-Error "Cannot read AssemblyFileVersion from $($assemblyInfo)"; exit 1 }
$version = $verLine.Matches[0].Groups[1].Value
Write-Host "Detected version: $($version)" -foregroundcolor cyan

PublishRelease -rid "win-x64" -platform "x64"
PublishRelease -rid "win-x86" -platform "x86"
Write-Host "Finished!" -foregroundcolor green
