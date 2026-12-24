# Draws the app icon and saves it as src/OneMoreEpisode.App/AppIcon.ico. Run it again after changing the drawing.
# The colours are the Arcade theme's, from Themes.cs.
param([string]$Out = "$PSScriptRoot\..\src\OneMoreEpisode.App\AppIcon.ico", [string]$PngFolder)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

function New-Brush([string]$color) { New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($color)) }

function New-RoundPen([string]$color, [double]$width) {
    $pen = New-Object Windows.Media.Pen (New-Brush $color), $width
    $pen.StartLineCap = $pen.EndLineCap = 'Round'
    $pen.LineJoin = 'Round'
    $pen
}

# A play button on its solid shadow, and a plus for "one more". Drawn on a 256 x 256 grid.
function Get-IconPng([int]$size) {
    $visual = New-Object Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.PushTransform((New-Object Windows.Media.ScaleTransform ($size / 256), ($size / 256)))
    if ($size -le 24) {
        # Too few pixels for the shadow, so fill the space with a bigger play button and plus.
        $tile = New-Object Windows.Rect 0, 0, 256, 256
        $play = 'M60,86 L60,206 L158,146 Z'; $plus = 'M192,32 V96 M160,64 H224'
        $playEdge = 24; $plusWidth = 32; $shadow = 0
    } else {
        $tile = New-Object Windows.Rect 8, 8, 240, 240
        $play = 'M66,84 L66,194 L160,139 Z'; $plus = 'M190,48 V104 M162,76 H218'
        $playEdge = 24; $plusWidth = 22; $shadow = 14
    }
    $dc.DrawRoundedRectangle((New-Brush '#5A1FA8'), $null, $tile, 54, 54)
    $triangle = [Windows.Media.Geometry]::Parse($play)
    if ($shadow) {
        $dc.PushTransform((New-Object Windows.Media.TranslateTransform $shadow, $shadow))
        $dc.DrawGeometry((New-Brush '#1FE0D0'), (New-RoundPen '#1FE0D0' $playEdge), $triangle)
        $dc.Pop()
    }
    $dc.DrawGeometry((New-Brush '#FF5CAB'), (New-RoundPen '#FF5CAB' $playEdge), $triangle)
    $dc.DrawGeometry($null, (New-RoundPen '#FFE14A' $plusWidth), [Windows.Media.Geometry]::Parse($plus))
    $dc.Pop()
    $dc.Close()

    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = New-Object IO.MemoryStream
    $encoder.Save($stream)
    , $stream.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @{}
foreach ($size in $sizes) {
    $images[$size] = Get-IconPng $size
    if ($PngFolder) { [IO.File]::WriteAllBytes("$PngFolder\$size.png", $images[$size]) }
}

# An .ico is a short header, one 16-byte entry per size, then the pictures.
$file = New-Object IO.MemoryStream
$writer = New-Object IO.BinaryWriter $file
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($size in $sizes) {
    $edge = [byte]($size % 256) # 0 means 256
    $writer.Write($edge); $writer.Write($edge); $writer.Write([uint16]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$images[$size].Length); $writer.Write([uint32]$offset)
    $offset += $images[$size].Length
}
foreach ($size in $sizes) { $writer.Write($images[$size]) }
[IO.File]::WriteAllBytes($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out), $file.ToArray())
