# 지팡이 주인공 스프라이트 규격 (2026-12-02)

주인공 외형을 **지팡이를 든 모습 하나로 통일**하고, 모든 마법이 **지팡이 끝에서 나가게** 다시 만든다.
캐스팅 속도를 나중에 능력치로 넣으므로 시전 동작은 마법마다 따로 만들지 않고 **하나의 동작을 단계로 나눠** 만든다.
게임이 단계마다 재생 속도를 바꿔 시전 시간에 맞춘다.

이 문서는 원화 제작과 패킹·메타데이터까지를 다룬다. 게임 쪽 재생 방식과 마법 출발점 연결은 6장에 경계만 적는다.
작업 전에 `tools/HeroSpritePack/README.md` 와 스프라이트 제작 지침(공통 체격·발 기준점·반복 경계 검수)을 읽는다.
값이 현재 코드·데이터와 다르면 현재 계약을 따르고 그 차이를 보고한다.

---

## 1. 바꾸는 범위

| 항목 | 지금 | 새로 |
|---|---|---|
| 외형 | 9벌(천·가죽·판금 × 맨손 n·방패 u·지팡이 t) | **지팡이 1벌** — 9개 외형 ID 를 모두 이 한 벌에 연결(장비 선택 코드는 건드리지 않음) |
| 방향 | 8방향, 5방향 그림 + 3방향 좌우 반전 | 같음 |
| 대기 `idle` | 8프레임, 0.2초 | 같음(새로 그림) |
| 걷기 `walk` | 8프레임, 0.1초 | 같음(새로 그림) |
| 시전 `cast` | 12프레임, 0.05초, 시전 이벤트 8 | **16프레임, 단계 표시**(3장) |
| 채널 `channel` | 없음 | **새 동작 6프레임 반복**(인페르노처럼 누르는 동안) |
| 사망 `die` | 20프레임, 갑옷별 맨손 공유 | 20프레임, 지팡이를 떨어뜨림 |

- 마법 효과(불·번개·빛·입자)는 **그림에 넣지 않는다**. 게임이 그린다.
- 원소별 시전 3종(`cast_fire`·`cast_lightning`·`cast_magic`)은 지금처럼 같은 몸 동작 하나를 공유한다.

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
- 칸마다 몸을 가운데로 다시 놓거나 프레임마다 크기를 맞추지 않는다. 발 기준선과 몸 중심을 유지한다.

## 3. 지팡이와 동작

### 3.1 지팡이 디자인 (모든 방향·프레임 동일)

