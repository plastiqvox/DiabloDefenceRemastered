# 메테오 꼬리·폭발 스프라이트 규격 (2026-12-02)

메테오의 **꼬리 불길**과 **착탄 폭발** 원화를 프레임을 늘려 다시 만든다.

- **꼬리:** 지금은 그림 1장을 셰이더로 휘어 일렁이게 한다. 이것을 **실제로 타오르는 16프레임 반복 불길**로 바꾼다.
- **폭발:** 지금 16프레임(0.72초, 초당 약 22장)을 **32프레임**(초당 약 44장)으로 늘린다.

이 문서는 원화 제작과 자원 파일까지를 다룬다. 게임 재생 코드는 5장의 경계만 적는다.
기존 기록은 `src/DiabloDefenceRemastered/OwnAssets/effects/meteor/` 에 있다. 시작 전에 그 폴더의 `README.md`, `manifest.json`, `*.prompt.txt` 를 읽는다.

---

## 1. 바꾸지 않는 것

- **판정과 데이터:** 투사체·폭발·장판 ID(`pj_meteor`·`fx_meteor_explode`·`fx_meteor_fire`)와 낙하 1.2초·폭발 수명 0.72초·피해·반경은 그대로다.
- **돌:** 3D 바위로 바뀌었다(`MeteorRockMesh`). 돌 그림(`meteor_core.png`)은 3D 방이 아닐 때만 쓰는 예비이고, 이번에 다시 만들지 않는다.
- **바닥 불:** 파이어월 방식 셰이더 불로 바뀌었다. 탄 바닥 돌(`meteor_ground_base.png`)은 그대로 쓴다.
- **화면 크기:** 그리는 크기와 기준점은 2장 값 그대로다. 그림이 그 칸 안에서 자라야 하고, 칸 전체를 키우거나 옮기지 않는다.
- **효과 분리:** 빛·충격파 고리·화면 흔들림·불씨·열 아지랑이는 게임이 따로 그린다. 그림에 넣지 않는다.

## 2. 자원 규격

### 2.1 꼬리 `meteor_tail_loop.png`

| 항목 | 값 |
|---|---|
| 시트 | 1024×1536 RGBA 한 장, **4열 × 4행**, 칸 256×384, 읽는 순서로 1~16 |
| 게임 표시 | 칸 하나를 136×260 논리 px로, 원점 (0.5, 0.85) — 불의 뿌리가 바위에 붙는 자리 |
| 뿌리 위치 | **모든 칸에서 칸 안 (50%, 85%) 고정.** 바위가 그 자리에 오고 불은 위로 흐른다 |
| 재생 | 반복, 프레임당 0.04초(한 바퀴 0.64초), 인접 칸 섞음 |
| 반복 | **16 → 1 이 이어진다.** 큰 불길이 위로 흘러 사라지고 아래에서 새로 솟는 흐름이 끊기지 않는다 |
| 여백 | 칸마다 위·옆 8% 이상 투명. 칸 사이로 번지지 않음 |

### 2.2 폭발 `meteor_impact_life_a.png` · `meteor_impact_life_b.png`

| 항목 | 값 |
|---|---|
| 시트 | 1536×1024 RGBA **두 장**. 각 4열 × 4행, 칸 384×256(지금과 같음) |
| 순서 | a = 프레임 1~16, b = 프레임 17~32, 각 장 안에서 읽는 순서 |
| 게임 표시 | 폭발 반경 × 2.8 너비, 그 2/3 높이의 칸. 원점 (0.5, 0.925) = 착탄점(지금과 같음) |
| 착탄점 | **모든 칸에서 칸 안 (50%, 88%) 고정** |
| 재생 | 한 번, 프레임당 0.0225초 × 32 = 0.72초, 인접 칸 섞음 |
| 이어짐 | **a 의 16 → b 의 17 이 인접 프레임처럼 이어진다.** b 를 만들 때 a 의 마지막 두 칸을 참조로 준다 |
| 끝 | 32번은 거의 비어 있고, 희미한 먼지·불티 몇 점만 남는다(바닥 불은 게임이 따로 그림) |
| 여백 | 칸마다 8% 이상 투명. 파편·연기가 칸 밖으로 잘리지 않음 |

### 2.3 설명 파일

`meteor_tail_loop.json`:
```json
{ "columns": 4, "rows": 4, "frame_time": 0.04, "origin": [0.5, 0.85], "loop": true,
  "playback": "16-frame seamless upward flame loop attached to the falling rock" }
```

`meteor_impact_life.json`(덮어씀):
```json
{ "columns": 4, "rows": 4, "pages": ["meteor_impact_life_a.png", "meteor_impact_life_b.png"],
  "frame_time": 0.0225, "origin": [0.5, 0.925], "loop": false,
  "playback": "one 32-frame lifecycle normalized to fx_meteor_explode lifetime" }
```
- 예전 한 장 폭발(`meteor_impact_life.png`)은 새 그림이 게임에 들어갈 때까지 지우지 않는다.

## 3. 그림 방향

