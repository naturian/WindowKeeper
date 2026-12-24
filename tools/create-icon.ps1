Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

$targetFile = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\icon.ico'))
$sizes = 16, 20, 24, 32, 48, 64, 128, 256
$pngs = @()

# Same geometry as IconRenderer.cs, based on a 16-unit grid and rounded to
# whole pixels. The colors are readable on light and dark backgrounds.
function Get-Pixels([int]$units, [int]$size) {
    [Math]::Max(1, [int][Math]::Round($units * $size / 16.0, [MidpointRounding]::ToZero))
}

foreach ($sz in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)

    # four corner marks
    $near = Get-Pixels 1 $sz
    $arm = Get-Pixels 4 $sz
    $thick = Get-Pixels 2 $sz
    $farArm = $sz - $near - $arm
    $farEdge = $sz - $near - $thick
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 128, 128, 128))
    foreach ($x in $near, $farArm) {
        foreach ($y in $near, $farEdge) { $g.FillRectangle($brush, $x, $y, $arm, $thick) }
    }
    foreach ($x in $near, $farEdge) {
        foreach ($y in $near, $farArm) { $g.FillRectangle($brush, $x, $y, $thick, $arm) }
    }
    $brush.Dispose()

    # the window in its place
    $width = Get-Pixels 6 $sz
    if (($sz - $width) % 2 -ne 0) { $width++ }
    $offset = ($sz - $width) / 2
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 43, 136, 216))
    $g.FillRectangle($brush, $offset, $offset, $width, $width)
    $brush.Dispose()

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngs += ,@($sz, $ms.ToArray())
    $ms.Dispose()
}

# write the ICO container (PNG entries, supported since Vista)
$fs = [System.IO.File]::Create($targetFile)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)                 # reserved
$bw.Write([uint16]1)                 # type: icon
$bw.Write([uint16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($entry in $pngs) {
    $sz = $entry[0]; $data = $entry[1]
    $bw.Write([byte]($sz -band 0xFF))  # 256 -> 0
    $bw.Write([byte]($sz -band 0xFF))
    $bw.Write([byte]0)                 # color count
    $bw.Write([byte]0)                 # reserved
    $bw.Write([uint16]1)               # planes
    $bw.Write([uint16]32)              # bit depth
    $bw.Write([uint32]$data.Length)
    $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($entry in $pngs) { $bw.Write($entry[1]) }
$bw.Close()

# sanity check: does the file load as an icon?
$test = New-Object System.Drawing.Icon($targetFile)
"Icon created: $targetFile ($([math]::Round((Get-Item $targetFile).Length / 1KB)) KB), default size $($test.Width)x$($test.Height)"
$test.Dispose()
