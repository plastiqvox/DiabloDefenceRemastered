---
name: reborn-combat
description: Diablo Defence Reborn(DiabloDefenceRemastered)의 전투·몬스터·보스 패턴 설계와 검증에 쓴다. 공격 예고가 안 읽힘, 회피했는데 맞음, 반격할 틈, 여러 적의 동시 공격, 스폰 일정, 주문 피해와 성장 조정을 다룬다.
---

# Reborn 전투

## 어떤 규칙을 바꾸는가

저장소 루트에서 `AGENTS.md`와 `docs/references/README.md`를 읽는다. 현재 규칙은 `docs/gdd.md`의 최신 결정과 `src/DiabloDefenceRemastered/Data/`의 정의, `src/DiabloDefenceRemastered.Core/`의 실제 처리 순서로 대조한다. 아래 `Sim/`·`Art/`·`Common/`은 이 Core 폴더 기준이다.

전환 기획을 다루면 `docs/soulslike-draft.md`가 있는지 확인한다. 정한 내용, 시험할 제안, 이미 구현된 규칙을 나눈다. 방에 들어서면 문이 잠기며 적이 들어오고, 방과 방 사이에는 적이 미리 서 있다는 것은 정해졌다(1절, 2027-01-02). 납골당의 시간표를 길목에 적용하지 않는다. 문이 잠기는 자리, 세 무리 구성, 쫓아오던 적이 돌아가는 자리(4절)는 제안이므로 시험판에서 확인한다. 본체의 납골당은 아직 시간표로 적을 낸다.

## 한 공격을 끝까지 추적한다

1. `docs/references/boss-benchmark.md`와 `docs/references/aaa-graphics.md#poses`에서 참고할 동작 하나를 고른다. 주문이면 `docs/references/spell-benchmark.md`와 `docs/references/spell-effects.md`의 해당 장면을 본다. 공격을 처음 본 사람이 무엇을 보고 어디로 피할지 한 문장으로 쓴다.
2. `Sim/Enemies/Parts/`의 행동, `Art/`의 자세, `Sim/Combat/DamageResolveSystem.cs`의 피해 적용을 따라간다. 틱 주기는 `Sim/World.cs`에 있고, 초를 틱으로 바꿀 때는 `Common/MathX.cs`의 `SecondsToTicks`가 올림한다. 시뮬레이션 틱, 표시 프레임, 연출 정지 시간을 구별한다.
3. 공격마다 아래 한 줄을 채운다. 연타·지연 폭발·잔류 장판은 각각 따로 적는다. 측정하지 못한 칸은 미확인으로 둔다.

| 공격·페이즈 | 첫 신호와 방향 고정 | 유효 판정 시작·끝과 공간 | 피할 방향·입력 시점 | 다음 타격과 반격 가능 시간 |
|---|---|---|---|---|
| 예시 질문 | 소리 없이도 어깨와 무기가 보이나? | 칼이 켜진 때와 실제로 닿는 때가 같은가? | 대시 끝에서 다시 맞나? | 한 발 쏜 뒤 다음 공격을 피할 수 있나? |

