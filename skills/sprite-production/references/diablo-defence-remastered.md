# DiabloDefenceRemastered 캐릭터 계약

아래 경로는 게임 저장소 루트 기준이다. 실제 작업 전 현재 코드·데이터와 비교하고, 달라졌다면 현행 계약을 우선한다.

## 캐릭터별 방식 (2027-01-02 기준)

| 캐릭터 | 화면에 나오는 것 | 그리는 코드 | 동작·모형 도구 | 원본(`art-previews/DiabloDefenceRemastered/`) |
| --- | --- | --- | --- | --- |
| 주인공 | 실시간 3D, 8방향, 장마다 끊기. 망토만 계속 움직임 | `LiveHero.cs`, `HeroMesh.cs`, `CapeCloth.cs`, `Hero.fx` | `tools/HeroModel` | `hero-crow-1226` |
| 문지기 기사 | 실시간 3D, 끊지 않음. 사실적인 쇠와 돌 | `GateKnightArt.cs`, `GateKnightMesh.cs` | `tools/GateKnight` | `gate-knight-1227` |
| 모르덴 | 실시간 3D, 8방향, 1/15초마다 한 자세. 온몸의 살이 계속 출렁임 | `MordenFleshArt.cs`, `FleshMesh.cs`, `FleshJelly.cs`, `Flesh.fx` | 원본 폴더의 `mesh3d` | `morden-moves-1225` |
| 이셀라 | 실시간 3D, 8방향, 몸은 1/15초마다 한 자세. 고개·턱·가면·망토·치마·머리카락·사슬은 물리로 이어서 움직임 | `IsellaFleshArt.cs`, `IsellaRig.cs`, `IsellaRags.cs`, `IsellaWeave.cs`, `IsellaBones.fx` | 원본 폴더의 `model` (`README.md`에 굽는 순서) | `isella-3d-1231`(2026-12-31부터의 새 몸), 옛 몸은 `isella-moves-1225` |
| 아르켄 | 실시간 3D, 1/20초마다 한 자세. 페이즈마다 몸이 다르고(셋), 땅에서 솟는 촉수와 닫히는 문도 3D | `ArkenKingArt.cs`, `ArkenRig.cs`, `ArkenSprouts.cs`, `ArkenBody.fx`. 시각과 범위는 Core의 `ArkenBody.cs`·`ArkenMoves.cs` | 원본 폴더의 `model`·`room` | `arken-3d-1228` |
| 무덤지기 | 실시간 3D, 8방향, 1/15초마다 한 자세. 앞치마·머리카락·등불·쇠고리는 물리로 이어서 움직임 | `GraveFleshArt.cs`, `GraveRags.cs`, `GraveBones.fx` | 원본 폴더의 `model`(`README.md`에 굽는 순서) | `gravedigger-3d-1231` |
| 해골 대장 | 실시간 3D, 8방향, 1/15초마다 한 자세. 외투·머리카락·사슬은 물리로 이어서 움직임 | `CaptainFleshArt.cs`, `CaptainRags.cs`, `CaptainWake.cs`, `CaptainBones.fx` | 원본 폴더의 `model`·`paint`(`README.md`에 굽는 순서) | `captain-3d-0101` |
| 구울 | 실시간 3D, 8방향, 1/15초마다 한 자세. 여럿을 판 하나에 모아 그림 | `GhoulFleshArt.cs`, `GhoulRags.cs`, `GhoulBones.fx` | 원본 폴더의 `model`(`README.md`에 굽는 순서) | `ghoul-3d-0101` |
| 모르덴의 새끼와 알 | 실시간 3D | `LarvaArt.cs` | `tools/Larva3D` | |
| 순례자 셋 | 3D 모형에 원화 붓질을 입혀 구운 2D 시트, 8방향 | `PilgrimBody.cs` | `tools/PilgrimSprites` | `pilgrims-1227` |
| 해골·방패 해골·좀비·해골 궁수 등 나머지 | 2D 시트. 기본 해골과 좀비는 3D 시안을 견준 뒤 2D로 확정 | `CryptSheet`, `CryptCombatArt.cs` | `tools/UnitScalePack` | 동작마다 다름. 도구 설명서 참고 |

