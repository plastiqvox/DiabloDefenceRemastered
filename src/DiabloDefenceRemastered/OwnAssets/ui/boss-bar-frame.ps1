param([string]$Out, [int]$Seed = 7)
# Boss health bar frame (2048x192 RGBA) - drawn by code with System.Drawing, 2026-11-28.
# Contract with UI/BossBarArt.cs: transparent channel x 208..1840, y 72..120;
# uniform stretchable band x 440..1608 (no unique ornaments there). Keep these if the art is replaced.
# Material: forged dark iron / worn pewter like the reliquary orb frame - multi-stop rod shading,
# bright bevel edges, fine grain noise and wear specks. Gothic pointed finials with a lancet window
# and quatrefoil at both ends. No logos, no franchise motifs.
Add-Type -AssemblyName System.Drawing
$W = 2048; $H = 192
$bmp = New-Object System.Drawing.Bitmap $W, $H, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
$g.Clear([System.Drawing.Color]::Transparent)
function C($a, $r, $gg, $b) { [System.Drawing.Color]::FromArgb($a, $r, $gg, $b) }
function Pen($c, $w) { $p = New-Object System.Drawing.Pen $c, $w; $p.LineJoin = 'Round'; $p }
function P($x, $y) { New-Object System.Drawing.PointF $x, $y }

# metal palette sampled from orb-reliquary.png (mostly dark warm iron, thin bright pewter edges)
$mDeep = C 255 16 15 13; $mDark = C 255 30 28 25; $mMid = C 255 52 48 42; $mLite = C 255 121 108 92; $mHi = C 255 217 206 184
$edge = C 255 5 5 6
$brass = C 255 150 124 84; $brassHi = C 255 205 182 136; $brassD = C 255 58 46 30

# rod shading: dark rim -> bright highlight near top -> mid -> dark -> faint bounce light at bottom
function Rod([float]$a, [float]$b, [bool]$vertical) {
  if ($vertical) { $p0 = P $a 0; $p1 = P $b 0 } else { $p0 = P 0 $a; $p1 = P 0 $b }
  $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush($p0, $p1, $mDark, $mDark)
  $cb = New-Object System.Drawing.Drawing2D.ColorBlend 7
  $cb.Colors = [System.Drawing.Color[]]@($mDeep, $mMid, $mLite, $mMid, $mDark, $mDeep, $mDark)
  $cb.Positions = [single[]]@(0, 0.08, 0.14, 0.24, 0.55, 0.85, 1)
  $br.InterpolationColors = $cb
  $br
}
function BrassRod([float]$a, [float]$b) {
  $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush((P 0 $a), (P 0 $b), $brass, $brass)
  $cb = New-Object System.Drawing.Drawing2D.ColorBlend 4
  $cb.Colors = [System.Drawing.Color[]]@($brassD, $brassHi, $brass, $brassD)
  $cb.Positions = [single[]]@(0, 0.3, 0.6, 1)
  $br.InterpolationColors = $cb
  $br
}

# 1. two rods (top rail y 50..72, bottom rail y 120..142), each its own cylinder shading
foreach ($rail in @(@(50, 72), @(120, 142))) {
  $y0 = $rail[0]; $y1 = $rail[1]
  $g.FillRectangle((Rod $y0 $y1 $false), 186, $y0, (1862 - 186), ($y1 - $y0))
  $g.DrawRectangle((Pen $edge 3), 186, $y0, (1862 - 186), ($y1 - $y0))
  # brass inlay groove along the middle of each rail
  $ym = ($y0 + $y1) / 2
  $g.FillRectangle((New-Object System.Drawing.SolidBrush (C 255 10 9 8)), 240, ($ym - 3), (1808 - 240), 6)
  $g.FillRectangle((BrassRod ($ym - 2) ($ym + 2)), 240, ($ym - 2), (1808 - 240), 4)
}
# inner lips against the glass channel: bright top-left bevel, dark lower bevel
$g.DrawLine((Pen $mHi 2), 206, 71, 1842, 71)
$g.DrawLine((Pen (C 255 8 7 7) 2), 206, 73, 1842, 73)
$g.DrawLine((Pen (C 255 8 7 7) 2), 206, 119, 1842, 119)
$g.DrawLine((Pen $mLite 2), 206, 121, 1842, 121)

