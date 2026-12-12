# Renders the application icon at every size Windows asks for and packs the
# frames into src/LinuxDeploy.App/Assets/LinuxDeploy.ico.
#
# Usage: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1 [-PreviewPath icon.png]
param([string]$PreviewPath)

Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$output = Join-Path $PSScriptRoot '..\src\LinuxDeploy.App\Assets\LinuxDeploy.ico'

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

# The artwork is defined on a 256 unit grid and scaled to each size: a blue
# tile, a white arrow pointing down, and a bar split in two like a disk that
# holds two systems.
function New-IconFrame([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform($size / 256, $size / 256)

    $tile = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0x0B, 0x5C, 0xAD))
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $faded = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(150, 255, 255, 255))

    $background = New-RoundedRectangle 8 8 240 240 56
    $g.FillPath($tile, $background)

    $g.FillRectangle($white, 110, 48, 36, 78)
    $head = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF(66, 112)),
        (New-Object System.Drawing.PointF(190, 112)),
        (New-Object System.Drawing.PointF(128, 176)))
    $g.FillPolygon($white, $head)

    $left = New-RoundedRectangle 52 192 70 26 10
    $right = New-RoundedRectangle 134 192 70 26 10
    $g.FillPath($faded, $left)
    $g.FillPath($white, $right)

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
