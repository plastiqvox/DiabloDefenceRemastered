#!/bin/sh
# 모르덴 2페이즈 돌진의 독늪 소리(2026-12-23). 이미 있는 자체 제작 음원만 낮추고 겹쳐 만든다.
#   swamp_step1~4  물 튀는 소리를 낮춘 묵직한 첨벙 + 산성액 착탄 + 체중이 실린 저음
#   swamp_rise     배 속 출렁임을 늦춘 꿀렁임이 돌진 예고(0.85초) 동안 커진다
# 사용: FFMPEG=<ffmpeg 경로> tools/make-swamp-sounds.sh
# 만든 뒤 OwnAssets/sound/effects.json 의 samples 를 맞춘다(끝에 출력).
set -eu
FFMPEG=${FFMPEG:-ffmpeg}
DIR=$(cd "$(dirname "$0")/.." && pwd)/src/DiabloDefenceRemastered/OwnAssets/sound
OUT=$DIR/effects
WAV="-ar 44100 -ac 1 -c:a pcm_s16le -map_metadata -1 -fflags +bitexact -flags:a +bitexact"

for i in 1 2 3 4; do
    land=$(( (i - 1) % 3 + 1 ))
    next=$(( i % 4 + 1 ))
    rate=$(( 24500 + i * 1100 ))
    "$FFMPEG" -y -loglevel error -i "$DIR/step_water$i.wav" -i "$DIR/acid_land$land.wav" -i "$DIR/step_water$next.wav" \
        -f lavfi -i "aevalsrc='sin(2*PI*(46+30*exp(-t*26))*t)*exp(-t*17)*min(1,t*500)':s=44100:d=0.42" -filter_complex "
        [0]asetrate=$rate,aresample=44100,lowpass=f=5200,volume=1.25[splash];
        [1]asetrate=33000,aresample=44100,lowpass=f=3600,volume=0.55[slime];
        [2]asetrate=35000,aresample=44100,adelay=95,volume=0.42[spray];
        [3]volume=0.85[weight];
        [splash][slime][spray][weight]amix=inputs=4:normalize=0,atrim=0:0.62,afade=t=out:st=0.44:d=0.18,alimiter=limit=0.89:level=0" \
        $WAV "$OUT/swamp_step$i.wav"
done

"$FFMPEG" -y -loglevel error -i "$OUT/venom_slosh.wav" -i "$DIR/step_water2.wav" -i "$DIR/step_water4.wav" -i "$DIR/belly_rupture.wav" -filter_complex "
    [0]asetrate=33500,aresample=44100,lowpass=f=2600,volume=1.0[gulp];
    [1]asetrate=19500,aresample=44100,adelay=240,lowpass=f=2400,volume=0.55[well1];
    [2]asetrate=22500,aresample=44100,adelay=560,lowpass=f=3000,volume=0.65[well2];
    [3]asetrate=27000,aresample=44100,lowpass=f=700,volume=0.35[deep];
    [gulp][well1][well2][deep]amix=inputs=4:normalize=0,atrim=0:1.15,volume='min(1,0.18+t*1.05)':eval=frame,afade=t=out:st=0.86:d=0.29,alimiter=limit=0.89:level=0" \
    $WAV "$OUT/swamp_rise.wav"

for f in "$OUT"/swamp_*.wav; do
    printf '%s samples=%s\n' "$(basename "$f")" "$(( ($(wc -c < "$f") - 44) / 2 ))"
done
