#requires -Version 5.1
param([string]$PreviewDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$reader = [Xml.XmlReader]::Create((Join-Path $root 'Photoshop/Logo.xaml'))
try { $source = [Windows.Markup.XamlReader]::Load($reader) } finally { $reader.Dispose() }
$sizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
$frames = @{}
$payloads = @{}

function New-Frame([int]$Size) {
    $drawing = if ($Size -le 64) { $source['CompactLogo'] } else { $source['FullLogo'] }
    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    try {
        $context.PushTransform([Windows.Media.ScaleTransform]::new($Size / 256.0, $Size / 256.0))
        $context.DrawDrawing($drawing)
        $context.Pop()
    } finally { $context.Close() }
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size, $Size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    try { $encoder.Save($stream); return ,$stream.ToArray() } finally { $stream.Dispose() }
}

function New-IconFrame([byte[]]$Png, [int]$Size) {
    if ($Size -eq 256) { return ,$Png }
    # Native Icon consumers need DIB + AND mask; retain PNG only at 256px.
    $input = [IO.MemoryStream]::new($Png, $false)
    try {
        $decoder = [Windows.Media.Imaging.PngBitmapDecoder]::new($input, 'PreservePixelFormat', 'OnLoad')
        $bitmap = [Windows.Media.Imaging.FormatConvertedBitmap]::new($decoder.Frames[0], [Windows.Media.PixelFormats]::Bgra32, $null, 0)
        $pixels = [byte[]]::new($Size * $Size * 4)
        $bitmap.CopyPixels($pixels, $Size * 4, 0)
    } finally { $input.Dispose() }
    $maskStride = [int]([Math]::Ceiling($Size / 32.0) * 4)
    $mask = [byte[]]::new($maskStride * $Size)
    $output = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($output)
    try {
        $writer.Write([uint32]40); $writer.Write([int]$Size); $writer.Write([int]($Size * 2))
        $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]0)
        $writer.Write([uint32]($pixels.Length + $mask.Length))
        foreach ($unused in 1..4) { $writer.Write([uint32]0) }
        for ($y = $Size - 1; $y -ge 0; $y--) {
            $writer.Write($pixels, $y * $Size * 4, $Size * 4)
            for ($x = 0; $x -lt $Size; $x++) {
                if ($pixels[($y * $Size + $x) * 4 + 3] -eq 0) {
                    $index = ($Size - 1 - $y) * $maskStride + [int][Math]::Floor($x / 8.0)
                    $mask[$index] = $mask[$index] -bor (128 -shr ($x % 8))
                }
            }
        }
        $writer.Write($mask); $writer.Flush()
        return ,$output.ToArray()
    } finally { $writer.Dispose(); $output.Dispose() }
}

foreach ($size in ($sizes + @(512, 1237))) { $frames[$size] = New-Frame $size }
foreach ($size in $sizes) { $payloads[$size] = New-IconFrame $frames[$size] $size }
$stream = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($stream)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    foreach ($size in $sizes) {
        $dimension = if ($size -eq 256) { 0 } else { $size }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$payloads[$size].Length); $writer.Write([uint32]$offset)
        $offset += $payloads[$size].Length
    }
    foreach ($size in $sizes) { $writer.Write([byte[]]$payloads[$size]) }
    $writer.Flush()
    $ico = $stream.ToArray()
} finally { $writer.Dispose(); $stream.Dispose() }

foreach ($directory in @('Source/AutoActions', 'Source/AutoActions.ProjectResources/Resources', 'Photoshop')) {
    [IO.File]::WriteAllBytes((Join-Path $root "$directory/Logo.ico"), $ico)
    [IO.File]::WriteAllBytes((Join-Path $root "$directory/Logo.png"), $frames[1237])
}
foreach ($size in @(16, 32, 48, 256, 512)) {
    [IO.File]::WriteAllBytes((Join-Path $root "Photoshop/Logo_$size.png"), $frames[$size])
}
if ($PreviewDirectory) {
    $PreviewDirectory = [IO.Path]::GetFullPath($PreviewDirectory)
    [IO.Directory]::CreateDirectory($PreviewDirectory) | Out-Null
    foreach ($size in ($sizes + @(512, 1237))) {
        [IO.File]::WriteAllBytes((Join-Path $PreviewDirectory "Logo_$size.png"), $frames[$size])
    }
    [IO.File]::WriteAllBytes((Join-Path $PreviewDirectory 'Logo.ico'), $ico)
}
Write-Output "Generated identical ICO/PNG resources: $($sizes -join ', ') px ICO, compact wave through 64 px, full wordmark from 96 px."