- **예고의 최소 시간** — 기본 피해가 10 이상인 범위 즉발 공격과 돌진에는 예고가 0.4초 이상 있어야 한다. 탄막은 피해와 상관없이 첫 발 전에 0.4초 이상이다. 닿는 거리의 한 명만 때리는 근접 공격은 예고 표시가 없어도 되지만, 기본 피해가 25 이상이면 시작부터 타격까지 0.35초 이상이어야 한다. 투사체와 장판 틱은 면제다(`docs/gdd.md` 12.6, `Data/rules/enemies.json`의 `telegraph_required`). `Sim/Enemies/EnemyDataValidator.cs`는 범위 내려치기·지점 폭발·돌진·탄막 부품만 검사한다. 기사, 아르켄, 해골 대장, 무덤지기처럼 전용 부품으로 만든 공격은 오류가 나지 않으므로 위 표에서 직접 확인한다. 이 시간은 하한이며, 넘겼다고 잘 읽힌다는 뜻은 아니다.
- **예고가 비슷할 때** — 문지기 기사의 `Late`와 `Thrust`처럼 준비 시간이 비슷하면 `Art/GateKnightMoves.cs`와 `Sim/Enemies/Parts/GateKnight.cs`를 함께 본다. 같은 거리에서 준비 중반·판정 직전의 정면과 대각선을 섞어 비교한다. 방향이 고정된 뒤에도 추적하거나 카메라 앞 기둥이 칼끝을 가리는 경우를 따로 확인한다.
- **피했는데 맞을 때** — `src/DiabloDefenceRemastered/Data/rules/hero.json`의 `blink`와 `Sim/Hero/HeroBlink.cs`에서 이동 구간과 무적 구간을 따로 읽는다. 판정의 시작·끝 한 틱 전후, 최소 이동 거리, 벽을 만난 때, 같은 공격의 중복 피격을 확인한다. 시각 수정 중 판정·추적·회피 시간을 함께 바꾸지 않는다. 자세를 공유하면 실제 궤적도 재검증한다.
- **빈틈이 없을 때** — 공격자가 동작을 마친 뒤에도 투사체와 장판, 다른 적의 공격이 남을 수 있다. 사거리와 자원 회복까지 포함해 걷기, 회피, 주문 한 발 중 가능한 선택을 확인한다. 화면 정지와 섬광은 기본 해결책으로 추가하지 않는다. `DamageResolveSystem`의 강타 정지 조건과 무리 일격 처치를 구분한다.

## 무리와 성장

- `Sim/Director/DirectorSystem.cs`는 생성 일정, `Sim/Enemies/MeleeFormation.cs`는 접근과 공격 차례, `Sim/Enemies/PackTactics.cs`는 함께 나오는 기술의 겹침을 맡는다. 어느 단계가 문제인지 같은 시드에서 분리한다.
- 현재 납골당에서는 강한 적이 나와도 일반 생성 속도를 유지한다. 무덤지기·해골 대장의 중복, 교대 간격, 구울 덮치기·해골 자폭과의 겹침, 방 종료 직전 대기열을 본다. 외부 스킬의 위협도 예산을 그대로 도입하면 이 전제가 바뀐다.
- 성장 조정은 같은 장비·해금·주문으로 적을 몇 발에 잡는지, 몇 대 버티는지부터 비교한다. 단일 대상과 무리, 초반과 후반을 나눈다. 수치를 바꾸기 전과 뒤는 `tools/BalanceRun`으로 견준다. 화면 없이 100판을 10~20초에 돌리고, `--player average`는 사용자가 직접 한 39판의 방별 기록에 맞춘 솜씨다. `tools/balance-sweep.sh`는 게임 실행 파일을 한 판씩 띄우며 보통 자동 조작을 쓴다. 두 도구의 조작 모두 안개를 보지 않고, 도전하며 배우지도 않는다. 도달 방과 승률은 절대값이 아니라 차이로 읽는다. 공격을 읽을 수 있는지는 실제 플레이로 본다.
- 난이도 목표는 정해져 있다. 문지기 기사는 두세 번 죽고 이기는 정도(`docs/story.md`), 아르켄은 세 페이즈를 이어 40번쯤 도전해야 깨는 정도(`docs/gdd.md`, `docs/soulslike-draft.md`)다. 아르켄의 수치는 아직 이 목표에 맞추지 않았다. 목표를 바꾸는 것은 사용자가 정한다.

## 검증과 전달

변경한 규칙과 가까운 `tests/DiabloDefenceRemastered.Tests/`의 `GateKnightTests`, `HeroBlinkTests`, `PackTacticsTests`, `DirectorTests` 등에서 골라 경계 사례를 검증한다. 같은 조건의 정속 장면을 본 뒤 필요한 틱만 나눠 본다. 변경 전후의 선택지, 유지한 판정, 통과한 시험과 확인하지 못한 플레이를 구분해 남긴다. 설계 검토만 요청받으면 제안과 근거까지만 제시한다.

공격 예고, 잠기는 방, 죽음과 파편, 쉼터, 무리 전술을 새로 설계할 때는 게임 저장소의 `docs/references/external-skills.md`에서 맞는 원문을 하나 골라 점검 항목만 빌린다.
