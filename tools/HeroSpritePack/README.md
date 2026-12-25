# 주인공 리마스터 패킹

## 급반전·달리기 출발과 정지·원소별 시전 (2026-12-20)

`dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <작업 폴더> action`

원화와 검수 자료는 `G:/Workspace/art-previews/DiabloDefenceRemastered/hero-action-20261220001637`에 보관한다. 작업 폴더에 투명 원화 `d0.png`부터 `d4.png`까지 둔다. 각 원화는 디딤·화염·냉기·번개 순으로 한 줄에 네 자세씩 있다. `ActionPack`은 방향별 고정 배율과 발 위치로 정렬하고 나머지 세 방향은 좌우 반전한다. 원화를 교체하면 행 경계와 발 기준점을 함께 검수한다.

`pack/heroes`와 `pack/remaster/own/heroes`의 `staff_action.png`와 JSON을 각각 `OwnAssets` 아래 같은 경로에 설치한다. 보석 좌표는 자세별로 기록한다. 시전 중 이동으로 이어지면 회수 초반 두 칸에 해당 원소의 자세를 쓴다.

## 시전 후 이동·피격·착지 (2026-12-19)

`dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <작업 폴더> response`

기존 4배 묶음에 중간 자세를 먼저 적용한다. `ResponsePack`이 시전·보행·대시·대기 포즈에 발 고정, 상체 회전, 옷자락 반동을 적용한다. `pack/heroes`와 `pack/remaster/own/heroes`의 `staff_response.png`와 JSON을 각각 `OwnAssets` 아래 같은 경로에 설치한다. 방향마다 1–8은 시전 후 걷기·달리기, 9는 착지, 10–21은 착지 후 대기·걷기·달리기, 22–37은 화면 아래·왼쪽·위·오른쪽으로 밀리는 반동이다. 좌우 반전 시 피격 방향도 함께 보정한다.

`HeroResponse`가 그림만 선택한다. 기존 시전 발사 자세는 최소 80ms 유지하고, 이동 시계는 연결 자세가 보일 때도 진행한다. 재생 중 새 주문·대시·사망이 발생하면 해당 동작을 우선한다.

## 주인공 중간 자세 패킹 (2026-12-19)

`dotnet run -c Release --project tools/HeroSpritePack -- <원본 프로젝트> <작업 폴더> cadence`

- 입력은 `157564f`의 `OwnAssets/remaster/own/heroes`에 있는 두 묶음의 4배 PNG와 JSON이다. 별도 원본 프로젝트 아래에 이 경로를 유지한다. 이미 확장된 묶음은 중복 처리를 막기 위해 거부한다.
- 대기·걷기·달리기 원화 8장, 채널 6장, 사망 20장의 발 원점을 유지한다. 격자 추적과 장화 위치, 보석과 자루의 축으로 중간 자세를 만든다. 장화 좌표는 이 원화 전용이다. 원화를 교체하면 발 교차와 지팡이가 떨어지는 구간을 다시 검수한다.
- 반복 동작은 마지막과 첫 자세도 연결한다. 사망은 끝에서 멈추며 시전과 대시는 그대로 복사한다. 런타임 보간은 없다.
- 출력은 `pack/heroes`와 `pack/remaster/own/heroes`다. 1·2·4배 메타와 방향별 중복을 검사한다. 두 묶음과 모든 페이지를 함께 설치한다. 페이지 수가 바뀌면 `overlay-own.json`도 갱신한다. `hero.json`은 현재의 프레임 수와 시간을 유지한다. 아래 원화 제작용 bindings로 덮어쓰지 않는다.

## 달리기와 회피 (2026-12-13)

`dotnet run --project tools/HeroSpritePack -c Release -- src/DiabloDefenceRemastered <work> mobility`

- 작업 폴더는 저장소 옆 `art-previews/DiabloDefenceRemastered/hero-mobility-20261213`이다. `prompts.json`과 원화 `d0.png`~`d4.png` 및 `registration.json`을 보관한다.
- 각 시트는 4열로 달리기 8장과 회피 8장을 담는다. 원화 전체 좌표로 발 축과 보석 위치를 지정한다. 한 방향에 한 배율을 쓰고, 반대편 세 방향은 발 축을 기준으로 반전한다.
- `MobilityPack.Matches`는 기존 `staff_unified`의 대기·걷기와 맞춘 시트별 고정 보정값이다. 가로·세로 보정은 발 축에서 그림과 보석 끝 좌표에 함께 적용한다. 옷의 명암과 색은 같은 방향의 대기·보행을 기준으로 맞추며 달리기와 대시가 한 값을 공유한다. 원화와 `registration.json`에는 이 보정값을 미리 곱하지 않는다.
- `HoodCenters`는 각 방향의 재생 순서대로 달리기 8장과 대시 8장의 후드 중심을 기록한다. 좌표는 체격 보정 후 4배율 발 축에서 잰다. 후드 가로 폭은 정면과 앞 대각선 8%, 측면과 뒤 대각선 10%, 뒷면 15% 축소하며 목과 옷깃에서 원래 배율로 돌아온다. 반전 전에 원화 축소와 한 번에 처리해 지팡이 끝과 발 등록은 유지한다.
- 4x·2x·1x 검사를 통과하면 `pack/heroes`와 `pack/remaster/own/heroes`에 `staff_mobility` PNG와 JSON을 쓴다. 게임에 설치할 때는 같은 구조로 `OwnAssets`에 복사한다. 기존 `staff_unified`는 유지한다.