- 3D 캐릭터는 [실시간 3D 몸 만들기](realtime-3d.md)를 따른다. 그리는 방식과 자료 구조는 `docs/architecture.md`의 "모르덴의 몸", "이셀라의 몸", "주인공은 실시간 3D다", "문지기 기사" 문단에 있다.
- 다시 굽는 순서는 도구 폴더나 `mesh3d`의 `README.md`를 따른다. 동작의 장 수나 시각을 바꾸면 자세 파일(`.flesh`, `.mesh`), 자리표(`*BodyTable.cs`, `GateKnightMoves.cs`), 배 지도를 함께 다시 만든다.
- 어긋남은 `HeroMeshTests`, `HeroBlendTests`, `HeroBladeTests`, `CapeClothTests`, `FleshMeshTests`, `FleshJellyTests`, `MordenBodyTests`, `IsellaRigTests`, `IsellaBodyTests`, `GateKnightTests`, `ArkenKingTests`, `GraveBodyTests`, `CaptainBodyTests`, `GhoulBodyTests`가 잡는다.
- 메시나 셰이더를 못 읽으면 2D 그림으로 대신 그리고 로그에 `HERO`, `KNIGHT`, `FLESH`(모르덴), `ISELLA`, `GRAVE`, `CAPTAIN`, `GHOUL`, `LARVA`와 함께 `mesh=off`를 남긴다. 아르켄은 `ARKEN rig=off`다. 3D를 확인할 때는 이 줄이 없는지 먼저 본다.
- 확정한 공격 규칙은 원본 폴더에 있다. 아르켄 `arken-3d-1228/pattern-draft.md`, 무덤지기 `gravedigger-3d-1231/pattern-draft.md`, 해골 대장 `captain-3d-0101/rules`. 게임의 현재 값과 다르면 게임 데이터를 따른다.
- 캐릭터의 방식이 바뀌면 이 표를 함께 고친다.

## 2D 시트 도구

- 주인공의 옛 2D 시트: `tools/HeroSpritePack/`. 화면의 주인공은 3D이고, 이 시트는 메시를 읽지 못하거나 메시에 없는 동작일 때만 나온다. 사용법과 설치 범위는 해당 `README.md`, `HeroPack.cs`, `Bindings.cs`, `InstallPack.ps1`에서 확인한다.
- 일반 몬스터: `tools/MonsterSpritePack/`. 보스: `tools/BossSpritePack/`.
- 기존 그림의 배율·등록 후처리: `tools/UnitScalePack/`. `Program.cs`는 공통 발 기준의 확대·축소, 제한된 등록 이동과 기준 포즈 반전을 처리한다. `VerifyDirections.py`는 최종 PNG의 반전 포즈와 발 축 대칭을 검사한다.
- `WalkStabilityAnalysis.py`·`VerifyWalk.py`는 걷기 배율 고정과 다른 동작 보존을 다룬다. 기존 몬스터용 보정표·분석의 주인공 제외 조건을 새 주인공에 그대로 적용하지 않는다. 새 원화에 맞는 입력·검토가 필요하다.
- 납골당에서는 `dotnet run --project tools/UnitScalePack -c Release -- --crypt-walk <작업 폴더> <별도 출력 폴더>`로 보행을, 같은 명령의 `--crypt-combat`로 전투를 만든다. 두 명령 모두 작업 폴더와 출력 폴더만 받는다. 기준 시트는 `before/`에 OwnAssets 상대 경로 그대로 두고 5방향 투명 원화는 `art/`에 둔다. 등록 원본이 들어 있는 폴더와 출력 폴더는 분리한다.
- `CryptWalkPack.cs`의 보행은 방향당 16장 또는 20장이다. 0부터 센 짝수 칸은 `step-이름.png`, 홀수 칸은 `walk-이름.png`에 그린다. `CryptCombatPack.cs`에서는 각 `Paint` 호출에 적힌 인덱스 순서가 그림의 열 순서다. 여러 개체를 함께 출력하므로 JSON과 대상 PNG 전 페이지를 한 묶음으로 확인한다. 재배치한 페이지의 다른 동작은 잘라 낸 픽셀과 등록 좌표가 양쪽 배율에서 같은지 대조한다.

