$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$icons=@()
foreach($size in @(16,20,24,32,48,64,128,256)){
    $b=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform(($size/64),($size/64))
    $g.Clear([Drawing.Color]::Transparent)
    $path=[Drawing.Drawing2D.GraphicsPath]::new()
    foreach($c in @(@(1,1,180),@(35,1,270),@(35,35,0),@(1,35,90))) {
        $path.AddArc($c[0],$c[1],28,28,$c[2],90)
    }
    $path.CloseFigure()
    $brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(4,1),[Drawing.Point]::new(48,57),[Drawing.Color]::FromArgb(136,115,255),[Drawing.Color]::FromArgb(83,63,220))
    $g.FillPath($brush,$path)
    $pen=[Drawing.Pen]::new([Drawing.Color]::White,5.6)
    $pen.StartCap=$pen.EndCap=[Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
    $path.Reset()
    $path.AddLine(28,15,15,28)
    $path.AddLine(15,28,28,41)
    $g.DrawPath($pen,$path)
    $path.Reset()
    $path.AddLine(17,28,37,28)
    $path.AddBezier(37,28,48,28,49,32,49,46)
    $g.DrawPath($pen,$path)
    $ms=[IO.MemoryStream]::new()
    $b.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
    $icons+= [PSCustomObject]@{ Size=$size; Bytes=$ms.ToArray() }
    $ms.Dispose(); $pen.Dispose(); $brush.Dispose(); $path.Dispose(); $g.Dispose(); $b.Dispose()
}
$stream=[IO.File]::Create((Join-Path $PSScriptRoot '..\build\icon.ico'))
$w=[IO.BinaryWriter]::new($stream)
try {
    $w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]$icons.Count)
    $offset=6+16*$icons.Count
    foreach($im in $icons){
        $w.Write([byte]($im.Size%256));$w.Write([byte]($im.Size%256));$w.Write([uint16]0)
        $w.Write([uint16]1);$w.Write([uint16]32);$w.Write([uint32]$im.Bytes.Length);$w.Write([uint32]$offset)
        $offset+=$im.Bytes.Length
    }
    foreach($im in $icons){$w.Write([byte[]]$im.Bytes)}
} finally {$w.Dispose()}
