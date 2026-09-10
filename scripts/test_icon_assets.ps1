#requires -Version 5.1
param([string]$Root = (Join-Path $PSScriptRoot '..'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, PresentationCore, WindowsBase
$Root = [IO.Path]::GetFullPath($Root)
$sizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
$failures = [Collections.Generic.List[string]]::new()

function Test-Bitmap([Drawing.Bitmap]$Bitmap, [int]$Size) {
    if ($Bitmap.Width -ne $Size -or $Bitmap.Height -ne $Size) { throw "Expected $Size x $Size." }
    foreach ($x in @(0, ($Size - 1))) {
        foreach ($y in @(0, ($Size - 1))) {
            if ($Bitmap.GetPixel($x, $y).A -ne 0) { throw "Corner ($x,$y) must be transparent." }
        }
    }
    $red = 0; $lowerRightRed = 0
    $step = [Math]::Max(1, [int][Math]::Floor($Size / 64.0))
    for ($y = 0; $y -lt $Size; $y += $step) {
        for ($x = 0; $x -lt $Size; $x += $step) {
            $pixel = $Bitmap.GetPixel($x, $y)
            # 256-unit tile: inset 8, corner radius 48; allow one raster edge pixel.
            $dx = [Math]::Max([Math]::Abs($x + 0.5 - $Size / 2.0) - $Size * 72 / 256, 0)
            $dy = [Math]::Max([Math]::Abs($y + 0.5 - $Size / 2.0) - $Size * 72 / 256, 0)
            $distance = [Math]::Sqrt($dx * $dx + $dy * $dy) - $Size * 48 / 256
            if (($distance -gt 1 -and $pixel.A -gt 2) -or ($distance -lt -1 -and $pixel.A -lt 253)) {
                throw "Rounded silhouette mismatch at ($x,$y), alpha $($pixel.A)."
            }
            if ($pixel.A -gt 128 -and $pixel.R - $pixel.G -gt 40 -and $pixel.R - $pixel.B -gt 40) {
                $red++
                if ($x -gt $Size * 0.5 -and $y -gt $Size * 0.6) { $lowerRightRed++ }
            }
        }
    }
    if ($red -lt 5) { throw 'Red AutoActions mark is missing.' }
    if ($Size -le 64 -and $lowerRightRed -gt 0) { throw 'Compact frames must not contain the wordmark.' }
    if ($Size -ge 96 -and $lowerRightRed -lt 5) { throw 'Large frames must retain the original wordmark.' }
}

foreach ($extension in @('ico', 'png')) {
    $paths = @("Source/AutoActions/Logo.$extension", "Source/AutoActions.ProjectResources/Resources/Logo.$extension", "Photoshop/Logo.$extension")
    $hashes = @($paths | ForEach-Object { (Get-FileHash -LiteralPath (Join-Path $Root $_)).Hash } | Select-Object -Unique)
    if ($hashes.Count -ne 1) { $failures.Add("Logo.$extension copies are not identical.") }
}

foreach ($file in @('Source/AutoActions/Logo.ico', 'Source/AutoActions.ProjectResources/Resources/Logo.ico', 'Photoshop/Logo.ico')) {
    try {
        $path = Join-Path $Root $file
        $bytes = [IO.File]::ReadAllBytes($path)
        if ([BitConverter]::ToUInt16($bytes, 0) -ne 0 -or [BitConverter]::ToUInt16($bytes, 2) -ne 1) { throw 'Invalid ICO header.' }
        $count = [BitConverter]::ToUInt16($bytes, 4)
        if ($count -ne $sizes.Count) { throw "Expected $($sizes.Count) frames; got $count." }
        $decoder = [Windows.Media.Imaging.BitmapDecoder]::Create([Uri]$path, [Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat, [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        $decodedSizes = @($decoder.Frames | ForEach-Object { $_.PixelWidth } | Sort-Object)
        if (($decodedSizes -join ',') -ne ($sizes -join ',')) { throw 'WPF cannot decode all ICO frames.' }
        $offset = 6 + 16 * $count
        for ($i = 0; $i -lt $count; $i++) {
            $entry = 6 + 16 * $i; $size = $sizes[$i]
            $dimension = if ($size -eq 256) { 0 } else { $size }
            if ($bytes[$entry] -ne $dimension -or $bytes[$entry + 1] -ne $dimension) { throw "Missing/unsorted $size frame." }
            if ([BitConverter]::ToUInt16($bytes, $entry + 4) -ne 1 -or [BitConverter]::ToUInt16($bytes, $entry + 6) -ne 32) { throw 'Frames must be 32-bit RGBA.' }
            $length = [BitConverter]::ToUInt32($bytes, $entry + 8)
            if ([BitConverter]::ToUInt32($bytes, $entry + 12) -ne $offset -or $offset + $length -gt $bytes.Length) { throw 'Invalid ICO frame range.' }
            if ($size -eq 256) {
                if ([BitConverter]::ToString($bytes, $offset, 8) -ne '89-50-4E-47-0D-0A-1A-0A') { throw 'Expected PNG-compressed 256px frame.' }
            } elseif ([BitConverter]::ToUInt32($bytes, $offset) -ne 40 -or [BitConverter]::ToInt32($bytes, $offset + 4) -ne $size -or [BitConverter]::ToInt32($bytes, $offset + 8) -ne $size * 2) {
                throw 'Expected native 32-bit DIB plus AND mask.'
            }
            $frame = @($decoder.Frames | Where-Object PixelWidth -eq $size)[0]
            $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
            $encoder.Frames.Add($frame)
            $stream = [IO.MemoryStream]::new()
            $encoder.Save($stream); $stream.Position = 0
            $bitmap = [Drawing.Bitmap]::new($stream)
            try { Test-Bitmap $bitmap $size } finally { $bitmap.Dispose(); $stream.Dispose() }
            if ($size -in @(16, 32, 48, 256)) {
                $reference = [Windows.Media.Imaging.BitmapFrame]::Create([Uri](Join-Path $Root "Photoshop/Logo_$size.png"))
                $pixels = foreach ($image in @($frame, $reference)) {
                    $converted = [Windows.Media.Imaging.FormatConvertedBitmap]::new($image, [Windows.Media.PixelFormats]::Bgra32, $null, 0)
                    $buffer = [byte[]]::new($size * $size * 4)
                    $converted.CopyPixels($buffer, $size * 4, 0)
                    [Convert]::ToBase64String($buffer)
                }
                if ($pixels[0] -ne $pixels[1]) { throw "$size PNG/ICO pixel drift." }
            }
            # Icon(size:256) can select 128px on .NET; WPF above verifies the 256px payload.
            if ($size -lt 256) {
                $icon = [Drawing.Icon]::new($path, $size, $size)
                $native = $icon.ToBitmap()
                try { Test-Bitmap $native $size } finally { $native.Dispose(); $icon.Dispose() }
            }
            $offset += $length
        }
        if ($offset -ne $bytes.Length) { throw 'Unexpected trailing ICO data.' }
        Write-Output "PASS $file : 10 frames, native Icon + WPF decode, rounded alpha, compact/full marks."
    } catch { $failures.Add("$file : $_") }
}

foreach ($file in @('Source/AutoActions/Logo.png', 'Source/AutoActions.ProjectResources/Resources/Logo.png', 'Photoshop/Logo.png', 'Photoshop/Logo_16.png', 'Photoshop/Logo_32.png', 'Photoshop/Logo_48.png', 'Photoshop/Logo_256.png', 'Photoshop/Logo_512.png')) {
    try {
        $size = if ($file -match 'Logo_(\d+)\.png$') { [int]$Matches[1] } else { 1237 }
        $bitmap = [Drawing.Bitmap]::new((Join-Path $Root $file))
        try { Test-Bitmap $bitmap $size } finally { $bitmap.Dispose() }
        Write-Output "PASS $file : $($size)px, transparent corners, rounded contour, red mark."
    } catch { $failures.Add("$file : $_") }
}
if ($failures.Count) {
    $failures | ForEach-Object { Write-Output "FAIL $_" }
    throw "$($failures.Count) icon asset checks failed."
}
Write-Output 'PASS all icon assets; all three ICO copies and all three full PNG copies are byte-identical.'