- 3D 부착물이 있는 적은 원화 변경 후 `OwnAssets/rigs/`의 위치표도 맞춘다. 아르켄의 대신 그리는 2D는 `dotnet run --project tools/SpriteSockets -c Release -- tools/SpriteSockets/skeleton_king.json src/DiabloDefenceRemastered/OwnAssets <검수 폴더>`로 다시 뽑는다. 어깨와 촉수의 연결을 앞뒤에서 확인하고 `SpriteSocketsTests`로 시트별 해시와 칸 수를 검사한다.
- 모르덴과 이셀라의 온몸 시트와 포장 명령은 지웠다. 장 번호를 고르는 `CryptSheet.Morden`·`MordenBody.cs`(489장)와 `CryptSheet.Isella`·`IsellaBody.cs`는 3D 몸이 그대로 쓴다. 이셀라는 새 몸에서 759장으로 늘었다. 모르덴의 살결은 `tools/UnitScalePack`의 `--morden-skins`로, 이셀라의 천 그림은 `--isella-skins`로 묶는다. 이셀라의 살결은 점마다 여덟 방향 색으로 `isella.rig`에 들어 있다.
- 아르켄의 옛 2D 시트는 3D 몸을 읽지 못할 때만 나온다. 그 3연타는 `tools/UnitScalePack`의 `--arken-combo <작업 폴더> <OwnAssets 폴더> <RoyalStaffTable.cs>`로 포장한다. 지팡이 없는 몸 5방향 × 48장과 3D 지팡이의 궤적 표를 함께 만든다. 몸을 바꾸면 위의 `SpriteSockets`도 다시 돌린다. 검사는 `RoyalStaffTests`다.
- 파일 이름이 `.bc3`인 시트는 그래픽 카드용 압축 그림이다. 쓰기는 `tools/UnitScalePack/BlockEncoder.cs`, 읽기는 `src/DiabloDefenceRemastered.Core/Assets/BlockImage.cs`가 맡는다. 일반 그림 편집기로 열 수 없으므로 고칠 때는 보존한 원본 장에서 다시 포장한다.
- 2D 시트로 남길 캐릭터의 동작을 새로 만들 때는 [모형 절차](model-to-sprite.md)를 따른다.

## 자원과 메타데이터

- 직접 제작 자원은 `src/DiabloDefenceRemastered/OwnAssets/`, 4x는 `OwnAssets/remaster/own/`, 목록은 `OwnAssets/remaster/overlay-own.json`에 둔다. 기존 목록을 통째로 덮지 않고 대상 항목만 병합한다.
- 실행 출력은 `Assets/own/`·`Assets/remaster/own/`를 읽는다. 제작 원본과 참조·프롬프트·캡처는 저장소 밖 작업 폴더에 보존한다.
- 주인공은 3D도 이 규격을 따른다. 논리 칸은 160×192, 발 기준점은 (80,136), 그림 배율은 1x·4x다. 4x는 640×768이다. 현행 메타데이터를 우선하며 다른 캐릭터에 이 크기를 강제하지 않는다.
- `src/DiabloDefenceRemastered.Core/Assets/SpriteMeta.cs`의 `Downscale`은 좌표·칸·사각형·발 위치가 축소 배수로 나누어떨어져야 한다. 4x·2x·1x를 함께 내보낼 때 등록 좌표의 정수 배수 조건을 지킨다.
- `Data/sprites/hero.json`은 3D 주인공의 동작 이름, 장 수, 장 간격도 정한다. 아래 시트의 그림을 고쳐도 화면의 3D 주인공은 바뀌지 않는다. 장비 묶음 9종은 같은 지팡이 외형을 쓴다. 8방향 `staff_unified`는 대기·걷기·시전 각 16장, 지속 시전 12장, 사망 40장이다. `staff_mobility`는 달리기 16장과 대시 8장이다. 실제 사용 장면의 `staff_action`·`staff_response`와 지팡이 끝 좌표도 확인한다. 시트의 장수와 재생 FPS를 구분한다.

## 납골당 전투 동작 전환

