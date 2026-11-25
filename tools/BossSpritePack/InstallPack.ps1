param([Parameter(Mandatory=$true)][string]$Work,[Parameter(Mandatory=$true)][string]$Target,[switch]$Game)
$ErrorActionPreference='Stop'
$Work=[IO.Path]::GetFullPath($Work);$Target=[IO.Path]::GetFullPath($Target)
$stage=Join-Path $Work 'pack'
$report=Get-Content -Raw -Encoding UTF8 (Join-Path $Work 'pack-report.json')|ConvertFrom-Json
$ids=@('rotfeast','blackash','skeleton-king')
if($report.Count -ne 3 -or @($report|Where-Object {-not $_.full_frames -or $ids -notcontains $_.id}).Count -gt 0 -or ($report|Measure-Object logical_frames -Sum).Sum -ne 1632){throw 'A complete three-boss pack is required'}
$owned='^own/bosses/(rotfeast|blackash|skeleton_king)(_p[0-9]+)?\.(png|json)$'
$kind=if($Game){'game'}else{'project'}
$backup=Join-Path $Work ('backup-'+$kind)
$pairs=New-Object Collections.Generic.List[object]
$base=if($Game){'Assets\own\bosses'}else{'OwnAssets\bosses'}
$high=if($Game){'Assets\remaster\own\bosses'}else{'OwnAssets\remaster\own\bosses'}
foreach($id in $ids){
    $stem=$id.Replace('-','_');$meta=Get-Content -Raw -Encoding UTF8 (Join-Path $stage ('OwnAssets\remaster\own\bosses\'+$stem+'.json'))|ConvertFrom-Json
    $names=@($stem+'.json')
    for($p=0;$p -lt $meta.pages.Count;$p++){$names+=($stem+$(if($p -eq 0){''}else{'_p'+($p+1)})+'.png')}
    foreach($name in $names){
        $pairs.Add(@{source=(Join-Path $stage ('OwnAssets\bosses\'+$name));relative=($base+'\'+$name)})
        $pairs.Add(@{source=(Join-Path $stage ('OwnAssets\remaster\own\bosses\'+$name));relative=($high+'\'+$name)})
    }
}
$overlayRel=if($Game){'Assets\remaster\overlay-own.json'}else{'OwnAssets\remaster\overlay-own.json'}
$incoming=Get-Content -Raw -Encoding UTF8 (Join-Path $stage 'OwnAssets\remaster\overlay-own.json')|ConvertFrom-Json
$overlayTarget=Join-Path $Target $overlayRel
$overlaySource=Join-Path $stage 'OwnAssets\remaster\overlay-own.json'
if(Test-Path -LiteralPath $overlayTarget){
    $current=Get-Content -Raw -Encoding UTF8 $overlayTarget|ConvertFrom-Json
    $others=@($current.files|Where-Object {$_.path -notmatch $owned})
    if($others.Count -gt 0 -or @($current.PSObject.Properties|Where-Object Name -ne 'files').Count -gt 0){
        $current.files=@($others)+@($incoming.files);$overlaySource=Join-Path $Work ('merged-overlay-'+$kind+'.json')
        [IO.File]::WriteAllText($overlaySource,($current|ConvertTo-Json -Depth 25),(New-Object Text.UTF8Encoding($false)))
    }
}
$pairs.Add(@{source=$overlaySource;relative=$overlayRel})
$defsRel='Data\sprites\boss_remaster.json';$defsSource=Join-Path $stage $defsRel;$defsTarget=Join-Path $Target $defsRel
if(Test-Path -LiteralPath $defsTarget){
    $old=Get-Content -Raw -Encoding UTF8 $defsTarget|ConvertFrom-Json;$fresh=Get-Content -Raw -Encoding UTF8 $defsSource|ConvertFrom-Json
    $hasOthers=$false
    foreach($group in @('sprites','sprite_sets')){
        $freshIds=@($fresh.$group|ForEach-Object {$_.id});$other=@($old.$group|Where-Object {$freshIds -notcontains $_.id})
        if($other.Count -gt 0){$hasOthers=$true};$old.$group=@($other)+@($fresh.$group)
    }
    if($hasOthers -or @($old.PSObject.Properties|Where-Object {$_.Name -notin @('sprites','sprite_sets')}).Count -gt 0){
        $defsSource=Join-Path $Work ('merged-defs-'+$kind+'.json')
        [IO.File]::WriteAllText($defsSource,($old|ConvertTo-Json -Depth 35),(New-Object Text.UTF8Encoding($false)))
    }
}
$pairs.Add(@{source=$defsSource;relative=$defsRel})
# 입력과 대상 경계를 모두 확인한 뒤 복사한다.
foreach($pair in $pairs){
    if(-not(Test-Path -LiteralPath $pair.source)){throw ('Missing input: '+$pair.source)}
    $dest=[IO.Path]::GetFullPath((Join-Path $Target $pair.relative))
    if(-not $dest.StartsWith($Target.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw ('Destination outside target: '+$dest)}
}
$installed=@()
foreach($pair in $pairs){
    $dest=Join-Path $Target $pair.relative;$hash=(Get-FileHash -LiteralPath $pair.source).Hash
    $same=(Test-Path -LiteralPath $dest) -and (Get-FileHash -LiteralPath $dest).Hash -eq $hash
    if(-not $same){
        if(Test-Path -LiteralPath $dest){$saved=Join-Path $backup $pair.relative;if(-not(Test-Path -LiteralPath $saved)){New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($saved)) -Force|Out-Null;Copy-Item -LiteralPath $dest -Destination $saved}}
        New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($dest)) -Force|Out-Null
        Copy-Item -LiteralPath $pair.source -Destination $dest
    }
    if((Get-FileHash -LiteralPath $dest).Hash -ne $hash){throw ('Copy hash mismatch: '+$dest)}
    $installed+=@{path=$dest;sha256=$hash;changed=(-not $same)}
}
[IO.File]::WriteAllText((Join-Path $Work ('installed-'+$kind+'.json')),(@{target=$Target;files=$installed}|ConvertTo-Json -Depth 8),(New-Object Text.UTF8Encoding($false)))
Write-Output ('Installed '+$kind+': '+$installed.Count+' files, '+@($installed|Where-Object changed).Count+' changed')
