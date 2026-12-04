# 바람 주문 아이콘(2026-12-04 — 직접 그림, 원작 아님): 트위스터(작은 회오리 셋)·토네이도(큰 회오리 하나)·허리케인(둘레를 도는 소용돌이)·
# 사이클론 아머(가운데 빛을 감싸는 바람 고리)·볼텍스(바닥에서 안으로 말려 드는 나선).
# 4배(192²)로 그려 48² 로 줄여 src/DiabloDefenceRemastered/OwnAssets/icons/<이름>.png 에 쓴다. 그림 정의는 Data/sprites/wind.json.
# 결정적이라 다시 돌려도 같은 파일이 나온다. 모양을 바꾸려면 여기 값을 고치고 다시 돌린다.
#   powershell -ExecutionPolicy Bypass -File tools\make-own-wind-icons.ps1
param([string]$Out = (Join-Path $PSScriptRoot '..\src\DiabloDefenceRemastered\OwnAssets\icons'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null
$Big = 192
$Size = 48

function New-Canvas {
    $bmp = New-Object System.Drawing.Bitmap $Big, $Big, ([System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.CompositingQuality = 'HighQuality'; $g.PixelOffsetMode = 'HighQuality'
    # 바탕: 위는 어두운 청록 하늘, 아래는 흙빛 — 다른 주문 아이콘처럼 칸을 꽉 채움
    $rect = New-Object System.Drawing.Rectangle 0, 0, $Big, $Big
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 34, 52, 56)), ([System.Drawing.Color]::FromArgb(255, 58, 48, 36)), 90.0
    $g.FillRectangle($bg, $rect); $bg.Dispose()
    # 가운데 은은한 빛
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddEllipse(-20, -10, $Big + 40, $Big + 30)
    $glow = New-Object System.Drawing.Drawing2D.PathGradientBrush $path
    $glow.CenterColor = [System.Drawing.Color]::FromArgb(90, 190, 215, 200)
    $glow.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 0, 0, 0))
    $g.FillPath($glow, $path); $glow.Dispose(); $path.Dispose()
    return @($bmp, $g)
}

# 회오리 하나: 바닥(cx, bottom)에서 높이 h, 위 반폭 top·아래 반폭 low 인 깔때기를 휘어진 타원 띠 n 개로
function Draw-Funnel($g, [double]$cx, [double]$bottom, [double]$h, [double]$low, [double]$top, [int]$n, [double]$lean, [int]$alpha) {
    for ($i = 0; $i -lt $n; $i++) {
        $t = $i / [double]($n - 1)
        $y = $bottom - $h * $t
        $rx = $low + ($top - $low) * [math]::Pow($t, 1.4)
        $ry = [math]::Max(2.0, $rx * 0.28)
        $x = $cx + $lean * $t * $t + 4 * [math]::Sin($t * 9)
        $a = [int]($alpha * (0.55 + 0.45 * $t))
        $w = [float](3.0 + 5.0 * (1 - $t))
        $back = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb([int]($a * 0.45), 150, 165, 160)), $w
        $front = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb($a, 228, 236, 226)), $w
        $box = New-Object System.Drawing.RectangleF ([float]($x - $rx)), ([float]($y - $ry)), ([float](2 * $rx)), ([float](2 * $ry))
        $start = [float](($i * 47) % 360)
        $g.DrawArc($back, $box, $start + 180, 150)    # 뒤쪽 반(어둡게)
        $g.DrawArc($front, $box, $start, 200)         # 앞쪽 반(밝게)
        $back.Dispose(); $front.Dispose()
    }
    # 바닥 흙먼지
    $dust = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb([int]($alpha * 0.5), 150, 128, 98))
    $g.FillEllipse($dust, [float]($cx - $low * 1.8), [float]($bottom - $low * 0.45), [float]($low * 3.6), [float]($low * 0.9))
    $dust.Dispose()
}

function Save-Icon($bmp, [string]$name) {
    $small = New-Object System.Drawing.Bitmap $Size, $Size, ([System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $g = [System.Drawing.Graphics]::FromImage($small)
    $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
    $attr = New-Object System.Drawing.Imaging.ImageAttributes
    $attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
    $g.DrawImage($bmp, (New-Object System.Drawing.Rectangle 0, 0, $Size, $Size), 0, 0, $Big, $Big, [System.Drawing.GraphicsUnit]::Pixel, $attr)
    # 테두리(어두운 1px) — 칸 안에서 아이콘 경계가 보이게
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 12, 14, 14)), 1
    $g.DrawRectangle($pen, 0, 0, $Size - 1, $Size - 1)
    $pen.Dispose(); $g.Dispose()
    $path = Join-Path $Out "$name.png"
    $small.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $small.Dispose()
    Write-Output "썼다: $path"
}

