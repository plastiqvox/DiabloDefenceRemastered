# 등각 전투 화면에 적용할 AAA 게임 그래픽 사례

[자료 색인](README.md) · [배경](#environment) · [캐릭터](#characters) · [마법 이펙트](#magic) · [비교 순서](#test) · [그림 출처](#sources)

2026-12-29 조사. 다섯 게임의 공식 제작 글 일곱 편과 블리자드의 개발 중 공개 화면을 참고했다. 아래 **관찰**은 공개 자료에서 본 특징, **현재**는 이 저장소의 코드나 기존 측정 기록, **시험**은 아직 게임에서 검증하지 않은 제안이다. 그림을 누르면 원본 크기로 열린다.

| 먼저 해 볼 일 | 한 가지씩 바꿀 값 | 실패로 볼 장면 |
|---|---|---|
| [납골당 통로의 반사](#floor) | 사람이 자주 지나는 돌의 밝은 반점 | 카메라를 움직일 때 바닥이 번쩍여 공격 예고처럼 보인다. |
| [문지기 기사의 두 공격](#poses) | 칼을 든 팔과 몸통 사이의 빈 공간 | 맞기 직전까지 찌르기와 내려찍기를 구별하기 어렵다. |
| [체인 라이트닝의 빛](#lightning) | 줄기에서 먼 곳까지 퍼지는 섬광 | 적을 연결하는 선은 희미한데 방 전체가 밝아진다. |

<a id="environment"></a>

## 배경 — 어두운 방에서도 길을 읽는 단서

### 1. 계단 끝에 먼저 시선을 모은다

[![어두운 계단 상단 양쪽에 작은 등불이 있고 왼편 절벽은 푸른 안개 속으로 사라진다](aaa/d4-stairs.png)](aaa/d4-stairs.png)

**관찰.** [디아블로 IV 환경 제작기](https://news.blizzard.com/en-gb/article/23788294/diablo-iv-quarterly-updatemarch-2022)의 *Forgotten Places*와 *Flooded Depths*에서는 고정 카메라에 맞춰 앞뒤 실루엣과 조명으로 통로를 드러낸다. 위 그림에서 등불 두 점 사이가 목적지다. 계단의 반복되는 단면은 방향을 알려 주고, 왼쪽의 차가운 안개는 걸을 수 있는 바닥과 낭떠러지를 가른다.

**현재.** `RoomSky.cs`는 방에 놓인 등불과 문 너머 빛을 읽는다. `SwingGate.cs`와 `WorldRenderer.cs`의 문 연출, 시야 처리도 함께 본다.

**시험.** 성문 안쪽에서 새어 나오는 빛을 문턱과 첫 단에만 좁혀 본다. 문을 닫았을 때와 열었을 때를 같은 자리에서 비교한다. 닫힌 문이 출구처럼 보이거나 문 앞 적의 발과 위험 표시가 사라지면 빛이 넓거나 강하다.

<a id="floor"></a>

### 2. 밝은 시장과 어두운 폐허에서 바닥을 비교한다

[![시장 교차로 한복판은 비어 있고 천막과 소품은 바깥에 모여 있다](aaa/d4-market.png)](aaa/d4-market.png)
[![폐허 중앙에는 넓은 석재 면이 있고 끊어진 가장자리에서 빛이 들어온다](aaa/d4-ruins.png)](aaa/d4-ruins.png)

**관찰.** 시장에서는 천막·항아리·가축이 길의 외곽을 만든다. 폐허에서는 무너진 돌과 틈새 빛이 같은 역할을 한다. 두 장 모두 인물 주위 바닥에 작은 고대비 무늬가 드물다. [같은 제작기의 *Wretched Caves*](https://news.blizzard.com/en-gb/article/23788294/diablo-iv-quarterly-updatemarch-2022)는 소품 묶음을 바꿔 같은 동굴에 다른 내력을 부여하는 예도 든다.

**현재.** `FloorWear.cs`는 균열·혈흔·습기 마스크를 만든다. `RoomMesh.fx`의 `PavingLayers`에는 닳은 돌과 이끼, 틈에 쌓인 흙을 구별하는 처리가 있다.

**시험.** 중앙의 닳은 돌에서 작은 반사점만 줄이고 벽 밑 돌 틈과 가장자리의 결은 유지한다. 먼저 흑백으로 축소해 길을 찾고, 실제 크기에서 좌우 이동하며 반짝임을 본다. 다음 시험에서는 같은 구조의 방 두 곳에 꺼진 향로와 흩어진 봉헌물처럼 사건 하나를 설명하는 소품만 다르게 배치한다. 이동 가능한 곳과 막힌 곳의 구분은 지킨다.

### 3. 숲의 바람은 여러 물체를 순서대로 통과한다

**제작진 설명.** [고스트 오브 쓰시마의 환경 효과](https://blog.playstation.com/2021/01/12/how-stunning-visual-effects-bring-ghost-of-tsushima-to-life/)는 큰 돌풍과 풀 표면의 작은 움직임을 겹쳤다. 나무와 풀, 연기와 불티가 풍향을 공유한다. 숲의 낙엽과 불탄 지역의 재처럼 장소에 따라 날리는 물질도 달라진다.

**현재.** 숲길의 고사리와 낙엽은 이미 `RoomMesh.fx`의 `Gust`와 `ForestLife.cs`의 `ForestWind`로 돌풍을 맞춘다.

**시험.** 숲길에서 불 주문이 끝난 뒤 가벼운 연기만 같은 위치의 바람을 따라 밀어 본다. 낙엽이 들리는 지점과 연기가 기울기 시작하는 지점을 비교한다. 불덩이의 궤도와 피해 경계는 유지한다. 실내에서는 기존 움직임과 같아야 한다.

<a id="characters"></a>

## 캐릭터 — 전투 크기에서 남는 외형

### 4. 어깨와 무기의 큰 면부터 읽는다

[![장비를 정면과 실제 내려다보는 시점에 함께 놓은 비교 그림](aaa/armor/d4-isometric.png)](aaa/armor/d4-isometric.png)
[![어두운 두건과 천 사이에서 어깨 장식의 금속 모서리가 빛을 받는 두 인물](aaa/armor/d4-hood.png)](aaa/armor/d4-hood.png)

**관찰.** 첫 그림 오른쪽 아래를 먼저 본다. 붉은 머리 장식과 밝은 한쪽 어깨는 남지만 허리의 작은 장식은 합쳐진다. 둘째 그림에서 두건은 넓고 어두운 면으로, 금속은 가는 반사선으로 읽힌다. [디아블로 IV 캐릭터 제작기](https://news.blizzard.com/en-us/article/23665024/diablo-iv-quarterly-updatejune-2021)의 *Expanding the Dye System*은 금속·천·가죽을 구별해서 염색하는 과정을 설명한다.

**현재.** `LiveHero.cs`는 3D 주인공을 스프라이트와 같은 160×192 논리 칸, 발 (80, 136)에 그린다. 모델에 없는 동작은 스프라이트로 돌아간다. 이 값은 주인공 전용이다.

**시험.** 주인공의 어깨와 지팡이가 겹치는 방향에서 어깨 금속의 반사 폭만 조정한다. 천까지 밝아져 팔과 지팡이가 한 덩어리가 되는지 본다. 8방향의 중립 자세를 같은 발 축에 놓고 걷기 마지막→첫 장, 시전→복귀를 정속으로 비교한다. 모델과 대체 그림 사이에서 체격이나 장비 길이가 바뀌지 않아야 한다.

### 5. 적의 공격 부위를 형태와 색으로 찾게 한다

| [가는 다리와 무거운 몸통](aaa/d4-monster.png) | [눈에 집중된 발광과 이빨의 반사](aaa/d4-eyes.png) |
|---|---|
| ![가느다란 붉은 부속지와 묵직한 몸통](aaa/d4-monster.png) | ![어두운 머리 두 개에 주황색 눈이 모여 있다](aaa/d4-eyes.png) |

**관찰.** [같은 제작기의 *The Right Artistic Detail for the Game*](https://news.blizzard.com/en-us/article/23665024/diablo-iv-quarterly-updatejune-2021)는 멀리서 읽는 형태와 색 덩어리, 근접해서 보이는 표면을 구분한다. 위 그림은 공식 영상의 정지 표지다. 재생 기호는 원본에 들어 있다.

**시험.** 모르덴이 입을 벌릴 때는 턱 사이 빈 공간, 주먹을 들 때는 팔과 배 사이의 틈이 남는지 먼저 본다. 다음으로 피격·빙결 색을 겹쳐 본다. `RimLight.cs`의 가장자리 빛이 강한 장면과 약한 장면에서 같은 부위를 찾을 수 있어야 한다. 새 효과를 붙일 때는 `MordenBodyTable.cs`의 입·주먹 위치를 확인한다.

<a id="poses"></a>

### 6. 비슷한 시점에 맞는 두 공격을 자세만으로 구별한다

**제작진 설명.** [호라이즌 포비든 웨스트의 전투 애니메이션](https://blog.playstation.com/2021/12/06/horizon-forbidden-west-outsmart-your-enemies/)에서 Guerrilla는 역할과 다음 행동을 자세·실루엣·속도로 전달한다. *Combat evolved*의 공격 의도와 *New enemies to deal with*의 대기 자세를 함께 본다.

**현재.** [문지기 기사 비교표](boss-benchmark.md)와 `GateKnightMoves.cs`에서 첫 칼의 판정 시작은 늦게 내려찍기(`Late`) 1.01초, 찌르기(`Thrust`) 1.02초다. 실제 접촉 시각은 거리와 궤적에 따라 다르다.

**시험.** 두 동작의 시작 후 0.5초, 0.8초, 첫 판정 직전을 섞어서 본다. 내려찍기는 머리 위의 칼과 팔 사이가, 찌르기는 뒤로 물러난 몸과 앞으로 향한 칼끝이 보이는가? 정면과 대각선에서 망토가 틈을 메우면 먼저 천의 겹침을 조정한다. `GateKnightArt.cs`와 판정이 같은 자세를 쓰므로 뼈를 고치면 타격 궤적도 재검증한다. 동작 원본은 [기사 제작 도구](../../tools/GateKnight/README.md)의 `acts.py`다.

<a id="magic"></a>

## 마법 — 어느 순간에 어디가 위험한가

### 7. 눈보라의 낙하와 착지를 나눠 본다

[![디아블로 II 원작, 레저렉션 기술 알파와 피드백 반영 뒤의 눈보라를 차례로 보여 주는 무음 GIF](aaa/d2r/blizzard.gif)](aaa/d2r/blizzard.gif)

[레저렉션 기술 알파 피드백](https://news.blizzard.com/en-us/article/23695734/technical-alpha-learnings)의 *VFX Updates* 중 눈보라다. 로컬 GIF는 768×432, 총 200장이다. **아래 번호는 0부터 센 표본**이다. 세 장면의 시전 시각을 동기화한 비교가 아니다.

| 프레임 | 화면 표기 | 눈으로 확인할 부분 |
|---|---|---|
| 35 | Diablo II | 푸른 알갱이가 굵은 세로 줄 여러 개로 읽힌다. |
| 80, 100 | Technical Alpha | 희고 가느다란 끝과 바닥에 퍼지는 푸른 얼룩을 나눠 본다. |
| 144, 170, 190 | After Feedback | 처음 휘어진 줄기에서 굵은 얼음 머리와 뒤에 끌리는 가루로 시선이 옮겨 간다. |

**현재.** `BlizzardArt.cs`의 3D 경로는 결정과 파편, 착지 자리의 서리와 짧은 빛을 따로 그린다. 3D 결정이 없을 때는 원화 경로도 있다.

**시험.** 한 결정의 낙하 끝만 굵게 하고 뒤쪽 가루의 폭은 유지한다. 화면에 여러 줄이 겹쳐도 다음 착지점을 짚을 수 있는지 본다. 바닥을 통째로 파랗게 만들거나 벽까지 피해 영역처럼 보이게 하지 않는다.

### 8. 냉기 고리와 피격 상태의 수명을 분리한다

[![서리 고리는 바닥에 놓이고 푸른 냉기 상태는 고리 밖 몬스터 몸에도 남는다](aaa/d2r/cold.jpg)](aaa/d2r/cold.jpg)

**관찰.** [레저렉션의 *Monster Targets*](https://news.blizzard.com/en-us/article/23695734/technical-alpha-learnings) 그림에서 흰 테두리는 바닥을 따라 눕고 푸른색은 적의 몸을 따라 선다. 따뜻한 횃불이 남아 있어 방 전체 조명과 피격 상태도 구분된다. 한 장으로 피해 지속 시간은 알 수 없다.

**현재.** `FrostNovaArt.cs`는 판정 고리가 사라진 뒤에도 서리와 가시를 남긴다. [2026-12-28 측정](spell-effects.md#compare)에서 프로스트 노바는 발사 0.62초 뒤 가장 밝았다.

**시험.** 발사 직후 짧은 빛, 진행 중인 앞선, 끝난 뒤의 무광 서리로 나눠 본다. 먼저 잔류 서리의 밝기만 낮춘다. 얼어붙은 적 옆을 다른 적이 통과할 때 지금 맞는 대상과 이미 맞은 대상을 구별할 수 있는지 본다. 적 장판 예고를 겹쳐도 경계가 이어져야 한다.

<a id="lightning"></a>

### 9. 번개의 흰 심과 방 전체 섬광을 따로 조절한다

**제작진 설명.** [레저렉션의 *Lightning*](https://news.blizzard.com/en-us/article/23695734/technical-alpha-learnings)은 줄기 자체를 희고 굵게 수정했다. [디아블로 IV의 *Casting and Receiving Light*](https://news.blizzard.com/en-us/article/23746639/diablo-iv-quarterly-updatedecember-2021)는 등불에 물드는 먼지와 어둠 속에서도 읽혀야 할 발광부를 구별한다.

**현재.** [기존 실측](spell-effects.md#compare)에서 체인 라이트닝을 쏘면 가장 변화가 적은 구석도 밝기가 14 올랐다. 조사 시점 `FxSystem.FlashProfile`의 `chain_lightning`은 세기 0.90, 반경 배율 1.0이다. `LightningCastRibbon.cs`가 정한 경로와 `LightningArcs.Trace`의 심·번짐은 따로 조정할 수 있다.

**시험.** [시전 자료실](spell-benchmark.html)에서 `Arc`와 `Chain Lightning`을 찾는다. 우리 게임에서는 같은 표적 배치로 ① 현행 ② 섬광 세기만 낮춘 판 ③ 필요하면 반경도 좁힌 판을 비교한다. 화면 구석의 밝기 변화와 첫 적→둘째 적의 연결을 따로 본다. 줄기가 약해졌을 때만 심의 폭을 조정한다. 앞으로 자라는 번개에 벼락용 나뭇가지를 붙였던 방식은 `LightningArcs.cs`에 남은 기존 피드백을 확인한다.

### 10. 불덩이는 맞은 자리를 빨리 드러낸다

**제작진 설명.** [포스포큰의 마법 제작기](https://blog.playstation.com/2022/11/03/how-forspokens-combat-works-and-why-it-looks-so-magical/)는 에너지가 물질로 변했다가 다시 에너지로 흩어지는 순서를 공유한다. *Burst Shot*은 파편 방향으로 범위를 보여 주고 *Cataract*는 강화 시 물이 어는 과정까지 따로 만들었다. [디아블로 IV의 *Dynamic Player Skills*](https://news.blizzard.com/en-us/article/23746639/diablo-iv-quarterly-updatedecember-2021)는 강화 폭에 따라 입자 발생량과 속도, 발광, 색을 개별 조절한다.

**현재.** `FireballArt.cs`와 `VolumeFireArt.cs`가 비행·섬광·파편을 나눠 그린다. [기존 실측](spell-effects.md#compare)에서 파이어 볼이 맞은 적을 가린 시간은 약 0.35초다. 밝기 정점의 지속 시간 0.45초와 구별한다.

**시험.** [시전 자료실](spell-benchmark.html)의 `Fireball`과 나란히 본다. 착탄 때 불핵을 짧게 남기고 가운데부터 비우며 불티는 바깥으로 보낸다. 기존 제안의 착탄 후 0.08초를 첫 시험값으로 쓴다. 기본·강화 양쪽에서 적이 다음 공격을 준비하는 첫 자세가 보이는지, 남은 불티가 지속 피해로 오인되는지 본다. 강화판은 먼저 바깥 파편 수만 바꿔 비교한다.

<a id="test"></a>

## 다음 작업에서 비교하는 순서

- **장면 고정.** 방·시드·해상도·배율·위치·방향·장비·주문 레벨을 함께 적는다. 납골당과 밝은 야외에서 기본 화면을 각각 남긴다. 이전 [시전 측정법](spell-effects.md)과 비교할 때는 화면의 같은 영역과 밝기 기준을 쓴다.
- **시간 고정.** 발사와 착탄 중 기준 사건을 하나 정한다. 판정 직전·첫 적중·판정 종료·잔상 소멸까지 실제 게임 틱과 화면 프레임을 구분한다. 이전 자료의 초 단위를 다른 게임의 수치에 그대로 대입하지 않는다.
- **겹침 확인.** 단독 장면을 본 뒤 문지기 기사와 주문, 장판이 겹치는 장면을 본다. 출구·내 발·적 무기 끝·피해 경계를 차례로 짚는다. 확대 화면에서만 보이는 차이면 실제 전투에서 개선됐다고 기록하지 않는다.
- **결과 기록.** 같은 조건의 변경 전후 그림과 재생 구간, 채택·보류 이유를 남긴다. 입자나 광원을 늘렸으면 녹화를 끈 상태에서도 프레임 시간을 비교한다.

구현 위치는 저장소의 [렌더러](../../src/DiabloDefenceRemastered/Rendering/), [셰이더](../../src/DiabloDefenceRemastered/Shaders/), [동작 표](../../src/DiabloDefenceRemastered.Core/Art/)에서 위 파일명으로 찾는다. 제안에 적은 시각·밝기는 게임 규칙이나 합격 기준이 아니다.

<a id="sources"></a>

## 그림 출처

블리자드 공식 제작 글에서 공개한 개발 중 자료다. 비교용으로 파일 이름만 바꿨다. 각 행은 위의 제작 글과 원본 파일로 연결한다. 고스트 오브 쓰시마·호라이즌 포비든 웨스트·포스포큰은 해당 절의 제작진 글을 참고했다. 이 세 작품의 그림은 로컬에 포함하지 않았다.

| 장면 | 로컬 파일 | 공식 글 | 원본 |
|---|---|---|---|
| 계단 | [d4-stairs.png](aaa/d4-stairs.png) | [디아블로 IV 환경](https://news.blizzard.com/en-gb/article/23788294/diablo-iv-quarterly-updatemarch-2022) | [PNG](https://bnetcmsus-a.akamaihd.net/cms/page_media/Q2KNX7GITZJY1647903393236.png) |
| 시장 | [d4-market.png](aaa/d4-market.png) | [디아블로 IV 환경](https://news.blizzard.com/en-gb/article/23788294/diablo-iv-quarterly-updatemarch-2022) | [PNG](https://bnetcmsus-a.akamaihd.net/cms/page_media/3WN8QKB14MMC1647903396312.png) |
| 폐허 | [d4-ruins.png](aaa/d4-ruins.png) | [디아블로 IV 환경](https://news.blizzard.com/en-gb/article/23788294/diablo-iv-quarterly-updatemarch-2022) | [PNG](https://bnetcmsus-a.akamaihd.net/cms/page_media/2YLH08QZVZBR1647903395891.png) |
| 몸통과 다리 | [d4-monster.png](aaa/d4-monster.png) | [디아블로 IV 캐릭터](https://news.blizzard.com/en-us/article/23665024/diablo-iv-quarterly-updatejune-2021) | [PNG](https://bnetcmsus-a.akamaihd.net/cms/page_media/dr/DRSN9NOOFI5Q1624919152804.png) |
| 눈과 이빨 | [d4-eyes.png](aaa/d4-eyes.png) | [디아블로 IV 캐릭터](https://news.blizzard.com/en-us/article/23665024/diablo-iv-quarterly-updatejune-2021) | [PNG](https://bnetcmsus-a.akamaihd.net/cms/page_media/u6/U6KU47XUVJQ11624990756765.png) |
| 등각 장비 | [armor/d4-isometric.png](aaa/armor/d4-isometric.png) | [디아블로 IV 캐릭터](https://news.blizzard.com/en-us/article/23665024/diablo-iv-quarterly-updatejune-2021) | [PNG](https://bnetcmsus-a.akamaihd.net/cms/page_media/WBSKKYGCFGNE1624659275581.png) |
| 두건과 어깨 | [armor/d4-hood.png](aaa/armor/d4-hood.png) | [디아블로 IV 캐릭터](https://news.blizzard.com/en-us/article/23665024/diablo-iv-quarterly-updatejune-2021) | [PNG](https://bnetcmsus-a.akamaihd.net/cms/page_media/N382DIRBQSFS1624659274722.png) |
| 눈보라 3판 비교 | [d2r/blizzard.gif](aaa/d2r/blizzard.gif) | [레저렉션 기술 알파](https://news.blizzard.com/en-us/article/23695734/technical-alpha-learnings) | [GIF](https://bnetcmsus-a.akamaihd.net/cms/page_media/u0/U0KD62TQ313G1625775069834.gif) |
| 냉기와 대상 | [d2r/cold.jpg](aaa/d2r/cold.jpg) | [레저렉션 기술 알파](https://news.blizzard.com/en-us/article/23695734/technical-alpha-learnings) | [JPG](https://bnetcmsus-a.akamaihd.net/cms/page_media/PYLQZJ73QZ2I1625769795272.jpg) |