- `src/DiabloDefenceRemastered.Core/Art/CryptSheet.cs`의 `Poses`는 기준 자세 수, `Frames`는 중간 장을 포함한 전체 수다. `Between`이 고르는 순서로 검수한다. `CryptCombatArt.Sample`의 시트 인덱스는 0부터, `SpriteMetaAction.Rect`의 프레임은 1부터 센다. 일반 공격의 `AttackFrame`은 이미 1부터 세며 0은 지정하지 않은 상태다.
- `Rendering/WorldRenderer.cs`는 시뮬레이션이 끝난 뒤 `w.Tick - 1`로 자세를 고른다. 전환 전후에 틱, 행동 단계, 진행 방향, 실제로 선택한 시트·프레임, 발 위치를 기록한다. 고정 위치 비교와 게임 재생이 다르면 전용 자세의 우선순위, `OssuaryPose.ApplyCombat`의 등록과 `MarkOffset`의 상처 위치도 확인한다.
- `CryptPaint.cs`는 이전 시트에서 자세의 등록 좌표, 공통 배율과 색 기준을 읽고 새 칸의 픽셀은 ImageGen 원화에서 가져온다. 팔·무기 위치를 따로 변형하지 않는다. 보행은 편집 전후를 같은 방향에서 정속과 저속으로 반복하고, 기상·피격·해빙은 대기 복귀까지 검수한다.

| 전환 | 실제로 이어서 확인할 부분 |
| --- | --- |
| 모르덴 돌진 | `Sim/Enemies/Parts/DashBody.cs`에서 재조준 전 기록한 `BodyCue.Brake`의 방향·보폭부터 다음 돌진과 최종 정지까지 본다. 반대편으로 지나간 경우와 같은 방향으로 멈춘 경우를 비교한다. |
| 이셀라 연사 → 저격(3D) | `IsellaBody.cs`의 반동(`Kick`, `Recoil`)을 함께 본다. 마지막 화살 반동에서 조준으로 넘어갈 때 활을 쥔 손, 활 양끝, 무릎과 발을 본다. 연사 없이 저격하는 경우도 따로 확인한다. |
| 방패 해골 | 막고 복귀할 때는 `ossuary_idle`의 `guard`, 파괴 후에는 `bone`이 기준이다. 실제 방패 파편이 발생한 틱과 방패가 사라지는 틱을 맞춘다. |
| 해골·좀비 | 강타와 해빙 각각에서 대기로 돌아가거나 즉시 공격하는 경우를 본다. 접지 직후 발 간격과 손·다리 굵기를 대기 원화와 비교한다. |

관련 테스트는 `tests/DiabloDefenceRemastered.Tests/Art/CryptCombatTests.cs`에 있다. 프레임 순서·발사·접지 시점은 테스트로 확인하고, 체격과 장비 변화는 실제 시트로 확인한다.

## 서로 다른 시트의 자세 비교

이 스킬의 [compare_poses.py](../scripts/compare_poses.py)는 Pillow로 기본 PNG와 메타데이터를 읽어 방향별 CSV를 출력한다. `--a`와 `--b`에는 각각 JSON 경로, 동작, 1부터 세는 프레임, 원본 칸의 발 기준 X·Y, 논리 1px당 원본 픽셀 수를 준다. 두 시트의 방향 순서가 같아야 한다. 일반 전투 시트의 JSON에 `scale: 1`이 적혀 있어도 `CryptSheet`로 그리는 경우에는 실제 `Density`·`Ground`를 사용한다.

예를 들어 게임 루트의 PowerShell에서 해골 대기와 피격 복귀를 다음처럼 대조한다. `$python`에는 `-I`로 실행해도 Pillow를 불러올 수 있는 Python 실행 파일 경로를 지정한다.

```powershell
$tool = "$HOME/.codex/skills/sprite-production/scripts/compare_poses.py"
$own = "src/DiabloDefenceRemastered/OwnAssets"
& $python -I $tool --a "$own/remaster/own/monsters/ossuary_idle.json" bone 1 320 544 4 --b "$own/monsters/bone_react.json" combat 3 120 184 2
```

모든 값은 논리 px다. `bottom`은 등록선에 대한 불투명 영역 하단 위치로 아래가 양수다. `center`와 `span`은 등록선 위아래 4px 안에서 알파가 105를 넘는 양 끝 픽셀의 가로 중점과 중심 간 거리다. 중점은 발 축 기준이며 오른쪽이 양수다. 해당 픽셀이 없으면 빈칸이다. 옷자락·지팡이가 포함되거나 한 발만 닿을 수 있으므로 수치 차이가 큰 방향부터 원화를 확인한다. 자동 배율 보정이나 일률적인 합격 기준으로 쓰지 않는다.

