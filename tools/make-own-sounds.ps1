# 직접 만든 효과음(원작 자원 아님 — 저장소에 올린다). 수식으로 합성해 src/DiabloDefenceRemastered/OwnAssets/sound/ 에 WAV 로 쓴다.
# 같은 씨앗이라 다시 돌려도 같은 파일이 나온다. 소리를 바꾸려면 여기 값을 고치고 다시 돌린다.
#   powershell -ExecutionPolicy Bypass -File tools\make-own-sounds.ps1
param([string]$Out = (Join-Path $PSScriptRoot '..\src\DiabloDefenceRemastered\OwnAssets\sound'))

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
$Rate = 22050

# 결정적 난수(LCG) — -1..1
$script:seed = [uint32]12345
function Rnd {
    $script:seed = [uint32](([uint64]$script:seed * 1664525 + 1013904223) % 4294967296)
    return ($script:seed / 2147483648.0) - 1.0
}

function Write-Wav([string]$path, [double[]]$s) {
    $peak = 0.0
    foreach ($v in $s) { $a = [math]::Abs($v); if ($a -gt $peak) { $peak = $a } }
    $gain = if ($peak -gt 0) { 0.85 / $peak } else { 1.0 }
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $ms
    $data = $s.Length * 2
    $bw.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $bw.Write([int](36 + $data)); $bw.Write([Text.Encoding]::ASCII.GetBytes('WAVE'))
    $bw.Write([Text.Encoding]::ASCII.GetBytes('fmt ')); $bw.Write([int]16); $bw.Write([int16]1); $bw.Write([int16]1)
    $bw.Write([int]$Rate); $bw.Write([int]($Rate * 2)); $bw.Write([int16]2); $bw.Write([int16]16)
    $bw.Write([Text.Encoding]::ASCII.GetBytes('data')); $bw.Write([int]$data)
    foreach ($v in $s) { $bw.Write([int16][math]::Round([math]::Max(-1.0, [math]::Min(1.0, $v * $gain)) * 32767)) }
    $bw.Flush()
    [IO.File]::WriteAllBytes($path, $ms.ToArray())
    $bw.Dispose()
}

# 감전 발동(2026-11-19): 지직 하는 전기 + 짧게 갈라지는 번개 소리 + 낮은 울림. 0.6초
function Electrocute {
    $n = [int]($Rate * 0.6)
    $s = New-Object double[] $n
    $low = 0.0; $prevNoise = 0.0; $click = 0.0
    for ($i = 0; $i -lt $n; $i++) {
        $t = $i / $Rate
        $noise = Rnd
        $hp = $noise - $prevNoise; $prevNoise = $noise            # 날카로운 갈라짐(고역 잡음)
        $low += 0.04 * ($noise - $low)                             # 낮은 울림(저역 잡음)
        $crack = $hp * [math]::Exp(-$t / 0.045)
        # 지직: 90Hz 네모파를 흔들어 + 1.7kHz 쇳소리, 0.25초 안 들쭉날쭉
        $buzzWave = [math]::Sign([math]::Sin(2 * [math]::PI * (90 + 25 * [math]::Sin(2 * [math]::PI * 13 * $t)) * $t))
        $gate = if ([math]::Sin(2 * [math]::PI * 31 * $t + 3 * [math]::Sin(2 * [math]::PI * 7 * $t)) -gt -0.2) { 1.0 } else { 0.3 }
        $buzz = ($buzzWave * 0.5 + [math]::Sin(2 * [math]::PI * 1700 * $t + 2 * $noise) * 0.35) * $gate * [math]::Exp(-$t / 0.16)
        # 튀는 딱딱 소리(처음 0.35초에 드문드문)
        if ($t -lt 0.35 -and (Rnd) -gt 0.985) { $click = 1.0 }
        $click *= 0.86
        $sparks = $click * (Rnd)
        $rumble = $low * 3.0 * [math]::Exp(-$t / 0.22) * [math]::Min(1.0, $t / 0.01)
        $s[$i] = 0.9 * $crack + 0.45 * $buzz + 0.35 * $sparks + 0.5 * $rumble
    }
    # 끝 10ms 페이드
    $fade = [int]($Rate * 0.01)
    for ($i = 0; $i -lt $fade; $i++) { $s[$n - 1 - $i] *= $i / $fade }
    return , $s
}

Write-Wav (Join-Path $Out 'electrocute.wav') (Electrocute)
Write-Output "썼다: $(Join-Path $Out 'electrocute.wav')"
