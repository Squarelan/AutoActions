#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
[xml]$project = Get-Content -LiteralPath (Join-Path $root 'Source/AutoActions.Updater/AutoActions.Updater.csproj') -Raw
if (-not $project.SelectSingleNode('/Project/PropertyGroup/UseWPF[text()="true"]')) { throw 'Updater must use a real WPF window.' }
if (-not $project.SelectSingleNode('/Project/PropertyGroup/OutputType[text()="WinExe"]')) { throw 'Graphical updater must not open a console window.' }
$view = Join-Path $root 'Source/AutoActions.Updater/UpdaterWindow.xaml'
if (-not (Test-Path -LiteralPath $view)) { throw 'Missing updater window.' }
[xml]$xaml = Get-Content -LiteralPath $view -Raw
if ($xaml.DocumentElement.GetAttribute('Style') -ne '{StaticResource FluentWindowStyle}') { throw 'Reuse the shared Fluent window style.' }
Write-Output 'PASS Updater real WPF/Fluent entry contract.'