# 트위스터: 작은 회오리 셋(가운데가 앞)
$c = New-Canvas; $bmp = $c[0]; $g = $c[1]
Draw-Funnel $g 48 150 80 7 26 9 -10 200
Draw-Funnel $g 146 146 76 7 25 9 12 200
Draw-Funnel $g 96 172 112 9 36 11 6 255
$g.Dispose(); Save-Icon $bmp 'twister'; $bmp.Dispose()

# 토네이도: 큰 회오리 하나(위로 넓게 휘어짐)
$c = New-Canvas; $bmp = $c[0]; $g = $c[1]
Draw-Funnel $g 92 176 156 10 62 15 22 255
$g.Dispose(); Save-Icon $bmp 'tornado'; $bmp.Dispose()

# 허리케인: 가운데 눈을 도는 굵은 소용돌이 팔 넷 + 둘레 작은 회오리 기운
$c = New-Canvas; $bmp = $c[0]; $g = $c[1]
for ($arm = 0; $arm -lt 4; $arm++) {
    $pts = New-Object 'System.Collections.Generic.List[System.Drawing.PointF]'
    for ($k = 0; $k -le 40; $k++) {
        $t = $k / 40.0
        $ang = $arm * [math]::PI / 2 + $t * 3.4
        $r = 14 + 70 * $t
        $pts.Add((New-Object System.Drawing.PointF ([float](96 + $r * [math]::Cos($ang))), ([float](100 + $r * [math]::Sin($ang) * 0.62))))
    }
    for ($k = 1; $k -lt $pts.Count; $k++) {
        $t = $k / [double]$pts.Count
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb([int](255 * (1 - 0.6 * $t)), 225, 235, 228)), ([float](14 * (1 - $t) + 3))
        $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $g.DrawLine($pen, $pts[$k - 1], $pts[$k]); $pen.Dispose()
    }
}
$eye = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 30, 44, 46))
$g.FillEllipse($eye, 84, 92, 24, 16); $eye.Dispose()
$g.Dispose(); Save-Icon $bmp 'hurricane'; $bmp.Dispose()

# 사이클론 아머: 가운데 사람 빛(지켜지는 것)을 기울어진 바람 고리 셋이 감싼다
$c = New-Canvas; $bmp = $c[0]; $g = $c[1]
$core = New-Object System.Drawing.Drawing2D.GraphicsPath
$core.AddEllipse(66, 52, 60, 96)
$cb = New-Object System.Drawing.Drawing2D.PathGradientBrush $core
$cb.CenterColor = [System.Drawing.Color]::FromArgb(220, 230, 240, 230)
$cb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 120, 150, 140))
$g.FillPath($cb, $core); $cb.Dispose(); $core.Dispose()
foreach ($ring in @(@(132, 30, 0.0), @(100, 28, 0.9), @(66, 26, 1.8))) {
    $y = $ring[0]; $ry = $ring[1]; $phase = $ring[2]
    $box = New-Object System.Drawing.RectangleF 26, ([float]($y - $ry)), 140, ([float](2 * $ry))
    $back = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(110, 150, 165, 160)), 6
    $front = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 232, 240, 230)), 9
    $front.StartCap = 'Round'; $front.EndCap = 'Round'
    $start = [float](200 + 40 * $phase)
    $g.DrawArc($back, $box, $start, 140)          # 뒤쪽(어둡게)
    $g.DrawArc($front, $box, ($start + 160) % 360, 190)   # 앞쪽(밝게)
    $back.Dispose(); $front.Dispose()
}
$g.Dispose(); Save-Icon $bmp 'cyclone_armor'; $bmp.Dispose()

# 볼텍스: 바닥에 납작하게 깔린 나선 팔 셋이 가운데로 말려 들고, 가운데는 어둡게 꺼진 눈
$c = New-Canvas; $bmp = $c[0]; $g = $c[1]
for ($arm = 0; $arm -lt 3; $arm++) {
    $pts = New-Object 'System.Collections.Generic.List[System.Drawing.PointF]'
    for ($k = 0; $k -le 48; $k++) {
        $t = $k / 48.0
        $ang = $arm * 2 * [math]::PI / 3 + $t * 4.2
        $r = 84 * (1 - $t) + 6
        $pts.Add((New-Object System.Drawing.PointF ([float](96 + $r * [math]::Cos($ang))), ([float](112 + $r * [math]::Sin($ang) * 0.5))))
    }
    for ($k = 1; $k -lt $pts.Count; $k++) {
        $t = $k / [double]$pts.Count
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb([int](110 + 145 * $t), 225, 235, 226)), ([float](4 + 9 * [math]::Sin([math]::PI * $t)))
        $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $g.DrawLine($pen, $pts[$k - 1], $pts[$k]); $pen.Dispose()
    }
}
$eye = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 26, 34, 34))
$g.FillEllipse($eye, 84, 106, 24, 12); $eye.Dispose()
# 가운데서 솟는 가는 깔때기
Draw-Funnel $g 96 112 70 4 14 7 6 200
$g.Dispose(); Save-Icon $bmp 'vortex'; $bmp.Dispose()