## 지팡이 통합 규격 · 남쪽 시전 우선 검수 (2026-12-03 개정)

새 작업은 [지팡이 주인공 규격](../../docs/hero-staff-sprite-spec.md)을 따른다. 아래의 기존 12프레임 제작 기록과 별도 프로필이다. 현재 결과물은 남쪽 시전 한 시트의 검수용 시안이며 게임에는 설치하지 않았다.

```powershell
dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <work> staff-guides
dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <work> staff-sample
# 나머지 원화 제작과 검수 후에만 실행
dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <work> staff-pack
dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <work> staff-bindings
```

- `staff-guides`: 5방향 × 5동작의 `frames.json`, `production.json`, 칸·골격 가이드를 준비한다. 가이드는 최종 애니메이션 원화가 아니다. 걷기의 발 교대·사망·채널 반복은 실제 원화로 검수해야 한다. 다시 실행하면 작업 계획을 덮어쓰므로 새 폴더에서 시작한다.
- `staff-sample`: `staff-cast-d0.png` 하나만 읽어 `sample/`에 남쪽 시전 16프레임과 1x·4x 아틀라스를 만든다. 원화는 1792×2240, 448×448 칸의 4열×5행이다. 첫 행의 중립 4칸은 재생하지 않는다. 나머지 방향을 복제해 채우지 않는다.
- `staff-pack`: 원화 25시트가 전부 있어야 한다. idle 8·walk 8·cast 16·channel 6·die 20, 반대 3방향은 발 축 반전이다. 원래 12프레임 자원과 새 cast/channel의 개수를 대조하지 않는다. 중립 몸 높이는 지팡이를 제외해 측정하고 모든 중립 기준은 8% 이내여야 한다. 시트마다 같은 고정 배율·발 기준을 모든 프레임에 적용한다.
- `staff-bindings`: 25시트 패킹 결과가 있어야 `pack/Data/sprites/hero.json`을 준비한다. 기존 9개 외형 ID의 그림 경로·동작·칸·원점·프레임 수만 바꾸며 `sprite_sets`와 시전 이벤트·시간은 보존한다. 남쪽 샘플은 연결할 수 없다. 실제 저장소 파일을 덮어쓰지 않는다.

`cast.phases`는 windup 1–4, charge 5–8, release 10, recover 11–16이다. `channel.phases.loop`는 1–6이다. `tips`는 `rects`와 같은 방향·프레임 순서이며 **1x와 4x 메타에서 모두 발 기준 논리 1x 좌표**다. 축소할 때 나누지 않는다. 개정 규격의 **보라 결정(HSV 색상260–290°·채도0.35 이상·알파160 이상)** 연결 성분에서 채도차와 알파로 가중한 중심을 구한다. 누락·다중 성분이면 패킹을 거부한다. 옅은 라벤더 코어보다 진한 결정 가장자리를 검출하므로 의복·후드에는 보라를 쓰지 않는다. 초기 청록 시안은 이전 제작 기록이며 현재 검출 범위가 아니다.

가이드는 오른손 한 손·몸 옆 지팡이, 세운 채 모으기, 9번 중간 자세, 10번 전방45° 발사로 바꿨다. 자루는 고정된3D길이를 평행 투영하며 머리 위 가로 들기를 만들지 않는다. 몸 비율 표식은 눈12%·허리띠40%·앞 자락67%·장화83%다. 골격 가이드는 원화가 아니므로 자세·보행을 실제 그림으로 검수한다.

