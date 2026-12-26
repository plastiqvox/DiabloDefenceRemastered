#!/bin/sh
# 순례자를 처음부터 끝까지 굽고 칠한다: BLENDER=<Blender 폴더> sh bake.sh <작업 폴더> [차림…]
# 천 풀이·붓질 본보기·붓질 도구는 작업 폴더에 없을 때만 만든다. 모형이나 도구를 고쳤으면 그 결과를 지우고 돌린다.
# 끊겨도 다시 돌리면 남은 칸만 굽는다. 결과는 <작업>/<차림>/s, 기록은 <작업>/<차림>.*.log
set -eu
export PYTHONDONTWRITEBYTECODE=1 MSYS2_ARG_CONV_EXCL='*'

[ $# -ge 1 ] || { echo "쓰는 법: BLENDER=<Blender 폴더> sh bake.sh <작업 폴더> [차림…]" >&2; exit 2; }
mkdir -p "$1"
here=$(cd "$(dirname "$0")" && pwd)
work=$(cd "$1" && pwd)
shift
[ $# -gt 0 ] || set -- staff bearer lantern
if command -v cygpath > /dev/null; then      # 윈도 프로그램에 넘길 경로
    here=$(cygpath -m "$here")
    work=$(cygpath -m "$work")
fi

blender=$(ls "${BLENDER:?Blender 폴더를 넣는다}"/blender.exe "$BLENDER"/blender 2> /dev/null | head -n 1)
python=$(ls "$BLENDER"/*/python/bin/python.exe "$BLENDER"/*/python/bin/python3.* 2> /dev/null | head -n 1)
[ -n "$blender" ] && [ -n "$python" ] || { echo "Blender 를 찾지 못했다: $BLENDER" >&2; exit 1; }

faces='0 1 2 3 4 5 6 7'
every=0,1,2,3,4,5,6,7
keys=idle:0+attack:13+gaze:0+pray:0+die:15+walk:12
cells=idle:0-11+walk:0-23+attack:0-23+cast:0-23+swing:0-31+hit:0-5+gaze:0-11+notice:0-11+pray:0-11+rise:0-13+die:0-15
total=1504
run='-b --factory-startup -t 5 --python-exit-code 1 -P'

# 칠을 마친 열쇠가 방향마다 있는가. walk 가 마지막 열쇠다
keyed() {
    for d in $faces; do
        [ -f "$work/$1/s/walk12_$d.json" ] || return 1
    done
}

[ -f "$work/atlas.f32" ] || "$python" "$here/atlas.py" "$work/atlas.f32"
[ -d "$work/brush/bin/brush/release" ] || dotnet build "$here/brush" -c Release --artifacts-path "$work/brush" --nologo -v q
for o in "$@"; do
    for a in idle walk hit die gaze pray notice rise cast swing; do
        [ -f "$work/sim/${o}_$a.npz" ] || "$python" "$here/sim.py" "$o" "$work" "$a"
    done
done

for o in "$@"; do
    begin=$(date +%s)
    log=$work/$o
    if ! keyed "$o"; then
        "$blender" $run "$here/bake.py" -- "$o" "$work" "$keys" "$every" > "$log.keys.log" 2>&1
        for d in $faces; do
            "$python" "$here/brushwork.py" "$o" "$work" "$d" --key 0,1,2,3,4,5 --threads 2 > "$log.key$d.log" 2>&1 &
        done
        wait
        keyed "$o" || { echo "$o: 열쇠 장을 칠하지 못했다. $log.key*.log 를 본다" >&2; exit 1; }
    fi

    painters=
    for d in $faces; do
        "$python" "$here/brushwork.py" "$o" "$work" "$d" "$cells" > "$log.paint$d.log" 2>&1 &
        painters="$painters $!"
    done
    "$blender" $run "$here/bake.py" -- "$o" "$work" "$cells" "$every" --part 0/2 > "$log.bake0.log" 2>&1 &
    first=$!
    "$blender" $run "$here/bake.py" -- "$o" "$work" "$cells" "$every" --part 1/2 > "$log.bake1.log" 2>&1 &
    second=$!
    if ! { wait "$first" && wait "$second"; }; then
        # 굽지 못한 칸을 칠하는 쪽이 끝없이 기다리므로 함께 멈춘다
        kill $painters "$second" 2> /dev/null || true
        echo "$o: 굽기가 멈췄다. $log.bake*.log 를 본다" >&2
        exit 1
    fi
    wait
    painted=$(ls "$work/$o/s" | grep -c '\.json$')
    echo "$o: $painted/$total 칸, $(($(date +%s) - begin))초"
    [ "$painted" -eq "$total" ]
done
