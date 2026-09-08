#requires -Version 5.1
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$controls = Join-Path $repo 'Source/AutoActions/Controls'
$target = Join-Path $controls 'AppResources.xaml'
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
$stage = [IO.Path]::GetFullPath((Join-Path $temp ('AutoActions-Xaml-' + [Guid]::NewGuid().ToString('N'))))
if (-not $stage.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid XAML staging directory.' }
New-Item -ItemType Directory -Path (Join-Path $stage 'input') -Force | Out-Null
try {
    $sources = @(Get-ChildItem -LiteralPath $controls -File | Where-Object Name -Match '^\d+_.+\.xaml$' | Sort-Object Name)
    if ($sources.Count -eq 0) { throw 'No numbered XAML source dictionaries found.' }
    foreach ($source in $sources) { Copy-Item -LiteralPath $source.FullName -Destination (Join-Path $stage 'input') }
    $merged = Join-Path $stage 'AppResources.xaml'
    & (Join-Path $repo 'Source/BuildTools/XamlDictionaryMergeTool/XamlDictionaryMergeTool.exe') (Join-Path $stage 'input') $merged | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'XAML dictionary merge failed.' }
    [xml]$xml = Get-Content -LiteralPath $merged -Raw
    $keys = @($xml.DocumentElement.ChildNodes | Where-Object { $_ -is [Xml.XmlElement] } | ForEach-Object { $_.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml') } | Where-Object { $_ })
    if ($keys | Group-Object | Where-Object Count -gt 1) { throw 'Merged XAML contains duplicate resource keys.' }
    if (-not (Test-Path -LiteralPath $target) -or (Get-FileHash -LiteralPath $merged).Hash -ne (Get-FileHash -LiteralPath $target).Hash) {
        Copy-Item -LiteralPath $merged -Destination $target
    }
}
finally {
    $resolved = [IO.Path]::GetFullPath($stage)
    if (-not $resolved.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase)) { throw 'Refusing to clean outside XAML staging root.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