승인 모델로 기준 행 틀을 만들려면 작업 폴더의 `model-reference.json`에 `{"file":"references/model-south.png","body_top_y":261,"foot":[620,1107]}`처럼 실제 원화의 몸 꼭대기·발 기준을 적고 `staff-guides`를 실행한다. 모델 전체에 고정 배율 하나를 적용해448px칸·발(224,368)·몸256px 틀을 만든다. 이 파일이 없으면 현재 게임 그림은 의복 참조로만 내보내며, 승인되지 않은 현재 그림으로 기준 행 틀을 만들지 않는다. 작업 계획과 수동 표식을 덮어쓰므로 새 작업 폴더에서 시작한다.

수동 좌표는 `tips-report.json`의 해당 항목에 `"manual": true, "tip": [x, y]`로 적고 재실행한다. `candidate_tips`에 각 검출 후보의 논리 좌표를 함께 남긴다. 장식 틀이 결정의 보라 면을 둘로 나누면 후보를 원화와 비교해 실제 보석 중심을 지정한다. 별도의 `tips-overrides.json`에 `{"cast:0:10":[x,y]}`를 적어도 된다(이 값 우선). 반전 방향은 원본 수동 좌표도 x 부호를 뒤집어 적용한다. `neutral_body_top_y`는 중립 후드 꼭대기의 y 네 개를448px칸 기준으로 기록한다(새 가이드 기본112). 무기 꼭대기를 몸 높이로 쓰면 안 된다.

검사 결과는 `rig-report.json`, `tips-report.json`, `inspection/staff-report.json`이다. 투명 원화의 가는 지팡이·작은 보석을 보존하기 위해 기존 매트 제거·작은 성분 삭제를 적용하지 않고 알파 32 이하의 옅은 잡음만 정리한다. 1x·2x·4x 아틀라스의 빈 칸·중복·범위와 흰 테두리를 검사한다. 이 검사는 지팡이 길이·동작의 자연스러움·반복 경계를 승인하지 않는다.

축소 가능한4배수 메타 좌표는 사각형을 아래쪽 배수로 잡고 차이를 투명 패딩으로 보존한다. 프레임 그림 자체를4배수 위치로 반올림하지 않으므로 같은 발 기준에 최대1논리px의 양자화 떨림을 추가하지 않는다. 반전도 패딩된 같은 사각형을 발 축에서 뒤집는다.

승인했던 남쪽 동작 기록은 `../art-previews/DiabloDefenceRemastered/hero-staff-purple-cast-south-20261203/`에 보존한다. 이후 전 방향의 체격이 뭉툭해 보인다는 검토로 몸 기준을 커밋된 맨손 기본 주인공 `sln`으로 바꿨다. 새 작업 폴더는 `../art-previews/DiabloDefenceRemastered/hero-staff-full-purple-20261203/unarmed-revision/`이다. 같은 방향 맨손 동작을 편집 대상으로 사용하고 보라 지팡이만 별도 참조한다. `body-reference.json`은 커밋·원본 해시·추출 위치를, `inspection/body-comparison-5directions.png`는 원본·기각된 시안·수정본을 기록한다. 이전 전체 25시트는 체격 문제로 기각했으며 설치 대상으로 쓰지 않는다. 새 원화의 검수 상태는 작업 폴더 보고서를 따른다. 실게임 검수와 설치는 아직 하지 않았다.

`staff-report.json`의 `packing_complete`는 패킹 성공이고, `complete`는 미완료 상태를 유지한다. 원화 검수·게임 검수가 남아 있다. 현재 게임의 `SpriteMeta`는 새 `phases`·`tips` 필드를 거부하므로 메타를 그대로 설치하면 읽기 오류가 난다. 도구는 기존 필드만 뽑아 아틀라스 구조를 검증하고 새 필드는 결과에 보존한다. 런타임 메타 읽기·단계 재생·채널·발사점 연결·시전 이벤트 10 반영은 규격 6장대로 Claude 작업이다. 기존 `InstallPack.ps1`로 이 샘플을 설치하지 않는다.

첫 남쪽 시안의 원본·프롬프트·고정 등록 값·20fps 미리보기·검수는 `../art-previews/DiabloDefenceRemastered/hero-staff-unified-spec-south-20261202/` 작업 폴더에 보존했다. 남은 원화 문제를 고치기 전에는 전체 25시트 제작으로 확대하지 않는다.

장비 외형은 천(ln·lu·lt), 가죽(mn·mu·mt), 판금(hn·hu·ht)의 아홉 벌이다. 끝 글자는 맨손 n·방패 u·지팡이 t다. 원본 가져오기 자원과 그림 묶음 ID·장비 선택 키·수치·재생 시간·시전 판정은 유지한다.

