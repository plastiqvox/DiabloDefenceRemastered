# 지팡이 주인공 스프라이트 규격 (2026-12-02, 2026-12-03 개정)

> **2026-12-26:** 게임에 보이는 주인공은 실시간 3D 모형(`tools/HeroModel`)으로 바뀌었다. 동작 이름, 장 수, 장 간격, 칸과 발 기준점은 이 문서 그대로이고 모형도 여기에 맞춘다. 아래의 외형과 그림 제작 내용은 메시가 없을 때 대신 쓰는 2D 시트의 것이다.

> **2026-12-03 개정:** 쥐는 법을 "두 손으로 몸 가운데" → **"오른손 한 손으로 몸 옆"**으로 바꿨다. 시전 단계 그림도 다시 정했다.
> 1차 남쪽 시안에서 나온 문제와 고친 이유는 10장에 적었다. 바뀐 곳은 3.2·3.3·4장·10장이다.
>
> **체격 기준 재개정:** 전 방향이 작고 뭉툭해 보인다는 검토에 따라, 체격 기준은 현재 커밋의 **맨손 기본 주인공 `sln`**으로 바꾼다. 특히 서쪽(9시)의 후드·어깨·허리 폭과 다리·장화 비율을 같은 높이에서 대조한다. 이전 생성 모델은 체격 기준에서 제외한다. 보라 지팡이 디자인과 승인한 남쪽 시전의 단계·자세는 유지한다.

주인공 외형을 **지팡이를 든 모습 하나로 통일**하고, 모든 마법이 **지팡이 끝에서 나가게** 다시 만든다.
시전은 공통 단계 시계를 쓰고, 발사 전후의 자세는 주문 원소에 맞춘다. 발사 시각과 이동 판정은 시뮬레이션이 정한다.

이 문서는 원화 제작과 패킹·메타데이터까지를 다룬다. 게임 쪽 재생 방식과 마법 출발점 연결은 6장에 경계만 적는다.
작업 전에 `tools/HeroSpritePack/README.md` 와 스프라이트 제작 지침(공통 체격·발 기준점·반복 경계 검수)을 읽는다.
값이 현재 코드·데이터와 다르면 현재 계약을 따르고 그 차이를 보고한다.

---

## 1. 바꾸는 범위

| 항목 | 지금 | 새로 |
|---|---|---|
| 외형 | 9벌(천·가죽·판금 × 맨손 n·방패 u·지팡이 t) | **지팡이 1벌** — 9개 외형 ID 를 모두 이 한 벌에 연결(장비 선택 코드는 건드리지 않음) |
| 방향 | 8방향, 5방향 그림 + 3방향 좌우 반전 | 같음 |
| 대기 `idle` | 8프레임, 0.2초 | 16프레임, 0.1초 |
| 걷기 `walk` | 8프레임, 0.1초 | 16프레임, 0.058초 |
| 달리기 `run` | 없음 | 16프레임 반복, 0.065초, 걷기와 같은 발 위상. 재생 배율이 속도/95라 달리는 속도 148에서 한 장이 0.042초이고, 한 바퀴에 나아가는 99px이 그림의 보폭과 같아야 발이 미끄러지지 않는다 |
| 회피 `dash` | 없음 | 8프레임 단발, 대시 지속 시간에 맞춰 재생 |
| 시전 `cast` | 12프레임, 0.05초, 시전 이벤트 8 | **16프레임, 단계 표시**(3장) |
| 채널 `channel` | 없음 | 12프레임, 0.05초 반복(인페르노처럼 누르는 동안) |
| 사망 `die` | 20프레임, 갑옷별 맨손 공유 | 40프레임, 0.05초, 지팡이를 떨어뜨림 |

- 마법 효과(불·번개·빛·입자)는 **그림에 넣지 않는다**. 게임이 그린다.
- `cast_fire`·`cast_lightning`·`cast_magic`은 기본 16칸을 공유한다. 긴 주문의 모으기와 인페르노의 지속 시전은 기존 그림을 쓴다.
- `staff_action`은 방향마다 16칸이다. 1–4는 자세 정리·달리기 출발·급반전·급정지다. 5–8은 화염 내지르기, 9–12는 냉기 들어 올리기, 13–16은 번개 휘두르기다. 클립을 공유하는 주문도 실제 원소로 구분한다.
- 발사 전 마지막 0.25초 이내에 준비와 모으기를 나눠 보인다. 발사·회수는 기존 단계에 맞추고 광원은 각 자세의 보석 좌표를 따른다. 급반전에서는 두 틱마다 한 방향씩 돌며 이동 입력은 바로 반영한다.

