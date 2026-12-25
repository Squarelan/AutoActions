[CmdletBinding(DefaultParameterSetName = 'Layout')]
param(
    [Parameter(Mandatory = $true)]
    [Alias('Path')]
    [string] $ReleasePath,
    [Parameter(Mandatory = $true)]
    [ValidateSet('x64', 'x86')]
    [string] $Platform,
    [Parameter(ParameterSetName = 'Native')]
    [switch] $NativeOnly,
    [Parameter(ParameterSetName = 'List')]
    [switch] $ListUserData
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-SafeEntries {
    param([System.IO.DirectoryInfo] $Directory)
    $pending = [System.Collections.Generic.Stack[System.IO.DirectoryInfo]]::new()
    $pending.Push($Directory)
    while ($pending.Count -gt 0) {
        $current = $pending.Pop()
        if (($current.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse points are not allowed in a release: $($current.FullName)"
        }
        foreach ($item in Get-ChildItem -LiteralPath $current.FullName -Force) {
            if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Reparse points are not allowed in a release: $($item.FullName)"
            }
            $item
            if ($item.PSIsContainer) { $pending.Push($item) }
        }
    }
}

function Test-UserDataName {
    param([string] $Name)
    foreach ($part in ($Name -split '[\\/]')) {
        if ($part -in @('logs', 'log', 'settings', 'profiles')) { return $true }
    }
    $leaf = [System.IO.Path]::GetFileName($Name.TrimEnd('/'))
    foreach ($pattern in @('usersettings*', 'backup_settings*', 'settings*.json*', 'userappsettings*', 'autoactionssettings*',
            'autoactions.settings*', 'autoactions.config.json*', 'config.json*', 'profiles.json*',
            '*.log', '*.log.*', 'log.txt', 'logs.txt', '*.user')) {
        if ($leaf -like $pattern) { return $true }
    }
    return $false
}

function Open-PackageFile {
    param([object] $Item)
    if ($Item -is [System.IO.Compression.ZipArchiveEntry]) { return $Item.Open() }
    return [System.IO.File]::OpenRead($Item.FullName)
}

function Assert-PeArchitecture {
    param([object] $Item, [string] $Name, [bool] $IsDll)
    $stream = Open-PackageFile $Item
    $reader = [System.IO.BinaryReader]::new($stream)
    try {
        $dos = $reader.ReadBytes(64)
        if ($dos.Length -ne 64 -or $dos[0] -ne 0x4d -or $dos[1] -ne 0x5a) {
            throw "Missing DOS/PE header in $Name"
        }
        $peOffset = [BitConverter]::ToInt32($dos, 60)
        if ($peOffset -lt 64 -or $peOffset -gt 1048576 -or $peOffset + 26 -gt $Item.Length) {
            throw "Invalid PE header offset in $Name"
        }
        $remaining = $peOffset - 64
        while ($remaining -gt 0) {
            $chunk = $reader.ReadBytes([Math]::Min($remaining, 8192))
            if ($chunk.Length -eq 0) { throw "Truncated PE header in $Name" }
            $remaining -= $chunk.Length
        }
        if ($reader.ReadUInt32() -ne 0x00004550) { throw "Invalid PE signature in $Name" }
        $machine = $reader.ReadUInt16()
        if ($reader.ReadBytes(16).Length -ne 16) { throw "Truncated COFF header in $Name" }
        $characteristics = $reader.ReadUInt16()
        $magic = $reader.ReadUInt16()
        $expectedMachine = if ($Platform -eq 'x64') { 0x8664 } else { 0x014c }
        $expectedMagic = if ($Platform -eq 'x64') { 0x020b } else { 0x010b }
        if ($machine -ne $expectedMachine -or $magic -ne $expectedMagic) {
            throw ("PE architecture mismatch for {0}: expected {1}, Machine=0x{2:X4}, Magic=0x{3:X4}" -f $Name, $Platform, $machine, $magic)
        }
        if ((($characteristics -band 0x2000) -ne 0) -ne $IsDll) {
            throw "Unexpected PE DLL/executable kind for $Name"
        }
    }
    finally { $reader.Dispose() }
}

function Assert-ManagedAssemblyVersion {
    param([object] $Item, [string] $Name, [version] $ExpectedVersion)
    $temporary = $null
    try {
        if ($Item -is [IO.Compression.ZipArchiveEntry]) {
            $temporary = [IO.Path]::GetTempFileName()
            $input = $Item.Open()
            $output = [IO.File]::Create($temporary)
            try { $input.CopyTo($output) } finally { $output.Dispose(); $input.Dispose() }
            $path = $temporary
        }
        else { $path = $Item.FullName }
        $identity = [Reflection.AssemblyName]::GetAssemblyName($path)
        if ($identity.Name -ne $Name -or $identity.Version -ne $ExpectedVersion) {
            throw "Managed assembly mismatch for $Name.dll: expected $ExpectedVersion, found $($identity.FullName)"
        }
    }
    finally { if ($temporary) { [IO.File]::Delete($temporary) } }
}

function Assert-SelfContained {
    param([object] $Item, [string] $Name, [string[]] $Frameworks)
    if ($Item.Length -gt 1048576) { throw "Runtime configuration is unexpectedly large: $Name" }
    $reader = [System.IO.StreamReader]::new((Open-PackageFile $Item))
    try { $config = $reader.ReadToEnd() | ConvertFrom-Json }
    finally { $reader.Dispose() }
    $optionsProperty = $config.PSObject.Properties['runtimeOptions']
    if ($null -eq $optionsProperty) { throw "Missing runtimeOptions in $Name" }
    $options = $optionsProperty.Value
    $included = $options.PSObject.Properties['includedFrameworks']
    if ($null -eq $included -or $null -ne $options.PSObject.Properties['framework'] -or
            $null -ne $options.PSObject.Properties['frameworks']) {
        throw "Not a self-contained runtime configuration: $Name"
    }
    $names = @($included.Value | ForEach-Object { $_.name })
    foreach ($framework in $Frameworks) {
        if ($framework -notin $names) { throw "Missing bundled framework $framework in $Name" }
    }
}

if (-not [System.IO.Path]::IsPathRooted($ReleasePath)) {
    $ReleasePath = Join-Path (Split-Path -Parent $PSScriptRoot) $ReleasePath
}
$ReleasePath = [System.IO.Path]::GetFullPath($ReleasePath)
$root = Get-Item -LiteralPath $ReleasePath -Force
if (($root.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
    throw "Release input must not be a reparse point: $ReleasePath"
}
if ($NativeOnly) {
    if ($root.PSIsContainer) { throw 'NativeOnly expects the copied HDRController DLL, not a directory.' }
    Assert-PeArchitecture $root $root.Name $true
    [pscustomobject]@{ Valid = $true; Platform = $Platform; Kind = 'Native DLL'; Path = $ReleasePath }
    return
}
if ($ListUserData -and -not $root.PSIsContainer) { throw 'ListUserData expects a staging directory.' }

$archive = $null
$files = [System.Collections.Generic.Dictionary[string, object]]::new([StringComparer]::OrdinalIgnoreCase)
$privateItems = [System.Collections.Generic.List[object]]::new()
$kind = 'Directory'
try {
    if ($root.PSIsContainer) {
        $prefix = $root.FullName.TrimEnd([char[]]'\/') + [System.IO.Path]::DirectorySeparatorChar
        foreach ($item in Get-SafeEntries $root) {
            $name = $item.FullName.Substring($prefix.Length).Replace('\', '/')
            if (Test-UserDataName $name) { $privateItems.Add($item) }
            if (-not $item.PSIsContainer) { $files.Add($name, $item) }
        }
    }
    else {
        if ($root.Extension -ne '.zip') { throw 'Expected a release directory or ZIP archive.' }
        $kind = 'ZIP'
        $archive = [System.IO.Compression.ZipFile]::OpenRead($root.FullName)
        $seen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($entry in $archive.Entries) {
            $name = $entry.FullName.Replace('\', '/')
            if ($name -match '(^|/)\.\.?(/|$)|^/|:' -or [string]::IsNullOrWhiteSpace($name)) {
                throw "Unsafe ZIP entry: $name"
            }
            if (-not $seen.Add($name.TrimEnd('/'))) { throw "Duplicate ZIP entry: $name" }
            if ((($entry.ExternalAttributes -shr 16) -band 0xf000) -eq 0xa000 -or
                    ($entry.ExternalAttributes -band 0x400) -ne 0) {
                throw "ZIP links are not allowed: $name"
            }
            if (Test-UserDataName $name) { $privateItems.Add($entry) }
            if (-not $name.EndsWith('/')) { $files.Add($name, $entry) }
        }
    }
    if ($ListUserData) { $privateItems.ToArray(); return }
    if ($privateItems.Count -gt 0) {
        throw ('User settings/logs must not be packaged: ' + (($privateItems | ForEach-Object { $_.Name }) -join ', '))
    }

    $required = @('AutoActions.exe', 'AutoActions.dll', 'AutoActions.deps.json', 'AutoActions.runtimeconfig.json',
        'AutoActions.Updater.exe', 'AutoActions.Updater.dll', 'AutoActions.Updater.deps.json', 'AutoActions.Updater.runtimeconfig.json',
        'HDRController.dll', 'UpdateData.json', 'coreclr.dll', 'hostfxr.dll', 'hostpolicy.dll',
        'System.Private.CoreLib.dll', 'PresentationFramework.dll', 'WindowsBase.dll')
    foreach ($culture in @('de', 'zh-Hans', 'zh-Hant')) {
        $required += "$culture/AutoActions.ProjectResources.resources.dll"
        $required += "$culture/AutoActions.Displays.resources.dll"
        $required += "$culture/AutoActions.Updater.resources.dll"
    }
    foreach ($name in $required) {
        if (-not $files.ContainsKey($name) -or $files[$name].Length -eq 0) { throw "Missing/empty release file: $name" }
    }
    foreach ($name in @('AutoActions.exe', 'AutoActions.Updater.exe')) {
        Assert-PeArchitecture $files[$name] $name $false
    }
    foreach ($name in @('HDRController.dll', 'coreclr.dll', 'hostfxr.dll', 'hostpolicy.dll')) {
        Assert-PeArchitecture $files[$name] $name $true
    }
    Assert-ManagedAssemblyVersion $files['WindowsBase.dll'] 'WindowsBase' ([version]'10.0.0.0')
    Assert-SelfContained $files['AutoActions.runtimeconfig.json'] 'AutoActions.runtimeconfig.json' @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')
    Assert-SelfContained $files['AutoActions.Updater.runtimeconfig.json'] 'AutoActions.Updater.runtimeconfig.json' @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')
    [pscustomobject]@{ Valid = $true; Platform = $Platform; Kind = $kind; Files = $files.Count; Path = $ReleasePath }
}
finally { if ($null -ne $archive) { $archive.Dispose() } }
