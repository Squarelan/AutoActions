#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
$fixture = Join-Path $tempRoot ('AutoActions-layout-tests-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($fixture) | Out-Null
try {
    $privateNames = @('UserSettings.json', 'UserSettings.xml', 'Backup_Settings_20260907.json', 'AutoActions.log')
    foreach ($name in $privateNames) { [IO.File]::WriteAllText((Join-Path $fixture $name), 'fixture') }
    [IO.File]::WriteAllText((Join-Path $fixture 'UpdateData.json'), '{"FilesToDelete":[]}')
    $found = @(& (Join-Path $PSScriptRoot 'verify_release_layout.ps1') -ReleasePath $fixture -Platform x64 -ListUserData)
    foreach ($name in $privateNames) {
        if ($name -notin $found.Name) { throw "Private runtime file is not excluded: $name" }
    }
    if ('UpdateData.json' -in $found.Name) { throw 'The update manifest must remain in the release.' }
    Write-Host 'PASS Release.private_runtime_files_are_excluded'
}
finally {
    $absolute = [IO.Path]::GetFullPath($fixture)
    if (-not $absolute.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($absolute) -notmatch '^AutoActions-layout-tests-[0-9a-f]{32}$') {
        throw 'Refusing to clean an unexpected test directory.'
    }
    Remove-Item -LiteralPath $absolute -Recurse -Force
}
