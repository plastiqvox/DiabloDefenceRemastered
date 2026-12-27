# 고딕 스킬 아이콘

## 주문과 회피 (2026-12-20)

주문 40종과 Space 회피 1종을 새로 그렸다. 패시브 14종은 유지한다. 전투 HUD, 주문 선택, 마법 트리와 전투 기록은 같은 주문 정의의 아이콘을 사용한다. 육성에서 제외한 주문도 그림을 갖지만 등장 조건은 바뀌지 않는다.

- 파이어 볼의 용암 껍질과 메테오의 낙하·균열, 아이스 볼트의 두 발과 아이스 블라스트의 튀는 얼음덩이, 차지드 볼트의 지면 방전을 실제 동작에 맞춰 구분했다.
- `skill_icon_dodge`는 `UI/Hud.cs`의 Space 전용이다. 몸을 낮춘 갈색 망토가 회피, 푸른 전류로 이어진 두 형상이 전기 주문 `skill_icon_teleport`다. `skill_icon_blink_mastery`는 패시브에만 쓴다.
- 55종 모두 기존 56px·224px 경로와 논리 원점을 사용한다. 슬롯 장식과 단축키는 게임에서 그린다. `manifest.json`의 `sheet_prompts`가 시트별 생성 프롬프트다. 새 항목의 `source_sha256`은 시트 파일 기준이며 `crop`은 픽셀 단위의 왼쪽·위·너비·높이다.
- 원화 시트와 프롬프트, 분할 스크립트, 축소판과 실제 HUD 캡처는 `G:/Workspace/art-previews/DiabloDefenceRemastered/spell-icons-20261220-005117/`에 보관한다.

### 볼 라이트닝 (2026-12-24)

`ball_lightning`은 이미지 생성 없이 코드로 그렸다. 노바 아이콘의 먹빛 모서리만 남기고 가운데에 엉킨 전류 뭉치와 사방으로 뻗는 전류를 896px로 그린 뒤 224px·56px로 줄였다. 그리는 스크립트는 `G:/Workspace/art-previews/DiabloDefenceRemastered/ball-lightning-icon-1224/icon_ball.mjs`에 보관한다. `manifest.json`에는 원화 시트와 `crop` 대신 `source_script`를 적는다.

### 라이트닝 센트리 (2026-12-24)

`lightning_sentry`도 같은 방법으로 그렸다. 삼각형으로 선 구체 셋과 거기서 나란히 뻗는 전류 세 줄이다. 스크립트는 `G:/Workspace/art-previews/DiabloDefenceRemastered/lightning-sentry-icon-1224/icon_sentry.mjs`에 보관한다.

### 방패 두 개 (2026-12-24)

`frost_shield`와 `lightning_shield`도 이미지 생성 없이 코드로 그렸다. 하나는 금이 간 얼음판 방패, 하나는 전류로 테를 두른 방패와 거기서 되돌아 나가는 번개다. 스크립트는 `G:/Workspace/art-previews/DiabloDefenceRemastered/shield-icon-1224/icon_shields.mjs`에 보관한다. 같은 폴더의 `nova.rgb`(노바 아이콘을 896px로 키운 것)를 바탕으로 읽는다.

### 프리징 스트라이크 두 개 (2026-12-27)

`freezing_strike`(지팡이에서 자라는 얼음 경대검)와 `freezing_strike_swing`(검을 든 동안 칸에 보이는 휘두르기)은 사용자 요청으로 Codex에 맡겨 GPT 이미지 생성으로 그렸다. 기존 아이콘 묶음과 게임 화면을 참고로 주고 같은 화풍과 냉기 색을 지키게 했다. 1254px 원본, 요청문, 참고 그림은 `G:/Workspace/art-previews/DiabloDefenceRemastered/freezing-strike-1227/icon/gpt-slim/`에 보관한다. 처음 그림은 폭이 넓은 대검에 가로로 벤 궤적이었다. 게임 속 검이 경대검으로 좁아지고 베는 방향이 사선으로 바뀌어(기획 80절) 같은 날 다시 그렸다. 처음 그림은 옆의 `gpt/`에 남아 있다.

## 이전 제작 기록 (2026-12-06)