현재 데이터의 걷기는 2026-11-28 사용자 보행 검수에 따라 프레임당 100ms, 기준 속도에서 8프레임 한 주기 0.8초다. 시전 등의 기본 시간 50ms와 분리해 `clips.walk.frame_time`에 명시한다. 패커는 원작의 50ms로 되돌리지 않고 현행 데이터의 동작 시간을 보존한다.

대기 8·걷기 8·시전 12·사망 20프레임, 8방향이다. 현재 정리한 원본 팩에서 시전 세 속성의 몸 동작이 같은 것을 먼저 확인한다. 새 팩도 시전 몸 동작 12프레임을 화염·번개·마법이 공유하고, 실제 마법 효과는 게임이 그린다. 죽기는 원본과 같이 갑옷별 맨손 벌을 공유한다. 네 키 프레임을 반복하거나 중간 포즈를 보간으로 만들지 않는다.

직접 그리는 것은 5방향, 반대쪽 3방향은 좌우 반전한다. 전체는 동작·방향별 시트 150장, 그린 포즈 1,560개, 실제 고유 몸 프레임 2,496개다. 아홉 외형의 여섯 클립에서 참조하는 프레임 수는 5,184개다.

## 사용

```powershell
dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <work> guides
dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <work> inspect
dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <work> full
dotnet run -c Release --project tools/HeroSpritePack -- src/DiabloDefenceRemastered <work> bindings
```

마지막에 `ln` 또는 `ln,lu,lt`처럼 외형 목록을 더하면 그 범위만 준비한다. 갑옷별 사망은 맨손 벌을 공유한다. 장비 외형만 교체하는 `lt,mt,ht` 같은 부분 팩은 소스 프로젝트에 이미 설치된 같은 갑옷의 사망 메타데이터(160×192·8방향·20프레임)를 검증해 유지한다. 공유 사망이 없거나 계약이 다르면 거부한다. 부분 팩은 시험용 실행본에서 먼저 확인한다.

`guides`는 현재 4x 원본 팩(없으면 1x 원본)에서 동작 가이드·원래 발 위치·외형 확인 시트를 만든다. 생성 이미지는 `frames.json`의 이름으로 작업 폴더에 둔다. 실제 모델·동작 그림은 내장 imagegen으로 생성한다. 프롬프트와 참조 이미지는 각 `*-generation.json`에 보존한다.

`inspect`는 빈 프레임·완전히 같은 중복·경계 잘림·흰 테두리를 검사하고 `inspection/`에 확인 시트를 만든다. 불균일한 행은 실제 투명 여백에서만 경계를 찾으며 그림을 가로질러 자르지 않는다. 방향·장비·얼굴·자연스러운 동작은 확인 시트와 게임 실행으로 별도 검수한다.

`full`은 `pack/OwnAssets/heroes/`에 1x 폴백, `pack/OwnAssets/remaster/own/heroes/`에 4x 아틀라스와 메타를 둔다. 논리 칸은 160×192, 발 기준점은 (80,136)이다. 원본 첫 포즈의 몸 크기를 등록하고, 프레임마다 원래 몸의 아래쪽 위치에 맞춰 생성 시트의 행 간격 오차로 발·시체가 튀지 않게 한다. 가로 이동과 포즈 자체는 생성 그림을 유지한다. 실제 4x·2x 패킹에서도 방향별 고유 프레임 수를 검사한다.

`pack/Data/sprites/hero.json`은 기존 ID를 유지하고 그림 경로·동작 이름·칸·origin만 바꾼 정의다. `sprite_sets`는 수정 전과 같아야 한다. 새 그림은 `own/heroes/`를 읽고, 시전 속성 세 가지는 각 외형 메타의 `cast`를 가리킨다. 직업 정의·장비 선택 코드·능력치·소리 연결은 그대로 둔다.