## 반복하지 말아야 할 기존 문제

- `HeroPack.cs`의 기존 방식은 방향마다 원래 첫 프레임 높이로 배율을 정한다. 생성 원화가 같아도 원래 좌우 등록 높이가 다르면 새 그림의 체격이 달라질 수 있다. 새 팩에서는 이 경로를 그대로 믿지 말고 공통 모델·발 축으로 검증한다.
- 머리 폭만으로 방향 배율을 정하면 정면·뒷모습의 몸을 오히려 키울 수 있다. 몸 전체 높이를 프레임마다 같게 만들면 숙인 공격·사망 포즈가 부자연스럽게 축소된다.
- 걷기 중 프레임별 배율과 생성 시트의 몸 중심 이동이 겹치면 특히 대각선에서 확대·축소·반복 경계의 떨림이 커진다. 새 제작부터 공통 체격·고정 배율·제자리 동작을 잡고, 후처리는 남은 등록 오차에만 사용한다.
- 숫자로 좌우 크기가 맞거나 해시 검사를 통과해도 원화 자체의 팔다리·머리·장비 형태 변형이 남을 수 있다. 전체 방향과 실제 재생을 별도로 확인한다.

## 옛 2D 주인공 시트의 고정 체격 제작 모드

3D 주인공에는 해당하지 않는다. 대신 그리는 2D 시트를 고칠 때만 쓴다.

- `HeroSpritePack`의 작업 폴더에 `production.json`의 `reference_row: true`·`body_height: 64`를 지정하면 기준 행을 사용하는 제작 모드가 켜진다. 현재 구현과 사용법은 도구의 `README.md`에서 확인한다.
- 각 시트의 첫 행은 같은 방향·장비의 중립 자세 네 개다. 실제 동작은 두 번째 행부터이며 기준 행은 애니메이션 프레임 수에 포함하지 않는다. 기준 자세는 팔·무기 때문에 높이가 달라지지 않도록 준비하고 몸 비율을 별도로 대조한다.
- 중립 자세로 시트 전체의 고정 배율과 발 위치를 정하며, 프레임별로 몸 높이나 중심을 다시 맞추지 않는다. 원본 행 간격이 달라도 발 위치를 행 높이 비율로 바꾸지 않는다. 반대 방향은 보정된 포즈를 같은 발 축에서 반전한다.
- `rig-report.json`의 중립 높이·고정 배율·발 기준과 실제 원화를 함께 검수한다. 이 모드가 팔다리 변형이나 잘못 그린 보행을 자동으로 고쳐 주지는 않는다. 기존 작업은 이전 등록 방식을 유지하므로 새 모드와 검증 범위를 구분한다.

## 게임 확인

- 주인공과 적 모두 화면 방향을 정규화해 이동한다. 주인공은 `HeroControlSystem`·`LocomotionSystem`의 이동 의도 속도와 `Intent.SpeedMul`, 적은 `Navigator`의 실제 화면 속도에 보행 배율을 맞춘다. 적의 공통 `AnimClock.WalkRate`는 `vel.Length() / base_speed`이며 일반 적·보스에 함께 적용된다. `FacingMath.GroundSpeed`의 세로 ×2 환산을 보행에 다시 넣으면 같은 실제 속도에도 세로 2배·화면 대각선 약 1.58배로 발 교대가 빨라진다. 등각 보정은 방향 그림 선택에 유지한다. 고정 미리보기의 클립 시간만 검사하면 이 문제가 드러나지 않으므로 실제 적 정의를 사용해 속도가 없는 이동 시작과 방향 전환도 검사한다.
- `--preview hero`: 장비 외형·8방향과 대기·걷기·시전·사망 비교.
- `--preview monsters`: 일반 몬스터 6종의 걷기·공격·죽기·대기·특수 비교.
- 별도 실행본에서 FHD·QHD·4K와 실제 맵 이동을 확인한다. 미리보기·개발 옵션의 저장 격리는 현재 CLI 구현을 읽어 확인하며, 사용자 저장 폴더를 공유하지 않는다.
- 실행 중인 출력은 설치기가 건너뛸 수 있다. 건너뛴 파일은 게임을 종료한 뒤 재설치하거나 다시 빌드해야 한다. 기존 실행 파일을 다시 여는 것만으로는 복사되지 않는다.
