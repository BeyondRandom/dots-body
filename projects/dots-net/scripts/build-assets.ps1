$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$assetDirectory=Join-Path $PSScriptRoot '../assets'
New-Item -ItemType Directory -Path $assetDirectory -Force | Out-Null
$sizes=@(16,20,24,32,40,48,64,128,256);$images=@()
foreach($size in $sizes){
 $bitmap=[Drawing.Bitmap]::new($size,$size);$g=[Drawing.Graphics]::FromImage($bitmap);$g.SmoothingMode='AntiAlias';$g.Clear([Drawing.Color]::Transparent);$g.ScaleTransform($size/256.0,$size/256.0)
 $background=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#101c2b'));$g.FillEllipse($background,8,8,240,240)
 $gradient=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(48,40),[Drawing.Point]::new(208,216),[Drawing.ColorTranslator]::FromHtml('#9de9ff'),[Drawing.ColorTranslator]::FromHtml('#638cff'))
 $pen=[Drawing.Pen]::new($gradient,11);$g.DrawEllipse($pen,48,48,160,160);$pen.Width=7;$g.DrawEllipse($pen,87,48,82,160);$g.DrawArc($pen,48,79,160,94,0,360)
 $orange=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#ffc16a'));$g.FillEllipse($orange,175,46,31,31)
 if($size -eq 256){$bitmap.Save((Join-Path $assetDirectory 'dots-net.png'),[Drawing.Imaging.ImageFormat]::Png)}
 $stream=[IO.MemoryStream]::new();$bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png);$images+=,$stream.ToArray();$stream.Dispose();$orange.Dispose();$pen.Dispose();$gradient.Dispose();$background.Dispose();$g.Dispose();$bitmap.Dispose()
}
$file=[IO.File]::Create((Join-Path $assetDirectory 'dots-net.ico'));$writer=[IO.BinaryWriter]::new($file);$writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count);$offset=6+16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++){$dimension=if($sizes[$i] -eq 256){0}else{$sizes[$i]};$writer.Write([byte]$dimension);$writer.Write([byte]$dimension);$writer.Write([byte]0);$writer.Write([byte]0);$writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([uint32]$images[$i].Length);$writer.Write([uint32]$offset);$offset+=$images[$i].Length}
foreach($bytes in $images){$writer.Write([byte[]]$bytes)}$writer.Dispose();$file.Dispose()
