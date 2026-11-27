# Génère assets\EdgeBand.ico (16 à 256 px, entrées PNG) : un écran bleu dont le bord gauche est condamné.
# Usage : powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
param([string]$Out = (Join-Path $PSScriptRoot "..\assets\EdgeBand.ico"))

Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256

function New-RoundedPath([System.Drawing.RectangleF]$r, [float]$rad) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Max(0.5, $rad * 2)
    $p.AddArc($r.X, $r.Y, $d, $d, 180, 90)
    $p.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
    $p.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
    $p.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconPng([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.Clear([System.Drawing.Color]::Transparent)

    $u = $s / 32.0
    # Cadre de l'écran
    $frame = New-Object System.Drawing.RectangleF((1.5 * $u), (4 * $u), (29 * $u), (19.5 * $u))
    $fp = New-RoundedPath $frame (3 * $u)
    $g.FillPath((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 32, 36, 44))), $fp)

    # Dalle bleue en dégradé
    $inset = [Math]::Max(1.0, 1.6 * $u)
    $screen = New-Object System.Drawing.RectangleF(($frame.X + $inset), ($frame.Y + $inset), ($frame.Width - 2 * $inset), ($frame.Height - 2 * $inset))
    $sp = New-RoundedPath $screen (1.8 * $u)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush($screen,
        [System.Drawing.Color]::FromArgb(255, 86, 168, 255), [System.Drawing.Color]::FromArgb(255, 40, 90, 220), 45)
    $g.FillPath($grad, $sp)

    # Bande condamnée (noire) à gauche, découpée dans la dalle
    $g.SetClip($sp)
    $bandW = $screen.Width * 0.30
    $g.FillRectangle((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 8, 8, 10))), $screen.X, $screen.Y, $bandW, $screen.Height)
    if ($s -ge 32) {
        # Fin liseré clair au bord de la bande
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(200, 200, 230, 255), [Math]::Max(1.0, 0.8 * $u))
        $g.DrawLine($pen, ($screen.X + $bandW), $screen.Y, ($screen.X + $bandW), $screen.Bottom)
    }
    $g.ResetClip()

    # Pied
    $foot = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 32, 36, 44))
    $g.FillRectangle($foot, (14 * $u), $frame.Bottom, (4 * $u), (3.2 * $u))
    $bp = New-RoundedPath (New-Object System.Drawing.RectangleF((9 * $u), ($frame.Bottom + 3 * $u), (14 * $u), (2.4 * $u))) (1.2 * $u)
    $g.FillPath($foot, $bp)

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    return , $ms.ToArray()
}

$images = foreach ($s in $sizes) { , (New-IconPng $s) }
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$fs = [System.IO.File]::Create($Out); $w = New-Object System.IO.BinaryWriter($fs)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Close()

# Aperçu 256 px pour le README
$png = Join-Path (Split-Path $Out) "EdgeBand-256.png"
[System.IO.File]::WriteAllBytes($png, $images[-1])
"OK : $Out"
