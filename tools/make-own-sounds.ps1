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

# 구울 넝마주이 인사(2026-11-28 사용자 "상인 목소리" — 직접 만든 소리): Windows 한국어 TTS(Microsoft Heami)로 대사를 읽혀
# 피치·포먼트를 내리고(느리게 다시 표본화) 쉰 소리(목 떨림·숨 잡음)·포화·어둡게·짧은 울림을 입힌 뒤, 등짐 쇠붙이 짤랑을 섞는다.
# TTS 음성은 PC 마다 다를 수 있어 다른 PC 에서 다시 돌리면 조금 다른 파일이 나올 수 있다(난수 부분은 같음).
function Speak([string]$text, [int]$speed) {
    Add-Type -AssemblyName System.Speech
    $synth = New-Object System.Speech.Synthesis.SpeechSynthesizer
    $voice = $synth.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -eq 'ko-KR' } | Select-Object -First 1
    if ($null -eq $voice) { throw '한국어 TTS 음성이 없다(설정 → 시간 및 언어 → 음성에서 한국어 음성 추가)' }
    $synth.SelectVoice($voice.VoiceInfo.Name)
    $synth.Rate = $speed
    $ms = New-Object System.IO.MemoryStream
    $fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo($Rate, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
    $synth.SetOutputToAudioStream($ms, $fmt)
    $synth.Speak($text)
    $synth.Dispose()
    $b = $ms.ToArray()
    $s = New-Object double[] ([int]($b.Length / 2))
    for ($i = 0; $i -lt $s.Length; $i++) { $s[$i] = [BitConverter]::ToInt16($b, $i * 2) / 32768.0 }
    return , $s
}

function GhoulVoice([string]$text, [int]$speed, [double]$pitch, [double[]]$clinks) {
    $raw = Speak $text $speed
    # 앞뒤 무음 자르기
    $a = 0; while ($a -lt $raw.Length -and [math]::Abs($raw[$a]) -lt 0.01) { $a++ }
    $b = $raw.Length - 1; while ($b -gt $a -and [math]::Abs($raw[$b]) -lt 0.01) { $b-- }
    # 느리게 다시 표본화 = 피치·포먼트 함께 내림(덩치 큰 목)
    $len = [int](($b - $a) / $pitch)
    $pad = [int]($Rate * 0.35)                                     # 꼬리 울림 자리
    $n = $len + $pad
    $s = New-Object double[] $n
    $env = 0.0; $lp = 0.0; $breath = 0.0
    for ($i = 0; $i -lt $len; $i++) {
        $t = $i / $Rate
        $p = $a + $i * $pitch
        $k = [int][math]::Floor($p); $f = $p - $k
        $v = $raw[$k] * (1 - $f) + $raw[[math]::Min($k + 1, $b)] * $f
        $env += 0.004 * ([math]::Abs($v) - $env)                  # 소리 크기 따라가기
        $breath += 0.25 * ((Rnd) - $breath)                        # 숨 잡음(조금 어둡게)
        $fry = 0.72 + 0.28 * [math]::Sin(2 * [math]::PI * 41 * $t + 0.8 * (Rnd))   # 목 떨림(그르렁)
        $v = $v * $fry + $breath * $env * 1.6
        $v = [math]::Tanh(2.4 * $v) / [math]::Tanh(2.4)            # 쉰 포화
        $lp += 0.45 * ($v - $lp)                                   # 어둡게(약 3kHz 아래)
        $s[$i] = $lp
    }
    # 짧은 울림(돌방): 47ms·83ms 되울림
    foreach ($d in @(@(0.047, 0.22), @(0.083, 0.14))) {
        $dn = [int]($Rate * $d[0])
        for ($i = $n - 1; $i -ge $dn; $i--) { $s[$i] += $s[$i - $dn] * $d[1] }
    }
    # 등짐 쇠붙이 짤랑(어긋난 배음이 빨리 사그라듦)
    foreach ($c in $clinks) {
        $c0 = [int]($Rate * $c)
        $f0 = 1900 + 900 * (Rnd)
        for ($i = 0; $i -lt [int]($Rate * 0.18) -and $c0 + $i -lt $n; $i++) {
            $t = $i / $Rate
            $e = [math]::Exp(-$t / 0.035)
            $s[$c0 + $i] += 0.10 * $e * ([math]::Sin(2 * [math]::PI * $f0 * $t) + 0.6 * [math]::Sin(2 * [math]::PI * $f0 * 2.76 * $t) + 0.35 * [math]::Sin(2 * [math]::PI * $f0 * 5.4 * $t))
        }
    }
    # 크기(2026-11-29 사용자 "목소리가 너무 작아"): 피크만 맞추면 평균이 -18dB 안팎으로 원작 마을 사람 대사(-12.7dB)보다 5~7dB 작았다 —
    # 피크를 1 로 맞춘 뒤 세게 눌러(포화) 평균을 끌어올린다(Write-Wav 가 다시 0.85 피크로)
    $pk = 0.0; foreach ($v in $s) { $pk = [math]::Max($pk, [math]::Abs($v)) }
    if ($pk -gt 0) { $drive = 3.2; for ($i = 0; $i -lt $n; $i++) { $s[$i] = [math]::Tanh($drive * $s[$i] / $pk) / [math]::Tanh($drive) } }
    # 앞 5ms·끝 30ms 페이드
    $fi = [int]($Rate * 0.005); for ($i = 0; $i -lt $fi; $i++) { $s[$i] *= $i / $fi }
    $fo = [int]($Rate * 0.03); for ($i = 0; $i -lt $fo; $i++) { $s[$n - 1 - $i] *= $i / $fo }
    return , $s
}

foreach ($g in @(
        # 인사라 2초 안팎(TTS 는 "..." 에서 길게 쉬고, 피치를 내리면 1.4배 늘어난다 — 쉼표·빠른 읽기)
        @('peddler_greet1.wav', '흐흐, 골라 봐.', 2, 0.72, @(0.02, 0.09)),
        @('peddler_greet2.wav', '싸게 줄게, 흐흐.', 2, 0.74, @(0.05)),
        @('peddler_greet3.wav', '킁, 살 거냐?', 2, 0.70, @(0.03, 0.12, 0.2)))) {
    Write-Wav (Join-Path $Out $g[0]) (GhoulVoice $g[1] $g[2] $g[3] $g[4])
    Write-Output "썼다: $(Join-Path $Out $g[0])"
}
