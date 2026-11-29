# 직접 만든 아이템 원화(투명 정사각 PNG)를 게임용 1배·4배 그림으로 줄인다(2026-11-29 — 영혼의 파편 dark_shard 첫 판).
# 1배 = OwnAssets/items/<이름>.png(64²), 4배 = OwnAssets/remaster/own/items/<이름>.png(256² — overlay-own.json 에 "own/items/<이름>.png" scale 4 로 적혀 있어야 함).
# 그림 정의는 Data/sprites/items_own.json(sheet·frame 64, origin = 아이템 밑동). 원화를 바꾸면 같은 이름으로 다시 돌리면 된다.
#   powershell -ExecutionPolicy Bypass -File tools\make-own-item-icon.ps1 -Source src\DiabloDefenceRemastered\OwnAssets\ui\dark-shard.png -Name dark_shard
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Name,
    [int]$Size = 64
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$own = Join-Path $PSScriptRoot '..\src\DiabloDefenceRemastered\OwnAssets'
$src = [System.Drawing.Image]::FromFile((Resolve-Path $Source).Path)
try {
    foreach ($pair in @(@($Size, (Join-Path $own "items\$Name.png")), @(($Size * 4), (Join-Path $own "remaster\own\items\$Name.png")))) {
        $n = $pair[0]; $out = $pair[1]
        New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null
        # premultiplied 바탕에 고품질 축소 — 투명 가장자리가 검게 번지지 않게, 가장자리 늘이기(TileFlipXY)로 테두리 어두워짐 방지
        $bmp = New-Object System.Drawing.Bitmap $n, $n, ([System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.CompositingQuality = 'HighQuality'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.SmoothingMode = 'HighQuality'
        $attr = New-Object System.Drawing.Imaging.ImageAttributes
        $attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
        $g.DrawImage($src, (New-Object System.Drawing.Rectangle 0, 0, $n, $n), 0, 0, $src.Width, $src.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
        $g.Dispose()
        $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        Write-Output "썼다: $out ($n×$n)"
    }
}
finally { $src.Dispose() }
