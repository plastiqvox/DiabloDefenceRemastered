# 3D 쿼터뷰 소울라이크 전환과 외부 개발 스킬 검토

조사일 2027-01-02 · 저장소 기준 `7968e46` · 기획 검토 단계

**성문 앞에서 문지기 기사가 한 발 물러선다. 주문을 한 번 더 쓸까, 옆으로 피할까?** 3D 쿼터뷰로 전환해도 이 판단에 필요한 칼끝과 발이 보여야 한다. 싸움이 끝나면 높은 곳에서 아까 지나온 길과 돌아갈 샛길이 함께 보이는 장면을 목표로 삼는다.

검토하는 방향은 인물과 지형 대부분을 3D로 만들고, 오픈월드 탐색과 회피·반격 중심의 소울라이크 전투를 결합하는 것이다. 첫 시험 범위는 숲길과 성문 한 구간으로 잡는다. 월드 전체를 연결할 범위, 근접 무기 도입, 엔진 교체와 외부 스킬 설치는 미정이다.

## 세 작품에서 가져올 설계 원리

| 참고작 | 근거와 관찰 | Reborn에서 확인할 질문 |
|---|---|---|
| **No Rest for the Wicked** · 전투와 지형 | [Moon Studios의 월드·전투 설명](https://norestforthewicked.com/news/wicked-inside-recap)에서 오르기와 좁은 길 건너기, 무기마다 다른 자세·거리·타이밍을 함께 다룬다. | 계단 위 적의 어깨와 칼끝을 보고 피할 방향을 고를 수 있는가? 높은 길에서 돌아갈 곳을 알아보는가? |
| **디아블로 IV** · 연결된 지역과 시점 | [야외 지역 소개](https://news.blizzard.com/en-us/article/23189677/diablo-iv-feature-overview)와 [환경 제작기](https://news.blizzard.com/en-gb/article/23788294/diablo-iv-quarterly-updatemarch-2022)에서 여러 지역을 잇는 길과 카메라에 맞춘 배경 밀도를 설명한다. [계단·시장·폐허](aaa-graphics.md#environment)는 바닥과 가장자리의 밝기·소품을 비교하기 좋다. | 숲길에서 성문이 먼저 눈에 들어오는가? 전투 바닥은 비워 두고 벽과 가장자리에 지역의 특징을 담을 수 있는가? |
| **Path of Exile 2** · 주문과 보스 | [캠페인 보스 소개](https://www.playstation.com/en-us/games/path-of-exile-2/)와 [액트 1 처형인 조사](boss-benchmark.md#executioner)를 함께 본다. 처형인은 뛰어 찍은 뒤 돌아서 한 번 더 찍는다. | 주문이 터져도 적의 다음 동작이 보이는가? 멀리서 계속 쏘는 플레이어도 자리를 바꿀 이유가 있는가? |

### No Rest for the Wicked의 근접 전투를 주문 전투에 적용한다면

[공유받은 플레이어 글](https://www.reddit.com/r/NoRestForTheWicked/comments/1c9hwox/as_much_as_this_game_feels_like_soulsborne_with/?tl=ko)은 무기를 직접 휘두르는 감각과 높은 곳에서 더 멀리 보이는 지형을 함께 짚었다. 한 플레이어의 감상이다. 카메라를 구현한 기술이나 전체 이용자의 선호는 이 글로 판단할 수 없다.

- **거리** — [워릭](boss-benchmark.md#warrick)은 공중에서 잠시 멈췄다가 내려찍는다. 이때 뛰어오르는 순간과 실제로 피해야 하는 순간은 다르다. 문지기 기사가 물러설 때 플레이어가 거리를 더 벌릴지, 옆으로 빠질지 살핀다.
- **반격** — [다라크](boss-benchmark.md#darak)의 돌진을 원거리 공격으로 끊는 사례가 있다. 마법사에게는 공격을 피한 뒤 한 발을 쏠 틈을 주는 방식과, 위험을 감수하고 먼저 맞혀 돌진을 끊는 방식이 서로 다른 선택을 만든다. 끊기 기능은 별도 실험 후보로 남긴다.
- **지형** — 숲길 아래에서 잠긴 나무 쪽문을 먼저 보게 한다. 성문 옆 높은 길에서 쪽문 반대편에 닿으면 두 장소의 관계를 스스로 알아차릴 수 있다. 이 샛길은 새 제안이다.

## 지금 구현에서 출발할 부분

| 항목 | 현재 구현 | 전환 때 결정할 것 |
|---|---|---|
| 진행과 저장 | [기획서](../gdd.md)와 [RunSnapshot](../../src/DiabloDefenceRemastered.Core/Sim/Run/RunSnapshot.cs)에 따르면 숲길에서는 쓰러뜨린 순례자를 기록한다. 납골당은 아홉 방을 돌며, 이어하기는 방 입장 시점으로 돌아간다. | 야외에서 연 지름길·받은 보상·처치한 적 중 무엇이 사망과 재접속 뒤에도 남는지 각각 정한다. |
| 3D와 판정 | [방 메시](../../src/DiabloDefenceRemastered/Rendering/RoomMesh.cs)는 이미 3D다. [좌표 변환](../../src/DiabloDefenceRemastered.Core/Map/IsoMath.cs)과 [길 찾기](../architecture.md)는 등각 화면의 평면 좌표를 쓴다. | 첫 구간은 길이 위아래로 겹치지 않게 만든다. 다리 위와 아래를 동시에 걸어야 한다면 층별 이동·조준·투사체 충돌부터 시험한다. |
| 회피와 공격 | [기본 회피](../../src/DiabloDefenceRemastered/Data/rules/hero.json)는 스태미나 30, 이동 0.30초, 무적 0.17초다. [문지기 기사 동작](../../src/DiabloDefenceRemastered.Core/Art/GateKnightMoves.cs)에서 늦게 내려찍기와 찌르기의 첫 공격 판정 시작은 각각 1.01초와 1.02초다. | 두 공격의 준비 시간이 비슷하다. 자세만으로 구별되는지 먼저 본다. 비교 중에는 회피·판정·화면 정지·섬광을 그대로 둔다. |
| 적 무리 | [생성 규칙](../../src/DiabloDefenceRemastered.Core/Sim/Director/DirectorSystem.cs)은 강한 적이 나와도 일반 생성을 이어 간다. 강한 적을 쓰러뜨린 뒤 다음 강한 적까지 최소 15초를 둔다. [무리 전술](../../src/DiabloDefenceRemastered.Core/Sim/Enemies/PackTactics.cs)은 공격이 겹치는 상황을 조절한다. | 납골당은 현재 규칙으로 비교한다. 야외 순찰이나 고정 배치는 별도로 시험한다. 강한 적이 등장할 때 일반 적 수를 차감하는 위협도 예산은 보류한다. |

## 첫 시험 구간과 판정 기준

**순례자의 쉼터 → 무너진 사당 → 문지기 기사 → 성문**은 [기존 숲길 동선](../story.md)의 일부다. 성문 안쪽에서 숲길의 쪽문으로 내려가는 샛길을 하나 추가해 짧은 순환로를 만든다. 결과가 좋으면 [절벽 위 제사장과 서쪽 묘지에서 납골당으로 내려가는 구간](../../src/DiabloDefenceRemastered/Data/stages/stage_shrine.json)까지 같은 방식으로 이어 본다. 첫 시험에서는 납골당의 아홉 방을 유지한다.

| 순서 | 한 번에 바꿀 조건 | 기록할 결과와 진행 기준 |
|---|---|---|
| 1. 전투 시야 | 같은 성문·배율·거리에서 앞쪽 기둥이 몸을 가릴 때만 반투명하게 한다. [기존 자세 비교](aaa-graphics.md#poses)처럼 정면과 대각선에서 두 공격의 시작 후 0.5초, 0.8초, 첫 판정 직전을 섞어 본다. | 공격 종류를 맞힌 수와 칼끝이 가려진 장면을 기록한다. 가림이 줄고 실제 속도에서도 회피 방향을 고를 수 있으면 유지한다. 가림이 없어도 틀리면 자세를 따로 검토한다. |
| 2. 탐색 | 같은 지형에서 성문 위쪽 전망을 가리는 담의 높이만 바꾼다. 지름길을 여는 장치와 적 위치는 고정한다. | 처음 보는 사람이 지도 표시 없이 쪽문을 알아보고 쉼터로 돌아가는지, 어디서 길을 잃는지 기록한다. 헤맨 곳이 있으면 지역을 넓히기 전에 시선을 막는 곳을 고친다. |
| 3. 저장과 로딩 | 같은 순환로를 통째로 읽는 경우와 성문 양쪽을 나눠 미리 읽는 경우를 비교한다. 쪽문을 열고 상자 보상을 받은 뒤 경계를 연속 왕복하고 저장 후 다시 시작한다. | 길·충돌이 준비되기 전 진입, 적 중복, 쪽문 잠김, 보상 재획득이 한 번이라도 생기면 확장을 보류한다. 첫 진입과 재진입의 최장 프레임 시간과 최대 메모리를 따로 비교한다. |

성능 비교는 같은 기기·빌드·해상도·시드·이동 경로로 반복한다. 현재 [PlayScene](../../src/DiabloDefenceRemastered/Scenes/PlayScene.cs)의 `PERF_ROOM`과 `PERF_HITCH`로 방 단위 기준을 남긴다. 연결 구간을 만들면 경계 통과 시각과 메모리도 별도로 기록한다.

## 외부 개발 스킬은 언제 쓸까

> 아래는 전환 방향을 정하기 전의 조사다. 2027-01-02에 방향을 정한 뒤 다시 고른 목록은 개인 지침 저장소 `agent-config-home`의 `third-party-skills.md`에 있다. 거기서는 `rpg`와 `game-ui-ux`를 뺐고 `death-carry`, `rest-site`, `encounter-design`을 더했다.

[open-game-skills](https://github.com/jammyfu/open-game-skills)와 [awesome-gamedev-agent-skills](https://github.com/gamedev-skills/awesome-gamedev-agent-skills)의 원문을 읽고 구간별로 골랐다. **첫 구간에선 `attack-tell`과 `level-design`부터 참고한다.** 원문에 나오는 피해량·프레임 수·적 수는 Reborn의 기본값으로 채택하지 않는다.

| 시점 | 스킬 | 이 작업에서 얻을 결과물 |
|---|---|---|
| 성문 전투 | [attack-tell](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/attack-tell/SKILL.md) | 각 공격의 첫 신호, 방향이 정해지는 때, 판정 시작, 피할 방향을 적은 비교표. 소리를 꺼도 읽히는지 확인한다. |
| 숲길 탐색 | [level-design](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/level-design/SKILL.md) | 출발점에서 보인 목표, 막힌 길, 반대편에서 연 지름길을 표시한 지도 한 장. |
| 지역을 나눌 때 | [world-streaming](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/world-streaming/SKILL.md) | 지형·충돌·길 찾기가 준비되는 순서와 경계를 되돌아갈 때 취소하거나 유지할 작업 목록. |
| 판정을 3D로 옮길 때 | [hitbox-hurtbox](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/hitbox-hurtbox/SKILL.md) | 계단 높이에 따른 헛맞음, 벽 너머 명중, 한 번 휘둘러 같은 대상에 피해가 중복되는 경우의 시험표. |
| 적 조합을 바꿀 때 | [enemy-kit-balance](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/enemy-kit-balance/SKILL.md) · [group-tactics](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/group-tactics/SKILL.md) | 공격별 빈틈과 여러 적이 그 빈틈을 동시에 막는 시간대. 기존 무리 전술과 먼저 비교한다. |
| 성장 곡선을 손볼 때 | [rpg](https://github.com/gamedev-skills/awesome-gamedev-agent-skills/blob/main/skills/genres/rpg/SKILL.md) | 같은 장비로 적을 몇 발에 잡고 몇 대를 버티는지 표로 만든다. [기존 자동 진행 시험](../../tools/balance-sweep.sh)의 도달 방·승률과 함께 본다. |

### 조건이 생길 때 다시 볼 후보

- **조작과 화면** — [dodge-iframe](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/dodge-iframe/SKILL.md)은 무적 경계, [lock-on-target](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/lock-on-target/SKILL.md)은 패드 조준 대상 전환, [camera-anti-clip](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/camera-anti-clip/SKILL.md)은 벽과 카메라의 충돌, [ik-foot-locking](https://github.com/jammyfu/open-game-skills/blob/main/skills/disciplines/ik-foot-locking/SKILL.md)은 경사면에서 발이 미끄러질 때 참고한다.
- **기존 후보** — [audio-design](https://github.com/gamedev-skills/awesome-gamedev-agent-skills/blob/main/skills/disciplines/audio-design/SKILL.md)은 주문 소리에 묻히는 적 신호, [game-ui-ux](https://github.com/gamedev-skills/awesome-gamedev-agent-skills/blob/main/skills/disciplines/game-ui-ux/SKILL.md)는 패드만으로 메뉴를 오가는 과정에 쓴다. [roguelike](https://github.com/gamedev-skills/awesome-gamedev-agent-skills/blob/main/skills/genres/roguelike/SKILL.md)는 방과 보상 선택을 유지할 범위가 정해지면 다시 본다.
- **보류할 조언** — [game-feel](https://github.com/gamedev-skills/awesome-gamedev-agent-skills/blob/main/skills/disciplines/game-feel/SKILL.md)의 일반 타격 정지를 무리 처치에 일괄 적용하면 전투가 반복해서 끊길 수 있다. [game-ai](https://github.com/gamedev-skills/awesome-gamedev-agent-skills/blob/main/skills/disciplines/game-ai/SKILL.md)는 길 찾기와 상태 전환을 다룬다. 보스 공격을 다듬을 때는 [문지기 기사 비교표](boss-benchmark.md#gate-knight-compare)를 먼저 본다.

## 엔진과 제작 도구를 결정할 시점

현재 MonoGame과 [Blender 방 내보내기](../../tools/Room3D/export_room.py)로 성문 한 구간을 먼저 시험하는 안을 권한다. 다층 지형을 편집하고 충돌·이동 경로를 다시 계산하는 일이 반복 작업의 대부분을 차지하면, 같은 구간을 Godot C#으로 만들어 비교한다. 계단 하나를 옮겨 다시 플레이하기까지 걸린 시간, 기존 전투·저장 코드 수정 범위, 프레임 시간과 메모리를 함께 본다.

[Godot 3D 월드 제작](https://github.com/RookTKO/GD-Agentic-Skills/blob/main/skills/godot-3d-world-building/SKILL.md)과 [오픈월드 구성](https://github.com/RookTKO/GD-Agentic-Skills/blob/main/skills/godot-genre-open-world/SKILL.md)의 GDScript 예제는 이 비교 단계에서만 참고한다. [Blender 모델 제작](https://github.com/majidmanzarpour/blender-game-skills/blob/main/skills/blender-image-to-3d/SKILL.md)의 모델 교환 절차도 현재 `.r3d` 내보내기와 호환 여부를 확인해야 한다.

반복 측정 절차를 `reborn-performance`로 묶고, 합의한 전투·아트 원칙을 결정 문서에 모으는 방안은 별도 제안이다. 이번 조사에서 제안한 지름길과 전투 변경은 확정 사항에 포함하지 않는다.

**확인 범위** — 제작진 설명, 공유받은 글, 외부 스킬 본문, 기존 비교 자료와 저장소 코드·데이터를 대조했다. 위 세 시험과 엔진 비교는 아직 진행하지 않았다. 외부 스킬을 설치하거나 동봉 스크립트를 실행하지 않았다.