## 2. 고정 계약

| 항목 | 값 |
|---|---|
| 논리 칸 | 160×192 (4x 원본 640×768) |
| 발 기준점 | (80, 136) 논리 px |
| 공통 체격 | 중립 자세 몸 높이 **64 논리 px**. `production.json` = `{"reference_row": true, "body_height": 64}` |
| 방향 순서(게임 열) | 0 남 · 1 남서 · 2 서 · 3 북서 · 4 북 · 5 북동 · 6 동 · 7 남동 |
| 그리는 방향 | 0~4(남·남서·서·북서·북). 5~7 은 3·2·1 을 발 축에서 반전 |
| 오른쪽을 보고 그린 원화 | `frames.json` 항목에 `source_mirrored: true`(포즈 칸마다 반전, 시트·순서는 그대로) |
| 생성 시트 격자 | 칸 448×448, 4열, 발 y = 368(가이드와 같음). 첫 행 = 중립 기준 자세 4개(애니메이션에 넣지 않음) |
| 투명 배경 | 필수. 흰 테두리·잘림 금지(패커가 거부) |

- 시트 하나 = 동작 하나 × 방향 하나. 행 수 = ceil(프레임 ÷ 4) + 1(기준 행).
- 추가 동작 `staff_mobility`는 방향별 4×4 시트에 달리기 두 줄과 회피 두 줄을 넣는다. 공통 모델은 지팡이 주인공의 중립 자세다. `registration.json`에 방향별 고정 배율, 각 자세의 발 기준점과 보석 중심을 기록한다.
- 칸마다 몸을 가운데로 다시 놓거나 프레임마다 크기를 맞추지 않는다. 발 기준선과 몸 중심을 유지한다.

## 3. 지팡이와 동작

### 3.1 지팡이 디자인 (모든 방향·프레임 동일)

- 길이 = 몸 높이의 약 **1.15배**. **지금 주인공의 지팡이 그대로**(2026-12-03 — 처음 규격의 "평범한 나무 + 청록 보석"은 게임 크기에서 가는 막대·창처럼 보였다):
  마디·띠가 새겨진 나무 몸통, 끝에서 장식 받침(발톱처럼 감싼 틀)이 **뾰족한 보라 결정**을 물고 있다.
