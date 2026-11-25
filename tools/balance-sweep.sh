#!/bin/sh
# 밸런스 측정(2026-11-15 — 하데스식 성장 개편): 영구 해금 묶음(--meta none|t1half|t1|t2 — 2026-11-20 계층 묶음, 옛 half·max 도 됨) × 씨앗마다 자동 조작 판을 한 판씩 돌려
# 결과 줄(RESULT)의 도달 깊이·승패·레벨·처치·시간을 표로 모은다. 사용자 저장은 건드리지 않는다(--save-dir 임시 폴더).
#
# 사용: tools/balance-sweep.sh [씨앗 수(5)] [묶음("none t1half t1 t2")] [배속(8)] [판 하나 제한 초(600)]
#   EXE   실행 파일(기본: Release 출력)
#   OUT   결과 폴더(기본: 임시 폴더 balance-<시각>)
# 출력: OUT/runs.tsv(판마다 한 줄), 끝에 묶음별 평균 도달 방·승리 수.
set -eu

SEEDS=${1:-5}
PRESETS=${2:-"none t1half t1 t2"}
SCALE=${3:-8}
LIMIT=${4:-600}
ROOT=$(cd "$(dirname "$0")/.." && pwd)
EXE=${EXE:-"$ROOT/src/DiabloDefenceRemastered/bin/Release/net9.0/DiabloDefenceRemastered.exe"}
OUT=${OUT:-"${TMPDIR:-${TEMP:-/tmp}}/balance-$(date +%Y%m%d-%H%M%S)"}

if [ ! -f "$EXE" ]; then
    echo "실행 파일이 없다: $EXE" >&2
    exit 2
fi
mkdir -p "$OUT/save"
printf 'meta\tseed\toutcome\tdepth\troom\tlevel\tkills\trun_time\n' > "$OUT/runs.tsv"

for preset in $PRESETS; do
    seed=1
    while [ "$seed" -le "$SEEDS" ]; do
        log="$OUT/${preset}_${seed}.log"
        "$EXE" --background --autoplay --seed "$seed" --meta "$preset" --time-scale "$SCALE" \
            --save-dir "$OUT/save" --exit-on-result --timeout "$LIMIT" --log "$log" >/dev/null 2>&1 || true
        line=$(grep -m1 '^RESULT ' "$log" || true)
        if [ -z "$line" ]; then
            printf '%s\t%s\ttimeout\t-\t-\t-\t-\t-\n' "$preset" "$seed" >> "$OUT/runs.tsv"
        else
            echo "$line" | awk -v p="$preset" -v s="$seed" '
                { for (i = 1; i <= NF; i++) { split($i, kv, "="); v[kv[1]] = kv[2] } }
                END { split(v["depth"], d, ":"); room = (d[1] - 1) * 100 + d[2];
                      printf "%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\n", p, s, v["outcome"], v["depth"], room, v["level"], v["kills"], v["run_time"] }' >> "$OUT/runs.tsv"
        fi
        echo "$preset seed=$seed: $(tail -n 1 "$OUT/runs.tsv" | cut -f3,4)"
        seed=$((seed + 1))
    done
done

echo
echo "묶음별 요약(평균 도달 방 — 액트 2 부터는 101·102…, 승리 수):"
awk -F '\t' 'NR > 1 && $5 != "-" { n[$1]++; sum[$1] += $5; if ($3 == "victory") win[$1]++ }
    END { for (p in n) printf "  %-5s 판 %d · 평균 방 %.1f · 승리 %d\n", p, n[p], sum[p] / n[p], win[p] + 0 }' "$OUT/runs.tsv"
echo "표: $OUT/runs.tsv"
