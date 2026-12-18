# Renders the application icon at every size Windows asks for and packs the
# frames into src/LinuxDeploy.Engine/Assets/LinuxDeploy.ico.
#
# Usage: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1 [-PreviewPath icon.png]
param([string]$PreviewPath)

Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$output = Join-Path $PSScriptRoot '..\src\LinuxDeploy.Engine\Assets\LinuxDeploy.ico'

function New-RoundedRectangle([single]$x, [single]$y, [single]$width, [single]$height, [single]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $width - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $width - $d, $y + $height - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $height - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

# The artwork is defined on a 256 unit grid and scaled to each size: an
# original flat penguin on a light blue tile.
function New-IconFrame([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform($size / 256, $size / 256)

    $tile = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0xA9, 0xD4, 0xFA))
    $black = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0x1B, 0x1B, 0x1B))
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $orange = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0xF5, 0x9E, 0x0B))

    $background = New-RoundedRectangle 8 8 240 240 56
    $g.FillPath($tile, $background)

    # Feet first so the body overlaps them.
    $g.FillEllipse($orange, 76, 204, 46, 24)
    $g.FillEllipse($orange, 134, 204, 46, 24)

    # Flippers, body and belly.
    $g.FillEllipse($black, 46, 108, 32, 84)
    $g.FillEllipse($black, 178, 108, 32, 84)
    $g.FillEllipse($black, 64, 40, 128, 180)
    $g.FillEllipse($white, 88, 118, 80, 98)

    # Eyes and beak.
    $g.FillEllipse($white, 98, 70, 27, 34)
    $g.FillEllipse($white, 131, 70, 27, 34)
    $g.FillEllipse($black, 109, 84, 11, 13)
    $g.FillEllipse($black, 136, 84, 11, 13)
    $beak = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF(110, 104)),
        (New-Object System.Drawing.PointF(146, 104)),
        (New-Object System.Drawing.PointF(128, 128)))
    $g.FillPolygon($orange, $beak)

    $g.Dispose()
    return $bitmap
}

$frames = @()
foreach ($size in $sizes) {
    $bitmap = New-IconFrame $size
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($PreviewPath -and $size -eq 256) {
        $bitmap.Save($PreviewPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    $bitmap.Dispose()
    $frames += , @($size, $stream.ToArray())
}

New-Item -ItemType Directory -Force (Split-Path $output) | Out-Null
$file = [System.IO.File]::Create($output)
$writer = New-Object System.IO.BinaryWriter($file)

# ICONDIR, then one ICONDIRENTRY per frame, then the PNG data.
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$frames.Count)

$offset = 6 + 16 * $frames.Count
foreach ($frame in $frames) {
    $size = $frame[0]
    $data = $frame[1]
    $dimension = if ($size -ge 256) { 0 } else { $size }
    $writer.Write([byte]$dimension)
    $writer.Write([byte]$dimension)
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$data.Length)
    $writer.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($frame in $frames) {
    $writer.Write([byte[]]$frame[1])
}

$writer.Dispose()
$file.Dispose()
"Wrote $((Resolve-Path $output).Path) with $($frames.Count) sizes"
