param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# 논리 칸 128, 발 (64,110), 3배. 원화별 한 배율만 쓰고 발 축을 기준으로 반전한다.
$atlas = [Drawing.Bitmap]::new(384*8,384*12)
$paint = [Drawing.Graphics]::FromImage($atlas)
function Add-BossMove($name, $start, $ratio, $columns, $rows, $feet, $widths, $ground) {
    $image = [Drawing.Bitmap]::new((Join-Path $Source "$name.png"))
    try {
        foreach ($i in 0..19) {
            $dir = $i % 5
            $row = [int][Math]::Floor($i/5)
            # 같은 방향 네 자세는 한 배율로 고정한다. 정면 포식은 어깨 폭만 늘린다.
            $sy = if ($ratio -is [array]) { $ratio[$dir] } else { $ratio }
            $sx = if ($widths) { $widths[$dir] } else { $sy }
            $base = if ($ground) { 330 + $ground[$dir] } else { 330 }
            $x = $columns[$dir]
            $y = $rows[$row]
            $bounds = [Drawing.Rectangle]::FromLTRB($x,$y,$columns[$dir+1],$rows[$row+1])
            $part = $image.Clone($bounds, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $cell = [Drawing.Bitmap]::new(384,384)
            $g = [Drawing.Graphics]::FromImage($cell)
            try {
                $g.InterpolationMode = 'HighQualityBicubic'
                $g.PixelOffsetMode = 'Half'
                $g.DrawImage($part,[Drawing.Rectangle]::new(192+($x-$feet[2*$i])*$sx,$base+($y-$feet[2*$i+1])*$sy,
                    $bounds.Width*$sx,$bounds.Height*$sy))
                $g.Flush()
                $pixels = 0
                for ($u=0; $u -lt 384; $u+=3) {
                    for ($v=0; $v -lt 384; $v+=3) {
                        if ($cell.GetPixel($u,$v).A -lt 64) { continue }
                        if ($u -lt 3 -or $v -lt 3 -or $u -ge 381 -or $v -ge 381) { throw "edge $name/$i" }
                        $pixels++
                    }
                }
                if ($pixels -lt 800) { throw "empty $name/$i" }
                $paint.DrawImageUnscaled($cell,$dir*384,($start+$row)*384)
                if ($dir -in 1,2,3) {
                    $cell.RotateFlip('RotateNoneFlipX')
                    $paint.DrawImageUnscaled($cell,(8-$dir)*384,($start+$row)*384)
                }
            } finally { $g.Dispose(); $cell.Dispose(); $part.Dispose() }
        }
    } finally { $image.Dispose() }
}
try {
    Add-BossMove 'maul' 0 1.02 (0,350,653,962,1260,1619) (0,274,534,733,971) @(
        171,264, 493,265, 818,264, 1123,264, 1443,261,
        173,516, 496,516, 808,515, 1123,517, 1443,516,
        164,714, 494,714, 813,717, 1129,714, 1450,717,
        174,941, 497,943, 818,944, 1133,943, 1446,943)
    Add-BossMove 'feast' 4 .96 (0,325,643,955,1274,1619) (0,244,486,727,971) @(
        166,229, 491,228, 817,228, 1121,230, 1442,230,
        166,469, 491,470, 817,469, 1121,471, 1442,471,
        166,710, 491,711, 817,711, 1121,712, 1442,712,
        166,957, 491,958, 817,958, 1121,959, 1442,959) -widths (1.04,.98,.96,.96,1.01)
    Add-BossMove 'leap' 8 (.77,.81,.80,.78,.77) (0,294,568,850,1137,1402) (0,265,548,829,1122) @(
        148,244, 437,243, 716,244, 986,244, 1250,244,
        152,538, 435,540, 706,541, 979,543, 1256,541,
        151,812, 434,814, 709,815, 980,816, 1255,815,
        148,1100, 434,1098, 702,1100, 981,1100, 1253,1100) -ground (5,5,6,7,5)
    $paint.Flush()
    $atlas.Save($Output,[Drawing.Imaging.ImageFormat]::Png)
} finally { $paint.Dispose(); $atlas.Dispose() }
