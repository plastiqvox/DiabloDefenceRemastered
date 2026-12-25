# 보스 전체 프레임 재작화 팩

로트피스트·블랙애시·해골왕의 새 그림을 원본 동작별 프레임 수에 맞춰 묶는다. 4포즈 반복 배치와 절차적 대기 동작은 제거했다. 일반 몬스터의 그림이나 게임 규칙은 수정하지 않는다.

입력은 `frames.json`과 75개 시트다. 각 항목은 `id`, `action`, `direction`(0..4), `frames`, `columns`(4), `rows`, `file`을 가진다. 실제 프레임 수는 `Assets/d1/monsters/`의 원본 메타와 같아야 한다. 마지막 행의 남는 칸만 비운다. 1,020개 새 그림과 3방향 좌우 반전을 합쳐 기존 1,632프레임을 채운다. 대기도 별도 그림을 쓴다.

```powershell
dotnet run -c Release --project tools/BossSpritePack -- src/DiabloDefenceRemastered <작업 폴더> inspect
dotnet run -c Release --project tools/BossSpritePack -- src/DiabloDefenceRemastered <작업 폴더> full
# 한 보스만 시험용으로 묶기. 이 부분 출력은 게임에 설치하지 않는다.
dotnet run -c Release --project tools/BossSpritePack -- src/DiabloDefenceRemastered <작업 폴더> full rotfeast
```

`inspect`는 생성된 시트만 검사하며, 빈 프레임·중복 그림·칸 가장자리 잘림·흰 테두리 후보를 기록한다. 정리한 시트는 `inspection/`, 결과는 `inspection/report.json`에 쓴다. 포즈와 동작의 의미는 접촉 시트와 재생 화면에서 별도로 확인해야 한다.

패킹 결과는 바로 게임 자원을 덮지 않고 `<작업 폴더>/pack/`에 쓴다. `OwnAssets/bosses/`는 1배 폴백, `OwnAssets/remaster/own/bosses/`는 4배 RGBA, `OwnAssets/remaster/overlay-own.json`은 전용 목록, `Data/sprites/boss_remaster.json`은 기존 타이밍·이벤트를 이어받은 그림 정의다. 메타 범위와 1배·2배 변환을 확인하고, 실제 아틀라스에서도 방향마다 서로 다른 그림 수가 원본 프레임 수와 같은지 4배·FHD 2배에서 검사한다. 칸마다 키운 뒤 가장자리를 정리한다: 생성 배경이 남긴 반투명 흰 안개(로트피스트 걷기에서 어두운 바닥에 희게 번졌다)를 반투명 픽셀 색은 안쪽 몸 색으로 바꾸고, 알파 96 아래는 지우고 나머지를 다시 늘린다(`Defringe`).

등록 기준은 `registration/<id>.json`이다. 없으면 현재 `OwnAssets/remaster/own/bosses/` 메타를 사용한다. 승인된 첫 포즈의 크기와 자리를 맞춘 뒤 시트 안에서 그려진 움직임을 유지한다. 활이나 검 때문에 그림 폭이 늘어도 매 프레임 몸을 다시 가운데로 옮기지 않는다. 모든 좌표는 4의 배수로 맞춘다.

생성 시트의 실제 행 간격이 균일하지 않으면 항목의 `row_cuts`에 투명 여백의 경계를 적는다. 경계가 불투명 픽셀을 가로지르면 거부한다. 추출 구간이 달라져도 원래 칸 안 이동량은 유지한다. 그림 자체가 잘린 경우를 여백으로 숨기는 기능은 아니다.

전체 3종 출력과 검수가 끝난 팩만 `OwnAssets/`와 `Data/sprites/boss_remaster.json`에 복사한다. 가져온 `remaster/overlay.json`은 수정하지 않는다. 실행 중인 게임에는 새 실행이 필요하다.

`InstallPack.ps1 -Work <작업 폴더> -Target <게임 출력 폴더> -Game`으로 시험판에 먼저 넣는다. 검증 후 `-Target src/DiabloDefenceRemastered`로 실행하면 저장소에 적용한다. 세 보스 전체 팩만 허용하고, 기존 파일은 작업 폴더에 백업하며, 다른 직접 제작 자원의 목록과 정의는 보존한다. 복사 후 SHA256을 대조한다.

`make-review.ps1 -Work <작업 폴더>`는 4포즈 팩과 새 팩을 같은 타이밍으로 비교하는 `review.html`을 만든다. 원본 시트, 실제 생성 프롬프트(`*-generation.json`), 검사 기록은 저장소 밖 작업 폴더에 둔다. 생성은 내장 imagegen을 사용한다.

## 프레임 배율 후처리 (2026-11-27)

현재 설치 그림에는 `tools/UnitScalePack`의 머리 특징·방향별 배율 보정을 추가 적용했다. 이 기본 패커를 다시 실행하면 보정 전 그림이 나오므로 설치 전에 해당 도구의 README에 따라 다시 측정·검토·후처리한다. 프레임 수와 재생 시간은 유지한다.