공통: 지금 메테오 원화와 같은 화풍으로 만든다.
- 실사에 가까운 연소, 호박색·주황 불길 사이에 어두운 틈이 있다.
- 다크 판타지의 가라앉은 색이다.
- 화면을 덮는 흰 빛 원반이 없다.
- 진짜 투명 배경이다. 검정·흰색·체크 무늬 배경, 테두리, 글자, 땅·캐릭터를 넣지 않는다.

### 3.1 꼬리 프롬프트 요지
```
ONE 1024x1536 transparent RGBA sheet, EXACTLY 4 columns x 4 rows of equal 256x384 cells, 16 frames in reading order.
A SEAMLESS LOOP of an upward flame-and-smoke wake trailing behind a meteor falling straight down the screen.
In EVERY cell the white-gold hot source is fixed at local (50%,85%); flame ribbons stream UPWARD and peel outward,
turning into ragged translucent charcoal smoke and cinder filaments near the top.
Each frame REDRAWS the flames: sheets of fire are born at the source, rise, split and dissolve upward,
so the motion is real combustion, not one image shifted or warped. Frame 16 must flow into frame 1 with no jump.
Keep width and height of the whole plume about the same in every frame (no pulsing size).
Same style as the existing meteor tail material (amber ribbons, dark voids between folds, small separated embers).
8% transparent padding in every cell, no bleed between cells. No rock, no ground, no glow disk, no text.
```

### 3.2 폭발 프롬프트 요지

`meteor_impact_life.prompt.txt` 의 내용을 바탕으로 32프레임 과정으로 늘려 나눈다.

- **a (1~16):**
  - 1: 착탄점의 작은 점화
  - 2~6: 불꽃 왕관이 위·바깥으로 터지고 큰 현무암 파편이 날아오름
  - 7~12: 가장 넓고 높은 순간(칸 너비 약 80%, 높이 약 70%)
  - 13~16: 불 가닥이 찢어지기 시작하고 파편이 멀리 날아감
- **b (17~32), a 의 15·16번을 참조로:**
  - 17~22: 불이 녹슨 붉은색으로 식고, 파편이 떨어지며 낮은 먼지 치마가 바닥 타원으로 퍼짐
  - 23~28: 밝은 불은 대부분 사라지고 회갈색 먼지 덩이와 드문 불티만 남음
  - 29~32: 먼지가 옅어지며 거의 사라짐

모든 칸이 불의 모양과 파편 위치를 새로 그려야 한다. 같은 불길 결이나 바위 배치를 칸마다 되풀이하지 않는다. 다만 인접 칸끼리는 이어진다.

## 4. 기록

- 프롬프트는 `meteor_tail_loop.prompt.txt`·`meteor_impact_life_a.prompt.txt`·`meteor_impact_life_b.prompt.txt` 에 그대로 남긴다.
- `manifest.json` 에 생성 원본 경로·실제 크기·알파 유무·SHA-256 을 더한다.
- `README.md` 의 표와 설명을 새 파일 기준으로 고친다. 예전 한 장 꼬리·폭발이 참조용으로 남는다는 점도 적는다.

## 5. 게임 쪽 (이 작업 범위 밖 — Claude 가 함)

- **꼬리:** 16프레임 반복 재생, 인접 칸 섞음. 지금 셰이더의 그림 휘기는 빼거나 아주 약하게 둔다. 바위 열에 따른 밝기, 꼬리 불씨, 아지랑이는 그대로다.
- **폭발:** 두 장(`pages`)을 32프레임으로 이어 재생한다.
- **예비:** 새 그림을 못 읽으면 지금 그림으로 돌아간다.

## 6. 검수와 완료 조건

1. 크기·칸: 시트 크기와 칸 수가 정확하다. 빈 칸·중복 칸·칸 경계 잘림·흰 테두리·불투명 배경이 없다.
2. 기준점: 칸마다 꼬리 뿌리(50%, 85%)·폭발 착탄점(50%, 88%)이 움직이지 않는다. 밝기 중심이나 맨 아래 픽셀로 재서 표로 남긴다.
3. 반복: 꼬리 16 → 1, 폭발 a16 → b17 을 인접 프레임처럼 비교했을 때 튀지 않는다.
4. 크기 일관: 꼬리 전체 높이·폭이 칸마다 크게 출렁이지 않는다(±10% 이내).
5. 실제 재생: `--preview meteor` 에서 실제 속도로 몇 번 이상 보고, FHD·4K 에서 확인한다. 저장 폴더는 분리한다.
6. 넘길 것: 위 PNG·JSON·프롬프트 파일, 고친 `manifest.json`·`README.md`, 검수 시트(칸 번호가 적힌 연속 미리보기, 기준점 표, 반복 경계 비교).

## 7. 하지 말 것

- 칸 전체를 키우거나 옮겨서 성장·움직임을 흉내 내기.
- 한 장을 휘거나 크기만 바꿔 프레임 채우기.
- 꼬리에 바위나 땅, 폭발에 충격파 고리·바닥 불·영구 분화구 넣기.
- 흰 빛 원반이 화면을 덮을 만큼 밝게 하기.
- 다른 게임의 그림을 본뜨기.
