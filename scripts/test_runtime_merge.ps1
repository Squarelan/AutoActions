#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $repo 'Build.ps1'), [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
$definition = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Copy-UpdaterPayload' }, $true)
if (-not $definition) { throw 'Production updater merge function was not found.' }
. ([scriptblock]::Create($definition.Extent.Text))
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
$fixture = Join-Path $tempRoot ('AutoActions-runtime-merge-' + [Guid]::NewGuid().ToString('N'))
try {
    $app = Join-Path $fixture 'application'; $updater = Join-Path $fixture 'updater'
    [IO.Directory]::CreateDirectory($app) | Out-Null
    [IO.Directory]::CreateDirectory((Join-Path $app 'nested')) | Out-Null
    [IO.Directory]::CreateDirectory((Join-Path $updater 'nested')) | Out-Null
    [IO.File]::WriteAllText((Join-Path $app 'WindowsBase.dll'), 'WPF runtime implementation')
    [IO.File]::WriteAllText((Join-Path $updater 'WindowsBase.dll'), 'Core runtime facade')
    [IO.File]::WriteAllText((Join-Path $app 'AutoActions.Updater.runtimeconfig.json'), 'framework-dependent')
    [IO.File]::WriteAllText((Join-Path $updater 'AutoActions.Updater.runtimeconfig.json'), 'self-contained')
    [IO.File]::WriteAllText((Join-Path $app 'nested/shared.dll'), 'application copy')
    [IO.File]::WriteAllText((Join-Path $updater 'nested/shared.dll'), 'updater copy')
    [IO.File]::WriteAllText((Join-Path $updater 'nested/only-updater.dll'), 'new dependency')
    Copy-UpdaterPayload -UpdaterPath $updater -ApplicationPath $app
    if ([IO.File]::ReadAllText((Join-Path $app 'WindowsBase.dll')) -ne 'WPF runtime implementation') { throw 'Updater merge overwrote the application WindowsBase implementation.' }
    if ([IO.File]::ReadAllText((Join-Path $app 'nested/shared.dll')) -ne 'application copy') { throw 'Updater merge overwrote an existing shared dependency.' }
    if ([IO.File]::ReadAllText((Join-Path $app 'AutoActions.Updater.runtimeconfig.json')) -ne 'self-contained') { throw 'The updater own files were not refreshed.' }
    if ([IO.File]::ReadAllText((Join-Path $app 'nested/only-updater.dll')) -ne 'new dependency') { throw 'A missing updater dependency was not copied.' }
    Write-Host 'PASS Release.updater_merge_preserves_application_dependencies'
}
finally {
    $absolute = [IO.Path]::GetFullPath($fixture)
    if (-not $absolute.StartsWith($tempRoot+'\', [StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetFileName($absolute) -notmatch '^AutoActions-runtime-merge-[0-9a-f]{32}$') { throw 'Unexpected cleanup path.' }
    if (Test-Path -LiteralPath $absolute) { Remove-Item -LiteralPath $absolute -Recurse -Force }
}
