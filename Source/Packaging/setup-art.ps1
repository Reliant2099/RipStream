# Draw the wizard's side panel using the same mark as the offline guide.
param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$bitmap = [Drawing.Bitmap]::new(656,1256)
$g = [Drawing.Graphics]::FromImage($bitmap)
$g.SmoothingMode = 'AntiAlias'
$g.InterpolationMode = 'HighQualityBicubic'
$g.TextRenderingHint = 'AntiAliasGridFit'
$rect = [Drawing.Rectangle]::new(0,0,656,1256)
$gradient = [Drawing.Drawing2D.LinearGradientBrush]::new($rect,[Drawing.Color]::FromArgb(16,29,40),[Drawing.Color]::FromArgb(10,54,55),67.0)
$g.FillRectangle($gradient, $rect)
$gradient.Dispose()
for ($i=0; $i -lt 30; $i++) {
    $points = [Drawing.PointF[]]::new(166)
    for ($x=0; $x -lt $points.Length; $x++) {
        $t = $x/165.0
        $y = 855 + 12*$i + [Math]::Sin(5.9*$t - 0.075*$i)*106 + [Math]::Cos(10*$t+0.04*$i)*46
        $points[$x] = [Drawing.PointF]::new(($x*4),$y)
    }
    $pen = [Drawing.Pen]::new([Drawing.Color]::FromArgb((210 - 5*$i),116,241,199),2.7)
    $g.DrawLines($pen,$points)
    $pen.Dispose()
}
$mark=[Drawing.Image]::FromFile((Resolve-Path (Join-Path $PSScriptRoot '..\Manual\logo.png')).Path)
$g.DrawImage($mark,200,263,256,256)
$mark.Dispose()
$font = [Drawing.Font]::new('Segoe UI',76,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
$center = [Drawing.StringFormat]::new()
$center.Alignment='Center'
$g.DrawString('RipStream',$font,[Drawing.Brushes]::White,328,568,$center)
$center.Dispose()
$font.Dispose()
$g.Dispose()
$bitmap.Save($Output,[Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()
