param(
    [Parameter(Mandatory=$true)][string]$Work,
    [Parameter(Mandatory=$true)][string]$Target,
    [string[]]$Looks=@('ln','lu','lt','mn','mu','mt','hn','hu','ht'),
    [switch]$Game
)
$ErrorActionPreference='Stop'
$Work=[IO.Path]::GetFullPath($Work);$Target=[IO.Path]::GetFullPath($Target)
if($Game){
    $busy=@(Get-Process -Name DiabloDefenceRemastered -ErrorAction SilentlyContinue|Where-Object {$_.Path -and [IO.Path]::GetDirectoryName($_.Path).Equals($Target,[StringComparison]::OrdinalIgnoreCase)})
    if($busy.Count){Write-Output ('Skipped running game: '+$Target);exit 3}
}
$Looks=@($Looks|ForEach-Object {$_.Split(',')})
if(@($Looks|Where-Object {$_ -notmatch '^[lmh][nut]$'}).Count -or @($Looks|Sort-Object -Unique).Count -ne $Looks.Count){throw 'Invalid look selection'}
$stage=Join-Path $Work 'pack'
$report=Get-Content -Raw -Encoding UTF8 (Join-Path $Work 'pack-report.json')|ConvertFrom-Json
$jobs=Get-Content -Raw -Encoding UTF8 (Join-Path $Work 'frames.json')|ConvertFrom-Json
$expected=@($jobs|Where-Object {$Looks -contains $_.id})
$expectedFrames=($expected|Measure-Object frames -Sum).Sum/5*8
if($report.Count -ne $Looks.Count -or @($report|Where-Object {-not $_.full_frames -or $Looks -notcontains $_.look}).Count -or ($report|Measure-Object logical_frames -Sum).Sum -ne $expectedFrames){throw 'Selected hero looks must be completely packed'}
$quality=Get-Content -Raw -Encoding UTF8 (Join-Path $Work 'inspection/report.json')|ConvertFrom-Json
$selected=@($quality.inspected|Where-Object {$entry=$_;@($expected|Where-Object {$_.file -eq $entry.file}).Count -gt 0})
if($selected.Count -ne $expected.Count -or @($selected|Where-Object {$_.issues.Count}).Count){throw 'Every selected animation sheet must pass inspection'}
$binding=Get-Content -Raw -Encoding UTF8 (Join-Path $stage 'binding-verification.json')|ConvertFrom-Json
if(-not $binding.timing_unchanged -or -not $binding.frame_counts_unchanged -or -not $binding.set_ids_unchanged){throw 'Hero timing or frame contract was not verified'}
$kind=if($Game){'game'}else{'project'}
$hasher=[Security.Cryptography.SHA256]::Create()
try{$targetKey=([BitConverter]::ToString($hasher.ComputeHash([Text.Encoding]::UTF8.GetBytes($Target.ToUpperInvariant())))).Replace('-','').Substring(0,12).ToLowerInvariant()}finally{$hasher.Dispose()}
$backup=Join-Path $Work ('backup-'+$kind+'-'+$targetKey)
$pairs=New-Object Collections.Generic.List[object]
$base=if($Game){'Assets/own/heroes'}else{'OwnAssets/heroes'}
$high=if($Game){'Assets/remaster/own/heroes'}else{'OwnAssets/remaster/own/heroes'}
foreach($look in $Looks){
    $stem='s'+$look
    $meta=Get-Content -Raw -Encoding UTF8 (Join-Path $stage ('OwnAssets/remaster/own/heroes/'+$stem+'.json'))|ConvertFrom-Json
    $names=@($stem+'.json')
    for($p=0;$p -lt $meta.pages.Count;$p++){$names+=($stem+$(if($p -eq 0){''}else{'_p'+($p+1)})+'.png')}
    foreach($name in $names){
        $pairs.Add(@{source=(Join-Path $stage ('OwnAssets/heroes/'+$name));relative=($base+'/'+$name)})
        $pairs.Add(@{source=(Join-Path $stage ('OwnAssets/remaster/own/heroes/'+$name));relative=($high+'/'+$name)})
    }
}
$overlayRel=if($Game){'Assets/remaster/overlay-own.json'}else{'OwnAssets/remaster/overlay-own.json'}
$overlayTarget=Join-Path $Target $overlayRel
$incoming=Get-Content -Raw -Encoding UTF8 (Join-Path $stage 'OwnAssets/remaster/overlay-own.json')|ConvertFrom-Json
$owned='^own/heroes/s('+($Looks -join '|')+')(_p[0-9]+)?\.(png|json)$'
$overlaySource=Join-Path $stage 'OwnAssets/remaster/overlay-own.json'
if(Test-Path -LiteralPath $overlayTarget){
    $current=Get-Content -Raw -Encoding UTF8 $overlayTarget|ConvertFrom-Json
    $others=@($current.files|Where-Object {$_.path -notmatch $owned})
    $fresh=@($incoming.files|Where-Object {$_.path -match $owned})
    $current.files=@($others)+@($fresh)
    $overlaySource=Join-Path $Work ('merged-overlay-'+$kind+'-'+$targetKey+'.json')
    [IO.File]::WriteAllText($overlaySource,($current|ConvertTo-Json -Depth 25),(New-Object Text.UTF8Encoding($false)))
}
$pairs.Add(@{source=$overlaySource;relative=$overlayRel})
$pairs.Add(@{source=(Join-Path $stage 'Data/sprites/hero.json');relative='Data/sprites/hero.json'})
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
$manifest=@{target=$Target;looks=$Looks;backup=$backup;files=$installed}|ConvertTo-Json -Depth 8
foreach($name in @(('installed-'+$kind+'.json'),('installed-'+$kind+'-'+$targetKey+'.json'))){[IO.File]::WriteAllText((Join-Path $Work $name),$manifest,(New-Object Text.UTF8Encoding($false)))}
Write-Output ('Installed '+$kind+': '+$installed.Count+' files, '+@($installed|Where-Object changed).Count+' changed')
