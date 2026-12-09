# Génère l'icône de Rempart (bouclier vert à créneaux + losange) : rempart.ico (16 à 256 px) et un aperçu PNG.
# Usage : powershell -File make-icon.ps1
Add-Type -AssemblyName System.Drawing
$dir = $PSScriptRoot

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $k = $size / 256.0
    $g.ScaleTransform($k, $k)

    # Silhouette du bouclier
    $shield = New-Object System.Drawing.Drawing2D.GraphicsPath
    $shield.AddLine(60, 18, 196, 18)
    $shield.AddArc(196, 18, 28, 28, 270, 90)
    $shield.AddLine(224, 32, 224, 128)
    $shield.AddBezier(224, 128, 224, 192, 176, 226, 128, 244)
    $shield.AddBezier(128, 244, 80, 226, 32, 192, 32, 128)
    $shield.AddLine(32, 128, 32, 32)
    $shield.AddArc(32, 18, 28, 28, 180, 90)
    $shield.CloseFigure()

    # Créneaux du rempart (visibles à partir de 32 px)
    $region = New-Object System.Drawing.Region $shield
    if ($size -ge 32) {
        $region.Exclude((New-Object System.Drawing.RectangleF 84, 10, 26, 36))
        $region.Exclude((New-Object System.Drawing.RectangleF 146, 10, 26, 36))
    }

    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF 128, 10), (New-Object System.Drawing.PointF 128, 246),
        [System.Drawing.Color]::FromArgb(255, 0x6B, 0xE0, 0xA6), [System.Drawing.Color]::FromArgb(255, 0x1F, 0x86, 0x58))
    $g.FillRegion($grad, $region)

    # Losange central (la marque Rempart)
    $cx = 128; $cy = 130; $r = if ($size -ge 32) { 48 } else { 58 }
    $diamond = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF $cx, ($cy - $r)),
        (New-Object System.Drawing.PointF ($cx + $r), $cy),
        (New-Object System.Drawing.PointF $cx, ($cy + $r)),
        (New-Object System.Drawing.PointF ($cx - $r), $cy))
    $dark = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0x1A, 0x1C, 0x21))
    $g.FillPolygon($dark, $diamond)

    # Reflet discret sur le losange (grandes tailles seulement)
    if ($size -ge 48) {
        $shine = [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF $cx, ($cy - $r + 14)),
            (New-Object System.Drawing.PointF ($cx + $r - 14), $cy),
            (New-Object System.Drawing.PointF $cx, $cy),
            (New-Object System.Drawing.PointF ($cx - $r + 14), $cy))
        $g.FillPolygon((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(60, 0x6B, 0xE0, 0xA6))), $shine)
    }
    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
# Petites tailles au format bitmap Windows (DIB 32 bits), la plus compatible ; 256 px en PNG.
function ConvertTo-Dib([System.Drawing.Bitmap]$bmp) {
    $s = $bmp.Width
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $ms
    $bw.Write([uint32]40); $bw.Write([int32]$s); $bw.Write([int32]($s * 2))
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]0)
    $bw.Write([uint32]0); $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([uint32]0); $bw.Write([uint32]0)
    for ($y = $s - 1; $y -ge 0; $y--) {          # lignes de bas en haut
        for ($x = 0; $x -lt $s; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A)
        }
    }
    $maskRow = [int]([math]::Ceiling($s / 32.0) * 4)  # masque AND vide : la transparence vient du canal alpha
    $bw.Write((New-Object byte[] ($maskRow * $s)))
    $bw.Flush()
    return ,$ms.ToArray()
}

$pngs = foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    if ($s -ge 256) {
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Save((Join-Path $dir 'rempart-256.png'), [System.Drawing.Imaging.ImageFormat]::Png)
        $data = $ms.ToArray()
    } else {
        $data = ConvertTo-Dib $bmp
    }
    $bmp.Dispose()
    ,$data
}

# Assemblage du fichier .ico (entrées PNG)
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$len); $w.Write([uint32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $w.Write($p) }
[System.IO.File]::WriteAllBytes((Join-Path $dir 'rempart.ico'), $out.ToArray())
"Icône créée : $(Join-Path $dir 'rempart.ico') ($($sizes.Count) tailles)"