주문39종, 패시브14종, HUD 순간이동1종을 자체 제작 아이콘으로 교체했다. `offered:false`인 주문도 포함한다. 아이콘을 그리지 않는 직업 특성·아이템·보상 아이콘은 범위에 포함하지 않는다.

### 당시 그림 기준

- 어두운 고딕 HUD의 먹빛 돌 바탕, 얇은 낡은 철 테두리, 닳은 백랍 모서리와 작은 황동 장식을 공유한다. 체력·마나 구슬의 재질을 기준으로 삼았다.
- 중앙의 큰 실루엣과 작은 발광 핵으로 읽는다. 불은 적황색, 냉기는 청록·빙청색, 번개는 청백색, 바람은 잿빛 은녹색이다. 뼈·저주·독·비전은 각 재질과 색을 따로 쓴다.
- 볼트는 가늘고, 파이어볼은 둥글며, 메테오는 검은 바위와 낙하 꼬리를 남긴다. 번개는 단일 꺾인 줄기·연쇄 연결·지면의 세 줄기·원형 노바를 구분한다. 바람은 작은 회오리 셋·큰 깔때기·위에서 본 폭풍·안쪽으로 당기는 구덩이를 구분한다.
- 원소 숙련은 결정과 철제 받침, 연계 패시브는 터짐·조각·연결·교차를 보여 준다. 순간이동 숙련은 신발·공간 틈, 실제 순간이동은 전신 방전으로 구분한다.
- 블리자드 원작 아이콘을 참조하거나 편집하지 않았다. 원화는 내장 imagegen으로 아이콘마다 별도 생성했다. 블러드 스타는 축소 가독성을 위해 붉은 중심과 윤곽을 한 번 더 편집했다.

### 당시 파일과 연결

- `src/DiabloDefenceRemastered/OwnAssets/icons/skills/<id>.png`: 56×56 RGBA 폴백.
- `src/DiabloDefenceRemastered/OwnAssets/remaster/own/icons/skills/<id>.png`: 224×224 RGBA, 4x.
- `Data/sprites/skill_icons.json`: `skill_icon_<id>`, 논리 칸56×56·원점(28,28), 색 키 없음.
- `OwnAssets/remaster/overlay-own.json`: 위54개 그림만 추가. 기존 오버레이는 보존한다.
- `Data/weapons/*.json`·`Data/passives.json`: 아이콘 참조만 교체하고 임시 tint를 제거했다. 수치·해금·레벨·판정은 보존했다.
- `UI/Hud.cs`: 순간이동 칸도 `skill_icon_teleport`를 읽는다. 순간이동 숙련은 별도 `skill_icon_blink_mastery`다.
- `OwnAssets/icons/skills/manifest.json`·`prompts.json`: 전체 목록·크기·해시·프롬프트·생성 출처. 원화 마스터와 검수 시트는 저장소 밖 `G:/Workspace/art-previews/DiabloDefenceRemastered/skill-icons-20261206/`에 보존한다.

게임 빌드는 위 OwnAssets를 실행 폴더에 복사한다. 이미 실행 중인 게임은 새 빌드 뒤 다시 시작해야 한다. 이 문서보다 과거인 GDD·가져오기 표의 원작 아이콘 설명은 교체 전 기록이다. 원작 가져오기 파일이나 표 자체를 이 작업에서 삭제하지는 않았다.

### 당시 검수

54종의 56px·224px 파일 수·크기·불투명 알파·고유 해시를 검사하고 56px·HUD28px 축소 시트로 실루엣을 대조한다. 원문 JSON과 아이콘 필드를 제외한 값을 비교해 플레이 수치를 보존했는지 확인한다. 빌드·엄격 데이터 로드·순간이동 시험, 실제 HUD 캡처 결과는 작업 폴더 검수 기록에 남긴다.

2026-12-06 확인 결과: PNG108장·그림 정의54개 누락0, 임시 tint0, 기존 오버레이65개 보존, 원문40파일의 플레이 값 보존. `RealDataLoadTests`·`HeroBlinkTests`23개와 Release 빌드가 통과했다. 별도 실행본의 `--preview ui`로 1920×1080·3840×2160에서 HUD·툴팁·일시정지 화면을 캡처했고 두 실행 모두 종료 코드0이었다. 54종 전체는 축소 비교 시트로 확인했고 모든 스킬을 전투 중 하나씩 실행한 검수는 아니다.
