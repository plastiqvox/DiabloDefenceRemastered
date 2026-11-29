param([Parameter(Mandatory=$true)][string]$Stage,[Parameter(Mandatory=$true)][string]$Target,[Parameter(Mandatory=$true)][string]$Backup,[switch]$Game)
$ErrorActionPreference='Stop'
$Stage=[IO.Path]::GetFullPath($Stage);$Target=[IO.Path]::GetFullPath($Target);$Backup=[IO.Path]::GetFullPath($Backup)
if($Game){
    $busy=@(Get-Process -Name DiabloDefenceRemastered -ErrorAction SilentlyContinue|Where-Object {$_.Path -and [IO.Path]::GetDirectoryName($_.Path).Equals($Target,[StringComparison]::OrdinalIgnoreCase)})
    if($busy.Count){Write-Output ('Skipped running game: '+$Target);exit 3}
}
$report=Get-Content -Raw -Encoding UTF8 (Join-Path $Stage 'unit-scale-report.json')|ConvertFrom-Json
$manifest=Get-Content -Raw -Encoding UTF8 (Join-Path $Stage 'unit-scale-manifest.json')|ConvertFrom-Json
$calibration=Get-Content -Raw -Encoding UTF8 (Join-Path $Stage 'unit-scale-calibration.json')|ConvertFrom-Json
if(-not $calibration.reviewed -or $report.Count -ne $calibration.units.Count){throw 'Incomplete scale calibration'}
if((Get-FileHash -LiteralPath (Join-Path $Stage 'unit-scale-calibration.json')).Hash -ne $manifest.calibration_sha256){throw 'Calibration hash mismatch'}
$pairs=New-Object Collections.Generic.List[object]
foreach($file in $manifest.files){
    $src=[IO.Path]::GetFullPath((Join-Path $Stage $file.path))
    if(-not $src.StartsWith($Stage.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Input outside stage'}
    if((Get-FileHash -LiteralPath $src).Hash -ne $file.sha256){throw ('Incomplete asset output: '+$file.path)}
    $rel=$file.path
    if($Game){$rel=if($rel.StartsWith('OwnAssets/remaster/')){'Assets/remaster/'+$rel.Substring(19)}else{'Assets/own/'+$rel.Substring(10)}}
    $pairs.Add(@{source=$src;relative=$rel})
}
foreach($unit in $report){
    $rel=if($Game){'Assets/own/'+$unit.group+'/'+$unit.id+'.json'}else{'OwnAssets/'+$unit.group+'/'+$unit.id+'.json'}
    $old=Get-Content -Raw -Encoding UTF8 (Join-Path $Target $rel)|ConvertFrom-Json
    $fresh=Get-Content -Raw -Encoding UTF8 (Join-Path $Stage ('OwnAssets/'+$unit.group+'/'+$unit.id+'.json'))|ConvertFrom-Json
    if($old.scale -ne $fresh.scale -or ($old.actions.PSObject.Properties.Name -join ',') -ne ($fresh.actions.PSObject.Properties.Name -join ',')){throw ('Clip contract changed: '+$unit.id)}
    foreach($p in $fresh.actions.PSObject.Properties){$a=$old.actions.($p.Name);$b=$p.Value;if($a.frames -ne $b.frames -or $a.directions -ne $b.directions -or ($a.cell -join ',') -ne ($b.cell -join ',')){throw ('Frame contract changed: '+$unit.id+'/'+$p.Name)}}
}
$overlayRel=if($Game){'Assets/remaster/overlay-own.json'}else{'OwnAssets/remaster/overlay-own.json'}
$current=Get-Content -Raw -Encoding UTF8 (Join-Path $Target $overlayRel)|ConvertFrom-Json
$incoming=Get-Content -Raw -Encoding UTF8 (Join-Path $Stage 'OwnAssets/remaster/overlay-own.json')|ConvertFrom-Json
$patterns=@($report|ForEach-Object {'^own/'+[regex]::Escape($_.group)+'/'+[regex]::Escape($_.id)+'(_p[0-9]+)?\.(png|json)$'})
$owned='('+($patterns -join '|')+')'
$others=@($current.files|Where-Object {$_.path -notmatch $owned})
$current.files=@($others)+@($incoming.files)
New-Item -ItemType Directory -Path $Backup -Force|Out-Null
$merged=Join-Path $Backup 'merged-overlay.json'
[IO.File]::WriteAllText($merged,($current|ConvertTo-Json -Depth 25),(New-Object Text.UTF8Encoding($false)))
foreach($pair in $pairs){if($pair.relative -eq $overlayRel){$pair.source=$merged}}
foreach($pair in $pairs){$dest=[IO.Path]::GetFullPath((Join-Path $Target $pair.relative));if(-not $dest.StartsWith($Target.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Output outside target'}}
$installed=@()
foreach($pair in $pairs){
    $dest=Join-Path $Target $pair.relative;$hash=(Get-FileHash -LiteralPath $pair.source).Hash
    $same=(Test-Path -LiteralPath $dest) -and (Get-FileHash -LiteralPath $dest).Hash -eq $hash
    if(-not $same){
        if(Test-Path -LiteralPath $dest){$saved=Join-Path $Backup $pair.relative;if(-not(Test-Path -LiteralPath $saved)){New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($saved)) -Force|Out-Null;Copy-Item -LiteralPath $dest -Destination $saved}}
        New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($dest)) -Force|Out-Null;Copy-Item -LiteralPath $pair.source -Destination $dest
    }
    if((Get-FileHash -LiteralPath $dest).Hash -ne $hash){throw ('Copy hash mismatch: '+$dest)}
    $installed+=@{path=$dest;sha256=$hash;changed=(-not $same)}
}
[IO.File]::WriteAllText((Join-Path $Backup 'installed.json'),(@{target=$Target;files=$installed}|ConvertTo-Json -Depth 8),(New-Object Text.UTF8Encoding($false)))
Write-Output ('Installed scale pack: '+$installed.Count+' files, '+@($installed|Where-Object changed).Count+' changed')
