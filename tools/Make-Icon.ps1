# Rebuild the multi-size executable icon from the same waveform used in the tray and settings.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$sizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
$images = @()
foreach ($size in $sizes) {
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform($size / 64.0, $size / 64.0)
    $body = [Drawing.Drawing2D.GraphicsPath]::new()
    $body.AddArc(2, 3, 26, 26, 180, 90)
    $body.AddArc(36, 3, 26, 26, 270, 90)
    $body.AddArc(36, 29, 26, 26, 0, 90)
    $body.AddLine(27, 55, 14, 63)
    $body.AddLine(14, 63, 14, 55)
    $body.AddArc(2, 29, 26, 26, 90, 90)
    $body.CloseFigure()
    $bg = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,0), [Drawing.Point]::new(64,64),
        [Drawing.Color]::FromArgb(118, 117, 255), [Drawing.Color]::FromArgb(73, 68, 221))
    $g.FillPath($bg, $body)
    $pen = [Drawing.Pen]::new([Drawing.Color]::White, 5.4)
    $pen.StartCap = $pen.EndCap = [Drawing.Drawing2D.LineCap]::Round
    foreach ($line in @(@(14, 4), @(23, 11), @(32, 16), @(41, 8), @(50, 3))) {
        $g.DrawLine($pen, [int]$line[0], (29 - $line[1]), [int]$line[0], (29 + $line[1]))
    }
    $buf = [IO.MemoryStream]::new()
    $bitmap.Save($buf, [Drawing.Imaging.ImageFormat]::Png)
    $images += ,$buf.ToArray()
    $buf.Dispose()
    $pen.Dispose()
    $bg.Dispose()
    $body.Dispose()
    $g.Dispose()
    $bitmap.Dispose()
}
$file = [IO.File]::Create((Join-Path $PSScriptRoot '..\src\Hud\channel.ico'))
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $writer.Write([byte]($sizes[$i] % 256))
        $writer.Write([byte]($sizes[$i] % 256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$images[$i].Length)
        $writer.Write([int]$offset)
        $offset += $images[$i].Length
    }
    foreach ($png in $images) { $writer.Write([byte[]]$png) }
} finally { $writer.Dispose() }
