[CmdletBinding()]
param(
    [string]$UvExecutable = 'uv',
    [string]$PythonExecutable = 'python'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Read-ResourceValues([string]$Path) {
    $document = [xml][System.IO.File]::ReadAllText($Path)
    $values = [System.Collections.Generic.Dictionary[string,string]]::new([System.StringComparer]::Ordinal)
    foreach ($entry in $document.SelectNodes('/root/data')) {
        $name = $entry.GetAttribute('name')
        if ($values.ContainsKey($name)) { throw "Duplicate resource key '$name' in $Path" }
        $values.Add($name, $entry.SelectSingleNode('value').InnerText)
    }
    return ,$values
}

$sets = @(
    @{ Folder = 'Source/AutoActions.ProjectResources'; Base = 'ProjectLocales' },
    @{ Folder = 'Source/AutoActions.Displays'; Base = 'Locale' }
)
$generators = @(
    @{ Script = 'gen_zh.py'; Culture = 'zh-Hans' },
    @{ Script = 'gen_zh_hant.py'; Culture = 'zh-Hant' }
)
$languageKeys = @('Language', 'LanguageAuto', 'RestartRequired')
$failures = [System.Collections.Generic.List[string]]::new()
$tempBase = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
$tempPrefix = $tempBase.TrimEnd([char[]]@(92, 47)) + [System.IO.Path]::DirectorySeparatorChar
$scratch = [System.IO.Path]::GetFullPath((Join-Path $tempBase ('AutoActions.Localization.' + [guid]::NewGuid().ToString('N'))))
if (-not $scratch.StartsWith($tempPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'The localization fixture escaped the temporary directory.'
}
[System.IO.Directory]::CreateDirectory($scratch) | Out-Null

try {
    foreach ($set in $sets) {
        $destination = Join-Path $scratch $set.Folder
        [System.IO.Directory]::CreateDirectory($destination) | Out-Null
        $neutral = Join-Path (Join-Path $root $set.Folder) ($set.Base + '.resx')
        Copy-Item -LiteralPath $neutral -Destination (Join-Path $destination ($set.Base + '.resx'))
    }
    foreach ($generator in $generators) {
        Copy-Item -LiteralPath (Join-Path $root $generator.Script) -Destination (Join-Path $scratch $generator.Script)
    }

    Push-Location -LiteralPath $scratch
    try {
        foreach ($generator in $generators) {
            try {
                & $UvExecutable --cache-dir (Join-Path $scratch '.uv-cache') run --offline --no-project $PythonExecutable -X utf8 (Join-Path $scratch $generator.Script)
                if ($LASTEXITCODE -ne 0) { throw "Generator exited with code $LASTEXITCODE" }
                foreach ($set in $sets) {
                    $file = $set.Base + '.' + $generator.Culture + '.resx'
                    $generatedPath = Join-Path (Join-Path $scratch $set.Folder) $file
                    if (-not (Test-Path -LiteralPath $generatedPath -PathType Leaf)) {
                        throw "Generator did not create $file in its isolated fixture."
                    }
                    $actual = Read-ResourceValues $generatedPath
                    $neutral = Read-ResourceValues (Join-Path (Join-Path $scratch $set.Folder) ($set.Base + '.resx'))
                    $expected = Read-ResourceValues (Join-Path (Join-Path $root $set.Folder) $file)
                    if ($actual.Count -ne $neutral.Count) { $failures.Add("$($file): generated key count differs from the neutral resource.") }
                    foreach ($key in $neutral.Keys) {
                        if (-not $actual.ContainsKey($key)) { $failures.Add("$($file): missing generated key '$key'.") }
                    }
                    if ($set.Base -eq 'ProjectLocales') {
                        foreach ($key in $languageKeys) {
                            if (-not $expected.ContainsKey($key)) { throw "The existing $file has no '$key' baseline." }
                            if (-not $actual.ContainsKey($key) -or $actual[$key] -cne $expected[$key]) {
                                $failures.Add("$($file): '$key' must preserve the existing localized value '$($expected[$key])', got '$($actual[$key])'.")
                            }
                        }
                    }
                    Write-Host ("Checked isolated output: {0} ({1} keys)" -f $file, $actual.Count)
                }
            }
            catch {
                $failures.Add($generator.Script + ': ' + $_.Exception.Message)
            }
        }
    }
    finally { Pop-Location }
}
finally {
    $item = Get-Item -LiteralPath $scratch
    $resolved = [System.IO.Path]::GetFullPath($item.FullName)
    if (-not [System.StringComparer]::OrdinalIgnoreCase.Equals($resolved, $scratch) -or
        -not $resolved.StartsWith($tempPrefix, [System.StringComparison]::OrdinalIgnoreCase) -or
        ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
        throw 'Refusing to clean a localization fixture outside its verified temporary path.'
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}

if ($failures.Count -gt 0) { throw ($failures -join [Environment]::NewLine) }
Write-Host 'Localization generator regression checks passed.' -ForegroundColor Green
