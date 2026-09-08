#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
[xml]$styles = Get-Content -LiteralPath (Join-Path $root 'Source/AutoActions/Controls/2_DefaultControls.xaml') -Raw
$ns = [Xml.XmlNamespaceManager]::new($styles.NameTable)
$ns.AddNamespace('p', 'http://schemas.microsoft.com/winfx/2006/xaml/presentation')
$ns.AddNamespace('x', 'http://schemas.microsoft.com/winfx/2006/xaml')
foreach ($key in @('FluentCardStyle', 'FluentPrimaryButton', 'FluentCaptionText', 'FluentDialogTitleText')) {
    if (-not $styles.SelectSingleNode("/p:ResourceDictionary/p:Style[@x:Key='$key']", $ns)) {
        throw "Missing reusable Fluent style: $key"
    }
}
[xml]$view = Get-Content -LiteralPath (Join-Path $root 'Source/AutoActions/Views/ProfileActionAdderView.xaml') -Raw
$ns = [Xml.XmlNamespaceManager]::new($view.NameTable)
$ns.AddNamespace('p', 'http://schemas.microsoft.com/winfx/2006/xaml/presentation')
if (-not $view.SelectSingleNode('//p:ScrollViewer', $ns)) { throw 'Action editor body must scroll.' }
if (-not $view.SelectSingleNode('//p:Button[@IsDefault="True" or @IsDefault="true"]', $ns)) { throw 'Action editor needs a default submit button.' }
if (-not $view.SelectSingleNode('//p:Button[@IsCancel="True" or @IsCancel="true"]', $ns)) { throw 'Action editor needs a cancel button.' }
Write-Output 'PASS Fluent reusable styles and action editor layout contract.'
[xml]$merged = Get-Content -LiteralPath (Join-Path $root 'Source/AutoActions/Controls/AppResources.xaml') -Raw
$keys = @($merged.DocumentElement.ChildNodes | Where-Object { $_ -is [Xml.XmlElement] } | ForEach-Object { $_.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml') } | Where-Object { $_ })
if ($keys | Group-Object | Where-Object Count -gt 1) { throw 'Generated resources contain duplicate keys.' }
$before = (Get-FileHash -LiteralPath (Join-Path $root 'Source/AutoActions/Controls/AppResources.xaml')).Hash
& (Join-Path $PSScriptRoot 'merge_xaml_resources.ps1')
$after = (Get-FileHash -LiteralPath (Join-Path $root 'Source/AutoActions/Controls/AppResources.xaml')).Hash
if ($before -ne $after) { throw 'Generated resources were stale or the repeated merge was not deterministic.' }
Write-Output 'PASS generated XAML is current, unique and deterministic.'
