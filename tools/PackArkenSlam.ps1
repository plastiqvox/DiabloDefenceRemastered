param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# 발 축은 논리 (72, 192), 원화는 2배. 일어선 키 134를 기준으로 두 시트의 배율을 고정한다.
$atlas = [Drawing.Bitmap]::new(1440, 3328)
$g = [Drawing.Graphics]::FromImage($atlas)
$slam = [Drawing.Bitmap]::new((Join-Path $Source 'slam.png'))
$lift = [Drawing.Bitmap]::new((Join-Path $Source 'lift.png'))
function Add-ArkenPose($sheet, $pose, $dir, $left, $top, $right, $bottom, $ankle, $floor, $ratio) {
    $rect = [Drawing.Rectangle]::FromLTRB($left,$top,$right,$bottom)
    $part = $sheet.Clone($rect, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $cell = [Drawing.Bitmap]::new(288,416)
    $brush = [Drawing.Graphics]::FromImage($cell)
    try {
        $brush.InterpolationMode = 'HighQualityBicubic'
        $brush.PixelOffsetMode = 'Half'
        $brush.DrawImage($part,[Drawing.Rectangle]::new(144+($left-$ankle)*$ratio,384+($top-$floor)*$ratio,
            $rect.Width*$ratio,$rect.Height*$ratio))
        $brush.Flush()
        $pixels = 0
        for ($i = 0; $i -lt 288; $i += 2) {
            for ($j = 0; $j -lt 416; $j += 2) {
                if ($cell.GetPixel($i,$j).A -gt 64) {
                    if ($i -lt 2 -or $i -ge 286 -or $j -lt 2 -or $j -ge 414) { throw "edge $dir/$pose" }
                    $pixels++
                }
            }
        }
        if ($pixels -lt 1500) { throw "empty $dir/$pose" }
        if ($dir -eq 4 -and $sheet -eq $slam) { $cell.RotateFlip('RotateNoneFlipX') }
        $g.DrawImageUnscaled($cell,288*$pose,416*$dir)
        if ($dir -gt 0 -and $dir -lt 4) {
            $cell.RotateFlip('RotateNoneFlipX')
            $g.DrawImageUnscaled($cell,288*$pose,416*(8-$dir))
        }
    } finally { $brush.Dispose(); $cell.Dispose(); $part.Dispose() }
}
try {
    $rows = 0,295,570,840,1110,1402
    $cols = 0,340,636,916,1210,1536
    for ($d=0; $d -lt 5; $d++) {
        Add-ArkenPose $slam 0 $d 26 $rows[$d] 279 $rows[$d+1] @(161,155,158,167,165)[$d] @(286,556,829,1094,1380)[$d] 1.08
        Add-ArkenPose $lift 1 $d $cols[$d] 0 $cols[$d+1] 297 @(198,497,784,1062,1344)[$d] 279 1.06
        Add-ArkenPose $lift 2 $d $cols[$d] 298 $cols[$d+1] 681 @(199,483,779,1065,1344)[$d] 652 1.06
        Add-ArkenPose $slam 3 $d 553 $rows[$d] 814 $rows[$d+1] @(688,684,683,694,695)[$d] @(282,553,825,1090,1378)[$d] 1.08
        Add-ArkenPose $lift 4 $d $cols[$d] 686 $cols[$d+1] 1024 @(199,490,790,1065,1343)[$d] 963 1.06
    }
    $g.Dispose()
    $atlas.Save($Output,[Drawing.Imaging.ImageFormat]::Png)
} finally { $g.Dispose(); $atlas.Dispose(); $slam.Dispose(); $lift.Dispose() }
