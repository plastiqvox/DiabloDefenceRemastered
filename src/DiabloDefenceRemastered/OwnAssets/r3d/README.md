# 성당 3D 배경 텍스처 — 2026-11-27

내장 imagegen으로 새로 생성한 색상 텍스처와 OpenGL tangent-space 노멀맵이다. 각 그림은 1254×1254이며, 생성 PNG를 변경 없이 사용한다. 게임의 FHD·QHD·4K 화면 해상도와 재질 이미지의 해상도는 별개다.

| 폴더 | 사용처 |
|---|---|
| `tex/monastery_stone_floor/` | 바닥 석판 |
| `tex/floor_2/`·`floor_3/`·`floor_4/` | 2층 자갈돌·3층 바둑판 대리석·4층 점판암 바닥(2026-12-23) |
| `tex/gate_flag/` | 숲길 성문 앞 포석과 문턱(2026-12-27). `monastery_stone_floor`에서 금과 얼룩을 키워 `tools/Room3D/flag_tex.py`로 다시 구운 것 |
| `tex/rock_surface/` | 벽돌 개별 표면·기둥·석관·돌 부스러기 |
| `tex/front_wall_stone/` | 4시·7시 앞벽 전용 거친 석재 색상 |
| `tex/stone_block_wall/` | 앞턱의 쌓은 석재(2026-12-03 앞 턱을 없애 지금은 안 씀) |
| `tex/dark_wooden_planks/` | 나무 문·횃불 자루 |
| `tex/rusty_metal_04/` | 창살·문 쇠 띠·횃불 받침 |

각 폴더의 `diff.png`는 색상, `nor.png`는 법선이다. `texture-manifest.json`에 실제 프롬프트·참조 관계·SHA-256·해상도를 보존했다. 별도 API나 CLI는 사용하지 않았다. 검수용 축소 이미지와 2×2 반복 확인 시트는 게임에 사용하지 않는다.

`RoomMesh.Load`가 방 메시의 `r3d/tex/<폴더>/<파일>.jpg` 대신 같은 경로의 `own/r3d/tex/<폴더>/<파일>.png`를 우선 읽는다. 빌드가 이 폴더를 `Assets/own/r3d/`에 복사한다. 새 파일이 없으면 해당 원본 질감을 사용한다. 원본 `Assets/r3d/tex/`와 17개 `room.r3d`는 유지했다. 기하·UV·충돌·횃불·벽 가림 방식은 바꾸지 않았다.

현재 셰이더는 색상과 법선만 읽는다. 거칠기·금속성 맵을 새로 연결하지 않았다. 게임을 재시작해야 캐시된 질감이 바뀐다. 실제 실행 로그 `ROOM3D ... texture_overrides=10`으로 다섯 쌍의 적용을 확인할 수 있다.

2026-11-29: 앞 두 벽(`front`)에는 작은 돌에서도 균열·박리·거친 입자가 읽히는 `tex/front_wall_stone/diff.png`를 우선한다. 원본 1254×1254 PNG를 그대로 사용하며 프롬프트는 같은 폴더의 `diff.prompt.txt`, 생성 출처·SHA-256은 `manifest.json`에 둔다. 이 재질은 색상 텍스처만 추가했다. 앞벽의 기존 법선 빛 제외(`NormalAlpha=0`)와 그림자·가림 방식은 유지한다(2026-12-03: 앞벽을 줄눈 있는 벽 하나로 다시 지으며 법선 빛 제외 대신 앞벽 표시 법선·감싸는 빛으로 바꿈, 앞 턱이 없어져 로그는 `texture_overrides=9`). 기존 다섯 쌍과 함께 읽히면 로그는 `texture_overrides=11`이다. 파일이 빠지면 메시의 기존 `rock_surface` 질감으로 돌아간다. 9개 스테이지의 원판·거울판 17개 메시가 같은 재질 이름을 쓰므로 메시 재출력 없이 공통 적용된다.

2026-12-23: 층별 바닥(`tex/floor_2~4/`)은 imagegen이 아니라 Poly Haven의 CC0 질감을 `tools/Room3D/floor_tex.py`로 다시 구운 것이다. 원본 주소와 SHA-256은 `texture-manifest.json`에 있다. `RoomMesh.FloorTexture`가 방의 층에 맞춰 바닥에만 쓰고, 파일이 없으면 `tex/monastery_stone_floor/`로 돌아간다.

2026-12-26: 바깥 배경(숲길 `forest_road/`·섬 `isle/`)이 쓰는 `wild/`의 색·법선 질감 18쌍은 Poly Haven의 CC0 자산(1K)을 바꾸지 않고 옮긴 것이다. 절벽·석상·그루터기·초롱 등은 같은 이름의 스캔 모형을 면을 줄여 방 메시에 넣었다. 원본 주소·만든 사람·SHA-256은 `texture-manifest.json`의 `wild/…` 항목에 있다. `stars/`의 은하와 별자리 그림은 외부 자산 없이 `tools/Room3D/stars.py`가 계산해 굽는다.

2026-12-27: `wild/crow_diff.png`는 까마귀의 날개깃·비늘깃·부리·다리 색 질감이다. 외부 자산 없이 `tools/Room3D/crow.py`가 계산해 굽고 `Rendering/CrowBody.cs`가 자리를 나눠 쓴다.

2026-12-27: `tex/shrine_leaf/diff.png`는 제사장의 덩굴·풀꽃·사이프러스 잎의 색이다. 가로가 색조이고 세로가 밝기인 128×128 그림이며, 외부 자산 없이 `tools/Room3D/gothic.py`의 `leaf_picture`가 계산해 굽는다.

2026-12-28: `tex/shrine_stone`·`shrine_flag`·`shrine_moss`·`shrine_cliff`·`shrine_earth`는 제사장의 돌과 흙이다. 내장 imagegen으로 만든 사진풍 원본을 `tools/Room3D/shrine_tex.py`가 이음매를 없애고 법선을 뽑아 굽는다. 같은 도구가 띠 장식 높이 그림도 `tools/Room3D/shrine_frieze.npz`에 담는다. 프롬프트와 SHA-256은 `texture-manifest.json`의 `shrine_…` 항목에 있다.

2026-12-27: `forest_road/brier.bin`은 싸우는 동안 길목을 막는 덤불 모양이다. `tools/Room3D/brier.py`가 지도의 `bar_n` 앵커에 맞춰 굽고 `Rendering/BrierGate.cs`가 읽는다. 앵커를 옮기면 다시 굽는다.
