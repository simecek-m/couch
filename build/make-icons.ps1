# Vygeneruje ikonu Couche: tmavý čtverec s pixelovým ovladačem a oranžovým kabelem z loga (výchozí barva; ikona se s tématem nemění).
# Výstup: src/Couch.Host/Assets/couch.ico a PNG ikony pro telefon v src/Couch.Web/public/icons.
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$icoPath = Join-Path $root 'src/Couch.Host/Assets/couch.ico'
$pngDir = Join-Path $root 'src/Couch.Web/public/icons'
New-Item -ItemType Directory -Force (Split-Path $icoPath) | Out-Null
New-Item -ItemType Directory -Force $pngDir | Out-Null

function Fill-Cells($g, $brush, [double]$unit, $rects) {
    foreach ($r in $rects) {
        $x = [Math]::Round($r[0] * $unit)
        $y = [Math]::Round($r[1] * $unit)
        $w = [Math]::Round(($r[0] + $r[2]) * $unit) - $x
        $h = [Math]::Round(($r[1] + $r[3]) * $unit) - $y
        $g.FillRectangle($brush, [int]$x, [int]$y, [int][Math]::Max(1, $w), [int][Math]::Max(1, $h))
    }
}

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    # Pixelové logo: bez vyhlazování, ostré hrany.
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::None
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0x14, 0x14, 0x17))
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xF2, 0xF2, 0xF5))
    $accent = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xFF, 0x9E, 0x42))
    $g.FillRectangle($bg, 0, 0, $size, $size)
    # Mřížka 16 × 16: bílé tělo ovladače, tmavý kříž, oranžový kabel a tlačítka.
    $unit = $size / 16.0
    Fill-Cells $g $white $unit @(, @(3, 8, 10, 5))
    Fill-Cells $g $bg $unit @(@(5, 9, 1, 1), @(4, 10, 3, 1), @(5, 11, 1, 1))
    Fill-Cells $g $accent $unit @(@(7, 5, 1, 3), @(8, 4, 3, 1), @(11, 2, 1, 2), @(10, 10, 1, 1), @(11, 9, 1, 1))
    $g.Dispose()
    return $bmp
}

function Get-PngBytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return , $ms.ToArray()
}

# ICO s PNG obrázky (podporováno od Windows Vista).
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$images = foreach ($s in $sizes) { , (Get-PngBytes (New-IconBitmap $s)) }
$fs = [System.IO.File]::Create($icoPath)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$images[$i].Length); $w.Write([UInt32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Close()

# Telefon: apple-touch-icon bez průhlednosti (iOS si roh zaoblí sám), manifest ikony.
foreach ($s in 180, 192, 512) {
    $bmp = New-IconBitmap $s
    $bmp.Save((Join-Path $pngDir "icon-$s.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}
Write-Output "Ikony vytvořeny: $icoPath, $pngDir"
