# 실시간 3D 방 짓기

게임 맵 데이터로 실제 크기의 3D 방을 Blender 에서 짓고, 게임이 읽는 방 메시(`room.r3d`)로 내보낸다. 원작 그림은 쓰지 않는다.

- 배치 = `Data/maps/<맵 id>.json` 의 `layout.place`(`at`·`line`·`grid`) + 그 맵 그림 폴더 `arena.json` 의 막힌 칸(`cells`).
- 기둥(첫 기둥은 무너진 기둥 + 쓰러진 토막)·석관(몰딩·비뚤어진 박공 뚜껑·돌 단지)은 모양을 짓고, 벽·쇠창살·문 조각은 그 조각 칸(하위 칸 2×2) 안의 막힌 하위 칸만 덮는다. 보이는 벽과 못 가는 칸이 같다.
- 벽 조각과 어느 조각에도 안 걸린 막힌 칸은 이어진 덩어리마다 벽 하나로 쌓는다: 줄 높이를 덩어리가 같이 쓰고 돌이 칸 경계를 넘어 엇갈려 이어지며, 돌 사이 틈으로 어두운 속이 보여 줄눈이 된다. 윗줄은 긴 축을 따라 계단처럼 무너진다.
- 거울판(`<그림 폴더>@m`)은 `--mirror` 로 좌표 tx↔ty 와 조각 방향 `_h`↔`_v` 를 바꾼다(게임 `MapMirror` 와 같은 규칙).
- 같은 정점은 하나로 합쳐 인덱스로 내보낸다.

## 준비

- Blender 5.2 (포터블 zip 이면 충분).
- 질감 폴더: `<이름>/diff.jpg`(또는 `diff.png`)·`nor.jpg`·`rough.jpg`·`ao.jpg`. 지금 쓰는 이름은 `monastery_stone_floor`(바닥)·`rock_surface`(돌 하나하나 — 벽 돌·기둥·석관·부스러기, 줄눈 없는 돌)·`stone_block_wall`(앞 턱)·`dark_wooden_planks`(문)·`rusty_metal_04`(창살·문 쇠 띠·횃불 받침). [Poly Haven](https://polyhaven.com) 의 CC0 질감을 받아 둔다.
- 게임 자원 폴더에도 같은 질감을 `Assets/r3d/tex/<이름>/diff.jpg`·`nor.jpg` 로 둔다(방 메시가 이 경로를 가리킨다).

## 실행

```sh
BLENDER=<blender 실행 파일> sh tools/Room3D/build_rooms.sh <질감 폴더> [맵 id …]
```

맵을 주지 않으면 `Data/maps` 의 `cathedral_*` 전부를 원판·거울판으로 짓는다. 결과는 `src/DiabloDefenceRemastered/Assets/d1/maps/<그림 폴더>/room.r3d` 이고, 자원 폴더라 저장소에 넣지 않는다. 방 하나에 10초 안팎.

방 하나만 지을 때:

```sh
<blender> -b -P tools/Room3D/export_room.py -- <arena.json> <map.json> <질감 폴더> <출력 폴더> [--mirror]
```

## 게임에서

- 지금 들어간 방의 `room.r3d` 만 읽는다(방 이동 어두워짐 안, 질감은 방들이 같이 씀). 로그 `ROOM3D map=… load_ms=…`.
- 확인: `--room 1:2 --map <맵 id>[@m]` 로 그 방을 연다.

## room.r3d 형식

`R3D1` · 재질 수(int) · 재질마다 { 이름 · 색 질감 경로 · 법선 질감 경로(문자열 = int 길이 + UTF-8) · 색 float4 · 거칠기 float · 정점 수 · 인덱스 수 · 정점(float 12: 위치·법선·접선 xyz + 바이탱젠트 부호·UV) · 인덱스(int) }. 좌표는 Blender(X = Tx, Y = −Ty, Z = 위, 단위 = 하위 칸).
