param([Parameter(Mandatory=$true)][string]$Work)
$ErrorActionPreference='Stop'
$project=Join-Path $PSScriptRoot '..\..\src\DiabloDefenceRemastered'
$before=Join-Path $Work '..\boss-sprites-v3-2026-11-25\game'
$after=Join-Path $Work 'pack'
$defs=Get-Content -Raw -Encoding UTF8 (Join-Path $after 'Data\sprites\boss_remaster.json')|ConvertFrom-Json
$report=Get-Content -Raw -Encoding UTF8 (Join-Path $Work 'pack-report.json')|ConvertFrom-Json
$included=@($report|ForEach-Object {$_.id})
$names=@{rotfeast='굶주린 로트피스트';blackash='불타는 블랙애시';'skeleton-king'='해골왕'}
$bosses=@()
foreach($id in @('rotfeast','blackash','skeleton-king')) {
    if($included -notcontains $id){continue}
    $stem=$id.Replace('-','_');$set=$defs.sprite_sets|Where-Object id -eq ('set_'+$stem+'_remaster')
    $clips=@{}
    foreach($action in @('walk','idle','attack','special','die')) {
        $clip=$set.clips.$action;$sprite=$defs.sprites|Where-Object id -eq $clip.sprite
        $dt=if($null -ne $clip.frame_time){$clip.frame_time}else{$set.frame_time}
        $event=if($action -eq 'attack'){if($id -eq 'skeleton-king'){9}else{$clip.event_frame}}elseif($action -eq 'special' -and $id -eq 'skeleton-king'){8}else{$null}
        $clips[$action]=@{frames=$sprite.frames;origin=$sprite.origin;dt=$dt;event=$event}
    }
    $oldMeta=Get-Content -Raw -Encoding UTF8 (Join-Path $before ('Assets\remaster\own\bosses\'+$stem+'.json'))|ConvertFrom-Json
    $newMeta=Get-Content -Raw -Encoding UTF8 (Join-Path $after ('OwnAssets\remaster\own\bosses\'+$stem+'.json'))|ConvertFrom-Json
    $bosses+=@{id=$id;stem=$stem;name=$names[$id];clips=$clips;unique=($report|Where-Object id -eq $id).unique_frames;before=@{meta=$oldMeta;base='../boss-sprites-v3-2026-11-25/game/Assets/remaster/own/bosses/'};after=@{meta=$newMeta;base='pack/OwnAssets/remaster/own/bosses/'}}
}
$json=@{bosses=$bosses}|ConvertTo-Json -Depth 35 -Compress
$template=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'review-template.html'))
[IO.File]::WriteAllText((Join-Path $Work 'review.html'),$template.Replace('@@PACK_DATA@@',$json),(New-Object Text.UTF8Encoding($false)))
