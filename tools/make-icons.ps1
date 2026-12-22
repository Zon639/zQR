# Vẽ biểu tượng zQR: windows/zQR/zQR.ico và extension/icons/*.png. Chỉ cần chạy lại khi muốn đổi biểu tượng.
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot

function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $u = $size / 16.0
    $blue = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(27, 110, 243))
    $white = [System.Drawing.Brushes]::White

    # Nền bo góc
    $r = 7 * $u; $e = $size - $r
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $r, $r, 180, 90); $path.AddArc($e, 0, $r, $r, 270, 90)
    $path.AddArc($e, $e, $r, $r, 0, 90); $path.AddArc(0, $e, $r, $r, 90, 90)
    $path.CloseFigure()
    $g.FillPath($blue, $path)

    # Ba ô định vị của mã QR, ô thứ tư là chữ z
    $g.SmoothingMode = 'None'
    foreach ($p in @(@(3, 3), @(9, 3), @(3, 9))) {
        $g.FillRectangle($white, [float]($p[0] * $u), [float]($p[1] * $u), [float](4 * $u), [float](4 * $u))
        $g.FillRectangle($blue, [float](($p[0] + 1.25) * $u), [float](($p[1] + 1.25) * $u), [float](1.5 * $u), [float](1.5 * $u))
    }
    $g.SmoothingMode = 'AntiAlias'
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([float](1.2 * $u))
    $pen.LineJoin = 'Miter'
    $pts = @(@(9, 9.6), @(12.4, 9.6), @(9.6, 12.4), @(13, 12.4)) | ForEach-Object {
        New-Object System.Drawing.PointF ([float]($_[0] * $u)), ([float]($_[1] * $u))
    }
    $g.DrawLines($pen, [System.Drawing.PointF[]]$pts)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

New-Item -ItemType Directory -Force "$root\extension\icons" | Out-Null
foreach ($s in 16, 32, 48, 128) { [System.IO.File]::WriteAllBytes("$root\extension\icons\$s.png", (New-IconPng $s)) }

# File .ico chứa nhiều ảnh PNG
$sizes = 16, 20, 24, 32, 48, 256
$images = @($sizes | ForEach-Object { , (New-IconPng $_) })
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = [byte]($sizes[$i] % 256)
    $w.Write($dim); $w.Write($dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write([byte[]]$img) }
$w.Flush()
[System.IO.File]::WriteAllBytes("$root\windows\zQR\zQR.ico", $out.ToArray())