## 설치·게임 확인

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/HeroSpritePack/InstallPack.ps1 -Work <work> -Target <game> -Game
powershell -NoProfile -ExecutionPolicy Bypass -File tools/HeroSpritePack/InstallPack.ps1 -Work <work> -Target src/DiabloDefenceRemastered
```

검수한 외형의 전체 시트·전체 프레임과 연결 검증을 모두 통과해야 설치한다. 기존 보스·몬스터·아이템 오버레이는 보존하고 이 팩의 경로만 병합한다. 수정 전 파일과 SHA-256 설치 기록은 대상별로 보존한다. 설치 직전 `bindings`로 현재 프로젝트의 정의를 다시 준비하면 다른 변경을 보존할 수 있다.

게임의 `--preview hero`는 첫 쪽에 여섯 벌, 다음 쪽에 세 벌을 표시한다. 각 쪽은 4초, 대기·걷기·시전·사망이 각각 두 쪽씩 이어져 전체 32초에 반복한다. 모든 방향과 발 기준선을 함께 확인할 수 있다. 개발 옵션이므로 `--save-dir`를 따로 주지 않으면 개인 저장은 보호된다.

## 고정 체격 제작 모드

새 원화 제작에는 작업 폴더의 `production.json`에 `{"reference_row":true,"body_height":64}`를 두고 `guides`를 실행한다. 각 시트의 첫 행은 같은 방향·장비의 중립 자세 네 개이며, 실제 동작은 두 번째 행부터 시작한다. 이 기준 행은 애니메이션 프레임 수에 포함하지 않는다.

패커는 중립 자세의 몸 높이 중앙값을 공통 논리 체격으로 등록하고 시트 전체에 같은 배율을 적용한다. 무기·팔 들기·사망의 접힘으로 프레임을 개별 확대하지 않는다. 장비가 머리보다 높게 뻗지 않는 중립 참조 자세를 사용한다. 원래 가져오기 자원의 방향별 첫 프레임 높이는 새 체격 배율로 사용하지 않는다. 같은 중립 기준의 발 높이와 칸 중앙을 모든 동작 포즈에 적용하며, 투명 행 여백 때문에 칸 높이가 달라도 발 기준을 다시 늘리지 않는다.

`row_cuts`로 투명 여백의 경계를 옮겨도 원래 균등 격자에서의 포즈 좌표는 유지한다. 경계 이동량을 몸 위치 변화로 해석하지 않는다. 자동 탐색이 한 행을 두 번 나누면 실제 투명 띠를 확인해 경계를 지정하고 다시 검사한다.

반대 3방향은 보정된 같은 포즈를 발 축에서 픽셀 그대로 반전한다. `rig-report.json`에 시트별 중립 높이·고정 배율·발 기준을 기록한다. 기준 행끼리 체격이 크게 다르거나 잘리면 거부한다. 생성 원화 자체의 발 교대·방향·체격·반복 경계는 별도로 검수하며, 이 모드가 원화의 형태 변형을 자동 복구하는 것은 아니다. `production.json`이 없는 기존 작업은 이전 등록 방식을 유지한다.

## 이전 팩 배율 후처리 기록

이전 주인공 팩에는 `tools/UnitScalePack`의 머리 특징·방향별 배율 보정을 추가 적용했다. 해당 보정표는 이전 원화의 해시에 묶인 기록이다. 고정 체격 모드로 새로 만든 원화에 이전 프레임별 배율을 다시 적용하지 않는다. 새 원화에 보정이 필요하면 현재 원화의 등록·주기·체격을 먼저 검토한다.

## 지팡이 외형 교체 (2026-11-29)

`lt,mt,ht`의 대기·걷기·시전을 승인된 다크 판타지 주인공과 같은 체격으로 제작했다. 천·가죽·판금은 같은 후드·얼굴·지팡이 디자인을 공유한다. 지팡이를 허리 높이에서 한 손으로 세워 잡고 반대 손으로 시전하며, 원화에 큰 마법 효과를 넣지 않는다. 각 외형은 대기 8·걷기 8·시전 12프레임, 8방향 224프레임이다. 전체는 원화 45시트·420포즈, 런타임 672프레임이다. 기존 사망은 갑옷별 맨손 벌을 공유하며 맨손·방패 외형은 바꾸지 않는다.

새 시트는 공통 중립 체격 64논리 px·발 원점 (80,136)을 쓰며, 시트마다 하나의 고정 배율을 사용한다. 대기 0.2초·걷기 0.1초·시전 0.05초와 시전 이벤트 8은 유지한다. `frames.json` 항목의 `source_mirrored:true`는 원화를 **포즈 칸마다** 먼저 좌우 반전해 등록한다. 오른쪽을 향해 제작한 d1~3을 게임의 남서·서·북서 순서로 정규화할 때 사용한다. 시트 전체나 프레임 순서를 뒤집지 않으며, 반대 런타임 방향은 정규화된 원화를 발 축으로 반전한다. 뒤쪽 장비 위치를 맞추는 경우에도 같은 명시적 옵션을 쓴다. `rig-report.json`에 원화 반전 여부도 남긴다.

`--preview hero-staff`는 실제 장비 선택 경로로 10초마다 천·가죽·판금, 4.4초마다 방향을 바꾸어 대기·걷기·시전을 보여 준다. 맵 시작점 위의 열린 바닥에서 76px를 왕복하며 방향을 바꾸어도 걸음 위상은 이어 간다. `--preview hero`로 전체 외형의 8방향과 실제 프레임 재생을 함께 확인한다. 두 미리보기는 개인 저장과 분리된 실행 폴더에서 검수한다.
