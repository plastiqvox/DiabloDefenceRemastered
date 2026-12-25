# 일반 몬스터 전체 프레임 재작화

도끼 해골, 좀비, 활 해골, 검·방패 해골의 초기 애니메이션을 묶는다. 불타는 해골은 이후 전용 원화로 분리했다. 현재 납골당의 그림 제작과 설치 절차는 [UnitScalePack](../UnitScalePack/README.md)을 따른다.

입력은 `frames.json`과 동작·방향별 생성 시트 95개다. 각 항목은 `id`, `source`, `action`, `direction`(0..4), `frames`, `columns`(4), `rows`, `file`, 선택적 `row_cuts`를 가진다. 원본 수만큼 1,290개 프레임을 새로 그리고 세 방향을 반전해 런타임 2,064프레임을 만든다. 네 포즈 반복이나 절차적 중간 프레임은 사용하지 않는다.

```powershell
dotnet run -c Release --project tools/MonsterSpritePack -- src/DiabloDefenceRemastered <work> guides
dotnet run -c Release --project tools/MonsterSpritePack -- src/DiabloDefenceRemastered <work> inspect
dotnet run -c Release --project tools/MonsterSpritePack -- src/DiabloDefenceRemastered <work> full
# 한 몸체만 시험용으로 패킹한다. 부분 팩은 설치할 수 없다.
dotnet run -c Release --project tools/MonsterSpritePack -- src/DiabloDefenceRemastered <work> full axe
```

`guides`는 기존 가져오기 자원에서 그림자를 제외한 동작 가이드와 발 위치 등록 기준을 만든다. 생성은 내장 imagegen을 사용한다. 모델 턴어라운드가 외형 기준, 원본 프레임 가이드가 동작·방향 기준이다. 실제 프롬프트와 생성 원본 경로는 각 `*-generation.json`에 보관한다.

`inspect`는 생성된 시트의 빈 프레임·중복·경계 잘림·흰 배경 후보를 검사하고 `inspection/`에 확인용 시트를 쓴다. 행 간격이 균일하지 않으면 알파가 완전히 0인 실제 가로 여백에서만 경계를 고른다. 겹친 그림이나 잘린 팔다리를 여백으로 숨기지 않는다. 동작·무기·체형은 확인 시트와 게임 재생에서도 검수해야 한다.

서 있는 기준 포즈의 크기와 위치를 원본에 맞춘 뒤 프레임 안 움직임을 보존한다. 일어나는 특수 동작은 마지막 선 자세를 대기 크기·발 위치에 맞추며, 주저앉는 좀비 특수는 첫 선 자세를 기준 삼는다. 대기·걷기·공격·죽기의 프레임 수와 재생 속도·이벤트 시점은 원래 묶음을 복사한다. 4x 좌표는 모두 4의 배수이며 2x·1x 메타도 검증한다. 실제 패킹된 그림도 4x·2x에서 방향별 고유 프레임 수를 확인한다.

결과는 `<work>/pack/`에만 쓴다. `OwnAssets/monsters/`는 1x 폴백, `OwnAssets/remaster/own/monsters/`는 4x RGBA다. `Data/sprites/monster_remaster.json`은 전용 정의이고, `Data/enemies/cathedral.json`과 `Data/audio/bindings.json`은 일반 적 연결·소리 별칭을 준비한 파일이다. 기존 여섯 적의 그림·색조 외 속성과 원본 묶음의 전투 수치·타이밍이 같아야 준비에 성공한다.

`InstallPack.ps1`은 네 몸체 전체와 95개 시트의 검사 통과를 요구한다. 기존 직접 제작 목록은 보존하며 이 팩의 경로만 병합한다. 원본 가져오기 파일과 기존 보스 팩은 덮지 않는다. 시험 실행본에서 검증한 뒤 프로젝트에 설치한다. 설치 직전 현재 프로젝트의 다른 변경을 보존해 연결 파일을 다시 준비하려면 `bindings` 명령을 사용한다.

게임 미리보기는 `--preview monsters`다. 일반 적 여섯 종을 한 쪽에 배치하고 걷기·공격·죽기·대기·특수를 4초씩 재생한다. 기본 프레임·발 위치·방향·실제 애니메이션을 검수하기 위한 개발 화면이다.

| 몸체 | 대기 | 걷기 | 공격 | 특수 | 죽기 | 8방향 합계 |
|---|---:|---:|---:|---:|---:|---:|
| 도끼 해골 | 12 | 8 | 13 | — | 17 | 400 |
| 해골 궁수 | 9 | 8 | 16 | 16 | 16 | 520 |
| 좀비 | 11 | 24 | 12 | 16 | 16 | 632 |
| 검·방패 대장 | 13 | 8 | 12 | 16 | 15 | 512 |

출력의 논리 칸은 160×192, 발 기준점은 (80,136)이다. 등록용 160×160 칸의 발 위치는 유지하고 아래에 투명 여백 32px를 더한다. 일어나는 특수 동작에서 손·활이 잠시 발보다 아래로 내려가는 그림을 줄이거나 자르지 않기 위해서다. 4x 출력은 640×768 칸이고 색상은 RGBA다.

전체 패킹 후 `binding-verification.json`에서 여섯 적의 전투 수치와 원본 클립의 속도·공격 이벤트 유지 여부를 검증한다. `InstallPack.ps1 -Work <work> -Target <project>`는 프로젝트에, `-Game`을 더하면 실행 출력에 설치한다. `bindings` 명령은 설치 직전에 다시 실행하여 현재 파일의 다른 변경을 보존한다. 이미 실행 중인 게임은 재시작해야 그림과 데이터 변경이 반영된다.

## 프레임 배율 후처리 (2026-11-27)

현재 설치 그림에는 `tools/UnitScalePack`의 머리 특징·방향별 배율 보정을 추가 적용했다. 이 기본 패커를 다시 실행하면 보정 전 그림이 나오므로 설치 전에 해당 도구의 README에 따라 다시 측정·검토·후처리한다. 프레임 수와 재생 시간은 유지한다.

## 부패 기생체

전용 원화는 `G:/Workspace/art-previews/DiabloDefenceRemastered/larva-1221b/paint`의 `d0.png`부터 `d4.png`까지다. 한 장은 256px 칸 4열 6행이며 이동 8장, 대기 4장, 공격 8장, 사망 4장 순서다. 좌우 반전으로 나머지 세 방향을 만든다. 공격은 준비와 복귀 자세를 연결해 12프레임으로 재생하며 8번째 프레임에 물어뜯는다.

```powershell
dotnet run -c Release --project tools/MonsterSpritePack -- src/DiabloDefenceRemastered G:/Workspace/art-previews/DiabloDefenceRemastered/larva-1221b/paint larva
```

`paint/pack/OwnAssets`에 생성된 1배와 4배의 `rot_larva.png`, `rot_larva.json` 네 파일만 게임 프로젝트의 같은 상대 경로에 복사한다. 기생체는 별도 발 기준점을 쓰므로 일반 몬스터용 배율 후처리와 일괄 설치에서 제외한다.
