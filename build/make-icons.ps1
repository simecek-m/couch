# Vygeneruje ikonu Couche: tmavý zaoblený čtverec se zeleným bodem z loga.
# Výstup: src/Couch.Host/Assets/couch.ico a PNG ikony pro telefon v src/Couch.Web/public/icons.
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$icoPath = Join-Path $root 'src/Couch.Host/Assets/couch.ico'
$pngDir = Join-Path $root 'src/Couch.Web/public/icons'
New-Item -ItemType Directory -Force (Split-Path $icoPath) | Out-Null
New-Item -ItemType Directory -Force $pngDir | Out-Null

function New-IconBitmap([int]$size, [bool]$rounded) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0x12, 0x14, 0x17))
    if ($rounded) {
        $r = [Math]::Max(2, [int]($size * 0.22))
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = $r * 2
        $path.AddArc(0, 0, $d, $d, 180, 90)
        $path.AddArc($size - $d - 1, 0, $d, $d, 270, 90)
        $path.AddArc($size - $d - 1, $size - $d - 1, $d, $d, 0, 90)
        $path.AddArc(0, $size - $d - 1, $d, $d, 90, 90)
        $path.CloseFigure()
        $g.FillPath($bg, $path)
    } else {
        $g.FillRectangle($bg, 0, 0, $size, $size)
    }
    $green = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0x3E, 0xE0, 0x7F))
    $dot = $size * 0.44
    $off = ($size - $dot) / 2
    $g.FillEllipse($green, [single]$off, [single]$off, [single]$dot, [single]$dot)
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
$images = foreach ($s in $sizes) { , (Get-PngBytes (New-IconBitmap $s $true)) }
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
    $bmp = New-IconBitmap $s $false
    $bmp.Save((Join-Path $pngDir "icon-$s.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}
Write-Output "Ikony vytvořeny: $icoPath, $pngDir"
