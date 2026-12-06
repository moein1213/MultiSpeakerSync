param(
    [string]$OutIcoPath = (Join-Path (Split-Path $PSScriptRoot -Parent) 'assets\app.ico'),
    [string]$OutPreviewPng = (Join-Path (Split-Path $PSScriptRoot -Parent) 'assets\icon_preview.png')
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Render-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [float]$size
    $pad = $s * 0.04
    $box = $s - ($pad * 2)
    $radius = $box * 0.24

    # Deep slate outer rim + crisp teal hardware-inspired dial surface
    $bgPath = New-RoundedRectPath $pad $pad $box $box $radius
    [System.Drawing.PointF]$pt1 = New-Object System.Drawing.PointF($pad, $pad)
    [System.Drawing.PointF]$pt2 = New-Object System.Drawing.PointF(($pad + $box), ($pad + $box))
    $c1 = [System.Drawing.Color]::FromArgb(255, 15, 118, 110)
    $c2 = [System.Drawing.Color]::FromArgb(255, 15, 23, 42)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush($pt1, $pt2, $c1, $c2)
    $g.FillPath($grad, $bgPath)

    $rimPenWidth = [Math]::Max([float]1.0, [float]($s * 0.03))
    $rimPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(140, 153, 246, 228), $rimPenWidth)
    $g.DrawPath($rimPen, $bgPath)

    # Dual acoustic speaker & synchronized center wave motif
    $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $mintColor = [System.Drawing.Color]::FromArgb(255, 153, 246, 228)
    $mintPenWidth = [Math]::Max([float]1.3, [float]($s * 0.065))
    $mintPen1 = New-Object System.Drawing.Pen($mintColor, $mintPenWidth)
    $mintPen1.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $mintPen1.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    $whitePenWidth = [Math]::Max([float]1.4, [float]($s * 0.072))
    $whitePen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $whitePenWidth)
    $whitePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $whitePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    # Left speaker cone (facing right into shared sync wave)
    $leftPoly = New-Object 'System.Drawing.PointF[]' 6
    $leftPoly[0] = New-Object System.Drawing.PointF([float]($s * 0.16), [float]($s * 0.41))
    $leftPoly[1] = New-Object System.Drawing.PointF([float]($s * 0.25), [float]($s * 0.41))
    $leftPoly[2] = New-Object System.Drawing.PointF([float]($s * 0.37), [float]($s * 0.29))
    $leftPoly[3] = New-Object System.Drawing.PointF([float]($s * 0.37), [float]($s * 0.71))
    $leftPoly[4] = New-Object System.Drawing.PointF([float]($s * 0.25), [float]($s * 0.59))
    $leftPoly[5] = New-Object System.Drawing.PointF([float]($s * 0.16), [float]($s * 0.59))
    $g.FillPolygon($whiteBrush, $leftPoly)

    # Right speaker cone (mirrored, facing left into shared sync wave)
    $rightPoly = New-Object 'System.Drawing.PointF[]' 6
    $rightPoly[0] = New-Object System.Drawing.PointF([float]($s * 0.84), [float]($s * 0.41))
    $rightPoly[1] = New-Object System.Drawing.PointF([float]($s * 0.75), [float]($s * 0.41))
    $rightPoly[2] = New-Object System.Drawing.PointF([float]($s * 0.63), [float]($s * 0.29))
    $rightPoly[3] = New-Object System.Drawing.PointF([float]($s * 0.63), [float]($s * 0.71))
    $rightPoly[4] = New-Object System.Drawing.PointF([float]($s * 0.75), [float]($s * 0.59))
    $rightPoly[5] = New-Object System.Drawing.PointF([float]($s * 0.84), [float]($s * 0.59))
    $g.FillPolygon($whiteBrush, $rightPoly)

    # Synchronized concentric stereo pulse bars in center
    $cx = [float]($s * 0.50)
    $g.DrawLine($mintPen1, [float]($cx - $s * 0.075), [float]($s * 0.39), [float]($cx - $s * 0.075), [float]($s * 0.61))
    $g.DrawLine($whitePen, $cx, [float]($s * 0.28), $cx, [float]($s * 0.72))
    $g.DrawLine($mintPen1, [float]($cx + $s * 0.075), [float]($s * 0.39), [float]($cx + $s * 0.075), [float]($s * 0.61))

    $rimPen.Dispose()
    $grad.Dispose()
    $bgPath.Dispose()
    $whiteBrush.Dispose()
    $mintPen1.Dispose()
    $whitePen.Dispose()
    $g.Dispose()
    return $bmp
}

$sizes = @(16, 24, 32, 48, 64, 256)
$pngBlobs = New-Object System.Collections.Generic.List[byte[]]

foreach ($sz in $sizes) {
    $bmp = Render-IconBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBlobs.Add($ms.ToArray())
    if ($sz -eq 256 -and -not [string]::IsNullOrEmpty($OutPreviewPng)) {
        $bmp.Save($OutPreviewPng, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    $ms.Dispose()
    $bmp.Dispose()
}

$outDir = Split-Path $OutIcoPath -Parent
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }

$fs = New-Object System.IO.FileStream($OutIcoPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$bw = New-Object System.IO.BinaryWriter($fs)

# ICONDIR: Reserved(2)=0, Type(2)=1, Count(2)=N
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $blob = $pngBlobs[$i]
    $dimByte = if ($sz -ge 256) { [Byte]0 } else { [Byte]$sz }
    $bw.Write($dimByte)            # bWidth
    $bw.Write($dimByte)            # bHeight
    $bw.Write([Byte]0)             # bColorCount
    $bw.Write([Byte]0)             # bReserved
    $bw.Write([UInt16]1)           # wPlanes
    $bw.Write([UInt16]32)          # wBitCount
    $bw.Write([UInt32]$blob.Length)# dwBytesInRes
    $bw.Write([UInt32]$offset)     # dwImageOffset
    $offset += $blob.Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write($pngBlobs[$i])
}
$bw.Flush()
$bw.Dispose()
$fs.Dispose()

Write-Output "Generated multi-resolution icon: $OutIcoPath ($( (Get-Item $OutIcoPath).Length ) bytes)"