- 길이 = 몸 높이의 약 **1.15배**. 나무 지팡이, 끝에 작은 다면 보석.
- **보석 색은 그림 다른 곳에 쓰지 않는 선명한 청록**(기준 #19E6D2 근처, 채도·명도 높게). 이 색으로 지팡이 끝 위치를 자동으로 찾는다(5장).
- 보석은 스스로 크게 빛나지 않는다(빛은 게임이 더한다). 테두리 번짐이나 광채를 넣지 않는다.

### 3.2 기본 쥐는 법

- 두 손으로 **가슴 높이**에서 쥐고, 지팡이를 **몸 앞 가운데 선**에 거의 수직으로 세운다.
- 보석이 **머리 위로 보이게** 한다. 뒷모습(북)에서도 후드·망토에 가리지 않는다.
- 가운데에 쥐어야 반전 방향에서 쥔 손이 바뀌어도 어색하지 않다.

### 3.3 동작별 프레임

**대기 `idle` (8)**: 기본 쥐는 법으로 숨쉬기. 보석 위치가 크게 흔들리지 않게 한다. 8 → 1 이 이어진다.

**걷기 `walk` (8)**: 제자리 걸음(이동은 게임이 한다). 좌우 발이 번갈아 딛는다. 지팡이는 기본 쥐는 법으로 들고 걷는다(짚지 않음). 8 → 1 이 이어진다.

**시전 `cast` (16)** — 단계가 핵심이다.

| 프레임 | 단계 | 그림 | 게임 재생 |
|---|---|---|---|
| 1–4 | 들어 올림 `windup` | 지팡이를 머리 위·뒤로 들어 올림 | 시전 시간에 맞춰 늘이고 줄임. 짧으면 앞부분을 건너뜀 |
| 5–8 | 모으기 `charge` | 들어 올린 자세 유지. 몸은 거의 고정, 옷자락·지팡이만 미세하게 움직임 | 시전이 길면 이 구간을 반복 |
| 9–10 | 내지름 `thrust` | 바라보는 방향으로 지팡이를 내지름. **10 = 발사 프레임**: 보석이 바라보는 쪽, 머리 높이를 가리킴 | 10번이 실제 발사 시각에 맞춰짐 |
| 11–16 | 마무리 `recover` | 기본 쥐는 법으로 돌아옴 | 고정 속도. 움직이거나 다음 시전을 하면 끊김 |

- **8 → 5 가 튀지 않게** 한다(모으기 반복 경계). 5와 8의 자세가 거의 같아야 한다.
- 10번 발사 프레임은 모든 방향에서 같은 높이·같은 기세로 맞춘다.

**채널 `channel` (6)**: 10번 발사 자세를 유지한 채 반동으로 지팡이가 살짝 떨리고 옷자락이 날린다. 보석은 계속 바라보는 쪽을 가리킨다. **6 → 1 이 이어진다**.

**사망 `die` (20)**: 쓰러지며 지팡이를 놓친다. 마지막 몇 프레임은 시체 자세 유지(지금 사망과 같은 길이·리듬).

## 4. 생성 프롬프트

- 참조 이미지는 두 가지다. **모델 참조**(승인한 주인공 한 장 — 체격·얼굴·옷·지팡이)와 **동작·칸 참조**(`guides` 가 만든 지금 동작 가이드 시트). 역할을 프롬프트에 적는다.
- 프롬프트·참조·원본·등록 값은 지금처럼 `*-generation.json` 에 남긴다.

공통 틀 (`<...>` 를 바꿔 쓴다):

```
Use image 1 as the MODEL reference (identical body proportions, hood, face, robe, staff) and
image 2 as the LAYOUT reference (cell grid, foot baseline, frame order).
Isometric 3/4 top-down camera (~30° pitch), the character faces <DIRECTION>. Transparent background.
Grid: 4 columns, cells 448×448, feet on the same baseline (y = 368) in every cell, nothing cropped.
Row 1: four identical neutral reference poses — staff upright in front of the body's center line,
held with both hands at chest height, teal crystal visible above the head. Not part of the animation.
Rows 2+: <ACTION>, <N> frames, left to right.
Staff: about 1.15× body height, plain wood, small faceted bright teal crystal at the top,
same length, grip and crystal in every frame; the crystal is never hidden by the body, hood or cape.
<ACTION PHASES>
No magic effects, no glow, no particles, no motion blur, no ground shadow, no text.
```

`<DIRECTION>`: south / south-west / west / north-west / north (오른쪽을 보고 그렸으면 `source_mirrored`).

`<ACTION PHASES>`:

- idle: `8 frames, gentle breathing in the neutral grip; the crystal stays almost still; frame 8 flows into frame 1.`
- walk: `8 frames, walking in place (no travel), left and right feet alternate contact, staff carried in the neutral grip (not used as a walking stick); frame 8 flows into frame 1.`
- cast: `16 frames. Frames 1–4: raise the staff up and back over the head. Frames 5–8: hold the raised staff, a subtle loopable charge pose — body almost still, only robe and staff sway; frame 8 must flow back into frame 5. Frames 9–10: thrust the staff forward; in frame 10 the crystal points toward the facing direction at head height (release). Frames 11–16: recover to the neutral grip.`
- channel: `6 frames, hold the thrust pose of the cast (crystal pointing toward the facing direction at head height), small recoil tremble of the staff and flowing robe; frame 6 flows into frame 1.`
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
   - 등록된 4x 포즈에서 청록 픽셀 덩어리를 찾아 무게중심을 구한다. 반전 방향은 x 를 뒤집는다.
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

## 7. 검수와 완료 조건

다음을 모두 확인하고 결과를 보고한다. 하나라도 못 하면 "완성"으로 표시하지 않는다.

1. `inspect`: 빈 프레임·중복·잘림·흰 테두리 없음. 방향 5 × 동작 5 시트 전부.
2. 체격: `rig-report.json` 의 중립 높이·고정 배율이 방향·동작 사이에 고르다(기준 행 높이 차 8% 이내). 8방향 발 기준선 비교 시트.
3. 반복 경계: 대기 8→1, 걷기 8→1, **시전 8→5**, 채널 6→1 을 인접 프레임처럼 비교해 튀지 않음.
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
- 보석과 같은 청록을 옷·장식에 쓰기.
- 시전을 마법마다 따로 만들기.
