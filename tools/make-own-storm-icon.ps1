# 썬더 스톰 아이콘(2026-12-04 — 직접 그림, 원작 아님): 어두운 먹구름 아래로 갈라져 내리꽂는 번개 둘.
# 4배(192²)로 그려 48² 로 줄여 src/DiabloDefenceRemastered/OwnAssets/icons/thunder_storm.png 에 쓴다. 그림 정의는 Data/sprites/storm.json.
# 결정적이라 다시 돌려도 같은 파일이 나온다(난수 없음 — 번개 꺾임은 아래 좌표 표).
#   powershell -ExecutionPolicy Bypass -File tools\make-own-storm-icon.ps1
param([string]$Out = (Join-Path $PSScriptRoot '..\src\DiabloDefenceRemastered\OwnAssets\icons'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null
$Big = 192
$Size = 48

$bmp = New-Object System.Drawing.Bitmap $Big, $Big, ([System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'; $g.CompositingQuality = 'HighQuality'; $g.PixelOffsetMode = 'HighQuality'
# 바탕: 위는 짙은 남색 밤하늘, 아래는 번개 빛이 비친 어두운 청보라
$rect = New-Object System.Drawing.Rectangle 0, 0, $Big, $Big
$bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 14, 18, 36)), ([System.Drawing.Color]::FromArgb(255, 40, 46, 84)), 90.0
$g.FillRectangle($bg, $rect); $bg.Dispose()
# 땅에 번진 번개 빛
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$path.AddEllipse(10, 120, 172, 100)
$glow = New-Object System.Drawing.Drawing2D.PathGradientBrush $path
$glow.CenterColor = [System.Drawing.Color]::FromArgb(150, 150, 190, 255)
$glow.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 0, 0, 0))
$g.FillPath($glow, $path); $glow.Dispose(); $path.Dispose()

# 번개: 꺾인 줄기를 세 겹(넓은 푸른 번짐 → 하늘색 몸 → 흰 심)
function Draw-Bolt($g, [float[]]$xy, [float]$scale) {
    $pts = New-Object 'System.Collections.Generic.List[System.Drawing.PointF]'
    for ($i = 0; $i -lt $xy.Count; $i += 2) { $pts.Add((New-Object System.Drawing.PointF $xy[$i], $xy[$i + 1])) }
    $arr = $pts.ToArray()
    foreach ($layer in @(@(22, 70, 90, 140, 255), @(10, 200, 150, 200, 255), @(4, 255, 245, 250, 255))) {
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb($layer[1], $layer[2], $layer[3], $layer[4])), ([float]($layer[0] * $scale))
        $pen.LineJoin = 'Round'; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $g.DrawLines($pen, $arr); $pen.Dispose()
    }
}
Draw-Bolt $g @(104, 40, 90, 78, 110, 92, 84, 136, 98, 146, 80, 178) 1.0
Draw-Bolt $g @(52, 46, 44, 74, 58, 84, 40, 122) 0.7
Draw-Bolt $g @(150, 44, 158, 70, 144, 82, 156, 112) 0.65

# 먹구름: 겹친 타원 여럿(아래가 조금 밝게)
$cloud = @(@(-10, -14, 90, 70), @(50, -24, 100, 76), @(110, -12, 96, 68), @(20, 12, 80, 46), @(86, 10, 90, 48))
foreach ($c in $cloud) {
    $r = New-Object System.Drawing.Rectangle $c[0], $c[1], $c[2], $c[3]
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush $r, ([System.Drawing.Color]::FromArgb(255, 30, 32, 46)), ([System.Drawing.Color]::FromArgb(255, 74, 78, 104)), 90.0
    $g.FillEllipse($br, $r); $br.Dispose()
}
$g.Dispose()

$small = New-Object System.Drawing.Bitmap $Size, $Size, ([System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
$g = [System.Drawing.Graphics]::FromImage($small)
$g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
$attr = New-Object System.Drawing.Imaging.ImageAttributes
$attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
$g.DrawImage($bmp, (New-Object System.Drawing.Rectangle 0, 0, $Size, $Size), 0, 0, $Big, $Big, [System.Drawing.GraphicsUnit]::Pixel, $attr)
# 테두리(어두운 1px) — 바람 아이콘과 같게
$pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 12, 14, 14)), 1
$g.DrawRectangle($pen, 0, 0, $Size - 1, $Size - 1)
$pen.Dispose(); $g.Dispose(); $bmp.Dispose()
$file = Join-Path $Out 'thunder_storm.png'
$small.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
$small.Dispose()
Write-Output "썼다: $file"
