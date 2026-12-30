# Draws the app icon and writes CornerTap.ico beside build.cmd. Run it again only when the picture changes.
Add-Type -AssemblyName System.Drawing
$ink = [System.Drawing.Color]::FromArgb(58,62,58)
$mark = [System.Drawing.Color]::FromArgb(190,196,186)
$lime = [System.Drawing.Color]::FromArgb(176,230,60)

# A rounded square; $radius is the corner radius.
function Get-Rounded($x, $y, $side, $radius) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $radius
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $side - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $side - $d, $y + $side - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $side - $d, $d, $d, 90, 90)
    $p.CloseFigure(); $p
}
function Get-Point($x, $y) { New-Object System.Drawing.Point($x, $y) }

# The picture, on 256 x 256.
$big = New-Object System.Drawing.Bitmap(256, 256)
$g = [System.Drawing.Graphics]::FromImage($big); $g.SmoothingMode = 'AntiAlias'
$brush = New-Object System.Drawing.SolidBrush($ink); $g.FillPath($brush, (Get-Rounded 8 8 240 52)); $brush.Dispose()
$pen = New-Object System.Drawing.Pen($mark, 28); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
$g.DrawLines($pen, [System.Drawing.Point[]]@((Get-Point 56 102), (Get-Point 56 56), (Get-Point 102 56)))
$g.DrawLines($pen, [System.Drawing.Point[]]@((Get-Point 154 56), (Get-Point 200 56), (Get-Point 200 102)))
$g.DrawLines($pen, [System.Drawing.Point[]]@((Get-Point 56 154), (Get-Point 56 200), (Get-Point 102 200)))
$pen.Dispose()
$brush = New-Object System.Drawing.SolidBrush($lime); $g.FillPath($brush, (Get-Rounded 122 122 96 24)); $brush.Dispose()
$g.Dispose()

function Get-Scaled($size) {
    $s = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($s); $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
    $g.DrawImage($big, 0, 0, $size, $size); $g.Dispose(); $s
}

# One entry's bytes: PNG at 256; below that a 32-bit bitmap with its mask, which csc and System.Drawing.Icon both read.
function Get-Entry($size) {
    $m = New-Object System.IO.MemoryStream
    if ($size -eq 256) { $big.Save($m, [System.Drawing.Imaging.ImageFormat]::Png); return ,$m.ToArray() }
    $b = Get-Scaled $size
    $data = $b.LockBits((New-Object System.Drawing.Rectangle(0, 0, $size, $size)), 'ReadOnly', 'Format32bppArgb')
    $px = New-Object byte[] ($size * $size * 4)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $px, 0, $px.Length)
    $b.UnlockBits($data); $b.Dispose()
    $maskRow = [int][math]::Floor(($size + 31) / 32) * 4
    $mask = New-Object byte[] ($maskRow * $size)
    $w = New-Object System.IO.BinaryWriter($m)
    $w.Write([int]40); $w.Write([int]$size); $w.Write([int](2 * $size)); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]0); $w.Write([int]($px.Length + $mask.Length)); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
    for ($y = 0; $y -lt $size; $y++) {
        $from = ($size - 1 - $y) * $size * 4 # bottom row first
        $w.Write($px, $from, $size * 4)
        for ($x = 0; $x -lt $size; $x++) {
            if ($px[$from + $x * 4 + 3] -eq 0) { $at = $y * $maskRow + [int][math]::Floor($x / 8); $mask[$at] = $mask[$at] -bor (0x80 -shr ($x % 8)) }
        }
    }
    $w.Write($mask); $w.Flush(); ,$m.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$entries = foreach ($size in $sizes) { ,(Get-Entry $size) }
$out = Join-Path (Split-Path $PSScriptRoot -Parent) 'CornerTap.ico'
$file = New-Object System.IO.BinaryWriter([System.IO.File]::Create($out))
$file.Write([int16]0); $file.Write([int16]1); $file.Write([int16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $side = [byte]($sizes[$i] % 256) # 256 is written as 0
    $file.Write($side); $file.Write($side); $file.Write([byte]0); $file.Write([byte]0); $file.Write([int16]1); $file.Write([int16]32)
    $file.Write([int]$entries[$i].Length); $file.Write([int]$offset); $offset += $entries[$i].Length
}
foreach ($entry in $entries) { $file.Write([byte[]]$entry) }
$file.Close(); $big.Dispose()
Write-Output "Wrote $out"