- **보석 색은 보라**(색상 260~290°, 가장자리 #8A4DFF 근처 진한 보라 → 안쪽 밝은 라벤더 #C8A8F0). 이 색으로 지팡이 끝 위치를 자동으로 찾는다(5장).
  지금 주인공 그림에서 선명한 보라 픽셀은 보석 자리에만 있고 옷·몸에는 0개였다(2026-12-03 측정) — 옷·장식에 보라를 쓰지 않으면 겹치지 않는다.
  찾기 문턱(채도 0.35 이상)을 넘게 결정 가장자리는 진하게 둔다. 지금 그림의 보석은 옅은 라벤더(#BB9FD4 평균)라 그대로면 문턱에 걸친다.
- 보석은 스스로 크게 빛나지 않는다(빛은 게임이 더한다). 테두리 번짐이나 광채를 넣지 않는다.

### 3.2 기본 쥐는 법 — 오른손 한 손, 몸 옆

- **오른손 한 손**으로 허리~가슴 사이를 쥐고, 지팡이를 **몸 오른쪽 옆**에 거의 수직으로 세운다(지팡이 아래 끝은 발 옆, 땅에 닿을 듯 말 듯).
- 지팡이가 **얼굴·몸통 앞을 지나가지 않는다**. 몸 윤곽과 지팡이가 따로 보여야 한다.
- 보석은 **머리보다 조금 높고 어깨 바깥쪽**에 온다. 뒷모습(북)이나 지팡이 쪽이 몸 뒤로 가는 방향에서도 머리·어깨 위로 보여 후드·망토에 가리지 않는다.
- 왼손(빈손)은 몸 옆에 자연스럽게 둔다.
- **몸 비율은 지금 주인공과 같다**(2026-12-03 — 모델 1차가 몸통·윗옷이 길고 장화가 커서 다리가 짧아 보였다). 후드 끝 0 ~ 발바닥 100 으로 재서:
  눈 ~12%, 허리띠 ~40%, 윗옷 자락 끝 ~67%, 장화 윗단 ~83%. 자락과 장화 사이에 바지가 드러난다(키의 ~15%). 장화는 지금 주인공 크기.
  기준 그림은 지금 주인공 남쪽(`references/outfit-only.png` 같은 것)이고, 키를 같게 맞춘 겹쳐 보기로 검수한다(7장 2).
- 반전 방향(5~7)에서는 지팡이가 왼손으로 간다. 이 크기에서는 받아들인다. 5~7 을 따로 그리지 않는다.

### 3.3 동작별 프레임

아래 동작 설명의 번호는 원화 기준이다. 대기·걷기·달리기·채널은 원화 사이와 반복 경계에 중간 자세를 넣는다. 사망은 마지막 두 원화 사이에 두 자세를 넣고 끝에서 멈춘다.

**대기 `idle` (8)**: 기본 쥐는 법으로 숨쉬기. 빈손·옷자락이 조금 움직인다. 보석 위치가 크게 흔들리지 않게 한다. 8 → 1 이 이어진다.

**걷기 `walk` (8)**: 제자리 걸음(이동은 게임이 한다). 좌우 발이 번갈아 딛는다. 지팡이는 오른손에 세워 들고 걸음에 맞춰 살짝 앞뒤로 흔든다(땅을 짚지 않음). 빈손은 걸음에 맞춰 흔든다. 8 → 1 이 이어진다.

**시전 `cast` (16)** — 단계가 핵심이다.

| 프레임 | 단계 | 그림 | 게임 재생 |
|---|---|---|---|
| 1–4 | 들어 올림 `windup` | 오른손으로 지팡이를 **세운 채** 위로 들어 올림. 빈손은 앞으로 올라가 손바닥을 편다. **지팡이를 가로로 눕히지 않는다** | 시전 시간에 맞춰 늘이고 줄임. 짧으면 앞부분을 건너뜀 |
| 5–8 | 모으기 `charge` | 보석이 **머리 위 조금 앞**에 오는 자세 유지(지팡이 기울기 20° 이내, 보석은 몸 옆으로 크게 벗어나지 않음). 몸은 거의 고정, 옷자락·지팡이만 미세하게 움직임 | 시전이 길면 이 구간을 반복 |
| 9 | 내지름 `thrust` | **중간 자세**: 지팡이가 모으기 자리에서 발사 자리로 반쯤 내려오는 중. 5–8 과 같은 그림이면 안 된다 | |
| 10 | 발사 `release` | 팔을 뻗어 지팡이 끝이 **바라보는 쪽을 머리 높이에서** 가리킴. 지팡이는 앞으로 약 45° 기울여 **지팡이 몸통이 화면에 보이게**(남쪽에서 카메라를 정면으로 겨눠 막대가 점처럼 줄어들지 않게) | 10번이 실제 발사 시각에 맞춰짐 |
| 11–16 | 마무리 `recover` | 11–14 에서 기본 쥐는 법으로 돌아오고 15–16 에서 자리 잡음. 프레임마다 실제로 움직임이 있어야 한다(같은 자세 여러 장 금지) | 고정 속도. 움직이거나 다음 시전을 하면 끊김 |

- **8 → 5 가 튀지 않게** 한다(모으기 반복 경계). 5와 8의 자세가 거의 같아야 한다.
- 10번 발사 프레임은 모든 방향에서 같은 높이·같은 기세로 맞춘다.
- 시전 내내 **지팡이 길이·옷·후드 모양은 기준 행과 같다**. 팔을 들 때 후드가 벗겨지거나 망토 폭이 바뀌지 않는다.

**채널 `channel` (6)**: 10번 발사 자세(오른팔을 뻗어 지팡이를 앞으로 겨눔)를 유지한 채 반동으로 지팡이가 살짝 떨리고 옷자락이 날린다. 빈손은 지팡이 쪽 팔을 받치거나 앞으로 뻗는다. 보석은 계속 바라보는 쪽을 가리킨다. **6 → 1 이 이어진다**.

**사망 `die` (20)**: 쓰러지며 지팡이를 놓친다. 마지막 몇 프레임은 시체 자세 유지(지금 사망과 같은 길이·리듬).

## 4. 생성 프롬프트

- 참조 이미지는 역할을 분리한다. **체격·의복 참조**는 커밋된 맨손 기본 주인공 `OwnAssets/remaster/own/heroes/sln.png`(2026-12-03 작업 트리에서 지움 — 커밋 `3e59a9a`에서 꺼낸다)와 메타의 같은 방향 포즈, **무기 참조**는 기존 보라 지팡이, **동작·칸 참조**는 해당 방향 원본 동작 시트다. 각 역할을 프롬프트에 적는다.
- 프롬프트·참조·원본·등록 값은 지금처럼 `*-generation.json` 에 남긴다.
- **현재 제작 기준**(2026-12-03 체격 재개정): 커밋 `3e59a9a`의 맨손 `sln.png`(Git blob `61022b9ac9dbcecfde1fd4db52fa92d2ff90a42d`)와 같은 방향 동작을 직접 편집 대상으로 쓴다. 생성했던 `hero-staff-proportions-20261203/model-south.png`의 넓은 체격은 재사용하지 않는다. 키만 맞추지 말고 머리·어깨·허리 폭과 다리 길이를 보존한다. 원본·해시·추출 좌표를 작업 폴더의 `body-reference.json`에 남긴다.

공통 틀 (`<...>` 를 바꿔 쓴다):

```
Use image 1 as the MODEL reference (identical body proportions, hood, face, robe, staff) and
image 2 as the LAYOUT reference (cell grid, foot baseline, frame order).
Isometric 3/4 top-down camera (~30° pitch), the character faces <DIRECTION>. Transparent background.
Grid: 4 columns, cells 448×448, feet on the same baseline (y = 368) in every cell, nothing cropped.
Row 1: four identical neutral reference poses — staff held upright in the RIGHT hand at the character's
right side (one hand only), the shaft never crosses the face or torso, the purple crystal slightly above head
height and outside the shoulder line, the free left hand relaxed at the side. Not part of the animation.
Body proportions exactly as the current hero (measured from hood top to sole): belt at ~40%, tunic hem at ~67%,
trousers visible between the hem and the boot tops, boot tops at ~83%, boots of the reference size — legs never shorter.
Rows 2+: <ACTION>, <N> frames, left to right.
Staff: exactly the staff of the current hero reference — about 1.15× body height, carved banded wood shaft,
an ornate claw-like head cradling a pointed violet crystal (deep violet edges, light lavender core) at the top,
same length, grip and crystal in every frame; the crystal is never hidden by the body, hood or cape.
<ACTION PHASES>
No magic effects, no glow, no particles, no motion blur, no ground shadow, no text.
```

`<DIRECTION>`: south / south-west / west / north-west / north (오른쪽을 보고 그렸으면 `source_mirrored`).

`<ACTION PHASES>`:

- idle: `8 frames, gentle breathing in the neutral one-handed grip; the crystal stays almost still; frame 8 flows into frame 1.`
- walk: `8 frames, walking in place (no travel), left and right feet alternate contact, the staff carried upright in the right hand and swinging slightly with the stride (it does not touch the ground), the free arm swings naturally; frame 8 flows into frame 1.`
- cast: `16 frames, the staff stays in the right hand. Frames 1–4: lift the staff STILL UPRIGHT (never horizontal, never held like a bar over the head) until the crystal is just above and slightly in front of the head; the free left hand rises forward with an open palm. Frames 5–8: hold that raised pose, a subtle loopable charge — body almost still, the staff tilts less than 20°, only robe and staff sway; frame 8 must flow back into frame 5. Frame 9: an in-between, the staff halfway down from the charge position toward the release (clearly different from 5–8). Frame 10 (release): the right arm extends and the staff tilts about 45° forward so the crystal points toward the facing direction at head height; the shaft stays clearly visible (do not aim it straight at the camera). Frames 11–14: return to the neutral one-handed grip; frames 15–16: settle. Every frame shows real movement. Hood, cape and staff length stay exactly as in row 1.`
- channel: `6 frames, hold the release pose of the cast (right arm extended, staff tilted forward, crystal pointing toward the facing direction at head height, shaft visible), small recoil tremble of the staff and flowing robe; frame 6 flows into frame 1.`
- die: `20 frames, collapse to the ground and drop the staff; the last frames hold the corpse pose.`

## 5. 패킹·메타데이터 (도구 확장)

`tools/HeroSpritePack` 는 지금 동작별 프레임 수를 원본(12·8·8·20)과 대조해 거부한다. 다음을 확장한다.

1. **동작 목록**: `cast` 16, 새 `channel` 6. 이 두 동작은 원래 자원과 프레임 수를 대조하지 않는다. 등록(발 기준·고정 배율)은 고정 체격 모드 그대로.
2. **외형**: 지팡이 한 벌을 만들고, 설치할 때 9개 외형 ID(`ln`~`ht`)를 모두 같은 아틀라스로 연결한다.
3. **단계 메타**: 외형 메타 JSON 의 동작에 단계를 적는다(프레임 번호는 1부터).
   ```json
   "cast":    { "...": "...", "phases": { "windup": [1, 4], "charge": [5, 8], "release": 10, "recover": [11, 16] } },
   "channel": { "...": "...", "phases": { "loop": [1, 6] } }
   ```
4. **지팡이 끝 위치 `tips`**: 동작마다, 방향(8) × 프레임마다 보석 중심을 **발 기준 논리 1x 좌표(x, y; 위가 −)**로 적는다.
   - 등록된 4x 포즈에서 보라 픽셀 덩어리(색상 260~290°, 채도 0.35 이상 — 3.1)를 찾아 무게중심을 구한다. 반전 방향은 x 를 뒤집는다.
   - `tools/HeroSpritePack` 의 보석 찾기는 1차 때 청록으로 만들었다(2026-12-02). 보라 범위로 바꾼다.
   - 못 찾았거나 덩어리가 둘 이상인 프레임은 목록(`tips-report.json`)으로 뽑고 손으로 정한 값을 같은 파일에 적는다. **빈 값을 남기지 않는다**.
   - 형식 예: `"tips": [[x, y], ...]` (방향 0의 프레임 1..N, 방향 1의 ..., 순서 = rects 와 같게)
5. **시전 이벤트**: 지금의 "시전 이벤트 8"은 새 시전에서 `release` 10 으로 대체한다(게임 연결은 6장).
6. 기존 계약은 유지한다. 그림 묶음 ID·`sprite_sets`·직업 정의·소리 연결·능력치는 바꾸지 않는다. 다만 1벌로 바꾸는 데 필요한 `hero.json` 경로 연결은 예외다.

## 6. 게임 쪽 (이 작업 범위 밖 — 경계만)

이 규격의 결과물을 받아 Claude 쪽에서 한다. 원화 작업자는 하지 않는다.

- 시전 재생: 들어 올림을 시전 시간에 맞춤 → 길면 모으기 반복 → `release` 프레임이 실제 발사 시각 → 마무리는 고정 속도. 짧은 시전은 들어 올림 앞부분을 건너뜀.
- 캐스팅 속도 능력치: 시전 시간에만 곱한다(그림은 자동으로 따라감).
- 채널 주문(인페르노): `channel` 반복.
- 마법 출발점: 모든 주문의 그림 출발점을 `tips` 로(맞힘 판정 위치는 그대로). 지금 인페르노의 손 위치 표(`InfernoArt.HandOffset`)는 이것으로 바꾼다.
  - 바뀜(2026-12-03 사용자 "파이어볼트·아이스볼트 — 휘어져 발사하는 느낌" → "발에서 나가는 것도 이상" → "손 높이에서 나가자 — 인페르노 빼고 손으로"): 지팡이 끝에서 궤도로 미끄러져 붙이던 방식(0.14초)이 휜 탄도로 보여 그만뒀다. 주인공 발에서 나간 탄은 그림만 손 높이(`StaffLaunch.HandHeight` 31px)로 띄워 판 궤도 위를 곧게 날고, 번개·체인 라이트닝·차지드 볼트는 방향별 손 자리(`StaffLaunch.Hand`)에서 시작한다. 인페르노만 지팡이 끝(`TipOffset`). 파이어볼은 원래 24px 높이에 반지름 21px 불덩이라 그대로.

## 7. 검수와 완료 조건

다음을 모두 확인하고 결과를 보고한다. 하나라도 못 하면 "완성"으로 표시하지 않는다.

1. `inspect`: 빈 프레임·중복·잘림·흰 테두리 없음. 방향 5 × 동작 5 시트 전부.
2. 체격: `rig-report.json` 의 중립 높이·고정 배율이 방향·동작 사이에 고르다(기준 행 높이 차 8% 이내). 8방향 발 기준선 비교 시트.
   지금 주인공과 키를 같게 맞춰 겹친 비교 시트(10% 가로선)로 허리띠·자락·장화 윗단 높이가 3.2 의 값 ±3% 안인지 본다.
3. 반복 경계: 대기·걷기·달리기 16→1, **시전 8→5**, 채널 12→1 을 인접 프레임처럼 비교해 튀지 않음.
4. 걷기: 좌우 발 교대가 실제로 있음.
5. 시전 10번: 8방향 모두 보석이 바라보는 쪽, 머리 높이.
6. 지팡이·보석: 모든 프레임에서 같은 길이·크기, 보석이 보임. `tips` 빈 값 0개, `tips-report.json` 검토 완료.
7. 게임: `--preview hero`, `--preview hero-staff` 로 실제 재생 속도 한 주기 이상, FHD 와 4K. 저장 폴더는 분리.
8. 설치: `InstallPack.ps1` 로 시험 실행본 먼저. 원본·설치 전 파일·해시 기록 보존. 다른 캐릭터·몬스터·데이터 변경 없음.

## 8. 넘겨줄 것

- 작업 폴더: 시트 PNG 25장(+ 다시 그린 것), `frames.json`, `production.json`, `*-generation.json`, `rig-report.json`, `tips-report.json`, 검수 시트.
- 저장소: `tools/HeroSpritePack` 확장, `OwnAssets/heroes/`·`OwnAssets/remaster/own/heroes/` 의 새 아틀라스·메타(단계·`tips` 포함), `hero.json` 연결 변경.
- 보고: 바꾼 자원·도구와 범위, 실제로 확인한 방향·동작·해상도, 남은 원화 문제와 검수하지 못한 항목.

## 9. 하지 말 것

- 마법 효과·광채·그림자를 그림에 넣기.
- 키 프레임 몇 장을 반복하거나 보간해서 프레임 수 채우기.
- 방향이나 프레임마다 몸 크기·위치를 따로 맞추기(가운데 정렬, 높이 맞춤).
- 지팡이 길이·쥐는 손 높이·보석 크기를 방향마다 바꾸기.
- 보석과 같은 보라를 옷·장식·후드 안감에 쓰기.
- 시전을 마법마다 따로 만들기.
- 지팡이를 두 손으로 몸 가운데에 쥐거나, 머리 위에 가로로 눕혀 들기(10장).

## 10. 1차 남쪽 시안(2026-12-02)에서 고친 점

GPT 1차 결과(`art-previews/DiabloDefenceRemastered/hero-staff-unified-spec-south-20261202/`)를 검토하고 원화 승인을 보류했다. 원인 일부는 이 규격의 문구였다.

| 문제 | 원인 | 고친 곳 |
|---|---|---|
| 기본 자세에서 지팡이가 얼굴·몸통을 세로로 갈라, 게임 크기에서 얼굴이 안 보임 | "몸 앞 가운데 선" | 3.2 — 오른손 한 손, 몸 옆 |
| 모으기(4–9)에서 지팡이를 머리 위 가로로 들어 역기 드는 모습. 보석이 화면 오른쪽으로 25px 벗어나 시전 빛이 옆으로 치우침 | "up and back over the head" 가 눕히기로 해석됨 | 3.3·4장 — 세운 채 들어 올림, 가로 금지, 기울기 20° 이내 |
| 9 → 10 이 한 번에 바뀌어 순간이동처럼 튐 | 9번이 모으기와 같은 그림 | 3.3 — 9번은 중간 자세 |
| 10번에서 지팡이가 카메라를 겨눠 점처럼 줄고, 가슴 앞 구슬처럼 읽힘. 보석 높이도 가슴(−57) | "points toward the facing direction" 만 적음 | 3.3·4장 — 약 45° 기울여 몸통이 보이게, 머리 높이 |
| 모으기 구간에서 후드가 열리고 망토 폭·지팡이 길이가 바뀜 | 일관성 요구가 약함 | 3.3 — 기준 행과 같은 옷·후드·길이 |
| 12–16 이 거의 같은 자세 5장 | 마무리 구간 지시 없음 | 3.3 — 11–14 돌아옴, 15–16 자리 잡음, 같은 자세 반복 금지 |
| 모델 1차(2026-12-03, 한 손 옆): 몸통·윗옷이 길고 장화가 커서 다리가 짧아 보임(허리띠 ~43%, 자락 ~73%, 장화 윗단 ~80% — 드러난 바지 ~7%) | 몸 비율 기준 없음 | 3.2·4장·7장 — 지금 주인공 비율 고정 |
| 지팡이를 평범한 나무 + 청록 보석으로 바꿔 지금 주인공 지팡이보다 못함(가는 막대) | 자동 좌표용 색을 청록으로 정함 — 보라도 그림에서 유일해 바꿀 이유가 없었다 | 3.1·4·5·9장 — 지금 주인공 지팡이, 보라 결정 |

1차 결과에서 그대로 쓸 것: 고정 배율 등록, 발 기준선, 보석 자동 좌표(16/16 — 색만 보라로), 단계·`tips` 메타, 도구의 반전·검사 모드.
