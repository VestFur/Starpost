$ErrorActionPreference="Stop"
Add-Type -AssemblyName System.Drawing
$root=Split-Path -Parent $PSScriptRoot
$outDir=Join-Path $root "assets"
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$sizes=@(16,24,32,48,64,128,256)
$pngs=@()
foreach($s in $sizes){
  $bmp=New-Object System.Drawing.Bitmap $s,$s ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g=[System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode=[System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $g.PixelOffsetMode=[System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $rect=New-Object System.Drawing.Rectangle 0,0,$s,$s
  $path=New-Object System.Drawing.Drawing2D.GraphicsPath
  $r=[single]($s*0.22); $d=$r*2
  $path.AddArc(0,0,$d,$d,180,90); $path.AddArc($s-$d,0,$d,$d,270,90)
  $path.AddArc($s-$d,$s-$d,$d,$d,0,90); $path.AddArc(0,$s-$d,$d,$d,90,90); $path.CloseFigure()
  $bg=New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,([System.Drawing.Color]::FromArgb(255,20,34,66)),([System.Drawing.Color]::FromArgb(255,11,18,40)),45
  $g.FillPath($bg,$path)
  $ring=New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(150,255,207,119)),([single][Math]::Max(1,$s*0.035))
  $g.DrawPath($ring,$path)
  function Star($cx,$cy,$outer,$inner,$points){
    $pts=New-Object System.Collections.Generic.List[System.Drawing.PointF]
    for($i=0;$i -lt $points*2;$i++){ $a=-[Math]::PI/2 + $i*[Math]::PI/$points; $rr=if($i%2 -eq 0){$outer}else{$inner}; $pts.Add((New-Object System.Drawing.PointF ([single]($cx+[Math]::Cos($a)*$rr)),([single]($cy+[Math]::Sin($a)*$rr)))) }
    return $pts.ToArray()
  }
  $p=Star ($s*0.5) ($s*0.49) ($s*0.30) ($s*0.105) 4
  $gold=New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,([System.Drawing.Color]::FromArgb(255,255,231,172)),([System.Drawing.Color]::FromArgb(255,255,183,74)),90
  $g.FillPolygon($gold,$p)
  $p2=Star ($s*0.76) ($s*0.24) ($s*0.075) ($s*0.026) 4
  $g.FillPolygon((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(230,255,245,212))),$p2)
  $ms=New-Object System.IO.MemoryStream
  $bmp.Save($ms,[System.Drawing.Imaging.ImageFormat]::Png)
  $pngs+=,$ms.ToArray()
  $g.Dispose(); $bmp.Dispose(); $ms.Dispose(); $bg.Dispose(); $ring.Dispose(); $gold.Dispose(); $path.Dispose()
}
$ico=Join-Path $outDir "Starpost.ico"
$fs=[System.IO.File]::Create($ico); $bw=New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++){ $s=$sizes[$i]; $bw.Write([byte]($(if($s -ge 256){0}else{$s}))); $bw.Write([byte]($(if($s -ge 256){0}else{$s}))); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset); $offset+=$pngs[$i].Length }
foreach($png in $pngs){ $bw.Write($png) }
$bw.Dispose(); $fs.Dispose()
Copy-Item $ico (Join-Path $root "Installer/Wizard/Starpost.ico") -Force
Write-Output ("ICO="+$ico+" bytes="+(Get-Item $ico).Length)