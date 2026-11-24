#!/bin/sh
# 성당 방 전부의 실시간 3D 방 메시(room.r3d)를 짓는다 — 원판과 거울판(<art>@m).
# 사용: BLENDER=<blender 실행 파일> sh tools/Room3D/build_rooms.sh <질감 폴더> [맵 id …]
#   질감 폴더 = <이름>/diff.jpg·nor.jpg (README). 맵을 안 주면 Data/maps 의 cathedral_* 전부.
#   결과는 src/DiabloDefenceRemastered/Assets/d1/maps/<맵 그림 폴더>/room.r3d (자원 폴더 — 저장소에 넣지 않음).
set -eu

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
game="$root/src/DiabloDefenceRemastered"
tex=${1:?"질감 폴더를 준다"}
shift
blender=${BLENDER:?"BLENDER 에 blender 실행 파일 경로를 준다"}

if [ "$#" -eq 0 ]; then
  set -- $(cd "$game/Data/maps" && ls cathedral_*.json | sed 's/\.json$//')
fi

for id in "$@"; do
  for variant in "" "@m"; do
    art="$game/Assets/d1/maps/$id$variant"
    [ -f "$art/arena.json" ] || continue
    flag=""
    [ "$variant" = "@m" ] && flag="--mirror"
    log="$art/room.r3d.log"
    if "$blender" -b -P "$here/export_room.py" -- "$art/arena.json" "$game/Data/maps/$id.json" "$tex" "$art" $flag > "$log" 2>&1; then
      rm -rf "$art/_col"
      echo "ok   $id$variant $(grep -o 'exported [0-9]* verts' "$log")"
    else
      echo "FAIL $id$variant (로그: $log)"
    fi
  done
done
