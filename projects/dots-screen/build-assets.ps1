$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assetDirectory = Join-Path $PSScriptRoot 'assets'
# Render the same original vector geometry at each native Windows icon size.
$sizes = @(16,20,24,32,40,48,64,128,256)
$images = @()
foreach ($size in $sizes) {
    $bitmap = [Drawing.Bitmap]::new($size,$size)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = 'AntiAlias'
    $graphics.Clear([Drawing.Color]::Transparent)
    $graphics.ScaleTransform($size/256.0,$size/256.0)
    $background = [Drawing.Drawing2D.GraphicsPath]::new()
    $background.AddArc(12,12,124,124,180,90)
    $background.AddArc(120,12,124,124,270,90)
    $background.AddArc(120,120,124,124,0,90)
    $background.AddArc(12,120,124,124,90,90)
    $background.CloseFigure()
    $navy = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#101c2b'))
    $graphics.FillPath($navy,$background)
    $gradient = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(36,30),[Drawing.Point]::new(220,226),[Drawing.ColorTranslator]::FromHtml('#a2ffed'),[Drawing.ColorTranslator]::FromHtml('#6395ff'))
    $pen = [Drawing.Pen]::new($gradient,15)
    $pen.StartCap='Round'; $pen.EndCap='Round'; $pen.LineJoin='Round'
    foreach ($points in @(@(91,55,55,55,55,91),@(165,55,201,55,201,91),@(55,145,55,181,91,181),@(201,145,201,181,165,181))) {
        $line = [Drawing.PointF[]]@([Drawing.PointF]::new($points[0],$points[1]),[Drawing.PointF]::new($points[2],$points[3]),[Drawing.PointF]::new($points[4],$points[5]))
        $graphics.DrawLines($pen,$line)
    }
    $pen.Width=13; $graphics.DrawEllipse($pen,98,88,60,60)
    $center = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#b4fff0'))
    $graphics.FillEllipse($center,118,108,20,20)
    $dotIndex=0
    foreach ($hex in @('#4a8b9b','#66d7cc','#c4fff4')) {
        $dot=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($hex))
        $graphics.FillEllipse($dot,100+23*$dotIndex,206,10,10);$dot.Dispose();$dotIndex++
    }
    if ($size -eq 256) { $bitmap.Save((Join-Path $assetDirectory 'dots-screen.png'),[Drawing.Imaging.ImageFormat]::Png) }
    $stream = [IO.MemoryStream]::new();$bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    $images += ,$stream.ToArray()
    $stream.Dispose();$center.Dispose();$pen.Dispose();$gradient.Dispose();$navy.Dispose();$background.Dispose();$graphics.Dispose();$bitmap.Dispose()
}
$file=[IO.File]::Create((Join-Path $assetDirectory 'dots-screen.ico'))
$writer=[IO.BinaryWriter]::new($file)
$writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++) {
    $dimension=if($sizes[$i] -eq 256){0}else{$sizes[$i]}
    $writer.Write([byte]$dimension);$writer.Write([byte]$dimension);$writer.Write([byte]0);$writer.Write([byte]0)
    $writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([uint32]$images[$i].Length);$writer.Write([uint32]$offset)
    $offset+=$images[$i].Length
}
foreach($bytes in $images){$writer.Write([byte[]]$bytes)}
$writer.Dispose();$file.Dispose()

# Use the same logo and palette on the installer welcome and finish panels.
$banner = [Drawing.Bitmap]::new(164, 314)
$surface = [Drawing.Graphics]::FromImage($banner)
$surface.SmoothingMode = 'AntiAlias'
$surface.InterpolationMode = 'HighQualityBicubic'
$colors = [Drawing.Drawing2D.LinearGradientBrush]::new(
    [Drawing.Point]::new(0,0), [Drawing.Point]::new(164,314),
    [Drawing.ColorTranslator]::FromHtml('#101c2b'), [Drawing.ColorTranslator]::FromHtml('#243e55'))
$surface.FillRectangle($colors, 0, 0, 164, 314)
$accent = [Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml('#3d6481'), 1)
foreach ($radius in @(55,69,83,97)) {
    $surface.DrawEllipse($accent, 82-$radius, 122-$radius, 2*$radius, 2*$radius)
}
$logo = [Drawing.Image]::FromFile((Join-Path $assetDirectory 'dots-screen.png'))
$surface.DrawImage($logo, 27, 67, 110, 110)
$banner.Save((Join-Path $assetDirectory 'setup-banner.bmp'), [Drawing.Imaging.ImageFormat]::Bmp)
$logo.Dispose()
$accent.Dispose()
$colors.Dispose()
$surface.Dispose()
$banner.Dispose()