function Finial([bool]$left) {
  $m = New-Object System.Drawing.Drawing2D.Matrix
  if (-not $left) { $m.Translate($W, 0); $m.Scale(-1, 1) }
  $g.Transform = $m
  # four-point concave Gothic star (same motif as the orb frame retainers) around a round medallion
  $cx = 112; $cy = 96
  $tips = @((P $cx 10), (P 198 $cy), (P $cx 182), (P 26 $cy))
  $star = New-Object System.Drawing.Drawing2D.GraphicsPath
  for ($t = 0; $t -lt 4; $t++) {
    $a = $tips[$t]; $b = $tips[($t + 1) % 4]
    $c1 = P ($a.X + ($cx - $a.X) * 0.38) ($a.Y + ($cy - $a.Y) * 0.38)
    $c2 = P ($b.X + ($cx - $b.X) * 0.38) ($b.Y + ($cy - $b.Y) * 0.38)
    $star.AddBezier($a, $c1, $c2, $b)
  }
  $star.CloseFigure()
  $g.FillPath((Rod 10 182 $false), $star)
  $g.DrawPath((Pen $edge 4), $star)
  # thin bright bevel on the upper-left edges (light from top-left), like the orb frame
  $hi = New-Object System.Drawing.Drawing2D.GraphicsPath
  $a = $tips[3]; $b = $tips[0]
  $hi.AddBezier((P ($a.X + 4) $a.Y), (P ($a.X + ($cx - $a.X) * 0.38 + 2) ($a.Y + ($cy - $a.Y) * 0.38 + 2)), (P ($b.X + ($cx - $b.X) * 0.38 + 2) ($b.Y + ($cy - $b.Y) * 0.38 + 2)), (P $b.X ($b.Y + 4)))
  $g.DrawPath((Pen (C 220 217 206 184) 2.5), $hi)
  # engraved groove with brass inlay from the medallion to each tip (tracery)
  foreach ($tp in $tips) {
    $dx = $tp.X - $cx; $dy = $tp.Y - $cy; $len = [math]::Sqrt($dx * $dx + $dy * $dy)
    $s0 = P ($cx + $dx / $len * 40) ($cy + $dy / $len * 40)
    $s1 = P ($tp.X - $dx / $len * 14) ($tp.Y - $dy / $len * 14)
    $g.DrawLine((Pen (C 255 8 7 6) 5), $s0, $s1)
    $g.DrawLine((Pen $brass 2), $s0, $s1)
  }
  # neck bar joining the medallion to the collar
  $g.FillRectangle((Rod 80 112 $false), 140, 80, 60, 32)
  $g.DrawRectangle((Pen $edge 3), 140, 80, 60, 32)
  $g.DrawLine((Pen $brassD 4), 140, 96, 200, 96)
  $g.DrawLine((Pen $brass 2), 140, 96, 200, 96)
  # medallion: dark iron ring, brass inlay ring, deep recess
  $g.FillEllipse((Rod 58 134 $false), ($cx - 38), ($cy - 38), 76, 76)
  $g.DrawEllipse((Pen $edge 4), ($cx - 38), ($cy - 38), 76, 76)
  $g.DrawEllipse((Pen $brassD 5), ($cx - 30), ($cy - 30), 60, 60)
  $g.DrawEllipse((Pen $brass 2.5), ($cx - 30), ($cy - 30), 60, 60)
  $g.FillEllipse((New-Object System.Drawing.SolidBrush (C 255 10 7 7)), ($cx - 25), ($cy - 25), 50, 50)
  $g.DrawArc((Pen (C 200 217 206 184) 2), ($cx - 37), ($cy - 37), 74, 74, 190, 80)
  # quatrefoil + small red stone
  $r = 9
  foreach ($d in @(@(-10, 0), @(10, 0), @(0, -10), @(0, 10))) {
    $g.DrawEllipse((Pen $brassD 4), ($cx + $d[0] - $r), ($cy + $d[1] - $r), (2 * $r), (2 * $r))
    $g.DrawEllipse((Pen $brassHi 2), ($cx + $d[0] - $r), ($cy + $d[1] - $r), (2 * $r), (2 * $r))
  }
  $g.FillEllipse((New-Object System.Drawing.SolidBrush (C 255 110 16 14)), ($cx - 6), ($cy - 6), 12, 12)
  $g.FillEllipse((New-Object System.Drawing.SolidBrush (C 230 240 110 90)), ($cx - 3), ($cy - 4), 4, 4)
  # collar ring wrapping the rail ends (vertical cylinder shading)
  $g.FillRectangle((Rod 192 244 $true), 192, 34, 52, 124)
  $g.DrawRectangle((Pen $edge 4), 192, 34, 52, 124)
  foreach ($bx in 200, 234) { $g.DrawLine((Pen $brassD 4), $bx, 40, $bx, 152); $g.DrawLine((Pen $brass 2), $bx, 40, $bx, 152) }
  foreach ($ry in 50, 142) {
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $edge), 209, ($ry - 8), 16, 16)
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $mMid), 210, ($ry - 7), 14, 14)
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $mHi), 213, ($ry - 5), 6, 6)
  }
  $g.ResetTransform()
}
Finial $true
Finial $false

# clear the channel
$g.CompositingMode = 'SourceCopy'
$g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::Transparent)), 208, 72, (1840 - 208), (120 - 72))
$g.Dispose()

# grain + wear: per-pixel noise on opaque pixels; noise is constant along x inside the stretch band
# (x 440..1608) so stretching does not smear it
$rect = New-Object System.Drawing.Rectangle 0, 0, $W, $H
$data = $bmp.LockBits($rect, 'ReadWrite', [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$bytes = New-Object byte[] ($data.Stride * $H)
[System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $bytes.Length)
$rng = New-Object System.Random $Seed
$rowNoise = New-Object double[] $H
for ($y = 0; $y -lt $H; $y++) { $rowNoise[$y] = ($rng.NextDouble() - 0.5) * 0.10 }
for ($y = 0; $y -lt $H; $y++) {
  for ($x = 0; $x -lt $W; $x++) {
    $i = $y * $data.Stride + $x * 4
    if ($bytes[$i + 3] -eq 0) { continue }
    if ($x -ge 440 -and $x -lt 1608) { $n = $rowNoise[$y] }
    else {
      $n = ($rng.NextDouble() - 0.5) * 0.16
      if ($rng.NextDouble() -lt 0.012) { $n -= 0.35 }
    }
    for ($c = 0; $c -lt 3; $c++) {
      $v = [int]($bytes[$i + $c] * (1 + $n))
      if ($v -lt 0) { $v = 0 } elseif ($v -gt 255) { $v = 255 }
      $bytes[$i + $c] = [byte]$v
    }
  }
}
[System.Runtime.InteropServices.Marshal]::Copy($bytes, 0, $data.Scan0, $bytes.Length)
$bmp.UnlockBits($data)
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
