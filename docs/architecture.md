# Diablo Defence Remastered — 설계서 (Architecture)

**코드 구조·형식·알고리즘**을 정하고 그 이유를 적는다. 규칙과 수치는 `docs/gdd.md`(기획서)가 정하고, 여기서는 그것을 어디에 어떻게 담는지만 정한다.

- **이 문서와 코드가 다르면 코드가 정본이다.** 코드 조각은 시그니처 수준이고 이름은 바뀌었을 수 있다. 기획서와 다르게 해석한 곳은 그 자리에 `[해석]`으로 표시하고 12.1에 모았다.
- **지운 절**: 11절(구현 작업 묶음)과 13절(리뷰·변경 반영, 구현 기록), 머리말의 판별 변경 기록(v0.1~v0.9.4)은 지난 기록이라 2026-12-25에 지웠다.
  본문의 "11.x"·"13.x"·"WP…"는 그 기록을 가리킨다. 다만 검증 규칙 번호 "13.5-숫자"와 앞에 "기획"이 붙은 것은 기획서의 절이다. 옛 내용은 `git show 859a847:docs/architecture.md`로 본다. 다른 절 번호는 당기지 않았다.
- **아직 옛 계획이 섞여 있다**: 액트 2(지하묘지)·직업 넷·헬파이어 스테이지·자동 무기는 만들지 않았거나 없앴다. 지금 들어 있는 것은 기획서 14.1을 본다.
- 이 문서에서 **"시야"**는 주인공 시야(안개)만 뜻한다. 카메라가 보는 사각형은 **화면 사각형**(`World.ViewRect`), 길찾기의 선분 검사(`HasClearLine`)는 **길 트임**이라 부른다(4.5).

처음 요구사항(`docs/brief.md`)에 답하는 자리:

| 요구 | 답 | 절 |
|---|---|---|
| 몬스터 종류를 늘리기 쉽게 | 새 적 = JSON 정의 하나(`extends`로 변형). 모든 적 정의를 자동으로 돌려 보는 시험이 있다 | 6.13 |
| 원작 자원 쓰기 | 가져오기 도구가 사용자 PC의 `Assets/`에 쓰고 저장소에는 넣지 않는다. 자원 파일이 없어도 Core 시험은 돈다 | 1.4·4.2·6.3·6.11·6.15·7.5·7.6·7.9 |
| 시야와 안개 | 시야는 시뮬레이션 상태(`VisibilityField`)라 같은 씨앗이면 같고, 그리기는 읽기만 한다 | 4.11·6.5·6.11·7.10·8.2 |
| 방 구조 | 한 판 = 액트, 액트 = 방 순번 표, **방 하나 = `World` 하나**. 빌드와 기록은 `RunState`로 넘긴다. 씨앗은 방 맵·들어오는 문·출구 수·보상 후보만 고른다 | 3.6·6.11·6.12·6.18·8 |
| 직업 | 직업 = 정의 파일 하나(`Data/heroes/<id>.json`). 지금은 `sorcerer` 하나다 | 6.16 |
| 헬파이어 자원 | MPQ마다 묶음 하나. 없으면 그 묶음을 `requires`로 단 정의만 꺼진다 | 1.4·6.11·6.17 |
| 그림 AI 확대 | 가져오기 도구의 선택 기능이고 기본은 원본 픽셀이다. 시뮬레이션은 그림 배율을 모른다 | 1.4·7.1·7.5 |

## 0. 핵심 결정 한눈에

| 주제 | 결정 |
|---|---|
| 프로젝트 | `Core`(그래픽·소리 재생 없는 순수 로직: 데이터·타일 배치 풀기·길찾기·시뮬레이션·틱 누적기·소리 고르기 규칙) / 게임(MonoGame: 렌더·소리 재생·입력·화면·앱) / 테스트(Core 만 참조) / 가져오기 도구(`tools/DiabloAssetImporter`: Core + MPQ 읽기)와 그 시험 |
| 자원 | 원작 디아블로 1(`diabdat.mpq`)의 몬스터·주인공·마법·타일·소리·음악은 가져오기 도구가 `Assets/d1/` 에 뽑는다(가져오기 표에 적은 것만, 결정적, 캐시). 원작 exe PNG 는 아이콘·획득물·타이틀·로고·커서에만. 자원이 없으면 빌드는 DDR0001, 실행은 안내 화면, 시험은 자원 대조만 건너뜀 |
| 헬파이어 묶음 (v0.6) | 같은 폴더의 `hellfire`·`hfmonk`·`hfmusic`·`hfvoice` MPQ = 콘텐츠 묶음 넷(`ContentBundle`). 가져오기 표 항목에 `bundle`, 정의(적·스테이지·직업·무기·음악)에 `requires`. MPQ 가 없으면 그 묶음만 건너뛰고(종료 코드 0) manifest 에 적음 → 시작 검사가 그 묶음 정의를 "꺼짐" 으로 세고 그 스테이지·직업 카드를 어둡게. 시뮬레이션은 묶음 유무를 모른다(6.17) |
| 직업 (v0.6) | `HeroClassDef`(6.16): 그림 묶음·몸 반경·능력치 덮어쓰기·시작 무기·특성·`requires`. `rules.hero` = 공통 규칙 + 기본 능력치 + 고른 직업 ID. 월드는 `World.HeroClass` 하나를 받는다. MVP = `sorcerer` 하나 |
| 맵 배치 (v0.6) | 넓은 방 + 안쪽 방: 둘레 테두리·문 + 조각 놓기(`at`·`line`·**`grid`** 블록, 둘레에 겹치는 **`over_border`**) + `open_center`·방 기준점 `room_*`. 갇힌 바닥 칸은 길 검사 오류, 큰 적(26·34)은 모든 방 기준점까지 길. 포위·소환·지점 예고 자리는 길 거리 ≤ 직선 × 1.5(4.10) |
| 판 구조 (v0.7) | 판(`RunState`) → 액트(= `StageDef`, 방 순번 표·방 맵 풀·문 보상·`next_act`) → 방(`RoomPlan` → **방마다 새 `World`**). 방 흐름 들어옴 → 생존 → 정리 → 보상 → 문 은 새 단계 `SimPhase.RoomFlow` 의 상태 기계(`World.Room`). 판 흐름은 `RunPlanner`(순수, `(씨앗, 액트, 순번)` 마다 따로), 방 사이 이동은 Core `RunSession` 이 빌드(`IHeroCarry`)를 넘겨 다음 `World` 를 만든다. 난이도는 방 시계로 정한 **난이도 분 t**(3.6). v0.8: 방 맵 = (맵, 원판/거울판) 쌍, 시간 효과·허리띠·`단련`·성소 대가도 짐, 액트 보스 방 문 단계에서 **계단 저장**(`RunSnapshot`, 불러오면 지움) |
| AI 확대 (v0.8) | 가져오기 `--upscale realesrgan-x4plus`(기본 끔): 사용자 PC 의 Real-ESRGAN ncnn-vulkan(해시 확인)으로 타일·벽·칸 폭 160 이상 몬스터를 4배 → 2배로 줄여 씀. 없거나 실패하면 원본 픽셀(종료 코드 6·manifest). 그림 배율은 메타 `scale`, 월드 렌더 타깃은 배율만큼(1920×1080). 확대 결과는 GPU 마다 바이트가 다를 수 있어 manifest 에 도구·모델 해시만 적는다 |
| 개체 모델 | 범용 ECS 를 쓰지 않는다. **종류별 풀(EntityStore) + 고정 순서 시스템**. 개체 클래스는 `partial` 이고 묶음마다 자기 필드 조각을 가진다(11.2). 적의 다양성은 상속이 아니라 **행동 부품(전략) 조합** |
| 데이터 | `Data/**/*.json`(경로 서수 정렬로 읽음), 한 파일에 여러 종류를 담을 수 있음(적 + 그 적의 투사체). `extends` 로 변형 정의. 로딩 때 오류를 모두 모아 보여 줌. 게임 정의는 가져오기가 만든 파일 이름만 알고 원작 경로는 모른다 |
| 좌표 | 월드 = 등각 아레나 그림의 **화면 픽셀**(실수). 하위 타일 ↔ 월드는 `IsoMath` 한 곳. 화면 어느 방향이든 같은 속도(4.1) |
| 루프 | 고정 60Hz 틱 + 보간 렌더. 모든 시간(메뉴·연출·표시 이펙트·흔들림 포함)은 틱으로 센다 → `--seed` 재현, 캡처 시각 정확, 같은 명령이면 같은 PNG |
| 길찾기 | 16px 격자(외곽 상자 전체, 마름모 밖은 맵 밖) + 장애물까지 거리(clearance) 장. 무리 = 몸 크기 2등급 플로우 필드, 보스·중간 보스 = A*(이진 힙, 8방향, 코너 자르기 금지, 끈 당기기). 적 부품은 **이동 의도**만 내고 길은 내비가 정한다 |
| 충돌 | **저장소의 타일 배치 + 타일 성질 표**에서 만든 평행사변형이 정본(가져오기 도구가 원작 SOL 과 대조). 정확한 도형 밀어내기 + 원-원 해소(겹친 점은 결정적 방향), 이웃 질의는 32px 공간 해시 |
| 시야 (v0.5) | Core `VisibilityField`: **하위 타일 칸** 단위, 주인공 칸 중심 → 칸 중심 정수 선분이 시야 막힘 칸(성질 표 대문자, 원작 SOL bit1)을 지나지 않으면 보임, 반경 = 주인공 빛 반경, 두 줄 벽은 같은 메가타일의 벽 칸이 함께 보임. 주인공 칸·반경이 바뀐 틱에 다시 계산(`BeginTick`), 가 본 칸 비트맵. 질의 `IsClearlyVisible`(몸 위 끝까지 화면 안)을 원거리·돌진 규칙이 쓴다. 그리기는 이것을 읽어 안개(보임·기억·검정)를 빛 지도에 합친다(값은 알파 채널, 7.10) |
| 렌더 | 960×540 월드 렌더 타깃 → 정수배 점 확대 후 선형 축소(레터박스). 바닥은 구운 조각 텍스처, 뒷둘레 벽은 바닥 바로 뒤·앞둘레 턱은 유닛 뒤 단계, 안쪽 벽 기둥만 유닛과 y 정렬, 주인공을 가리는 벽은 반투명. 원작 시트는 (그림 묶음 × 변종)마다 모든 동작 프레임을 잘라 한 페이지에 묶은 아틀라스, TRN 변종은 파일. 빛은 곱하기 빛 지도 |
| 소리 | 시뮬레이션은 소리를 모르고 신호(`CueEvent`)·표시 이벤트만 낸다. 게임 `AudioSystem` 이 연결 표(`sound_bindings`)로 소리를 고르고 동시 재생 제한·우선순위를 적용한다(7.9). 소리 길이는 자원 색인에서 읽어 무음·소리 켬이 같은 수를 센다. 개발 옵션 실행은 OpenAL 을 출력 없는 장치(`ALSOFT_DRIVERS=null`)로 열고 기본 무음 |
| 검증 | `--autoplay --seed --capture --capture-at --quit-after --stage --room --map --hero --autoplay-visit --autoplay-player --debug-nav --preview --log-ticks --log-hash --check --stress --exit-on-result --mute --sound --sound-device --reveal`. 창을 앞으로 끌어오지 않고, 개발 옵션 실행은 사용자 저장 파일을 **읽지도 쓰지도 않으며** 스피커로 소리를 내지 않는다(`--sound-device default` 를 줄 때만, 사용자 동의) |

---

## 1. 솔루션·폴더 구조

### 1.1 트리

```
DiabloDefenceRemastered/
├─ DiabloDefenceRemastered.sln      Core·게임·시험·가져오기 도구·도구 시험
├─ global.json                      SDK 9.0.306, rollForward latestFeature
├─ Directory.Build.props            net9.0, Nullable enable(nullable 경고 = 오류), ImplicitUsings, LangVersion latest, Deterministic
├─ docs/  README.md  .gitignore  .gitattributes
├─ tools/
│  ├─ BalanceRun/                   화면 없이 액트 1 판을 여럿 돌려 방별 표를 내는 콘솔(Core 만 참조, 2026-12-25)
│  ├─ import-all.ps1                원작 exe PNG + diabdat 가져오기를 한 명령으로 (1.4)
│  ├─ import-assets.ps1             원작 exe PNG 49장(Windows PowerShell 5.1, 그대로 둔다)
│  └─ DiabloAssetImporter/          가져오기 도구(.NET 9 콘솔, War3Net.IO.Mpq + Core)                                  (WP0)
│     ├─ Program.cs  Mpq/  Formats/(CL2·CEL·PAL·TRN·MIN·TIL·SOL·WAV 해석)  Bake/(시트·아틀라스·아레나·미니맵·아이콘·소리)
│     ├─ Output/(PNG 쓰기·manifest·캐시·소리 색인)  Audit/(저장소에 원작 자원이 섞였는지 대조)
│     └─ Table/                      가져오기 표 JSON 9개(v0.8: + upscale.json — AI 확대 모델·허용 해시·범위. 원작 경로·TRN·칸 폭·쓸 프레임·그림자 알파·타일셋 원본 경로 → 만들 파일 이름. 원작 바이트 없음, 1.4)
├─ src/
│  ├─ DiabloDefenceRemastered.Core/            클래스 라이브러리. MonoGame 참조 없음
│  │  ├─ Common/        EntityId, EntityStore<T>, Pool<T>, SimRandom, StableHash, FacingMath(방향→열)·Compass, Rgb, Int2, RectI, MathX,
│  │  │                 AnimClock(클립·프레임·이벤트 프레임), CameraMath(ViewRect), TickAccumulator(누적기·틱 상한·캡처 멈춤)
│  │  ├─ Defs/          정의 record (SpriteDef, TilesetDef, MapDef, EnemyDef, WeaponDef, SoundDef, HeroClassDef(v0.6) …), DefRef<T>, StatKey, EnemyStatKey,
│  │  │                 ContentBundle(v0.6 — 헬파이어 묶음 이름)
│  │  ├─ Data/
│  │  │  ├─ Registry/   PartRegistry, PartKind, IPartFactory, IDataValidator, ValidationContext, DataError, GameDefs   (계약, WP1)
│  │  │  │              StageReach(스테이지에서 나올 수 있는 적, 6.14)                                       (v0.6.1 계약 WP1d, 소유 WP4)
│  │  │  ├─ Json/       DefJson(공용 STJ 옵션: snake_case·주석·Disallow), 공용 변환기(Vector2·TileCoord·Rgb·RectI)    (계약, WP1b)
│  │  │  └─ Loading/    DataLoader, JsonMerge(extends·*_add·*_patch·페이즈 풀기), 나머지 변환기, 공통 검증 규칙     (WP7)
│  │  ├─ Map/           IsoMath(하위 타일 ↔ 월드), TileCoord, MapDataReader(tilesets·maps 만 읽기), ArenaLayout(배치 → 메가타일 격자),
│  │  │                 ArenaGrid(하위 타일 막힘·둘레 표시), ResolvedMap(입구·기준점·시작 = 월드 px)                  (계약, WP1b)
│  │  │                 GateZones(문 틈 칸·맞은편 문), MapArea(걸을 넓이), RoomMapRules(작은 방 검사 상수)              (v0.7 계약·구현 WP1e)
│  │  │                 MapMirror(거울판 MapDef — 짝 표로 다시 깖)                                                   (v0.8 계약·구현 WP1f)
│  │  ├─ Assets/        AssetFormat(판 번호), AssetManifest, ImportTable(가져오기 표 9개 모양·만들 이름 목록 — v0.8 UpscaleTable), SpriteMeta,
│  │  │                 ArenaArt(arena.json·바닥 조각 이름 규칙), SoundIndex(소리 길이)                                (계약, WP1b)
│  │  │                 ContentAvailability(있는 묶음 → 꺼진 스테이지·직업, 6.17)                                       (계약·구현 WP1d)
│  │  │                 DefAssetNames(정의 → 파일·주인 D, 13.5-10·시작 검사)                                   (v0.6.1 계약 WP1d, 본문 WP7)
│  │  ├─ Geometry/      Shape(원·사각형·다각형), 부호 거리, 밀어내기, 선분 판정
│  │  ├─ Nav/           ArenaCollision(막힘 → 평행사변형), NavGrid, ClearanceField, FlowField, AStar, BinaryHeap, PathSmoother,
│  │  │                 Navigator, PlacementResolver, NavConst, Validation/(길 검사)
│  │  ├─ Spatial/       SpatialHash(ISpatialQuery 구현), ObstacleIndex
│  │  ├─ Modules/       GameModules(모듈 목록 — 조립 뿌리, Sim/ 밖이라 Core.Audio 를 알아도 됨)              (계약, WP1·WP1b)
│  │  ├─ Sim/
│  │  │  ├─ World.cs  Simulation.cs  StageStepper.cs
│  │  │  ├─ Contracts/  시스템 계약·틱 이벤트·표시 이벤트(신호 포함)·명령·피해 요청·이동 의도·질의 인터페이스·모듈
│  │  │  ├─ Core/       BeginTickSystem, EndTickSystem
│  │  │  ├─ Entities/   Enemy, Hero, Projectile, Hazard, Telegraph, Pickup 의 공통 조각(partial, WP1)
│  │  │  ├─ Movement/   이동 의도 → 조향·적분·충돌 해소, Enemy.Nav.cs(조각), Invariants/(불변식 계측)
│  │  │  ├─ Hero/  Combat/  Weapons/  Projectiles/  Hazards/  Pickups/  Progression/
│  │  │  ├─ Visibility/ VisibilityField(주인공 시야·가 본 칸, 4.11), FogMath(안개 알파·칸 바뀜, 7.10)        (계약·구현 WP1c, 그 뒤 VisibilityField 는 WP2·FogMath 는 WP5)
│  │  │  ├─ Enemies/    EnemySystem, 생애 상태, Parts/(행동 부품·적 동작), Ranks/(등급·접두사, 지금은 자료 없음), Buffs/
│  │  │  ├─ Director/   생성 누적기, 방 이벤트(t → 방 시계), 상한 정리, 생성 출처·우선순위
│  │  │  ├─ Run/        (v0.7) RunSeeds, RunPlanner(판 흐름 결정), RoomEvents(이벤트 → 방 시계), RoomFlow·RoomFlowSystem(방 흐름 상태 기계),
│  │  │  │              RunState·RunSession(방마다 World 만들기·빌드 넘기기), v0.8: RewardSpot·RunSnapshot(계단 저장)·RoomStartLimits   (계약·구현 WP1e·WP1f, 그 뒤 WP4)
│  │  │  └─ Autoplay/   자동 조작 정책(이동·카드 고르기·v0.7: 정리·보상 집기·문 고르기)
│  │  ├─ Audio/         AudioModule(소리 연결 표 검사기), SoundMixer(동시 재생·우선순위 고르기, 순수 로직) — Sim 은 이 폴더를 쓰지 않는다  (WP8)
│  │  ├─ Art/           ArtModule(시트 메타·PNG 크기 검사기), PngHeader
│  │  ├─ Dev/           DevOptions 파서, TickProfiler, StateHasher(--log-hash)
│  │  └─ Save/          SaveData 모델·직렬화(파일 위치는 게임 쪽)
│  └─ DiabloDefenceRemastered/                 실행 파일. MonoGame.Framework.DesktopGL 3.8.6, FontStashSharp.MonoGame 1.6.2
│     ├─ Program.cs  GameApp.cs
│     ├─ App/
│     │  ├─ Contracts/  IScene, IAutoplayDriver, SceneStack, RenderContext, InputFrame, AppServices(+ IArtServices, IAudioServices)   (계약, WP1·WP1b)
│     │  └─ FrameLoop(TickAccumulator 사용), DevRunner(캡처·종료·감시), AssetCheck, SaveStore, Log, WindowControl   (WP7)
│     ├─ Assets/        git 제외. 뿌리 = 원작 exe PNG 49장·커서, d1/ = 가져오기 도구 출력(1.4)
│     ├─ Data/          정의 JSON (git 포함)
│     ├─ Loading/       TextureStore(아틀라스·변종·색 키, 액트별 미리 읽기 — v0.7: 방 맵 풀 전부), CursorLoader(.cur), FontProvider
│     ├─ Rendering/     RenderServices, VirtualScreen, Camera, WorldRenderer, ArenaRenderer(바닥 조각·벽 기둥·가림), Layers, SpriteDraw,
│     │                 Lighting, FogRenderer(안개, 7.10), FxSystem(표시 이펙트), CorpseLayer, DamageNumbers, DebugNavOverlay
│     ├─ Audio/         AudioServices(연결 파일), AudioSystem(신호 → 소리), SoundBank(WAV 읽기), MusicPlayer(페이드·덕킹)
│     ├─ Input/         KeyboardMouseSource, InputMap
│     ├─ Scenes/        SceneFactory, Title, Play(방 이동 어두워짐 포함), Result, DataError, Preview, Overlays/(LevelUp — 마법서·성소 보상 창 겸함, Chest, Pause, Settings), AutoplayDriver
│     │                 (v0.7: StageSelect 없앰 — 액트는 판 안에서 이어진다, 8.1)
│     │                 (직업 단계: HeroSelect — 8.1)
│     └─ UI/            UiCanvas, Widgets, Hud, Minimap, Theme
└─ tests/
   ├─ DiabloDefenceRemastered.Tests/           xunit.v3. Core 만 참조
   │  ├─ TestKit/       TestWorldBuilder, BruteForceSpatial, StraightNav, TestDefs(작은 타일셋·맵 포함), TestCategories
   │  ├─ Fixtures/      data/(로더 시험용 작은·고장 난 JSON), variants/(코드 없이 만든 변형 적), perf_scenario.json
   │  └─ Common/ Data/ Map/ Assets/ Geometry/ Nav/ Visibility/ Spatial/ Movement/ Invariants/ Combat/ Weapons/ Hero/ Progression/
   │     Enemies/ Director/ Audio/ Art/ Dev/ Save/ Sim/
   └─ DiabloAssetImporter.Tests/               xunit.v3. 가져오기 도구만 참조. 작은 바이트(CL2·TIL·SOL·WAV)와 시험이 만든 작은 MPQ 로 — 원작 자원 없이 돈다.
                                               바이트는 시험 코드의 인코더가 만든다(원본에서 잘라 낸 바이트를 픽스처로 넣지 않는다, R24)
```

- 저장소 뿌리에 남아 있던 `DiabloDefenceRemastered/obj/` 는 WP1 이 정리했다. 실제 프로젝트는 `src/`·`tools/`·`tests/` 아래에만 둔다.

### 1.2 왜 Core 를 별도 프로젝트로 나누나

- 길찾기·전투 계산·데이터 검증뿐 아니라 **시뮬레이션 전체**를 Core 에 둔다. 그래서 테스트가 그래픽 장치 없이 한 판을 통째로 돌릴 수 있다
  (결정성 검사, 성능 측정, 행동 부품 시험). 같은 프로젝트 안 폴더로만 나누면 실수로 `Microsoft.Xna.Framework` 를 쓰는 것을 막을 수 없다.
- Core 는 벡터로 `System.Numerics.Vector2` 를 쓴다. 게임 쪽은 그리기 직전에만 MonoGame `Vector2` 로 바꾼다(확장 메서드 하나 `ToXna()`).
- 애니메이션 **시계**(어느 클립의 몇 번째 프레임인지)는 시뮬레이션 상태다. 타격 프레임·발사 프레임이 게임 규칙이기 때문이다(원작의 "그리기 안에서 상태가 바뀜" 문제를 끊는다).
  텍스처·그리기는 게임 쪽만 안다. Core 는 시트의 **칸 크기·방향 수·프레임 수·프레임 시간**만 정의로 안다.
- **타일 배치 풀기와 충돌도 Core 다**(`Map/`, `Nav/ArenaCollision`): 저장소의 배치 데이터와 타일 성질 표만으로 충돌 도형을 만들므로 길 검사·내비 시험·시나리오가 자원 없이 돈다.
  가져오기 도구도 같은 `ArenaLayout.Expand` 를 불러 그림을 굽는다 → 그림을 구운 배치와 충돌을 만든 배치가 같은 코드에서 나온다.
  정의 JSON 을 읽는 길도 하나다: 도구와 게임 로더(WP7)가 모두 Core `Map/MapDataReader` 로 `tilesets`·`maps` 를 읽는다(1.4) → 같은 저장소면 `LayoutHash` 가 같다.
- **소리 고르기 규칙(동시 재생 상한·우선순위)도 Core `Audio/` 의 순수 로직**이라 시험이 돈다. 시뮬레이션(`Sim/`)은 `Audio/` 를 쓰지 않는다 — 소리를 켜든 끄든 같은 씨앗이면 같은 결과다(7.9).
- 가져오기 표의 모양과 "표가 만드는 파일 이름 목록"(`Assets/ImportTable`)도 Core 에 둔다. 도구와 시험(13.5-10, 정의가 가리키는 이름 ⊂ 표가 만드는 이름)이 같은 코드를 쓴다.

### 1.3 프로젝트 설정

| 프로젝트 | 종류 | 참조 | 비고 |
|---|---|---|---|
| `DiabloDefenceRemastered.Core` | `net9.0` 라이브러리 | (없음, BCL 의 System.Text.Json 만) | `InternalsVisibleTo` 테스트 |
| `DiabloDefenceRemastered` | `net9.0` WinExe | Core, MonoGame.Framework.DesktopGL 3.8.6, FontStashSharp.MonoGame 1.6.2 | MGCB 없음. 두 `Vector2` 가 함께 보이므로 `XnaVector2` 별칭(csproj `Using`)으로 XNA 쪽을 쓴다 |
| `DiabloDefenceRemastered.Tests` | `net9.0` **xunit.v3** 3.1.0, `OutputType Exe` | Core, `xunit.v3`, `xunit.runner.visualstudio` 3.x, `Microsoft.NET.Test.Sdk` | 게임 프로젝트·도구는 참조하지 않는다. 동적 건너뛰기는 `Assert.Skip` |
| `DiabloAssetImporter` (`tools/`) | `net9.0` Exe | Core, `War3Net.IO.Mpq` 6.0.3(MIT) — 전이 의존: `War3Net.Common`(MIT), `System.Drawing.Common` 6.0.0(MIT, Windows 전용), `SharpZipLib` 1.4.2(MIT), `System.IO.Hashing`(MIT) | MonoGame 없음. 그림은 직접 쓰는 PNG 쓰기(ImageSharp 안 씀, 시제품과 같음). sln 에 넣어 같이 빌드. 전이 의존과 라이선스는 README 제3자 고지에도 적는다(WP0) |
| `DiabloAssetImporter.Tests` | `net9.0` xunit.v3, `OutputType Exe` | 도구 | 합성 바이트만. 원작 자원 없이 돈다 |

- **Assets**: 게임 csproj 가 `$(DdrAssetDir)\**\*`(README.md·`d1\.cache\**`·`d1\import.log` 제외)를 출력 폴더 `Assets\` 로 폴더 그대로 복사한다(`PreserveNewest`).
  `DdrAssetDir` 기본 = 프로젝트의 `Assets`(WP1 이 둔 속성), `SkipAssetCheck` 기본 `false`.
  - 아무 적·주인공도 안 쓰는 옛 리마스터 그림(주인공 아홉 벌과 `zombie`·`skelaxe`·`skelbow`·`skelsd`·`sking`, 765MB)은 csproj 의 `UnusedArt` 로 뺀다. 원본은 자원 폴더에 그대로 있다.
    리마스터 그림이 없으면 오류 없이 `d1\` 의 원작 1배 그림으로 읽히므로, 적이나 주인공이 이 그림을 다시 쓰면 `UnusedArtTests` 가 실패한다.
  - 빌드 전 대상 `CheckAssets` 가 `$(DdrAssetDir)\d1\manifest.json` 또는 `$(DdrAssetDir)\TITLE.png` 가 없으면
    `error DDR0001: 자원이 없다. tools\import-all.ps1 -Diabdat <diabdat.mpq> -Exe <DiabloDefence.exe> 로 채운다 (README 참고)` 로 멈춘다.
    v0.2 의 확인 파일 `Dungeon1.png` 는 더 쓰지 않는다(계약 변경, WP1b). `-p:SkipAssetCheck=true` 로 건너뛸 수 있다(CI).
  - 빌드는 manifest 가 **있는지만** 본다. 판 번호·파일 목록 대조는 실행 시작 때(1.4 끝, WP7 `AssetCheck`) — MSBuild 안에서 JSON 을 읽지 않으려고.
  - 원본 `$(DdrAssetDir)\d1\manifest.json` 이 없으면 빌드는 **출력 폴더의 `Assets\d1\manifest.json` 을 지운다**(`SkipAssetCheck` 여도). 가져오기가 중간에 실패해 원본 manifest 가 없어진 뒤
    `PreserveNewest` 복사가 새 파일만 덮고 옛 manifest 를 남겨, 섞인 자원으로 뜨는 일을 막는다. 남은 섞임은 시작 검사의 파일 크기 대조(1.4 끝)가 잡는다.
  - 게임 빌드는 가져오기 표(`tools\DiabloAssetImporter\Table\*.json`)도 출력 `ImportTable\` 로 복사한다. 시작 검사가 그 해시를 manifest 의 표 해시와 비교한다(1.4 끝).
  - 복사 양은 수백 MB 가 아니라 백 MB 안팎으로 본다(아틀라스로 잘라 묶은 시트, 1.4·7.5). 출력 폴더를 여러 벌 만들 때 느리면 하드 링크 복사
    (`CreateHardLinksForCopyFilesToOutputDirectoryIfPossible`)를 켠다(R25).
- **Data**: 게임 csproj 가 `Data\**\*.json` 을 출력 `Data\` 로 복사한다. 테스트 csproj 는 같은 파일을 링크로 포함해 출력 `Data\` 로 복사한다
  (`<None Include="..\..\src\DiabloDefenceRemastered\Data\**\*.json" LinkBase="Data" CopyToOutputDirectory="PreserveNewest" />`).
  가져오기 표도 같은 방법으로 출력 `ImportTable\` 에 링크 복사한다(`..\..\tools\DiabloAssetImporter\Table\*.json`, 13.5-10 시험용).
  → 실제 데이터 검증·길 검사·이름 대조 시험이 자원 없이 돈다.
- 테스트는 자원이 있으면 실제 파일도 대조한다(manifest 판, 아틀라스 메타 ↔ 정의, PNG 크기 — 13.5-7). PNG 는 해독하지 않고 IHDR 머리글(앞 24바이트)의 폭·높이만 읽는다(`Core/Art/PngHeader`).
  자원 폴더는 환경 변수 `DDR_ASSETS`(**시험만** 읽는다 — 게임은 읽지 않는다) 또는 저장소 상대 경로 `src/DiabloDefenceRemastered/Assets` 로 찾고, `d1/manifest.json` 이 없으면 그 검사만 `Assert.Skip` 으로 건너뜀 표시한다.
  manifest 가 있어도 형식 판(`AssetFormat.Version`) 또는 표 해시가 저장소 기준과 다르면 `Assert.Skip("자원이 낡았다 — 가져오기를 다시 돌린다")` 로 건너뛴다.
  판이 같을 때만 대조 실패를 실패로 친다 → 코드 회귀와 "다시 가져오기 필요" 가 섞이지 않는다.
- xunit.v3 는 테스트 프로젝트가 실행 파일(`OutputType Exe`)이어야 하고 `xunit.runner.visualstudio` 3.x 가 있어야 `dotnet test` 가 찾는다.
  빠뜨리면 "테스트 0개" 로 조용히 통과하므로 완료 기준에 "발견된 테스트 수 > 0" 을 넣는다.
- 테스트 분류(`[Trait("Category", …)]`): 기본(표시 없음, 전체 30초 안 목표), `Scenario`(긴 한 판), `Perf`(Release 측정), `Integration`(모든 묶음 등록이 필요한 것, 통합 때 기본으로 옮김).
  느린 분류는 환경 변수 `DDR_RUN`(예: `Scenario,Perf`)에 그 이름이 없으면 `Assert.Skip` 으로 건너뜀 표시한다 → 옵션 없는 `dotnet test` 가 늘 빠르다.
  골라 돌릴 때는 `DDR_RUN=Perf` 와 `--filter Category=Perf` 를 같이 쓴다.
- 공통 빌드 설정(WP1 이 정함): `global.json` `rollForward: latestFeature`, `Directory.Build.props` 에서 nullable 경고를 오류로(`WarningsAsErrors` 에 `nullable`), `Deterministic`.
- CI(나중): `dotnet test tests/DiabloDefenceRemastered.Tests` 와 `dotnet test tests/DiabloAssetImporter.Tests` 는 자원 없이 끝난다. sln 전체 빌드는 `-p:SkipAssetCheck=true`.

### 1.4 자원 가져오기 도구 `tools/DiabloAssetImporter` (WP0, 사용자 요구 10, 기획 19절)

**실행** — 사용자가 클론 뒤 한 번. 창을 띄우지 않고, 원본 폴더는 읽기만 한다.

```powershell
# 두 원본을 한 명령으로: 원작 exe PNG(import-assets.ps1) → diabdat(도구)
powershell -ExecutionPolicy Bypass -File tools\import-all.ps1 -Diabdat "<…>\diabdat.mpq" -Exe "<…>\DiabloDefence.exe" [-Hellfire "<폴더>"] [-SkipBundles "<묶음,…|all>"] [-Upscale realesrgan-x4plus] [-UpscaleBin "<폴더>"] [-UpscaleGpu <n>]   # v0.6.1·v0.8: 도구 옵션을 그대로 넘김

# 도구만
dotnet run --project tools/DiabloAssetImporter -c Release -- import --diabdat <diabdat.mpq> [--out <Assets 폴더>] [--force] [--jobs <n>] [--hellfire <폴더>] [--skip-bundles <묶음,…|all>]
                                                                [--upscale <모델>] [--upscale-bin <폴더>] [--upscale-gpu <n>]   # v0.8 AI 확대(아래 "AI 확대"), 기본 끔
dotnet run --project tools/DiabloAssetImporter -- upscaler-check [--upscale-bin <폴더>] [--upscale-gpu <n>]   # v0.8: 확대 도구 해시·Vulkan 런타임 확인 + 임시 폴더에서 작은 그림 한 장을 변환해 장치 줄을 보임(Assets 는 안 만듦, v0.8.1)
dotnet run --project tools/DiabloAssetImporter -- verify [--out <Assets 폴더>]           # manifest 와 파일 해시만 대조
dotnet run --project tools/DiabloAssetImporter -- probe tiles --diabdat <…> --tileset l1 --tiles 1,2,15   # 성질 표(6.11)를 쓸 때 SOL 보기
dotnet run --project tools/DiabloAssetImporter -- contact --diabdat <…> --out <저장소 밖 폴더>           # 사람이 눈으로 볼 견본 PNG
dotnet run --project tools/DiabloAssetImporter -- audit [--out <Assets 폴더>]   # git 이 추적하는 파일에 원작 자원이 섞였는지 대조(R24)
```

- `--diabdat` 가 없으면 흔한 설치 위치 몇 곳(목록은 도구 코드)을 찾아보고, 못 찾으면 "경로를 `--diabdat` 로 준다" 는 문장과 종료 코드 2 로 끝난다(입력을 기다리지 않는다).
- `--out` 기본값은 현재 폴더가 아니라 **저장소 뿌리 기준**이다: 도구가 현재 폴더에서 위로 올라가며 `DiabloDefenceRemastered.sln` 을 찾아 `<뿌리>\src\DiabloDefenceRemastered\Assets` 로 정한다.
  못 찾으면 "`--out` 을 준다" 와 종료 코드 2(다른 폴더에서 `dotnet run --project …` 로 돌려 엉뚱한 곳에 쓰고 성공처럼 끝나는 일을 막는다).
- **출력 경로 검사**(R24): `import`·`contact`·`probe` 의 출력 폴더가 git 작업 트리 안이면 `git check-ignore -q <폴더>/x.png` 로 무시되는 곳인지 보고, 무시되지 않으면 종료 코드 2 로 거절한다.
  git 을 찾을 수 없으면 작업 트리 안은 `src\DiabloDefenceRemastered\Assets\` 아래만 허용한다. 견본·캡처는 저장소 밖(스크래치·임시 폴더)에 두는 것이 원칙이다.
- `audit`: `git ls-files` 의 파일마다 SHA-256 을 manifest 의 출력 해시, 그리고 표가 가리키는 원본 항목 바이트의 해시와 대조하고, 확장자 목록(`*.mpq *.cl2 *.cel *.pal *.trn *.min *.til *.sol *.dun *.amp *.wav`)과
  `Assets/d1/**` 도 본다. 하나라도 걸리면 그 목록과 종료 코드 4. 원본이 없으면 출력 해시와 확장자만 본다. 원작 그림이 든 캡처 PNG(바이트가 출력과 다름)는 이 검사로 못 잡으므로 규칙으로 막는다(R24).
  **v0.6.1 방 배열 대조(13.5-22)**: 원본이 있으면 알려진 L1·L2 방 DUN(경로 목록은 가져오기 표 `Table/tilesets.json` 의 타일셋 항목 `audit_dun` — 타일셋 `dir` 기준 파일 이름만, 예 l1 의 `rnd6.dun`·`banner1.dun`·`banner2.dun`·`skngdo.dun`, 단계 3 의 l2 에 `blind1.dun`·`blind2.dun`·`bonecha1.dun`·`bonecha2.dun` 등 — 목록은 WP0 이 원본 목록으로 확인.
  v0.7.1: 작은 방 맵이 생기며 대조할 맵이 늘었다 — **맵이 본뜬 원작 방은 반드시 목록에 넣는다**: 맵 JSON 첫머리 주석 `// 본뜬 원작 방: <dun>, …` 과 `audit_dun` 이 맞는지 자원 없이 시험한다, 6.14 13.5-22)을 **메모리에서만** 읽어(내용을 출력·저장하지 않음),
  저장소 `Data/maps/*.json` 을 펼친 메가타일 격자(`MapDataReader` → `ArenaLayout.Expand`)와 4×4 창마다 비교한다. 두 쪽 모두 바닥 번호(그 타일셋 `floor`)와 DUN 의 0 을 "바닥" 하나로 본 뒤, 16칸이 모두 같고 그 창에 바닥 아닌 칸이 **8개 이상**이면
  `maps/cathedral_arena.json (mx,my): rnd6.dun (x,y) 와 4×4 배열이 같다` 와 종료 코드 4. 바닥 아닌 칸 8개 기준은 "벽 모서리 하나(Γ + 두 벽 = 7칸)" 같은 어느 방에나 생기는 모양을 거르려는 시험 상수다 — WP0 이 실제 배치에서 거짓 실패가 없는지 보고 고친다.
  DUN 형식은 부록 A.3 끝. "원작 방을 본뜬다" 의 뜻은 6.11 "원작 방 본뜨기"·R24.
- 원본은 `FileAccess.Read`·`FileShare.Read` 로만 연다. 원본 폴더에 캐시·로그를 만들지 않는다.
- **기본 내용은 `diabdat.mpq` 에만 기댄다**(기획 19.2). `devilutionx.mpq` 는 열지 않는다. 헬파이어 MPQ 는 v0.6 에 정식 자원이 됐지만(기획 19.4) **표에서 `bundle` 을 단 항목만** 거기서 찾는다 — 아래 "헬파이어 묶음".

**헬파이어 묶음** (v0.6, 사용자 결정 H, 기획 19.4)

- 묶음 넷 = MPQ 넷: `hellfire`(`hellfire.mpq`), `hfmonk`(`hfmonk.mpq`), `hfmusic`(`hfmusic.mpq`), `hfvoice`(`hfvoice.mpq`). 이름은 Core `Defs/ContentBundle`(열거형, JSON 은 소문자 이름) 하나다.
- **찾기**: `--hellfire <폴더>` 의 기본값은 `--diabdat` 파일이 있는 폴더다(v0.5 까지는 "줄 때만"). 그 폴더에서 네 이름을 대소문자 무관으로 찾는다(`HELLFIRE.MPQ`).
  `--skip-bundles <묶음,…>`(또는 `all`)은 있어도 열지 않는다 — 이 PC(네 MPQ 가 다 있음)에서 "헬파이어 없는 PC" 를 재현하는 검증용이다.
- **없는 MPQ = 그 묶음 건너뛰기**(실패 아님, 종료 코드 0): 그 묶음 항목을 만들지 않고 manifest 의 `skipped_bundles` 에 `{ "bundle", "mpq", "reason" }` 로 적고 끝 보고에 한 줄.
  `reason` = `"없음"` | `"--skip-bundles"` | (v0.6.1) `"열 수 없음"` | `"판 다름: <빠진 원본 경로 목록>"`.
- **쓸 수 없는 묶음 MPQ도 그 묶음만 건너뛴다**(v0.6.1 — v0.6 은 종료 코드 2·3 이었다): `--hellfire` 기본값이 diabdat 폴더라 사용자가 고르지 않은 묶음 MPQ 도 저절로 열린다.
  그 MPQ 가 깨져 열리지 않거나(`열 수 없음`), 판이 달라 그 묶음 표 항목의 원본 파일이 하나라도 없으면(`판 다름`) 그 묶음 **전체**를 건너뛰고 기본 항목은 그대로 만든다 — 종료 코드 0, 끝 보고 맨 끝에
  `경고: 헬파이어 묶음 hfmusic 을 건너뜀 — hfmusic.mpq 를 열 수 없음` 꼴로 묶음마다 한 줄(사용자가 "기본 내용까지 자원 없음" 이 되지 않게 — 기획 19.4 "없으면 그 내용만 꺼진다").
  판이 다른 MPQ 를 "없음" 으로 덮지 않는다는 v0.6 의 뜻은 `reason` 에 빠진 파일 목록을 남기는 것으로 지킨다. 원본 찾는 순서(아래)에서 `prefer` 로만 쓰는 묶음(`hfvoice`)이 쓸 수 없으면 그 묶음만 건너뛰고 다음 순서로 찾는다.
  **실패로 남기는 경우**: `diabdat.mpq` 를 못 찾거나 못 엶(2), 기본 항목의 원본 파일이 없음(3), 그리고 사용자가 `--hellfire <폴더>` 를 **직접 준** 실행에서 묶음 MPQ 가 열리지 않거나(2) 파일이 빠짐(3) — 직접 고른 것은 조용히 넘기지 않는다.
  이 두 실패의 문구 끝에 우회 명령 한 줄을 붙인다: `헬파이어 없이 가져오려면: … --skip-bundles hellfire`(`import-all.ps1` 이면 `-SkipBundles hellfire`).
- **한 묶음은 전부 있거나 전부 없다**(기획 19.4): 묶음 항목 일부만 만들어지는 경우는 없다(위 규칙 — 쓸 수 없으면 통째로 건너뜀).
- **타일셋 묶음과 맵**(v0.6.1): 맵 정의에는 `requires` 를 두지 않는다(`MapDataReader` 가 모르는 속성 오류). 맵 그림(`arena.json`·`floor_*`·`columns.*`·`minimap.png`)의 묶음은 **그 맵이 쓰는 타일셋의 표 항목 `bundle`** 이다.
  타일셋 항목의 묶음을 건너뛰면 그 타일셋을 쓰는 맵 굽기도 건너뛴다(manifest 에 그 맵 그림이 없다 — 시작 검사가 `ImportTable.OutputBundles(arenas)` 로 "꺼짐" 으로 센다, 1.4 끝).
- **원본 찾는 순서**(항목 하나의 원본 경로마다): 항목의 `prefer` 묶음 MPQ(있으면, 적힌 순서) → `diabdat.mpq` → 항목 `bundle` 의 MPQ. 처음 찾은 곳의 바이트를 쓴다.
  - 기본 항목(`bundle` 없음)은 diabdat 만 본다. 그림·기본 소리는 diabdat 먼저(기존 규칙, 부록 A.1).
  - 펠트윈·스컬윙·본 데몬은 그림이 diabdat 에 있어도 표 항목에 `"bundle": "hellfire"` 를 단다 — 판단 기준은 내용이다(기획 19.4). 그래서 hellfire.mpq 가 없으면 그림도 만들지 않는다.
    (v0.6.1 사실 바로잡음) 소리는 펠트윈만 hellfire 에 있고(`newsfx\ftwin`), 스컬윙·본 데몬의 원작 소리 묶음(`demskel\demskl`)은 원본 어디에도 없다(조사 0/8) — 두 적은 WP10 에서 헬파이어 소리를 빌려 단다.
  - 수도사 목소리·헬파이어 대사처럼 같은 이름이 16비트(hfvoice)와 8비트(hfmonk·hellfire)에 다 있으면 `"bundle": "hfmonk", "prefer": ["hfvoice"]` — 출력 이름은 하나(`d1/sound/…`)이고 어느 MPQ 에서 왔는지는 manifest 의 파일 줄 `sources` 가 안다.
- `hfvoice` 는 **원본 우선순위에만 쓰는 묶음**이다: 정의의 `requires` 에 쓰지 않는다(13.5-20 오류). 없으면 8비트판으로 같은 이름이 만들어져 꺼지는 내용이 없다.
- 헬파이어 층 경로는 `nlevels\l5data\…`·`nlevels\l6data\…` 다(실행 파일 문자열의 `Levels/L5Data/…` 로는 없다 — 부록 A.1).
- MVP 표에는 묶음 항목이 아직 없다(기획 19.4 — MVP 내용은 헬파이어를 쓰지 않음). 도구 시험이 합성 MPQ 로 "묶음 MPQ 없음 → 건너뜀·manifest 기록", "`--skip-bundles`", "있는 MPQ 에 파일 없음 → 그 묶음만 건너뜀(`판 다름`)·`--hellfire` 직접 지정이면 3",
  "깨진 묶음 MPQ → `열 수 없음`", "`prefer` 순서", "타일셋 묶음 건너뜀 → 그 맵 굽기 건너뜀" 을 본다(10.1 `Pipeline`). 실제 묶음 MPQ 의 항목이 War3Net 으로 읽히는지는 `RealMpq` 가 이 PC 에서 본다(10.1, v0.6.1).

**구성**: `Mpq/`(War3Net 감싸기, 여러 MPQ 우선순위 — diabdat 먼저), `Formats/`(순수 해석기: 스프라이트 CL2·CEL, 레벨 CEL 조각, MIN, TIL, SOL, PAL, TRN, WAV),
`Bake/`(시트 잘라 묶기, 아레나 바닥·기둥, 미니맵, 아이콘, 소리 변환), `Output/`(PNG 쓰기, 임시 파일 → 바꿔치기, manifest, 캐시, 소리 색인), `Audit/`.
형식 규칙은 **부록 A**(조사 문서·시제품 `d1conv`·`d1map` 이 확인한 것을 저장소로 옮긴 것)가 정본이다. 조사 문서와 시제품은 세션 임시 폴더에 있어 사라질 수 있으므로 WP0 은 부록 A 와 이 절만 보고 만들 수 있어야 한다.
시제품 코드는 참고만 하고 WP0 이 새로 쓴다(시제품은 우리가 쓴 코드지만 DevilutionX 소스에서 읽은 식이 섞여 있다 — 식은 부록 A 의 사실 요약으로 옮기고 코드는 옮기지 않는다, R24).

**MPQ 읽기와 스레드** — War3Net 의 `MpqArchive`·`MpqStream` 은 아카이브 하나의 기반 스트림을 `Seek`·`Read` 로 같이 쓰므로 여러 스레드가 동시에 읽으면 바이트가 섞인다.
원본 항목 읽기(복호·압축 풀기)는 **주 스레드에서 차례로** 해서 `byte[]` 로 넘기고, `--jobs` 병렬은 해독·굽기·PNG 압축에만 쓴다. 캐시 키의 "입력 원본 항목 바이트 해시" 도 주 스레드가 읽은 바이트로 만든다.

**가져오기 표** `tools/DiabloAssetImporter/Table/*.json` 9개(v0.8: `upscale.json` 을 더함 — 아래 "AI 확대") — 모양은 Core `Assets/ImportTable` 의 record 다. Core 가 표 전체를 **엄격하게**(모르는 속성 오류, 6.1 과 같은 STJ 옵션) 읽고,
도구는 그 record 를 그대로 쓴다(도구가 따로 파싱하지 않는다). 13.5-10 시험은 같은 record 로 "만들 이름 목록" 을 만든다. 표는 WP0 소유다.

```json
// Table/monsters.json — 표 머리 값은 항목 기본값, 항목·동작이 덮어쓴다
{ "palette": "levels\\l1data\\l1.pal", "shadow_alpha": 0.5,
  "monsters": [
    { "out": "d1/monsters/zombie", "cl2": "monsters\\zombie\\zombie{a}.cl2", "width": 128,
      "actions": { "idle": "n", "walk": "w", "attack": "a", "special": "s", "die": "d" },
      "variants": { "": null, "bluered": "monsters\\zombie\\bluered.trn", "grey": "monsters\\zombie\\grey.trn",
                    "yellow": "monsters\\zombie\\yellow.trn", "eth": "monsters\\monsters\\eth.trn" } } ] }

// Table/hero.json — 동작 값은 글자 하나 또는 객체 { "file", "cl2", "width", "frames", "shadow_alpha" } (덮어쓰기)
{ "palette": "levels\\l1data\\l1.pal", "shadow_alpha": 0.5,
  "hero": [
    { "out": "d1/hero/slt", "cl2": "plrgfx\\sorceror\\slt\\slt{a}.cl2", "width": 96,
      "actions": { "idle": "as", "walk": "aw", "attack": { "file": "at", "width": 128 },
                   "cast_fire": { "file": "fm", "width": 128 }, "cast_lightning": { "file": "lm", "width": 128 },
                   "cast_magic": { "file": "qm", "width": 128 },
                   "die": { "cl2": "plrgfx\\sorceror\\sln\\slndt.cl2", "width": 128 } },
      "variants": { "": null } },
    // (직업 단계 예, v0.6) 수도사: 묶음 hfmonk, 칸 폭이 동작마다 다름, 죽기는 자기 벌(맨손 벌에서 빌리지 않음 — 공통 규칙으로 두지 않는다)
    { "out": "d1/hero/mlt", "cl2": "plrgfx\\monk\\mlt\\mlt{a}.cl2", "width": 112, "bundle": "hfmonk",
      "actions": { "idle": "as", "walk": "aw", "attack": { "file": "at", "width": 130 },
                   "cast_fire": { "file": "fm", "width": 114 }, "cast_lightning": { "file": "lm", "width": 114 },
                   "cast_magic": { "file": "qm", "width": 114 }, "die": { "file": "dt", "width": 160 } } } ] }

// Table/missiles.json — shadow_alpha 를 적은 항목만 색인 0 을 그림자로 바꾼다(firerun·guard 처럼 그림자가 있는 것). 없으면 색인 0 도 그냥 색
{ "palette": "levels\\l1data\\l1.pal",
  "missiles": [
    { "out": "d1/missiles/fireba",   "cl2": "missiles\\fireba{d}.cl2", "dirs": 16, "width": 96 },
    { "out": "d1/missiles/arrows",   "cl2": "missiles\\arrows.cl2", "frames_are_dirs": 16, "width": 96 },
    { "out": "d1/missiles/firewal2", "cl2": "missiles\\firewal2.cl2", "width": 128, "frames": [1, 11] },
    { "out": "d1/missiles/firerun",  "cl2": "missiles\\firerun{d}.cl2", "dirs": 8, "width": 128, "shadow_alpha": 0.5 } ] }

// Table/icons.json — 아이콘 = 그림 프레임 한 장 이상을 겹친 size×size(v0.9.1: 56×56 — 원작 마법 아이콘 칸 그대로). layers 는 그리는 순서
// v0.9.1(코드 9128cc9): 무기 아이콘은 cel 항목(ctrlpan\spelicon.cel 의 칸, 1부터 — 파이어볼 12·매직 미사일 39·비전 구체 42). cl2·cel 중 하나만
{ "size": 56, "background": [16, 12, 10],          // "palette"(선택) — 없으면 missiles.json 의 palette
  "icons": [
    { "out": "d1/icons/fireball", "cel": "ctrlpan\\spelicon.cel", "width": 56, "layers": [ { "frame": 12 } ] },
    // 아래는 cl2 항목 모양(v0.9 까지의 무기 아이콘 — 투사체 프레임을 겹쳐 굽기). 지금 표에는 없다
    { "out": "d1/icons/multishot", "cl2": "missiles\\arrows.cl2", "frames_are_dirs": 16, "width": 96,
      "layers": [ { "dir": 3, "frame": 1, "offset": [-6, 4] }, { "dir": 4, "frame": 1 }, { "dir": 5, "frame": 1, "offset": [6, 4] } ] } ] }

// Table/sounds.json — {키} 는 vars 의 값마다 펼친다. 출력 = "d1/sound/" + 원작 경로 소문자·'/'
{ "sounds": [
    { "path": "sfx\\misc\\cbolt.wav" },
    { "path": "monsters\\zombie\\zombie{k}{i}.wav", "vars": { "k": ["a", "h", "d", "s"], "i": ["1", "2"] } },
    // (v0.6 예) 같은 이름이 hfvoice(16비트)·hfmonk(8비트)에 있음 → hfvoice 먼저
    { "path": "sfx\\monk\\monk{i}.wav", "vars": { "i": ["69", "69b", "71"] }, "bundle": "hfmonk", "prefer": ["hfvoice"] } ] }

// Table/music.json — 현재 음악은 모두 OwnAssets에 있다.
{ "music": [] }

// Table/exe.json — 원작 exe PNG 49장·커서의 이름(이름 대조용, 그림 없음)
{ "files": [ "TITLE.png", "LOGO.png", "Gold.png", "DIInop.cur" ] }

// Table/tilesets.json — 타일셋 원본 정보(도구만 씀). 게임 정의 Data/tilesets(6.11)의 id 와 같은 키
{ "tilesets": [
    { "id": "l1", "dir": "levels\\l1data", "cel": "l1.cel", "min": "l1.min", "til": "l1.til", "sol": "l1.sol",
      "pieces_per_subtile": 10, "palettes": { "l1_1": "l1_1.pal", "l1_2": "l1_2.pal" },
      "audit_dun": ["rnd6.dun", "banner1.dun", "banner2.dun", "skngdo.dun"],   // v0.6.1: audit 의 방 배열 대조(13.5-22)만 읽음 — 메모리에서만
      "overlay": { "cel": "l1s.cel",                       // 출처: DevilutionX 참고(아치 덧그림 번호표, 부록 A.5)
                   "frames": { "1": [11, 70, 320, 210, 340, 417], "2": [10, 248, 324, 343, 330, 420],
                               "3": [252], "4": [254], "5": [258], "6": [266] } } },
    // (헬파이어 스테이지 단계 예, v0.6) 지하실 L5 — 경로는 nlevels, 팔레트 하나. 덧그림 번호표는 그 단계에 확인
    { "id": "l5", "dir": "nlevels\\l5data", "cel": "l5.cel", "min": "l5.min", "til": "l5.til", "sol": "l5.sol",
      "pieces_per_subtile": 10, "palettes": { "l5base": "l5base.pal" }, "bundle": "hellfire" } ] }

// Table/upscale.json (v0.8, 사용자 결정 U) — AI 확대의 모델·허용 해시·적용 범위. --upscale 을 주지 않으면 읽기만 하고 쓰지 않는다
{ "models": {
    "realesrgan-x4plus": { "scale": 4,                                   // 모델 배율(실행 파일 -s 값)
      "files": { "realesrgan-ncnn-vulkan.exe": "<sha256>", "vcomp140.dll": "<sha256>",      // --upscale-bin 폴더 기준 상대 경로 → SHA-256.
                 "models/realesrgan-x4plus.param": "<sha256>", "models/realesrgan-x4plus.bin": "<sha256>" } } },   // 값은 WP0 이 공식 릴리스 파일로 채움
  "output_scale": 2,                                                     // 이 가져오기 도구는 모델 결과(4배)를 2배로 줄여 쓴다. 런타임의 별도 4배 마스터 지원은 7.1.
  "apply": { "maps": true, "monsters_min_width": 160 },                  // 첫 값: 맵 그림(바닥 조각·벽 기둥·아치 덧그림) + 칸 폭 160 이상 몬스터. 주인공·마법·아이콘·exe PNG 는 안 함(기획 19.6)
  "include": [], "exclude": [] }                                         // 몬스터 표 항목 out 이름 또는 "tileset:<id>" 로 더하고 뺌(exclude 가 이김)
```

- 공통 필드: `out`(출력 이름, `d1/` 로 시작), 원작 경로 틀(`{a}` = 동작 글자, `{d}` = 방향 파일 1..`dirs`), `width`, `frames`([처음, 끝], 1부터 — 파일이 더 많을 때 쓸 범위),
  `shadow_alpha`(표 머리 → 항목 → 동작 순으로 덮어씀, 없으면 색인 0 을 그대로 검정으로), `variants`(이름 → TRN 경로, `""` = 원색),
  **`bundle`**(v0.6 — v0.5 의 `"optional": true` 를 대신함. 묶음 이름, 없으면 기본 = diabdat. 그 MPQ 가 없으면 항목을 건너뛰고 manifest 에 없다 — 정의가 가리키면 시작 검사가 "꺼짐" 으로 센다, 1.4 끝),
  **`prefer`**(v0.6, 소리·음악 항목 — 원본을 먼저 찾을 묶음 목록, 위 "헬파이어 묶음"). 모든 항목 종류(몬스터·주인공·마법·아이콘·소리·음악·타일셋)가 `bundle` 을 가진다. MVP 표에는 둘 다 없다.
  타일셋 항목의 `bundle` 은 그 타일셋을 쓰는 **맵 그림의 묶음**도 정한다(v0.6.1, 위 "타일셋 묶음과 맵").
  아이콘 `layers` 원소 = `{ "dir", "frame", "offset"?: [x,y], "rotate"?: 도 }`(겹침·회전은 1.4 변환 규칙 "아이콘").
- **칸 폭**: 도구가 파일에서 추정한 폭(32줄 건너뛰기 표, 부록 A.2)을 쓴다. 표의 `width` 는 **대조용**이고, 32줄보다 낮은 프레임처럼 추정이 안 되는 때만 대신 쓴다.
  둘이 다르면 종료 코드 4(`hero/slt cast_fire: 파일 폭 128, 표 96`). 마법사 `slt` 처럼 동작마다 폭이 다르면 동작 객체에 `width` 를 적는다.
  칸 폭을 96·128·160 으로 가정하지 않는다 — 헬파이어는 나크룰 226, 폭발 `ex_red3`·`ex_blu3` 292, 수도사 98~160(동작마다)까지 간다(v0.6, 기획 8.5·4.5).
- 표에 적지 않는 것: 프레임 수·높이(도구가 파일에서 읽는다. 정의의 값과는 게임 시작·시험이 대조 — 6.3), 원작 그림·소리 바이트, DevilutionX `*.tsv`(읽지도 복사하지도 않는다, 기획 19.1).
- **원본에서 온 수치**(R24): 저장소에 들어가는 원본 유래 숫자는 **사실 수치만 손으로** 적는다 — 경로·칸 폭·프레임 범위(이 표), 타일 번호·성질·SOL 보정 칸(6.11),
  아치 덧그림 번호표(위 `overlay`), 동작별 프레임 시간·타격 프레임(그림 묶음 클립, 6.3). DevilutionX 의 파일·표 구조·주석·코드는 옮기지 않는다.
  원작 방 DUN 의 **칸 배열**도 옮기지 않는다(v0.6.1) — 맵 배치는 크기·문 방향·벽 재료만 본뜨고 칸은 우리 조각 이름으로 새로 짠다(6.11 "원작 방 본뜨기", `audit` 가 대조).
  값마다 출처를 JSON 주석으로 남긴다: `// 출처: 원본 확인`(이 PC 의 diabdat 를 읽어 확인) 또는 `// 출처: DevilutionX 참고`(원본 파일에 없는 게임 동작 값). 둘 곳은 위에 적은 한 곳뿐이다.
  JSON 주석은 로더가 버리므로 원문 문자열 시험이 주석이 있는지 본다(6.14 13.5-16, v0.5.1).
  이 범위는 **사용자가 확인했다**(v0.5, 기획 열린 질문 19 닫힘·기획 19.1): DevilutionX(Sustainable Use License) 소스를 보고 안 사실 수치는 출처 주석을 달아 공개 저장소에 손으로 적어도 되고,
  `*.tsv`·코드·DUN 파일 자체와 표 구조·주석은 옮기지 않는다. 그래서 "안 되면 도구가 사용자 PC 에서 추정" 하는 대체 길(v0.4.1 13.6)은 만들지 않는다. 배포할 일이 생기면 다시 정한다(R24).
- 맵 그림은 표에 없다: 도구가 게임 정의 `Data/tilesets/*.json`·`Data/maps/*.json`(6.11)을 **Core `Map/MapDataReader.Read(dataDir)`** 로 읽어 `ArenaLayout.Expand` 로 펼친다.
  `MapDataReader` 는 `tilesets`·`maps` 두 종류만 읽고(다른 종류·부품 등록·다른 묶음의 데이터 오류와 무관), 공용 STJ 옵션·변환기(Core `Data/Json`)를 쓰고, `MapDef.Tileset` 을 ID 로 연결한다.
  결과는 `MapDataResult(Maps, Tilesets, Errors)`, 로더용 오버로드 `Read(IEnumerable<MapDataElement>)`(파일·JSON 경로를 그대로 넘김)가 있다.
  예외: JSON 문법이 깨진 파일과 중복 키가 있는 파일은 두 종류가 있는지 알 수 없어 다른 묶음 파일이어도 오류로 낸다(중복 키는 정의·표 모두 오류, `DefJson.FindDuplicateKey`).
  두 종류는 `extends`·`*_add`·`*_patch` 를 쓰지 않는다(쓰면 오류) → 병합 규칙이 두 벌이 될 일이 없다. 게임 로더(WP7 `DataLoader`)도 이 두 종류는 `MapDataReader` 결과를 그대로 받는다(6.2).

**출력** — `--out` 기본 = 저장소 뿌리의 `src/DiabloDefenceRemastered/Assets`(위 "실행" 의 찾기 규칙). 도구는 그 아래 `d1/` 만 쓴다(원작 exe PNG 는 뿌리, `import-assets.ps1` 이 그대로 쓴다).

```
Assets/
  *.png  DIInop.cur                   원작 exe (import-assets.ps1)
  d1/
    manifest.json                     마지막에 쓴다: 형식 판(AssetFormat.Version), 도구 판(도구·Core 어셈블리 SHA-256), .NET 런타임 판, 원본 크기·SHA-256,
                                      표 해시(Table/*.json 9개를 이름 순으로 이은 바이트의 SHA-256 — v0.8: 8 → 9), 파일마다 경로·크기·SHA-256
                                      (v0.8) `upscale`(확대 요청·결과·도구·모델 해시 — 아래 "AI 확대"), 파일 줄마다 `scale`(그림 배율, 1 이면 적지 않음)
                                      (v0.6) 원본 줄마다 묶음(`bundle`, 기본은 없음), `skipped_bundles`(건너뛴 묶음·MPQ·이유),
                                      파일 줄마다 `bundle`(그 파일을 만든 표 항목의 묶음 — 맵 그림은 타일셋 항목의 묶음)·`sources`(v0.6.1: 바이트를 읽은 MPQ 이름 목록,
                                      서수 정렬 — 고유 몬스터 페이지처럼 CL2 는 hellfire, TRN 은 diabdat 인 출력이 있다. v0.6 의 이름 하나 `source` 를 대신함)
    monsters/zombie.png  zombie@bluered.png  zombie@grey.png …  zombie.json     그림 묶음 한 페이지(모든 동작, 변종마다) + 메타(변종 공통, 6.3)
    hero/slt.png  slt.json            missiles/fireba.png  fireba.json …      icons/fireball.png …
    maps/cathedral_arena/arena.json  floor_<cx>_<cy>.png  columns.png  columns.json  minimap.png       (7.6, 이름 규칙은 아래 "아레나")
    maps/cathedral_arena@m/…          (v0.8) 거울판 그림 — 맵 `mirror: true` 일 때만(6.11 "거울판"), 이름 규칙 같음
    sound/sfx/misc/cbolt.wav  sound/monsters/zombie/zombiea1.wav …  sound/music/dlvla.wav               원작 경로를 소문자·'/' 로 그대로
    sound/index.json                  소리 색인: 파일마다 표본 수·표본율·채널(7.9 고르기가 길이를 안다)
    import.log                        마지막 실행 보고
    .cache/index.json                 건너뛰기 표(빌드 복사·manifest 에서 뺌)
```

- 한 묶음이 4096×4096 한 장에 안 들어가면 동작 단위로 다음 페이지(`zombie_p2.png`, `zombie_p2@bluered.png`)로 넘긴다. 메타의 사각형이 페이지 번호를 가진다(6.3).
  실패하지 않고 넘기지만, 페이지가 늘면 그리기 호출도 는다 — 끝 보고에 2페이지 이상인 묶음을 적는다.

**변환 규칙**

| 대상 | 규칙 |
|---|---|
| 몬스터·주인공 CL2 | 8그룹(방향) 묶음으로 읽는다(마법은 평면 — 그룹 머리가 평면 표로도 읽히는 함정 때문에 종류별로 정해 둔다, 부록 A.2). RLE 투명 → 알파 0, **색인 0(그림자) → 검정 × `shadow_alpha`**(그 항목·동작에 값이 있을 때), 나머지 = TRN(있으면 먼저) → PAL. 프레임은 칸(폭 × 그 동작 최대 높이)에 바닥 맞춤으로 놓는다 |
| 잘라 묶기 | 프레임마다 **알파 > 0 인 픽셀**의 사각형으로 잘라(반투명 그림자도 사각형 안에 남는다 — "불투명 픽셀" 로 자르면 그림자만 조용히 잘린다), **(그림 묶음 × 변종) 하나의 모든 동작**을 한 페이지(가로·세로 ≤ 4096)에 줄 쌓기로 묶는다. 순서 = (동작 이름 서수, 방향, 프레임) 고정. 넘치면 동작 단위로 다음 페이지(위 출력). 변종은 같은 자리에 색만 다르게(TRN 은 투명을 바꾸지 않으므로 사각형이 같다) → 메타 하나를 같이 쓴다. 좀비 묶음 전체 약 630프레임 × 평균 50×70 이면 2048² 안에 든다(어림, WP0 이 잰다) |
| 마법 | 방향 있는 것은 파일 16개(뼈 영혼 8개)를 방향 0..15 로(1번 파일 = 아래 = 방향 0, 시계 방향 — brief 4절 각도 순서와 같다). `arrows` 는 프레임 n → 방향 n−1, 프레임 1개. 방향 없는 것은 방향 1 |
| 주인공 | 직업마다 장비 한 벌(기획 4.5): MVP 는 마법사 `slt` 의 `as`·`aw`·`fm`·`lm`·`qm`, 죽기 `sln\slndt`(기획 4.0). 직업 단계에 전사 `wms`(죽기 `wmn\wmndt`)·도적 `rlb`(`rln\rlndt`)·수도사 `mlt`(죽기 자기 벌 `mltdt`, `hfmonk`), 근접 시작 무기 직업은 공격 `at` 도. 프레임 수는 파일에서 읽는다(전사 `hn`·`mn` 죽기 15처럼 원작 표와 다른 곳이 있다) |
| 아이콘 | 표 `layers` 의 (방향, 프레임)을 차례로 겹쳐(`rotate` 는 가장 가까운 픽셀 회전, `offset` 은 정수 이동) `size`×`size`(v0.9.1: 56×56) 어두운 칸 가운데에 맞춰 줄인다(정수 상자 평균 — 결정적, 기획 5.9). 그림이 칸 안에 들면 줄이지 않고 1:1(원작 마법 아이콘 `spelicon` 56×56). `cel` 항목은 프레임 머리 없는 CEL(부록 A.2)의 프레임 전부를 방향 1개 묶음으로 푼다 |
| 아레나 | `MapDataReader` → `ArenaLayout.Expand`(6.11) → 메가타일 격자 → TIL → MIN(위 단부터 저장 — 뒤집어 읽음) → 레벨 CEL 조각(종류 = MIN 값 비트 12~14, 삼각형 패딩) + 맵 팔레트(`Table/tilesets.json` 의 `palettes`). 바닥 칸(걷기·투사체 막힘이 없는 칸 — 성질 `.`·`L`, 원작 바닥 판정 A.4) → 512×512 바닥 조각, 그 밖의 칸 → 하위 타일 기둥 그림(64×160) 아틀라스(같은 그림은 한 프레임), L1 아치 덧그림(`overlay`), 칸 목록 `arena.json`(Core `Assets/ArenaArt`), 미니맵(외곽 상자 1/16). **바닥 조각 이름 규칙**(자원 없이 계산, Core `ArenaArt.FloorChunks(ArenaGrid, IsoMath)`): 조각 (cx, cy) 는 바닥 칸(`.`·`L`)의 마름모 상자 `[C.x−32, C.x+32) × [C.y−16, C.y+16)` 가 하나라도 `[512cx, 512cx+512) × [512cy, 512cy+512)` 와 겹치면 있다 → `floor_<cx>_<cy>.png`. 픽셀이 모두 투명이어도 규칙이 있다고 하면 쓴다. 자세한 것은 7.6 |
| 성질 대조 | 타일셋의 성질 표(6.11)를 쓰는 메가타일에 대해 원본 SOL 과 비교한다. 비교는 **세 비트만**(v0.5: bit1 추가): bit0(Solid) = 걷기, bit1(BlockLight) = 시야, bit2(BlockMissile) = 투사체 — `sol & 7` 을 6.11 의 글자 하나로 바꿔 표 글자와 같은지 본다(`x` = 걷기·투사체, `X` = 셋 다 …). 다른 비트(Transparent·TransLeft/Right·Trap 128)는 무시한다(바이트를 그대로 비교하면 SOL 159/175/191 같은 벽 조각에서 거짓 실패). 다르면 그 칸이 표의 `sol_known_diffs`(또는 `design_diffs`)에 그 원본 글자로 있어야 하고, 없으면 실패: `타일셋 l1 메가타일 15 하위 칸 0: 표 'X', SOL 'x'(시야 막힘 다름)` |
| 소리 | RIFF 해석. PCM 8비트(부호 없음) → 16비트 `(b − 128) << 8`, 16비트는 그대로. 채널·표본율 그대로, 표준 44바이트 머리로 다시 쓴다(다른 덩어리는 버림). 형식 ≠ PCM, 길이 0 이면 실패. 음악도 같은 함수(이미 16비트) |

**결정론** — 같은 원본 + 같은 표 + 같은 맵·타일셋 정의 + 같은 도구 판 → 같은 바이트.
- PNG 는 도구가 직접 쓴다: RGBA 8비트, 줄 필터 0 고정, `ZLibStream` 압축 수준 고정, `tIME`·글 덩어리 없음. JSON 은 정해진 키 순서·불변 문화·`\n`.
- 작업 목록은 출력 경로 서수 정렬, 묶기 순서 고정, 사전 순회 결과에 기대지 않는다. 원본 읽기는 주 스레드에서 차례로, `--jobs` 병렬은 해독·굽기·PNG 압축에만(작업 하나는 한 스레드) → 결과가 같다.
  (v0.8.1) `--upscale` 을 켜면 확대 대상 작업만 **세 단계**로 나뉜다(아래 "AI 확대" — 병렬 ① 해독·굽기·확대 전 판 → 주 스레드 ② 외부 프로그램(동시에 하나) → 병렬 ③ 줄이기·묶기·PNG). 확대하지 않는 작업은 지금처럼 한 스레드에서 끝까지 간다.
- 확인: 도구 시험(시험이 만든 작은 MPQ 로 두 번 → manifest 같음, `--jobs 1` 과 `--jobs 8` → manifest 같음), WP0 완료 기준(실제 원본으로 두 번 → manifest 같음).
  압축 구현이 .NET 판마다 다를 수 있어 **같은 런타임 판 안에서만** 보장한다(manifest 에 런타임 판을 적는다).
- **예외 — AI 확대 출력**(v0.8): `--upscale` 로 만든 파일(manifest 파일 줄 `scale` ≠ 1)은 같은 바이트를 보장하지 않는다. 외부 실행 파일이 GPU·드라이버마다 다른 부동소수 결과를 낼 수 있어서다.
  그래서 manifest 에는 **도구·모델 파일 해시와 요청·결과**만 적고(아래 "AI 확대"), 위 "두 번 → manifest 같음" 은 확대를 끈 실행에만 요구한다. 확대 출력도 만들어진 뒤에는 캐시가 그대로 다시 쓰므로 같은 PC 의 두 번째 실행은 같다.

**캐시** — 첫 실행은 PNG 압축이 대부분이라 수십 초 안팎으로 본다(WP0 이 재서 이 줄을 고친다).
- `d1/.cache/index.json`: 작업마다 키 = SHA-256(도구 판 + 작업 명세 JSON + 입력 원본 항목 바이트의 해시 + 맵이면 펼친 배치 해시).
  **도구 판 = 도구·Core 어셈블리 파일 바이트의 SHA-256**(사람이 올리는 번호가 아니다. `Deterministic` 빌드라 같은 소스면 같은 값) → `Bake`·`Formats` 를 고치고 번호를 안 올려도 캐시가 옛 출력을 쓰지 않는다.
  `AssetFormat.Version` 은 게임과의 **호환 판정**에만 쓴다(출력 모양·뜻이 바뀌면 올림, 아래).
  키가 같고 출력 파일이 있고 그 해시가 기록과 같으면 다시 만들지 않는다. `--force` 는 캐시를 무시한다. 캐시 적중·미적중 결과 바이트는 같다(시험).
- **굽기 결과가 바뀌는 도구 변경은 `AssetFormat.Version` 을 올린다**(WP0 규칙 — 메타·`arena.json` 모양, 바닥/벽 나눔, 그림자·잘라 내기 규칙). 게임은 도구 바이트를 모르므로 이 번호로만 "도구가 바뀌어 다시 가져와야 함" 을 안다.
  번호를 안 올리는 실수는 맵 쪽이면 `layout_hash`(타일셋 정의 해시 포함, 6.11)가, 표 쪽이면 표 해시가 대부분 잡는다.
- (v0.8) 캐시 키에 **실제로 쓸 확대 방식**을 더한다: 확대하지 않는 작업은 `"원본"`, 확대하는 작업은 (모델 이름, `upscale.json` 의 그 모델 `files` 해시들, `output_scale`, 확대 처리 판). GPU 번호는 넣지 않는다 —
  같은 입력의 확대 결과가 GPU 마다 달라도 한 번 만든 것을 다시 쓴다(다시 만들려면 `--force`, 결과 바이트는 manifest 의 파일 해시가 안다 — 기획 19.6). 되돌아간 실행(아래)의 출력은 `"원본"` 키로만 남아, 다음에 확대가 되면 확대 대상만 다시 만든다.
- (v0.8.1) **확대 중간 캐시** `d1/.cache/upscaled/`: 외부 프로그램이 돌려준 4배 그림을 (확대 전 판 PNG 바이트의 SHA-256 + 위 확대 방식) 키로 남긴다(색 판·알파 판 따로, 만든 때의 `gpu` 를 기록).
  되돌아간 실행에서도 그때까지 **성공한 묶음의 결과는 남긴다** — 그 실행의 출력은 규칙대로 전부 원본이지만, 다음 실행은 남은 판만 돌려 이어서 끝낼 수 있다(진척이 쌓임). 출력 캐시(위)와 따로라 `"원본"` 키 출력과 섞이지 않는다.
  `--force` 는 이 캐시도 무시한다. 새 manifest 에 없는 출력을 지우는 규칙과 무관하게, 키가 더 이상 쓰이지 않는 항목은 실행 끝에 지운다(쓰인 키 목록 밖).

**AI 확대 `--upscale`** (v0.8, 사용자 결정 U — 2026-11-03, 기획 v0.8.2 19.6·brief 요구 16)

사용자가 원작 그림 일부를 Real-ESRGAN 두 모델(일반 `realesrgan-x4plus`, 그림용 `realesrgan-x4plus-anime`)로 4배 확대해 비교했고 일반 모델을 골랐다(타일·큰 몬스터는 좋음, 작은 캐릭터는 얼굴·손이 뭉개짐, 그림자·투명 가장자리는 계단이 남음, 걷기 프레임마다 결과가 조금씩 달라 떨림을 봐야 함).
가져오기의 **선택 기능**이다 — 주지 않으면(기본) 지금까지와 같은 원본 픽셀 출력이고 확대 프로그램을 찾지도 않으며 manifest 의 `upscale` 은 `"status": "off"` 다. 게임에는 켜고 끄는 설정이 없다(가져오기가 만든 그림을 그대로 씀).

- **도구는 받지 않고 찾기만 한다**: 실행 파일·모델은 사용자가 공식 배포처에서 따로 받아 저장소 밖 폴더에 푼다(Real-ESRGAN ncnn-vulkan **v0.2.5.0** Windows 판 — 사용자 시험에 쓴 것, BSD-3-Clause). 도구는 내려받지 않는다(네트워크에 기대지 않음).
  저장소·Assets·도구 출력 어디에도 넣지 않고 배포하지 않으므로 고지 의무는 없다 — README 자원 절에 이름·판·라이선스·받는 곳·풀 폴더 한 단락(WP0).
  폴더는 `--upscale-bin <폴더>`(기획 19.6 의 이름), 기본 `%LOCALAPPDATA%\DiabloDefenceRemastered\realesrgan-ncnn-vulkan\`(저장소 밖).
- **해시 확인 단계**: 시작할 때 `upscale.json` 의 그 모델 `files`(실행 파일·DLL·모델 두 파일) 마다 `--upscale-bin` 기준 파일을 SHA-256 으로 대조한다. 하나라도 없거나 다르면 실행 파일을 **띄우지 않는다**(모르는 실행 파일을 돌리지 않음) — 아래 "되돌아감".
  허용 해시는 WP0 이 공식 배포판 파일에서 받아 표에 적는다(사용자 시험 때 받은 zip 의 SHA-256 `abc02804e17982a3be33675e4d471e91ea374e65b70167abc09e31acb412802d` — 같은 배포판인지 대조용). 새 판으로 바꿀 때는 표만 고친다(표 해시가 바뀌어 게임이 다시 가져오기를 알린다).
  `--upscale <모델>` 의 이름이 표 `models` 에 없으면 입력 오류 **종료 코드 2**(아무것도 만들지 않음 — 되돌아가지 않는다). 지금 표에는 `realesrgan-x4plus` 하나다.
- **Vulkan 런타임 확인**(v0.8.1): 실행 파일(v0.2.5.0)은 `vulkan-1.dll` 을 정적으로 가져온다(사용자 zip 의 PE 가져오기 표로 확인 — `vulkan-1.dll`·`ole32`·`KERNEL32`·`OLEAUT32`·`VCOMP140`). 런타임이 없는 PC 에서 띄우면 프로세스가 `STATUS_DLL_NOT_FOUND`(0xC0000135)로 뜨지 못하고 Windows 오류 창이 사용자 화면을 덮을 수 있다.
  그래서 띄우기 전에 `Environment.SystemDirectory\vulkan-1.dll` 이 있는지 보고, 없으면 띄우지 않고 이유 `Vulkan 런타임 없음` 으로 바로 되돌아간다. 띄울 때는 오류 창이 뜨지 않게 도구 프로세스의 오류 모드(`SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOOPENFILEERRORBOX)` — 자식이 물려받음)를 먼저 정한다(물려받는지는 WP0 이 이 PC 에서 확인 — 안 되면 다른 길을 1.4 에 적음).
  종료 코드 0xC0000135 는 이유 `Vulkan 런타임 없음(0xC0000135)` 으로 옮겨 적는다.
- **띄우는 법**: `Process` 로 직접(셸 없음, `ArgumentList`, `CreateNoWindow`, 표준 입력 닫음, 작업 폴더 = 임시 폴더). 인자 `-i <입력 폴더> -o <출력 폴더> -n <모델> -m <upscale-bin>\models -s 4 -f png`, `--upscale-gpu <n>` 이면 `-g <n>`(없으면 프로그램 기본값).
  `-m` 을 늘 준다(v0.8.1) — 도움말상 기본값이 상대 경로 `models` 라 작업 폴더(임시 폴더)나 다른 자리의 모델을 읽을 수 있다. 절대 경로로 해시를 확인한 모델 파일만 쓰게 한다.
  **묶음으로 나눠 돌린다**(v0.8.1): 확대할 판을 (작업 이름 서수, 판 이름) 순으로 늘어놓고 입력 픽셀 합이 `UpscaleBatchPixels`(도구 상수, 첫 값 16MP — WP0 실측 뒤 고침)를 넘지 않게 끊어 묶음마다 한 번 띄운다(작업마다 띄우지 않음, 동시에 하나).
  **시간 제한은 진행 기준**이다: 출력 폴더의 결과 파일 수가 `UpscaleNoProgress`(첫 값 2분) 동안 하나도 늘지 않으면 그 묶음을 죽이고 실패로 본다(v0.8 의 "한 번에 10분" 은 큰 몬스터 몇 묶음·맵·거울판만으로도 중급 GPU 에서 넘을 수 있어 첫 실행이 늘 되돌아갈 수 있었다).
  메모리 부족 같은 오류 종료는 그 묶음만 `-t 128`(작은 타일)로 한 번 다시 돌린다. 성공한 묶음의 결과는 바로 확대 중간 캐시(위 "캐시")에 넣는다.
  **실패 판정**(묶음마다): 종료 코드 ≠ 0, 진행 없음, 입력 판마다 결과 PNG 가 **없음**(이 프로그램은 그림 하나를 못 읽어도 0 으로 끝날 수 있다 — 결과 파일로만 판정), 결과 크기 ≠ 입력 × 4. 하나라도 걸리면 아래 "되돌아감".
  임시 폴더는 `d1/.cache/tmp/`(git 무시 안, 끝나면 지움 — 원본 바이트가 든 PNG 를 저장소 밖 `%TEMP%` 에 흘리지 않는다).
  끝 보고에 `확대 진척 n/m`(중간 캐시 적중 + 이번에 만든 판 / 필요한 판)과 묶음별 걸린 시간을 적는다. 첫 실행 시간은 WP0 이 이 PC 에서 재서 이 문단의 상수와 기획 19.6 의 "첫 실행 수 분" 을 고친다.
- **적용 범위**(첫 값, `upscale.json` `apply` — 기획 19.6 표): 맵 그림(바닥 조각·벽 기둥·아치 덧그림 — 미니맵 빼고)과 칸 폭 160 이상 몬스터 항목(그 항목의 모든 변종·동작 — 한 그림 묶음 안에서 배율이 섞이지 않게). 어느 묶음이 드는지 끝 보고에 적는다.
  주인공·칸 160 미만 몬스터(얼굴·손이 뭉개짐 — 기획 열린 질문 40), 마법·이펙트·아이콘·물체·UI·원작 exe PNG 는 하지 않는다. `include`·`exclude` 로 항목마다 켜고 끈다 — 몬스터는 표 항목 `out`(`d1/monsters/diablo`), 맵 그림은 `tileset:<id>`(그 타일셋을 쓰는 모든 맵 그림).
  판정 함수는 둘이다(v0.8.1, Core `UpscaleTable` — 순수): `Applies(ImportUnitEntry entry)` = (`include` 에 `out` 이 있거나 칸 폭 ≥ `monsters_min_width`) 이고 `exclude` 에 없음 — **칸 폭은 그 항목 동작들의 가장 넓은 칸 폭**(동작마다 `width` 가 다르면, 한 묶음 안에서 배율이 섞이지 않게 항목 단위로 정함),
  `Applies(string tilesetId)` = (`apply.maps` 이거나 `include` 에 `tileset:<id>`) 이고 `exclude` 에 없음(맵 그림은 표 항목이 아니라 배치에서 나오므로 그 맵의 타일셋 ID 로 판정 — 거울판 `<art>@m` 도 같은 타일셋).
- **대조는 원본 픽셀에서**: 성질 표 ↔ SOL, 칸 폭·프레임 수, `audit` 방 배열(13.5-22)은 모두 확대 전 원본에서 한다. 확대는 해독·굽기 뒤 묶기 전의 마지막 단계다.
- **처리 순서**(그림 하나 — 결정적인 부분은 도구 코드, 색 바이트만 외부 프로그램에 따라 다름):
  ① 원본 픽셀 해독(지금과 같음). 몬스터는 그림자 칸(색인 0)을 **몸과 떼어** 따로 둔다(그림자 마스크).
  ② **투명 칸 색 채우기**: 알파 0 칸의 색을 가장 가까운 불투명 칸 색으로 채운다(바깥으로 **여백 폭(16px) 이상** — v0.8.1: v0.8 의 8px 은 ③ 의 여백보다 좁아 여백 바깥 8px 에 검정이 남았다. 투명 칸의 검정이 가장자리에 번져 검은 테가 생기지 않게).
  ③ **이음매 막기**: 프레임(벽 기둥 하나)마다 원본 16px 여백(② 의 번진 색)을 두고 펼친 판을 만든다 — 이웃 프레임 색이 섞이지 않게. 바닥 조각은 이웃 바닥을 32px 더 구운 판(굽기가 배치에서 바로 그림)을 확대해 가운데만 자른다 — 조각 경계 질감이 이어진다.
  같은 그림 판(바이트가 같은 판)은 한 번만 넣는다(v0.8.1 — 같은 기둥 그림·같은 프레임이 여러 번 나와도 GPU 는 한 번).
  ④ 외부 프로그램으로 색(불투명 RGB)을 4배. **알파는 그림 종류에 따라 둘로 나눈다**(v0.8.1):
  **맵 그림**(바닥 조각·벽 기둥·아치 덧그림)의 알파는 AI 에 넣지 않고 원본 알파를 **2배 점 확대**(최근접)한다 — 바닥 마름모 가장자리와 기둥 경계는 원작에서 정확히 맞물리는 기하 모양이라 AI 알파를 문턱으로 자르면 경계가 ±1px 흔들려 바닥과 벽이 만나는 곳마다 틈·겹침이 생길 수 있다. 점 확대면 7.6 의 "1px 틈·겹침 없음" 이 그대로 선다.
  **몬스터**는 알파를 흑백 그림으로 같은 모델에 따로 4배(기획 19.6 첫 값) 하되, **프레임마다 한 번만**(변종 공통 — TRN 은 투명을 바꾸지 않으므로 알파가 같다) 확대해 모든 변종이 같이 쓴다. 그래서 변종마다 잘린 사각형이 같고 메타 하나를 같이 쓰는 규칙(1.4 변환 규칙 "잘라 묶기")이 선다.
  ⑤ `output_scale` 2 로 줄임: 2×2 상자 평균(정수). 몬스터 알파는 줄인 뒤 **0.5 에서 잘라** 있음·없음으로(계단도 후광도 없는 가장자리 — 기획 열린 질문 42).
  ⑥ **그림자**는 AI 에 넣지 않는다: ① 의 마스크를 도구 코드로 매끈하게 2배(4배 쌍삼차 → 2×2 상자 평균 → 1px 흐림, 고정 소수점 — GPU 와 무관하게 늘 같음), 검정 × 표 `shadow_alpha`(0.5)로 **몸 아래에 깔아 같은 시트에 굽는다**.
  그래서 게임은 그림자를 따로 그리지 않고 지금처럼 시트를 그린다(기획 19.6 이 설계에 맡긴 "판을 도구가 미리 굽을지" — 도구가 굽는다. 게임 쪽 그리기 경로·그리기 호출이 늘지 않음). 확대하지 않는 그림은 지금 그대로다.
  ⑦ 잘라 묶기(지금 규칙 그대로, 사각형·페이지 크기만 2배). 페이지가 4096 을 넘으면 지금처럼 다음 페이지로(끝 보고에 2페이지 이상 묶음).
- **작업 나누기 — 세 단계**(v0.8.1, `--jobs` 와의 관계 — 기획 30절이 넘긴 것): 확대 대상 작업(위 "적용 범위")만 아래처럼 나눈다. 확대하지 않는 작업은 지금처럼 한 스레드에서 끝까지 간다.
  (1) **병렬**(`--jobs`): 작업마다 해독·굽기 → ①~③ 의 확대 전 판(색 판·몬스터 알파 판) → 판마다 확대 중간 캐시 조회. 출력 캐시(위 "캐시")가 적중한 작업은 여기서 끝.
  (2) **주 스레드**: 미적중 판만 모아 같은 판을 한 번으로 줄이고 위 "띄우는 법" 의 묶음 순서로 외부 프로그램을 돌린다(GPU 는 동시에 하나 — `--jobs` 와 무관). 결과는 중간 캐시에.
  (3) **병렬**(`--jobs`): 작업마다 ⑤ 줄이기·알파 자르기·⑥ 그림자 굽기·⑦ 묶기·PNG·출력 캐시 기록.
  (2) 에서 실패하면 (3) 은 확대 대상 작업 **전부**를 확대 없이(맵 그림·몬스터 모두 원본 경로, 출력 캐시 키 `"원본"`) 돈다 — (1) 에서 이미 확대 출력 캐시가 적중한 작업도 원본으로 다시 만든다(일부만 확대된 채로 두지 않음, 아래).
  순서가 (작업 이름 서수, 판 이름)로 고정이라 `--jobs 1` 과 `--jobs 8` 의 외부 프로그램 입력·묶음이 같다.
- **되돌아감**(기획 19.6 — 확대를 못 해도 가져오기는 끝난다): 실행 파일·모델이 없음, 해시 다름, Vulkan 런타임 없음(v0.8.1), 띄울 수 없음·오류 종료(Vulkan 장치 없음 포함)·진행 없음, 결과 파일 없음·크기 틀림 — 어느 것이든 **확대를 모두 버리고** 그 실행의 모든 그림을 원본 픽셀로 만든다.
  일부만 확대된 채로 두지 않는다(바닥 조각 반만 확대된 화면이 되지 않게 — 헬파이어 묶음의 "전부 있거나 전부 없다" 와 같은 뜻). 그래서 manifest 의 `status` 는 `off`·`done`·`fallback` 셋뿐이다.
  끝 보고 맨 끝에 `경고: AI 확대를 하지 못해 원본 픽셀로 만듦 — <이유>` 한 줄, manifest `reason`. **종료 코드 6**(경고와 함께 성공 — Assets 는 온전하고 게임이 돈다. 확대를 원한 사용자·스크립트가 0 과 가른다). `import-all.ps1` 은 0 과 6 을 성공으로, 6 이면 그 경고 줄을 다시 보인다.
- **manifest `upscale`**(Core `AssetManifest.Upscale` = `ManifestUpscale`, v0.8): `{ "status": "off|done|fallback", "model": "realesrgan-x4plus", "tool": "realesrgan-ncnn-vulkan v0.2.5.0", "files": { "<상대 경로>": "<sha256>", … }, "output_scale": 2, "gpu": "default|<n>", "reason": "…" }`.
  확대한 파일의 줄에 `"scale": 2`. 픽셀이 같다는 것은 요구하지 않는다(위 "결정론" 예외 — 파일 크기·해시는 그 PC 의 섞임·깨짐을 보는 시작 검사·`verify` 용이고 PC 사이에 견주는 값이 아니다).
  `gpu` 는 이번 옵션 값이 아니라 **만든 때의 값**이다(v0.8.1 — 중간 캐시가 판마다 기록한 `gpu`. 캐시 적중이면 이번 실행은 GPU 를 돌리지 않았으므로). 판마다 다르면 `"mixed"`. 첫 판은 `default` 또는 번호 문자열.
- **출력 모양**(형식 판 `AssetFormat.Version` 2 → 3, v0.8): 그림 메타(6.3 `SpriteMeta`, 형식 3)에 `scale`(그림 픽셀 / 월드 px — 런타임 1·2·4 지원, 이 가져오기 도구는 1·2 출력, 기본 1). 메타의 `cell`·`rects`·`ox,oy` 는 모두 **그림 픽셀**이고 그리는 쪽이 `scale` 로 나눈다.
  프레임 수·방향·동작은 배율과 무관 — 정의와의 대조(13.5-7)는 칸 크기를 `scale` 로 나눠 본다. 게임 정의(`sprite_set`·`map`·`tileset`)는 확대를 모른다.
  `arena.json` 에 `scale`(형식 2 — 바닥 조각 `512 × scale` 그림 픽셀, `pos` 는 월드 px 그대로), 기둥 아틀라스 메타도 `scale`. 형식 판이 올라가므로 옛 자원은 시작 검사 ① 이 "자원 형식이 낡았다" 로 막는다.
- **시험**(10.1 `Pipeline`, 자원 없이 — 기획 19.6 "가짜 확대 프로그램"). v0.8.1 에 두 겹으로 나눴다:
  **가짜 실행 파일**: 시험이 빌드하는 작은 콘솔 프로그램(`tests/FakeUpscaler` — 최근접 4배, 실제 프로그램과 같은 인자 `-i -o -n -m -s -f -g -t` 를 받음, 환경 변수로 "오류 종료·잠자기(진행 없음)·결과 하나 빼기·크기 틀림·0xC0000135 흉내" 를 고름)로 **`Process` 경로 전체**를 본다 —
  인자 목록·셸 없이 띄우기·`-m` 경로·종료 코드 판정·진행 없음 → 죽이고 실패·`-t 128` 로 한 번 다시·결과 파일 없음 → 실패·묶음 나누기·해시 확인 단계. 시험은 확대 표(허용 해시)를 **주입**한다(도구의 표 읽기가 시험용 `UpscaleTable` 을 받는 내부 진입점 — 가짜 실행 파일의 해시로 바꿔 낌. 실제 `Table/upscale.json` 은 바꾸지 않는다).
  **`IUpscaler` 가짜**(픽셀을 4배로 늘리기만): 처리 ①~⑦ 단위 시험 — 크기·여백·채우기 반경·같은 판 한 번·맵 알파 점 확대(바닥·기둥 경계 줄이 원본 2배와 같음)·몬스터 알파 프레임마다 한 번(변종 사각형 같음)·알파 0.5 자르기·그림자 굽기·메타 `scale`·캐시 키(GPU 를 바꿔도 적중)·**`--jobs 1` = `--jobs 8`**(확대 경로 포함)·**일부 중간 캐시 적중 + 나머지 실패 → 전부 원본**(적중한 판은 중간 캐시에 남음)·다음 실행이 남은 판만 돌림.
  되돌아감(없음·해시 다름·Vulkan 런타임 없음·결과 파일 없음·결과 크기 틀림·진행 없음 → 모두 원본 + 종료 코드 6 + `status: fallback` + 출력 해시가 확대를 끈 실행과 같음), 모르는 모델 → 2, `--upscale` 없으면 확대 프로그램 폴더를 읽지 않음을 본다.
  실제 프로그램은 이 PC 에서 WP0 완료 기준으로 한 번(11.1 WP0 v0.8 — 기획 19.6 확인 항목 ①~⑧ 의 견본을 만듦).
- **`upscaler-check`**(v0.8.1): 해시 확인 + Vulkan 런타임 확인 뒤, 임시 폴더(`d1/.cache/tmp/`)에서 도구가 만든 작은 무늬 그림(원작 바이트 아님, 16×16) 한 장을 변환해 종료 코드·결과 크기와 표준 오류의 장치 줄(GPU 이름)을 보인다. 이 프로그램에는 GPU 목록만 내는 옵션이 없어서다. `--upscale-gpu` 를 주면 그 장치로. Assets 는 만들지 않는다.

**실패와 보고**
- 시작할 때 `d1/manifest.json` 을 먼저 지우고, 표의 모든 항목을 만든 뒤에만 쓴다 → 중간에 실패하면 빌드·실행이 "자원 없음" 으로 본다(반쯤 채운 Assets 로 뜨지 않음, 기획 19.2).
- 파일은 임시 이름으로 쓰고 바꿔치기한다. 새 manifest 에 없는 `d1/` 아래 파일은 지운다(`d1/` 밖은 건드리지 않음).
- 종료 코드: 0 성공(묶음 MPQ 가 없거나 쓸 수 없어 그 묶음을 건너뛴 것 포함 — v0.6.1), 1 처리 안 된 예외, 2 원본을 못 찾음·못 엶(`diabdat.mpq`, 또는 `--hellfire` 로 직접 준 폴더의 열리지 않는 묶음 MPQ),
  3 표에 있는데 원본에 없는 파일(목록 전부 — 기본 항목, 또는 `--hellfire` 로 직접 준 묶음 MPQ), 4 대조 실패(성질 표·프레임 범위·형식, v0.6.1: `audit` 의 DUN 배열 같음 포함),
  (v0.8) 6 성공이지만 요청한 AI 확대를 못 해 원본 픽셀로 만듦(위 "AI 확대 — 되돌아감"). 모르는 확대 모델 이름은 2.
- 끝 보고(표준 출력 + `d1/import.log`): 종류별 만든 수·크기, 캐시 적중 수, 걸린 시간, 없는 파일 목록, 원본 SHA-256, (v0.6) 묶음마다 `만듦`/`건너뜀(이유)` 한 줄,
  (v0.6.1) 쓸 수 없어 건너뛴 묶음은 맨 끝에 `경고:` 줄(위 "헬파이어 묶음") — 종료 코드만 보는 `import-all.ps1` 도 이 줄을 그대로 보인다.
- 캐시 키(v0.6): 원본 항목 바이트 해시가 이미 키에 있으므로 같은 이름을 hfvoice → hfmonk 로 바꿔 읽으면 키가 달라져 다시 만든다. 건너뛴 묶음의 옛 출력은 "새 manifest 에 없는 `d1/` 아래 파일은 지운다" 규칙으로 지워진다.

**원작 exe 가져오기와의 관계** — `tools/import-assets.ps1`(원작 exe PNG 49장)은 그대로 둔다. 리소스 Bitmap 을 되살리려면 Windows PowerShell 5.1(.NET Framework)이 필요해서
.NET 9 도구로 옮기지 않는다. `tools/import-all.ps1` 이 exe → diabdat 순서로 둘을 부른다(사용자가 두 번 실행하지 않게, 기획 19.2). exe PNG 는 정의에서 `source: "grid"`(6.3)이고
패시브 아이콘·획득물·타이틀·로고·커서에만 쓴다(기획 19.3).

**빌드 검사·실행 검사와의 관계**
- 빌드: DDR0001(1.3) — manifest 와 `TITLE.png` 가 있는지만.
- 실행 시작(WP7 `AssetCheck`): manifest 를 읽어 ① `format` ≠ Core `AssetFormat.Version` 이면 "자원 형식이 낡았다(판 a → b). 가져오기를 다시 돌린다",
  ② manifest 의 표 해시 ≠ 출력 `ImportTable\` 로 복사된 표의 해시면 "가져오기 표가 바뀌었다 — 가져오기를 다시 돌린다"(git pull 로 칸 폭·그림자 값이 바뀐 경우 — 이름은 같아 ③ 이 못 잡는다),
  ③ 정의가 가리키는 파일(시트·변종·메타·맵 그림·소리·음악·소리 색인)이 manifest 에 없으면 그 목록 — **단 v0.6: 그 이름을 만드는 표 항목의 묶음이 manifest `skipped_bundles` 에 있으면 오류가 아니라 "꺼짐"**
  으로 센다(기획 19.4. 이름 → 묶음은 출력 `ImportTable\` 의 **`ImportTable.OutputBundles(arenas)`** — v0.6.1: 맵 그림 이름은 표 항목이 아니라 배치에서 계산되므로 펼친 `ArenaGrid` 를 받아 그 타일셋 항목의 묶음에 잇는다).
  꺼짐은 안내 화면을 띄우지 않고, `ContentAvailability`(6.17)가 그 묶음을 `requires` 로 단 스테이지·직업을 끈다.
  **교차 확인**(v0.6.1): "꺼짐" 으로 센 파일마다 그 파일에 닿는 정의(`DefAssetNames.For` 의 주인 D, 6.14 13.5-10)를 구하고, 그중 하나라도 **켜진** 스테이지·직업에서 닿으면(켜진 스테이지의 적 = `StageReach.Enemies`,
  켜진 직업·스테이지의 무기·음악 — `fallback` 이 있는 음악은 대체되므로 빼고) 꺼짐이 아니라 오류다(`기본 스테이지 stage_cathedral 이 꺼진 묶음 hellfire 의 파일 d1/… 을 씀`). 13.5-10·13.5-20 이 빈틈없으면 이 경우는 없다 — 그 둘이 놓친 것을 시작 때 잡는 그물이다.
  꺼진 묶음이 아닌데 없는 파일(기본 내용, 또는 만든 묶음의 파일)은 지금처럼 오류다. ④ manifest 의 파일마다 **크기**가 디스크와 다르면 그 목록(해시보다 싸다 — 섞인 출력 폴더, 1.3),
  ⑤ 맵 `arena.json` 의 `layout_hash` 가 저장소 배치·타일셋으로 계산한 값과 다르면 "맵 배치가 바뀌었다 — 가져오기를 다시 돌린다".
  하나라도 있으면 타이틀 대신 **안내 화면**(DataError 화면, 무엇이 없는지 + 명령 한 줄, 기획 19.3)을 띄운다.
  "꺼짐" 만 있으면 타이틀로 가고, **꺼진 스테이지·직업이 하나라도 있으면** 타이틀 아래 한 줄(기획 12.5 — `헬파이어 자원 없음 — 수도사·지하실 꺼짐`, 8.1. v0.6.1: 문구의 앞말은 `skipped_bundles` 의 이유로 고른다 —
  `없음`·`--skip-bundles` 는 "없음", `열 수 없음`·`판 다름` 은 "읽지 못함(<MPQ 이름>)", 문구 자체는 기획 12.5). 음악만 대체되는 경우(`hfmusic` 만 없음)는 꺼지는 것이 없으므로 한 줄을 띄우지 않고 로그 `AUDIO music=… fallback=…` 만 남긴다.
  로그 `ASSETS` 줄에 `bundles=… skipped=… disabled=…`(9절 — `disabled` 는 꺼진 스테이지·직업 ID). v0.8: `upscale=<off|done|fallback> art_scale=<1|2>`(7.1 — `done` 이면 2).
  확대 결과(`fallback` 포함)는 오류도 꺼짐도 아니다 — 안내 화면·타이틀 한 줄을 띄우지 않는다.
  개발 옵션 실행이면 화면 없이 로그 + 종료 코드 5. 단 개발 옵션이 `--capture*`·`--quit-after`·`--window`·`--log` 뿐이면(`--autoplay` 없음) 안내 화면을 띄운 채 캡처하고 종료 코드 5 — 안내 화면을 캡처로 확인하는 길(10.2).
- 게임의 자원 폴더를 바꾸는 방법은 **빌드 하나**다: `dotnet build -p:DdrAssetDir=<빈 폴더> -p:SkipAssetCheck=true -o <임시 폴더>`(복사가 비어 출력에 `Assets\d1` 이 없다).
  게임은 `DDR_ASSETS` 를 읽지 않는다(그 변수는 시험 전용, 1.3). 실행 옵션으로 자원 폴더를 바꾸는 길은 두지 않는다 — 검사·읽기 경로가 두 벌이 된다.
- 원작 exe PNG 만으로 도는 대체 실행은 만들지 않는다(기획 19.3).

---

## 2. 디자인 패턴

원칙: **규칙이 늘어나는 곳(적 행동·무기·이벤트·데이터)에는 확장 지점을 두고, 늘지 않는 곳(루프·시스템 순서·렌더 단계)은 단순한 코드로 둔다.**

### 2.1 채택

| 패턴 | 어디에 | 왜 |
|---|---|---|
| **타입 오브젝트** | 모든 정의(`EnemyDef`, `WeaponDef`, `ProjectileDef`, `EffectDef`, `StageDef` …). 인스턴스(`Enemy`)는 `Def` 를 가리키고 바뀌는 값만 가진다 | 원작의 "유닛 종류마다 if/else" 를 없애는 핵심. 새 적 = 새 정의 객체, 코드 분기 없음 |
| **프로토타입(정의 상속)** | JSON `extends` — 부모 정의를 깊은 병합한 뒤 덮어씀. `abstract: true` 는 생성 안 되는 틀 | 몬스터 다양화가 대부분 "같은 그림 묶음 + 원작 TRN 변종 + 크기·수치·부품 하나 다름" 이라 복사 없이 차이만 적게 한다(6.13) |
| **전략(부품)** | 적 행동 부품(`IEnemyBehavior` 계열)·적 동작(`IEnemyAction`), 무기 발사 패턴(`IFirePattern`), 조준(`ITargeting`), 이벤트 종류(`PartKind.StageEvent`), 이동 의도를 길로 바꾸는 `Navigator`(flow/astar/direct, 4.4) | 기획 13.2·13.3 이 이미 "부품 목록 + 매개변수" 로 짜여 있다. 정의는 부품 ID 와 매개변수만 고른다 |
| **레지스트리(팩토리)** | `PartRegistry`: (`PartKind`, JSON `"type"`) → (매개변수 형, 생성 함수). 부품·동작·발사 패턴·이벤트가 각자 등록. 데이터 검사기도 `IDataValidator` 로 등록 | 로더(WP7)가 구체 부품(WP3·WP4)과 기하 검사(WP2)를 몰라도 된다. 모르는 `type` 은 로딩 오류로 모인다 |
| **상태 패턴** | ① 적 생애 상태(`Entering`→`Emerging`→`Active`, `Stunned`, 죽으면 제거) — 고정된 몇 개라 `enum` + `switch`. 공포·행진·호위는 생애 상태가 아니라 이동 지시(`MoveOrder`, 6.6). ② 적의 독점 행동(공격·점화·돌진·시전)은 `ActionState` 를 소유 부품이 진행. ③ 씬·오버레이(`IScene`). ④ 주인공(`Alive`/`Dying`) | 원작은 상태가 그리기 함수 안 플래그로 흩어져 있었다. 상태마다 들어감·진행·나감이 한 곳에 있어야 "점화 중 죽으면 폭발 안 함" 같은 규칙을 지킬 수 있다 |
| **데코레이터** | 보스 패턴 = `PatternAbility(조건, 애니메이션, 예고, 안쪽 동작 목록)`. 훅 = `TriggeredAction(trigger, 동작)`. 접두사 = 생성 때 정의 위에 덧씌우는 수정자 | 동작(`melee_slam`·`ground_hazard` 등)을 보스·일반 적·접두사가 그대로 같이 쓴다(6.13 `mud_man`) |
| **이벤트 큐(관찰자, 끌어오기형)** | 시뮬레이션 안: 형별 구조체 큐(`EnemyKilled`, `HitLanded`, `HeroDamaged`, `LevelUpReady` …, 두 칸)를 뒤 단계와 다음 틱이 읽는다. 시뮬레이션 → 화면·소리: `PresentationBuffer`(생긴 틱이 붙은 `FxEvent`·`DamageNumber`·`ShakeEvent`·`CorpseSpawned`·신호 `CueEvent`). 알림 문구는 버퍼가 아니라 `World.Banner` 상태 | 콜백 구독은 반복 중 재진입(분열이 죽음 처리 중 적을 추가)과 순서 비결정을 만든다. 큐는 순서가 고정되고 할당이 없다 |
| **오브젝트 풀** | 적·투사체·장판·예고·획득물(`EntityStore<T>`), 게임 쪽 표시 이펙트·시체·피해 숫자·빛 | 초당 수백 개가 생기고 사라진다. 틱 중 GC 할당 0 을 목표로 한다 |
| **명령** | 입력 → 틱마다 `PlayerCommand`(이동 벡터 + 버튼 비트). 출처는 `IInputSource`: 키보드·마우스 / 자동 조작 봇 | 봇과 사람이 같은 경로를 탄다. 시뮬레이션은 입력 장치를 모른다. 나중에 리플레이(명령 기록)도 이 위에 얹을 수 있다 |
| **월드 컨텍스트** | 시스템·부품은 `World` 하나를 인자로 받는다(정의, 난수, 저장소, 해시, 내비, 이벤트, 시계) | 한 판의 모든 상태가 한 객체에 있어 테스트가 월드를 여러 개 만들 수 있다. 정적 싱글턴·서비스 로케이터를 쓰지 않는다 |
| **합성 뿌리(수동 DI)** | 게임 쪽 `GameApp` 생성자에서 한 번 조립(로더, 자원 검사, 텍스처 저장소, 소리, 씬 스택, 저장소). 묶음별 연결 파일(`RenderServices`·`SceneFactory`·`AudioServices`)만 부른다 | 객체 그래프가 작다. DI 컨테이너는 이득보다 간접층이 크다 |

### 2.2 쓰지 않는 것과 이유

| 후보 | 안 쓰는 이유 |
|---|---|
| 범용 ECS(아키타입, Arch·DefaultEcs 등) | 개체 종류가 처음부터 정해져 있다(주인공·적·투사체·장판·획득물). 적 수백 마리는 종류별 배열로 충분히 빠르다. 아키타입 질의·구성요소 조합의 배우는 비용과 디버깅 어려움이 이득보다 크다. 대신 **종류별 저장소 + 시스템** 이라는 ECS 의 장점(데이터를 한데 모아 한 번에 돈다, 순서가 명시적)만 가져온다 |
| 클래스 상속 계층(`Enemy` → `Skeleton` → `BurningSkeleton`) | 원작 문제의 재현. 행동은 섞여야 하는데(원거리 + 장판, 근접 + 강타) 상속은 하나만 고른다 |
| 행동 트리 / GOAP | 적 행동이 "이동 방식 1개 + 조건 붙은 능력 몇 개" 로 끝난다. 부품 + 상태로 다 적힌다. 행동 트리는 데이터 형식·편집기까지 커진다 |
| 스크립트 언어(Lua 등) | 정의 + 부품으로 기획 13절 전부가 표현된다. 언어 경계가 디버깅·결정성을 어렵게 한다 |
| 콜백형 이벤트 버스(`event Action<T>`) | 2.1 이벤트 큐 이유. 게임 쪽 UI 처럼 틱 밖에서 한 번 읽는 곳도 버퍼를 읽는다 |
| 커스텀 셰이더(.fx) | MGCB 를 안 쓰므로 효과 파일 컴파일 도구(mgfxc)가 따로 필요하다. 번쩍임·실루엣·빛은 혼합 상태만으로 만든다(7절). 필요해지면 위험 R6 대응으로 다시 본다 |
| 멀티스레드 시뮬레이션 | 목표 규모(적 500)에서 한 스레드로 틱 예산 안에 든다(4.8). 결정성을 잃을 위험만 커진다. 그림 PNG 읽기도 주 스레드에서 차례로 한다(7.5) |
| 실행 중 TRN 색 바꾸기(색인 텍스처 + 팔레트) | 셰이더 없이는 CPU 로 텍스처를 한 벌 더 만드는 것과 같아 그림 메모리 이득이 없고, 색인 형식 해독기·팔레트를 게임에 따로 둬야 한다. 가져올 때 변종 파일로 굽는다(7.5) |
| 원작 무작위 층 생성기·DUN 방 그대로 쓰기 | 방 맵은 손으로 짠 고정 배치이고 씨앗은 어느 맵을 쓸지만 고른다(v0.7, 기획 10.8 — v0.6 까지의 "넓은 방 하나" 는 v0.7 에서 방 여럿으로 바뀜). DUN 파일 자체는 옮기지 않는다(사용자 결정 — 기획 23절 B: 사실 수치만 손으로 적고 표·코드·DUN 은 옮기지 않음, R24). 우리가 쓴 배치 데이터로 만든다(6.11) |
| 원작 SOL·마름모 격자로 직접 길찾기 | 칸 하나가 화면 64×32 라 반경 9~34 몸 크기를 나누기에 거칠고, 마름모 격자용 플로우·A*·clearance 를 새로 짜야 한다. 16px 격자 + 평행사변형 도형이면 v0.2 의 4.2~4.4 가 그대로다(4.2) |

---

## 3. 게임 루프

### 3.1 시간 모델

- **틱 = 1/60초 고정**(`World.Dt`). 시뮬레이션의 모든 속도·시간은 "초" 단위 실수이고 틱마다 `Dt` 를 곱한다.
- 시계는 셋이다.

| 시계 | 무엇 | 멈추는 때 |
|---|---|---|
| 앱 틱 `AppTick` | 프로그램 시작부터 센 틱. 메뉴·오버레이·연출도 이것으로 진행. `--capture-at`, `--quit-after` 의 기준 | 안 멈춤 |
| 스테이지 틱 `World.Tick` / `StageTime` | **방 하나**의 게임 시간(v0.7 — `World` 가 방마다 새로라 방마다 0 부터, 3.6). 표시 이벤트·개체 `SpawnTick`·시야 바뀜의 기준. 이름은 그대로 둔다(코드 전체가 쓰는 이름) | 일시정지, 레벨업·상자·보상 창, 히트 스톱 |
| 방 시계 `World.Room.ClockTicks` (v0.7) | 그 방의 들어옴·생존·정리 단계 동안 흐른 스테이지 틱. 방 이벤트 시각·시작 유예·정리 안전장치·HUD 남은 시간·`--start-at` 의 기준 | 위 + 보상·문 단계 |
| 난이도 분 t `World.DifficultyMinutes` (v0.7) | 방 t 시작 + 방 시계(분) — **일반·정예 방은 `to` − 1틱(1/60초)에서 멈추고** 정리 중에는 오르지 않음(정예 방 v0.7.1, 일반 방 v0.7.2 — 구간 `[from, to)` 조회가 다음 방 구간으로 넘어가지 않게, 기획 v0.8.1 2.5), 보스 방은 안 멈춤(기획 2.5). 생성 구간·배율·정예 판정의 기준. 방 없는 시험 월드는 `StageMinutes` | 방 시계와 같음 |
| 판 걸린 시간 `RunState.ElapsedTicks` (v0.7) | 방마다 끝난 `World.Tick` 의 합(멈춘 시간 빼고) — 다음 방으로 갈 때(`RunSession.Advance`)와 판이 끝날 때(`RunSession.Conclude`, v0.7.1 — 마지막 방·진 방 포함) 더함. 결과 화면·기록 | 위 |
| 실제 시간 | 프레임 사이 벽시계. 누적기에만 쓰고 게임 규칙에는 안 쓴다 | — |

- MonoGame 설정: `IsFixedTimeStep = false`, `SynchronizeWithVerticalRetrace = true`(`--vsync off` 면 false). 고정 틱은 직접 누적기로 돈다(MonoGame 고정 시간 모드는 보간 값을 주지 않는다).

### 3.2 프레임 하나

틱 계산(누적기·틱 상한·캡처 멈춤)은 그래픽과 무관하므로 Core `Common/TickAccumulator` 에 두고 테스트한다. 게임 `FrameLoop` 은 그것을 부르기만 한다.

```
Update(gameTime):
  ticks = accumulator.Advance(gameTime.ElapsedGameTime, timeScale)
          // real = min(경과, 0.25s), acc += real × timeScale, 최대 8 × timeScale 틱. 넘는 만큼은 버리고 "버린 틱" 을 센다
  input.Sample()                                       // 사람 입력: 프레임마다 한 번. --autoplay 면 실제 장치를 만들지 않는다
  repeat ticks:
     if accumulator.StopAt(AppTick) → 남은 틱을 미루고 이번 프레임에 캡처(9절)
     scenes.FixedTick(AppTick, inputFrame)             // 위 씬부터: 오버레이가 PausesBelow 면 아래 씬은 진행 안 함
     AppTick++
Draw:
  scenes.Draw(alpha)                                   // alpha 는 씬이 정한다(아래). 위치 = lerp(PrevPos, Pos, alpha)
```

- **입력**: 사람 입력은 프레임마다 한 번 읽어 그 프레임의 모든 틱에 같은 이동 벡터를 준다. 한 번만 일어나야 하는 버튼(1/2/3, Esc)은 첫 틱에만 넣는다.
  자동 조작 봇은 **틱마다** 월드를 보고 명령을 만든다 → 프레임에 틱이 몇 번 들어가든 같은 결과(결정성, 3.4).
  `--autoplay` 면 `KeyboardMouseSource` 를 만들지 않는다 — 창이 우연히 포커스를 받아도 사용자의 키(Esc·F11·Tab)가 판을 바꾸지 않는다.
- **버린 틱**: 틱을 버려도 결정성은 깨지지 않는다. 규칙·캡처·종료가 모두 앱 틱 기준이라 벽시계와 어긋날 뿐이다(`dropped_ticks` 로 기록).
- **보간**: 개체는 `PrevPos`(틱 시작 때 저장)와 `Pos` 를 가진다. 새로 생긴 개체·순간 이동(입장 시작, 분열체 튕김 시작)은 `PrevPos = Pos` 로 맞춰 미끄러짐을 막는다.
  `alpha` 는 보통 `acc / Dt`. 일시정지 중에는 마지막 값으로 고정하고, 보스 처치 슬로모션 중에는 `StageStepper` 의 늘임 누적값(0..1)을, 히트 스톱 중에는 1 을 쓴다
  (앱 누적기 값을 쓰면 슬로모션에서는 위치가 3~4프레임 멈췄다 한 번에 뛰고, 히트 스톱에서는 한 틱 거리를 오가며 떨린다). 캡처 프레임은 `alpha = 1`.

### 3.3 멈춤·느려짐

스테이지 틱을 돌릴지 정하는 규칙은 Core `Sim/StageStepper`(WP1) 한 곳에 둔다. `PlayScene.FixedTick` 은 앱 틱마다 `StageStepper.AppTick(world, command)` 를 부르기만 한다 → 테스트할 수 있다.

| 상황 | 방법 |
|---|---|
| 일시정지(Esc/P), 레벨업 창, 정예 상자 연출 1.2s | 오버레이가 `PausesBelow = true` → `PlayScene.FixedTick` 이 불리지 않는다. 오버레이 자신의 애니메이션은 앱 틱으로 진행 |
| 레벨업 발생 | 시뮬레이션이 틱 끝(`EndTick`)에 `World.AwaitingChoice` 를 켠다. `PlayScene.FixedTick` 은 `Step` 직후 이것을 보면 **같은 앱 틱 안에서** 레벨업 오버레이를 올리고 돌아간다. `FrameLoop` 는 틱을 끊지 않는다 — 같은 프레임의 남은 틱은 오버레이가 받는다. 레벨업 틱과 오버레이가 올라가는 앱 틱의 간격이 프레임 묶음과 상관없이 늘 0 이다 |
| 선택 뒤 | 오버레이가 `IProgression.Choose/Reroll/Skip` 을 부르고 닫힌다. 다음 스테이지 틱의 `HeroControl` 이 주인공 반경 150 안 적을 80px 밀어낸다(피해 0 넉백 요청, 기획 12.6) |
| 창이 비활성 | 사람 조작 중이면 일시정지 오버레이를 연다. `--autoplay`·`--background` 면 열지 않고 계속 돈다(`InactiveSleepTime = 0`) |
| 히트 스톱 0.08s | 스테이지 시계가 5틱 동안 진행하지 않는다(`World.Freeze(ticks)`, `StageStepper` 가 센다). 버티는 적에게 꽂힌 큰 한 방은 2틱(`DamageResolveSystem.HeavyHitStop`, 0.5초에 한 번까지), 주인공이 크게 맞으면 3틱이나 4틱(`HeroHeavyHit`·`HeroGraveHit`, 0.6초에 한 번까지)이다. 적의 기준은 정의의 `heavy_hit`(최대 체력에서 차지하는 몫)이고, 없으면 보스 4%·정예 15%다 |
| 보스 처치 슬로모션 ×0.3 | 틱 길이는 그대로 두고, 앱 틱마다 0.3 을 쌓아 1 이 될 때만 스테이지 틱을 한 번 돈다(`StageStepper` 의 늘임 누적기). 고정 `Dt` 가 유지되어 물리·결정성이 그대로다 |
| 승리·패배 뒤 결과 화면까지(3s / 2s) | 스테이지 틱으로 센다. 승리 처리(남은 적 무너짐 등)는 3.5 끝 |
| (v0.7) 마법서·성소 보상 창 | 레벨업 창과 같다 — `EndTick` 이 `AwaitingChoice = Reward` 를 켜고 같은 앱 틱에 보상 창(레벨업 오버레이)을 올린다. 대기 순서는 레벨업 → 상자 → 보상(3.6) |
| (v0.7) 방 나감 → 다음 방 0.5s | `StageStepper.AppTick` 이 `World.Room.Phase == Exit` 이고 `Outcome == Running` 이면(v0.7.2 — 끝나 가는 판은 돌아서 끝남) 돌지 않고 `StageStep.RoomExit` 를 돌려준다. `PlayScene` 이 앱 틱으로 0.5s 어두워짐을 세고, 가운데서 `RunSession.Advance()` 로 새 방 `World` 를 받는다. 시뮬레이션은 그동안 돌지 않는다. **판정 순서**(v0.7.1, 계약): `Finished`(`Outcome` 이 `Victory`·`Defeat`) → `AwaitingChoice` → `RoomExit` → 히트 스톱·늘임 → 한 틱. 같은 틱에 나감과 선택 대기가 함께 생겨도 창이 먼저 닫힌다(`RoomFlow` 는 대기가 남아 있으면 `Exit` 로 가지 않지만 — 3.6 — 순서로도 한 번 더 막는다). 새 `World` 를 받기 전에 `PlayScene` 이 옛 월드의 표시 이벤트를 소비·`Clear` 하고, 받은 뒤 게임 쪽 "월드 바뀜" 을 정해진 순서로 부른다(7.11 `IWorldBound`) |
| (v0.7.1) 판 끝 | `StageStep.Finished` 를 처음 받은 앱 틱에 `PlayScene` 이 `RunSession.Conclude()` 를 한 번 부른다(포기 = 패배 처리 뒤 같은 길). 마지막 방의 `RoomRecord`·`ElapsedTicks`·공정성·`INNER_ROOMS` 줄이 여기서 더해진 뒤 결과 화면·`RESULT`·저장이 `RunState` 를 읽는다(3.6 결정 4) |

### 3.4 결정성 규칙

- 난수는 `SimRandom`(xoshiro128\*\*, 씨앗은 SplitMix64) 하나에서 용도별 흐름을 나눈다: `Spawn`, `Drop`, `LevelUp`, `Ai`, `Weapon`, `Rank`.
  한 용도에서 난수를 한 번 더 뽑아도 다른 용도의 결과가 바뀌지 않아 버그를 좁히기 쉽다.
- **(v0.7) 판 씨앗과 방 씨앗**: `--seed` 는 **판 씨앗**이다. 방 `World` 의 `SimRandom` 은 **방 씨앗** `RunSeeds.Room(판 씨앗, 액트, 방 번호)` 으로 만들고(생성·드롭·카드·AI 의 난수 흐름이 앞 방의 난수 소비와 무관하게 그 방에서 새로 시작),
  판 흐름(방 맵·들어오는 문·출구 문 수·문 보상 후보 순서)은 **판 흐름 씨앗** `RunSeeds.Flow(판 씨앗, 액트, 방 번호)` 으로 `RunPlanner` 가 정한다(3.6). 두 줄기는 서로를 건드리지 않는다. 방 번호는 보이는 번호 `RoomDef.Number`(v0.7.1 — `slice` 판도 기획 번호, 3.6).
  같은 판 씨앗·같은 플레이(고른 문·카드·움직임)면 판 전체가 같고, `--room` 으로 그 방부터 돌려도 방 맵·들어오는 문·방 씨앗이 같다(기획 2.5 "결정성").
  **같은 짐·같은 입력**이면 같은 번호의 방은 처음부터 돈 판이든 `--room` 이든 같다 — 생성 자리·수는 주인공 위치·살아 있는 적 수에 달려 있으므로 "앞 방에서 무엇을 했든 같은 생성" 은 아니다(v0.7.1, 기획 2.5 문장도 같은 뜻으로 고침).
- **표시용 시간·난수도 틱으로 센다.** 게임 쪽에는 프레임마다 뽑는 상태 난수가 없다. 표시 값은 모두 "틱과 ID 로 계산하는 함수"다:
  흔들림 오프셋 = `StableHash(seed, stageTick)`, 점 빛 깜빡임 = `StableHash(seed, lightId, stageTick)`, 장식 = `StableHash(seed, 개체 ID)`,
  장판 조각 자리 = `StableHash(장판 ID, i)`(6.4). 바닥 타일 섞기는 로딩 때 `StableHash(맵 ID, mx, my)`(6.11).
  표시 이벤트(이펙트·시체·피해 숫자·신호)는 **생긴 스테이지 틱**을 싣고, 그릴 때 "나이 = 현재 틱 − 생긴 틱" 으로 계산한다(진행량을 누적하지 않는다).
- 소리의 무작위(파일 고르기·높낮이)는 게임 쪽 난수이고 시뮬레이션 난수와 따로다. 소리는 결정성 대상이 아니지만 시뮬레이션을 읽기만 하므로 결과를 바꾸지 않는다(7.9).

| 표시 요소 | 시계 |
|---|---|
| 월드 안 이펙트·시체·피해 숫자·흔들림·점 빛 깜빡임·맥동·정예 맥동·발광 번쩍임·광폭화 맥동·장판 조각, 안개 칸 바뀜 0.15s(7.10) | 스테이지 틱(멈추면 같이 멈춘다) |
| 주인공을 가리는 벽 반투명(7.6) | 그 프레임의 보간된 주인공 위치 |
| 타이틀 로고·메뉴·오버레이 애니메이션(레벨업 카드 올라옴, 빛 기둥), 음악 페이드·덕킹 | 앱 틱 |
| 마우스 커서 위치 | 실제 입력(캡처에는 그리지 않는다) |

- **데이터 순서**: `Data/**/*.json` 은 경로를 서수(ordinal) 정렬해 읽는다. JSON 객체로 적은 가중치·패치는 로딩 때 **JSON 에 적힌 순서의 배열**로 바꾼다(`weights` → `(id, weight)[]`).
  정의 목록 순서는 (파일 순서, 파일 안 순서)로 고정된다.
- 시뮬레이션에서 `Dictionary`/`HashSet` 순회 결과에 의존하지 않는다(저장소는 배열 순서, 사전은 찾기에만). `Parallel`·스레드 없음. 벽시계 읽지 않음.
- 같은 PC·같은 빌드 구성에서 같은 씨앗이면 같은 결과를 보장한다(다른 CPU 간, Debug↔Release 간 부동소수 일치는 보장하지 않는다 — 해시 비교는 같은 구성끼리만).
- 재현 정보는 로그 첫 줄에 모은다: `seed=… config=Release|Debug commit=<있으면> data=<Data 내용 해시> args="<전체 명령줄>"`. `--seed` 가 없으면 시각에서 씨앗을 만들어 여기 적는다.
- 확인 수단: Core 의 상태 해시(`StateHasher`: 위치·HP·처치·레벨·난수 흐름 상태·개체 수·**가 본 칸**(v0.5.1 — `VisibilityField.ExploredHash`, 비트맵 1,600~1,936비트의 `StableHash`))를 시험과 게임(`--log-hash`)이 같이 쓴다.
  가 본 칸은 개수가 아니라 집합을 넣는다(개수가 같고 집합이 다른 경우를 잡게). 시야 안 칸(`InSight`)은 넣지 않는다 — 해시된 주인공 위치·빛 반경과 맵에서 다시 나오는 값이다(4.11). 자동 조작의 레벨업 선택은 Core `AutoplayPolicy` 하나라
  Core 시나리오 시험의 해시와 게임 실행의 해시를 같은 스테이지 틱에서 비교할 수 있다.
  v0.7: 해시에 **판 흐름 상태**(액트·순번·들어온 문·지금까지 고른 문·다음 방 보상 ID)와 **방 상태**(`Room.Phase`·`ClockTicks`·출구 문)를 넣는다(WP7).
  **v0.7.1 — 해시 둘**: `StateHasher.Room(World)` = **방 해시**(그 `World` 의 상태만 — 위 목록에서 `RunStats` 를 빼고 방 상태를 넣음. `Room.Reward` 는 앞 방에서 고른 결과라 넣지 않는다),
  `StateHasher.Run(RunState, World)` = **판 해시**(방 해시 + `RunStats` + 판 흐름 상태). `--room` 으로 시작한 방과 처음부터 돈 판의 그 방은 판 누적이 다르므로 **방 해시로** 비교한다(10.1 `Run`). 판 두 번 비교(`Scenario`·10.2 "재현")는 판 해시.
  `--log-hash` 의 행은 `act, room, stage_tick, room_hash, run_hash` 로 방마다 틱이 0 부터다(9절 — 앱 틱은 넣지 않는다, `--time-scale` 비교가 흐려지지 않게).

### 3.5 시스템 실행 순서 (스테이지 틱 하나)

`Simulation` 이 `SimPhase` 순서대로 `ISimSystem.Tick(World)` 를 부른다. **한 단계 = 시스템 하나**(두 번째 등록은 `SimulationBuilder` 가 예외). 순서는 이 표가 정본이다.

| # | 단계 `SimPhase` | 하는 일 | 담당 |
|---|---|---|---|
| 1 | `BeginTick` | `PrevPos ← Pos`, 틱 이벤트 큐 바꿔 끼우기(아래), 시계 진행, 버프·무적·번쩍임 타이머 감소, 화면 사각형(`ViewRect`), **시야 갱신**(`VisibilityField.Update`, 4.11 — v0.5) | WP1(시야는 WP1c) |
| 2 | `Director` | 방 이벤트(v0.7 — t → 방 시계, `RoomEvents`), 일반 생성 누적기, 강한 적의 일반 무리 추첨(한 번에 하나), 상한 정리(먼 적 `Culled`). `World.Outcome` 이 `Running` 이 아니거나 방이 생성 단계가 아니면(`Room.SpawningOpen` 거짓 — 유예·정리·보상·문, 정예 방 2:30 뒤) 생성·이벤트를 안 함 | WP4 |
| 3 | `HeroControl` | 명령 → 주인공 이동 의도·바라보는 방향, 체력 재생, 애니메이션, 레벨업 밀어내기 요청 | WP3 |
| 4 | `Navigation` | 플로우 필드 갱신(분산), A* 요청 처리(틱당 최대 2건) | WP2 |
| 5 | `EnemyThink` | 생애 상태, 이동 지시, 부품(오라·능력·위치 잡기 — 원거리·돌진은 **또렷이 보일 때만**, 6.6) → **이동 의도**·독점 행동, 애니메이션, 타격·발사 프레임 → 피해 요청·투사체 생성, 표시 상태(`Visual`) | WP4 |
| 6 | `Locomotion` | 공간 해시 짓기 → 이동 의도를 희망 속도로(`Navigator`) → 분리 조향 → 속도 적분(넉백 포함) | WP2 |
| 7 | `Collision` | 적-적 원 해소(2회), 주인공-적 규칙(닿은 수), 장애물·맵 경계 밀어내기 | WP2 |
| 8 | `SpatialRebuild` | 이동이 끝난 위치로 해시 다시 짓기(무기 조준·맞음 판정용), 60틱마다 불변식 계측(`--check`·시나리오, 10.1) | WP2 |
| 9 | `Weapons` | 쿨다운, 조준, 발사(투사체·장판 생성), 회전 구체 위치 | WP3 |
| 10 | `Projectiles` | 이동·유도, 장애물 막힘, 맞음 판정 → 피해 요청, 폭발 | WP3 |
| 11 | `Hazards` | 장판·지연 폭발·예고 진행 → 피해 요청 | WP3 |
| 12 | `DamageResolve` | 피해 요청 적용(방어·치명·무적·배율), 넉백, 번쩍임, `HitLanded`·피해 숫자 표시 이벤트, HP ≤ 0 → `Dead`(`KillCause.Damage`) | WP3 |
| 13 | `DeathHooks` | 죽은 적: 진행 중 행동 끊기, 죽음 훅(분열·장판·폭발), 호위 공포, 보스 처치 → 승리 처리(아래), `EnemyKilled` 틱 이벤트·`CorpseSpawned` 표시 이벤트 | WP4 |
| 14 | `DeathRewards` | `EnemyKilled` 중 `Cause == Damage` 만: 보석·드롭·처치 수·`RunStats` | WP3 |
| 15 | `Pickups` | 끌어당김·줍기, 경험치 → 레벨업 대기, 물약·룬·상자, (v0.7) 문 보상 물체 → 보상 대기·효과, 방 정리 때 보석·금화 끌어당김(`RoomCleared`) | WP3 |
| 16 | `RoomFlow` (v0.7) | 방 흐름 상태 기계(3.6): 방 시계 진행, 들어옴 → 생존 → 정리 → 보상 → 문 → 나감 전이, 정리 안전장치(무너짐), 보상 물체 놓기, 출구 문 열기(보상 거르기), 나가는 자리 판정. 방 없는 월드(`World.Room == null`)는 아무것도 안 함 | WP1e(그 뒤 WP4) |
| 17 | `EndTick` | 승패 판정 타이머, 승리 대기·(v0.7) 방 보상 단계 이후면 적 투사체·장판·예고 지우기, 레벨업·상자·(v0.7) 보상 대기 → `AwaitingChoice`, 저장소 압축(지운 칸), 디버그 빌드 불변식(`float.IsFinite(Pos)`) | WP1 |

- **틱 번호**(WP1 코드): `World.Tick` 은 단계들이 도는 동안 "이번 틱 번호"(첫 틱 0)이고 `EndTick` 끝에서 1 늘어난다. 틱 중에 생긴 개체는 `SpawnTick = Tick` 을 받아 저장소 끝에 붙고
  **`SpawnTick < Tick` 인 틱부터** 행동한다(= 다음 틱부터). 지우기는 표시만 하고 17(v0.6 까지 16)에서 한꺼번에 압축한다. 밀집 인덱스는 압축 전까지만 유효하다.
  v0.7 에 `RoomFlow` 를 `EndTick` 바로 앞에 끼웠다 — 그 틱에 생긴 죽음·줍기·분열을 다 본 뒤 단계를 바꾸고, 같은 틱의 `EndTick` 이 바뀐 단계로 적 공격 지우기·선택 대기를 정한다.
  `EndTick` 이 맡던 승패 판정에 넣지 않은 이유: 방 흐름은 감독(WP4)·성장(WP3)·앱(WP6)이 모두 읽는 상태라 따로 시험할 순수 상태 기계로 두고(3.6), WP1 의 틀 단계는 작게 둔다.
- **신호 `CueEvent`**(7.9)는 그 일이 일어난 단계가 표시 이벤트로 낸다(무기 발사 9, 적 맞음 12, 적 공격 시작 5 …). 시뮬레이션 상태를 바꾸지 않고 다른 단계가 읽지 않는다.
- **죽음 이유 `KillCause`**: `Damage`(보통 처치 — 훅·보석·드롭·처치 수·시체), `Collapse`(승리 때 무너짐 — 시체만, 훅·보상·처치 수 없음), `Culled`(상한 정리 — 아무것도 없음, 시체도 없음).
- **틱 이벤트 큐는 두 칸**이다: 이번 틱에 쓴 이벤트는 같은 틱의 뒤 단계와 **다음 틱 전체**에서 읽을 수 있다(`Events.Current` / `Events.Previous`). `BeginTick` 이 바꿔 끼우고 오래된 칸을 비운다.
  예: `DamageResolve`(12) 가 낸 `HitLanded` 를 다음 틱 `EnemyThink`(5) 가 읽어 흡혈을 처리한다(1틱 늦음 허용).
- **표시 이벤트(`PresentationBuffer`)는 틱마다 비우지 않는다.** 각 항목에 생긴 스테이지 틱을 싣고, 프레임 끝에 `PlayScene`(WP6)이 `FxSystem.Consume` → `Audio.Consume` 순서로 소비한 뒤 `Clear` 한다.
  한 프레임에 여러 틱이 돌아도 앞 틱의 이벤트가 사라지지 않는다. 그래픽 없는 실행(시험·시나리오)은 `Presentation.Enabled = false` 로 쌓지 않는다.
- 해시를 6 과 8 에서 두 번 짓는다. 300~500 개 재배치는 수십 µs 라 한 번 짓고 낡은 값을 쓰는 것보다 단순하고 정확하다.
- **승리 처리**(기획 2.2): `World.BeginVictory()` = `World.Outcome = VictoryPending` → 살아 있는 적 전부 `Dead`(`Collapse`, `World.CollapseEnemies()`) → `EndTick` 이 적 투사체·장판·예고를 지운다. 그 뒤 `Director` 는 아무것도 하지 않고
  `DamageResolve` 는 주인공 피해를 무시한다. 같은 틱에 주인공 HP 도 0 이 되었으면 승리가 먼저다. 3초(스테이지 틱) 뒤 결과.
  **누가 부르나**(v0.7): 방 월드에서는 `RoomFlow` 하나다 — **판의 마지막 방**(`RoomState.IsLastInRun` — `RunSession` 이 `RoomStart` 로 넣음)이 끝나는 순간: 보스 방이면 보스 처치(`BossDefeated` 틱 이벤트), 일반 방이면(단계 1 세로 조각처럼 다음 방이 없음) 정리 끝.
  마지막이 아닌 액트 보스는 승리가 아니라 무너짐 + 보상 단계다(3.6). `DeathHooks`(WP4)는 방 월드에서 `BossDefeated` 만 내고 `BeginVictory` 를 부르지 않는다. 방 없는 시험 월드(`World.Room == null`)에서만 v0.6 처럼 `DeathHooks` 가 보스 처치 때 부른다.
  v0.6 의 `victory.type == survive`(그 시각 생존 승리)는 없앴다 — 단계 1 의 끝은 "마지막 일반 방 정리" 다(기획 2.2·14.1).

### 3.6 판·액트·방 — `RunPlanner`·`RoomFlow`·`RunSession` (v0.7, 사용자 결정 R, 기획 2.5·10.8·11.4)

```
판  RunState      씨앗·직업·시작 액트·지금 액트/순번·빌드 짐(HeroCarry)·누적 RunStats·공정성 합·방 기록·다음 방 보상
 └ 액트 StageDef  방 순번 표 rooms·방 맵 풀 room_maps·문 보상 rewards·next_act·난이도 구간표·방 이벤트(6.12)
    └ 방 RoomPlan  맵·들어온 문·출구 문·보상 후보 순서·방 씨앗  →  World 하나 + Simulation 하나(World.Room = RoomState)
```

**결정 1 — 방마다 `World` 를 새로 만든다**(한 `World` 안에서 맵을 갈아끼우지 않는다).

- `World` 생성자가 이미 맵에 묶인 것(`Arena`·`Resolved`·`Rooms`·`MapSize`·`Lighting`·`Visibility`)을 한 번 만들고 모두 get-only 다. WP2 의 내비 격자·clearance·플로우 필드·공간 해시·`ObstacleIndex`·충돌 도형, `VisibilityField` 의 가 본 칸,
  WP4 감독 상태가 "월드 수명 = 맵 수명" 을 가정한다. 맵만 갈면 이 모두에 되돌리기 경로가 생기고, 하나라도 빠뜨리면 앞 방의 필드·가 본 칸·밀집 인덱스가 새 방으로 새는 조용한 버그가 된다.
- 방을 나가면 적·투사체·장판·예고·획득물(남은 물약·보급 포함)이 모두 사라져야 한다(기획 11.1) — 새 `World` 면 저절로다. 가 본 곳 기억 지움(기획 10.7·10.8)도 저절로다.
- `World.Tick` 이 0 부터 = 방 틱이라 `SpawnTick` 규칙(3.5)·표시 이벤트의 "생긴 틱"·시야 첫 계산(Tick 0, 4.11)이 고칠 것 없이 선다.
- 방 씨앗으로 `World` 를 만들면 "앞 방 플레이와 상관없이 같은 순번 방의 생성이 같다"(기획 2.5)가 구조로 선다.
- 값: 방마다 저장소 풀·격자 할당과 길 계산(4.2 clearance 수 ms, 필드). 방 이동은 0.5s 어두워짐(앱 틱, 시뮬레이션 밖) 안이고 한 판에 20번이라 틱 중 할당 0(4.9)과 무관하다. 시간은 WP2 가 잰다(R33).
- 잃는 것은 방 사이에 이어져야 하는 상태뿐이고, 그것을 아래 표로 **명시적으로** 넘긴다.
- **시간 효과 시계**(v0.8, 기획 v0.8.1 2.5): 주인공의 시간 효과(버프·마력 폭주 — WP3)는 **생존·정리 단계에서만 흐른다**. 보상·문 단계, 방 넘김(시뮬레이션 밖), 다음 방의 들어옴(유예) 동안은 멈춘다 — 정리 끝에 먹은 마력 폭주가 다음 방 첫머리에 쓰인다.
  판정은 한 곳 `World.TimedEffectsRun`(= `Room is null || Room.Phase is Survive or Cleanup`, 계약 WP1f)이고 WP3 가 시간 효과를 줄이는 자리에서 읽는다. 그래서 효과의 끝은 절대 틱(`EndTick`)이 아니라 **남은 틱**으로 센다(멈춘 동안 줄지 않게 — WP3 조각). 짐에는 남은 틱을 그대로 넣는다.

| 넘긴다 (`RunState` — 판 수명) | 방마다 새로 (`World` — 방 수명) |
|---|---|
| 주인공 빌드 `HeroCarry`: 레벨·경험치·재추첨 남은 수·체력·무기 칸(정의·레벨·진화)·패시브 칸·축복 칸 — WP3 `IHeroCarry` 가 `Capture`/`Restore`. 칸 목록은 **칸 번호 순서 그대로**이고 `Restore` 는 같은 번호 칸에 놓는다(v0.7.1 — `RunStats.DamageByWeapon[칸]` 이 무기를 칸 번호로 세므로). 대기(레벨업·상자·보상)는 넘기지 않는다 — 나갈 때 늘 0 이다(3.6 `Doors` 줄, `Capture` 는 0 이 아니면 예외). **v0.8**(기획 v0.8.1 2.5 "방 사이에 이어지는 것"): + 열린 칸 수(무기·패시브 — 계단에서 +1), 허리띠 물약 수, 판 끝까지 가는 능력치(`단련` 쌓임·성소 대가 — `Mods`), 받은 성소(`Shrines` — 한 판에 한 번), **시간 효과의 남은 틱**(`Effects` — 마력 폭주 등) | 맵·`Arena`·`Resolved`·`InnerRooms`(v0.7.1 이름 — 맵 안 안쪽 방 바닥)·`Gates`, 충돌·내비·플로우 필드·공간 해시, `Visibility`(가 본 곳 지움) |
| `RunStats`(처치·금화·피해·무기별 피해 — 판 누적. `World.RunStats` 가 `RunState.Stats` 를 가리킴). **지우는 곳이 없다**(v0.7.1): `RunSession` 이 판 시작 때 새로 만들고, 월드 설치·주인공 만들기·WP3 `ResetCombat` 은 부르지 않는다 — 공개 `RunStats.Reset()` 은 WP1e-형이 없앤다(지금 부르는 코드 없음) | 적·투사체·장판·예고·획득물, 피격 무적(새 방은 시작 유예가 대신함), 무기 쿨다운·무기 내부 시간 상태(새 방에 들어오면 모두 준비 — 기획 v0.8.1 2.5). v0.7 의 `[해석]` "버프·마력 폭주는 방이 바뀌면 끝남" 은 v0.8 에서 닫았다 — 시간 효과는 넘긴다(위) |
| 판 흐름: 지금 액트·순번·지금 액트의 `ActPlan`·고른 문·다음 방 보상·방 기록(`RoomRecord`)·걸린 시간 | `Rng`(방 씨앗)·`Tick`(0 부터)·감독 상태·`InnerRoomPresence`·`BossBars`·`Banner`·`Fairness`(방이 끝날 때 `RunState.Fairness` 에 더함) |
| — 조명은 넘기지 않는다: 방을 만들 때 그 액트의 `light_change` 중 t < 방 t 시작인 것을 시간 순서로 다시 적용한다(`RoomEvents.Schedule` 의 `Replay`, v0.5.1 `--start-at` 규칙과 같은 함수). 그래서 `--room` 시작도 같은 조명이다. **v0.7.1**: 적용은 Core 순수 함수 `LightingState.Apply(LightChangeParams)` 이고 `World` 생성자가 **첫 틱 전에** 한다 — 감독(WP4) 없이도 서고, 방 첫 틱의 시야(1단계)가 바뀐 반경으로 계산된다 | `Lighting`(스테이지 조명 + 위 다시 적용) |

**결정 2 — 판 흐름은 순수 함수 `RunPlanner` 가 액트 단위로 미리 정한다**(Core `Sim/Run/`, 계약·구현 WP1e).

```csharp
public static class RunSeeds   // SplitMix64 섞기 한 곳 — 씨앗 이름·순서를 바꾸면 모든 판이 바뀐다
{
    public static ulong Flow(ulong runSeed, int act, int number);  // 판 흐름(방 맵·들어오는 문·출구 문 수·보상 후보). number = RoomDef.Number(보이는 번호, v0.7.1)
    public static ulong Room(ulong runSeed, int act, int number);  // 방 World 의 SimRandom
}
public static class RunPlanner
{
    public static ActPlan PlanAct(StageDef act, int actNumber, ulong runSeed, RoomRulesDef rules);
    public static int ActNumber(GameDefs defs, StageDef act);   // 뿌리 액트부터 next_act 사슬의 번호(1부터). 사슬에 없으면(헬파이어 곁가지 등) 1
    public static StageDef? ActAt(GameDefs defs, int number);   // --room 의 액트. 뿌리 = 다른 액트의 next_act 가 아니고 requires 가 빈 액트(13.5-20 이 하나만 허용)
}
public sealed record ActPlan(StageDef Act, int ActNumber, IReadOnlyList<RoomPlan> Rooms);
public sealed record RoomPlan(int Act, int Index, RoomDef Def, MapDef Map, string GateIn,
                              IReadOnlyList<string> ExitGates, IReadOnlyList<RewardDef> RewardOrder, ulong RoomSeed)
{
    public int Number => Def.Number;         // v0.7.1: 보이는 방 번호(RoomDef.Number) — 화면·로그·--room·RunSeeds·RunDepth 가 모두 이것. Index 는 rooms 배열 자리(0부터, 코드 안)
    public RoomKind Kind => Def.Kind;
    public bool Mirrored => Map.IsMirror;    // v0.8: 거울판(Map 은 MapMirror 가 만든 거울판 MapDef — 6.11 "거울판"). 로그 map= 은 Map.MirrorOf ?? Map.Id
}
```

- **v0.8 거울판과 문 이름**: `GateIn`·`ExitGates` 는 **그 방 맵(거울판이면 거울판)의 실제 문 이름**이다. 뽑기 ②③ 는 `rules.rooms.gates` 의 이름으로 하고, 거울판이면 그 결과를 짝 이름(`gate_nw` ↔ `gate_ne`, `gate_sw` ↔ `gate_se` — `GateZones.MirrorGate`)으로 바꿔 담는다.
  이벤트의 `entry:` 이름도 같은 짝 바꾸기를 거친다(`RoomState.RemapEntry`, 결정 5) — 그래서 거울판 방의 계획 전체(들어온 문·출구 순서·보스 입장 문)가 원판 계획의 거울 모양이다(보스 방: 원판 들어옴 `gate_sw`·보스 `gate_ne` → 거울판 `gate_se`·`gate_nw`).
  보스가 주인공 맞은편 문에서 나오는 것은 데이터(보스 이벤트 `entry:gate_ne`, 보스 방 들어온 문 `gate_sw`)와 v0.8.1 의 **시작 문 기준 바꾸기**(결정 5 끝 — 이벤트의 시작 문이 들어온 문일 때만 바꿈)가 함께 만든다. v0.8 문서의 "늘 맞은편" 은 v0.7.1 의 서로 바꾸기 아래에서는 틀렸다(보스가 들어온 문으로 옮겨졌다 — 13.21).
  들어오는 문 후보 {sw, se}·출구 {nw, ne} 는 짝 바꾸기에 닫혀 있어 뽑기의 분포는 그대로다.

- **방 번호 `RoomDef.Number`**(v0.7.1, JSON `number`, 선택): 없으면 배열 자리 + 1. `slice: true` 판(단계 1)은 기획 번호를 그대로 적는다(1·2·3·4·6·8) — 그래서 `--room 1:6` 은 단계 1 과 단계 2 에서 같은 t 의 방이고, 씨앗(`RunSeeds`)도 단계 2 에서 밀리지 않는다.
  13.5-23 ①: 번호는 1부터 커지기만 하고, `slice` 가 아니면 배열 자리 + 1 과 같아야 한다. HUD 분모는 그 액트 마지막 방 번호(`대성당 6 / 8`), `--room a:n` 의 `n` 이 표에 없는 번호면 옵션 오류(64).

- `actNumber` = 시작 액트(기본 액트 사슬의 뿌리 = 앞 액트가 없고 `requires` 가 빈 액트)부터 `next_act` 를 따라 센 번호(1부터). `--stage stage_catacombs` 로 시작해도 액트 2 다 — 깊이 기록·`--room 2:n` 이 같은 번호를 쓴다.
- 방마다 판 흐름 씨앗 `Flow(씨앗, 액트, 방 번호)` 으로 `SimRandom` 하나를 만들어 **이 순서로** 뽑는다(순서를 바꾸면 계약 변경):
  ① **방 맵** — 후보 = (맵, 방향) 쌍(v0.8, 기획 v0.8.1 10.8 "거울판"): 보스 방은 `room_maps.boss`, 아니면 그 종류의 풀. 맵마다 원판, 그 맵이 `mirror: true` 면 바로 뒤에 거울판(풀 순서 → 원판 → 거울판).
  v0.9 부터 쌍 뽑기는 보스 방에만 남고, 일반·정예 방은 카드 덱 `RunPlanner.MapDeck`(기획 10.8 "고르기")에서 뽑는다. 장마다 방향도 덱이 정한다. 섞을 때는 그 방 종류 풀의 장만 섞고, 바로 앞 방 맵이 첫 장이 되지 않게 한다. 정예 풀이 한 장뿐이어도 일반 방 덱은 그대로 이어지므로 일반 방 여섯은 서로 다른 맵이다. 풀이 한 장이면 원판과 거울판이 번갈아 나온다.
  후보가 둘 이상이면 **바로 앞 방(배열 바로 앞 원소)과 같은 쌍(같은 맵·같은 방향)을 빼고** 균등(앞 방 맵도 씨앗만으로 정해지므로 플레이와 무관). v0.7 의 "앞 방과 같은 맵을 뺀다" 는 풀 2장이면 A·B·A·B 로 굳어 씨앗이 첫 맵만 골랐다 —
  v0.8 은 같은 맵의 다른 방향은 바로 이어 나올 수 있고, 풀이 1장(단계 1·2 의 대성당)이어도 거울판이 있으면 원판·거울판이 번갈아 나온다. 보스 방도 같은 규칙(보스 맵 원판·거울판)이다.
  그래서 방 n 의 **맵은 앞 방들의 계획에 이어지고**, ②~④ 는 `Flow(n)` 만의 함수다(v0.7.1 — 시험 문구도 이대로, 10.1 `Run`). 난수는 v0.7.2 대로 단계마다 하나(①)다.
  ② **들어온 문** — 보스 방은 `rules.rooms.gates.boss_entry`(`gate_sw`), 아니면 `gates.entry`(`gate_sw`·`gate_se`)에서 균등.
  ③ **출구 문** — 판의 마지막 방이면 없음. 이 방이 액트의 마지막 방(보스 방 — 계단)이면 `gates.single_exit`(`gate_ne`) 하나.
  아니면 `gates.exits`(`gate_nw`·`gate_ne`) 둘, `exits.three_chance`(0.4) 면 남은 앞 문(`entry` 중 들어온 문이 아닌 것)을 더해 셋. 순서 = `exits` 순서 뒤에 남은 앞 문.
  **v0.8**(기획 v0.8.1 2.5 "문 갈래"): 다음 방이 정예·보스 방이어도 출구는 둘(셋) — v0.7 의 "다음이 정예·보스면 하나" 를 지웠다. 어느 문이든 그 방으로 가고 문마다 덤 보상이 다르다(아래 "문 열기").
  ②③ 의 이름은 `rules.rooms.gates` 이름으로 뽑고, ① 이 거울판이면 짝 이름으로 바꿔 담는다(위 "v0.8 거울판과 문 이름").
  ④ **보상 후보 순서** — 그 액트 `rewards.weights` 전체를 가중 비복원 추출한 순열(JSON 순서 배열, 3.4). 상태 거르기는 하지 않는다(아래 "문 열기").
- 순번은 데이터(`rooms`) 순서 그대로다 — 씨앗으로 섞지 않는다(기획 2.5 "방 순서 고정"). 그래서 `PlanAct` 결과는 (액트 정의, 액트 번호, 판 씨앗, `rules.rooms`)만의 함수이고(고른 문·카드와 무관 — `RunPlanner` 에 `World` 입력이 없다), 액트 시작 때 한 번 만들어 `RunState` 에 둔다.
- **방의 보상**(`RoomState.Reward` — 그 방을 정리하면 받는 것): 액트의 첫 방(배열 자리 0)은 `rewards.first_room`(액트 1 마법서·액트 2 보물 상자), 그 밖의 방은 **종류와 상관없이** 앞 방에서 고른 문의 보상이다.
  v0.8(기획 v0.8.1 11.4 `reward_elite`): 정예·보스 방의 보상 = 그 방 중간 보스·보스가 떨군 정예 상자(정의 없음, `GatesExit` 로 묶음) + **덤 보상**(`RoomState.Reward` — 그 방으로 들어온 문의 보상). v0.7 의 "정예·보스 방은 `Reward = null`" 을 바꿨다.
  `--room` 으로 그 방부터 시작하면 **앞 방(배열 바로 앞 원소) `RewardOrder` 의 첫 칸**(상태 거르기 없이 — 앞 방이 없으므로)이다 — v0.8 부터 정예·보스 방도 같다. `[해석]`

**결정 3 — 방 흐름은 상태 기계 하나 `RoomFlow`, 새 단계 `SimPhase.RoomFlow`(3.5 16번)에서 돈다.**

```csharp
// Core Defs/RoomDefs.cs (계약 WP1e) — JSON normal / elite / boss
public enum RoomKind : byte { Normal, Elite, Boss }
// Core Sim/Contracts/RoomState.cs (계약 WP1e)
public enum RoomPhase : byte { Enter, Survive, Cleanup, Reward, Doors, Exit }
public readonly record struct RoomExit(string GateId, RewardDef? Reward, RoomKind NextKind, EnemyDef? NextBoss, bool Stairs, string? NextActName,
                                       int NextFloor = 0);   // v0.8: 다음 방 층이 이 방과 다르면 그 층(문 위 `▼ 2층`, 넘김 어둠 transition_floor), 같거나 층을 안 적은 액트면 0
public sealed record RoomStart(RunState Run, RoomPlan Plan, RewardDef? Reward, float AreaScale, bool IsLastInRun, int StartClockTicks = 0);
public sealed class RoomState                          // World.Room — 쓰기는 생성자와 RoomFlowSystem 뿐
{
    public RoomPlan Plan { get; }   public RewardDef? Reward { get; }   public bool IsLastInRun { get; }   public float AreaScale { get; }
    public RoomPhase Phase { get; }                    // 지금 단계
    public int PhaseTick { get; }                      // 이 단계에 들어온 World.Tick
    public int ClockTicks { get; }                     // 방 시계(Enter·Survive·Cleanup 동안)
    public int SurviveTicks { get; }                   // 일반 방 생존 길이(t 끝 − t 시작), 정예·보스 방은 0(처치까지)
    public float T { get; }                            // 난이도 분(3.1) — 일반·정예 방은 to − 1틱에서 멈춤(정예 v0.7.1, 일반 v0.7.2 — 정리 단계는 그 값), 보스 방은 안 멈춤
    public bool SpawningOpen { get; }                  // Survive && ClockTicks ≥ 유예 && (정예 방이면 ClockTicks < elite_spawn_cap)
    public int CleanupTicks { get; }   public bool Collapsed { get; }   // 정리 안전장치가 돌았음
    public IReadOnlyList<RoomExit> Exits { get; }      // Doors 단계부터(그 전엔 빈 목록 — 문은 모두 봉인)
    public string? ChosenExit { get; }
    public bool ExitArmed { get; }                     // v0.7.1: Doors 에서 주인공이 열린 출구 문 틈 밖에 한 번 섰음(아래 Doors 줄)
    public string RemapEntry(string entryId);          // v0.8.1 시작 문 기준 바꾸기(결정 5 끝): 거울판 방이면 먼저 짝 이름(GateZones.MirrorGate), 그다음 그 문이 들어온 문이면 맞은편(GateZones.Opposite), 아니면 그대로
    public (string At, string Toward) RemapMarch(string atEntry, string towardEntry);   // v0.8.1: 행진 — 짝 이름 뒤 시작 문이 들어온 문이면 시작 → 맞은편, 목표는 들어온 문 ↔ 맞은편만 맞바꿈(나머지 두 문 그대로). 시작 문이 다르면 둘 다 그대로
                                                       // (v0.7.1 의 "서로 바꾸기"(맞은편 → 들어온 문)는 없앴다 — 맞은편 문의 보스·대장·행진이 주인공이 막 들어온 문으로 옮겨졌다)
    public int BossClockTicks { get; }                 // v0.8: 정예·보스 방에서 중간 보스·보스를 잡은 방 시계(로그 boss_s), 못 잡았거나 일반 방이면 −1
    public bool TimedEffectsRun { get; }               // v0.8: Phase is Survive or Cleanup — 주인공 시간 효과가 흐름(결정 1 "시간 효과 시계", World.TimedEffectsRun 이 감쌈)
    public Vector2 RewardSpot { get; }                 // v0.8: 보상 단계에 들어간 순간 정한 보상 자리(월드 px, RewardSpot.Find — 아래 "보상 자리"). 그 전엔 주인공 시작 자리
}
```

| 단계 | 다음으로 가는 조건 (RoomFlow, 16번 단계) | 그때 하는 일 |
|---|---|---|
| `Enter` | 방 시계 ≥ `rules.rooms.grace`(3s) | — (주인공은 들어온 문 진입점에서 `center` 를 보고 섬 — `World` 생성자) |
| `Survive` 일반 방 | 방 시계 ≥ `SurviveTicks` | 틱 이벤트 `RoomSurviveEnded`. 감독은 다음 틱부터 생성·이벤트를 안 함(남은 방 이벤트는 버림) |
| `Survive` 정예 방 | `EnemyKilled`(`DefIndex` == `Plan.Def.Miniboss` 정의의 인덱스 — 틱 이벤트에는 `DefIndex` 만 있다, `Cause == Damage`) | 위와 같음. 그 전이라도 방 시계 `elite_spawn_cap`(2:30) 부터 `SpawningOpen` 거짓. 이벤트 적과 `miniboss` 가 같은지는 13.5-23 ⑤ 가 막는다(다르면 이 줄이 영영 안 옴) |
| `Survive` 보스 방 | `BossDefeated` | 판의 마지막 방이면 `BeginVictory()`(3.5). 아니면 `CollapseEnemies()` → 바로 `Reward`(정리 단계 없음, 기획 2.5) + `RoomCleared(Boss)` |
| `Cleanup` | 살아 있는 적(입장·등장 중 포함) 0 | 판의 마지막 방이면 `BeginVictory()`(단계 1). 아니면 `Reward` + 틱 이벤트·신호 `RoomCleared` |
| `Cleanup` | 정리 단계 ≥ `cleanup_limit`(25s — v0.8, 기획 v0.8.1 2.5. v0.7 은 45s) | `CollapseEnemies()`, `Collapsed = true`, 그다음 위 줄과 같음 |
| `Reward` 시작 | — | (v0.8) **보상 자리** `RewardSpot` = `RewardSpot.Find(world, rules.rooms.reward_spot)`(아래 "보상 자리" — 정리가 끝난 순간 주인공 앞). 놓을 것 = `Reward`(덤 보상 포함) 하나 + 살아 있는 정예 상자 전부 — **이번 틱에 생긴 것(`SpawnTick == Tick`)도 포함**(v0.7.1: 마지막이 아닌 보스 처치 틱에 `DeathRewards` 가 떨군 상자). 순서 = 보상 → 상자(저장소 순서)이고 자리는 `RewardSpot.Row(...)`(보상 자리에서 주인공 바라보는 방향의 수직으로 `spacing` 40px 간격, 가운데 맞춤). `Reward` 는 `Spawner.SpawnPickup(new PickupSpawn(reward.Object, 자리, Reward: reward))` — **`PickupSpawn.Reward != null` 이면 `SpawnPickup` 이 `GatesExit = true` 로 만든다**(v0.7.1, WP3). 상자는 `RoomFlow` 가 `GatesExit = true` 로 표시하고 그 자리로 옮긴다. v0.7 의 `reward_anchor`(`center`)·`chest_ring` 은 없앴다 |
| `Reward` | `GatesExit` 인 살아 있는 획득물 0 이고 **끌려오는 획득물 0**(v0.7.1 — WP3 의 끌어당김 상태 `Pickup.Magnetized`, 정리 끝 끌어당긴 보석·금화가 다 닿을 때까지) 이고 `PendingLevelUps`·`PendingChests`·`PendingRewards` 0 이고 `AwaitingChoice == None` | `Exits` 를 만든다(아래 "문 열기") → `Doors`, 신호 `DoorsOpened`. `ExitArmed` = 주인공 발 칸이 열린 출구 문의 나가는 자리 **밖** |
| `Doors` | (주인공 발 칸 ∈ 열린 출구 문의 나가는 자리(`World.Gates[id].Cells`) 이고 `ExitArmed`), 또는 `Command.Buttons` 에 `CommandButtons.Exit`(그 문 = `Command.ExitIndex` 번째 `Exits`, 자동 조작 `DOOR_SKIP`, 9절) — 둘 다 **대기 0·`AwaitingChoice == None`·끌려오는 획득물 0** 일 때만 | `ChosenExit`, `Exit`. `ExitArmed` 는 발 칸이 나가는 자리 밖인 틱마다 참이 된다 — 보상을 집다 문 틈에 서 있던 주인공이 문 위 보상을 보기도 전에 나가지 않게(기획 "들어서면") |
| `Exit` | — | 시뮬레이션은 더 돌지 않는다(`StageStep.RoomExit`, 3.3). 앱이 `RunSession.Advance()` |

- 주인공이 죽으면 어느 단계든 v0.6 대로 패배(`EndTick`)다. `Outcome != Running` 이면 `RoomFlow` 는 아무것도 안 한다. `Hero.Dead` 는 **나감만 막는다**(v0.7.2 — `Reward` → `Doors`·`Doors` → `Exit` 를 하지 않는다. 죽은 틱에 출구 틈에 들어서거나 `Exit` 명령을 내도 `Exit` 로 가지 않고, `EndTick`(17)이 같은 틱 뒤에 `DefeatPending` 으로 바꾼다).
  나머지 전이는 죽은 틱에도 돈다 — 판의 마지막 방에서 같은 틱에 보스 처치·정리 끝이 오면 `BeginVictory` 가 먼저 불려 승리다(3.5 "같은 틱이면 승리가 먼저").
  막는 곳 둘을 더 둔다: `StageStepper` 는 `Outcome == Running` 일 때만 `RoomExit` 를 돌려주고(끝나 가는 판은 돌아서 `Defeat` 로 끝남), `RunSession.Advance()` 는 `Outcome != Running` 이면 예외(죽은 주인공의 짐을 넘기지 않음).
- **무너짐** `World.CollapseEnemies()`: 살아 있는 적 전부 `Dead`(`KillCause.Collapse` — 훅·보상·처치 수 없음, 3.5). 적 투사체·장판·예고는 `EndTick` 이 `Phase ≥ Reward` 인 동안 지운다(승리 대기와 같은 함수).
  정리 단계의 분열·소환은 그대로 일어나고(기획 2.4) 그 적도 정리 대상이다.
- **문 열기**(기획 11.4): 다음 방이 액트 안에 있으면(종류와 상관없이 — v0.8) `Plan.RewardOrder` 를 앞에서부터 보며 `IProgression.RewardAvailable(r)`(WP3 — v0.8 거르기: 마법서 = 줄 무기 카드가 있음, 물약 = 허리띠가 차지 않음, 마법에 걸린 성소 = 진화 아닌 무기 ≥ 2, 피의 서약 = `pick_max_level` 이하 육성 가능한 주문 있음, 성소 = 이 판에 안 받음, 보물 상자 = 늘 참)인 것을 출구 문 수만큼 고른다.
  모자라면 `rules.rooms.fallback_reward`(보물 상자)로 채운다(같은 종류가 두 문에 올 수 있음). 출구 문 순서 = `ExitGates` 순서. 상태가 같으면 결과가 같다(결정적).
  거르기는 문을 여는 이 순간 한 번뿐이다 — 실제로 집는 것은 다음 방 정리 뒤라 그 사이 레벨업으로 줄 카드가 0장이 될 수 있다. 그때는 집는 순간 창 없이 **`단련`**(`rules.level_up.temper`)으로 바로 처리한다(6.18 "받는 길" — v0.8, 기획 v0.8.1 11.4. v0.7.1 은 그 보상의 `skip` 금화).
  다음 방이 정예·보스 방이면 보상(= 덤) + `NextKind`·`NextBoss`(문 위 `정예`·보스 이름과 덤 아이콘), 액트 보스 방이면 보상 없음 + `Stairs`·`NextActName`(`지하묘지로`). 다음 방 `RoomDef.Floor` 가 이 방과 다르면 `NextFloor`(문 위 `▼ 2층` — 계단 문도).
- **보상 자리** `RewardSpot.Find(World, RewardSpotDef)`(v0.8, Core `Sim/Run/RewardSpot.cs` — 계약·구현 WP1f, 기획 v0.8.1 11.4): 정리가 끝난 순간(보스 방은 보스가 무너진 순간) 주인공 발에서 `Hero.Facing` 방향으로 `distance`(100px) 떨어진 자리를 원한다.
  방향 후보 = 바라보는 쪽, ±45°, ±90°, ±135°, 180°(이 순서, + 쪽 먼저). 후보마다 주인공 발에서 그 방향으로 8px 씩 나아가며 `INavWorld.IsInsideMap` 이고 `Clearance ≥ clearance`(30px)인 동안만 걷는다 — 직선이 끊기지 않으므로 그 자리는 주인공과 길로 이어진다.
  `distance` 까지 간 첫 방향의 끝을 쓰고, 없으면 가장 멀리 간 방향의 끝(같으면 앞 후보).
  어느 방향도 8px 을 못 가면(v0.8.1 — 문 틈·기둥 사이처럼 좁은 곳에서는 발 앞 8px 점의 clearance 가 30 미만이라 모두 실패한다) **같은 차례를 clearance 문턱 = 주인공 반경(`Hero.Radius`)으로 한 번 더** 돌고, 그래도 못 가면 주인공 발 자리.
  (두 번째 차례의 자리는 주인공이 선 곳과 같은 좁은 길이라 집을 수 있다 — 기획 "가장 가까운 걸을 수 있는 칸" 에 더 가깝다.) 여럿 놓을 때 `RewardSpot.Row(spot, facing, count, spacing)` 는 수직 방향 줄이고, 줄의 각 자리가 위 조건(맵 안·clearance — v0.8.2: 자리를 찾은 차례의 문턱, 두 번째 차례면 주인공 반경. 13.22)을 못 지키면 그 자리 대신 `spot` 쪽으로 8px 씩 당긴다.
  난수를 쓰지 않는다(같은 자리·같은 방향이면 같은 자리). `TryPlace`(WP2)를 기다리지 않으려고 `INavWorld` 질의 둘만 쓴다(v0.7.2 의 상자 자리와 같은 까닭 — 13.19). 자원 없는 시험은 TestKit 의 직선 내비로 돈다.
  `center` 기준점은 남는다 — 큰 적 길 검사(13.5-5)의 목적지이고 13.5-23 ③ 이 여전히 요구한다. 보상 자리로는 쓰지 않는다.
- **사냥 모드**(v0.8, 기획 v0.8.1 2.5): `Phase == Cleanup` 인 동안 적의 거리 유지(`kite`)·도망 부품을 끄고 길을 따라 주인공에게 다가가게 한다(원거리 공격 규칙·시야 조건은 그대로). 판정은 감독·적 부품(WP4)이 `World.Room.Phase` 를 읽어 한다 — 계약 변경 없음.
  남은 적 미니맵 점은 정리 단계에 들어가면 수와 상관없이 모두(WP6) — v0.7 의 `remaining_marker`(10 이하부터) 키는 없앴다.
- **나가는 자리**(기획 10.8 "문 틈 4칸 × 안쪽 2칸"): 그 문의 열린 메가타일 둘의 하위 칸 중 걷기 막힘 없는 칸(`GateZones`, 6.11 — 문 틈 그 자체, 앞 턱 문은 두 줄, 뒷벽 문도 메가 두께라 두 줄). 충돌은 바뀌지 않는다. `[해석]`
  주인공이 문마다 그 칸 하나 이상에 닿는지는 13.5-23 ③ 의 길 검사(v0.7.1, WP2 — 13.5-5 의 "몸이 걸칠 수 있다" 판정)가 본다. 13.5-5 는 진입점 `inside` 까지만 보므로 이것만으로는 문 틈을 보장하지 않는다.
- 보스 방이 판의 마지막이 아니면 `RoomCleared(Boss)` 를 받은 WP3 가 체력을 전부 채운다(기획 11.4). 보석·금화 끌어당김은 `RoomCleared` 를 받은 WP3 `Pickups`(다음 틱, 끌어당김 룬과 같은 동작).

**결정 4 — 판 진행은 Core `RunSession` 한 곳**(앱은 부르기만, 시험도 같은 것을 돌린다).

```csharp
// Core Sim/Run/ (계약·구현 WP1e, 그 뒤 WP4)
public readonly record struct RoomRef(int Act, int Room);                   // --room 2:6 (둘 다 1부터, Room = RoomDef.Number)
public readonly record struct RunDepth(int Act, int Room) : IComparable<RunDepth>;   // 가장 깊이 간 곳(액트 → 방 번호 사전순). 기록 비교 키는 8.3(깊이 → 승리 → 시간)
public sealed record RunStart(ulong Seed, StageDef StartAct, HeroClassDef? HeroClass, RunOptions Options, int StartRoomIndex = 0);
//   --room a:n → 앱(WP7)이 RunPlanner.ActAt(defs, a) 로 액트를 찾고 StartRoomIndex = Number == n 인 rooms 원소의 배열 자리. 없는 번호는 옵션 오류(64)
// v0.8(WP1f): 위치 인자 record → init 속성 record(필드를 더할 때 기존 생성 호출·FakeHeroCarry 가 깨지지 않게). JSON 왕복(계단 저장 RunSnapshot)도 이 모양 그대로
// v0.8.1: 짐에 필드가 필요하면 WP1g 로 모은다(sealed 계약 record — WP3 가 조각으로 더할 길이 없다). 판 수명 상태를 모듈 인스턴스·정적 필드에 숨기지 않는다(11.2)
public sealed record HeroCarry
{
    public required int Level { get; init; }   public required int Xp { get; init; }   public required int RerollsLeft { get; init; }   public required float Hp { get; init; }
    public IReadOnlyList<CarriedSlot> Weapons { get; init; } = [];   public IReadOnlyList<CarriedSlot> Passives { get; init; } = [];   public IReadOnlyList<CarriedSlot> Blessings { get; init; } = [];
    public required int WeaponSlotsOpen { get; init; }   public required int PassiveSlotsOpen { get; init; }   // v0.8: 열린 칸 수(rules.level_up.*_slots 로 시작, 계단마다 rules.rooms.stairs 만큼 +)
    public int Belt { get; init; }                                        // v0.8: 허리띠 물약 수(0..rules.hero.belt.slots) — v0.9 WP1g 에 없앰 → Potions·PotionSlotsLevel·PotionSpeedLevel, 더함 Equipment·Gold·MaxedAtTick(6.19·11.1 WP1g #6)
    public IReadOnlyList<CarriedStat> Mods { get; init; } = [];           // v0.8: 판 끝까지 가는 능력치 더하기(단련 max_hp +5 쌓임·성소 대가 — 같은 키는 하나로 합침, StatKey 순)
    public IReadOnlyList<string> Shrines { get; init; } = [];             // v0.8: 이 판에 받은 성소 보상 ID(서수 순 — 한 판에 한 번)
    public IReadOnlyList<CarriedEffect> Effects { get; init; } = [];      // v0.8: 시간 효과의 남은 틱(Id 서수 순 — 이름은 WP3 가 정함, 예 buff ID)
}
public readonly record struct CarriedSlot(string Id, int Level, bool Evolved);
public readonly record struct CarriedStat(StatKey Stat, float Add);
public readonly record struct CarriedEffect(string Id, int TicksLeft, float Value);
public interface IHeroCarry
{
    HeroCarry Capture(World world); void Restore(World world, HeroCarry carry);   // WP3 이 ModuleContext.SetHeroCarry 로 등록
    string? Validate(HeroCarry carry, GameDefs defs);   // v0.8.1: 이어 하기 전 WP3 만 아는 뜻(시간 효과 ID·진화 짝·칸 수 범위) 확인 — null = 맞음, 아니면 이유(Restore 전에 RunSnapshotMismatchException)
}
public readonly record struct RoomRecord(int Act, int Number, string MapId, string GateIn, string? RewardId, string? Door,
                                         int ClearTick, int CleanupTicks, bool Collapsed, int Ticks, int Level,
                                         bool Mirrored = false, int BossClockTicks = -1, int PicksLeft = -1);   // v0.8: ROOM 로그 mirror·boss_s·picks_left(IProgression.PicksLeft, 없으면 −1). MapId = 원판 ID
public sealed class RunState
{
    public ulong Seed { get; }   public StageDef StartAct { get; }   public HeroClassDef? HeroClass { get; }
    public ActPlan Act { get; }  public int RoomIndex { get; }       public RunDepth Depth { get; }
    public RunStats Stats { get; }   public FairnessCounters Fairness { get; }   public int ElapsedTicks { get; }
    public IReadOnlyList<RoomRecord> Rooms { get; }                 // 끝난 방(HUD 방 줄·결과·ROOM 로그)
    public HeroCarry? Carry { get; }   public RewardDef? NextReward { get; }
}
public sealed class RunSession
{
    public RunSession(GameDefs defs, ModuleContext modules, RunStart start);
    public RunState Run { get; }   public World World { get; }       // 지금 방(World.Simulation 이 들어 있음)
    public void Advance();                                           // World.Room.Phase == Exit 이고 World.Outcome == Running 일 때만(아니면 예외, v0.7.2)
    public RunState Conclude();                                      // v0.7.1: Outcome 이 Victory·Defeat 일 때만(아니면 예외). 두 번째부터는 아무것도 안 하고 같은 RunState. 그 뒤 Advance 는 예외
    // ── v0.8 계단 저장(기획 v0.8.1 2.5, 8.3 — 계약·구현 WP1f) ──
    public RunSession(GameDefs defs, ModuleContext modules, RunSnapshot snapshot, RunOptions options);   // 이어 하기: 다음 액트 1번 방부터. 정의가 안 맞으면 RunSnapshotMismatchException
    public bool CanSuspend { get; }                                  // 메뉴용: 액트 보스 방 Doors(계단 출구가 열림)·Outcome == Running·대기 0·AwaitingChoice None·주인공 살아 있음
                                                                     //   또는(v0.8.1) Phase == Exit 이고 ChosenExit == 계단 문(자동 조작 판이 계단으로 나간 틱 — Advance 자리)
    public RunSnapshot Suspend();                                    // v0.8.1: 계단 문 Exit 틱과 같은 길(아래 "계단 저장") → Advance ①~③ 정산까지만 하고 판 상태를 돌려줌. 그 뒤 Advance·Conclude 는 예외
}
// Core Sim/Run/RunSnapshot.cs (v0.8) — 계단 저장 한 칸. STJ 로 그대로 쓰고 읽는다(저장 파일 모양 = 이 record, 8.3)
public sealed record RunSnapshot(int Format, ulong Seed, string StartActId, string? HeroClassId, string NextActId, int NextActNumber, string NextActRoomsHash,
                                 HeroCarry? Carry, RunStats Stats, FairnessCounters Fairness, int ElapsedTicks, RunDepth Depth, IReadOnlyList<RoomRecord> Rooms)
{
    public const int CurrentFormat = 1;          // v0.8.1: 짐·RunStats·FairnessCounters·이 record 의 모양이 바뀌면 올린다(모양 지문 시험이 지킴 — 아래 "계단 저장")
}
public static class RoomStartLimits { public static int? MaxStartClockTicks(RoomDef room, RoomRulesDef rules); }   // v0.8 --start-at 상한(결정 5 끝)
public static class RunSlots { public static (int Weapons, int Passives) OpenAt(int actNumber, LevelUpRulesDef? levelUp, RoomRulesDef rooms); public static (int Weapons, int Passives) OpenAt(int actNumber, RulesDef rules); }   // v0.8.1 열린 칸 수(아래 "계단 보상" — v0.8.2 13.22: 시작 칸 수는 rules.level_up)
```

- 생성자: 시작 액트의 `ActPlan`(액트 번호 = `ActNumber`) → 시작 방(`StartRoomIndex`, 기본 순번 0)의 `World` 를 만들고 `ModuleContext.CreateSimulation` → `ApplyRunSetups(options)`(`--level`·`--weapons`·`--passives`·`--god` …). `RunOptions.StartAt` 은 이 첫 방의 방 시계 시작(`RoomStart.StartClockTicks`)이다.
- `Advance()`: ① `IHeroCarry.Capture(World)` ② **방 닫기**(`CloseRoom` — 내부 함수 하나): `RoomRecord`·`ElapsedTicks += World.Tick`·`Fairness` 더하기·그 방의 `INNER_ROOMS` 줄 자료 ③ 고른 문의 보상을 `NextReward` 로 ④ 다음 방 — 액트의 마지막 방(계단)이면 `next_act` 의 `ActPlan` 을 만들고 배열 자리 0
  ⑤ 새 `World(defs, RoomStart)`(방 씨앗) + 시뮬레이션 → `ApplyRunSetups(options with { Level = null, Weapons = [], Passives = [], StartAt = null })`(무적·계측만 다시) → `IHeroCarry.Restore(world, carry)`.
  등록된 `IHeroCarry` 가 없으면(WP3 없는 시험) ①⑤ 의 짐은 건너뛴다.
  **계단 보상**(v0.8, 기획 v0.8.1 2.5): ④ 에서 액트가 바뀌면 짐을 `carry with { WeaponSlotsOpen = 열린 칸(다음 액트 번호).Weapons, PassiveSlotsOpen = ….Passives }` 로 바꿔 넘긴다.
  **열린 칸 수는 액트 번호만의 함수**(v0.8.1, Core `RunSlots.OpenAt(actNumber, levelUp, rooms)`·`OpenAt(actNumber, rules)` = `min(6, rules.level_up.*_slots + (actNumber − 1) × rules.rooms.stairs.*_slots)`, 6 = `WeaponSlots.SlotCount`·`PassiveSlots.SlotCount`) —
  판 시작(주인공 만들기 WP3 가 `World.Room?.Plan.Act ?? 1` 로 부름)과 계단(위)이 같은 함수를 쓴다. 그래서 `--room 2:n`·`--stage stage_catacombs` 로 액트 2 에서 시작해도 보통 판의 액트 2 와 같은 5칸이다(v0.8 은 계단을 안 지나 4칸이었다).
  `--weapons`·`--passives` 의 수가 시작 액트의 열린 칸보다 많으면 옵션 오류(64, 데이터를 읽은 뒤 — WP7 이 같은 함수로 확인. 조용히 잘리지 않게).
- **계단 저장**(v0.8, 기획 v0.8.1 2.5 — 계약·구현 WP1f, 저장 파일은 WP7·화면은 WP6, 8.3): `Suspend()` 는 **계단 문으로 나가는 틱과 같은 길**을 탄다(v0.8.1 — v0.8 은 문 단계에서 틱 없이 정산해, 끊지 않은 판보다 보스 방 `Ticks`·`ElapsedTicks`·그 틱의 재생이 달랐다):
  ⓐ `Phase == Doors`(메뉴에서 부름)면 시뮬레이션을 **한 틱** `PlayerCommand(Vector2.Zero, CommandButtons.Exit, ExitIndex = 계단 문의 Exits 자리)` 로 돌린다 — 끊지 않은 판이 같은 틱에 계단 문 `Exit` 명령을 낸 것과 같은 틱이다(Doors 에는 적·대기가 없어 그 틱에 `Exit` 로 간다. 못 가면 `InvalidOperationException` — `CanSuspend` 조건이면 일어나지 않음).
  ⓑ `Phase == Exit` 이고 `ChosenExit` 가 계단 문이면(자동 조작 판이 계단으로 나간 틱, 사람이 문 틈을 밟은 틱) 틱을 더 돌리지 않는다 — `Advance` 를 부를 자리에서 대신 부른다.
  그다음 계단 문으로 `Advance` 하는 것과 **같은 정산**(① 짐 담기 + 계단 보상 ② `CloseRoom(계단 문)` ③ `NextReward = null`)까지만 하고
  새 `World` 를 만들지 않고 `RunSnapshot`(씨앗·시작 액트·직업·다음 액트 ID·번호·그 액트 `rooms_hash`(8.3 깊이와 같은 식)·짐·`RunStats`·공정성·걸린 시간·깊이·방 기록)을 돌려준다.
  이어 하기 생성자는 그 값으로 `RunState` 를 되살리고 다음 액트의 `PlanAct` → 1번 방(`first_room` 보상) → `Restore(carry)` — `Advance` ④⑤ 와 같은 함수(`Enter`)를 탄다. 그래서 **이어 한 판의 판 해시 = 끊지 않은 판**(기획 15절 — 시험 10.1 `Run`): 방 씨앗이 앞 방과 무관하고(3.4), 넘기는 것이 짐·`RunState` 둘뿐이다.
  **비교 기준**(v0.8.1): "끊지 않은 판" 은 끊은 판이 `Suspend` 한 틱에 계단 문 `Exit` 명령(ⓐ) 또는 같은 문 틈 밟기(ⓑ)로 나간 판이다 — 시험·자동 조작 판 전체 실행 모두 이 정의로 견준다.
  **판 수명 상태는 짐·`RunState` 에만 둔다**(v0.8.1, 11.2 규칙): 모듈 인스턴스(`ModuleContext` 에 등록한 객체의 필드)·정적 필드에 판 수명 상태를 두면 이어 하기(새 `ModuleContext`)에서 사라져 같음이 깨진다. 짐에 새 필드가 필요하면 WP1g 로 모은다.
  **저장 멤버 규칙**(v0.8.1 — v0.8 의 "공개 필드만" 을 바꿈): `RunStats`·`FairnessCounters` 의 상태는 **공개 읽기·쓰기 멤버**(공개 필드, 또는 공개 get·set 속성)이고 형은 값 형식·그 배열뿐이다. get 만 있는 속성(특히 배열·컬렉션)은 STJ 가 역직렬화 때 건너뛰어 조용히 0 이 되므로 금지 — `RunStats.DamageByWeapon` 은 `{ get; set; } = new float[WeaponSlots.SlotCount]`(6)이고 `WeaponSlotCount = 4` 상수는 없앤다.
  STJ 는 필드 포함 옵션으로 왕복한다. 시험(WP1f): 반사로 **공개 필드 + 공개 속성 전부**를 0 아닌 값으로 채워 왕복 → 다시 쓴 JSON 바이트 같음, get 만 있는 공개 속성·허용 밖 형이 하나라도 있으면 실패(규칙 강제).
  **모양 지문**(v0.8.1 — R41): `RunSnapshot` 에서 닿는 형 전부(짐·`CarriedSlot`·`RunStats`·`FairnessCounters`·`RoomRecord`·`RunDepth`)의 공개 멤버 (이름, 형) 목록과 거기서 닿는 열거형의 값 JSON 이름 목록(v0.8.2 — `StatKey` 값을 없애거나 바꿔도 깨지게)을 서수로 이은 해시를 시험이 계산해 `RunSnapshot.CurrentFormat` 옆 기대 값과 견준다 — WP3·WP4 가 `RunStats` 조각에 멤버를 더하면 시험이 깨지고, 고치는 사람이 `CurrentFormat` 과 기대 값을 함께 올린다. 다른 `Format` 의 저장은 버린다(아래).
  **정의가 안 맞으면**(이어 하기 생성자, `Restore` 전에 모두 확인 → `RunSnapshotMismatchException`): `Format` ≠ `CurrentFormat`(18에서 17은 예외로 읽는다), 시작·다음 액트·직업이 없음, `rooms_hash` 다름, 다음 액트 번호 다름(v0.8.2 — 시작 액트의 번호 + 시작 액트에서 `next_act` 를 따라간 걸음 수, 사슬에 없으면 불일치. 13.22), 짐의 정의 ID 가 없음(v0.8.1 — `Weapons`·`Passives`·`Blessings` 의 `Id` = 무기·패시브 정의, `Shrines` = 성소 보상 정의),
  `DamageByWeapon` 길이 ≠ 8, `IHeroCarry` 등록 여부와 `Carry` null 여부가 다름(`Carry` 는 `IHeroCarry` 가 없는 판 — WP3 없는 시험 — 에서만 null), `IHeroCarry.Validate` 가 이유를 돌려줌(시간 효과 ID·진화 짝 등 WP3 만 아는 것).
  앱은 그 판을 `run.json.bad` 로 치우고 로그 한 줄(8.3) — 예외가 `Restore` 안에서 터져 앱이 죽거나 짐 일부가 조용히 빠진 판으로 이어지는 길을 막는다. `Suspend` 는 `CanSuspend` 일 때만(아니면 예외).
  자동 조작 정책(WP4)은 방마다의 판단 상태를 월드가 바뀔 때 비운다 — 판단이 (`World`, 그 방 상태)의 함수여야 끊었다 이은 판이 같다. 로그용 목록(`DoorSkips` 등)은 판단에 쓰지 않는다.
- **방 입구 저장**(2026-12-28): 게임은 계단 저장 대신 `Checkpoint`를 쓴다. `Enter`가 방을 열기 직전에 판을 떠 둔 `RunSnapshot`이고, 이때 `Room`(`RoomEntry`)이 있으며 `NextActId`는 그 방의 액트다. 길 스테이지에서는 null이다.
  - `RoomEntry`: 액트 `rooms`의 자리, 고른 문의 보상·카드(종류와 ID만)·위험·원소, 이 액트에서 들른 상인 방 수와 상인 문이 보였는지. 그 밖의 것은 방 씨앗과 짐에서 다시 나온다.
  - 이어 하기 생성자는 `Room`이 있으면 그 방부터, 없으면(계단 저장) 다음 액트의 첫 방부터 연다. **같은 방을 다시 연 판의 해시 = 끊지 않은 판**(시험 `CheckpointTests` — 아홉 방 모두).
  - 형식 21. 20 이하의 저장은 `Room`이 없는 것과 같은 모양이라 읽는다. `Suspend`는 시험과 자동 조작의 비교 기준으로 남겨 두었고 게임 메뉴에서는 부르지 않는다.
- **`Conclude()`**(v0.7.1): 판이 끝난 방(마지막 방의 승리, 어느 방이든 패배·포기)은 `Exit` 에 닿지 않아 `Advance` 가 불리지 않는다 — 그 방을 같은 `CloseRoom` 으로 닫는다(`RoomRecord.Door = null`).
  `PlayScene` 이 `StageStep.Finished` 를 처음 받은 앱 틱에 한 번 부르고(3.3), 결과 화면·`RESULT`·`RecordResult`(`RunTime` = `ElapsedTicks`)·시나리오 시험은 그 뒤의 `RunState` 만 읽는다. 빠뜨리면 걸린 시간이 마지막 방만큼 짧아 기록 비교(8.3)가 틀린 값으로 고른다.
- **넓이 배율**(기획 10.8): `RunSession` 이 판 시작 때 쓰일 수 있는 맵(지금 액트 사슬의 모든 풀)을 한 번씩 펼쳐 `MapArea.WalkableCells`(6.11)를 세고 `AreaScale = clamp(칸 수 / 기준 맵 칸 수, min, max)`(`rules.rooms.area_scale`, 기준 `cathedral_arena`)를 `RoomStart` 에 넣는다. 감독이 동시 최대에 곱한다(반올림).
- **판의 끝**: 마지막 액트(다음 액트 없음)의 마지막 방이 끝나면 승리(위 표), 패배·포기는 v0.6 그대로. `RunState` 가 결과 화면·저장·`RESULT` 로그의 출처다(8.3·9절). 판 중간 저장은 액트 사이의 **계단 저장** 하나다(v0.8 — 위. 방 안·액트 1 에서 끄면 그 판은 끝, 기획 v0.8.1 2.5).
- **방 없는 월드**: `World(defs, seed, stage)` 처럼 `RoomStart` 없이 만들면 `World.Room == null` 이고 v0.6 처럼 그 액트의 보스 맵(없으면 첫 일반 맵) 하나에서 돈다(`RoomFlow` 꺼짐, `DifficultyMinutes = StageMinutes`). 시험·`--preview`·`--map` 만 쓴다. 게임 판은 늘 `RunSession` 이다.
- **생성자 둘**(v0.7.1): 방 월드는 `World(GameDefs defs, RoomStart room)` 하나로만 만든다 — 씨앗 = `room.Plan.RoomSeed`, 액트 = `room.Run.Act.Act`, 직업 = `room.Run.HeroClass` 라 서로 다른 값이 들어올 길이 없다. 방 없는 월드는 `World(defs, seed, stage?, heroClass?)` 그대로.

**결정 5 — 방 이벤트는 순수 함수 `RoomEvents.Schedule` 이 방 시계로 옮긴다**(WP1e 구현·시험, 감독 WP4 가 부름).

```csharp
public static class RoomEvents
{
    public static RoomSchedule Schedule(StageDef act, RoomPlan room, RoomRulesDef rules, int startClockTicks);
}
public sealed record RoomSchedule(IReadOnlyList<ScheduledEvent> Events, IReadOnlyList<PartDef> Replay);   // Replay = 지금 바로 적용할 상태형 이벤트(light_change), 시간 순
public readonly record struct ScheduledEvent(int ClockTick, PartDef Event);                           // 방 시계 순, 같은 틱이면 정의 순서
// v0.7.1 — light_change 매개변수 형은 계약(Core Defs/LightChangeParams.cs, WP1e-형): 6.12 의 받는 경로·값 목록. 부품 등록·방 안 적용은 WP4
public sealed record LightChangeParams(IReadOnlyList<LightSet> Set);
public readonly record struct LightSet(string Path, float[] Value);          // ambient·darkness·unit_min_light·hero_light.*·lights.<id>.*
// LightingState 에 더함: public void Apply(LightChangeParams change);       // 순수, 없는 lights.<id> 는 로딩 검사가 막음(13.5-1)
```

- 이벤트 시각은 `PartDef.At`(v0.7 — 로더가 스테이지 이벤트의 `at` 을 매개변수에서 꺼내 둔다, WP7)이고 **t** 다. 방 [t 시작, t 끝)(보스 방은 t 시작 이상)에 드는 이벤트만 그 방 것이고, 방 시계 = max(t − t 시작, `grace`)(기획 13.4).
- t < 방 t 시작인 `light_change` 는 `Replay`(시간 순). 그 밖의 지난 이벤트는 버린다. `startClockTicks`(`--start-at`) 보다 이른 방 이벤트는 `light_change` 면 `Replay` 뒤에 붙이고,
  **`miniboss`·`boss`(입장 이벤트)는 버리지 않고 방 시계 `startClockTicks` 로 옮겨 바로 내보낸다**(v0.8, 기획 v0.8.1 15절 — 정예·보스 방을 `--start-at` 으로 시작해도 생존이 끝날 수 있게), 나머지는 버린다. 보스 광폭화 시계는 감독(WP4)이 그만큼 흐른 것으로 친다.
- **`--start-at` 상한**(v0.8, 계약·구현 WP1f — v0.7.1 9절 규칙을 Core 한 곳으로): `RoomStartLimits.MaxStartClockTicks(room, rules)` = 일반 방 `SurviveTicks`(그 미만만), 정예 방 `elite_spawn_cap`(그 미만만), 보스 방 `null`(상한 없음).
  옵션 파싱(WP7)이 이것으로 64 를 내고, `RunSession` 생성자도 같은 함수로 `ArgumentOutOfRangeException`(앱을 거치지 않는 시험·시나리오의 잘못을 조용히 넘기지 않게).
- **방 이벤트 자리 검사**(v0.8, 13.5-23 ⑥ — 계약·구현 WP1f, 검사기 등록은 WP4): `RoomEvents.CheckPlacement(StageDef act, RoomRulesDef rules) → IReadOnlyList<DataError>` — 이벤트를 위와 같은 규칙으로 방 시계에 놓은 뒤
  ① `RoomEvents.StrongKinds`(`escort`·`ring` — 기획 "강한 적·포위 고리")가 방 시계 `StrongEarliest`(0:20) 전이면 **오류**(`miniboss`·`boss` 입장은 예외),
  ② 2번 방부터의 일반 방에 생존 끝 `ClimaxWindow`(0:45) 안의 `RoomEvents.ClimaxKinds`(`march`·`ring`·`escort`) 이벤트가 없으면 **경고**. 상수·종류 목록은 Core 상수다(기획 13.5-23 의 수 — 데이터 아님, `RoomMapRules` 와 같은 까닭).
  이벤트 종류 이름은 `PartDef` 의 종류 문자열로만 본다(매개변수 형은 WP4 — 몰라도 됨).
  `Replay` 는 `World(defs, RoomStart)` 생성자가 첫 틱 전에 `LightingState.Apply` 로 적용한다(v0.7.1 — 결정 1 표). 감독은 방 안에서 시각이 된 `light_change` 만 같은 함수로 적용한다.
- 생존 단계가 끝나면 감독이 남은 `Events` 를 버린다(이 함수 밖 — 감독 상태). `entry:` 바꾸기는 이벤트 부품이 한다 — 문 하나(`miniboss`·`boss`·`at_entry` 만 있는 생성)는 `Room.RemapEntry`, 목표 문이 있는 행진은 `Room.RemapMarch(at_entry, toward_entry)`(v0.8: 거울판 방이면 둘 다 안에서 짝 이름을 먼저 — 부품은 따로 할 일이 없다).
  **v0.8.1 시작 문 기준 바꾸기**(기획 v0.8.3 2.4 "바꾸기는 한쪽만이다"): 이벤트의 **시작 문**(`entry:`)이 **들어온 문일 때만** 그 이벤트를 바꾼다 — 시작 문은 맞은편으로, 행진이면 목표 문에서 들어온 문 ↔ 맞은편만 맞바꾼다(목표가 맞은편이었으면 들어온 문이 됨 — 시작한 문으로 다시 가지 않게, 나머지 두 문은 그대로). 시작 문이 들어온 문이 아니면 시작·목표 모두 그대로다(목표 문이 들어온 문인 행진도 그대로 — 주인공이 들어온 쪽으로 가로지를 뿐 등 뒤에서 쏟아지지 않는다).
  예: 6:30 행진(`at_entry gate_se`·`toward_entry gate_nw`)은 `gate_sw` 로 들어온 방에서 그대로, `gate_se` 로 들어온 방에서 `gate_nw` → `gate_se`. 보스(`entry:gate_ne`)는 보스 방이 늘 `gate_sw` 로 들어오므로 그대로 `gate_ne` — 맞은편이다.
  v0.7.1 의 **서로 바꾸기**(들어온 문 ↔ 맞은편)는 없앴다: 맞은편 문에 적힌 이벤트(보스 `gate_ne`, 2번 방 행진·7·8번 방 대장의 `gate_ne`, 5·7·8번 방의 `gate_nw`)를 주인공이 **막 들어온 문**으로 옮겨, 해골왕이 모든 판에서 방 시계 0:03 에 주인공 등 뒤 문으로 나왔다(시험 `fromSw.RemapEntry("gate_ne") == "gate_sw"` 가 그 동작을 굳히고 있었다 — WP1f #8 에서 고침).
  13.5-23 ⑤ 는 들어올 수 있는 문마다(거울판 포함) 바꾼 뒤 **시작 문 = 들어온 문이면 오류**(맞은편 문이 없는 맵 등), 행진의 시작 문 = 목표 문이면 오류를 본다.

---

## 4. 이동·충돌·길찾기

### 4.1 좌표와 단위 (v0.3: 등각 아레나의 화면 픽셀)

- 월드 좌표 = **아레나 그림의 화면 픽셀**(`float`, 기획 10.1 — 조사 문서의 안 A). 유닛 위치 = **발 위치**(기획 8.1). 속도 px/s 는 화면 어느 방향이든 같고,
  몸 충돌 원은 화면에서 동그라미다. 각도는 데이터에서 도(°), 로딩 때 라디안.
- 이유: v0.2 설계(AABB 카메라·생성 띠·원 충돌·16px 격자·"도형이 정본")가 그대로 서고, 바뀌는 것은 맵을 만드는 곳뿐이다.
  직교 타일 좌표(안 B)는 화면 사각형이 회전한 사각형이 되어 `CameraMath`·생성 띠·화면→월드 변환을 다시 짜야 하고, 얻는 것은 "세로가 느린 원작 느낌" 뿐이다.
- **`IsoMath`**(Core `Map/`, WP1b 계약) 한 곳에서만 바꾼다. N = 하위 타일 수(메가타일 수 × 2), Hc = 그 층의 벽 기둥 높이(L1·L2 160), H = Hc − 32.

| 무엇 | 식 |
|---|---|
| 하위 타일 (tx, ty) 바닥 마름모 중심 C | `(32N + 32(tx − ty), H + 16(tx + ty) + 16)`. 꼭짓점: 위 `C − (0,16)`, 아래 `C + (0,16)`, 왼 `C − (32,0)`, 오른 `C + (32,0)` |
| 역변환(실수) | `u = (x − 32N)/32`, `v = (y − H − 16)/16` → `tx = (v + u)/2`, `ty = (v − u)/2`. 칸 번호 = 반올림 |
| 축 | tx 가 늘면 화면 오른쪽 아래, ty 가 늘면 왼쪽 아래. 변: `tx = 0` 왼쪽 위(nw), `ty = 0` 오른쪽 위(ne), `tx = N−1` 오른쪽 아래(se), `ty = N−1` 왼쪽 아래(sw) |
| 외곽 상자 | `64N × (32N + H)`. 스테이지 1(N 40) 2560×1408, 스테이지 2(N 44) 2816×1536. 카메라·`World.MapSize` 는 이 상자 |
| 맵 경계 | 하위 타일 N×N 전체를 덮는 큰 마름모: 위 `(32N, H)`, 오른 `(64N, H + 16N)`, 아래 `(32N, H + 32N)`, 왼 `(0, H + 16N)`. 밖은 맵 밖(어둠) |

- 기획 10.1 의 `Y0 = 160`(외곽 높이 32N + 160)은 **`H = Hc − 32 = 128`** 로 정했다. 맨 위 칸(0,0)의 벽 꼭대기가 정확히 y = 0 에 닿는 값이고, 시제품 `arena40`(2560×1408)과 같다. `[해석]`
- 데이터의 위치(입구 바깥 시작점·진입점, 기준점, 주인공 시작, 점 빛 `at`)는 **하위 타일 좌표(실수)** 로 적고(기획 10.1 과 같은 단위), 로딩 뒤 `IsoMath` 로 월드로 바꾼다.
  **칸 중심 = 정수 좌표**다: 칸 (tx, ty) 는 `[tx−0.5, tx+0.5) × [ty−0.5, ty+0.5)`. 그래서 N×N 맵의 기하 중심은 `((N−1)/2, (N−1)/2)`(N 40 → 19.5),
  변 가운데 메가타일 2개로 연 문의 틈 중심도 19.5 다(6.11 예). v0.2 의 손 좌표(`[775, 495]` 꼴)는 더 쓰지 않는다.
- **타일 좌표와 월드 좌표를 형으로 나눈다**(계약 WP1b): 정의 안의 타일 좌표는 `TileCoord`(`readonly record struct TileCoord(float Tx, float Ty)`, JSON `[tx,ty]`)이고 이름에도 `Tile` 을 붙인다
  (`EntryDef.OutsideTile`·`InsideTile`, `HeroStartDef.Tile`, `MapDef.AnchorsTile`, `PointLightDef.AtTile`). `Vector2` 와 섞이면 컴파일러가 잡는다.
  월드 좌표가 필요한 묶음은 **`World.Resolved`(`ResolvedMap`)** 만 읽는다: 로딩 때 한 번 `IsoMath` 로 바꾼 `Entries`(ID → 바깥·진입점 월드 px), `Anchors`(ID → 월드 px), `HeroStart`(월드 px·방위).
  감독·행진·보스 입장(WP4), 점 빛(WP5), 길 검사 13.5-6(WP2)이 각자 `IsoMath` 를 부르지 않는다 → 타일 좌표 `(4,20)` 이 월드 px 로 쓰여 맵 왼쪽 위 어둠에 조용히 생기는 일이 없다.
- **방향 → 시트 열**: `FacingMath.ToColumn(dir, dirs)` 한 곳(WP1 이 `Facing` 대신 `FacingMath` 로 이름을 정함 — 개체 `Facing` 필드와 겹치지 않게).
  원작 시트의 8·16방향은 **땅 위 방향을 등각으로 그린 것**이라(남서 그림 = 화면 `(−32, +16)` 쪽), 열을 고르기 전에 화면 방향의 y 를 2배 한다
  (`FacingMath.IsoYScale = 2`, 계약 변경 WP1b): `angle = atan2(−dx, 2·dy)` 를 0..360 으로, `열 = round(angle / (360/방향 수)) mod 방향 수`.
  남 0°·서 90°·북 180°·동 270° 기준과 열 순서(S, SW, W, NW, N, NE, E, SE — 16방향은 그 사이를 나눔)는 brief 4절 그대로다.
  - **역과 방위도 같은 보정을 쓴다**(WP1 코드의 `FromColumn`·`ToVector` 를 WP1b 가 고침): `FromColumn(열, dirs)` = 각도 θ 에서 `normalize(−sin θ, cos θ / IsoYScale)` → `ToColumn` 의 역이 되어
    8·12·16방향 왕복이 선다(보정 없이 두면 16방향 열 3 → 열 2 로 밀려 `--preview` 가 방향을 하나씩 건너뛴다).
    `ToVector(Compass)` 의 대각선은 **등각 대각선** `normalize(±2, ±1)`(남서 = `(−2, 1)`) — 데이터의 방위(`hero_start.facing`, 행진 `heading`)는 땅 위 방위이고 원작 그림 방향과 같다.
    화면 45° `(−1, 1)` 로 두면 16방향 열로는 남남서가 된다.
  `--preview sprites` 에서 8·16방향을 돌려 맞는지 보고, 틀리면 `IsoYScale`(1 = 보정 없음)과 `ColumnOffsetDegrees` 두 상수만 고친다.
- **걷기 재생 배율**도 땅 기준 속도로 센다: `AnimClock` 재생 배율 = `|(vx, IsoYScale·vy)| / base_speed`(`base_speed` = 화면 가로로 걸을 때의 px/s, 6.3).
  계산은 **`AnimClock.WalkRate(vel, baseSpeed)`(= `FacingMath.GroundSpeed(vel) / baseSpeed`) 한 곳** — 주인공(WP3)·적(WP4)·미리보기·시체(WP5)가 식을 따로 쓰지 않는다.
  원작 걷기 그림은 땅 위 걸음에 맞춰 그려져, 화면 세로로 같은 화면 속도로 걸으면 땅 거리는 두 배다 — 화면 속도로 재면 세로 걷기에서 발이 미끄러진다(기획 4.1·8.1, 확인은 `--preview enemies` 의 방향별 걷기). `[해석]`

### 4.2 충돌 도형과 내비 격자 (v0.3: 타일 배치에서 만든다)

- **정본 = 저장소의 타일 배치 + 타일 성질 표**: 맵 `layout`(6.11) → Core `ArenaLayout.Expand` → `ArenaGrid`(하위 타일마다 걷기 막힘·투사체 막힘)
  → WP2 `ArenaCollision.Build(ArenaGrid)` → `IReadOnlyList<CollisionShape>`(타일셋·`IsoMath` 는 `ArenaGrid` 가 가진다). 같은 메가타일 번호가 그림(가져오기 도구가 원작 CEL·MIN 으로 굽는다)과 충돌(성질 표)을 함께 정하고,
  성질 표는 가져오기 도구가 원작 SOL 과 대조한다(1.4) → "그림과 충돌이 어긋날 수 없다"(요구 3)가 원작 타일에서도 선다. Core 는 SOL·CEL 을 모른다.
- 기획 10.1 은 "SOL 이 정본, 가져오기 도구가 충돌 다각형을 `Assets/` 에 쓴다" 였다. 그러면 충돌이 자원에 묶여 클론 직후·CI 에서 길 검사·내비 시험·시나리오가 모두 못 돈다
  (기획 20절이 넘긴 질문). 성질 표는 우리가 쓰는 메가타일 십여 개의 "어느 하위 칸이 막혔나" 라는 사실만 담고(그림·소리 바이트 없음), 원본과 다르면 가져오기가 실패하므로
  두 길의 결과는 같다. `[해석]`
- **도형 만들기**(`Nav/ArenaCollision`, WP2):
  1. 막힘 종류마다(걷기: `w`·`W`·`x`·`X`, 투사체: `m`·`M`·`x`·`X`, 6.11 — v0.5 글자) 하위 타일 칸을 타일 공간에서 **탐욕 직사각형**으로 묶는다(행 우선, 결정적).
  2. 타일 공간 직사각형은 등각 변환(아핀)으로 화면의 **평행사변형** = 볼록 다각형 하나가 된다. 둘레 벽은 문 틈을 포함해 십여 개, 기둥은 하나씩.
  3. 도형마다 `BlocksWalk`·`BlocksProjectiles`·`IsBoundary`. 걷기만 막는 칸(`w`·`W`)은 `BlocksWalk` 만, 투사체만 막는 칸(`m`·`M`)은 `BlocksProjectiles` 만.
     **원본 사실**(v0.4, diabdat 직접 확인): L1 앞둘레 턱 메가타일 18·19·20·24 는 하위 칸 4개가 모두 SOL 15(Solid·BlockLight·BlockMissile·Transparent) = `X` 다 — 걷기도 투사체도(시야도) 막는
     하위 칸 두 줄 두께의 벽이다. 뒷벽(메가타일 1·2)은 한 줄만 막히고 나머지 반은 바닥이다. 그래서 둘레에는 걷기만 막는 칸(`w`·`W`)이 없다(v0.6: 안쪽 방의 창살이 `w` 를 처음 쓴다, 6.11). "낮은 턱은 투사체 통과" 는 원본과 다르므로 쓰지 않는다
     (기획 v0.5 10.1·10.2 도 같은 사실로 고쳤다 — 앞 턱은 보기에만 낮은 두 줄 두께 벽, 기획 의도 차이는 MVP 에 없음). 투사체가 앞둘레를 넘어야 할 기획 이유가 생기면 그때 성질 표에 `design_diffs`(이유 필수, `sol_known_diffs` 와 따로)를 더한다(6.11).
  4. 맵 경계 = 바깥 마름모(4.1). 밖은 맵 밖이고 입장 중인 유닛만 지나간다(기획 2.4).
     **둘레 도형**: 타일셋 `borders` 와 문 끝 조각(`end_a`/`end_b`)에서 온 막힌 칸의 도형은 `IsBoundary = true` 다. 장애물 통과 유닛(`phase_through`)도 이 도형에는 막힌다(4.7-3).
     → 핀드가 기획 8.3 "안쪽 장애물만 무시, 둘레 벽(타일 테두리 칸 전부)과 맵 바깥은 막힘" 대로 둘레 벽 칸 안으로 들어가지 않는다(벽 기둥에 가려 안 보이고 투사체로 못 맞히는 자리에서 주인공을 때리는 일을 막는다).
     (v0.6) 둘레 표시는 **메가타일 자리**(테두리 줄·문 끝)로 정한다 — 안쪽 방의 바깥 벽을 둘레에 겹쳐 놓아(`over_border`, 6.11) 번호가 바뀌어도 그 칸은 둘레다(그 너머는 맵 밖이라 핀드가 들어갈 곳이 아님).
     안쪽 방의 나머지 벽·짧은 벽·창살은 안쪽 장애물이라 핀드가 넘는다(기획 8.3·열린 질문 30).
  - 같은 목록에서 ① 충돌 해소(정확한 도형) ② 내비 격자 clearance ③ 투사체 막음 ④ `--debug-nav shapes` 를 만든다. 그림은 이 목록으로 만들지 않는다(가져오기 도구가 같은 배치로 굽는다).
  - 시야 막힘(성질 대문자, v0.5)은 도형을 만들지 않는다. 시야는 하위 칸 단위로 보므로 `VisibilityField` 가 `ArenaGrid.BlocksSight` 를 칸 그대로 읽는다(4.11). `ArenaCollision` 은 바뀌지 않는다.
- 흙처럼 그림이 32px 떠 보이는 막힌 칸도 충돌은 그 칸 자리다(기획 10.1, 보이는 것과 32px 어긋나는 것이 정상).
- 원작의 "대각선 걸음은 두 옆 칸이 비어야 함" 은 두지 않는다 — 다각형 충돌과 격자의 코너 자르기 금지가 대신한다(기획 10.1).
- **격자**: 칸 16px, **외곽 상자 전체**. 스테이지 1 160×88 = 14,080칸(통과 약 5,400), 스테이지 2 176×96 = 16,896칸(통과 약 6,500).
  마름모 밖 칸은 clearance 가 음수(맵 밖)라 처음부터 막힘이다. 통과 칸 수가 v0.2(6,144)와 비슷해 필드·A* 비용도 비슷하고, 배열만 상자 크기로 잡는다.
  가장 작은 유닛 반경 9, 통로 80px = 5칸이라 충분히 곱다. 8px 는 필드 비용이 4배인데 얻는 것이 적다.
- **clearance 장(여유 거리)**: 칸 중심에서 가장 가까운 걷기 막힘 도형·맵 경계(바깥 마름모)까지의 **부호 있는 거리**(px, 도형 안·맵 밖이면 음수)를 정확히 계산해 `float[]` 로 둔다.
  도형 25개 안팎(v0.6 안쪽 방 배치로 40~60개 — 짧은 벽 줄·방 벽이 직사각형 몇 개씩, 여전히 같은 자릿수) × 칸 1.7만 ≈ 40만~100만 번 거리 계산 → `ObstacleIndex`(64px 칸) 로 후보를 줄여 스테이지 시작 때 수 ms. 장애물이 움직이지 않으므로 한 번만 만든다.
  - "반경 r 유닛이 이 칸에 설 수 있다" = `clearance ≥ r`. 장애물을 반경만큼 부풀려 칸에 찍는 방식과 같은 뜻이지만, 칸 반올림 없이 **실수 거리**라 80px 틈이 칸 경계 때문에 막히는 문제(리뷰 M1)가 줄어든다.
  - 입장 중인 유닛은 격자를 쓰지 않는다(직선).
  - 기울기(이웃 칸 clearance 차)는 "벽 안으로 밀려 들어간 유닛이 나갈 방향" 으로 쓴다.

### 4.3 무리용 플로우 필드

- **누가**: `movement: flow` 인 적(일반·정예·우두머리)이 "주인공 쪽으로"(`SeekHero`) 이동 의도를 낼 때. 몸 크기 2등급으로 필드를 둘 둔다.

| 필드 | 통과 조건 | 쓰는 유닛 |
|---|---|---|
| `S` | clearance ≥ `NavConst.FieldS` (16) | 몸 반경 ≤ 16 (해골·좀비·궁수·폴른 원·핀드·염소인간·산성 짐승·블랙 데스·오버로드 16, 대부분의 정예) |
| `M` | clearance ≥ `NavConst.FieldM` (26) | 몸 반경 16 초과 (썩은 시체 19, 머드맨 18, 정예·우두머리 썩은 시체 22·22(우두머리는 최종 크기 1.6 으로 잘림, 6.5), 정예·우두머리 오버로드 18·21, 우두머리 머드맨 24 등). 26 을 넘는 flow 유닛은 데이터 검증에서 경고 |

- 문턱 값은 `NavConst` 한 곳에 두고 필드·길 검사(13.5-5)·생성 위치 검사가 같이 읽는다.
- **계산**: 목표 = 주인공. 주인공 둘레 (주인공 반경 + 16)px 안의 그 필드 통과 칸을 모두 시작점(거리 0)으로 하는 다중 시작 다익스트라.
  **그 반경 안에 통과 칸이 없으면**(주인공이 모서리·벽에 바짝 붙어 `M` 문턱을 넘는 칸이 근처에 없음) 주인공 칸에서 BFS 로 찾은 가장 가까운 그 필드 통과 칸들(같은 거리 전부)을 시작점으로 한다.
  8방향, 비용 10/14(정수), **대각선은 두 직교 이웃이 모두 통과 가능할 때만**(코너 자르기 금지). 결과: `ushort dist[]`(65535 = 못 감), `byte dir[]`(가장 작은 이웃 방향).
  우선순위 큐는 A* 와 같은 이진 힙. 통과 칸 5~7천(4.2) 기준 0.1~0.2ms(마름모 밖 칸은 처음부터 막힘이라 돌지 않는다).
- **갱신 주기·분산**: 주인공이 다른 칸으로 옮겼을 때만 다시 계산하되, `S` 는 `Tick % 6 == 0`, `M` 은 `Tick % 6 == 3` 에만 한다(각 0.1s 주기, 한 틱에 둘이 겹치지 않음).
  계산은 한 틱 안에서 동기로 끝나므로 **필드 한 벌을 제자리에서** 다시 쓴다(읽는 쪽이 반쯤 된 필드를 볼 일이 없다). **범위는 맵 전체**: 통과 칸이 5~7천이라 범위를 자를 이유가 없다.
- **방향 읽기**: 유닛 위치를 둘러싼 4칸의 `dist` 를 이중선형 보간해 기울기를 구한다(격자 계단 모양 없이 부드러운 흐름). 4칸 중 못 가는 칸이 섞이면 자기 칸의 `dir` 을 쓴다.
  못 가는 칸(dist 65535)에 있으면 clearance 기울기로 빠져나온다.
- **가까우면 직진**: 주인공까지 200px 안이고 길이 트이면(4.5 길 트임 검사, 자기 반경) 필드 대신 주인공 쪽으로 곧장 간다. 길 트임 검사는 비싸므로 적마다 6틱에 한 번(`id % 6` 으로 분산), 결과를 `NavAgentState` 에 저장해 둔다.
- **끼임 감지**: 쫓는 중인데 1초 동안 4px 도 못 움직였고 공격 사거리 밖이면, 0.5초 동안 진행 방향의 옆(왼쪽/오른쪽은 `Ai` 난수)으로 비켜 간다.
- 위 규칙은 전부 WP2 의 `Navigator`(4.4 끝) 안에 있다. 적 부품은 "주인공 쪽으로" 라는 의도만 낸다.

### 4.4 개별 유닛용 A*

- **누가**: `movement: astar` (중간 보스·보스, E 단계 아군). 동시에 많아야 4~6.
- **격자**: 같은 16px 격자, 통과 조건 `clearance ≥ 자기 반경`.
- **알고리즘**: 8방향, 비용 1 / √2(실수), 휴리스틱 옥타일 거리(허용적), 같은 f 면 h 가 작은 쪽. 대각선은 두 직교 이웃이 통과 가능할 때만(코너 자르기 금지).
- **자료구조**: 직접 만든 **이진 힙**(배열, 칸 번호 → 힙 위치 표로 decrease-key 지원). 칸별 `g`, `parent`, `stamp`(이번 탐색 번호) 배열을 미리 잡아 두고
  `stamp` 가 다르면 "아직 안 봄" 으로 친다 → 탐색마다 배열을 지우지 않는다. 할당 0.
- **시작·목표가 막혔을 때**: 시작 칸이 막혀 있으면(밀려 들어감) 반경 3칸 안 가장 가까운 통과 칸에서 시작한다. 3칸 안에도 없으면 경로 없이 clearance 기울기로 0.25s 움직인 뒤 다시 요청한다.
  목표 칸에 못 들어가면(주인공이 큰 몸이 못 가는 틈에 있음) 탐색 중 h 가 가장 작았던 칸까지의 경로를 돌려준다(갈 수 있는 가장 가까운 곳).
- **경로 다듬기**: 끈 당기기(string pulling). 현재 점에서 길 트임 검사(4.5, 자기 반경)가 통과하는 가장 먼 경유점으로 건너뛴다. 결과는 꼭짓점 몇 개짜리 꺾은선.
- **따라가기·재계획**: 경유점 8px 안이면 다음으로. 재계획 조건: 0.5s 지남, 목표가 마지막 목표에서 32px 넘게 움직임, 끼임 감지. 목표까지 길이 트였으면 A* 없이 곧장 간다.
  요청은 `Navigator` 가 내비 안 줄에 세우고 `Navigation` 단계가 틱당 최대 2건 처리한다. 결과는 그 적의 `NavAgentState` 안 **고정 길이 경유점 배열**(`InlineArray(16)`, 넘치면 앞 16개 + 끝에서 재계획)에 바로 쓴다.
  결과가 오기 전에는 직전 경로나 직진을 쓴다.

**이동 의도와 `Navigator` — 적 부품과 내비의 경계**

적 부품(WP4)은 길을 직접 다루지 않고 틱마다 **이동 의도**만 쓴다. 의도를 실제 희망 속도로 바꾸는 일(플로우·A*·직진·끼임·미끄러짐)은 WP2 의 `Navigator` 가 `Locomotion` 단계에서 한다.
행진·호위 따라가기·도망·거리 유지가 모두 같은 길 처리를 타므로 장애물 미끄러짐이 한 곳에 모인다. 호출은 WP2 → (의도 읽기) 한 방향뿐이다.

```csharp
public enum MoveKind : byte { Hold, SeekHero, SeekPoint, Away, Heading, Straight }   // 계약 (WP1)
public struct MoveIntent
{
    public MoveKind Kind;
    public Vector2 Point;       // SeekPoint 의 목표, Away 의 도망칠 기준점
    public Vector2 Dir;         // Heading(행진)·Straight(입장·돌진) 방향
    public float SpeedMul;      // 1 = Enemy.MoveSpeed 그대로. 돌진처럼 자기 속도가 있으면 그 비율
}
// Hold: 멈춤. SeekHero: 정의 movement(flow/astar/direct)대로 주인공에게. SeekPoint: astar 면 A*, 아니면 직진 + 미끄러짐.
// Away: 기준점 반대로 + 미끄러짐. Heading: 방향 고정 + 미끄러짐. Straight: 미끄러짐 없는 직선(입장·돌진. 막히면 충돌 단계가 멈춘다)
```

- `Navigator` 가 적마다 쓰는 상태(`NavAgentState`: 길 트임 캐시, 끼임 타이머·비켜 가기 방향, 경로 경유점·번호·재계획 시각, 막힘 타이머)는 WP2 조각 파일 `Enemy.Nav.cs` 에 둔다.
- `Navigator` 는 "희망 방향으로 실제 이동이 0.5s 넘게 막힘" 을 공통 필드 `Enemy.MoveBlockedTime` 에 적는다. `kite` 가 물러날 수 없을 때 제자리에서 쏘는 판정(기획 8.3), 돌진이 장애물에 닿아 끝나는 판정에 쓴다.

### 4.5 선분 검사 — 길 트임·투사체 길

v0.4 까지 "시야 검사" 라 부르던 것이다. 주인공 시야(안개, 4.11)와 헷갈리지 않게 v0.5 에서 **길 트임**으로 이름을 바꿨다(기획 10.7 "용어" — 시야는 시야 막힘 칸 기준, 길 트임은 걷기 clearance 기준). 함수 이름은 그대로다.

- `INavWorld.HasClearLine(a, b, radius)`(길 트임): 선분을 4px 간격으로 걸으며 그 점의 clearance(이중선형) ≥ radius 인지 본다. 플로우 직진 판단·A* 다듬기·돌진 시작 조건·분열체 튕김에 쓴다.
- 투사체 막음은 격자가 아니라 **정확한 도형**으로 한다: `ObstacleIndex`(64px 칸마다 걸치는 도형 번호 목록)로 후보를 고르고 선분-도형 교차 검사. 대상은 `blocks_projectiles` 도형만.
  원거리 적의 "쏠 수 있나" 도 같은 함수(`INavWorld.ProjectileLineClear(a, b)`)로 본다. v0.5: 쏘려면 이것에 더해 주인공에게 **또렷이 보여야** 한다(4.11·6.6).
- 셋(길 트임·투사체 길·시야)은 서로 다른 성질을 본다: 길 트임 = 걷기 막힘 도형의 clearance, 투사체 길 = 투사체 막힘 도형, 시야 = 시야 막힘 칸(성질 표 대문자, 4.11).
  L1 기둥은 앞 둘을 막고 시야는 막지 않는다(원본 SOL 13).

### 4.6 조향·적분

1. **희망 속도**: `Navigator` 가 이동 의도 → 방향을 정하고 × `Enemy.MoveSpeed`(WP4 가 버프·둔화·광폭화·접두사를 반영해 매 틱 쓴 값) × `SpeedMul`.
2. **분리(separation)**: 공간 해시로 이웃을 찾아, 거리 d < (rᵢ + rⱼ + 8) 인 이웃마다 `방향(나 − 이웃) × (1 − d/(rᵢ+rⱼ+8))` 를 더한다. 희망 방향에 가중 1.2 로 더한 뒤 정규화 × 속도.
   멈춰 있는(`Hold`) 이웃은 가중 2 로 피해 돌아가게 한다. 이웃은 가까운 순 최대 8개만 본다.
   주인공이나 지점을 추적하는 적은 분리 후 약 0.18초 앞(10~20px)의 벽까지 거리를 살핀다. 몸 바깥에 반 칸(8px) 여유를 두도록 방향을 틀되, 좁은 통로에서 여유가 늘지 않으면 원래 방향을 유지한다. 통과 반경은 그대로이며 돌진과 장애물 통과 이동에는 적용하지 않는다.
3. **가속 제한**: 속도 변화량을 초당 (속도 × 8) 로 제한해 방향 떨림을 줄인다.
4. **넉백**: `KnockbackVel = 방향 × 거리 / 0.12`, 0.12s 동안 희망 속도 대신 더한다. 넉백 저항·주인공 `knockback_taken_pct` 는 `DamageResolve` 가 거리에 이미 곱해 둔다.
5. `Pos += Vel × Dt`.

- **겹친 점(d < 1e-4)**: "방향(나 − 이웃)" 이 정의되지 않는다. 이때 방향 = `MathX.TieAngle(idA, idB)`(두 개체 ID 의 해시로 정한 각도, 상대 쪽은 반대 방향).
  같은 입구에서 같은 직선으로 들어온 행진 20마리, 분열 3마리, 겹친 소환이 이 규칙으로 결정적으로 벌어진다. 4.7 의 원-원 해소도 같은 함수를 쓴다.

### 4.7 충돌 해소

순서가 중요하다: **부드러운 것 → 단단한 것**.

1. **적-적**: 해시에서 쌍(i<j)을 찾아 겹침 = rᵢ + rⱼ − d > 0 이면 질량(r²) 비로 나눠 민다. 2회 반복. 장애물 통과(`phase_through`) 유닛도 적끼리는 민다.
   입장 중·등장 중(`Entering`·`Emerging`) 적은 해시에 없으므로(4.8) 밀지도 밀리지도 않는다. 진입점에 닿아 `Active` 가 되는 틱부터 4.6 의 겹친 점 규칙으로 벌어진다.
2. **주인공-적**(기획 4.1): 일반 적·정예는 주인공을 질량 무한 원으로 보고 적만 밀린다. 주인공에 닿은 적 수를 `Hero.TouchingCount` 에 쓴다(3 이상이면 다음 틱 주인공 이동 ×0.6, WP3 가 읽음).
   중간 보스·보스·반경 20 이상 적은 주인공에게 단단하다 → 주인공이 밀린다.
3. **장애물·경계**: 원-도형 최근접점으로 밖으로 민다(미끄러짐이 저절로 생긴다). 다각형은 변마다 최근접점. 오목 다각형(덤불 띠)도 변 단위라 문제없다.
   원 도형의 **중심에 정확히 놓인** 유닛은 최근접점 방향이 없으므로 clearance 기울기, 그것도 0 이면 `MathX.TieAngle(id, 도형 번호)` 방향으로 민다.
   `Enemy.PassThroughObstacles`(`phase_through` 가 켬) 유닛은 `IsBoundary` 가 아닌 장애물을 건너뛰고, 둘레 도형(`IsBoundary`, 4.2-4)과 바깥 마름모에는 막힌다. 입장 중 유닛은 둘 다 건너뛴다.
4. 마지막에 아직 도형 안이면(좁은 틈에 여럿이 몰린 경우) clearance 기울기로 한 번 더 민다.

### 4.8 공간 해시

- 칸 32px(가장 흔한 상호작용 거리 rᵢ+rⱼ+8 ≈ 32), 외곽 상자 기준 80×44 = 3,520칸(스테이지 1)·88×48 = 4,224칸(스테이지 2). 마름모 밖 칸은 늘 비어 있다.
- **넣는 것**: `Life == Active`(또는 `Stunned`) 인 적만. 입장 중·등장 중(`Entering`·`Emerging`) 적은 **위치와 상관없이** 넣지 않는다 → 조준·맞음 판정·장판·분리에서 모두 빠진다.
  기획 2.4 "입장·등장 중에는 피해를 주지도 받지도 않음" 을 규칙 하나로 지킨다(맵 안 진입 구간에서도 유도 미사일이 무적 유닛을 고르지 않는다).
- **계수 정렬 방식**: 칸별 개수 세기 → 누적합 → `entries[]` 에 채우기. 배열 3개를 재사용하므로 할당 0, O(n).
- **질의 계약 `ISpatialQuery`**(WP1 계약, WP2 구현, 시험용 전수 구현은 `TestKit/BruteForceSpatial`):

```csharp
public interface ISpatialQuery
{
    int Query(Vector2 center, float radius, Span<int> denseIdx);              // 적 중심과 center 의 거리 ≤ radius 인 적
    int QueryCapsule(Vector2 a, Vector2 b, float radius, Span<int> denseIdx); // 적 중심에서 선분 a→b 까지 거리 ≤ radius 인 적(투사체 이동 선분 둘레)
    int CellCount(int cx, int cy);                                             // 칸(32px) 하나에 든 적 수(조준 densest). 이것만 칸 단위
}
```

- **결과는 거리로 거른 정확한 집합이다**(WP1 코드): 구현은 칸으로 고른 후보를 다시 거리로 걸러 위 조건을 만족하는 적만 돌려준다 → 맞음 판정·장판·폭발이 반경 밖 적을 맞히지 않는다.
  적 반경은 부르는 쪽이 `radius` 에 더한다.
- 결과는 적 저장소의 **밀집 인덱스**이고 그 틱 `EndTick` 압축 전까지만 유효하다. 결과 순서 = 칸 순서 + 칸 안 삽입 순서 → 결정적.
- **넘침**: 결과 칸이 모자라면 칸 순서대로 앞에서부터 채우고 **실제 개수(채운 수보다 클 수 있음)** 를 돌려준다. 가까운 순이 정확해야 하는 호출자(분리)는 128칸으로 질의하고,
  돌려받은 수가 128 을 넘으면 반경을 절반으로 줄여 다시 질의한다. 넘침 처리도 결정적이다.
- 주인공 투사체가 적을 찾을 때 반경 = 투사체 반경 + 최대 적 반경(정의 로딩 때 구함).

### 4.9 규모 목표와 60fps 예산

| 항목 | 기획 상한 | 성능 목표(시험 규모) |
|---|---|---|
| 살아 있는 적 | 300 (절대 360) | **500** |
| 주인공 투사체 / 적 투사체 | 400 / 200 | 600 / 300 |
| 장판·예고 | 독 웅덩이 20 + 무기 장판 수십 | 80 |
| 보석 | 300 + 더미 | 300 |
| 시체 / 빛 / 피해 숫자 | 150 / 64 / 120 | 같음 |

**합격 기준은 아래 표 하나다**(다른 절·완료 기준의 성능 숫자는 이 표를 가리킨다).

| 무엇 | 어떻게 재나 | 완료 기준 | 회귀 감지(느린 PC·CI) |
|---|---|---|---|
| 스테이지 틱 1회 (적 500·투사체 600) | `Perf` 시험, `Fixtures/perf_scenario.json`, Release, 이 개발 PC, 워밍업 600틱 뒤 3,600틱 | 평균 ≤ 2.0ms, p99 ≤ 4.0ms | 평균 < 4ms |
| 그중 Navigation + Locomotion + Collision | 같은 시험의 단계별 시간 | 평균 ≤ 1.0ms (필드 갱신이 있는 틱은 +0.4ms 까지) | — |
| 틱 중 GC 할당 | 같은 시험, `GC.GetAllocatedBytesForCurrentThread` 차이 | 0 B | 0 B |
| 렌더 CPU (그리기 준비 + SpriteBatch) | 게임 `--stress 300 --freeze-ai --vsync off --log-ticks`, 첫 5초 뺀 값 | p99 ≤ 6ms | — |
| 그리기 호출(draw call) | 같은 실행의 `draw_calls` | ≤ 600 (7.4) | — |

- `perf_scenario.json` 은 씨앗·적 구성(스테이지 2 의 10:00 구간 가중치)·무기(4종 Lv8)·주인공 정지·틱 수를 고정한다. 구성을 바꾸면 숫자를 비교할 수 없으므로 바꿀 때는 기준값도 다시 잰다.
- 대략 계산: 분리·충돌은 적 1마리당 이웃 ~8개 → 500 × 8 × 2회 = 8,000 쌍 계산, 1ms 미만. 투사체 600 × 해시 질의 ~4칸 → 0.3ms.
- 틀린 예상이면 10.3 측정으로 찾아 4.3 의 길 트임 검사 주기·이웃 수 상한부터 줄인다.
- 시야 다시 계산(4.11)은 주인공이 다른 칸에 들어선 틱에만 돌아 1초에 서너 번이고, 한 번에 칸 700개 안팎 × 정수 선분 — 수십 µs 로 본다. 위 틱 예산 안에 든다(WP1c 가 `Perf` 로 잰다).

### 4.10 놓을 자리 찾기 `PlacementResolver`

소환·호위·분열 튕김·포위 고리가 같은 규칙으로 자리를 고른다(WP2, Core `Nav/PlacementResolver`). 부품마다 따로 처리하지 않는다.

```csharp
public static bool TryPlace(INavWorld nav, Vector2 center, Vector2 wish, float bodyRadius, out Vector2 placed);
// wish 가 맵 안이고 clearance ≥ bodyRadius + 4 면 그대로. 아니면 center 쪽으로 20px 씩 당기며 다시 보고,
// center 까지 거리의 절반까지 당겨도 없으면 false(그 개체는 생략. 생략 수는 결정적)
public static Vector2 Throw(INavWorld nav, Vector2 from, Vector2 dir, float dist, float bodyRadius);
// 분열체 튕김: HasClearLine 으로 닿는 곳까지만(기획 8.3 "닿으면 거기서 멈춤")
```

- 포위 고리(기획 10.3 "반경 20px 씩 줄여 R/2 까지")가 이 규칙의 원형이다. 보스가 기둥 옆·맵 모서리에서 소환해도 밀어내기(원 중심 문제·오목 다각형)에 기대지 않는다.

**자리 고르기의 길 거리 조건** (v0.6, 기획 10.1 "자리 고르기" — 안쪽 방이 생겨 "가깝지만 벽 너머" 자리가 생긴다)

```csharp
public readonly record struct PlaceReach(Vector2 From, float Detour, bool FromHero = false);
// From = 기준(주인공 또는 부른 적), Detour = rules.spawn.path_detour(1.5), FromHero = 기준이 주인공(v0.6.1 — 어느 길 함수를 쓸지 부르는 쪽이 정함)
public static bool TryPlace(INavWorld nav, Vector2 center, Vector2 wish, float bodyRadius, PlaceReach reach, out Vector2 placed);
// 위 TryPlace 의 각 후보에 조건 하나를 더한다: 길 길이(아래) 가 유한해야 함. maxLength = |후보 − From| × Detour.
//   FromHero 면 nav.PathLengthToHero(후보, bodyRadius, maxLength), 아니면 nav.PathLength(후보, reach.From, bodyRadius, maxLength).
// 아니면 다음 후보(20px 당김), 끝까지 없으면 false(생략).
// INavWorld (v0.6, 계약 WP1d — v0.6.1 에 둘을 나눔)
float PathLength(Vector2 from, Vector2 to, float radius, float maxLength);        // 자른 A* 길 길이(px). 없거나 maxLength 를 넘으면 +∞
float PathLengthToHero(Vector2 from, float radius, float maxLength);             // 주인공까지. 필드를 쓸 수 있으면 필드 거리(아래), 아니면 PathLength(from, Hero.Pos, …)
bool TryPathStep(Vector2 from, Vector2 to, float radius, out Vector2 next);     // (v0.6.1) 반경 radius 의 A* 길에서 from 다음 꺾임점. 길이 없으면 false — 자동 조작 방 들르기(9절)
```

- 쓰는 곳: 포위 고리(`ring` 이벤트 — 기준 주인공), `summon`(기준 부른 적), `telegraphed_blast` 지점(기준 주인공, 몸 반경 0 — 막힌 칸이면 가장 가까운 걸을 수 있는 칸으로), 호위 대형(기준 대장).
  분열 튕김(`Throw`)은 쓰지 않는다(죽은 자리 바로 옆, 기획 10.1). 일반 생성(생성 띠)도 쓰지 않는다 — 띠는 화면 밖이고 방 안 생성은 허용이다(기획 2.4).
- 구현(WP2): `PathLength` 는 `maxLength` 로 자른 A*(4.4 와 같은 격자·코너 자르기 금지, 펼침 수 상한). `PathLengthToHero` 는 **`radius` ≤ 등급 반경인 가장 작은 플로우 필드 등급(S 16·M 26)이 있고 후보 칸이 그 필드의 통과 칸일 때만**
  그 필드 거리(4.3, 이미 있음 — 비용 0)를 쓰고, 아니면(반경 34, 필드가 못 닿는 칸) 자른 A* 로 넘긴다. 반경 0(예고 지점)은 S 필드다. 기준이 주인공인지를 좌표 비교로 짐작하지 않는다(v0.6.1).
  거리는 격자 비용(10/14)을 px 로 바꾼 값이다. 조건이 "1.5 배" 로 넉넉해 격자 근사로 충분하다. 길 트임(`HasClearLine`)이 참이면 직선 거리 그대로(검색 없음).
  `TryPathStep` 은 4.4 의 A*·끈 당기기를 그대로 쓰고 결과를 맡지 않는다(부르는 쪽이 0.5초마다 다시 부름).
- 결정성: 후보 순서·당김 간격이 고정이고 `PathLength` 가 결정적이라 생략 수도 결정적이다. 값 1.5 는 `rules.spawn.path_detour`(WP4 파일) 한 곳.
- "맵 안" 은 바깥 마름모 안이다(4.1). 마름모 아레나에서는 주인공이 모서리 쪽에 있으면 고리의 상당 부분이 맵 밖이라 반경 줄이기가 자주 일어난다 — 그래도 규칙은 같다(기획 2.4).

### 4.11 시야(전장의 안개) `VisibilityField` (v0.5, 기획 10.7, 사용자 요구 11)

시야는 원거리 적의 사격·돌진 시작을 정하므로 **시뮬레이션 상태**다(Core `Sim/Visibility/VisibilityField`, `World.Visibility`). 그리기(7.10)·미니맵(8.2)은 읽기만 하고,
자동 조작은 읽지 않는다(봇은 안개를 무시, 기획 15절. 사람처럼 하는 `HumanPilot` 만 `IsVisible` 을 읽는다 — 시뮬레이션이 계산한 값이라 그리기와 무관하다). 그래서 같은 씨앗이면 `--reveal`·`--time-scale`·소리와 상관없이 결과가 같다.

**격자 — 하위 타일 칸** (16px 내비 격자가 아니다)

1. 시야 막힘은 원본 SOL 의 하위 타일 성질(bit1 BlockLight)이다. 칸이 같으면 옮김 오차가 없다 — 16px 사각 격자는 마름모 칸을 근사해 벽 모서리에서 칸 조각만큼 새거나 막힌다.
2. 칸 중심이 정수 타일 좌표(4.1)라 "주인공 칸 중심 → 칸 중심" 선분의 끝점이 정수다 → 지나는 칸을 **정수만으로** 센다. 부동소수가 없어 구성(Debug/Release)에 따라 달라질 일도 없다.
3. 칸 수가 1,600(스테이지 1)·1,936(스테이지 2)으로 16px 격자(1.4만~1.7만)의 약 1/9 이고, 가 본 칸 비트맵이 구운 미니맵(칸 하나 = 4×2px)과 같은 단위로 맞물린다.
4. 칸 경계의 계단은 그리기의 이중선형·경계 흐림(7.10)이 지우고, 반경은 칸이 아니라 실제 px 거리로 잰다 — 16px 정밀도는 화면에서 이득이 없다.

- 범위: 맵 N×N 둘레에 **P = 20칸 띠를 더한 확장 격자**(스테이지 1 80×80, 스테이지 2 84×84). 맵 밖 칸은 시야를 막지 않으므로(기획 10.7) 문 틈 밖에서 걸어 들어오는 적도 같은 규칙으로 보인다.
  칸 (dx, dy) 만큼 떨어진 칸의 화면 거리 `|(32(dx − dy), 16(dx + dy))|` 는 max(|dx|, |dy|) = k 일 때 최소 약 28.6k px 다. 주인공은 늘 둘레 벽 안쪽(맵 가장자리에서 2칸 이상)이라
  확장 격자 밖 칸은 k ≥ 22, 화면 거리 ≥ 630px 로 반경 상한 480(13.5-15) + 64 보다 멀다. 확장 격자 밖 자리는 "안 보임".
- 가 본 칸 비트맵은 N×N 만이다(맵 밖은 가 본 곳이 되지 않는다 — 기획 10.7).
- 시야 막힘 칸 = `ArenaGrid.BlocksSight(tx, ty)`(성질 표 대문자 글자, 6.11). 격자 밖(`Outside`)은 걷기·투사체는 막아도 시야는 막지 않는다.

**선 — 주인공 칸 중심에서 칸 중심까지 정수 선분**

- 칸 c 가 시야 안(`InSight`) = 주인공 발이 있는 칸 h 의 중심에서 c 의 중심까지 선분이 지나는 칸 가운데 시야 막힘 칸이 없다. h 와 c 자신은 세지 않는다(막힘 칸도 선이 닿으면 보인다 — 벽 면, 기획 10.7).
- 지나는 칸 = 선분 내부가 지나는 칸 전부(supercover). 선분이 **칸 꼭짓점을 정확히 지나면** 그 꼭짓점 양옆 두 칸이 **둘 다** 막힘일 때만 막힌다 —
  꼭짓점끼리 붙어 대각선으로 이어진 벽은 새지 않고, 기둥 하나의 모서리를 스치는 선은 막히지 않는다. `[해석]`(기획은 꼭짓점 규칙을 정하지 않았다)
- **두 줄 벽은 함께 보인다**(v0.5.1): 걷기·시야를 둘 다 막는 칸(`W`·`X`)은, **같은 메가타일**(4.1 — 하위 칸 (tx, ty) 의 메가타일 = (tx >> 1, ty >> 1))의 `W`·`X` 칸 하나가
  위 선 규칙으로 `InSight` 이면 함께 `InSight` 다. 한 번만 적용하고 옆 메가타일로 퍼지지 않는다. 가 본 칸 표시(아래)도 같은 규칙을 따른다. `[해석]`
  - 이유: 앞 턱 18·19·20·24 와 모서리·문 끝 조각(`XXXX`·`XXX.`), 스테이지 2 의 두 줄 협로 벽은 바깥 줄로 가는 선이 반드시 안쪽 줄(시야 막힘, 끝점이 아님)을 지나고
    꼭짓점을 지나도 양옆이 둘 다 막힘이라, 선 규칙만으로는 바깥 줄이 영원히 안 보인다 — 그림에서 벽 하나가 밝은 반·검은 반으로 갈리고 미니맵에서 그 줄이 빠진다(7.10).
  - 막힌 칸에는 적이 서지 않으므로(`phase_through` 의 핀드도 근접이라 시야 질의를 쓰지 않는다, 6.6) 이 규칙이 바꾸는 것은 그리기·기억·미니맵뿐이다.
    시야만 막는 `L`·`M`(걸을 수 있음 — 아치 밑 보정 칸)은 넣지 않는다 — 그 칸에 선 원거리 적이 옆 칸 덕에 "보임" 이 되면 안 된다.
- 그림자 던지기(recursive shadowcasting)를 쓰지 않는다. 기획의 정의("칸의 중심까지 가는 선")를 그대로 옮기면 선분 검사이고, 그림자 던지기는 경계 칸 판정이 이 정의와 달라진다. 비용은 아래처럼 작다.
- 계산하는 칸: 주인공 칸 중심에서 그 칸 중심까지 거리 ≤ R + 64 인 칸(발과 발의 칸 중심, 대상 자리와 그 칸 중심이 각각 최대 32px 어긋나므로 R 안의 모든 자리를 덮는다). R 420 이면 700개 안팎, 선 하나는 십여 칸.
  칸마다 `InSight` 와 그 값이 바뀐 스테이지 틱 `ChangedTick` 을 둔다(그리기의 0.15s 바뀜 — 표시 시간은 틱으로 센다, 3.4). 배열은 갱신 번호(stamp)로 지우지 않는다. 할당 0.
  계산 범위 밖으로 나간 칸은 그 틱에 `InSight` 가 거짓으로 바뀐 것으로 친다(범위 안이던 칸 목록을 한 벌 들고 있다가 비교).
- **바뀜 값 잇기**(v0.5.1): F = `round(rules.sight.fade × 60)`(9틱). 칸 값이 틱 t 에 바뀔 때 지난 바뀜에서 지난 틱 수 a = t − `ChangedTick` 이 F 보다 작으면(아직 바뀌는 중)
  `ChangedTick ← t − (F − a)`, 아니면 `t`. → `CellLevel`(아래)이 지금 보이는 값에서 반대로 움직이고 0 이나 1 로 튀지 않는다(int 하나로 됨).
  주인공이 하위 칸 경계에서 적에게 밀려 1px 씩 오가며 벽 그림자 경계 칸의 `InSight` 가 매 틱 뒤집혀도, 그림은 깜빡이지 않고 중간 값 근처에 머문다.
- 선 걷기: 끝점이 정수인 선분이라 두 배 좌표의 정수 걸음(Bresenham 꼴 supercover)으로 칸을 차례로 낸다. 꼭짓점 통과는 걸음의 오차 항이 0 인 자리라 정수로 바로 안다.
  시험은 이 구현을 "칸 사각형 ∩ 선분" 을 유리수로 푼 느린 기준 구현과 무작위 격자에서 비교한다(10.1 `Visibility`).

**갱신 — `BeginTick` 안, 화면 사각형 다음** (3.5 1단계)

- 매 틱: 주인공 위치(`HeroPos`), 반경(`Radius` = `World.Lighting.HeroLightRadius` — `light_change` 의 `hero_light.radius` 가 바꾼다, 기획 10.7), 화면 사각형을 받아 둔다. 질의의 거리는 이 값으로 잰다.
  `light_change` 는 2단계(`Director`)에서 반경을 바꾸므로 시야는 **다음 틱부터** 새 반경이다(그 틱의 질의는 옛 반경 — v0.5.1). 그리기(7.10)의 경계 흐림도 `Visibility.Radius` 를 쓴다.
- 선 다시 계산: 첫 틱, 주인공 칸이 바뀐 틱, 반경이 바뀐 틱. 선 결과는 주인공 칸과 반경에만 기대므로 이것으로 정확하다 — 기획의 "늦어도 6틱" 보다 늘 최신이다.
- 가 본 칸 표시: 선을 다시 계산한 틱과 `Tick % rules.sight.refresh_ticks == 0`(6틱)에, N×N 안이고 `InSight` 이고 칸 중심이 `HeroPos` 에서 R 안인 칸을 가 본 칸으로 한다
  (두 줄 벽 규칙: 같은 메가타일의 `W`·`X` 칸 하나가 가 본 칸이 되면 그 메가타일의 `W`·`X` 칸 모두). 새 칸이 생기면 `ExploredVersion` 을 올린다(미니맵이 가림을 다시 굽는 신호, 8.2).
- 시작(v0.5.1): `World` 생성자는 계산하지 않는다 — `IRunSetup`·`TestWorldBuilder.Setup` 이 생성 뒤에 주인공을 옮기므로, 생성자에서 표시하면 원래 시작 자리 둘레가 가 본 칸으로 남는다.
  **첫 `BeginTick`(Tick 0)** 이 첫 계산과 가 본 칸 표시를 한다(첫 틱의 시야만 열림. `--start-at` 도 그 자리부터). 첫 틱 전에 그리는 프레임이 있으면 안개는 전부 검정이다.
  이 첫 계산의 `ChangedTick` 은 `−F` 로 둬 첫 화면이 0.15s 에 걸쳐 밝아지지 않게 한다(7.10).
  판이 끝나면 `World` 를 버리므로 기억도 없어진다(결과 화면·다시 하기·스테이지 바꾸기, 저장 안 함 — 기획 10.7).
  v0.7: `World` 가 방마다 새로라(3.6) **방에 들어갈 때마다 가 본 곳이 비고**(기획 10.7·10.8) 시작 자리는 들어온 문의 진입점이다. 따로 지우는 코드는 없다.
- 1단계에 두는 이유: 생성(2)·적 생각(5)이 같은 틱에 같은 시야를 본다. 시야는 주인공 위치와 맵에만 기대고 적 위치와 무관해 틱 시작 값 하나로 그 틱 규칙이 모두 맞는다.
  새 `SimPhase` 를 더하지 않는다(WP1 순서표 그대로, `BeginTickSystem` 이 부른다).

**질의** — 시뮬레이션 규칙과 그리기가 같은 뜻으로 쓴다(기획 10.7 "용어").

```csharp
public sealed class VisibilityField              // Core Sim/Visibility (계약·구현 WP1c, 그 뒤 WP2 소유) — World.Visibility
{
    public bool Enabled { get; }                  // 맵(World.Arena)·주인공 빛(반경 > 0)·rules.sight 가 다 있을 때. 거짓은 맵 없는 시험 월드뿐이다
                                                  //   (스테이지가 있는 데이터는 빛 없음·반경 < 380 을 13.5-15 가, rules.sight 를 6.14 가 막는다). 꺼지면 질의는 늘 true, ClearReach 는 +∞
    public float Radius { get; }   public Vector2 HeroPos { get; }   public int Margin { get; }   // Margin = P(20)
    public SightRulesDef? Rules { get; }   public int FadeTicks { get; }  // rules.sight(6.10, 없으면 null — Enabled 거짓), F = round(fade × 60)
    public RectF ViewRect { get; }   public Int2 CellOf(Vector2 pos);       // 틱 시작 화면 사각형, 자리 → 칸(v0.5.2, WP1c 코드)
    public bool IsVisible(Vector2 pos);           // 보임: |pos − HeroPos| ≤ R 이고 pos 의 칸이 InSight
    public bool IsClearlyVisible(Vector2 pos, float top);   // 또렷이 보임: 보임 + |pos − HeroPos| ≤ R − rules.sight.edge(40)
                                                  //   + 발 pos 와 몸 위 끝 (pos.x, pos.y − top) 이 둘 다 ViewRect 를 rules.sight.view_inset(16)만큼 줄인 사각형 안. top = 몸 높이(BodyTop, 아래)
    public bool InView(Vector2 pos, float top);   // 화면 안: 위의 사각형 조건만(빛과 벽은 보지 않음). 방 전체를 보는 보스가 쏠 자리를 잴 때 쓴다(6.6)
    public float ClearReach(Vector2 dir, float top);        // L: HeroPos 에서 방향 dir 로 "또렷이 보임" 의 거리·화면 조건(벽 가림 제외)을 지키는 가장 먼 거리
                                                  //   = min(R − edge, 그 방향 반직선이 위 안쪽 사각형(위 변은 top 만큼 아래로)을 나가는 거리). kite 띠 당기기(6.6)
    public float ViewReach(Vector2 dir, float top);         // ClearReach 에서 빛 조건(R − edge)을 뺀 것. 중간 보스의 kite 가 쓴다
    public bool InSight(int tx, int ty);   public int ChangedTick(int tx, int ty);              // 확장 격자(맵 밖 포함) — 그리기·디버그
    public bool IsExplored(int tx, int ty);   public int ExploredCount { get; }   public ulong ExploredHash { get; }   public int ExploredVersion { get; }   // N×N 만
    internal void Update(World world);            // BeginTick
}

public static class FogMath                       // Core Sim/Visibility (구현 WP1c, 그 뒤 WP5 소유 — 그리기 규칙) — 그리기·HUD·공정성 계측이 같이 쓰는 안개 알파(7.10)
{
    public static float CellLevel(VisibilityField f, int tx, int ty, int stageTick);   // 0..1, 칸 보임이 바뀐 뒤 F 틱에 걸쳐 바뀜(바뀜 값 잇기는 ChangedTick 이 함)
    public static float PosAlpha(VisibilityField f, Vector2 pos, int stageTick);       // CellLevel(pos 의 칸) × clamp((R − |pos − HeroPos|) / edge, 0, 1)
    public static float PosAlpha(VisibilityField f, Vector2 pos, int stageTick, Vector2 heroPos);   // 그리기용: 보간된 주인공·대상 위치(아래)
    public static float EnemyAlpha(World w, Enemy e, int stageTick);                   // 1 = 중간 보스·보스, 닿은 적(두 반경 + e.TouchReach), e.Visual.ForceShown. 그 밖 PosAlpha(e.Pos)
    public static float EnemyAlpha(World w, Enemy e, int stageTick, Vector2 heroPos, Vector2 drawPos);   // 그리기용
}
```

- 자리 → 칸은 `IsoMath` 역변환의 반올림(4.1). 질의는 할당 없이 O(1).
- **또렷이 보임의 화면 조건은 몸 위 끝까지 본다**(v0.5.1, 기획 v0.6.1 10.7): 발만 화면 안쪽 16px 이면 화면 위쪽에 선 궁수는 몸(60~90px)이 거의 화면 밖인 채 쏜다.
  그래서 발과 몸 위 끝(발 + 몸 높이)이 둘 다 안쪽 사각형 안이어야 한다. `top` 은 적마다 `Enemy.BodyTop` = 그림 묶음 `body_height`(6.3, 발에서 머리 위 끝까지 px, 미리보기로 맞춤) × 최종 크기(생성 때 WP4 가 씀).
  화면 위아래 한계는 위쪽 270 − 16 − `top`(약 164~194), 아래쪽 254 다. 위쪽 한계가 거리 유지 최소(200~240)보다 작아지므로 `kite` 는 띠를 당긴다(6.6 — `ClearReach`).
- **그리기용 오버로드**(v0.5.1): 빛 원과 카메라는 보간된 주인공 위치를 쓰는데 `HeroPos` 는 틱 시작 값이라 이동 속도 × 1틱(2~3px)만큼 어긋난다.
  그리기는 보간된 주인공 위치와 대상의 그리는 위치를 받는 오버로드를 쓴다(칸 값 `CellLevel` 은 그대로). 시뮬레이션·계측은 틱 값 오버로드를 쓴다.
- `FogMath` 를 Core 에 두는 이유: 그리기(WP5)·미니맵 점(WP6)·공정성 계측(10.1 `InvariantChecker`)이 같은 "보이는가" 를 쓰고, 그래픽 없이 시험할 수 있다. `Enabled` 가 거짓이면 모든 알파가 1 이다.
  소유는 WP5 다(그리기 규칙 — 보스는 늘 보임·닿은 거리·흐림 띠). 시그니처를 바꾸면 계약 변경(11.3).
- **쓰는 곳**: 원거리 사격·`kite`·돌진 시작(또렷이 보임, 6.6), 그리기(7.10)·미니맵 점(8.2), 공정성 계측(10.1), `--debug-nav sight`(9절).
  **쓰지 않는 곳**: 일반 생성 자리(v0.5.1 에서 뺌 — 6.12), 주인공 무기 조준(기획 5.1 — 시야와 상관없음, 열린 질문 23), 상한 정리(화면 밖 기준 그대로, 기획 2.3), 소리(7.9), 자동 조작 `AutoplayPolicy`(봇은 안개 무시), `--stress` 채우기(개발 옵션).
  조준을 "보임" 인 적으로 줄이기로 하면(기획 열린 질문 23) WP3 의 조준 후보 거르기에 `IsVisible` 하나를 더한다.
- 중간 보스·보스, 주인공에 닿은 적, 자폭 점화 중인 적이 "늘 보임" 인 것은 **그리기 규칙**이다(7.10). 시야 질의는 등급을 모른다. 보스가 방 전체를 보는 것은 부품 쪽 규칙이다(6.6 `SeenClearly`·`ShotOpen`).
  "닿은 거리" 는 적마다 `Enemy.TouchReach`(두 반경에 더하는 값 = max(`rules.sight.touch_margin`, 그 적의 단일 대상 근접 사거리 여분 + 타격 여유 10), 생성 때 WP4)다 —
  근접 사거리가 몸 반경 합 + 6 보다 긴 적(13.5-13 은 + 50 까지 허용)이 1칸 벽(두께 약 28.6px) 너머에서 숨은 채 때리지 않게(v0.5.1).
- 결정성: 정수 선분·고정 순회 순서, 사전 없음. `StateHasher`(3.4)에 `ExploredHash`(가 본 칸 비트맵의 `StableHash`)를 넣는다(WP7) — 시야가 실행마다 달라지면 해시가 갈린다.
  `InSight` 는 넣지 않는다(해시된 주인공 위치·반경과 맵의 순수 함수). 그리기 옵션(`--reveal`)은 이 객체를 바꾸지 않는다.

---

## 5. 전투

### 5.1 피해 흐름

모든 피해는 **요청 → 한 곳에서 적용** 으로 흐른다. 근접 타격 프레임, 투사체 맞음, 폭발, 장판 틱, 레벨업 밀어내기가 모두 `DamageRequest` 를 큐에 넣고 `DamageResolve` 단계가 처리한다.
다른 길은 없다(`World.Damage.ToHero(...)` 같은 도우미도 요청을 큐에 넣기만 한다).

```csharp
public readonly record struct DamageRequest(                        // 계약 (WP1)
    EntityId Target,          // 적 또는 주인공(EntityId.Hero). E: 아군
    EntityId Attacker,        // 때린 적(적중 수정·흡혈용). 주인공 무기·환경이면 None
    Faction From,             // Hero / Enemy / Ally / Neutral — 같은 진영 대상은 버림
    float Amount,             // 주인공 쪽: 무기 원값(레벨 표 값, damage_pct 없음). 적 쪽: 그 적의 '최종 피해'(5.2, 이미 정수)
    float DamagePct,          // 주인공 쪽: 발사 순간 복사한 damage_pct. 적 쪽 0
    float CritChance,         // 주인공 쪽: 발사 순간 복사. 적 쪽 0
    sbyte WeaponSlot,         // 주인공 무기 칸(결과 화면 합계·적별 타격 간격). 없으면 −1
    Vector2 KnockbackDir, float KnockbackDist,
    DamageFlags Flags);       // IgnoreInvuln, FromHazard, NoDamage(밀어내기만) …
```

- 적용 단계가 하는 일: 대상이 없거나 `Dead` 면 버림 → 치명 판정(`Weapon` 난수, `CritChance`) → `DamageMath` 로 최종 정수 피해(방어 빼기·최소 1) → HP 감소 →
  번쩍임 타이머 → 넉백(거리 × (1 − 넉백 저항) 또는 × `knockback_taken_pct`, 넉백 면역이면 0) → `HitLanded(Attacker, Target, Applied)` 틱 이벤트 →
  피해 숫자 표시 이벤트(같은 대상 0.1s 합치기는 게임 쪽) → HP ≤ 0 이면 `Dead`, `KillCause.Damage`(죽음 처리는 13·14 단계). 직격이면 `Enemy.Flinch`가 맞은 쪽과 아픈 정도를 적고, `CryptCombatArt.Flinch`가 그림만 9틱 동안 밀었다 되돌린다. 자리와 판정은 그대로다.
- 주인공은 피격 무적 0.25s 동안 무시, `--god` 이면 피해만 0(넉백은 받음). `World.Outcome` 이 `Running` 이 아니면 주인공 피해를 모두 무시한다(3.5 승리 처리).
- `DamageResolveSystem`은 칸별 피해 합계를 유지하고 결과 화면용 `RunStats.Spells`에 피격 시점의 주문 ID별 피해와 처치를 기록한다. 시전 횟수는 `WeaponsSystem.Fired`에서 더한다. 방마다 `RunSession.CloseRoom`에서 입장 시점과의 차이를 `RoomRecord`에 남긴다.
- 계단 저장 형식 18은 17의 칸별 피해를 당시 보유 주문에 연결한다. 기존 저장에 없는 새 통계는 이어 하는 시점부터 집계하고 이전 방의 상세 수치는 숨긴다.
- **적중 수정 부품**(`heavy_strike`, E `lifesteal`·접두사 `vampiric`): 넉백처럼 정의 값으로 정해지는 것은 요청을 만들 때 채운다(`IHitModifierPart.ModifyOutgoing`, 6.6).
  실제로 들어간 피해가 필요한 것(흡혈)은 다음 틱 `EnemyThink` 가 `HitLanded` 를 읽어 처리한다(1틱 늦음 허용).
- **적대 대상**(기획 E 아군 대비): 적 부품·적 투사체는 대상을 "주인공" 으로 박아 두지 않고 `IHostileQuery`(WP1 계약, WP3 구현)에 묻는다:
  `TryNearestHostile(Faction self, Vector2 from, float range, out EntityId target, out Vector2 pos)`. MVP 구현은 주인공 하나만 돌려준다.
  아군을 넣을 때 바뀌는 것은 12절 R14 에 적었다.

### 5.2 식은 한 곳에

`Combat/DamageMath.cs` 의 순수 함수로 기획 4.2 를 그대로 옮긴다. 테스트가 이 함수들을 직접 부른다.
**`damage_pct` 는 `HeroToEnemy` 에서만 곱한다.** `WeaponStats` 의 피해 값은 레벨 표 원값이다(5.3) — 두 곳에서 곱하는 길을 막는다.

```csharp
public static class DamageMath
{
    public static int HeroToEnemy(float weaponDamage, float damagePct, bool crit, int enemyArmor);       // round(d×(1+pct))×(crit?2:1) − armor, ≥1
    public static int EnemyFinalDamage(float baseDamage, float damageMul, float buffPctSum, float enrage); // 반올림 마지막 한 번
    public static int EnemyFinalHp(float baseHp, float timeMul, float rankMul, float hpPctSum);
    public static int ToHero(int enemyDamage, int heroArmor);                                             // ≥1
    public static float FinalCooldown(float cooldown, float cooldownPct, float surgePct);                 // 주인공 무기: 상한 0.6 / 마력 폭주 중 0.8
    public static float EnemyCooldown(float cooldown, float attackCooldownPctSum);                         // 적 능력·패턴: × (1 + 합), 최소 × 0.3
    public static float TimeHpMul(StageScaling s, float minutes);  public static float TimeDmgMul(StageScaling s, float minutes);
}
```

- 적의 **최종 HP 와 기본 피해 배율**(`DamageMul` = 시간 × 등급 × (1 + 접두사 `damage_pct`))은 생성 순간 `EnemyFactory` 가 계산해 인스턴스에 굳힌다. 버프%·광폭화는 피해를 낼 때마다 더한다.
  그 적이 만든 투사체·장판·폭발은 생성 순간 그 적의 `DamageMul`·버프% 로 계산한 최종 피해를 가진다(기획 2.3 "그 적의 피해 배율을 따른다").
- **발사 시점 고정**: 주인공 투사체·장판은 생성 순간의 `damage_pct`·치명 확률을 복사해 가진다. 날아가는 동안 레벨업으로 패시브가 바뀌어도 그 투사체는 옛 값이다.
- 버프는 데이터 종류 `buffs` 와 적마다 고정 슬롯으로 둔다(6.7).

### 5.3 무기 발동 (WP3 소유)

- 주인공은 무기 칸 4개(`WeaponSlot`: 정의, 레벨, 쿨다운 남은 시간, 패턴 상태, 진화 여부, `AcquiredTick`, `MaxedAtTick`). 매 틱 `Weapons` 단계가 칸마다 쿨다운을 줄이고 0 이 되면 `IFirePattern.Fire` 를 부른다.
  `AcquiredTick` 은 결과 화면 초당 피해의 분모, `MaxedAtTick` 은 "먼저 만렙이 된 무기를 진화" 규칙에 쓴다.
- **수치 해석**: `WeaponStats.Resolve(def, level, hero.Stats)` 가 레벨 표 + `base` + 주인공 능력치를 한 번에 합친 **읽기 전용 구조체**를 만든다(레벨·능력치가 바뀔 때만 다시 계산).
  기획 13.2 표(패턴마다 `projectile_count` 가 더해지는 키, `duration_pct` 가 곱해지는 키, `cooldown_pct`)는 **패턴이 키 목록으로 선언**하고 `Resolve` 가 그 선언대로 적용한다
  → 표가 코드 한 곳에만 있다. **`damage_pct` 는 `Resolve` 가 적용하지 않는다**(5.2). `Weapons` 시험에 "`Resolve` 의 damage 는 `damage_pct` 와 무관" 을 넣는다.
- 레벨 표 값이 `null` 이면(6.8): `duration` = 상시(무한), `cooldown` = 발동 없음. `orbit` 은 `duration` 이 무한이면 구체를 끄지 않고 다시 쏘지 않는다. `duration_pct` 는 무한에 곱하지 않는다(기획 5.5).

```csharp
public interface IFirePattern
{
    string Id { get; }                                       // "homing", "straight_explode", ...
    IReadOnlyList<string> LevelKeys { get; }                 // 검증 13.5-2: 레벨 표 열 이름 = 이것뿐
    IReadOnlyList<string> NullableKeys { get; }              // null(상시/없음)을 허용하는 열 (orbit: duration, cooldown)
    string? CountKey { get; }                                // projectile_count 가 더해지는 키
    IReadOnlyList<string> DurationKeys { get; }
    void Fire(World world, ref WeaponSlot slot, in WeaponStats stats);   // 쿨다운이 끝났을 때
    void Tick(World world, ref WeaponSlot slot, in WeaponStats stats) { } // orbit 처럼 계속 관리하는 패턴
}

public interface ITargeting   // nearest / random_in_radius / facing / densest / none
{
    bool TryAim(World world, Vector2 origin, float radius, int shotIndex, Span<EntityId> taken, out Vector2 dir, out EntityId target);
}
```

- 여러 발: `count` 발을 한 번에 또는 `base.burst_interval`(매직 미사일 0.08s) 간격으로. 간격 발사는 칸 상태의 "남은 발 수·다음 발 시각" 으로 처리한다.
- 조준 `densest`: `ISpatialQuery.CellCount` 의 32px 칸 개수를 2×2 로 합쳐 64px 칸 기준 최댓값을 찾는다(해시를 다시 훑지 않는다).
- 무기 발동 시 주인공이 서 있으면 그 무기 정의의 `cast_clip`(`cast_fire`·`cast_lightning`·`cast_magic` — 원작 `fm`·`lm`·`qm`, 근접 무기는 `attack` — `at`, v0.6, 기획 4.0·4.5·5.1) 클립을
  **고른 직업의 그림 묶음**(`World.HeroClass.Sprites`)에서 재생(재생 중이면 그대로, 움직이면 바로 걷기). 그림은 보여 주기만 한다 — 발동 시각·피해는 쿨다운이 정하고 클립 길이·이벤트 프레임은 규칙에 쓰지 않는다(직업마다 시전 길이가 달라도 결과가 같다, 기획 4.5).
  애니메이션은 주인공 상태라 렌더가 그냥 읽는다. 발동 한 번에 신호 `WeaponFired` 하나(7.9, 여러 발이어도 하나).
- 진화 무기의 추가 효과(`on_hit`/`on_explode`/`on_crit`)는 `PartKind.WeaponEffect` 부품 목록이다(6.8). 투사체·장판이 그 순간에 목록 순서대로 부른다.
- (2026-11-15, 기획 5.0) **키 주문·마나·대상 고정**:
  - `WeaponsSystem.Tick` 이 먼저 `TargetLockSystem.Tick`(대상 고정 — `Hero.TargetId`)을 부른다. 단계 하나에 시스템 하나 규칙이라 따로 단계를 두지 않고 `Weapons` 안에서 돈다.
    지금 대상이 조준 가능하고 `rules.hero.target_range` 안이면 그대로, 아니면 가장 가까운 적. 명령 `CommandButtons.TargetNext`(키 `E`)면 거리순 다음.
  - 마나 회복(`RegenMana`): `Hero.ManaIdle` 이 `mana_delay` 를 넘으면 초당 `mana_regen`. 마나를 쓰면(주문·마나 실드) `ManaIdle = 0`. `Hero.ManaReady` 가 처음 한 번만 가득 채운다(`HeroStats.Recompute`).
  - `WeaponDef.Active` 칸은 `CastActive` 로 간다: 쿨을 줄이고, 그 칸의 `CommandButtons.Spell1..4`(칸 중 키 주문만 센 순번 — `WeaponsSystem.SpellIndex`)가 눌렸고 `CanCast`(쿨 끝·마나 ≥ `mana_cost`)면 쏜다.
    `CommandButtons` 는 비트 16개를 넘어 `uint` 다(`Spell1..4` = 12..15, `TargetNext` = 16).
  - 조준 `locked` = `Hero.TargetId`(조준 불가면 `nearest`). 패턴 `turret` = `WeaponPatternState.Pos` 에 포탑(그림은 피해 0 장판이 이펙트를 들고 감)을 두고 `base.burst_interval` 마다 가까운 적에게 투사체.
  - 마나 실드는 `DamageResolveSystem.ToHero` 에서 피해의 `min(0.8, mana_shield)` 를 남은 마나로 대신 받는다(내림, 마나보다 많이 받지 않음).
  - 자동 조작(`AutoplayPolicy.SpellButtons`)은 대상이 있으면 쓸 수 있는 키 주문 키를 모두 누른다 — 밸런스 측정이 키 주문을 쓰게.
  - (시전) `WeaponDef.CastTime` 이 있으면 누른 틱에 마나·쿨을 내고 `Hero.SpellCast`·`SpellCastTotal`·`SpellCastSlot` 을 채운 뒤, 남은 시간이 0 이 되는 틱에 `Release`(패턴 `Fire`, 못 쏘면 마나·쿨 반환).
    `HeroControlSystem` 은 시전 중이면 이동을 무시하고 대상 쪽을 보며 시전 클립을 시전 시간에 맞춰 빠르게(늘이지는 않음) 돈다. `HeroBlink` 가 시작할 때 `WeaponsSystem.CancelCast`.
    렌더는 `CastGlow`(원소 색·진행·시전 시간 비례 크기)로 몸 덧칠·둘레 빛·점 빛.
  - (칸 두 줄 — 2026-11-15) 무기 그릇 8(`WeaponSlots.SlotCount`, `ActiveSlots` 4). 줄은 세어서 정한다: 액티브 줄 = `Active` 무기(칸 수 `WeaponSlotsOpen`, 상한 4, 그릇 순서 = 키 Q W E R),
    패시브 줄 = 자동 무기 + 패시브(칸 수 `PassiveSlotsOpen`). `Build.FirstEmptyWeapon(hero, def)` 는 키 주문을 마지막 키 주문 뒤 빈자리에 넣어 키가 밀리지 않게 한다.
    줄이 꽉 차도 후보에 새 카드를 넣고, `IProgression.ReplaceOptions(card)` 가 버릴 후보를, `ChooseReward(index, ReplaceTarget?)` 가 그 칸을 비우고(시전 끊기·그 칸의 투사체·장판 지우기) 받는다 —
    무기끼리는 버린 자리에 넣어 키 자리를 지킨다. 교체 칸이 없으면 `Build.DefaultReplace`(그 줄에서 레벨이 가장 낮은 칸). 레벨업 창(`LevelUpOverlay`)은 보상 창에서 교체 단계로 바뀐다.
  - 입력(앱): 방향키 이동, Q W E R = `InputFrame.SpellsHeld`(누르고 있는 동안 → `CommandButtons.Spell1..4`), A 체력·S 마나·D 회복 물약, F 대상 바꾸기, Shift 달리기, Space 회피 대시, 숫자 1~4 = 창 고르기.

### 5.4 투사체

- `Projectile`(풀): 정의, 진영(`Faction`), 위치·이전 위치, 속도 벡터, 반경, 남은 수명/거리, 관통 남은 수, 피해(주인공 쪽: 원값·`DamagePct`·치명 확률 / 적 쪽: 최종 피해), 넉백,
  출처(주인공 무기 칸 / 쏜 적 ID), 대상(유도·튕김), **맞은 적 목록**.
- **궤적**은 전략이지만 뜨거운 반복이라 가상 호출 대신 `MotionKind` 열거형 + `switch` 로 둔다: `Straight`, `Homing`(회전율 제한), `Orbit`(주인공 기준 각도), `Ricochet`(맞으면 다음 대상).
  새 궤적 = 열거형 값 하나 + 함수 하나. 투사체 정의의 `turn_rate`·패턴이 이것을 고른다.
- **맞은 적 목록**: 고정 크기 16칸 인라인 배열(`InlineArray`)의 `EntityId`. 관통·튕김이 같은 적을 두 번 때리지 않게 한다(영혼 사냥꾼 최대 12 포함). 넘치면 가장 오래된 것부터 덮는다.
- **맞음 판정**: `ISpatialQuery.QueryCapsule(이동 전, 이동 후, 투사체 반경 + 최대 적 반경)` → 선분-원 최소 거리 ≤ 투사체 반경 + 적 반경. 빠른 투사체(520px/s = 틱당 8.7px)도 건너뛰지 않는다.
  같은 틱에 여러 적이 걸리면 선분 시작에서 가까운 순으로 관통 수만큼.
- **장애물**: `blocked_by_obstacles` 이면 같은 선분으로 `ObstacleIndex` 검사(투사체 막힘 도형만 — 걷기만 막는 `w`·`W` 칸은 넘어감, 시야 막힘은 상관없음. MVP 맵의 둘레 턱은 `X` 라 막힌다, 4.2) → 닿으면 폭발/사라짐.
- **끝날 때 장판**(`on_end`, 6.4): 맞음·사거리 끝·장애물 어느 쪽으로 끝나도 그 자리에 장판 하나(산성 침 웅덩이). 피해는 발사 순간에 굳힌 값.
- **그림 방향**: `Vel` 의 방향으로 시트 열을 고른다(4.1, 16방향). 도는 구체는 접선 방향을 `Vel` 에 쓴다(기획 5.2).
- **적 투사체**: 적대 진영 대상(MVP 는 주인공 하나)과 원-선분 검사. 렌더는 진영을 보고 적 투사체에 붉은 테 빛을 더한다(기획 5.1, 7.5).
- **적별 타격 간격**(회전 구체·장판): 적 인스턴스에 `float NextHitBySlot[4]`(주인공 무기 칸별 다음 허용 시각, WP3 조각). 칸 번호로 바로 찾으므로 사전이 없다.
- 안전 상한(400/200)을 넘으면 가장 오래된 것부터 지운다(저장소가 생성 순서를 기억).

### 5.5 장판·예고·지연 폭발

- `Hazard`(풀): 이펙트 ID, 중심, 반경, 남은 시간, 틱 간격·다음 틱, 피해, 대상 진영, 붙이는 버프(지옥불 둔화 = `buffs` 의 `slow_hellfire`), 출처.
  장판 틱마다 해시 질의(적 대상) 또는 적대 대상 질의(주인공 쪽).
- `Telegraph`(풀): 예고 이펙트 ID, 모양(원/선), 남은 시간, 끝나면 실행할 것(폭발 매개변수). 보스 `telegraphed_blast`, 불타는 접두사 죽음 폭발, `charge`·`dash`·패턴 예고가 쓴다.
  예고가 시뮬레이션 개체인 이유: 피해 시점이 예고 시간에 묶여 있어서다. 그림은 렌더가 이 개체를 읽어 그린다.
- 동시 상한(독 웅덩이 20 등)은 `Hazard` 에 `CapGroup` 을 두고 그룹별로 오래된 것부터 지운다.
- 적 쪽 투사체·장판·예고는 WP4 가 `ICombatSpawner`(WP1 계약, WP3 구현)로 만든다. 저장소·진행·맞음 판정은 WP3 몫이다.

### 5.6 표시용 이펙트 수명

- 폭발 그림·맞음 불꽃·레벨업 빛 기둥·처치 연출처럼 **규칙에 영향이 없는 것**은 시뮬레이션에 두지 않는다. 시뮬레이션은 `PresentationBuffer` 에 `FxEvent(Tick, Def, Pos, Scale, Tint, Radius, Dir)` 를 넣고,
  게임 쪽 `FxSystem` 이 풀에서 꺼내 재생·빛·흔들림을 처리한다(나이 = 현재 스테이지 틱 − `Tick`, 3.4). 크기는 `Radius > 0` 이고 정의가 `fit_radius` 면 `Radius / fit_radius`, 아니면 정의 `scale`, 거기에 `Scale` 을 곱한다.
  반복 이펙트(장판 불꽃·산 웅덩이)는 `Hazard` 가 살아 있는 동안 렌더가 직접 그린다(`intro` → 반복, `scatter`, 6.4).
- 적의 **죽음 애니메이션과 시체**도 표시 쪽이다: 시뮬레이션은 죽은 적을 바로 지우고 표시 이벤트 `CorpseSpawned` 를 낸다
  (WP1 코드: `Tick, Sprites, Pos, Facing, Tint, Scale, Alpha, GlowColor, GlowAlpha, Death` — v0.3 에서 `Enemy`(`EnemyDef`, 죽음 소리)·`Variant`(변종 시트)를 더한다, 계약 변경 WP1b).
  `Culled`(상한 정리)는 시체를 내지 않는다. `FxSystem`은 방마다 최근 시체 150개를 보관한다. `WorldRenderer`는 일반 사망 시 마지막 프레임을 유지하고 사망 틱과 `Bleeds`에 따라 피부와 뼈의 색을 바꾼다. 일반 적이 쓰러지는 뒷부분의 빠르기는 `CorpsePace`가 시체 번호로 정해 무리마다 갈린다.
- `ProjectilesSystem`은 벽까지 도달한 화염·냉기·번개 투사체만 `WallImpact`로 알린다. `SpellSurface`는 방마다 최대 48개를 보관한다. 지면 높이와 법선 버퍼로 벽면을 가려낸 뒤 조명 계산 전에 흔적을 합성한다.
- `FxSystem`은 이동 거리와 투사체·피격·폭발 이벤트를 `RoomReactions`에 전달한다. 불꽃·먼지·사슬·거미줄은 같은 충격파의 방향과 도착 시간을 쓴다. 방을 바꾸면 남은 흔적과 충격파를 비운다.
  - `BloodPool.fx`의 `Fracture`는 반사광 위에 균열과 돌 조각을 그린다. `Surface`는 불꽃을 그린 뒤 법선 길이와 `MeltPuddles.WaterField`로 물이 있는 자리를 찾아 물결·발자국·잔류 전류·수증기를 합성한다. 두 패스 모두 지면 높이로 벽과 유닛을 제외하고 조명 지도를 따른다.
  - `RoomMesh.fx`는 고인 물의 깊이를 법선 길이로 기록한다. `HdrScene.fx`의 `WetDisplay`는 표시 색 변환 단계에서 깊은 물에만 바닥 높이 버퍼로 가까운 물체의 발 위치를 찾아 조명 합성본을 반사한다. 화면 밖의 물체는 비치지 않는다.
- 틱 이벤트는 `EnemyKilled(Id, DefIndex, Pos, Rank, Cause, Attacker, IsSummoned)`, 표시 이벤트는 `CorpseSpawned`다. `DeathHooks`가 `SpawnSource.Summon` 여부를 기록하고 `DeathRewards`는 소환된 적의 경험치만 제외한다.
  표시 이벤트 전체: `FxEvent`·`DamageNumber`·`CorpseSpawned`·`ShakeEvent`·`CueEvent`(v0.3, 7.9). 알림 문구는 표시 이벤트가 아니라 `World.Banner`(`BannerState`) 하나다 — WP4 가 쓰고 WP6 HUD 가 읽는다.
- 주인공 죽음(그 직업의 죽기 클립 — 마법사 20프레임, 기획 4.0·4.5)은 결과 화면 시점이 걸려 있어 시뮬레이션 상태로 둔다. 결과 화면 시점은 기획 2.2 의 초 단위 값으로 세고 클립 길이에 묶지 않는다 — 직업마다 죽기 프레임 수가 달라도(수도사 칸 160) 결과 시각이 같다.

---

## 6. 데이터 스키마

### 6.1 형식과 파일 배치 (기획 열린 질문 4 의 답: JSON)

- `src/DiabloDefenceRemastered/Data/` 아래 `**/*.json` 을 모두 읽는다(경로 서수 정렬, 3.4). 파일 하나는 **종류 이름을 키로 하는 객체**이고, 한 파일에 여러 종류를 담을 수 있다.

```json
{ "enemies": [ … ], "projectiles": [ … ], "effects": [ … ] }
```

  종류 키: `rules`(객체, 아래), `sprites`, `sprite_sets`, `effects`, `projectiles`, `tilesets`, `maps`, `enemies`, `affixes`, `buffs`,
  `weapons`, `passives`, `evolutions`, `pickups`, `drop_tables`, `stages`, `sounds`, `music`, `sound_bindings`(v0.3: `tilesets`·소리 셋 추가, `obstacle_kinds` 삭제), `hero_classes`(v0.6, 6.16), `rewards`(v0.7, 6.18).
- `rules` 는 **여러 파일에서 하위 키 단위로 합친다**: `rules/hero.json` = `{ "rules": { "hero": …, "xp_curve": …, "level_up": … } }`,
  `rules/enemies.json` = `{ "rules": { "ranks": …, "enemies": …, "caps": …, "spawn": … } }`, `rules/audio.json` = `{ "rules": { "audio": … } }`, `rules/rooms.json` = `{ "rules": { "rooms": … } }`(v0.7, 6.10). 같은 하위 키가 두 파일에 있으면 오류. 그래서 두 묶음이 같은 파일을 고치지 않는다.
- 권장 배치(소유 묶음은 11절):

```
Data/
  rules/hero.json  rules/enemies.json  rules/audio.json     주인공·레벨업 / 등급·상한·생성 / 소리 규칙
  rules/rooms.json              방 흐름·문·넓이 배율 규칙(v0.7, 6.10)
  rewards.json                  문 보상(v0.7, 6.18)
  heroes/<직업>.json            직업 정의 1개(v0.6, 6.16 — MVP 는 sorcerer.json 하나)
  sprites/monsters.json hero.json missiles.json ui.json     sprites + sprite_sets
  effects/common.json           fx_warning_*, fx_levelup_pillar …
  tilesets/l1.json  l2.json     타일 번호·성질 표 (헬파이어 스테이지 단계에 l5.json·l6.json — 층마다 따로, 6.11)
  maps/cathedral_arena.json  catacombs_arena.json           배치·입구·기준점 — 큰 방(액트 보스 방)
  maps/cathedral_room_a.json …  catacombs_room_c.json …     작은 방 32×32(v0.7, 액트마다 MVP 2장 — 기획 10.8, 단계 2·3)
  audio/sounds.json  audio/bindings.json                    소리·음악 / 연결 표
  weapons/<무기>.json           무기 1개 + 그 투사체·이펙트 (+ 진화 무기)
  passives.json  evolutions.json  pickups.json  drop_tables.json
  enemies/<적>.json             적 1개 + 그 적만 쓰는 투사체·이펙트
  enemies/bosses/<보스>.json
  buffs.json
  stages/<스테이지>.json
```

- 이름 규칙: 키는 `snake_case`(기획서 ID 그대로). 색은 `[r,g,b]`, 점은 `[x,y]`, 사각형은 `[x0,y0,x1,y1]`(최소·최대, 기획 "x 1325~1450, y 418~478" 과 같은 순서),
  원은 `[cx,cy,r]`, 시각은 `"mm:ss"`, 맵 위치는 하위 타일 좌표 `[tx,ty]`(실수, 칸 중심 = 정수, 형은 `TileCoord` — 4.1), 프레임 번호는 **1부터**(기획서 "7번째 프레임" 과 같게).
  가져오기 출력의 프레임 번호(`arena.json` 의 `cells` 등)도 1부터다.
  정의·부품 매개변수·`AnimClock.Advance(…, eventFrame1)` 모두 1부터 그대로 넘긴다 — 로더도 부르는 쪽도 1을 빼지 않는다. 0부터인 것은 `AnimClock.Frame()` 의 결과(시트 안 칸 번호)뿐이다(WP1 코드).
- 같은 뜻은 어디서나 같은 이름: 예고는 `"telegraph": { "effect": …, "time": … }`, 거리 범위는 `"range_band": [최소, 최대]`, 한 값 사거리는 `"range"`.
- System.Text.Json: `JsonNamingPolicy.SnakeCaseLower`, 주석·끝 쉼표 허용, **모르는 속성은 오류**(`JsonUnmappedMemberHandling.Disallow` — 오타를 잡는다).
  이 옵션과 `Vector2`·`TileCoord`·`Rgb`·`RectI` 변환기는 Core `Data/Json/DefJson`(WP1b) 한 곳에 두고 로더(WP7)·`MapDataReader`·`ImportTable`(도구)이 같이 쓴다.

### 6.2 로딩 순서

```
1. 파일 목록(서수 정렬)·JSON 파싱(JsonNode)   문법 오류 → DataError, 그 파일만 빠짐
2. 종류별로 모으기, ID 중복 검사, rules 하위 키 합치기
3. extends 병합 (JsonNode 단계)      부모 먼저, 순환 검사. 객체는 깊은 병합, 배열·값은 통째 교체.
                                     이어서 *_add(배열 뒤에 붙이기), *_patch(원소의 id 로 찾아 깊은 병합). 메타 키(extends, abstract, *_add, *_patch) 지우기.
                                     페이즈: 정의 patterns 에서 시작해 첫 페이즈부터 그 페이즈까지 patch → add → remove 를 누적 적용한 완성 패턴 JSON 을 페이즈마다 만든다
4. 형 변환 — 정의 항목마다 따로       JsonNode.Deserialize<T>. 부품·이벤트 원소는 PartRegistry 가 (종류, "type") 으로 매개변수 형을 골라
                                     "type"·"id"·"trigger" 를 뺀 나머지를 역직렬화. JsonException.Path → DataError 의 JSON 경로.
                                     (v0.7) 스테이지 이벤트(PartKind.StageEvent)는 "at" 도 꺼내 PartDef.At(ClockTime, t)에 둔다 —
                                     방 이벤트 옮기기(3.6)·13.5-18·23 이 매개변수 형을 몰라도 시각을 읽게
                                     3단계의 페이즈별 완성 패턴도 같이 바꿔 PhaseDef.Patterns 에 넣는다(WP4 는 이것만 읽는다)
5. 연결 (DefRef<T> 채우기, 한 번만)  없는 ID → "비슷한 ID" 제안(편집 거리 ≤ 2)과 함께 오류. 객체 가중치 → JSON 순서 배열
6. 의미 검사                          13.5 규칙 1~3, 7(정의끼리), 8, 9, 20(정의 쪽)·21(v0.6) + 부품 자체 검사 + 6.14 추가 규칙(변종·클립·배치 이름)
7. 등록된 IDataValidator 들           기하·길 검사 13.5-4~6(WP2, 늘), 레벨 표 13.5-2(WP3), 소리 연결 표(WP8),
                                     자원 대조 13.5-7(WP5, 자원이 있을 때만) — 로더는 구체 검사기를 모른다
→ 결과: GameDefs + IReadOnlyList<DataError>
```

- 항목 단위로 역직렬화하는 이유: STJ 는 한 객체의 첫 오류에서 멈추므로, 항목마다 따로 해야 "모두 모은다" 가 된다.
- 변환기: 공용(`Vector2`, `TileCoord`, `Rgb`, 사각형 `RectI`)은 Core `Data/Json`(WP1b). 나머지(도형 `polygon`/`rect`/`circle`/`circle_at`+`r`, 시각 `"mm:ss"`, 레벨 표 값 `float?`,
  `DefRef<T>` 문자열 ↔ 참조 `JsonConverterFactory`)는 WP7.
- **`tilesets`·`maps` 는 `MapDataReader`(Core `Map/`, WP1b)가 읽는다**: 로더는 1~2단계에서 이 두 종류의 원소를 모아 `MapDataReader` 에 넘기고(파일·JSON 경로는 그대로 → 오류 위치 같음),
  결과 `TilesetDef`·`MapDef`(타일셋 연결까지)를 그대로 `GameDefs` 에 넣는다. 두 종류에는 `extends`·`*_add`·`*_patch` 가 없다(쓰면 오류). 가져오기 도구는 `MapDataReader.Read(dataDir)` 로
  `Data/**/*.json` 에서 이 두 종류만 읽는다 → 도구와 게임이 같은 함수로 같은 record 를 만든다(1.4).
- 오류가 있어도 끝까지 돌아 **모두 모은다**. `DataError(File, JsonPath, Message, Severity)` — 예:
  `enemies/burning_archer.json $.enemies[0].behaviors[1].projectile: 'pj_fire_arow' 가 없다 (혹시 'pj_fire_arrow'?)`
- 게임은 오류(Severity=Error)가 하나라도 있으면 타이틀 대신 **DataError 화면**(목록, 파일별 묶음, 스크롤)을 띄우고 로그에 전부 적는다.
  개발 옵션 실행(`--autoplay` 등)이면 화면 없이 로그에 적고 종료 코드 2 로 끝난다. `--validate-data` 는 창 없이 검사만 하고 종료 코드(0 = 통과, 2 = 오류)를 낸다. 경고(Warning)는 로그에만.
- 부품 `(종류, type)` 이 등록되지 않았으면 오류다. 게임과 실제 데이터 시험은 늘 엄격하다. `DataLoadOptions.AllowUnknownParts` 는 **로더 단위 시험 전용**이고 게임 코드에서 켜지 않는다.

```csharp
public sealed class DefRef<T> where T : class, IDef      // 계약 (WP1)
{
    public string Id { get; }
    public T Def { get; }          // 연결 단계(5)가 한 번만 채운다. 두 번째 채우기·채우기 전 읽기는 예외
}
public interface IDef { string Id { get; } }

public enum PartKind { EnemyBehavior, EnemyAction, FirePattern, Targeting, StageEvent, WeaponEffect }
public sealed class PartRegistry                         // 계약 (WP1). 키 = (PartKind, type)
{
    public void Register<TParams>(PartKind kind, string type, Func<TParams, object> create,
                                  Action<TParams, ValidationContext>? validate = null);
}
public interface IDataValidator { string Name { get; } void Validate(GameDefs defs, ValidationContext ctx); }   // 등록식, 등록 순서대로 부름
```

- 정의 record 는 `init` 속성이고 5단계 뒤 바뀌지 않는다. `DefRef<T>` 만 클래스라 연결 단계가 채울 수 있다(정적 사전 없음 — 월드 여러 개·시험과 부딪히지 않는다).
- 정의 안의 부품 원소는 `PartDef(Kind, Type, Id?, Trigger?, Params, Instance)` 로 담긴다. 로더는 `Instance` 를 `object` 로만 알고, 쓰는 묶음이 자기 인터페이스로 바꿔 쓴다.
- 같은 `type` 이 종류마다 따로 있을 수 있다: `escort`(적 부품 / 스테이지 이벤트), `summon`(적 동작 / E 무기 패턴), `ground_pool`(발사 패턴 / 진화 효과). 키가 `(종류, type)` 이라 충돌하지 않는다.

### 6.3 그림 `sprites`, 그림 묶음 `sprite_sets` (v0.3: 원작 시트·TRN 변종)

그림은 두 가지 출처다. **`atlas`** = 가져오기 도구가 원작 디아블로 1 에서 만든 시트(PNG 알파, 프레임마다 잘라 묶음, 변종 파일), **`grid`** = 원작 exe PNG(v0.2 그대로, 색 키).

```json
{
  "sprites": [
    { "id": "zombie_walk",   "source": "atlas", "file": "d1/monsters/zombie.png", "action": "walk",
      "frame": [128, 96], "directions": 8, "frames": 24, "origin": [64, 80] },
    { "id": "zombie_attack", "source": "atlas", "file": "d1/monsters/zombie.png", "action": "attack",
      "frame": [128, 96], "directions": 8, "frames": 12, "origin": [64, 80] },
    { "id": "fireba",        "source": "atlas", "file": "d1/missiles/fireba.png",
      "frame": [96, 96], "directions": 16, "frames": 14, "origin": [48, 48] },
    { "id": "icon_magic_missile", "source": "grid", "file": "d1/icons/magic_missile.png", "sheet": [48, 48], "frame": [48, 48], "color_key": null },
    { "id": "Gold",          "source": "grid", "file": "Gold.png", "sheet": [96, 1600], "frame": [96, 160],
      "directions": 1, "frames": 10, "color_key": [0, 0, 0], "origin": [48, 150] },
    { "id": "LOGO",          "source": "grid", "file": "LOGO.png", "sheet": [550, 3240], "frame": [550, 216],
      "directions": 1, "frames": 15, "color_key": [0, 255, 0], "origin": [275, 108] }
  ],
  "sprite_sets": [
    { "id": "set_zombie", "base_speed": 40, "base_radius": 14, "body_height": 72, "frame_time": 0.05,
      "variants": ["", "bluered", "grey", "yellow", "eth"],
      "clips": {
        "idle":    { "sprite": "zombie_idle", "frame_time": 0.2 },
        "walk":    { "sprite": "zombie_walk" },
        "attack":  { "sprite": "zombie_attack", "event_frame": 8 },
        "special": { "sprite": "zombie_special" },
        "die":     { "sprite": "zombie_die" } } },
    { "id": "set_sorcerer", "base_speed": 95, "base_radius": 14, "body_height": 76, "frame_time": 0.05,
      "variants": [""],
      "clips": { "idle": { "sprite": "slt_idle" }, "walk": { "sprite": "slt_walk" },
                 "cast_fire": { "sprite": "slt_cast_fire", "event_frame": 8 }, "cast_lightning": { "sprite": "slt_cast_lightning", "event_frame": 8 },
                 "cast_magic": { "sprite": "slt_cast_magic", "event_frame": 8 }, "die": { "sprite": "sln_die" } } }
  ]
}
```

- **주인공 그림 묶음은 직업마다 하나**(v0.6, 6.16): `set_sorcerer`(MVP), 직업 단계에 `set_warrior`·`set_rogue`·`set_monk`. 같은 클립 이름(`idle`·`walk`·`cast_*`·`die`, 근접 시작 무기 직업은 `attack`)을 쓴다.
  시전 클립의 `event_frame` 이 기획 4.5 의 "발동 프레임"(마법사 8·전사 14·도적 12·수도사 13, 출처: DevilutionX 참고)이고 `frames` 가 시전 길이(파일 값 12·20·16·18)다 — 그림 맞춤 값이라 직업 정의에 따로 두지 않는다(12.1 `[해석]`).
  수도사는 칸 폭이 동작마다 달라 그림(`sprites`)마다 `frame` 이 다르다(112·130·98·114·160). `origin` 도 그림마다 맞춘다(기획 열린 질문 7).

(숫자는 모양을 보이기 위한 예다. 프레임 수·칸은 원작 파일 값, 프레임 시간·이벤트 프레임은 원작 게임 동작 값을 WP5 가 손으로 옮겨 적는다 — 기획 8.1.
원본 유래 수치를 두는 곳은 이 그림 묶음 클립 한 곳이고, 값마다 `// 출처: 원본 확인` / `// 출처: DevilutionX 참고` 주석을 단다(1.4 "원본에서 온 수치", R24).)

- **`source: "atlas"`**
  - `file` = 그림 묶음의 원색(변종 `""`) **페이지**(모든 동작이 한 장, 1.4). `action` = 그 페이지 메타 안의 동작 이름(메타에 동작이 하나뿐이면 생략 — 마법).
    변종 페이지는 `<이름>@<변종>.png`(`zombie@bluered.png`). 메타는 같은 이름의 `.json`(`zombie.json`) 하나를 모든 변종이 같이 쓴다
    (TRN 은 색만 바꾸고 투명은 RLE 가 정하므로 잘라 낸 사각형이 같다).
  - `frame` = **칸**(원작 프레임 폭 × 그 동작의 최대 높이). `directions`·`frames` = 원작 파일 값(정의에 적고, 자원이 있으면 메타와 대조 — 13.5-7).
    `sheet`·`color_key`·`slack` 를 쓰면 오류(시트 크기는 메타의 페이지가 정한다). 이 검사는 **JsonNode 단계에서 속성이 있는지**로 한다(값이 `null` 이어도 오류).
  - **메타 `SpriteMeta`**(Core `Assets/`, 가져오기 도구가 쓰고 렌더·시험이 읽음):
    `{ "format": 2, "pages": [[W,H], …], "actions": { "walk": { "cell": [w,h], "directions": d, "frames": f, "rects": [[p, x, y, w, h, ox, oy], …] }, … } }` —
    `rects` 는 (방향 0 의 프레임 1..f, 방향 1 …) 순서, `p` = 페이지 번호(0 = `<이름>.png`, 1 = `<이름>_p2.png` …), `x,y,w,h` = 페이지 안 사각형, `ox,oy` = 칸 왼쪽 위에서 그 사각형까지(잘라 낸 위치).
    빈 프레임은 `w = h = 0`.
    v0.8(형식 3, 사용자 결정 U — 1.4 "AI 확대"): `"scale": 1|2`(그림 픽셀 / 월드 px, 기본 1). 확대한 묶음도 그림자는 시트에 구워져 있다(AI 없이 늘림 — 1.4 ⑥). `cell`·`rects`·`ox,oy` 는 그림 픽셀이고, 정의의 `frame`·`origin` 과 견줄 때 `scale` 로 나눈다(13.5-7).
  - 그리기: 화면 왼쪽 위 = `위치 − origin × scale + (ox, oy) × scale`, 원본 사각형 = `(x, y, w, h)`. 프레임마다 크기가 달라도 칸 기준 `origin` 하나로 발이 맞는다.
    (여기 `scale` 은 정의의 크기 배율이다. v0.8 메타 `scale` m 이 있으면 `(ox, oy)` 와 그린 크기에 `scale ÷ m` 을 쓴다 — 7.1 그림 배율 s 는 그다음에 타깃 변환으로 곱한다.)
  - 한 묶음의 모든 동작이 한 텍스처라, 같은 종·같은 변종이면 걷기·공격·죽기 중인 개체가 섞여 정렬돼도 텍스처가 바뀌지 않는다(7.4 그리기 호출).
- **`source: "grid"`**(원작 exe PNG, 그리고 가져오기 도구가 만든 아이콘처럼 한 장짜리): v0.2 그대로 — `sheet` = 정의끼리 검사용 크기, `slack` = 남는 픽셀 허용, 열 = 방향, 행 = 프레임(brief 4절).
  `color_key` 속성이 **없으면** 로더가 검정 `[0,0,0]` 을 채운다(v0.2 기본 그대로), `"color_key": null` 을 **적으면** PNG 알파를 그대로 쓴다(가져오기가 만든 아이콘).
  `SpriteDef.ColorKey` 는 nullable(null = PNG 알파)이고, "없음 → 검정" 은 JsonNode 단계에서 로더가 정한다.
- `origin` = **칸 안** 발 픽셀(잘라 내기 전 칸 기준이라 메타와 상관없다). 첫 값은 (칸 폭/2, 칸 높이 − 16)(기획 8.1), `--preview sprites` 로 맞춘다(기획 열린 질문 7).
  방향마다 다르면 `origin_by_dir: [[x,y] × 방향 수]`.
- 방향 수: 몬스터·주인공 8, 방향 있는 마법 16(뼈 영혼 8), 방향 없는 마법·아이콘·획득물 1. 열 고르기는 4.1(등각 보정).
- **그림 묶음 `variants`**: 이 묶음에 쓰는 원작 TRN 변종 이름 목록(`""` = 원색). 적 정의의 `variant` 는 이 안에 있어야 한다(오류). 이름은 가져오기 표의 이름(원작 TRN 파일 이름 —
  `white`, `bluered`, 고유 몬스터 `eth`·`bhsm`·`genrl`)이고, 경로는 표만 안다.
- **클립**: `idle`(n) `walk`(w) `attack`(a) `special`(s) `die`(d), 주인공은 `cast_fire`(fm) `cast_lightning`(lm) `cast_magic`(qm). v0.2 의 `cast` 는 `special` 로 바꿨다(몬스터의 시전·함성·소환은 원작 특수 그림 — 계약 변경 WP1b).
  맞기(h)는 쓰지 않는다(기획 8.1). 클립 `frame_time` = 원작 동작별 재생 간격 × 50ms, 없으면 묶음 `frame_time`. `event_frame` = 타격·발사 프레임 기본값(1부터, 적 정의·부품이 덮어씀).
- `base_speed` = 걷기 재생 속도 기준(재생 배율 = 땅 기준 속도 `|(vx, 2·vy)|` / base_speed — 4.1. 화면 가로로 걸을 때 실제 속도 / base_speed 와 같다). `base_radius` = 크기 배율 1 일 때 몸 반경(기획 8.1 표: 해골 12, 좀비 14, 폴른 원 10, 핀드 10, 염소인간 14,
  염소인간 활 13, 산성 짐승 14, 오버로드 16, 도살자 20, 해골왕 30) — 적 정의가 `radius` 를 생략하면 `round(base_radius × scale)`(6.5).
- `body_height`(v0.5.1, 필수 — 기획 v0.6.1 13.1) = 크기 배율 1 일 때 발에서 머리 위 끝까지 px(대략 60~90). "또렷이 보임" 의 화면 위쪽 한계(4.11)와 `kite` 띠 당기기(6.6)가 쓴다. 첫 값은 WP0a 가 단계 1 묶음에 어림으로 적고 WP5 가 `--preview enemies` 로 맞춘다(기획 열린 질문 7). 계약 `SpriteSetDef.BodyHeight`(WP1c #11).
- 클립 진행(프레임 시간·재생 배율·이벤트 프레임을 이번 틱에 넘었나)은 Core `AnimClock` 한 곳이 계산한다. 주인공·적·미리보기·시체가 같은 함수를 써서 타격 프레임과 그림이 어긋나지 않는다.
- 소리는 그림 묶음에 두지 않는다. 소리 연결 표(6.15)가 그림 묶음 ID 로 가리킨다.

### 6.4 이펙트 `effects`, 투사체 `projectiles`

```json
{
  "effects": [
    { "id": "fx_fire_explosion", "sprite": "bigexp", "frames": [1, 16], "loop": false, "frame_time": 0.05,
      "fit_radius": 60, "blend": "alpha",
      "light": { "color": [255, 160, 80], "radius_mul": 1.5, "duration": 0.3 },
      "shake": { "px": 1, "duration": 0.08 } },
    { "id": "fx_hellfire_pool", "intro": { "sprite": "firewal1", "frames": [1, 13] },
      "sprite": "firewal2", "frames": [1, 11], "loop": true, "frame_time": 0.05, "scale": 0.5,
      "scatter": { "per_radius": 20, "min": 3, "center": true },
      "light": { "color": [255, 110, 60], "radius_mul": 1.2 } },
    { "id": "fx_warning_circle", "procedural": "warning_circle", "tint": [255, 40, 40], "alpha": 0.35 }
  ],
  "projectiles": [
    { "id": "pj_fireball", "sprite": "fireba", "scale": 0.7, "blend": "alpha",
      "radius": 8, "speed": 380, "turn_rate": 0, "range": 450, "blocked_by_obstacles": true, "pierce": 1,
      "explosion": { "damage_mul": 1.0, "effect": "fx_fire_explosion" } },
    { "id": "pj_acid", "sprite": "acidbf", "scale": 0.7, "radius": 7, "speed": 200, "range": 340,
      "hit_effect": "fx_acid_hit",
      "on_end": { "effect": "fx_acid_pool", "radius": 35, "duration": 2.5, "tick": 0.5, "damage": 3, "cap_group": "acid", "cap": 20 } }
  ]
}
```

- 이펙트 크기: `scale`(고정 배율) 또는 `fit_radius`(배율 1 일 때 덮는 반경 px → 실제 배율 = 원하는 반경 / fit_radius). 둘 중 하나.
- **`intro`**(v0.3, 계약 변경): 반복 이펙트의 "솟음" 구간 — `intro` 프레임을 한 번 재생한 뒤 본 `sprite`·`frames` 를 반복한다(화염벽 `firewal1` → `firewal2`, 산 웅덩이 `acidpud1` → `acidpud2`).
- **`scatter`**(v0.3, 계약 변경): 장판 안에 조각을 여러 개 찍는다(기획 13.1·13.7). 개수 = `max(min, round(반경 / per_radius))` + (`center` 면 가운데 1). 자리 = `StableHash(장판 ID, i)` 로 반경 안에
  고른다(표시만, 시뮬레이션과 무관). 장판이 하나여도 조각마다 시작 프레임을 해시로 어긋나게 해 같은 순간에 같은 그림이 겹치지 않게 한다.
- `blend` 기본은 `alpha`(원작처럼 보통 혼합, 기획 5.1). 가산 후보는 `--preview blend` 로 무기마다 나란히 보고 정의에서 고른다(기획 열린 질문 10).
- `procedural`: 코드로 그리는 예고(원·선). 같은 ID 체계라 패턴이 똑같이 참조한다.
- 폭발 반경: 쏘는 쪽(무기 레벨 표 `radius`, 보스 패턴 매개변수)이 주면 그 값, 아니면 정의의 `explosion.radius`. 둘 다 없으면 검증 오류.
- 참조하는 쪽은 `{ "effect": "fx_bolt_hit", "tint": [255,70,70], "scale": 0.25 }` 처럼 **색조·크기만** 덮어쓸 수 있다(기획 13.7). 다른 키는 오류.
- 투사체 그림 방향 = **속도 방향**(`Projectile.Vel`, 16방향 시트면 4.1 의 열). 도는 구체·유도 투사체도 WP3 이 매 틱 움직이는 방향을 `Vel` 에 쓴다(기획 5.1, 도는 구체는 접선).
- **`on_end`**(v0.3, 계약 변경, 기획 8.1 산성 침): 투사체가 끝날 때(맞음·사거리 끝·장애물) 그 자리에 장판을 남긴다. 매개변수는 `ground_hazard` 와 같은 모양이고,
  피해는 쏜 적의 배율로 발사 순간에 굳힌다(5.2). 처리는 WP3 `Projectiles` 단계.
- v0.2 의 원작 exe 그림 이펙트(`fx_mm_hit`, `fx_knight_death` 등)는 없앴다(기획 13.7).

### 6.5 몬스터 `enemies`

**일반 적의 틀과 변형** (그림 = 원작 그림 묶음 + 원작 TRN 변종, 그 위에 덧입힘 — 기획 8.1)

```json
{
  "enemies": [
    { "id": "skeleton", "name": "해골", "tags": ["skeleton", "undead"],
      "sprites": "set_skelaxe", "variant": "white", "tint": [255, 255, 255], "scale": 1.0, "alpha": 1.0,
      "hp": 10, "speed": 70, "damage": 5, "armor": 0, "knockback_resist": 0, "xp": 1,
      "movement": "flow",
      "behaviors": [ { "id": "melee", "type": "chase_melee", "cooldown": 1.0 } ],
      "death": "anim", "drop_table": "dt_common" },

    { "id": "burning_dead", "extends": "skeleton", "name": "불타는 해골", "tags": ["skeleton", "undead", "fire"],
      "variant": "", "glow": { "color": [255, 120, 40], "alpha": 0.2 },
      "hp": 8, "speed": 100, "damage": 15, "xp": 1,
      "behaviors": [
        { "type": "self_destruct", "trigger_range": 10, "fuse": 0.6, "radius": 60,
          "effect": { "effect": "fx_fire_explosion", "scale": 0.8 }, "fizzle_effect": "fx_spark" } ] },

    { "id": "mud_man", "name": "머드맨", "tags": ["demon"], "sprites": "set_fat", "variant": "blue", "scale": 1.15,
      "hp": 110, "speed": 45, "damage": 18, "armor": 2, "knockback_resist": 0.7, "xp": 8,
      "behaviors": [],
      "patterns": [ { "id": "slam", "range_band": [0, 70], "cooldown": 2.4, "clip": "attack",
                      "telegraph": { "effect": "fx_warning_circle", "time": 0.5 },
                      "actions": [ { "type": "melee_slam", "radius": 60, "knockback": 50, "shake": { "px": 2, "duration": 0.15 } } ] } ] }
  ]
}
```

- **그림**: `sprites` = 그림 묶음 ID, `variant` = 그 묶음의 원작 TRN 변종 이름(`""` = 원색, 기본). 같은 묶음 + 다른 변종이면 다른 시트 파일이다(7.5).
  `tint`·`glow`·`alpha`·`scale` 은 **덧입힘**이다 — 일반 몬스터는 될 수 있으면 원작 TRN 만 쓰고(기획 8.1), 정예·우두머리·접두사 표시와 원작에 없는 변형(분열체 ×0.65)에 쓴다.
  **최종 크기**(생성 때) = `min(정의 scale × 등급 배율, rules.ranks.max_scale)` — 기획 8.1(v0.5): 크기 범위 0.65~1.6 은 정의 크기 × 등급 배율(정예 ×1.15, 우두머리 ×1.3)에 걸고,
  1.6 을 넘으면 1.6 으로 자른다(썩은 시체 우두머리 1.35 × 1.3 = 1.755 → 1.6). 검사는 경고(기획 13.5-14): 정의 `scale` 이 0.65~1.6 밖이거나,
  **정의 `scale` × 그 적이 받을 수 있는 가장 큰 등급 배율**(정예 대상이면 `rules.ranks` 의 우두머리 배율)이 `max_scale` 을 넘으면 — 넘는 쪽은 실제로 잘린다는 알림이다.
- **몸 반경**: 그림 묶음의 `base_radius` × `scale` 을 반올림(`radius` 생략 시). 위 `mud_man` 은 `round(16 × 1.15) = 18`. 값을 직접 적을 수도 있고(중간 보스·보스처럼 기획 표 값을 그대로 쓸 때),
  계산값과 2 넘게 다르면 경고다. → "`extends` + `scale` 만 바꾸기" 변형이 부모 반경을 물려받아 충돌·필드 등급이 조용히 틀어지는 일이 없다.
  생성 때 몸 반경은 **자른 최종 크기**로 다시 센다: `round(base_radius × 최종 크기)`(정의가 `radius` 를 직접 적었으면 `round(radius × 최종 크기 / scale)`). 썩은 시체 우두머리 = `round(14 × 1.6) = 22`(기획 8.1).
- `melee_slam` 의 피해를 생략하면 그 적의 `damage` 를 쓴다(일반 적 패턴은 시간 배율을 받는 적 피해, 보스 패턴은 표 값). 이벤트 프레임을 생략하면 그림 묶음 클립의 `event_frame`(원작 표 값).
- `behaviors` 는 `extends` 에서 **통째로 교체**된다(배열 규칙). 부모 부품에 하나만 더하려면 `"behaviors_add": [ … ]`, 부모 부품의 매개변수 몇 개만 바꾸려면
  `"behaviors_patch": { "<부품 id>": { "cooldown": 0.7 } }`(부품의 선택 `id` 로 찾아 깊은 병합, 없는 id 는 오류). 패턴·페이즈도 `patterns_add`/`patterns_patch`/`phases_patch` 로 같다.
- `movement`: `flow` / `astar` / `direct`. 위치 잡기 부품(`kite`, `phase_through`)이나 이동 지시(6.6)가 없으면 기본 "주인공 쪽으로"(`SeekHero`).
- `requires`(v0.6, 6.17): 헬파이어 몬스터는 `["hellfire"]`(펠트윈·스컬윙·본 데몬도 — 그림이 diabdat 여도). 이 적을 내는 스테이지의 `requires` 안이어야 한다(13.5-20). MVP 적은 모두 빈 목록.
- `rank`: 정의 자체의 등급 `normal`(기본) / `miniboss` / `boss`. 정예·우두머리는 정의가 아니라 생성 때 붙는 등급이다(6.7).
  `miniboss`·`boss` 는 상한 정리에서 지우지 않고, 보스 막대·처치 연출·드롭 규칙을 고른다.
- `heavy_hit`: 직격 하나가 최대 체력의 이 몫 이상을 깎으면 짧게 멈춘다(3.3 히트 스톱). 없으면 보스 0.04, 정예와 우두머리 0.15, 나머지는 멈추지 않는다. 체력에 견준 주문의 몫이 크게 다른 적만 적는다.
- `strong`은 일반 등급으로 무리에 드물게 섞이는 해골 대장과 무덤지기에 붙인다(기획 9.1). `spawn_group`은 `[1, 1]`이다. 처치는 전리품을 위해 `RunStats.EliteKills`로 센다.
- `elite_eligible`: 기본 `true`. 확률 정예 무리의 종류 뽑기에 쓰던 값이다. 2027-01-01 정예 무리를 없애 지금은 읽는 곳이 없다.
- `spawn_group: [최소, 최대]`(선택): 일반 생성에서 이 종류가 뽑히면 무리 크기를 `rules.spawn.group`(1~3) 대신 이 값에서 뽑는다(폴른 원 4~6, 핀드 3~5, 불꽃 부족 5~7). 감독은 종류를 먼저 뽑고 크기를 뽑는다.
- `interval_limit`(선택, 양의 정수)은 일반 생성 시 적용하는 종별 생존 수 상한이다. 이벤트와 소환은 직접 제한하지 않지만 생존 수에는 포함한다. 감독은 상한에 닿은 종을 추첨에서 빼고, 실제 생성 직전에 남은 자리만큼 무리를 줄인다. 모든 후보가 막히면 `accumulator_hold`까지만 누적한다.
- `death`: `anim`(죽기 클립 재생)만 남았다. v0.2 의 `knight_fade`(원작 exe 검사 그림)는 없앴다(계약 변경 WP1b).
- `anim_speed`(선택, 기본 1): 이 적의 모든 클립 재생 배율. 공격 쿨이 공격 클립 길이보다 짧으면 그 공격만 클립을 쿨에 맞춰 빠르게 재생한다(쿨은 **공격 시작부터** 센다, 기획 8.1).
- 보스·중간 보스용: `enrage: { "after": "03:00", "damage_mul": 2, "speed_mul": 1.3 }`(등장 시각부터 셈), `arrival: { "banner": "해골왕이 깨어났다", "time": 2.5, "shake": { "px": 4, "duration": 0.5 } }`.
  스테이지마다 다르게 하려면 `boss`/`miniboss` 이벤트가 같은 이름의 매개변수로 덮어쓴다. 등장 대사 소리는 신호 `BossArrived`(7.9) → 소리 연결 표의 `enemies.<id>.voice`.

**한 파일에 적 + 투사체 (불타는 해골 궁수)**

```json
{
  "enemies": [
    { "id": "burning_archer", "extends": "skeleton_archer", "name": "불타는 해골 궁수", "tags": ["skeleton", "undead", "ranged", "fire"],
      "variant": "", "glow": { "color": [255, 120, 40], "alpha": 0.2 },
      "hp": 18, "speed": 60, "damage": 9, "xp": 3,
      "behaviors": [
        { "type": "kite", "range_band": [240, 340] },
        { "type": "shoot_projectile", "projectile": "pj_fire_arrow", "clip": "attack",
          "cooldown": 3.0, "cooldown_jitter": 0.4, "range": 340 } ] }
  ],
  "projectiles": [
    { "id": "pj_fire_arrow", "sprite": "farrow", "scale": 0.9, "radius": 5, "speed": 240, "range": 380,
      "blocked_by_obstacles": true, "hit_effect": "fx_spark" }
  ]
}
```

(`skeleton_archer` 는 `set_skelbow` · `white`. 불타는 해골 궁수는 같은 묶음의 원색이라 무기 그림(활)과 색으로 해골 궁수와 구별된다 — 기획 8.2.)
(v0.5) `shoot_projectile` 은 거리·쿨·투사체 길에 더해 **주인공에게 또렷이 보일 때만** 쏘고, `kite` 는 띠 안이어도 또렷이 보이지 않으면 다가간다(6.6, 기획 8.1·8.3).
매개변수로 두지 않고 부품 규칙으로 고정한다 — 데이터로 끌 수 있으면 "보이지 않는 곳에서 맞지 않음"(기획 10.7 공정성)이 조용히 깨진다. `range_band` 최대 + 60 ≤ 빛 반경은 13.5-15 가 본다.

**지휘 + 호위, 분열, 죽은 자리 장판, 돌진, 동료 죽음 공포, 날기** (부품만 발췌)

```json
{ "type": "command_aura", "radius": 200, "target_tag": "skeleton", "buff": "command" }
{ "type": "escort", "default_count": 8, "escort_enemy": "skeleton", "formation_radius": 120, "break_range": 250, "fear_on_leader_death": 1.5 }
{ "type": "split_on_death", "spawn": "corpse_spawn", "count": 3, "throw": 80, "delay": 0.3 }
{ "type": "ground_hazard", "trigger": "on_death", "effect": "fx_poison_pool", "radius": 50, "duration": 3.0,
  "tick": 0.5, "damage": 4, "cap_group": "poison", "cap": 20 }
{ "type": "charge", "range_band": [0, 260], "telegraph": { "effect": "fx_warning_line", "time": 0.5 },
  "speed": 280, "time": 1.0, "stun": 0.8, "cooldown": 4.0, "damage": 10 }
{ "type": "panic_on_ally_death", "radius": 150, "fear": 0.8, "rearm": 1.5, "same_def": true }
{ "type": "phase_through", "alpha_over": 1.0 }
{ "type": "war_cry", "cooldown": 15.0, "clip": "special", "radius": 250, "buff": "war_cry", "duration": 6.0 }
```

- **오라·함성·범위 버프는 보스를 거르지 않으면 보스에게도 걸린다**: `command_aura`·`war_cry`·`buff_area` 는 매개변수 `include_bosses`(기본 `false`)를 가진다.
  `false` 면 정의 `rank` 가 `miniboss`·`boss` 인 적에게는 걸지 않는다(대장 오라가 해골왕의 내려치기를 30 → 37.5 로 바꾸는 일을 막는다). 정예·우두머리(생성 등급)는 받는다.
  지휘 오라는 기획 8.2 가 대상 종(해골·해골 궁수·불타는 해골·불타는 해골 궁수·다른 해골 대장)을 정해 보스·중간 보스 본체에 걸리지 않는 것이 확정이다.
  전투 함성(`war_cry`, 오버로드 반경 250)·스틸메이스 함성(`buff_area`, 반경 300)도 중간 보스·보스 본체에 걸리지 않는다 — 사용자 결정으로 확정(v0.5, 기획 4.2·8.3·9.4, 열린 질문 21 닫힘).
  스틸메이스는 `rank: miniboss` 라 자기 함성도 자신에게 걸리지 않는다(같은 규칙). MVP 데이터에는 `include_bosses: true` 가 없다. 매개변수는 E 단계용으로 남긴다.
- 대장이 전투 중 죽으면 직속 호위와 해당 대장의 호령을 받고 돌격 중인 적에게 `fear_on_leader_death`초 동안 `Flee` 지시를 내린다(기획 8.3). 오라만 받는 주변 해골에게는 영향을 주지 않는다.
- `panic_on_ally_death`(기획 v0.4 새 부품, 폴른 원, WP4): 지난 틱 `EnemyKilled`(`Cause == Damage`) 중 같은 정의·반경 안이 있으면 `Order = Flee(fear)`, 다시 겁먹기까지 `rearm`. 정예·우두머리는 겁먹지 않는다.
  공포 동작은 호위 공포와 같은 `Flee` 지시다(6.6).
- `phase_through.alpha_over`(기획 v0.4): 장애물 위에서의 알파(기본 0.3, 핀드 1.0 — 박쥐는 날므로 흐려지지 않음).
- `ground_hazard` 는 `EnemyAction` 으로 한 번만 등록된다. `behaviors` 안에서 `trigger` 가 붙으면 훅 어댑터가 감싼다(6.6) — 보스 패턴의 동작과 같은 코드다.

**보스 (패턴·페이즈)**

```json
{
  "enemies": [
    { "id": "skeleton_king", "name": "해골왕", "tags": ["undead", "boss"],
      "sprites": "set_sking", "variant": "genrl", "hp": 9000, "speed": 55, "damage": 30, "armor": 0,
      "knockback_resist": 1.0, "xp": 0, "movement": "astar",
      "immunities": ["knockback", "slow"], "show_boss_bar": true, "time_scaling": false, "rank": "boss",
      "enrage": { "after": "03:00", "damage_mul": 2, "speed_mul": 1.3 },
      "arrival": { "banner": "해골왕이 깨어났다", "time": 2.5, "shake": { "px": 4, "duration": 0.5 } },
      "patterns": [
        { "id": "slam", "range_band": [0, 90], "cooldown": 2.0, "clip": "attack",
          "actions": [ { "type": "melee_slam", "damage": 30, "knockback": 60, "shake": { "px": 3, "duration": 0.2 } } ] },
        { "id": "fire_fan", "cooldown": 5.0, "clip": "special", "event_frame": 8,
          "actions": [ { "id": "spread", "type": "projectile_spread", "projectile": "pj_boss_fireball", "count": 3, "arc": 40,
                         "aim": "hero", "damage": 20 } ] },
        { "id": "raise", "cooldown": 15.0, "clip": "special", "event_frame": 8,
          "actions": [ { "id": "summon", "type": "summon", "spawns": [ { "enemy": "skeleton", "count": 8 } ], "radius": 120, "alive_cap": 30 } ] }
      ],
      "phases": [
        { "id": "p2", "hp_below": 0.5, "invulnerable": 1.0, "shake": { "px": 5, "duration": 0.3 },
          "glow": { "color": [255, 60, 40], "alpha": 0.3 }, "speed": 70,
          "patch": {
            "fire_fan": { "cooldown": 3.5, "actions_patch": { "spread": { "count": 5, "arc": 80 } } },
            "raise":    { "cooldown": 10.0, "actions_patch": { "summon": { "spawns": [ { "enemy": "skeleton", "count": 6 }, { "enemy": "burning_dead", "count": 2 } ] } } } },
          "add": [], "remove": [] } ]
    }
  ]
}
```

스틸메이스의 "전투 함성"(기획 9.4)은 한 패턴에 동작 둘이다.

```json
{ "id": "battle_cry", "cooldown": 20.0, "clip": "special",
  "actions": [ { "type": "summon", "spawns": [ { "enemy": "goatman", "count": 4 } ], "radius": 120, "alive_cap": 30 },
               { "type": "buff_area", "radius": 300, "buff": "war_cry", "duration": 6.0 } ] }
```

도살자(기획 9.5)는 특수 그림이 없어 시체 부르기를 `"clip": "idle"` + 소환 자리 `fx_blood_burst` 로 보이고, 피의 땅은 `telegraphed_blast`(`"points": { "hero": true, "around": 2, "radius": 120 }`)다.
2페이즈에서 대사를 한 번 더 내는 것은 페이즈의 `"voice": true`(v0.3, 계약 변경) → 신호 `BossPhase`(7.9).
(v0.5.3) 해골왕 `hp` 는 기획 v0.6.2 의 9000 이다(도살자 15000 → 18000 — 중간 보스가 늘어 보스 전 상자 강화가 늘었다, 기획 9.4·9.5).

- (해골왕에 `skeleton` 태그를 달지 않는다 — `target_tag: skeleton` 오라·호위 규칙의 대상이 아니다. 태그는 "같은 종 규칙의 대상" 이라는 뜻으로만 단다.)
- 패턴 `range_band` 는 [최소, 최대] 거리, `hp_once` 는 HP 문턱 1회. `telegraph` 는 선택이지만 **예고 필수 조건**에 걸리는 패턴·능력은 없으면 로딩 오류다(기획 12.6·13.5-13).
  기준값은 `rules.enemies.telegraph_required` 에 둔다(6.10): `{ "min_damage": 10, "min_time": 0.4, "melee_reach_over_contact": 50, "heavy_melee_damage": 25, "heavy_melee_windup": 0.35 }`.
  "피해" 는 **기본 피해**(정의에 적은 값 — 동작의 `damage`, 생략하면 그 적의 `damage`. 시간·등급·버프·광폭화 배율 전)다. 부품 종류로 나눈다(정의끼리만 보므로 자원 없이 돈다):
  - **예고 필수** — 기본 피해 ≥ `min_damage` 인 ① 범위 즉발 피해(`radius` 가 있는 `melee_slam`, `telegraphed_blast` — 불타는 접두사의 죽음 폭발 포함, `self_destruct`) ② 돌진(`charge`·`dash`).
    `telegraph.time` ≥ `min_time` 이어야 한다. `self_destruct` 는 `fuse`(번쩍임)가 예고다(`fuse` ≥ `min_time`).
  - **예고 없어도 됨** — 근접 단일 대상(`radius` 없는 `melee_slam`, `chase_melee`)으로 닿는 거리 ≤ 자기 반경 + 주인공 반경(`rules.hero.radius`) + `melee_reach_over_contact`:
    공격 그림이 예고다. 단 기본 피해 ≥ `heavy_melee_damage` 면 공격 시작부터 이벤트 프레임까지 `(event_frame − 1) × 프레임 시간 / anim_speed` ≥ `heavy_melee_windup` 이어야 한다(해골왕 내려치기 30·도살자 식칼 35·스틸메이스 강타 25).
    투사체(`projectile_spread`·`shoot_projectile` — 폭발이 있어도 날아오는 그림이 예고)와 장판 틱(`ground_hazard`, 투사체 `on_end`)도 예고 없어도 된다.
  - 단일 대상인데 닿는 거리가 위 값을 넘는 근접은 기획 12.6 의 두 갈래에 없다 — 오류 대신 경고로 알린다(기준을 기획에 물을 자리).
- `clip`: `attack`·`special`·`idle`(기획 13.3). 쓰는 클립이 그림 묶음에 없으면 로딩 오류(도살자 `fatc` 에는 `special` 이 없다).
- `actions` 는 **같은 이벤트 프레임에 순서대로** 실행한다(시전 애니메이션 한 번, 소환과 버프가 같은 틱). 여러 틱 걸리는 동작(`dash`)은 목록의 마지막에만 올 수 있다(검증).
- `arc` = 전체 퍼짐각(±20° = 40). 360 이면 사방.
- 페이즈 `patch` 는 패턴 ID 별 깊은 병합(패턴 안 동작은 `actions_patch` 로 동작 `id` 별), `add`/`remove` 는 패턴 목록 조작.
  **로더(WP7)가** 정의 `patterns` 에서 시작해 첫 페이즈부터 그 페이즈까지 `patch → add → remove` 를 **누적** 적용하고, 부품 매개변수 역직렬화·연결까지 마친 완성 목록을
  `PhaseDef.Patterns` 에 채운다(WP1 코드). 같은 ID 패턴은 원래 자리를 지킨다. WP4 는 `PhaseDef.Patterns` 만 읽고 JSON 을 다시 풀지 않는다(6.6).
- 일반 적도 `patterns` 를 가질 수 있다(`mud_man`). 패턴과 `behaviors` 의 능력 부품은 같은 실행 경로를 탄다(6.6).

**중간 보스 — 패턴 틀 + 일반 부품** (v0.5.3, 기획 v0.6.2 9.4. 부품만 발췌. 이셀라의 지금 패턴과 값은 기획 9.4와 `act1.json`을 본다)

```json
{ "id": "blackash", "name": "왕의 마지막 화살 이셀라", "tags": ["undead", "fire"], "rank": "miniboss",
  "sprites": "set_skelbow", "variant": "bashtb", "glow": { "color": [255, 120, 40], "alpha": 0.2 }, "scale": 1.5, "radius": 18,
  "hp": 2100, "speed": 62, "damage": 0, "armor": 1, "knockback_resist": 0.9, "xp": 150, "movement": "astar",
  "immunities": ["slow"], "show_boss_bar": true, "time_scaling": false, "drop_table": "dt_miniboss",
  "behaviors": [ { "type": "kite", "range_band": [220, 320] } ],
  "patterns": [
    { "id": "raise_60", "hp_once": 0.6, "clip": "special",
      "actions": [ { "type": "summon", "spawns": [ { "enemy": "burning_dead", "count": 4 } ], "radius": 140, "alive_cap": 12 } ] },
    { "id": "raise_30", "hp_once": 0.3, "clip": "special",
      "actions": [ { "type": "summon", "spawns": [ { "enemy": "burning_dead", "count": 4 } ], "radius": 140, "alive_cap": 12 } ] },
    { "id": "fire_rain", "cooldown": 8.0, "clip": "attack", "clear_sight": true,
      "actions": [ { "type": "telegraphed_blast", "points": { "hero": true, "around": 3, "radius": 110 },
                     "telegraph": { "effect": "fx_warning_circle", "time": 0.8 }, "radius": 55, "damage": 18, "effect": "fx_fire_explosion" } ] },
    { "id": "fire_fan", "range_band": [0, 340], "cooldown": 2.8, "clip": "attack", "clear_sight": true,
      "actions": [ { "type": "projectile_spread", "projectile": "pj_fire_arrow", "count": 5, "arc": 60, "aim": "hero", "damage": 10 } ] } ] }

// 데스스핏 산성 자국 — 클립 없는 쿨 동작은 behaviors 의 trigger: cooldown(기획 8.3)
{ "type": "ground_hazard", "trigger": "cooldown", "cooldown": 2.0, "effect": "fx_acid_pool", "radius": 45, "duration": 4.0,
  "tick": 0.5, "damage": 5, "cap_group": "acid", "cap": 20 }
// 슬러지 남작 죽으면 분열 — 썩은 시체와 같은 부품, 나올 적만 다름
{ "type": "split_on_death", "spawn": "mud_man", "count": 3, "throw": 80, "delay": 0.3 }
```

- **`clear_sight`**(패턴 조건, v0.5.3 — 기획 13.3 "또렷이 보임"): `true` 면 `PatternAbility.TryBegin` 이 다른 조건에 더해 `PatternAbility.Sighted` 를 보고, 이벤트 프레임에 한 번 더 본다(6.6). 일반 적은 또렷이 보일 때만 참이다. 중간 보스와 보스는 방 전체를 보므로 도약·돌진·솟구치기를 어디서든 시작하고, 곧게 쏘는 공격(`Barrage`·`Vomit`·`RetreatShot`)만 화면 안이고 길이 트였는지(`ShotOpen`)를 본다. 직선 예고가 있는 몸통 돌진은 꼬리 탄과 끝 내려찍기가 없으면 시작할 때만 검사한다. 단독 탄막 중 `commit_on_warning`을 켠 모르덴의 사방 분사와 이셀라 관통 저격(뒤따르는 길 폭발과 `CinderSnipe` 포함), 모르덴의 토하기(`Vomit`)는 예고를 시작하면 시야가 끊겨도 취소하지 않는다. 조준은 시야 안에서 `aim_lock_lead`초 전까지 갱신한다. 관통 저격은 이동 속도로 화살 도착 위치를 예측하며 벽 뒤로 숨으면 마지막 사선을 유지한다. `ActionState.Dir`과 `Point`가 예고와 실제 발사의 방향 및 사거리를 함께 결정한다.
  원거리 사격과 모르덴의 토하기·사방 분사·도약·돌진·독늪 솟구치기에 사용한다. 계약 `PatternDef.ClearSight`(WP1d).
- 중간 보스도 `behaviors` 와 `patterns` 를 함께 가진다(정의 형이 이미 둘을 따로 가진다). 슬롯 = 정의 부품 + 패턴 합집합: 이셀라 11(`kite` + 두 페이즈의 패턴 10), 데스스핏 3, 슬러지 남작 3(패턴 2 + 죽음 훅) — 12 안.
  `kite` 의 "다가감"(`SeekHero`)은 정의 `movement` 대로 A* 를 탄다(4.4 `MoveIntent`), 물러남(`Away`)·멈춤(`Hold`)은 일반 궁수와 같다.
- `rank: miniboss` 의 `damage` 는 쓰는 근접 부품이 없으면 0 이다(이셀라·데스스핏 — 몸이 닿아도 피해 없음, 기획 9.4). `drop_behind`(px, 이셀라 64)가 있으면 드롭을 죽은 몸의 등 뒤로 비켜 놓는다. 쓰러진 몸과 유언하는 얼굴을 가리지 않게 하는 값이고, 등 뒤가 벽이면 비스듬한 쪽을 찾는다. 정예 상자·금화·룬은 드롭 표 `dt_miniboss`(WP3)가 낸다.
- 해골 일으키기 두 번은 `hp_once` 패턴 둘이다(문턱 하나에 한 번씩). 불러낸 불타는 해골은 `summon` 의 등장 연출(`Emerging` 0.4s, 6.6)을 탄다.
  이셀라에도 `skeleton` 태그를 달지 않는다(위 해골왕과 같은 이유 — 대장 오라·호위 규칙의 대상이 아니다).

### 6.6 행동 부품 실행 모델 (WP4 소유, 이 절이 설계)

적 하나는 **이동 방식 1개 + 부품 여러 개 + 인스턴스 상태**다. 부품 객체는 정의당 하나(매개변수만 가진 불변 객체)이고, 적마다 다른 값은 슬롯·행동 상태·이동 지시에 둔다.

**부품 역할과 시그니처** (`Sim/Enemies/Parts/Contracts.cs`, WP4 소유. 레지스트리 종류는 `EnemyBehavior` / `EnemyAction`)

| 역할 | 인터페이스 | 예 |
|---|---|---|
| 위치 잡기 | `IPositioningPart` | `kite`, `phase_through` |
| 능력(독점 행동) | `IAbilityPart` | `chase_melee`, `shoot_projectile`, `self_destruct`, `charge`, `war_cry`, 모든 패턴(`PatternAbility`). 클립을 시작할 때 신호 `EnemyAttack`/`EnemySpecial`(7.9) |
| 지속 효과 | `IAuraPart` | `command_aura`, `panic_on_ally_death`(지난 틱 `EnemyKilled` 를 보고 `Flee` 지시), `PhaseController`(페이즈가 있으면 저절로 붙음) |
| 훅 | `ISpawnHookPart`, `IDeathHookPart`, `IHitModifierPart` | `escort`(데려오기·공포), `split_on_death`, `heavy_strike`, (E) `lifesteal` |
| 동작(패턴·훅 안쪽) | `IEnemyAction` | `melee_slam`, `projectile_spread`, `telegraphed_blast`, `dash`, `summon`, `ground_hazard`, `buff_area` |

```csharp
public interface IEnemyBehavior { }
public interface IAbilityPart : IEnemyBehavior
{
    bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action);     // 조건(거리·쿨·길 트임·또렷이 보임·HP 문턱) 확인 후 시작
    ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action);  // Running / Done
    void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why) { }
}
public interface IPositioningPart : IEnemyBehavior
{
    bool TryPosition(in EnemyCtx ctx, ref PartSlot slot, out MoveIntent intent);  // false 면 다음 부품·기본 이동
}
public interface IAuraPart : IEnemyBehavior { void Tick(in EnemyCtx ctx, ref PartSlot slot); }
public interface ISpawnHookPart : IEnemyBehavior { void OnSpawn(in EnemyCtx ctx, in SpawnContext spawn); }
public interface IDeathHookPart : IEnemyBehavior { void OnDeath(in EnemyCtx ctx); }                    // KillCause.Damage 일 때만 불린다
public interface IHitModifierPart : IEnemyBehavior
{
    void ModifyOutgoing(in EnemyCtx ctx, ref DamageRequest request);                // 요청을 만들 때 (heavy_strike 넉백)
    void OnHitLanded(in EnemyCtx ctx, in HitLanded hit) { }                         // 다음 틱 (흡혈)
}
public interface IEnemyAction
{
    void Begin(in EnemyCtx ctx, ref ActionState action);                             // 이벤트 프레임(또는 훅 순간)에 한 번
    ActionStatus Tick(in EnemyCtx ctx, ref ActionState action) => ActionStatus.Done;  // 여러 틱 동작(dash)만 구현
}

[InlineArray(12)] public struct PartSlots { private PartSlot _e0; }
public struct PartSlot    { public float Cooldown, Timer; public int Counter; public bool Fired; public EntityId Ref; }
public struct ActionState { public sbyte PartIndex, ActionIndex; public byte Stage; public float T; public Vector2 Dir, Point; public EntityId Target; }
public readonly struct EnemyCtx(World world, Enemy self) { /* 거리·길 트임·SeenClearly·ShotOpen·Pace·난수(Ai)·적대 대상 질의·ICombatSpawner·피해 요청·버프 붙이기·PlacementResolver 도우미 */ }
```

- `EnemyThinkSystem`은 매 틱 모든 적의 기절 시간을 갱신한 뒤 `PackTactics.Prepare`에서 `MeleeFormation`으로 근접 공격 차례와 방패 위치를 정한다. 사격·돌진·점화·투척은 같은 방에서 주인공을 노리는 적끼리 준비 시작을 분산한다. 실제로 `TryBegin`이 성공해야 다음 시작 시각을 기록한다. 대기 중에는 쿨다운을 소비하지 않고 기존 이동 명령과 골렘 유인을 우선한다. `barrage.keep_distance`가 켜진 단독 연사는 후퇴 중 `BeginTick`도 미뤄 다음 파도까지 남은 틱을 보존한다.
- 구울은 시작 시각 외에 준비 시간과 이동 거리로 예상 접촉 틱을 계산한다. 이셀라의 부채 사격은 `Barrage.LockBeforeRelease`에 맞춰 예고와 실제 발사 방향을 함께 고정한다. `Barrage.Recovery`는 마지막 파도 뒤 활을 내리는 시간이고, 그동안에는 이동도 다음 공격도 하지 않는다.
- `GroundPoolPattern`이 생성 시 `Hazard.SpellWall`에 줄 배치 여부를 기록한다. `PackTactics.Prepare`에서 활성 칸을 모아 `SpellWallTactics`가 적 반경을 포함한 원별 경로 검사를 한다. 이탈은 진행 중인 행동과 호위 지시 다음에, 우회는 이동 목표를 정한 뒤에 적용한다. 시전 틱과 무기 칸이 같은 줄의 양 끝만 우회 후보로 쓴다. 장판의 실제 타격과 수명은 `HazardsSystem`에서 처리한다.
- `AutoplayPolicy`는 폭발 반경에 주인공 반경을 한 번만 더한다. 돌진 폭과 내려찍기 반경은 해당 공격의 설정을 읽고 피해가 없는 순간이동 예고는 회피 대상에서 제외한다.
- 방패가 깨지면 `Enemy.CurrentSprites`가 생존 및 사망 그림을 `broken_guard_sprites`로 바꾼다. 공격 판정은 기존 클립 기준이며 파괴를 일으킨 한 번의 피해에만 `DamageNumber.GuardBreak`를 기록한다.
- **시야 조건**(v0.5, 기획 10.7 공정성): 일반 적의 `EnemyCtx.SeenClearly` = `World.Visibility.IsClearlyVisible(self.Pos, self.BodyTop)`(4.11 — v0.5.1: 몸 위 끝까지).
  2026-12-26: 중간 보스와 보스(`rank`)는 방 전체를 본다(사용자 "보스는 전맵을 다 본다고 생각하고 싸워야 할 듯", 기획 9.4 "방 전체를 봄"). `SeenClearly` 가 늘 참이라 등불 밖에서도 패턴과 추격을 시작한다. 보스는 안개와 상관없이 늘 그려지므로(7.10) 안 보이는 데서 시작하는 공격은 없다.
  곧게 쏘는 공격만 `EnemyCtx.ShotOpen` = `Visibility.InView(self.Pos, BodyTop × 0.5)` + `Nav.ProjectileLineClear` 를 본다. 화면 밖이나 벽 너머에서는 쏘지 않고 다가온다. v0.5.3 의 "등급과 상관없이 실제 시야" 는 이 결정으로 버렸다. 이 조건을 쓰는 곳은 넷이다.
  - `shoot_projectile.TryBegin`: 거리·쿨·`ProjectileLineClear` 에 더해 `SeenClearly`. v0.5.3: **이벤트(발사) 프레임에 `SeenClearly` 를 한 번 더 보고, 거짓이면 그 발사만 버린다**(클립은 끝까지, 쿨은 씀).
    시작과 발사 사이(활 클립 약 0.5s)에 주인공이 움직여 안 보이게 될 수 있는데, 공정성 `unseen_shots`(10.1)는 투사체가 생기는 순간을 센다 — 기획 8.1 "또렷이 보일 때만 쏜다" 를 쏘는 순간에 맞춘다. `[해석]`
  - `PatternAbility`(v0.5.3): 패턴에 `clear_sight` 가 있으면 `TryBegin` 조건에 `Sighted`(탄막·토하기·도약 사격이 든 패턴은 `ShotOpen`, 그 밖은 `SeenClearly`), `ActionState.SightGated`가 참일 때만 이벤트 프레임에 다시 보고 거짓이면 그 패턴의 `actions` 를 하나도 `Begin` 하지 않는다(위와 같은 규칙).
    `clear_sight` 패턴이 만드는 투사체는 `EnemyProjectileSpawn.SightGated = true`(WP1d) — 공정성 계측이 이 발사를 보스 제외에서 빼고 센다(10.1). 보스의 발사는 화면 밖에서 나갔을 때만 센다.
  - `kite.TryPosition`(v0.5.1 — 기획 v0.6.1 8.3 "띠 당기기", 떨림 막기 R29): L = `World.Visibility.ClearReach(normalize(self.Pos − HeroPos), self.BodyTop)`(그 방향으로 또렷이 보이는 가장 먼 거리, 벽 제외).
    쓰는 띠 = 최대' = min(최대, L − 10), 최소' = min(최소, 최대' − 40). ① `SeenClearly` 가 거짓이거나 거리 > 최대' → `SeekHero`(다가감). ② 거리 < 최소' → 물러남. ③ 그 밖 → 멈추고 쏨.
    v0.9 플레이 관찰: 거리 < 최소' 인데 `SeenClearly` 가 거짓이면(벽 모서리 뒤) ① 보다 먼저 **멈춤** — ① 을 먼저 따르면 1px 다가가 보임 → ② 물러남 → 안 보임을 매 틱 되풀이했다(액트 1 씨앗 7, `kite_switches` 3921 > kite 적 초 2577). 안 보이니 쏘지도 않는다.
    띠 폭이 늘 40 이상이라 주인공이 조금 움직여도 쏘기·이동을 오가지 않는다. 양옆은 L = R − 40 ≥ 최대 + 20 이라 띠가 그대로이고, 화면 위아래 쪽에서만 당겨진다(위쪽 한계 약 164~194 가 띠 최소보다 작아도 쏠 자리가 있다).
    L 은 틱마다 그 적 방향으로 한 번(사각형 네 변과 원 하나의 교점 — 할당 없음). 물러날 수 없을 때(0.5s 못 움직임) 제자리 사격은 그대로이고 `shoot_projectile` 쪽 조건을 탄다.
    `kite` 상태가 바뀔 때마다 `World.Fairness.KiteSwitches` 를 1 늘린다(계측, 10.1).
  - `charge.TryBegin`: 길 트임(`HasClearLine`)·거리 ≤ 260 에 더해 `SeenClearly`. 돌진 중에 안 보이게 되어도 끊지 않는다(시작 조건일 뿐).
  중간 보스 이셀라(기획 9.4)의 `kite` 는 같은 규칙에서 빛만 뺀다. `SeenClearly` 대신 `ShotOpen` 으로 다가갈지 정하고, `ClearReach` 대신 `ViewReach`(몸 높이의 절반)로 띠를 당긴다. `later_band`가 있으면 `PhaseIdx > 0`부터 그 띠를 쓴다. 화살을 만들지 않는 48px(`spawn_clear`)보다 넉넉히 멀어야 한다.
  `clear_sight` 가 없는 보스 패턴(`PatternAbility`)·근접(`chase_melee`·`melee_slam`)·`self_destruct`·오라·함성에는 시야 조건이 없다(기획 9.5 — 보스는 늘 보이고, 근접·자폭은 닿아야 맞는다).
  대신 그리기가 닿는 적을 늘 보인다: 근접은 `Enemy.TouchReach`(4.11), 자폭은 **점화 중 `Visual.ForceShown = true`**(v0.5.1 — 점화 뒤 주인공이 벽 모서리를 돌아도 반경 60 폭발 전에 번쩍임 예고가 보인다, 기획 12.6).
  E 단계에 멀리서 때리는 새 부품을 만들면 같은 `SeenClearly` 를 쓴다(6.13 "새 부품" 규칙). 시험은 10.1 `Enemies`, 전체 계측은 10.1 `InvariantChecker` 의 공정성 열.
- **`Enemy.BodyTop`·`Enemy.TouchReach`**(v0.5.1): 생성 때 한 번 쓴다(WP4). `BodyTop` = 그림 묶음 `body_height`(6.3) × 최종 크기(px, Core 정의만으로 계산 — 그림 파일 없이 됨).
  `TouchReach` = max(`rules.sight.touch_margin`, 능력 부품 중 단일 대상 근접(`chase_melee`, `radius` 없는 `melee_slam`)의 사거리 − 두 반경 + 10)(기획 v0.6.1 "닿는 거리"). 보스·중간 보스는 늘 보이므로 계산만 하고 쓰지 않는다.

- **훅 어댑터**: `behaviors` 원소에 `trigger` 가 있으면 그 `type` 을 `EnemyAction` 에서 찾아 `TriggeredAction` 으로 감싼다.
  `on_death` → `IDeathHookPart`, `on_spawn` → `ISpawnHookPart`, `cooldown` → 클립 없는 `IAbilityPart`. 접두사 `fire_enchanted` 의 `telegraphed_blast`, `black_death` 의 `ground_hazard` 가 보스와 같은 동작 코드를 탄다.
  (v0.5.3) `cooldown` 훅은 **그 틱에 끝나는 즉시 동작**이다: `TryBegin` 이 `Begin` 까지 하고 독점 행동을 남기지 않는다 → 같은 틱 7번(이동 의도)이 그대로 돈다.
  데스스핏 산성 자국(기획 9.4 — 표에는 패턴으로 적혔지만 클립이 없다)이 이것이다. 데스스핏은 걸으면서 2s 마다 웅덩이를 남긴다. 다른 독점 행동(시전 클립)이 진행 중인 틱에는 미뤄진다(5번).
- **`PatternAbility`**(데코레이터): 조건(`range_band`·`cooldown`·`hp_once`, v0.5.3 `clear_sight`) → 클립 재생 → 예고가 있으면 `Telegraph` 를 만들고 예고 시간 동안 클립을 이벤트 프레임 앞에서 멈춤 →
  이벤트 프레임에서 `actions` 를 순서대로 `Begin` → 마지막 동작이 `Running` 이면 `Done` 까지 `Tick`.
- **슬롯 수**: 부품 슬롯은 적마다 `PartSlots`(인라인 12칸) — 정의 부품 + 모든 페이즈 패턴의 합집합 + 접두사 부품. 12 를 넘는 정의·조합은 로딩 오류(접두사 조합은 최대 2개 기준으로 검사). 풀에서 꺼낸 적에 배열을 새로 만들지 않는다.
- **페이즈**: 덮어쓴 매개변수를 가진 완성 패턴 목록은 **로더(WP7)가** `PhaseDef.Patterns` 에 채워 둔다(6.2 3·4단계). WP4 는 그 목록과 정의 `patterns` 로
  적이 처음 쓰일 때 "페이즈마다 쓰는 패턴 = 합집합 안 슬롯 번호 배열" 표를 한 번 만들 뿐 JSON 을 다시 풀지 않는다. 전환은 "지금 쓰는 목록 번호" 하나만 바꾼다
  → 쌓인 쿨다운이 엉뚱한 패턴에 붙지 않고, 실행 중 깊은 병합·할당이 없다. 전환 연출(무적·흔들림·발광·속도, `voice` 면 신호 `BossPhase`)은 `PhaseController` 가 한다.

**인스턴스 상태 — 생성 맥락·이동 지시·관계** (기획 8.3 행진·호위·공포, 9.5 소환 상한, 2.3 상한 정리 순서)

```csharp
public enum SpawnSource : byte { Interval, ElitePack, Ring, March, Escort, EscortMember, Miniboss, Boss, EventOther, Split, Summon, Stress }
public readonly record struct SpawnContext(SpawnSource Source, EntityId Owner, int EscortCount = -1);   // 계약 (WP1). -1 = 정의 기본값

public enum OrderKind : byte { None, March, Follow, Flee, Rush }
public struct MoveOrder { public OrderKind Kind; public Vector2 Dir; public EntityId Leader; public Vector2 Offset; public int UntilTick; public Vector2? Target; }
```

- `Enemy` 에 `Source`(생성 출처), `Leader`(호위가 따르는 대장), `Summoner`(소환자), `Order`(이동 지시)를 둔다(WP4 조각, 11.2).
- **생성 훅은 출처를 본다**: `escort` 의 `OnSpawn` 은 `Source == Escort`(이벤트) 일 때만 호위를 데려온다. 수 = `EscortCount ≥ 0` 이면 그 값(이벤트 `escorts`, 0 포함), 아니면 `default_count`.
  구간 생성으로 나온 적은 호위가 없다. 호위 하나하나는 `Source = EscortMember`, `Leader = 대장`, `Order = Follow(대장, 대형 자리)`, 자리는 `PlacementResolver`. 2027-01-01부터 `escort` 부품을 쓰는 적은 없다.
- **이동 지시**: `march` 이벤트는 `Order = March(방향, 지금 + 직진 시간)`. `toward_entry` 면 `Target` = 그 진입점(월드 px, `World.Resolved`)이고, 발이 `Target` 에서 48px 안에 들거나 지나치면
  (`Dir · (Target − 발) ≤ 0` — 분리에 밀려 그 점을 못 밟는 무리 가장자리도 풀리게) `UntilTick` 전이라도 지시를 푼다(기획 10.3 v0.5). `Follow` 는 주인공이 그 호위의 `break_range` 안에 들거나 대장이 죽으면 풀린다. 공포는 `Order = Flee(UntilTick)`.
  `Rush`는 호령 당시 정한 지점으로 돌격한다. 대장이 전투 중 죽은 틱에는 사망 처리에서 공포로 전환할 수 있도록 지시를 유지한다.
  지시는 위치 잡기만 대신한다. 행진 중에도 사거리 안이면 공격한다(공포만 능력을 막는다).
- **소환 상한**: `summon` 은 `Summoner == 자신` 인 살아 있는 적 수를 세서(저장소를 한 번 훑음, 소환은 드물다) `alive_cap` 까지만 부른다.
- **상한 정리 순서**: 감독의 `SpawnGate.Reserve(source, n)` 가 출처를 셋으로 나눈다 — 일반(`Interval`) → 이벤트(`ElitePack`·`Ring`·`March`·`Escort`·`EscortMember`·`Miniboss`·`Boss`·`EventOther`) → 분열·소환(`Split`·`Summon`).
  일반은 300 에서 막힘, 이벤트는 화면 밖 먼 일반 적을 `Culled` 로 지워 자리를 냄, 분열·소환은 360 까지 같은 방법으로(기획 2.3). `Stress` 는 상한 검사를 건너뛴다(개발 옵션).

**매 틱 `EnemyThink` 순서** (적 하나)

1. 생애 상태: `Entering`(진입점까지 `Straight` 의도), `Emerging`(0.4s `Hold`)면 그 처리만. `Stunned` 면 `Hold`.
2. 지난 틱 `HitLanded` 중 자기가 때린 것 → `IHitModifierPart.OnHitLanded`.
3. 버프 만료 정리, 지속 효과 부품 `Tick`(오라는 대상에게 2틱짜리 버프를 다시 붙인다 — 범위를 벗어나면 저절로 사라짐).
4. 이동 지시가 `Flee` 면 `Away(주인공)` 의도만 내고 8번으로(능력 안 씀).
5. 독점 행동이 진행 중이면 그 부품의 `Tick` 만(끝나면 `Active` 로).
6. 아니면 능력 부품을 슬롯 순서대로 `TryBegin`한다. 중간 보스는 `MinibossTactics.PickPattern`이 고른 패턴만 시도한다. 체력 문턱을 먼저 처리하고 나머지는 선호 거리와 전황을 합산한다. 점수가 같으면 가장 오래 쓰지 않은 공격(`BossTactics.LastUsed`)을 고른다. 정의 순서로 고르면 뒤에 적힌 공격이 끝내 나오지 않을 수 있었다. 후보를 검토하는 동안 쿨다운을 소비하지 않는다. 납골당의 세 보스는 개체별 `BossTactics`에 관찰한 회피·시전·물약 사용과 공격 이력을 기록한다. 소환수와 독늪은 12틱 간격으로 확인한다. 아르켄은 이 길을 쓰지 않고 부품 `ArkenKing` 하나가 고른다.
7. 독점 행동이 없으면 이동 의도: 이동 지시(`March` → `Heading`, `Follow` → `SeekPoint(대장 + 자리)`)가 있으면 그것, 없으면 위치 잡기 부품, 없으면 `SeekHero(ctx.Pace)`(보스의 `hurry` 는 주인공이 멀거나 벽을 돌아가야 할 때 걸음을 재촉한다).
8. 이동 속도(`MoveSpeed` = 정의 × 등급 × (1 + 접두사·버프 `speed_pct` 합) × 광폭화)와 표시 상태(`Visual`, 아래)를 쓴다. 애니메이션 시계(`AnimClock`) 진행.

- 죽음(`DeathHooks`): `Cause == Damage` 면 진행 중 행동에 `Interrupt(Death)` → `self_destruct` 는 여기서 폭발하지 않고 `fx_spark` 만(기획 8.3) → 죽음 훅들 → 호위 공포.
  `Collapse`·`Culled` 는 행동만 끊고 훅을 부르지 않는다(분열·폭발·웅덩이 없음).
  (v0.5.3, 기획 9.4 슬러지 남작) 중간 보스의 죽음 훅도 같은 순서다: 13 `DeathHooks` 가 분열(`split_on_death` — 머드맨 3, `Source = Split`, 일반 등급, 그 틱의 시간 배율, 분열·소환 상한 360 의 `SpawnGate`)과 `EnemyKilled` →
  14 `DeathRewards`(WP3)가 드롭 표 `dt_miniboss`(정예 상자·금화·끌어당김 룬) → 히트 스톱 0.08s(`World.Freeze`, 기획 12.6 — 지금까지 거는 곳이 정해지지 않았다. `DeathHooks`(WP4)가 `rank: miniboss`·우두머리 처치에서 그 틱에 건다).
  분열체는 생긴 다음 틱부터 세고(3.5) `delay` 0.3s 를 기다리므로 히트 스톱 동안 움직이지 않는다. 최종 보스 처치로 무너지는(`Collapse`) 슬러지 남작은 분열하지 않는다(기획 2.2·9.4).

**표시 상태 `EnemyVisual`** (기획 8.3 번쩍임·알파, 9.1~9.3 발광)

```csharp
public struct EnemyVisual { public Rgb GlowColor; public float GlowAlpha; public Rgb FlashColor; public float FlashAlpha; public float AlphaMul; public Rgb FootRingColor; public float FootRingAlpha;
                            public bool ForceShown; }   // v0.5.1: 안개와 상관없이 그림(자폭 점화 중, 7.10)
```

- `EnemyThink` 8번에서 정의·등급·접두사·버프·부품이 여기에 쓴다. 렌더(WP5)는 이것만 읽고 부품 종류나 `ActionState` 를 해석하지 않는다 → 새 부품이 렌더 코드를 바꾸지 않는다.
  - 기본: 정의 `glow`·`alpha`. 등급: 정예 파랑 맥동(1.2s, 알파 0.25~0.45 — 스테이지 틱으로 계산), 우두머리 금색.
  - 겹칠 때: **접두사 발광 색 > 등급 발광 색, 맥동 주기는 등급 것**.
  - 부품: `self_destruct` 점화 중 발광 알파 0.35↔0.9·`ForceShown`, `charge` 예고 중 붉은 `Flash`(구울은 `GhoulChargeArt`가 전신 번쩍임과 바닥 선을 눈빛으로 대체한다. 자동 회피용 선은 유지하며 도약 높이는 몸 그림에만 적용한다), `phase_through` 가 장애물 위(`Clearance < 0`)면 `AlphaMul` = `alpha_over`(기본 0.3, 핀드 1.0), 버프의 `overlay`는 수혜자에게 약한 오라로 표시한다. `overlay`가 없으면 `foot_ring`을 쓴다.
- 맞을 때 흰 번쩍임은 WP3 가 쓰는 공통 필드 `HitFlashTime` 이고, 렌더가 `Visual` 위에 더한다. 시체에는 `CorpseSpawned` 가 그 순간의 색조·알파·발광을 복사해 간다.

### 6.7 등급·접두사 `affixes`, 버프 `buffs`

```json
{
  "affixes": [
    { "id": "berserk", "name": "광폭한", "stats": { "speed_pct": 0.35, "attack_cooldown_pct": -0.30 }, "glow": [255, 60, 60] },
    { "id": "ironskin", "name": "강철 피부의", "stats": { "armor": 3, "hp_pct": 0.5 }, "immunities": ["knockback"], "glow": [170, 170, 180] },
    { "id": "fire_enchanted", "name": "불타는", "glow": [255, 140, 40], "exclude_tags": ["fire"],
      "behaviors_add": [ { "type": "telegraphed_blast", "trigger": "on_death", "points": "self",
                           "telegraph": { "effect": "fx_warning_circle", "time": 0.5 },
                           "radius": 70, "damage": 12, "effect": "fx_fire_explosion" } ] }
  ],
  "buffs": [
    { "id": "command",       "stats": { "speed_pct": 0.25, "damage_pct": 0.25 }, "foot_ring": [255, 210, 90] },
    { "id": "war_cry",       "stats": { "damage_pct": 0.30 }, "foot_ring": [255, 80, 60] },
    { "id": "slow_hellfire", "stats": { "speed_pct": -0.25 }, "debuff": "slow" }
  ]
}
```

- **적 능력치 키 `EnemyStatKey`**: `hp_pct`, `armor`, `speed_pct`, `damage_pct`, `attack_cooldown_pct`, `knockback_resist`. 접두사 `stats` 와 버프 `stats` 가 같은 키를 쓰고,
  목록에 없는 키는 로딩 오류다(주인공 쪽 `StatKey`·13.5-9 와 같은 장치).
  - 적용: `hp_pct`·`armor`·`knockback_resist` 는 생성 때 한 번(접두사만 — 단 버프 `armor` 는 맞는 순간 더함, 아래 항목). `speed_pct`·`damage_pct` 는 매 틱(버프 포함) 더해서 곱한다(기획 4.2 "버프%는 더함").
    `attack_cooldown_pct` 는 **모든 능력 부품과 패턴의 `cooldown` 매개변수**에 × (1 + 합)(최소 ×0.3). 보스·중간 보스는 접두사를 받지 않는다.
- 접두사 `exclude_tags`·`exclude_parts`: 이 태그나 부품을 가진 적에게는 붙지 않는다(예: `fire_enchanted` 는 `burning_dead` 에 안 붙음, E `phasing` 은 `phase_through` 를 가진 핀드에 안 붙음).
- **버프**: 부품은 버프 ID 와 시간만 넘긴다(`"buff": "command"`). 적마다 `BuffSlots`(인라인 6칸: 버프 정의 번호, 끝 틱, 값 배율). **같은 버프는 큰 값 하나만 남고**(기획 4.2), 다른 버프는 더한다.
  오라처럼 범위 안에 있는 동안만 붙는 효과는 매 틱 2틱짜리로 다시 붙이고, 시간제(함성 6s)는 그 시간으로 붙인다. 칸이 모자라면 가장 먼저 끝나는 것을 바꾼다.
  `debuff` 가 있는 버프는 정의 `immunities` 에 같은 이름이 있으면 붙지 않는다(`slow` 면역 = 보스·중간 보스). 버프 붙이기 도우미는 WP1 공통 코드라 WP3(장판 둔화)·WP4(오라·함성)가 같이 쓴다.
  → "새 오라를 가진 적" 이 정의(버프 1개 + 오라 부품 매개변수)만으로 늘어난다.
- **등급과 접두사는 지금 자료에 없다**(2027-01-01 사용자 결정, 기획 9.3). `Data/affixes.json`, `rules.ranks`의 `elite`·`unique`·`pack`·`unique_names`, `elite_pack` 이벤트, `elite_chance`, `--affix`, 이름판을 걷어 냈다.
  아래의 등급(`EnemyRank`)과 접두사(`AffixDef`, `AffixSlots`, `Parts/AffixParts.cs`)를 읽는 코드와 위 JSON의 `affixes` 모양은 남아 있고, 시험만 쓴다. 등급 자료가 없으면 배율은 모두 1이다.
- `EnemyFactory.Create(def, rank, affixes, minutes, in SpawnContext)` 가 정의 + 등급 + 접두사를 합쳐 인스턴스를 만든다(데코레이터 방식: 정의는 그대로, 인스턴스가 합친 값을 가짐).
  접두사 부품은 정의 부품 뒤 슬롯에 붙는다. 분열체는 `rank` 를 물려받지 않는다(부품 매개변수 `inherit_rank: false` 기본). 생성 직후 `ISpawnHookPart` 들을 부른다.
- **접두사 코드에 남은 것**:
  - 등급 발광(정예 파랑 맥동·우두머리 금)이 접두사 `glow` 에 덮이지 않는다. 접두사 `glow` 는 등급이 없는 적에게만, `alpha` 는 몸 알파에 곱한다(유령).
    접두사 `light` 는 정의 `light` 가 없을 때 몸 빛(셰이더 점 빛)이다.
  - 새 접두사 키: `label`, `ranks`, `group`, `require_parts`, `alpha`, `light`, `chill`(→ `Enemy.HitFlags` 의 `DamageFlags.Chill`), `extra_shots`(→ `Enemy.ExtraShots`, `shoot_projectile` 이 1 + n 발을 12° 부채로).
  - 새 부품(EnemyBehavior): `spark_on_hurt`(번개 강화 — 새 계약 `IHurtHookPart`: 지난 틱 자기가 맞은 `HitLanded` 마다 다음 틱 EnemyThink 2b 가 부름, 슬롯 쿨로 간격, `EnemyShots.FireClear` 로 생성 금지 지킴),
    `life_steal`(흡혈 — `IHitModifierPart.OnHitLanded`), `teleport_ability`(순간이동 — 보스 `teleport` 동작을 클립 없는 독점 능력으로 감쌈, 거리 띠·쿨).
    `command_aura` 에 `include_self`(오라를 우두머리 자신도 받음).
  - 냉기 둔화: `DamageFlags.Chill` 이 붙은 주인공 피해가 **실제로 들어가면**(피격 무적으로 버린 요청은 아님) `Hero.ChillTime = rules.hero.chill.duration`, 그동안 이동 × `move_mul`(붐빔 둔화와 곱).
    근접은 `EnemyCtx.HitHero` 가, 적 탄은 생성 때 쏜 적의 `HitFlags` 를 `Projectile.HitFlags` 로 복사해 싣는다 — 쏜 적이 죽은 뒤(죽음 서리 고리)에도 둔화가 걸린다.
  - 버프 `armor`(저항의 오라)는 DamageResolve 가 맞는 순간 `Enemy.Armor` 에 더한다(접두사 `armor` 는 그대로 생성 때 한 번).

### 6.8 무기 `weapons`, 진화 무기

```json
{
  "weapons": [
    { "id": "magic_missile", "name": "매직 미사일", "icon": { "sprite": "icon_magic_missile" }, "cast_clip": "cast_lightning",
      "pattern": "homing", "targeting": { "type": "nearest", "radius": 450 }, "projectile": "pj_magic_missile",
      "max_level": 8,
      "base": { "turn_rate": 360, "lifetime": 3.0, "burst_interval": 0.08, "knockback": 20 },
      "levels": {
        "damage":   [10, 10, 14, 14, 14, 18, 18, 22],
        "cooldown": [1.2, 1.2, 1.2, 1.0, 1.0, 1.0, 0.85, 0.85],
        "count":    [1, 2, 2, 2, 3, 3, 3, 4],
        "pierce":   [1, 1, 1, 1, 1, 2, 2, 2],
        "speed":    [300, 300, 300, 330, 330, 330, 360, 360] } },

    { "id": "arcane_orbit", "name": "비전 구체", "icon": { "sprite": "icon_arcane_orbit" }, "cast_clip": "cast_magic",
      "pattern": "orbit", "targeting": { "type": "none" }, "projectile": "pj_arcane_orb", "max_level": 8,
      "base": { "rotation": 180, "hit_interval": 0.5, "knockback": 30 },
      "levels": {
        "damage":       [8, 8, 11, 11, 14, 14, 17, 20],
        "count":        [2, 3, 3, 3, 4, 4, 5, 5],
        "orbit_radius": [70, 70, 80, 80, 90, 90, 100, 100],
        "duration":     [3.0, 3.0, 3.5, 4.0, 4.0, 5.0, 5.0, null],
        "cooldown":     [4.0, 4.0, 4.0, 3.5, 3.5, 3.0, 3.0, null] } },

    { "id": "inferno", "name": "연옥불", "base_weapon": "fireball", "icon": { "sprite": "icon_inferno", "frame_border": "gold" },
      "override": { "explosion_effect": { "effect": "fx_fire_explosion", "tint": [255, 90, 40] } },
      "on_explode": [ { "type": "ground_pool", "effect": "fx_inferno_pool", "tick_damage": 10, "radius": 60, "duration": 2.0,
                        "duration_scaled": true } ] }
  ]
}
```

- 레벨 표는 **열 방식**(키마다 배열, 값은 `float?`). 검증: 배열 길이 = `max_level`, 키 = 패턴의 `LevelKeys` 뿐, 쿨다운은 늘지 않고 나머지는 줄지 않는다(13.5-2).
  `null` 은 패턴의 `NullableKeys` 에서만 허용: `duration` 의 null = 상시(단조성에서 가장 큰 값), `cooldown` 의 null = 발동 없음(같은 레벨 `duration` 이 null 일 때만, 단조성 검사에서 뺌)(5.3, 기획 5.5).
- 진화 무기: `base_weapon` 의 최고 레벨 값 위에 `override` 와 추가 효과를 얹는다. 레벨 표 없음.
  `override` 가 받는 것: 레벨 표 키(예: 비전 폭풍 `damage` 26·`cooldown` 0.3·`count` 1·`pierce` 3), `base` 키(회전 540°/s), `projectile`·이펙트 ID(`pj_arcane_storm`).
  추가 효과는 `on_hit` / `on_explode` / `on_crit` **목록**이고 원소는 `PartKind.WeaponEffect` 부품이다(E 단계 서리 화살 둔화·치명 튕김도 같은 자리).
- "먼저 만렙이 된 무기를 진화" 는 `WeaponSlot.MaxedAtTick` 으로 고른다(5.3).
- 아이콘은 `{ sprite, frame?, dir?, tint?, scale?, layers?, frame_border? }`. 무기 아이콘은 가져오기 도구가 원작 마법 아이콘 `ctrlpan\spelicon.cel` 의 칸을 줄이지 않고 옮긴 56×56 한 장(`d1/icons/<무기>.png`, `source: "grid"`, 기획 5.9 — v0.9.1, v0.9 까지는 투사체 프레임으로 구운 48×48)이고,
  화면이 자리 크기(레벨업 카드 48·HUD 무기 칸 32)에 맞춰 그린다. "화살 3장 겹침" 같은 겹침도 도구가 굽는다(1.4). `layers` 는 남겨 두되 MVP 에서 쓰지 않는다. 패시브 아이콘은 원작 exe PNG, 탐욕 아이콘(28px `GoldIcon` 을 48 칸에)은 `scale`.
- `cast_clip`(v0.3, 계약 변경): 서 있을 때 발동하면 재생할 주인공 시전 클립(`cast_fire`·`cast_lightning`·`cast_magic`, 기본 `cast_magic`, 기획 5.1·5.2 표의 시전 그림 열).
  v0.6: 근접 무기(`cleave`·`staff_sweep`, 직업 단계)는 `"cast_clip": "attack"`(기획의 `at` — 클립 이름은 `ClipKind` 그대로 쓰고 원작 글자는 가져오기 표만 안다, 12.1). 클립은 고른 직업의 그림 묶음에서 찾는다(5.3).
- **`classes`**(v0.6, 기획 5.2): 이 무기를 고를 수 있는 직업 ID 목록(`DefRef<HeroClassDef>`), 비면 모든 직업. 레벨업 후보(WP3)·`--weapons`(9절)가 `World.HeroClass` 로 거른다.
  직업 전용 시작 무기만 쓴다(`"classes": ["warrior"]`). 무기 목록 자체는 직업 공통이다(기획 4.5).
- **`requires`**(v0.6, 6.17): 헬파이어 마법 그림(`ms_*`·`ex_*`)을 쓰는 무기의 묶음. 레벨업 후보는 `requires ⊆ (스테이지 requires ∪ 직업 requires)` 인 무기만 낸다 — 그래서 후보가 PC 의 묶음 유무로 바뀌지 않는다(결정성, 6.17). MVP 무기는 모두 비어 있다.
- `melee_arc`(E, 직업 단계 — 기획 13.2): 바라보는 방향 부채꼴(`arc`)·둘레 원(`arc` 360) 근접 피해. 레벨 표 키 `damage`·`cooldown`·`arc`·`reach`, `projectile_count` 는 휘두르는 횟수(0.15s 간격)에.
  새 발사 패턴 하나(WP3 등록)와 무기 정의 둘이다. 맞음 판정은 `ISpatialQuery.Query(주인공, 몸 반경 + reach + 적 반경)` 후 각도로 거른다. 레벨 표는 직업 단계에 정한다.
- 무기 발사 소리는 무기 정의에 두지 않는다 — 소리 연결 표 `weapons.<id>.fire`(6.15).

### 6.9 패시브·진화·획득물·드롭

```json
{
  "passives": [
    { "id": "vitality", "name": "활력", "icon": { "sprite": "IncHealth" }, "max_level": 5,
      "per_level": { "max_hp": 20 }, "on_acquire": { "heal": 20 } },
    { "id": "field_runner", "name": "질주", "icon": { "sprite": "FieldRunner" }, "max_level": 5,
      "per_level": { "move_pct": 0.08, "pickup_pct": 0.20 } }
  ],
  "evolutions": [ { "weapon": "fireball", "passive": "arcane_power", "result": "inferno" } ],
  "pickups": [
    { "id": "gem_blue", "kind": "xp", "draw": { "procedural": "gem", "size": [10, 14], "color": [90, 150, 255] }, "value_range": [1, 4], "magnet": true },
    { "id": "healing_potion", "kind": "heal", "amount": 30, "draw": { "sprite": "HealingPotion", "scale": 0.5 }, "magnet": false, "skip_when_full": true }
  ],
  "drop_tables": [
    { "id": "dt_common", "entries": [
        { "pickup": "gold", "chance": 0.03, "value": [1, 5] },
        { "pickup": "healing_potion", "chance": 0.003 },
        { "pickup": "mana_surge", "chance": 0.002 },
        { "pickup": "magnet_rune", "chance": 0.001 } ] },
    { "id": "dt_miniboss", "entries": [
        { "pickup": "elite_chest", "chance": 1.0, "value": [3, 3] },
        { "pickup": "gold", "chance": 1.0, "value": [50, 50] },
        { "pickup": "magnet_rune", "chance": 1.0 } ] }
  ]
}
```

- `elite_chest` 항목의 `value` 는 **강화 횟수**다(중간 보스 1, 강한 적 1, 액트 보스 3 — 기획 9.2·9.4·11.1).
- `sure_after`(강한 적의 표 `dt_strong`): 이만큼 잇달아 안 나왔으면 다음에는 반드시 나온다. `DeathRewardsSystem.Promised`가 판 씨앗과 그 판에서 몇 번째 강한 적인지(`RunStats.EliteKills`)만으로 정하므로 저장 모양이 바뀌지 않는다.
- (v0.7) **문 보상 물체**: 획득물 `kind: "reward"` — 방 안에 놓이는 마법서 받침·상자·성소·물약(그림 `objects\`·`items\`, 단계 1 은 대체 그림 — 기획 11.4·열린 질문 32). 끌어당김에 안 날아오고 몸에 닿아야 먹히며 수명·상한 정리에서 빠진다(WP3).
  무엇을 주는지는 획득물이 아니라 그것을 가리키는 `RewardDef`(6.18)가 정하고, 놓을 때 `Pickup.Reward` 에 실린다. 정리 끝에 남은 정예 상자와 보상 물체는 `Pickup.GatesExit` 가 참 — 다 집어야 출구 문이 열린다(3.6).
- (v0.7) **축복 패시브**(기획 6절): `"blessing": true` 인 패시브(`bless_divine` 등 여섯). 패시브 칸을 쓰지 않고(`Hero.Blessings` 8칸), 레벨업·채움·마법서·상자 후보에 안 나오고 성소 창에만, 레벨 있음, 진화의 짝이 아님, `trait` 와 함께 참이면 오류(13.5-23).
  능력치는 패시브와 같은 길(4.1)로 더한다(WP3). HUD 패시브 칸에 그리지 않고 일시정지 빌드 목록에 "축복" 으로(WP6).
  **v0.8**(기획 v0.8.1 6절·11.4): 성소가 축복 창을 주지 않게 바뀌어 축복 패시브는 **E**(MVP 데이터에 없음). 형(`PassiveDef.Blessing`·`Hero.Blessings`·`HeroCarry.Blessings`)과 `--passives` 로 주는 길·검사는 남긴다 — E 에서 바로 쓰고, 지금도 시험이 있다.
  축복을 주던 보상 종류 `RewardKind.BlessingCards` 는 없앴다(6.18 — 데이터·길이 없는 계약은 남기지 않는다).
- 능력치 키는 `StatKey` 열거형(기획 4.1 표 그대로, JSON 이름 = 키). 패시브 `per_level` 의 키가 열거형에 없으면 오류(13.5-9).
- 경험치 보석은 드롭 표가 아니라 규칙이다(죽으면 항상 1개, 값 = 적 경험치). 보석 색은 값 범위로 `pickups` 에서 고른다.
- (v0.9.2, 기획 v0.9.3 11.1·열린 질문 55) **보석 그림**: `gem_blue` 는 위 예 그대로(코드 마름모 + 가산 빛). `gem_green`·`gem_red` 는 `draw` 를 마름모 그대로 두고(가져오기 확인 전·실패 때의 대체) **`floor`**(`PickupDef.Floor` — `IconDef`)에 원작 마법의 돌을 단다:
  `"floor": { "sprite": "item_rock", "frame": <마지막 프레임 — WP0 이 원본으로 확인한 수>, "tint": [110, 230, 120] }`(큰 영혼석은 `[255, 80, 80]`). 계약 형은 바꾸지 않는다.
  그리기(WP5): `Floor.Frame` 이 있으면 **그 프레임 하나만** 그린다(떨어짐 애니 없음 — 바닥 아이템의 "전부 돌리고 마지막에서 멈춤" 과 다른 점), 원본 크기, `tint` 는 색 곱하기. 빛은 `Kind == Xp` 인 획득물에 `draw.color` 로 — `floor` 가 있으면 마름모 빛의 0.6배(첫 값, 미리보기로 맞춤).
  그림이 없으면(`ContentAvailability`·가져오기에서 빠짐) `draw` 로 되돌아간다. 원작 돌이 회색이 아니라 곱하기 색이 탁하면 그림 정의에 회색조 변종을 두는 것은 WP0·WP5 가 미리보기로 정한다(계약 아님).

### 6.10 레벨업 선택지·규칙 — `rules/hero.json`, `rules/enemies.json`, `rules/sight.json`

레벨업 카드는 따로 정의하지 않는다. 무기·패시브 정의에서 **만든다**. 규칙과 채움 카드만 `rules` 에 둔다. `rules` 는 두 파일에서 하위 키 단위로 합친다(6.1).

```json
// rules/hero.json (WP3)
{
  "rules": {
    "hero": { "class": "sorcerer", "invuln_after_hit": 0.25,                        // v0.6: 그림·반경·시작 무기는 직업 정의로(6.16)
              "stats": { "max_hp": 100, "move_speed": 95, "armor": 0, "regen": 0, "pickup_radius": 80 },   // 모든 직업의 기본값(기획 4.1 = 마법사 값, v0.9 — 60 에서)
              "crowd_slow": { "touching": 3, "mul": 0.6 },
              "belt": { "slots": 2, "threshold": 0.3, "cooldown": 1.0 } },                  // v0.8 허리띠(기획 v0.8.1 11.4): 체력 < 최대 × threshold 인 순간 하나를 저절로(전부 회복), cooldown 초에 한 번
    "xp_curve": [ { "from": 1, "to": 1, "base": 5, "per": 0 },
                  { "from": 2, "to": 19, "base": 5, "per": 10, "origin": 1 },
                  { "from": 20, "to": 39, "base": 185, "per": 30, "origin": 19 },       // v0.8: 기획 v0.8.1 4.3(13 → 30)
                  { "from": 40, "to": null, "base": 785, "per": 40, "origin": 39 } ],   // v0.8: 445 + 16 → 785 + 40
    "level_up": { "cards": 3, "weights": { "owned_weapon": 100, "owned_passive": 100, "new_weapon": 70, "new_passive": 70 },
                  "weapon_slots": 4, "passive_slots": 4, "rerolls": 3, "skip_heal": 10, "input_lock": 0.4,   // 칸 수 = 시작 값(v0.8: 계단마다 rules.rooms.stairs 만큼 +, 상한 6)
                  "guarantee_new_weapon_at": [2, 3],
                  "fillers": [ { "id": "filler_potion", "name": "체력 물약", "heal": 30, "icon": { "sprite": "HealingPotionIcon" } },
                               { "id": "filler_temper", "name": "단련", "heal": 5, "stats": { "max_hp": 5 }, "icon": { "sprite": "…" } } ],   // v0.8: 금화 주머니 → 단련(쌓임, 짐 Mods)
                  "temper": "filler_temper",                                                // v0.8: 0장 보상·보물 상자에 올릴 무기 없음·정예 상자 빈 강화가 쓰는 채움 카드(fillers 안 ID)
                  "stat_labels": {
                    "damage": { "label": "피해" }, "cooldown": { "label": "쿨", "unit": "s" }, "count": { "label": "발 수" }, "radius": { "label": "반경" },
                    "max_hp": { "label": "최대 체력" }, "damage_pct": { "label": "피해", "format": "pct" }, "move_pct": { "label": "이동", "format": "pct" } } },
    "level_up_push": { "radius": 150, "distance": 80 }
  }
}
```

```json
// rules/enemies.json (WP4)
{
  "rules": {
    "ranks": { "boss_light": { "color": [150, 200, 255], "radius": 160, "intensity": 0.85, "height": 50 },
               "max_scale": 1.6 },
    "enemies": { "telegraph_required": { "min_damage": 10, "min_time": 0.4, "melee_reach_over_contact": 50,
                                         "heavy_melee_damage": 25, "heavy_melee_windup": 0.35 } },
    "caps": { "enemies": 300, "enemies_absolute": 360, "hero_projectiles": 400, "enemy_projectiles": 200, "gems": 300 },
    "spawn": { "band": [40, 200], "tries": 12, "edge_margin": 4, "group": [1, 3], "group_radius": 40, "accumulator_hold": 3,
               "path_detour": 1.5,                                                     // v0.6: 자리 고르기 길 거리 ≤ 직선 × 이 값(4.10, 기획 10.1)
               "room_pressure": { "after": 8, "every_nth": 3, "min_distance": 150 } } // v0.6.3: 방 체류 압박(6.12, 기획 10.1 첫 값 — 열린 질문 30). 없으면 끔, 있으면 셋 다 필수
  }
}
```

- **`rules.hero`**(v0.6, 계약 변경 WP1d): `class` = 고른 직업이 없을 때 쓰는 직업(MVP·`--hero` 없음·저장 없음 → `sorcerer`, 기본 직업이어야 함 — 13.5-20), `stats` = 모든 직업의 기본 능력치(기획 4.1 표),
  `invuln_after_hit`·`crowd_slow` = 모든 직업 공통. v0.5 의 `sprites`·`radius`·`start_weapons` 는 직업 정의로 옮겼다(6.16). 능력치 = `rules.hero.stats` 를 직업 `stats` 가 키별로 **덮어쓰고**, 그 위에 직업 특성·패시브를 **더한다**(기획 4.1 규칙).
  v0.8: 그 위에 짐의 `Mods`(판 끝까지 — `단련`·성소 대가)를 더한다. 새 능력치 키 `max_hp_pct`(`StatKey.MaxHpPct` — 피의 서약 −10%, 최대 체력 = (기본 + 더하기) × (1 + 합), 지금 체력도 같은 비율로).
- **v0.8 계약**(WP1f, 기획 v0.8.1 4.4·11.4): `HeroRulesDef.Belt`(`BeltRulesDef` — `slots`·`threshold`·`cooldown`, 셋 다 `required`, 없으면 허리띠 없음), `LevelUpRulesDef.Temper`(채움 카드 ID — `fillers` 안에 있어야 함, 13.5-1),
  `FillerCardDef.Stats`(`StatKey` → 더함, 짐 `Mods` 에 쌓임). `filler_gold`(금화 주머니)는 데이터에서 빠진다 — MVP 에 금화를 쓸 곳이 없다(기획 v0.8.1 26). 무기·패시브 칸의 그릇은 `WeaponSlots`·`PassiveSlots.SlotCount` 4 → **6**(열린 칸은 `Hero.WeaponSlotsOpen`·`PassiveSlotsOpen`, 짐이 넘김).
  `ChestItemKind.Gold` → **`Temper`**(정예 상자의 빈 강화 = `단련`, 기획 v0.8.1 11.1).
- 카드 문구 `피해 14 → 18` 은 레벨 표 두 행을 비교해 `stat_labels` 로 만든다 → 새 무기도 문구가 저절로 생긴다.
  패시브 카드(`최대 체력 +20`, `피해 +10%`)도 같은 표에서 `StatKey` 라벨과 `format`(`abs` 기본 / `pct`)으로 만든다. 표에 없는 키를 쓰는 무기·패시브는 검증 경고.
- `level_up_push`: 선택 창이 닫힌 다음 스테이지 틱에 주인공 반경 150 안 적을 80px 밀어낸다(피해 0, 기획 12.6).
- `ranks.max_scale`: 생성 때 최종 크기(정의 크기 × 등급 배율) 상한(기획 8.1, 6.5). `enemies.telegraph_required`: 예고가 꼭 필요한 "큰 피해" 기준(기획 12.6, 판정은 6.5, 검사는 6.14 의 13.5-13).

```json
// rules/sight.json (v0.5 — 첫 판 WP0a, 그 뒤 키별 소유는 아래. 기획 10.7·23절 "정한 수치")
{
  "rules": {
    "sight": { "edge": 40, "memory_ratio": 0.5, "fade": 0.15, "refresh_ticks": 6,
               "view_inset": 16, "touch_margin": 16, "ranged_margin": 20 }
  }
}
```

- 시야 반경은 여기 두지 않는다 — 스테이지 조명의 `hero_light.radius` 가 곧 시야 반경이다(기획 10.7, 6.12). 값이 한 곳이라 "밝은 곳 = 보이는 곳" 이 어긋날 수 없다.
- 안개 값은 **모든 스테이지 공통**으로 한 번만 둔다(기획 13.1 "모든 스테이지 같은 값이면 공통 규칙에 한 번"). 스테이지마다 달라야 할 이유가 생기면 그때 스테이지 `lighting.fog` 덮어쓰기를 더한다.
- `edge`: 경계 흐림 폭 px(그리기의 알파·땅 밝기 띠, "또렷이 보임" 의 R − edge). `memory_ratio`: 가 본 곳 밝기 = 빛 없는 바닥 밝기(`ambient × (1 − darkness)`) × 이 값.
  `fade`: 칸 보임이 바뀔 때 그림이 바뀌는 시간(s, 그림만 — 규칙은 바로 바뀐 값). `refresh_ticks`: 가 본 칸 표시 주기(4.11). `view_inset`: "또렷이 보임" 의 화면 사각형 안쪽 여백 px.
  `touch_margin`: 주인공에 닿은 적을 시야와 상관없이 그리는 거리의 최솟값(몸 반경 합 + 이 값 — 적마다 `TouchReach` 로 늘 수 있음, 4.11·7.10). `ranged_margin`: 13.5-15 의 여유(빛 반경 ≥ 원거리 최대 + `edge` + 이 값 = + 60).
- 기본값을 코드에 두지 않는다(`RulesDef.Sight` 는 `SightRulesDef?`, 그 안의 일곱 필드는 `required`) — 스테이지가 있는 데이터에 `rules.sight` 가 없으면 로딩 오류(WP7). 값은 이 파일 한 곳이다(기획 열린 질문 20 으로 고를 때도 여기만 고친다).
  시험 월드는 `TestDefs.Sight`(같은 값)를 쓴다(WP1c). 쓰는 곳: `refresh_ticks`·`edge`·`view_inset`·`fade`(바뀜 값 잇기) = `VisibilityField`(시뮬레이션), `edge`·`fade`·`touch_margin` = `FogMath`(그리기·HUD·계측),
  `touch_margin` = `TouchReach`(WP4, 생성 때), `memory_ratio` = `FogRenderer`(7.10), `edge`·`ranged_margin` = 검사 13.5-15.
- **키별 소유**(v0.5.1): 한 파일 안에 시뮬레이션 값과 그림 값이 섞여 있다.
  - **시뮬레이션 값** `edge`·`view_inset`·`refresh_ticks`·`ranged_margin` — 쏘기·돌진 거리(R − `edge`), 화면 위아래 한계, 가 본 칸(해시), 13.5-15 가 읽는다.
    바꾸면 같은 씨앗의 해시와 궁수 쏘기 거리가 바뀌고 13.5-15 가 WP4 쪽에서 실패할 수 있으므로 **메인 세션이 WP4 와 합의해 바꾼다**(11.3). 바꾼 뒤 WP4 `Scenario`·13.5-15 를 다시 돌린다.
  - **그림 값** `memory_ratio`·`fade`·`touch_margin` — WP5 가 미리보기 캡처로 고른다(기획 열린 질문 20). `fade` 는 바뀜 값 잇기로 시뮬레이션에도 들어가지만 `InSight`·질의를 바꾸지 않아 해시에 영향이 없다.
    `touch_margin` 은 그리기·계측만 바꾼다.
  - 기획이 흐림 띠와 또렷이 보임 경계를 같은 40 으로 묶었으므로 키를 둘로 나누지는 않는다. 파일 자체는 WP5 가 쓰고, 시뮬레이션 값 줄만 위 합의를 거친다. `rules` 하위 키 `sight` 는 이 파일에만 있다(6.1, 11.3).

```json
// rules/rooms.json (v0.7 — WP4. 기획 2.5·10.8·11.4·15절 첫 값)
{
  "rules": {
    "rooms": { "grace": 3, "cleanup_limit": 25, "elite_spawn_cap": "02:30", "transition": 0.5, "transition_floor": 1.0,
               "gates": { "entry": ["gate_sw", "gate_se"], "boss_entry": "gate_sw", "exits": ["gate_nw", "gate_ne"], "single_exit": "gate_ne" },
               "exits": { "three_chance": 0.4 },
               "area_scale": { "reference": "cathedral_arena", "min": 0.6, "max": 1.0 },
               "reward_spot": { "distance": 100, "spacing": 40, "clearance": 30 }, "fallback_reward": "reward_chest",
               "stairs": { "weapon_slots": 1, "passive_slots": 1 },
               "autoplay_door_skip": 20 }
  }
}
```

- (v0.7, 계약 `RulesDef.Rooms` = `RoomRulesDef?`, 필드는 모두 `required` — `rules.sight` 처럼 기본값을 코드에 두지 않는다) 스테이지가 있는 데이터에 없으면 로딩 오류(WP7). 쓰는 곳: `grace`·`cleanup_limit`·`elite_spawn_cap` = `RoomFlow`·감독,
  `gates`·`exits` = `RunPlanner`, `area_scale`·`stairs` = `RunSession`, `reward_spot`·`fallback_reward` = `RoomFlow`, `transition`·`transition_floor` = `PlayScene`(앱 틱), `autoplay_door_skip` = `AutoplayPolicy`(보상 단계 `REWARD_STALL` 도 같은 초).
- **v0.8**(기획 v0.8.1 2.5·11.4 — WP1f 계약 변경): `cleanup_limit` 45 → 25. **없앤 키** `remaining_marker`(남은 적 점은 정리 시작부터 모두 — 키가 남으면 모르는 속성 오류), `reward_anchor`·`chest_ring`(보상 자리 = 주인공 앞, 3.6 "보상 자리").
  **새 키** `reward_spot`(`RewardSpotDef` — `distance` 100·`spacing` 40·`clearance` 30, px), `stairs`(`StairsRulesDef` — 계단에서 여는 칸 수, 3.6 "계단 보상"), `transition_floor`(층이 바뀌는 문의 넘김 어둠, 1.0s — 기획 v0.8.1 2.5 "층").
  13.5-23 ④ 의 "`reward_anchor` 가 `center`" 는 없어졌다(`center` 는 맵 쪽 ③ 이 그대로 요구). 시작 칸 수 + `stairs` × (사슬의 액트 수 − 1) ≤ 6(`WeaponSlots.SlotCount`) 을 13.5-23 ④ 에 더한다.
- 시뮬레이션 값(`transition`·`transition_floor` 를 뺀 나머지)을 바꾸면 같은 씨앗의 판이 바뀐다 — WP4 가 바꾸고 `Scenario`·13.5-23 을 다시 돌린다.
- 맵 검사 상수 둘(작은 방 N ≤ 36, 문 진입점 150px)은 여기 두지 않고 Core `Map/RoomMapRules` 상수다 — 맵 검사(`ArenaLayout.ValidateRooms`)는 `MapDataReader` 안에서 돌아 `rules` 를 모르고, 가져오기 도구도 같은 검사를 돈다(6.2). `[해석]`

### 6.11 타일셋 `tilesets`, 맵 `maps` (v0.3: 원작 타일 아레나, 기획 10.1)

v0.2 의 `maps`(배경 그림 `Dungeon1` + 손 좌표 충돌)와 `obstacle_kinds`·스테이지 `obstacles`(코드로 굽는 장애물)는 없앴다(기획 10.2 "MVP 에서 쓰지 않는다").
안쪽 장애물은 맵의 타일 배치에 들어간다. 코드 장애물이 다시 필요해지면 그때 종류를 되살린다(정의 틀을 남겨 두지 않는다 — 쓰지 않는 계약은 검사도 시험도 없이 낡는다).

```json
// Data/tilesets/l1.json (WP0 — 번호와 성질을 원본으로 확인하는 묶음)
{
  "tilesets": [
    { "id": "l1", "column_height": 160, "floor": [13, 162, 163],
      "borders": { "arch_hall": { "corner_n": 4, "edge_ne": 2, "corner_e": 23, "edge_se": 18,
                                  "corner_s": 20, "edge_sw": 19, "corner_w": 24, "edge_nw": 1 } },
      "gates":   { "arch_hall": { "nw": { "open": 13, "end_b": 6 } } },                  // 문 틈·벽 끝 조각(v0.6.4: 13.16 — 끝 조각은 틈 뒤 end_b 에만, nw 6·ne 7·se 23·sw 24. end_a 는 둘레 조각 그대로)
      "pieces":  { "pillar": 15,                     // v0.6: 안쪽 방·짧은 벽 조각(기획 10.3). 이름 → 번호는 이 층의 번호다(L5·L6 은 자기 파일)
                   "wall_v": 1, "wall_h": 2, "wall_corner": 4, "wall_end_v": 6, "wall_end_h": 7, "grate_h": 36,
                   "blood_wall_v": 166, "blood_wall_corner": 168, "blood_wall_h": 169, "blood_floor": 172, "door_closed": 26,   // 피 방 번호(v0.6.4: 13.16 — 원본 SOL 에서 167 은 세로 7070, 모서리는 168)
                   "wall_post": 3 },                 // v0.6.4: 닫힌 문은 26(98 은 피 튄 아치 벽 — 13.16), 작은 모서리 기둥 3(┘ 자리, 아래 "벽 맞물림")
      "marks":   { "pillar": [15], "grate": [36], "closed_door": [26] },   // v0.6: 검증용 표시(13.5-19). 번호는 이름 붙인 것만(25·11·12 는 이름을 붙일 때 같이 표시). 키는 TileMark 의 JSON 이름
      "mirror":  { "pairs": [ ["wall_v", "wall_h"], ["wall_end_v", "wall_end_h"], ["blood_wall_v", "blood_wall_h"],   // v0.8 거울판 짝 표(6.11 "거울판", 기획 v0.8.1 10.8)
                              ["grate_h", "grate_v"], ["door_closed", "door_closed_v"] ],    //   grate_v·door_closed_v 의 번호(35·25 후보)·성질은 WP0 이 원본으로 확인해 pieces 에 더함
                   "self":  [ "pillar", "wall_corner", "wall_post", "blood_floor", "blood_wall_corner" ] },   // 뒤집어도 같은 조각
      "accents": { "13": { "chance": 0.15, "with": [69, 70, 133, 134, 135, 136, 137] },   // 2026-11-13 변형 표: 다 깐 뒤 문 칸이 아닌 칸을 같은 성질 장식판으로(아래 "변형")
                   "1":  { "chance": 0.30, "with": [107, 111, 113, 122, 124] }, … },
      "props": {                                     // 메가타일 → 하위 칸 4개 (위-왼, 위-오른, 아래-왼, 아래-오른). 출처: 원본 확인(probe tiles)
        "13": "....", "162": "....", "163": "....",
        "15": "x...",                                // 기둥: 막힌 칸은 위-왼 하나(TIL p24, SOL 13 = 걷기·투사체, 시야 통과). 나머지 셋은 걸을 수 있는 칸의 위 조각
        "1": "X.X.", "2": "XX..",                    // 뒷벽: 칸의 반만 벽. 시야 비트는 WP0a 가 원본으로 확인(v0.6.4: 이 값 그대로)
        "36": "Xw..",                                // v0.6 창살: 기둥 칸만 셋 다, 나머지 한 칸은 걷기만(SOL 1 — 시야·투사체 통과). v0.6.4: 원본은 `ww..`, 기둥 칸 `X` 는 `sol_known_diffs` 보정(13.16)
        "18": "XXXX", "19": "XXXX", "20": "XXXX", "24": "XXXX"   // 앞둘레 턱: SOL 15 = 걷기·시야·투사체 모두 막힘(4.2)
      },
      "sol_known_diffs": [                           // 출처: DevilutionX 참고(원본 SOL 오류 보정 칸, 부록 A.4). 번호와 이유만
        { "tile": 36, "sub": 0, "sol": "w", "use": "X", "why": "창살 기둥 칸 시야·투사체 막힘 보정(원본 SOL 오류, 원작 수정판이 고침)" } ] }   // v0.6.4: 실제 값(13.16)
  ]
}
```

(`props` 의 13·15·1·2·18·19·20·24 는 v0.3 리뷰가 diabdat 를 직접 읽어 확인한 값이다(v0.5: 15 의 시야 통과·18~24 의 시야 막힘도 같은 확인 — SOL 13·15). 1·2 의 시야 비트, 모서리(4·23 등)·문 조각의 성질과
`sol_known_diffs` 의 칸은 WP0a 가 `probe tiles` 로 확인해 적는다 — 위 `sol_known_diffs` 원소는 WP0a 가 확인해 `Data/tilesets/l1.json` 에 적은 실제 값이다(v0.6.4 — 예였던 아치 `{ tile 4, sub 1, ".", "M" }` 는 L1 실제 데이터에 없다, 13.16). DevilutionX 의 보정 목록은 하위 타일(조각) 번호라, 쓰는 메가타일의 (번호, 하위 칸)으로 바꿔 그 칸만 적는다.)

**성질 글자** (v0.5: 시야 막힘을 더해 8글자. 원본 SOL 의 `sol & 7` 과 1:1)

| 글자 | 걷기 막힘 (bit0) | 시야 막힘 (bit1) | 투사체 막힘 (bit2) | `sol & 7` | 쓰는 곳 |
|---|---|---|---|---|---|
| `.` | | | | 0 | 바닥 |
| `w` | 막힘 | | | 1 | v0.6: L1 창살(35·36 계열의 기둥 아닌 칸, 기획 10.1), L2 교수대·말뚝(단계 3), 합성 시험 |
| `L` | | 막힘 | | 2 | (MVP 맵에 없음, 합성 시험) |
| `W` | 막힘 | 막힘 | | 3 | (MVP 맵에 없음) |
| `m` | | | 막힘 | 4 | (MVP 맵에 없음, 합성 시험) |
| `x` | 막힘 | | 막힘 | 5 | L1 기둥(SOL 13) |
| `M` | | 막힘 | 막힘 | 6 | L1 아치 보정 칸(`use`) (MVP L1 실제 데이터에 없음) |
| `X` | 막힘 | 막힘 | 막힘 | 7 | 둘레 벽·앞 턱(SOL 15·159·175·191) |

- 규칙 하나로 읽는다: **대문자 = 시야 막힘**, 소문자 = 시야 통과, 글자(w·m·x) = 걷기·투사체 조합(`L` 은 시야만, `.` 은 아무것도 아님).
- 글자 하나에 세 비트를 다 담은 이유: 표 한 칸 = 원본 SOL 한 칸이라 대조가 `sol & 7` 하나로 끝나고(1.4), 시야만 적는 두 번째 표를 두면 두 표의 키·길이가 어긋날 수 있다.
  대소문자로 시야를 가른 것은 v0.4 의 `X`(걷기·투사체)가 둘레 벽에서 원본대로 시야도 막아 그대로 맞기 때문이다 — 바뀌는 글자는 기둥 `X` → `x` 와 v0.4 의 `W`·`M`(걷기만·투사체만) → `w`·`m` 뿐이다(WP1c).
- **주의**(v0.5.1): `W`·`M` 은 글자는 그대로인데 뜻이 바뀐다(걷기만 → 걷기 + 시야, 투사체만 → 시야 + 투사체). 고치지 않고 남은 옛 글자는 해석 오류 없이 **조용히 시야를 막는다**.
  그래서 WP1c 는 저장소의 `W`·`M` 성질 글자를 모두 찾아 뜻을 확인하고, 기존 시험을 글자가 아니라 `CellFlags` 값으로 확인하게 바꾼다(11.1 WP1c #8·#9).
  시제품·도구 출력도 v0.4 의 4글자를 옮겨 적지 않는다 — `sol` 값(또는 `sol & 7`)을 받아 위 표로 바꿔 적는다(WP0a).
- `ArenaGrid` 는 칸마다 `CellFlags`(`BlocksWalk`·`BlocksProjectiles`·`BlocksSight`·`Boundary`·`Outside`)를 가진다. 격자 밖은 걷기·투사체 막힘이고 시야는 막지 않는다(4.11).
  `ArenaGrid.Prop(tx, ty)` 는 위 글자(격자 밖 `#`)를 돌려준다(미리보기·로그).

```json
// 안쪽 방이 있는 맵의 예. 2026-12-25 까지의 cathedral_arena 이고 지금은 합성 시험 맵 ④ TestDefs.RoomMapExample 로 남아 있다. 아래 주석의 "실제" 는 그때의 파일이다.
// 지금의 Data/maps/cathedral_arena.json 은 안쪽 방과 짧은 벽이 없는 열린 방이다(아래 "열린 보스 방", 기획 10.3).
{
  "maps": [
    { "id": "cathedral_arena", "tileset": "l1", "palette": "l1_1", "size": 20,
      "layout": {
        "border": "arch_hall",
        "gates": [ { "id": "gate_nw", "side": "nw" }, { "id": "gate_ne", "side": "ne" },
                   { "id": "gate_se", "side": "se" }, { "id": "gate_sw", "side": "sw" } ],
        "place": [                                   // v0.6: 넓은 방 + 안쪽 방(기획 10.3). 자리는 첫 값, 이름·번호는 WP0a 가 견본으로 맞춘다
                                                     // v0.6.1: 기획 v0.7.1 10.3 배치. 위 줄·왼쪽 열을 같이 막아야 하는 자리는 모서리 조각(아래 "벽 맞물림")
                                                     //   설계 담당이 하위 칸으로 풀어 13.5-19 ①②·막힘 줄어듦·open_center·80px(근사)를 확인했다(13.13)
                                                     // v0.6.4: 실제 maps/cathedral_arena.json 은 벽 끝·피 방 바깥 벽의 그림 번호만 이 예와 다르다(13.16 — 하위 칸 성질은 피 방 [5,5] 하나 빼고 같음).
                                                     //   이 예는 합성 ④ TestDefs.RoomMapExample 와 같게 두고, 다른 자리는 줄마다 "v0.6.4" 로 적었다. 실제 파일을 이 예로 되돌리지 않는다
          { "id": "s1_room_blood", "origin": [0, 0], "over_border": true,      // 피 방 6×6: 바깥 두 벽은 둘레 자리에 겹침(갇힌 띠 없음, 기획 10.1)
            "decor_why": "닫힌 문은 아래 벽 장식(기획 10.3)",   // v0.6.4: 닫힌 문은 26(98 은 문이 아님, 13.16)
            "grid": [ "blood_wall_corner blood_wall_h blood_wall_h blood_wall_h blood_wall_h blood_wall_corner",   // [5,0](T): 둘레 위 줄 + 오른쪽 벽 왼쪽 열 = 모서리(v0.6.4: 실제는 wall_corner — 피 묻은 벽은 방 밖에 피 바닥이 번짐)
                      "blood_wall_v      blood_floor  blood_floor  blood_floor  blood_floor  wall_v",
                      "blood_wall_v      blood_floor  blood_floor  blood_floor  blood_floor  wall_end_v",   // v0.6.4: 실제 [5,2] 는 wall_v(벽 끝 조각은 위 끝이 마감 — 아래 끝이 빈 자리에서는 안 보임)
                      "blood_wall_v      blood_floor  blood_floor  blood_floor  blood_floor  .",
                      "blood_wall_v      blood_floor  blood_floor  blood_floor  blood_floor  .",
                      "blood_wall_corner blood_wall_h door_closed  blood_wall_h blood_wall_h blood_wall_h" ] },   // [0,5](├): 둘레 왼쪽 열 + 아래 벽 위 줄 = 모서리(v0.6.4: 실제 아래 줄은 wall_corner·wall_h, door_closed 그대로, [5,5](┘) 는 wall_post — 하위 (11,10) 이 바닥)
          { "id": "s1_room_grate", "origin": [13, 0], "over_border": true,     // 창살 방: 위는 둘레, 오른쪽은 앞 턱. 짧은 줄의 나머지는 건드리지 않음
            "grid": [ "wall_corner",                                           // [13,0](T): 둘레 위 줄 + 왼쪽 벽 = 모서리
                      "wall_v",
                      "wall_end_v",                                            // 문 틈 [13,3..4](하위 4칸). v0.6.4: 실제는 [13,2] wall_v·틈 아래 [13,5] wall_end_v(조사 함정 7 의 "틈 앞 끝만" 은 버림)
                      ".",
                      ".",
                      "wall_v",
                      "wall_h wall_h grate_h grate_h wall_h wall_h" ] },       // [13,6](ㄴ): 위에서 온 왼쪽 벽이 가로로 꺾임 = 가로 조각. 창살은 두 칸 잇기(기획 10.1 "창은 2메가 이상")
          { "id": "s1_wall_west", "piece": "wall_end_h", "at": [[3, 13]] },    // ㄱ 벽: 기획 v0.7.1 에서 둘레와 떼어 출입구 둘(둘레 쪽 하위 5칸 틈 + [6,17..18])
          { "piece": "wall_h", "line": [[4, 13], [5, 13]] },
          { "piece": "wall_v", "line": [[6, 13], [6, 15]] }, { "piece": "wall_end_v", "at": [[6, 16]] },     // 가로 끝 다음 칸의 세로 조각은 그대로 이어진다(ㄱ). v0.6.4: 실제 [6,16] 은 wall_v
          { "id": "s1_wall_south", "piece": "wall_corner", "at": [[13, 13]] },                              // Γ: v0.6 의 [12,12] 에서 한 칸 밈 — open_center 밖
          { "piece": "wall_h", "line": [[14, 13], [15, 13]] }, { "piece": "wall_end_h", "at": [[16, 13]] },   // v0.6.4: 실제 [16,13]·[13,16] 은 wall_h·wall_v(아래·오른쪽 끝)
          { "piece": "wall_v", "line": [[13, 14], [13, 15]] }, { "piece": "wall_end_v", "at": [[13, 16]] },
          { "piece": "pillar", "at": [[15, 16], [17, 15], [17, 17], [7, 9], [12, 9]] } ] },               // Γ 안 기둥 셋은 벽·서로·앞 턱과 하위 3칸 이상(13.5-4 80px)
      "open_center": [6, 6, 13, 13],                 // v0.6: 메가 [6..12,6..12](RectI 끝 미포함, 기획 "7×7"). 안에는 기둥 2개까지(13.5-19)
      "entries": [ { "id": "gate_nw", "outside": [-4, 19.5], "inside": [4, 19.5] },
                   { "id": "gate_ne", "outside": [19.5, -4], "inside": [19.5, 4] },
                   { "id": "gate_se", "outside": [43, 19.5], "inside": [34, 19.5] },
                   { "id": "gate_sw", "outside": [19.5, 43], "inside": [19.5, 34] } ],
      "hero_start": { "tile": [19.5, 19.5], "facing": "south" },
      "anchors": { "center": [19.5, 19.5], "room_blood": [5, 5], "room_grate": [32, 7],      // v0.6: 방 기준점 = 방 바닥 가운데(하위 타일)
                   "room_west": [6, 32], "room_south": [31, 31] },                              // v0.6.1: 반쯤 막힌 구역(ㄱ 안·Γ 안)에도 기준점(13.5-5 큰 적 길)
      "room_areas": { "room_blood": [0, 0, 5, 5], "room_grate": [13, 0, 19, 6],       // v0.6.3: 방 영역(메가, 끝 미포함) → 방 바닥·문 수(아래 "방 영역과 방 바닥")
                      "room_west": [0, 13, 6, 19], "room_south": [13, 13, 19, 19] },  //   문 수: 피 방·창살 방 1(방 체류 압박 대상), ㄱ 안·Γ 안 2
      "room_kinds": ["normal", "boss"],               // v0.7: 이 맵을 쓸 수 있는 방 종류(기획 10.8 — 액트 1 보스 방 + 단계 1 의 모든 방. 정예 방에는 안 씀). 실제 파일에는 WP5 가 더한다
      "mirror": true,                                  // v0.8: 거울판도 쓴다(타일셋 짝 표가 이 맵의 조각을 모두 덮어야 함 — 아니면 로딩 오류). 기본 거짓
      "art": "d1/maps/cathedral_arena" }
  ]
}
```

- **타일셋**(`TilesetDef`, 계약 WP1b): `column_height` = 벽 기둥 높이(4.1 의 Hc), `floor` = 바닥 메가타일(섞어 깖), `borders`/`gates`/`pieces` = 이름 → 메가타일 번호.
  맵은 번호를 직접 적지 않고 이 이름을 쓴다 → 번호를 아는 묶음(WP0)과 배치를 맞추는 묶음(WP5)의 파일이 나뉜다.
  - **층마다 타일셋 하나**(v0.6, 기획 13.1): 메가타일 번호 44 이상은 층마다 뜻이 다르다(L1 162 바닥 / L5 162 기둥). 이름 → 번호는 타일셋 파일 안에서만 뜻이 있으므로 L5·L6 은 자기 파일(`l5.json`·`l6.json`)을 갖는다.
    L5 는 번호 1~43 과 바닥 13 이 L1 과 같은 구실이라(조사, 원본 그림으로 확인) `pieces` 이름을 L1 과 같게 붙이면 스테이지 1 의 배치를 거의 그대로 쓸 수 있다 — 바닥 변종·피 방처럼 44 이상인 이름만 L5 번호로 다시 고른다.
    성질 표는 이름이 같아도 그 층의 SOL 로 따로 확인한다(L5 기둥 15·아치는 걷기·투사체만 막고 시야는 안 막음 — 기획 10.6). L6 은 L3 번호와 맞지 않아 견본으로 새로 고른다.
  - **`marks`**(v0.6, 계약 `TilesetDef.Marks`, 키 = `TileMark`: `pillar`·`grate`·`closed_door`·`arch` — v0.6.1: 사전 키로 읽으므로 `StatKey` 처럼 값마다 `JsonStringEnumMemberName` 을 단다. `closed_door` 처럼 두 낱말인 이름의 읽기 시험을 WP1d 에 둔다): 검증이 뜻을 알아야 하는 번호의 표시. 번호는 이름 붙인 번호여야 한다(13.5-12 — 성질 표 키와 같은 집합 안).
    `pillar` = `open_center` 안에 허용되는 조각(13.5-19), `closed_door`·`arch` = 문으로 쓰면 안 되는 조각(원작 닫힌 문은 SOL 로 벽, 아치는 틈이 하위 1칸 — 기획 10.1, 경고), `grate` = 미리보기·로그 이름(규칙은 성질 글자가 정함).
    `marks` 는 `LayoutHash` 에 넣지 않는다 — 그림을 바꾸지 않는다.
  - 테두리 이름은 메가타일 격자 기준이다: `corner_n` = (0,0)(화면 맨 위), `edge_ne` = 윗줄(y = 0), `corner_e`, `edge_se` = 오른쪽 열, `corner_s`, `edge_sw` = 아랫줄, `corner_w`, `edge_nw` = 왼쪽 열.
    L1 번호는 조사 문서의 해골왕 방(`SklKng2.DUN`) 짜임이다.
  - **`props`**(성질 표): 쓰는 메가타일마다 하위 칸 4개(TIL 순서: 위-왼, 위-오른, 아래-왼, 아래-오른 = 하위 타일 (2mx,2my) (2mx+1,2my) (2mx,2my+1) (2mx+1,2my+1)).
    글자는 위 표 8개(원본 SOL 의 bit0·bit1·bit2 와 대응, 1.4 성질 대조 — v0.4 까지는 bit0·bit2 의 4글자). 앞둘레 턱은 `X` 다(4.2). 걷기만 막는 칸(`w`)은 v0.6 의 창살에서 처음 쓴다 —
    걷기와 시야가 다른 첫 칸이라 길 검사·시야·투사체가 같은 칸을 다르게 보는지가 실제 맵에서 시험된다(10.1 `Nav`·`Visibility`).
    쓰는 메가타일인데 표에 없으면 로딩 오류. **표에 이름 붙이지 않은 메가타일이 있어도 오류**: `props` 의 키 = 그 타일셋이 이름 붙인 번호(`floor`·`borders`·`gates`·`pieces`)와 같은 집합
    (맵과 무관하게 타일셋만으로 판정, 번호 ≥ 0) → 성질 표가 SOL 전체를 옮긴 덤프로 커지지 않는다(R24). 이름만 붙이고 어느 맵도 안 쓰는 조각은 남을 수 있다.
  - `sol_known_diffs`: 원본 SOL 과 일부러 다르게 둔 칸 중 **원작 수정판이 고치는 SOL 오류**만(고치지 않으면 아치 밑으로 투사체가 지나가고 시야가 샌다, 기획 10.1·10.7). 원소 = 메가타일 번호·하위 칸·원본 글자·쓰는 글자·이유.
    글자는 위 8글자라 시야 보정도 같은 원소 하나로 적는다(아치: 원본 `.` → `M`). 가져오기 도구가 대조할 때만 쓴다(1.4).
    기획 이유로 원본과 다르게 둘 칸이 생기면 따로 `design_diffs`(이유 필수)에 적는다 — 두 목록을 섞지 않는다. 지금은 `design_diffs` 가 없다
    (v0.6: 기둥이 시야를 막게 하기로 하면 `{ "tile": 15, "sub": 0, "sol": "x", "use": "X", "why": "…" }` 는 `design_diffs` 가 아니라 `sol_known_diffs` 원소다 — DevilutionX 가 "잘못 표시된 기둥" 으로 보정하는 칸이라 SOL 오류 보정으로 적는다, 출처: DevilutionX 참고. 기획 열린 질문 22 v0.7, 지금 기본은 원본대로 안 막음).
- **맵**(`MapDef`, 계약 변경 WP1b): `size` = 메가타일 수 M(정사각, 하위 타일 N = 2M), `tileset`, `palette`(층 팔레트 — 가져오기·그림만 씀, 기획 10.1 "맵마다 고정"), `art` = 가져오기 출력 폴더(7.6).
  v0.2 의 `image`·`minimap`·`size`(px)·`collision`·`texture_source` 는 없앴다. 월드 크기는 `IsoMath` 가 N 과 기둥 높이로 계산한다(4.1).
- **배치 풀기** `ArenaLayout.Expand(MapDef, TilesetDef) → ArenaGrid`(Core `Map/`, WP1b, 결정적):
  1. 모든 칸 = 바닥: `floor[StableHash(맵 ID, mx, my) % 개수]`(기획 10.1 "좌표 해시로 섞는다").
  2. 테두리: 네 모서리·네 변을 `borders[border]` 의 번호로.
  3. 문: `gates[i].side` 의 가운데(`at` 으로 변 위 메가타일 번호를 줄 수 있음) 메가타일 2개(= 하위 타일 4칸, 폭 약 140px)를 `open` 으로, 양옆 한 칸씩을 `end_a`/`end_b` 로.
  4. `place`(파일 순서대로): 조각 이름 → 번호를 `at` 목록의 [mx, my] 에, 또는 `line: [[mx0,my0],[mx1,my1]]`(가로·세로 줄 — 짧은 벽), 또는 (v0.6) **`grid`** 블록 —
     `origin` [mx, my] 에서 시작하는 줄 목록(줄 = y, 칸 = 공백으로 나눈 조각 이름 — `Split(' ', RemoveEmptyEntries)` 라 칸 사이 공백 수는 자유, `.` = 건드리지 않음).
     줄마다 칸 수가 달라도 된다 — 짧은 줄의 나머지는 건드리지 않는다(v0.6.1). 우리 조각 이름으로 방을 짜는 자리다(아래 "원작 방 본뜨기").
     놓기 하나는 `at`·`line`·`grid` 중 하나만, `grid` 면 `piece` 없음. 한 칸에 두 번 놓으면 오류(지금 규칙 그대로).
     **`over_border`**(v0.6, 기본 거짓): 참이면 그 놓기가 테두리 칸(문 칸 제외 — 문 칸은 여전히 오류)을 덮을 수 있다. 덮인 칸의 **둘레 표시는 남는다**(4.2). 거짓이면 테두리 칸에 놓기는 지금처럼 오류.
     → 안쪽 방의 바깥 벽을 "둘레 벽 바로 옆 메가" 가 아니라 둘레 자리에 겹쳐 놓아, 벽 두 겹 사이 하위 1칸 바닥 띠(갇힌 띠)가 생기지 않게 한다(기획 10.1, 조사 함정 7).
     **덮어도 막힘은 줄지 않는다**(v0.6.1, 오류): 덮은 칸의 하위 칸 넷마다 원래 테두리 조각이 막던 비트(걷기·시야·투사체 셋 각각)를 덮는 조각도 막아야 한다.
     `Expand` 가 덮을 때 성질 글자 둘을 비교해 `place[3]: 테두리 (0,13) 하위 칸 아래-왼 의 걷기·시야 막힘을 wall_h 가 풀었다` 로 낸다 — 둘레 왼쪽 열을 가로 조각으로 덮어 바깥 벽에 홈이 나는 일(v0.6 예의 ㄱ 벽)을 막는다.
     **벽 맞물림**(v0.6.1, 원본 SOL — 벽 메가는 반만 막는다: 세로 1 = 왼쪽 열, 가로 2 = 위 줄, 모서리 4 = 위 줄 + 왼쪽 열): 위 줄과 왼쪽 열을 **같이** 막아야 하는 메가(Γ 꺾임, 세로 벽이 가로 벽·둘레 위 줄 밑에 T 자로 붙는 자리,
     가로 벽이 둘레 왼쪽 열에 붙는 자리)에는 모서리 조각을 둔다. 한쪽 조각만 두면 하위 1칸 구멍이 남는다(약 28.6px — 시야가 새고 작은 적만 지나감). 세로 벽이 위에서 내려와 가로로 꺾이는 └ 자리는 가로 조각,
     가로 벽 끝 다음 칸에서 세로로 내려가는 ㄱ 자리는 세로 조각이면 이어진다. 가로 벽이 왼쪽에서, 세로 벽(또는 그 줄의 문 틈)이 위에서 와서 그 메가의 위-왼 꼭짓점에서 끝나는 ┘ 자리는
     작은 모서리 기둥(L1 3 `wall_post`, `X...`) — 가로 조각을 두면 벽이 세로 벽 선 너머로 한 메가 더 나간다(v0.6.4, 피 방 [5,5], 13.16). 남은 구멍은 13.5-19 의 "하위 1칸 틈" 과 13.5-4 의 80px 규칙이 잡는다. 그림 맞물림은 WP0a 가 견본으로 본다.
     `id`(선택)는 방·벽 이름 — 오류 문구와 `--debug-nav tiles` 에만 쓴다. `decor_why`(선택)는 `marks` 의 `closed_door`·`arch` 번호를 일부러 장식으로 쓸 때의 이유 — 있으면 13.5-19 경고를 끈다.
  4b. **변형**(2026-11-13 사용자 요청 "대성당 그림을 더 활용", 타일셋 `accents`, 계약 `TilesetDef.Accents`): 1~4단계를 다 깐 뒤 문 칸(열린 칸·끝 조각)이 아닌 메가마다
     `StableHash(맵 ID ^ 소금, mx, my)` 의 아래 16비트로 `chance` 를 보고, 위 16비트로 `with` 중 하나를 고른다. 장식판은 원래 번호와 **성질이 같아야** 한다(13.5-12, 다르면 오류) —
     충돌·시야·길찾기는 그대로고 그림만 달라진다. 거울판은 자기 ID 로 다시 고른다. 장식판 번호도 이름 붙인 번호(성질 표에 둠)이고, `open_center` 검사·원작 방 대조(13.5-22)는
     바닥 장식판을 바닥으로, 벽 장식판을 원래 번호로 본다(`ArenaLayout.FloorTiles`·`AccentBase`). L1 첫 값: 바닥 13 은 15%, 162·163 은 10%(잔잔한 금 69·70, 잔해 133~137 —
     검은 틈이 있는 금은 홀로 있으면 구멍처럼 보여 뺐다), 아치 벽 1·2 는 30%(십자가 107·108, 조각상 벽감 111·112, 부서진 벽 113~117·122·124).
  5. 결과: 메가타일 번호 M×M + 하위 타일 성질 N×N(`props` 로) + 하위 칸 **둘레 표시**(2·3단계 테두리·문 끝 조각에서 온 칸 — 4.2-4 `IsBoundary`)
     + `LayoutHash`(번호 격자·타일셋 ID·팔레트 + **타일셋 정의 전체**(`props`·`sol_known_diffs`·`design_diffs`·이름 → 번호)를 정해진 순서로 이은 `StableHash` — 그림이 낡았는지 보는 값, 1.4).
     성질 표나 보정 목록을 고치면 바닥/벽 나눔이 바뀔 수 있으므로 해시도 바뀐다. 시야 글자만 바꿔도(`x` ↔ `X`) 해시가 바뀐다 — 성질 글자를 그대로 잇기 때문이다(v0.5, 식은 그대로).
     그래서 WP1c 가 합성·실제 표의 글자를 바꾸면 그 전에 구운 맵 그림은 낡음이 된다(1.4 시작 검사 ⑤, 다시 가져오기).
- **`open_center`**(v0.6, 선택, 계약 `MapDef.OpenCenter` = `RectI?`, 메가타일 좌표, 끝 미포함 — 기획 "메가 [6..12,6..12]" = `[6, 6, 13, 13]`): 가운데 열린 공간.
  그 안의 메가타일은 바닥(`floor`) 또는 `marks.pillar` 번호뿐이고 기둥은 2개 이하(13.5-19, 오류). 무리를 끌고 도는 가운데가 넓게 남는지를 데이터로 지킨다(기획 10.1).
- **방 기준점**(v0.6): `anchors` 의 키가 `room_` 으로 시작하면 안쪽 방 기준점(방 바닥 가운데)이다. 따로 칸을 두지 않는다 — 기준점은 이미 `anchors` 이고 이름 규칙 하나로 충분하다.
  v0.6.1: 방이 아닌 **반쯤 막힌 구역**(출입구가 한두 곳인 짧은 벽 안쪽 — 스테이지 1 의 ㄱ 안 `room_west`·Γ 안 `room_south`)에도 같은 이름으로 둔다. 주인공이 숨어 큰 적이 못 들어오는 곳이 생기지 않는지를 데이터가 지키게 한다.
  쓰는 곳: 큰 적 길 검사(13.5-5 — 26·34 등급이 모든 입구 진입점에서 모든 방 기준점까지), 13.5-19(기준점 칸이 맵 안·걷기 막힘 없음), `--autoplay-visit rooms`(9절), `--debug-nav entries`.
- **방 영역과 방 바닥**(v0.6.3, 계약 `MapDef.RoomAreas` = `room_areas`, 기획 10.1 "방 바닥 = 기준점에서 반경 14 로 문을 지나지 않고 닿는 칸"): `room_*` 기준점마다 메가타일 사각형 하나(끝 미포함, `open_center` 와 같은 표기).
  **방 바닥** = 그 사각형을 하위 칸으로 넓힌 범위 안에서 기준점 칸부터 걷기 막힘 없는 칸을 4이웃으로 채운 칸(13.5-19 ① 과 같은 걷기 기준 — 하위 1칸 틈이 ② 로 막히므로 반경 14 의 대리로 충분하다).
  **문 수** = 사각형 밖이면서 바닥 칸에 4이웃으로 붙은 걷기 칸들의 4이웃 무리 수. 문 칸을 데이터에 따로 적지 않아도 "문을 지나지 않고" 가 사각형 경계로 정해진다.
  벽 메가는 위 줄·왼쪽 열만 막으므로 방의 **오른쪽·아래 벽 메가는 사각형에 넣지 않는다**(피 방 블록 메가 [0..5] → `[0, 0, 5, 5]`) — 넣으면 벽 바깥 반 칸이 문을 지나 바닥에 섞인다. 왼쪽·위 벽 메가는 넣어도 된다(그 줄의 문 틈 칸이 바닥이 된다).
  계산은 Core `Map/RoomFloors.Compute(MapDef, ArenaGrid) → RoomFloors`(맵을 읽을 때 한 번 — `World.InnerRooms`): 방 순서 = 기준점 ID 서수, 칸 = 행 우선, `IndexAt(tx, ty)`·`IndexAt(월드 px)` → 방 번호 또는 −1, `RoomFloor.OneDoor`(문 수 1).
  잘못된 입력은 빈 바닥으로 두고 던지지 않는다 — 오류 문구는 13.5-19 가 낸다. `ResolvedMap` 에 두지 않은 이유: 바닥 계산에 펼친 격자(걷기 막힘)가 필요한데 `ResolvedMap.Resolve(MapDef, IsoMath)` 는 격자를 받지 않는다(시그니처를 바꾸지 않고 `World` 가 `Arena` 옆에 둔다).
  쓰는 곳: 방 체류 압박(6.12 — 문 하나인 방만)·방 보급 검사(13.5-19)·방 들르기의 "방 안"(9절)·판 끝 `ROOMS` 로그(9절).
- **원작 방 본뜨기**(v0.6.1, 사용자 결정 B·M, R24): 원작 작은 방(도살자 방 `rnd6` 6×6, `Banner` 8×8 등)을 "본뜬다" 는 **크기·문 방향·벽 재료(어느 조각 이름을 쓰나)만 따른다**는 뜻이다.
  칸 배열은 우리 조각 이름(벽·모서리·벽 끝·바닥·장식)으로 새로 짠다 — DUN 을 읽어 칸마다 옮겨 적지 않는다. 장식 번호(피 묻은 벽 166~170·피 바닥 171~174·닫힌 문 25·26 — v0.6.4: 98 은 문이 아니라 피 튄 아치 벽, 13.16)가 원본에 있다는 것은 사실로 적고 타일셋 `pieces` 에 이름을 붙이지만,
  그 번호를 어디에 어떤 순서로 놓을지는 우리가 정한다. `audit` 가 원본이 있을 때 맵 배치와 알려진 방 DUN 의 4×4 배열을 대조해 같으면 실패한다(1.4). 이 경계는 사용자 확인을 받는다(13.13 열린 질문).
  v0.7.1: 원작 방을 본뜬 맵은 JSON 첫머리에 `// 본뜬 원작 방: bonecha1.dun, …`(없으면 줄을 두지 않음)을 적고, 그 DUN 이 그 타일셋 항목의 `audit_dun` 에 있어야 한다(13.5-22 — 기획 10.4 의 L2 뼈 방처럼 "딴다" 고 적은 곳도 같은 뜻: 크기·문 방향·벽 재료만).
- 위치(`entries` 의 `outside`/`inside`, `hero_start.tile`, `anchors`)는 **하위 타일 좌표(실수, 칸 중심 = 정수)**, 형은 `TileCoord`(4.1). 입구 ID 는 문 ID 와 같게 둔다(`entry:gate_ne`, 기획 10.1).
  기획 10.1 의 진입점 값은 첫 값이고 `--debug-nav entries,tiles` 로 맞춘다(기획 열린 질문 7). 위 예는 문 틈 중심(19.5)에 맞췄다 — 20 이면 문 틈 중심에서 0.5칸(약 14px) 비켜 행진이 한쪽 문설주로 몰린다.
  진입점은 기획 10.1 표 그대로 뒤 문 `4`, 앞 문 `N − 6`(N 40 → 34), 바깥 시작점 `−4`·`N + 3` 이다 — 뒤 벽은 한 줄, 앞 턱은 두 줄 두께라 둘 다 벽 안쪽 면에서 3.5칸(약 100px) 떨어진다.
  다른 묶음은 이 값을 직접 쓰지 않고 `World.Resolved`(월드 px, 4.1)를 읽는다.
- `wall_fade`(선택, 기본 `{ "mode": "light" }`): 반투명으로 그릴 벽(7.6). `light` = 기획 10.2(v0.5)의 두 규칙 — 주인공보다 앞이고 ① 주인공 그림 사각형과 겹치는 벽, 또는
  ② 주인공 빛 반경(`World.Lighting` 의 현재 `hero_light.radius`) 안의 벽. 모든 맵의 기본이고 MVP 두 맵은 적지 않는다. `hero` = ① 만(미리보기 비교용).
  `radius`(선택, px)를 적으면 ② 에 빛 반경 대신 그 값을 쓴다. v0.4 의 `radius` 모드("그 원 안 유닛을 가리는 벽만")는 기획이 유닛 조건 없이 정해 없앴다.
- 스테이지 2(`catacombs_arena`, L2, M = 22 — v0.7: 액트 2 **보스 방**, `room_kinds: ["boss"]`. 일반·정예 방은 지하묘지 작은 방 2장): L2 테두리·문·벽 조각 번호가 아직 없다(기획 열린 질문 15). WP0 이 단계 3 전에 `tilesets/l2.json` 을 채운다.
  앞쪽 둘레·협로 벽은 보기에 낮은 조각을 먼저 찾고(기획 10.4), L2 에 없으면 높은 벽을 쓰고 가림 규칙(7.6, `wall_fade` 기본 `light`)에 맡긴다. 협로 벽은 `place` 의 `line`. L2 조각의 성질도 원본 SOL 로 확인한다 —
  "낮은 턱이라 투사체 통과" 를 미리 가정하지 않는다(L1 앞둘레 턱은 `X` 였다). v0.5: 협로 벽의 **시야 막힘**도 원본대로 적는다 — 그 값에 따라 앞쪽 길목에서 안개가 하는 일이 달라진다(기획 10.7·열린 질문 15).
  v0.6: 뒤쪽 안쪽 방 둘(`s2_room_bone` 문 둘, `s2_room_gallows` 문 하나 + 교수대·말뚝 `w` 칸 — 기획 10.4)도 같은 `grid`·`over_border` 로 적는다. 조사 견본의 L2 번호(벽 1·2, 모서리 6~9, 걷기만 95·101·104,
  닫힌 문 150·151 → `marks.closed_door`, 아치 4·5 → `marks.arch`, 낮은 판 10~12 = 앞 턱 후보)는 추정이라 단계 3 에 깔아 보고 성질을 원본 SOL 로 확인한다.
- **헬파이어 층**(v0.6, 헬파이어 스테이지 단계 — 기획 10.6): 지하실 `l5`(`nlevels\l5data`, 팔레트 `l5base` 하나)·둥지 `l6`(`nlevels\l6data`, `l6base1~5` 중 하나 고정). 가져오기 표 `tilesets.json` 의 항목에 `"bundle": "hellfire"`(1.4).
  스테이지는 `requires: ["hellfire"]`(6.17). **맵에는 `requires` 를 두지 않는다**(v0.6.1 — `MapDef` 에 칸이 없어 엄격 읽기가 오류를 낸다): 맵 그림의 묶음은 타일셋 표 항목의 `bundle` 이고(1.4 "타일셋 묶음과 맵"),
  그 맵을 쓰는 스테이지의 `requires` 에 그 묶음이 있는지는 13.5-10 묶음판이 본다. 색 순환(용암)은 멈춘 그림(기획 10.2). 나크룰 방은 MPQ 에 없어 우리가 L5 이름으로 `grid` 를 깐다(DevilutionX 의 DUN 은 보지 않는다, 기획 19.4).

**방 맵** (v0.7, 사용자 결정 R, 기획 10.8) — 방 맵도 지금의 `maps` 정의·배치·성질 표 그대로이고 위 규칙을 모두 따른다. 더하는 것만 적는다.

- **`room_kinds`**(계약 `MapDef.RoomKinds` = `IReadOnlyList<RoomKind>`, 기본 빈 목록): 그 맵을 쓸 수 있는 방 종류(`normal`·`elite`·`boss`). 비어 있으면 방 맵이 아니다(방 없는 월드·`--map` 미리보기에만). 액트의 방 맵 풀(6.12)에 든 맵은 그 종류를 담아야 한다(13.5-23).
- **크기 둘**: 작은 방 = 메가 16(N 32, 외곽 상자 2048×1152 — 일반·정예 방, 액트 1 은 일반 8장과 정예 `cathedral_court` 1장), 큰 방 = 지금 아레나(`cathedral_arena` 40·`catacombs_arena` 44 — 보스 방). 크기는 `size` 그대로이고 따로 적지 않는다.
  격자·해시·시야 확장 격자 배열은 맵 크기로 잡으므로(4.2·4.8·4.11) 작은 방은 그만큼 작다.
- **열린 보스 방**(2026-12-26, 기획 10.3): 5·7번 방(모르덴·이셀라)은 `cathedral_court`(메가 16, 거울판 있음), 9번 방(아르켄)은 `cathedral_arena`(메가 20) 하나씩만 쓴다. 안쪽 벽이 없고 기둥과 석관은 가장자리에만 있어 돌진·도약·화살이 벽에 걸리지 않는다. `cathedral_arena` 에는 `room_*` 기준점이 없으므로 방 체류 압박과 `--autoplay-visit rooms` 가 이 맵에서 할 일이 없다.
- **`cathedral_arena` 의 역할**(사용자 결정 R — 버리지 않음): 액트 1 **보스 방**(해골왕)이고, 작은 방 맵이 생기기 전인 **단계 1 의 모든 일반 방**이었다(들어오는 문만 바뀜). `room_kinds: ["normal", "boss"]`.
  정예 방에는 쓰지 않는다(기획 10.8 — 같은 큰 방을 한 액트에서 두 번 이상 보지 않게). 단계 2 에 대성당 작은 방 2장이 생기면 그 스테이지의 일반 풀에서 빠진다(맵의 `room_kinds` 는 그대로 둬도 됨 — 풀이 정한다).
  문 하나인 방(피 방·창살 방)과 방 체류 압박은 2026-12-25 까지 이 큰 방에서만 일했다(작은 방에는 문 하나인 방이 없다, 아래). 규칙과 코드는 남아 있고 지금은 합성 시험 맵이 지킨다.
- **문 넷과 `center` 필수**: `room_kinds` 가 빈 목록이 아니면 `gates` 가 정확히 `gate_nw`(nw)·`gate_ne`(ne)·`gate_se`(se)·`gate_sw`(sw) 넷이고 `entries` 도 그 넷, 기준점 `center` 가 있다(v0.7 은 보상 자리 — v0.8 부터는 큰 적 길 검사 13.5-5 의 목적지로만, 보상 자리는 주인공 앞 3.6). 이벤트의 `entry:` 이름이 맵이 바뀌어도 같게 하려는 것이다(13.5-23).
  **입구와 문이 같은 자리**(v0.8.1, 13.5-23 ③ — `ValidateRooms`, 원판·거울판 모두): 입구마다 `inside` 에서 가장 가까운(칸 마름모 중심 거리) 문 틈 칸(`GateZones.Compute` 의 `Cells`)이 **같은 ID 문**의 칸이어야 한다. 아니면 `입구 gate_nw 가 문 gate_ne 앞에 있음` 오류 — ID 넷이 있는지만 보던 검사는 입구 좌표가 다른 문 앞에 있어도 통과했다.
- **문 틈 칸·맞은편 문** `Map/GateZones`(계약·구현 WP1e, 결정적): `GateZones.Compute(MapDef, ArenaGrid) → IReadOnlyDictionary<string, GateZone>`,
  `GateZone(string GateId, GateSide Side, IReadOnlyList<Int2> Cells)` — 그 문의 열린 메가타일 둘의 하위 칸 중 걷기 막힘 없는 칸(행 우선). `World.Gates` 가 생성자에서 한 번 계산한다.
  쓰는 곳: 나가는 자리 판정(`RoomFlow`), 봉인 그리기·문 위 아이콘 자리(WP5, 7.11), 미니맵 문 점(WP6). `GateZones.Opposite(MapDef, gateId)`: 변이 맞은편(nw ↔ se, ne ↔ sw)인 문 — 들어온 문 바꾸기(`RoomState.RemapEntry`).
- **걸을 넓이** `Map/MapArea.WalkableCells(ArenaGrid) → int`(계약·구현 WP1e): 주인공 시작 칸에서 걷기 막힘 없는 하위 칸을 4이웃으로 채운 칸 수(13.5-19 ① 과 같은 채우기). 기획의 "반경 14 걸을 넓이" 의 대리다 —
  13.5-19 ② 가 하위 1칸 틈을 막으므로 반경 14 가 못 지나는 걷기 칸 띠가 남지 않는다(방 바닥과 같은 근거, 13.15). 넓이 배율(3.6)의 분자·분모가 같은 함수다.
- **작은 방 검사**(`room_kinds` 가 있고 N ≤ `RoomMapRules.SmallRoomMaxN`(36) — 기획 13.5-23, `ArenaLayout.ValidateRooms` 에 더함, WP1e): 문 하나인 방 바닥(`RoomFloor.OneDoor`)이 없음(막다른 방 없음, 기획 10.8),
  문 넷 진입점(`entries` 의 `inside`)에서 `RoomMapRules.DoorClearance`(150px) 안에 **둘레가 아닌** 걷기 막힘 칸이 없음(칸 마름모 중심 거리 — 13.5-6 의 60px 와 같은 대상. 둘레 벽은 진입점에서 약 100px 라 빼야 규칙이 선다). 모두 오류.
- 맵 하나의 `open_center` 크기(작은 방 6×6)는 맵 데이터가 정한다 — 검사는 v0.6 그대로(안 기둥 ≤ 2)다.

**거울판** (v0.8, 기획 v0.8.1 10.8 — 계약·구현 WP1f) — 맵 하나로 방이 둘이 되는 싼 변형. 대각선 뒤집기(하위 (tx,ty) ↔ (ty,tx), 메가 [mx,my] ↔ [my,mx] — 화면 좌우 뒤집기)다.
그림을 뒤집지 않는다(원작 타일 그림은 빛 방향이 있어 뒤집으면 틀림) — **조각 이름을 짝으로 바꿔 다시 깐다**.

- **타일셋 짝 표** `mirror`(계약 `TilesetDef.Mirror` = `TilesetMirrorDef(Pairs, Self)`): `pairs` = 서로 바뀌는 조각 이름 둘(세로 벽 ↔ 가로 벽, 세로 벽 끝 ↔ 가로 벽 끝, 가로 창살 ↔ 세로 창살, 닫힌 문 가로 ↔ 세로 — L1 1 ↔ 2, 6 ↔ 7), `self` = 뒤집어도 그대로인 조각(모서리·작은 모서리 기둥·기둥·바닥).
  **짝 검사**(13.5-12 에 더함, 오류): 이름이 `pieces` 에 있음, 한 이름은 한 번만, 짝 (a, b) 마다 `props[b]` = `T(props[a])`, `self` 마다 `props[a]` = `T(props[a])` — `T` = 하위 칸 넷(위-왼, 위-오른, 아래-왼, 아래-오른)의 위-오른 ↔ 아래-왼 바꾸기.
  성질이 맞지 않는 짝은 거울판의 충돌·시야를 틀리게 하므로 표에 넣을 수 없다. 비교하는 것은 **최종 성질**(`props` — 보정을 반영한 값)뿐이다(v0.8.1 — v0.8 의 "보정이 있는 조각은 짝도 같은 칸에 보정" 규칙은 없앴다:
  짝 조각의 원본 SOL 이 이미 그 값이면 원작 수정판에 없는 "보정" 을 지어내게 만들었다. `sol_known_diffs` 는 원작 수정판이 고친 SOL 오류만 담는 자리다 — R24). 짝 조각의 원본 SOL 이 전치와 다르면 그 조각은 자기 성질 대조(1.4)를 따로 통과해야 하고,
  원작 수정판의 보정이 있으면 `sol_known_diffs`, 없으면 `design_diffs`(이유 "거울판 짝 맞춤" — 기획 v0.8.3 10.1 의 예외)에 둔다. 그것도 안 되면 그 조각은 짝 표에 못 들고, 쓰는 맵은 거울판을 못 단다(WP0 v0.8 ③).
  둘레(`borders`)·문(`gates`)·바닥(`floor`)은 짝 표에 넣지 않는다 — 자리로 고르므로(뒤집은 배치의 윗줄은 늘 `edge_ne` 번호) 거울판이 바뀐 자리의 조각을 다시 고른다.
  대신 **자리 짝 검사**(v0.8.1, 13.5-12 — `mirror` 표가 있는 타일셋만)를 둔다: 같은 재료(`borders`·`gates` 의 키)마다 둘레 자리 짝 `edge_nw` ↔ `edge_ne`·`edge_sw` ↔ `edge_se`·`corner_w` ↔ `corner_e` 는 `props[b]` = `T(props[a])`, `corner_n`·`corner_s` 는 자기 전치와 같음,
  문은 변 짝 nw ↔ ne·sw ↔ se 의 `open`·`end_a`·`end_b` 끼리 같은 비교(변을 따라 가는 순서가 전치로 보존되므로 `end_b` ↔ `end_b`). L1 은 지금 통과한다(1 ↔ 2·6 ↔ 7·18 ↔ 19·23 ↔ 24, 4·20 자기 전치) — 다음 타일셋(L2 등)에서 거울판 충돌이 원판의 전치와 조용히 달라지는 것을 막는다.
- **맵** `mirror`(계약 `MapDef.Mirror`, bool, 기본 거짓): 참이면 `MapDataReader` 가 읽을 때 거울판 `MapDef` 를 하나 더 만든다 — `MapMirror.Of(MapDef, TilesetDef) → MapDef`(Core `Map/MapMirror.cs`, 순수·결정적).
  거울판: `Id` = `<원판 ID>@m`(정의 표에는 없음 — ID 로 찾는 코드가 원판을 조용히 받지 않게), `MirrorOf` = 원판 ID, `IsMirror` = 참, `Art` = `<원판 art>@m`(가져오기가 따로 굽는다, 1.4 출력), 원판의 `Mirrored` 속성이 거울판을 가리킨다(`JsonIgnore` 셋).
  바꾸는 것: `place` 의 `at`·`line` 좌표와 `origin` 을 뒤집고 `grid` 블록을 전치(줄 ↔ 칸)하고 조각 이름을 짝으로, 문의 변(nw ↔ ne, sw ↔ se)과 ID(`gate_nw` ↔ `gate_ne`, `gate_sw` ↔ `gate_se` — `GateZones.MirrorGate`), `entries` 의 좌표 뒤집기와 **ID 도 같은 짝으로**(v0.8.1 — 입구 ID 는 문 ID 와 같다. v0.8 의 "ID 그대로" 면 거울판에서 입구 `gate_nw` 가 ne 변, 곧 문 `gate_ne` 앞에 놓여 주인공이 `GateIn` 과 다른 문에서 들어오고 `GateZones`(문 기준)와 이벤트 진입점(입구 기준)이 어긋났다),
  `hero_start`·`anchors` 좌표 뒤집기(**기준점 ID 는 그대로** — `center`·`room_*` 는 문 이름이 아니다),
  `hero_start.facing` 좌우(서 ↔ 동, 남서 ↔ 남동, 북서 ↔ 북동 — 남·북 그대로), `open_center`·`room_areas` 사각형 뒤집기([x0,y0,x1,y1] → [y0,x0,y1,x1] — 벽 메가가 위 줄·왼쪽 열을 막는 규칙이 뒤집어도 맞다). `border`·`palette`·`size`·`room_kinds`·`wall_fade` 는 그대로.
  짝 표에 없는 조각을 쓴 맵에 `mirror: true` 면 로딩 오류(`maps/x.json: 거울판 — 조각 grate_h 의 짝이 타일셋 l1 짝 표에 없다`). 바닥 섞기 해시는 거울판 ID 로 하므로 바닥 무늬는 원판과 다르다(그림만, 성질은 같음).
- **같은 검사**: 거울판도 원판과 똑같이 `ArenaLayout.Expand`·13.5-4~6·19·23(③ 문 넷·작은 방, 문 틈 닿음)·13.5-22(`audit` 의 DUN 배열 대조 — 거울판 배치도 펼쳐 대조)를 돈다(그림·시야·충돌 모두 다시 깐 배치에서 나온다).
  `RoomFloors`·`GateZones`·`MapArea` 도 거울판 `MapDef` 를 그대로 받는다 — 거울판을 아는 코드는 `MapMirror`·`RunPlanner` ①·`RoomState.RemapEntry`/`RemapMarch` 셋뿐이다.
- **쓰는 곳**: `RunPlanner` ① 의 (맵, 방향) 뽑기(3.6), `ROOM` 로그 `map=<원판 ID> mirror=1`, `--map <id>@m`(미리보기 — 9절), 가져오기 굽기 목록(원판 + `mirror: true` 인 맵의 거울판), 시작 검사 ③·13.5-10 의 맵 그림 이름(거울판 `art` 포함), 넓이 배율(`AreaScaleOf` — 거울판은 원판 값).
  점 빛 `[tx,ty]` 는 거울판에서 엉뚱한 자리가 되므로 거울판을 쓰는 액트도 점 빛은 기준점 ID 만 쓴다(13.5-23 ⑤ — "방 맵이 둘 이상" 조건에 "거울판이 있는 맵이 하나라도" 를 더함).
- `cathedral_arena` 는 `mirror` 를 달지 않는다. 배치가 대각선에 대칭이라 거울판을 만들어도 같은 방이다. 정예 방 `cathedral_court` 는 거울판이 있다.


#### 6.11 변 규칙 `joins`·별칭 `aliases`·맵 끝 흐림 (2026-11-15)

사용자 지적 "끝에 있으면 안 되는 타일이 끝에 있어 잘려 보임" → 타일 규칙을 먼저 정하고 맵을 그 규칙으로 검사한다(이후 무작위 맵도 같은 규칙).

- **변 규칙** `tilesets[].joins.kinds`: 종류 이름 → `tiles`(메가타일 번호들)·`sides`("ne se sw nw" 네 표시 — ne = 메가 −y, se = +x, sw = +y, nw = −x).
  표시: `f` 바닥, `d` 흙, `x` 벽 뒤(무엇과도 맞음), `wv`·`wh` 세로(왼쪽 열)·가로(위 줄) 벽이 그 변을 넘어 이어짐, `ly`·`lx` 흙 턱이 y·x 로 이어짐, `a|b` 둘 중 하나.
  종류 나눔은 원작 대성당 생성기의 기본 종류(DevilutionX `drlg_l1.cpp` `BaseTypes`)와 끝 조각 고치기(`FixTilesPatterns`)를 참고했다.
- **검사** `Core/Map/TileJoins.Validate`(로더가 원판·거울판마다, 오류): ① 이웃 둘의 맞닿은 변이 맞음(같은 표시이거나 한쪽 `x`) — 벽이 틈·바닥에서 그냥 끝나 단면이 보이거나 바닥과 흙이 턱 없이 만나면 걸린다,
  ② 맵 바깥에 닿는 변은 `x` 또는 `joins.fade`(`d`·`f`). 타일셋 검사 `TileJoins.ValidateTileset`: 성질 표 번호마다 종류 하나, 표시 넷.
  처음 돌렸을 때 걸린 자리: 둘레에 겹친 모서리 조각의 매달린 세로 벽 토막(방 C [4,0]·방 D [11,0]·[0,11] → 둘레 벽 그대로), 틈 위 세로 벽 끝(큰 방 [5,2]·[13,2] → 끝 기둥 16),
  위로 벽이 없는 ┘ 기둥(큰 방 [5,5] 3 → 17), 벽이 앞 흙 턱에 닿는 자리(큰 방 [19,6]·방 C [15,11]·[11,15] → 원작 `DirtHwallEnd` 23·`DirtVwallEnd` 24, 조각 `dirt_h_end`·`dirt_v_end`).
- **별칭** `tilesets[].aliases`(번호 ≥ 1000 → 그림 메가타일): 그림은 원본 번호, 성질·변 규칙은 별칭 번호. 문 틈 열린 칸(1001~1004 → 바닥 13)이 변마다 다른 변 규칙(변 따라 `x`, 바깥 `f`)을 갖게 쓴다.
  `ArenaGrid.MegaTile` 은 별칭 번호 그대로, 그림 굽기만 `TilesetDef.ArtTile` 로 바꾼다. 성질 대조(가져오기)는 별칭을 건너뛴다. `LayoutHash` 에 들어간다.
  원작 흙 턱(18·19)은 흙이 바닥보다 64px 솟아 그려지고 아래 칸이 비어 있어(MIN 아래 단 없음) 걷는 칸 그림으로 쓰지 못한다.
- **맵 끝 흐림**(가져오기 `ArenaBaker.EdgeFade`): 테두리 메가의 바깥 변 표시가 `fade` 이면 그 변을 따라 그림을 어둠으로 흐린다 — 바닥 단은 바깥 경계에서 1.5..2칸, 기둥 그림(솟은 흙)은 2..4칸.
  앞 흙 띠가 맵 끝에서 칼처럼 끊기지 않고 턱 선 너머 문 틈 바닥은 어둠이 된다. 그림만 바뀌므로 `LayoutHash` 는 그대로 — 흐림 값을 바꾸면 `import --force` 로 다시 굽는다.

### 6.12 스테이지 `stages` — v0.7: 스테이지 = 액트

v0.7(사용자 결정 R, 기획 2.5·13.1): 스테이지 정의 하나가 **액트** 하나다. 정의 종류·파일·ID 는 그대로(`stages/stage_cathedral.json`)이고, 맵 하나(`map`)를 **방 순번 표**(`rooms`)·**방 맵 풀**(`room_maps`)·**문 보상**(`rewards`)으로,
해금(`unlock`)을 **다음 액트**(`next_act`)로 바꿨다. `victory` 는 없앴다(판의 끝 = 마지막 액트의 마지막 방, 3.5·3.6). 생성 구간·이벤트의 시각은 **난이도 분 t** 다.

```json
{
  "stages": [
    { "id": "stage_cathedral", "name": "대성당", "next_act": "stage_catacombs",
      "room_maps": { "normal": ["cathedral_room_a", "…", "cathedral_room_h"], "elite": ["cathedral_court"], "boss": "cathedral_arena" },
      "rooms": [                                                       // 순번 = 배열 순서(1부터 보임). t 범위는 0:00 부터 빈틈 없이(13.5-23)
        { "kind": "normal", "from": "00:00", "to": "01:00", "floor": 1 },          // 일반 방 생존 시간 = to − from. floor(v0.8) = 원작 층(방 문구·계단 문)
        { "kind": "normal", "from": "01:00", "to": "02:15", "floor": 1 },
        { "kind": "normal", "from": "02:15", "to": "03:30", "floor": 2 },
        { "kind": "normal", "from": "03:30", "to": "05:00", "floor": 2 },
        { "kind": "elite",  "from": "05:00", "to": "06:00", "miniboss": "rotfeast", "floor": 2 },   // 정예 방: 처치까지(t 는 to − 1틱에서 멈춤 — 구간 [5:00, 6:00) 을 끝까지 씀), 생성은 elite_spawn_cap 까지
        { "kind": "normal", "from": "06:00", "to": "07:30", "floor": 3 },
        { "kind": "elite",  "from": "07:30", "to": "08:30", "miniboss": "blackash", "floor": 3 },
        { "kind": "normal", "from": "08:30", "to": "10:00", "floor": 4 },
        { "kind": "boss",   "from": "10:00", "boss": "skeleton_king", "floor": 4 } ],                  // 보스 방: to 없음(t 안 멈춤)
      "rewards": { "weights": { "reward_tome": 30, "reward_chest": 30, "reward_potion": 15,             // v0.8(기획 v0.8.1 11.4): 성소 셋, 축복 성소 reward_shrine 없앰
                                "shrine_enchanted": 9, "shrine_fascinating": 8, "shrine_gloomy": 8 },   //   단계마다 그 단계에 있는 ID 만 적는다(단계 1 = 마법서·보물 상자)
                   "first_room": "reward_tome", "gold_scale": 1.0 },                     // 액트 2: first_room reward_chest, gold_scale 1.5(기획 11.4)
      "lighting": { "ambient": [200, 200, 215], "darkness": 0.72,     // 2026-11-13: 0.5 → 0.72, 빛 반경 420 → 380(기획 10.3 조명)
                    "hero_light": { "color": [255, 240, 220], "radius": 420 },
                    "unit_min_light": 0.6,
                    "lights": [] },
      "scaling": { "hp": [1.0, 0.08], "damage": [1.0, 0.03] },                         // a + b × t
      "spawn_intervals": [
        { "from": "00:00", "to": "00:21", "max_alive": 15, "per_second": 0.65, "weights": { "skeleton": 100 } },
        { "from": "00:21", "to": "01:00", "max_alive": 20, "per_second": 0.85, "weights": { "skeleton": 100 } },
        // 중간 구간 생략. 전체 표는 기획 10.3과 stage_cathedral.json을 본다.
        { "from": "04:00", "to": "04:24", "max_alive": 38, "per_second": 1.48, "weights": { "skeleton": 45, "skeleton_guard": 7, "zombie": 22, "ghoul": 18, "skeleton_captain": 8 } }
      ],
      "events": [
        { "at": "00:00", "type": "banner", "text": "납골당", "duration": 2 },
        { "at": "02:00", "type": "march", "enemy": "skeleton_archer", "count": 3, "at_entry": "gate_ne", "toward": "center", "straight": 15 },
        { "at": "03:00", "type": "ring", "enemy": "burning_dead", "count": 5, "radius": 400 },
        { "at": "04:24", "type": "march", "enemy": "skeleton", "count": 6, "at_entry": "gate_nw", "toward": "center", "straight": 3 },
        { "at": "05:00", "type": "miniboss", "enemy": "rotfeast", "at_entry": "gate_sw" },
        { "at": "05:20", "type": "march", "enemy": "skeleton_guard", "count": 3, "at_entry": "gate_nw", "toward": "center", "straight": 3 },
        { "at": "06:28", "type": "march", "enemy": "ghoul", "count": 3, "at_entry": "gate_ne", "toward": "center", "straight": 3 },
        { "at": "07:00", "type": "march", "enemy": "skeleton", "count": 8, "at_entry": "gate_se", "toward_entry": "gate_nw", "straight": 15 },
        { "at": "07:30", "type": "miniboss", "enemy": "blackash", "at_entry": "gate_nw" },
        { "at": "10:00", "type": "boss", "enemy": "skeleton_king", "at_entry": "gate_ne" }
      ] }
  ]
}
```

- 배율 식 `[a, b]` = a + b × t(v0.7 — v0.6 은 "경과 분"). 구간은 `from`/`to`(t), 보스 중 구간은 `during: "boss"`(보스 방에서 보스가 나온 뒤). 이벤트 종류 = 기획 13.4, 각 종류가 `PartKind.StageEvent` 부품(레지스트리 등록, WP4).
- **방 순번 표 `rooms`**(v0.7, 계약 `StageDef.Rooms` = `IReadOnlyList<RoomDef>`): 원소 = `kind`(`normal`·`elite`·`boss`), `from`·`to`(t 범위 — `ClockTime`, 보스 방은 `to` 없음), `miniboss`(정예 방의 중간 보스 `DefRef<EnemyDef>` — 처치가 생존 끝, 문 위 표시),
  `boss`(보스 방 — 13.5-23 대조·문 위 이름), `number`(v0.7.1, 선택 — 보이는 방 번호, 없으면 배열 자리 + 1, 3.6). 일반 방 생존 시간 = `to − from`(따로 적지 않음 — 기획 2.5 "생존 시간 = t 범위 길이"). 정예 방의 `to` 는 t 가 멈추는 곳일 뿐이다.
  `floor`(v0.8, 계약 `RoomDef.Floor` int, 선택 — 0 = 안 적음, 기획 v0.8.1 2.5 "층"): 방 문구 `대성당 2층 — 3`(감독 `Banner`)과 층이 바뀌는 출구의 `RoomExit.NextFloor`(문 위 `▼ 2층`·넘김 어둠 `transition_floor`)에만 쓴다 — 난이도·씨앗과 무관.
  한 액트의 방이 모두 적거나 모두 안 적고, 적었으면 1 이상이고 줄지 않는다(13.5-23 ①). 액트를 넘는 계단(대성당 4층 → 지하묘지 5층)도 `NextFloor` 를 단다.
  v0.7.1: 정예 방의 t 는 `to` 가 아니라 **`to` − 1틱**에서 멈춘다 — 구간은 `[from, to)` 로 찾으므로 `to` 에서 멈추면 중간 보스가 1:00 넘게 살아 있을 때 다음 방의 센 구간·새 종(6:00 구간의 썩은 시체 등)이 정예 방에 나온다.
  `RoomDef` 는 데이터 모양이고, 방 하나의 실행 상태는 `World.Room`(3.6)이다.
- **방 맵 풀 `room_maps`**(계약 `RoomMapPoolDef`: `Normal`·`Elite` = `IReadOnlyList<DefRef<MapDef>>`, `Boss` = `DefRef<MapDef>?`): 순번 표에 있는 종류마다 맵이 하나 이상(13.5-23). 고르기는 `RunPlanner`(3.6).
- **문 보상 `rewards`**(계약 `StageRewardsDef`): `weights`(보상 ID → 가중, JSON 순서 배열 — 3.4), `first_room`(1번 방 고정 보상), `gold_scale`(보물 상자 금화 배율). 보상 정의는 6.18.
- **`next_act`**(계약 `StageDef.NextAct` = `DefRef<StageDef>?`, v0.6 의 `unlock` 을 대신함): 보스 방 뒤 계단이 가는 액트. 마지막 액트는 비운다. 판은 늘 사슬의 뿌리 액트에서 시작한다(`--stage`·`--room` 만 다른 액트에서).
- **`slice`**(계약 `StageDef.Slice`, 기본 거짓 — 단계 1 세로 조각 판): 참이면 정예·보스 방이 없어도 되고 t 범위 빈틈을 허용한다(13.5-23 두 규칙만 끔). 단계 1 의 `stage_cathedral` 은 순번 1·2·3·4·6·8(기획 10.3) 여섯 줄을 원래 t 범위 그대로 적고 `slice: true`, `next_act` 없음 —
  마지막 방(8번) 정리가 판의 끝이다(3.5). 단계 2 에서 전체 판으로 바꾸며 지운다. v0.7.1: 여섯 줄에 `number` 를 기획 번호(1·2·3·4·6·8)로 적는다 — 화면·로그·`--room`·씨앗·깊이가 모두 기획 번호라
  단계 1 은 `대성당 6 / 8` 처럼 보이고(빠진 번호는 건너뜀), 단계 1 의 `--room 1:6` 과 단계 2 의 `--room 1:6` 이 같은 t 의 방, 단계 1 끝은 `depth=1:8` 이다(v0.7 의 "배열 순서" `[해석]` 을 없앰).
- **생성 구간 전환**(2027-01-02, 기획 10.3). `DirectorSystem.Intervals`는 `DirectorState.GroupInterval`이 바뀔 때 대기 중인 `NextDef`를 비우고 새 가중치로 무리를 뽑는다. `Accumulator`와 이미 등장한 적, 강한 적의 방별 기록은 유지한다. 포위 전후로 병종을 바꾸더라도 이전 구간의 대기 무리가 늦게 나오지 않는다.
- **강한 적 추첨**(2027-01-02, 기획 9.1). `DirectorSystem.Remaining`은 일반 방에서 `RoomEvents.StrongEarliest` 20초가 지난 뒤부터 `Taper`가 1인 동안만 허용한다. 생성 직전에 다시 검사하고 막혔으면 다른 무리를 고른다. 살아 있거나 마지막 생존 틱에서 `StrongGap` 15초가 지나지 않은 동안은 두 종 모두 제외한다. 실제로 생성한 종류는 `DirectorState.StrongSpawned`에 남겨 같은 방에서 다시 뽑지 않는다.
  - 해골 대장은 사슬 부하까지 네 자리가 있어야 뽑는다. 막다른 방 안 생성과 화면 밖 상한 정리에서 강한 적은 제외한다. 보통 적의 생성률은 같은 구간 값을 유지한다.
  - 납골당은 강한 적을 `escort`로 배치하지 않는다. 직접 지정한 `EscortEvent`는 기존처럼 `StrongFree`와 `StrongWait`을 쓰고 생존 종료 뒤에는 대기한 적을 내보내지 않는다.
- (v0.5.3, 기획 v0.6.2 9.4·10.3·10.4 — v0.7: 방으로) 중간 보스는 액트 1 이 정예 방 5 모르덴·7 이셀라, 액트 2 가 3 데스스핏·6 스틸메이스·9 슬러지 남작이다. `miniboss` 이벤트는 그 정예 방 t 시작(5:00 등)에 두고 방 시계 0:03 에 입장한다.
  정예 방이 따로라 v0.6 의 "앞 중간 보스가 살아 있어도 다음이 제 시각에 나옴"(겹침)은 생기지 않는다(기획 9.4). 정예 방이 쓰는 구간(t 시작 ~ `to` 직전 — v0.7.1)은 앞 구간보다 줄인 값이고, 이 리듬은 검증 13.5-18(6.14)이 경고로 지킨다.
  위 예는 이벤트 일부만 보인다 — 전체 값은 기획 10.3·10.4 표가 정본이다.
- **이벤트는 방으로 옮겨진다**(v0.7, 3.6 `RoomEvents`): 시각 `at` 은 t 이고, 그 t 가 든 방의 방 시계 `t − 방 t 시작`(유예 0:03 전이면 0:03)에 온다. 생존이 끝나면 남은 것은 버린다. `entry:` 는 시작 문이 들어온 문일 때만 바꾼다(`Room.RemapEntry`·`RemapMarch`, v0.8.1 — 시작 문은 맞은편, 행진 목표 문은 들어온 문 ↔ 맞은편만 맞바꿈. v0.7.1 의 서로 바꾸기는 없앰, 3.6 결정 5).
  **기준점은 맵마다 다르다**(v0.7.1): 이벤트가 가리키는 기준점(`toward`·`anchor` 등)은 그 t 가 든 방 종류의 풀에 있는 **모든 맵**에 있어야 한다(13.5-23 ⑤). 맵 풀이 여럿인데 한 맵에만 있는 기준점을 쓰면 판 중간 `RunSession.Advance` 에서 `World` 생성이 예외가 된다.
  `light_change` 는 그 액트 끝까지 남는다 — 방을 만들 때 지난 것을 다시 적용한다(3.6).
- **넓이 배율**(v0.7, 기획 10.8): 감독은 구간의 `max_alive` 에 `World.Room.AreaScale` 을 곱해(반올림) 쓴다. `per_second` 는 곱하지 않는다.
- `weights` 는 JSON 객체로 적지만 로딩 때 **적힌 순서의 배열**로 바뀐다(3.4). 감독은 종류를 먼저 뽑고, 그 종류의 `spawn_group` 이 있으면 무리 크기를 거기서 뽑는다(6.5).
- v0.6 의 `victory`(`boss` / `survive` + 시각)는 v0.7 에서 없앴다 — 판의 끝은 `RunSession` 이 안다(마지막 액트의 마지막 방 — `RoomState.IsLastInRun`, 3.5·3.6).
- **단계 1 세로 조각**(기획 14.1·10.3): 그때는 폴른 원·썩은 시체·핀드·불타는 해골 궁수 정의가 아직 없어 전체 구간표가 "없는 적" 오류가 된다.
  WP4 는 단계 1 에 `stages/stage_cathedral.json` 을 **단계 1 판**(5종 가중치, `slice: true` 로 일반 방 여섯, 보스·중간 보스 이벤트 없음, `room_maps.normal` = `cathedral_arena` 하나, 보상 가중은 마법서·보물 상자 둘)으로 쓰고, 단계 2 에서 전체 판으로 바꾼다. 두 판을 같이 두지 않는다.
  풀이 맵 하나라 "연달아 쓰지 않음" 은 꺼지고 들어오는 문만 바뀐다(기획 10.8). v0.8: `cathedral_arena` 가 `mirror: true` 를 달면 원판·거울판이 번갈아 나온다(3.6 ①).
- `march` 방향(v0.3, 등각 맵이라 방위보다 목표가 자연스럽다): `toward`(기준점 ID) / `toward_entry`(입구 ID — 그 진입점 쪽) / `heading`(방위, v0.2 그대로) 중 하나, `straight` = 직진 시간.
  `toward_entry` 행진은 그 진입점에 닿으면 직진 시간이 남아 있어도 보통 행동으로 바뀐다(기획 10.3 v0.5 — 빠른 핀드가 맞은편 벽까지 가서 멈춰 있지 않게, 6.6 `MoveOrder.Target`).
  매개변수 이름은 이벤트 부품을 만드는 WP4 가 정한다(11.3).
- **조명**(계약 변경 WP1b): v0.2 의 `kind_lights`(장애물 종류별 빛)는 장애물 종류와 함께 없앴다. 대신 `lights: [{ "id", "at": 기준점 ID 또는 [tx,ty], "color", "radius", "flicker", "pulse": { "period", "amount" } }]`
  (점 빛, MVP 두 스테이지는 비어 있음 — 기획 10.3·10.4 "화로·기둥 빛 없앰"). `[tx,ty]` 는 `TileCoord` 이고 `World.Lighting` 은 로딩 때 월드 px 로 바꾼 값을 가진다(4.1 `ResolvedMap`).
  v0.7.1: 점 빛은 액트(모든 방)의 것이라, 방 맵이 둘 이상인 액트(`room_maps` 의 서로 다른 맵 수 ≥ 2 — v0.8: 또는 `mirror: true` 인 맵이 하나라도 있음)는 `at` 에 **기준점 ID 만** 쓰고 그 기준점이 액트의 모든 방 맵에 있어야 한다(13.5-23 ⑤ — 크기가 다른 맵에서 같은 `[tx,ty]` 는 엉뚱한 자리). 맵마다 다른 빛이 필요해지면 점 빛을 `MapDef` 로 옮긴다(계약 변경).
- `unit_min_light`(선택, 기본 0 = 끔): 주인공·획득물이 받는 빛의 하한(0~1, 기획 10.5 의 "유닛 밝기 하한"). 바닥·벽·시체는 원작처럼 어둡게 두고 이것들만 어둠에서 읽히게 한다(7.7).
- `grade`(선택, 2026-12-28): 이 장소의 색감(`GradeDef`). `shadow`·`high` 는 그늘과 따뜻한 빛에 곱하는 빨강·초록·파랑(0.5~1.5), `saturation` 은 채도 배율(0.5~1.5), `contrast` 는 대비(0~0.5)다. 적지 않은 값은 모든 장소가 함께 쓰던 값이다.
  표시 전용이고 `Brightness.fx` 가 월드에만 입힌다. HUD 와 컷신에는 걸리지 않는다(컷신은 원화 색 그대로 기본값을 쓴다).
- `enemy_min_light`(선택, 2026-12-22): 적이 받는 빛의 하한. 없으면 `unit_min_light` 를 따른다. `light_change` 로는 바꾸지 않는다.
  값은 기획 10.3~10.5(v0.5): 두 스테이지 모두 0.6, 어둠 스테이지 1 0.5·스테이지 2 0.6·스테이지 2 11:30 부터 0.7(상한 0.7), 주인공 빛 반경 420·400(380~480 안 — v0.5.1: 기획 v0.6.1 이 스테이지 2 를 380 → 400).
  `light_change` 의 경로에도 들어간다. v0.5: 하한은 **그리는 대상**(안개 알파 > 0 — 시야 안, 또는 늘 보이는 보스·닿은 적)에만 쓴다(7.7·7.10, 기획 10.5).
- **`hero_light.radius` = 시야 반경**(v0.5, 기획 10.7): `VisibilityField.Radius` 는 틱마다 `World.Lighting.HeroLightRadius` 를 읽는다(4.11). 시야 반경을 따로 적는 칸은 없다.
  `light_change` 로 `hero_light.radius` 를 바꾸면 **다음 틱부터** 시야도 바뀐다(감독이 2단계에서 바꾸고 시야는 1단계에서 읽는다, 4.11 — MVP 두 스테이지에는 없음).
  범위는 13.5-15(380 ≤ R ≤ 480, 원거리 띠 최대 + 60 ≤ R).
- **일반 생성 자리**(v0.5.1): v0.5 의 "보이는 생성 후보 버림"(기획 2.4·10.7 v0.6)은 **뺐다**(기획 리뷰 (가) — 기획 v0.6.1 도 뺐다). 생성 띠는 늘 화면 밖이라 거기 선 적은 안개와 무관하게 안 보이고,
  위아래에서 오는 적은 화면 가장자리(270 < R − 40)에서 이미 시야 안이라 어디서 생기든 빛 속에서 들어온다 — 규칙의 실제 효과가 생성 분포를 양옆으로 미는 것뿐이었다.
  게다가 시야가 꺼진 월드에서 "보이면 버림" 이 후보 12개를 모두 버리는 뒤집힘(구현·검증 리뷰)과 R23 비율을 부풀리는 값이 따라왔다. 생성은 v0.4 그대로(띠·걸을 수 있음·여유 거리, 12번 → 먼 입구)다.
  나중에 비슷한 규칙(생성 후보를 시야로 거르기)을 다시 넣으면 질의는 `HiddenForSpawn(pos)` = `!Enabled || !IsVisible(pos)` 꼴로 둔다 — 꺼진 월드에서 아무것도 버리지 않는 쪽이 기본값이어야 한다(구현·검증 리뷰).
- `light_change` 이벤트는 바꿀 곳을 경로로 고른다: `{ "at": "11:30", "type": "light_change", "set": { "darkness": 0.7 } }`(스테이지 2). 받는 경로: `ambient`, `darkness`, `unit_min_light`, `hero_light.*`, `lights.<id>.*`.
  감독(WP4)이 `World.Lighting` 을 바꾸고 렌더(WP5)가 읽는다.
- 이벤트가 적 정의를 덮어쓰는 매개변수: `escort` 의 `escorts`(호위 수, 0 포함), `march` 의 방향·`straight`, `boss`/`miniboss` 의 `enrage`·`arrival`. 호위 수는 `SpawnContext.EscortCount` 로 넘기고(생성 훅이 읽음), 행진 지시·광폭화·등장 연출은 이벤트가 생성 직후 그 적에 직접 건다(6.6).
- 스테이지 음악은 스테이지 정의에 두지 않고 소리 연결 표의 `music.<스테이지 ID>`(6.15). 줄이 없는 스테이지는 앞 곡을 끄고 음악 없이 간다(숲길 `stage_forest` — 문지기 기사와 싸우는 동안만 `gate_knight_battle`·`gate_knight_unhelm`). v0.7: 같은 액트 안에서 방이 바뀌어도 곡을 이어 튼다(7.9).
- **`requires`**(v0.6, 6.17): 그 스테이지가 쓰는 헬파이어 묶음(지하실·둥지 `["hellfire"]`, MVP 두 스테이지는 비어 있음). 구간표·이벤트·보스·소환·분열·호위로 나오는 적의 `requires` 는 이 목록 안이어야 한다(13.5-20) —
  그래서 묶음이 없을 때 "구간표에서 몇 종만 빠지는" 일은 없고 스테이지가 통째로 꺼진다(기획 19.4). v0.7: 스테이지 선택 화면이 없어(8.1) 꺼진 액트는 `--stage`·`--room` 이 종료 코드 5 로 막고 타이틀 한 줄로만 알린다.
  **다음 액트 사슬**(v0.7 — v0.6.1 의 해금 사슬을 옮김): `requires` 가 빈 액트(기본)의 `next_act` 는 `requires` 가 빈 액트만 가리킨다(13.5-20 오류) — 헬파이어 없는 PC 에서 판이 계단에서 끊기지 않게.
  기본 액트의 방 맵 풀에 묶음 타일셋 맵이 있어도 오류(13.5-10 묶음판 귀속 — 맵 그림 → 그 맵을 풀에 둔 스테이지). 헬파이어 액트를 어디에 잇는지(계단 둘 / 따로 판)는 기획 열린 질문 38 — 계단 둘이면 `next_act` 를 목록으로 바꾼다(계약 변경).
- **안쪽 방과 생성**(v0.6, 기획 2.4·10.1): 일반 생성 자리 규칙은 그대로다(생성 띠·걸을 수 있음·여유 거리) — 방 안도 후보다. 갇힌 바닥 칸이 없으므로(13.5-5) 방 안에서 생긴 적은 문으로 나와 플로우 필드를 따라온다.
  포위 고리·`summon`·`telegraphed_blast` 지점은 4.10 의 길 거리 조건을 쓴다(벽 너머 방 안 자리 버림).
- **방 보급 `room_supply`**(v0.6.3, 기획 10.1·10.3·10.4·13.4 — v0.7: 시각은 보스 방의 t, 액트 1 10:40·12:40·13:40, 기준점은 그 보스 방 맵의 `supply_west`·`supply_east`. 작은 방에는 보급이 없다): `{ "at": "10:40", "type": "room_supply", "anchor": "supply_west", "pickup": "healing_potion" }` — 이벤트 부품(WP4). 그 시각에
  `World.Spawner.SpawnPickup(new PickupSpawn(정의, World.Resolved.Anchor(anchor), SupplyRoom: anchor))` 로 기준점 자리에 획득물 하나를 놓는다.
  같은 기준점에 **살아 있는 보급**(`World.Pickups` 중 `SupplyRoom == anchor`)이 있으면 생략한다(쌓이지 않음) — "안 주운 보급" 상태는 이 필드 하나이고 따로 표를 두지 않는다.
  씨앗을 쓰지 않는다(같은 시각·같은 자리). 보급은 수명·상한 정리에서 빠지고(WP3) 미니맵에 흰 점으로 늘 보인다(WP6 — 가 본 곳이 아니어도, 8.2). 주우면 WP3 가 틱 이벤트 `SupplyCollected(방 ID, 정의, 자리)` 를 낸다.
  매개변수 이름은 WP4 가 정하는 자리지만(위 "매개변수 이름") 13.5-19 의 방 보급 검사(WP7)가 읽으므로 `anchor`·`pickup` 으로 고정한다. 보급은 위협이 아니라 13.5-18 리듬 검사에 세지 않는다(기획 10.3).
- **방 체류 압박**(v0.6.3, 기획 10.1·열린 질문 30, 값 `rules.spawn.room_pressure` — 6.10): 감독(WP4, 2단계)이 틱마다 주인공 자리의 방 번호(`World.InnerRooms.IndexAt(Hero.Pos)`)로 `World.InnerRoomPresence` 의 `Current`·`EnteredTick` 을 고친다(바뀌면 `EnteredTick` = 지금 틱).
  `Current` 방이 `OneDoor` 이고 머문 시간이 `after` 초를 넘으면 그동안 일반 생성 무리 `every_nth` 번째마다 하나(감독의 무리 순번으로 셈 — 결정적)를 그 방 바닥 칸 중 주인공에서 `min_distance` px 이상인 걷기 칸에 등장 연출(2.4)로 낸다.
  후보 칸은 바닥 칸 목록에서 `World.Rng` 로 뽑고(`spawn.tries` 번), 다 실패하면 그 무리는 보통 자리에 낸다(조용히 버리지 않음). 방을 나오면 바로 멈춘다. `room_pressure` 가 없으면 끈다.
  누적(방마다 체류 틱·받은 피해·주운 보급)도 감독이 같은 자리에서 앞 틱의 `HeroDamaged`·`SupplyCollected` 로 센다 — 사람이 하는 판도 세어 판 끝 로그 `INNER_ROOMS`(9절)가 쓴다.
  v0.7: `RoomPresence` 는 `World` 수명이라 **방 하나(그 맵)** 의 누적이다. `ROOMS` 는 판 끝이 아니라 방이 끝날 때마다(`RunSession.Advance` 직전, 판의 마지막 방은 결과 때) 쓴다. 줄에 `act=`·`room=`(순번)·`map=` 을 더하고 기준점은 `anchor=` 로 옮긴다(9절).
  v0.7.1: 속성 이름을 `World.InnerRoomPresence`(`World.Rooms` → `World.InnerRooms`)로, 로그 이름을 `INNER_ROOMS` 로 바꿨다 — 판 단위 방(`World.Room`·`ROOM`)과 한 글자 차이였다(11.2). "판의 마지막 방은 결과 때" = `RunSession.Conclude`(3.6).

### 6.13 몬스터 늘리기 — 구조·시험·이번에 늘린 것 (사용자 요구 8)

새 그림을 그리지 않고 종류를 늘리는 길을 데이터 쪽에 네 겹으로 둔다(기획 8.1·19.5 "원작에 없는 것은 원작 재료로").

1. **원작 그림 묶음 + 원작 TRN 변종**: `sprites` + `variant`. 원작도 묶음 하나를 TRN 으로 네 종에 나눠 썼다(좀비 묶음 = 좀비·구울·썩은 시체·블랙 데스). 새 변종 = 가져오기 표 한 줄 + 그림 묶음 `variants` 한 칸.
2. **덧입힘 변형(`extends`)**: 색조·발광·알파·크기·수치·부품 일부. `behaviors_add`·`behaviors_patch` 로 부모 부품을 다시 적지 않는다. 몸 반경은 `base_radius × scale` 로 저절로 맞는다(6.5).
3. **부품 조합**: 일반 적 부품 13종 + 적 동작 7종(패턴·훅 안쪽)을 **어떤 적이든** 쓸 수 있다. 원거리 부품은 투사체 ID 를, 오라·함성은 버프 ID 를 받는다.
4. **등급 × 접두사**: 17종 × (일반/정예/우두머리) × 접두사 조합이 실행 중에 만들어진다. 접두사 제외 조건(6.7)이 어색한 조합을 막는다.

**MVP 17종(+분열체)과 중간 보스 5·보스 2** (기획 8.2·9.4·9.5 — v0.5.3: 중간 보스 2 → 5) — 새 부품은 두 곳뿐이다. v0.5.3 의 새 중간 보스 셋은 새 부품 없이 되고 패턴 조건 `clear_sight` 하나만 더한다(6.5).

| 적 | 그림 묶음 · 변종 / 덧입힘 | 정의 | 새 코드 |
|---|---|---|---|
| `skeleton` | `set_skelaxe` · `white` | 틀(`chase_melee`) | — |
| `zombie` | `set_zombie` · 원색 | 틀 | — |
| `skeleton_archer` | `set_skelbow` · `white` | `kite` + `shoot_projectile(pj_enemy_arrow)` | — |
| `fallen` | `set_falspear` · `fallent` | `chase_melee` + `panic_on_ally_death`, `spawn_group [4,6]` | **`panic_on_ally_death` 부품**(WP4) |
| `burning_dead` | `set_skelaxe` · 원색 + 발광 | `extends: skeleton` + `self_destruct` | — |
| `ghoul` | `set_zombie` · `bluered` | `charge` | — |
| `skeleton_captain` | `set_captain_remaster`, ×1.1 | `captain`(부하 `captain_thrall`) | — |
| `bloated_corpse` | `set_zombie` · `grey`, ×1.35 | `split_on_death(corpse_spawn)` | — |
| `fiend` | `set_bat` · `red` | `phase_through(alpha_over 1.0)` + `chase_melee`, `spawn_group [3,5]` | (`alpha_over` 매개변수 하나) |
| `burning_archer` | `set_skelbow` · 원색 + 발광 | `extends: skeleton_archer`, `pj_fire_arrow` | — |
| `goatman` | `set_goatmace` · 원색 | `chase_melee`, `spawn_group [2,3]` | — |
| `goatman_archer` | `set_goatbow` · 원색 | `kite` + `shoot_projectile` | — |
| `acid_beast` | `set_acid` · 원색 | `kite` + `shoot_projectile(pj_acid)` | **투사체 `on_end`**(WP3, 6.4) |
| `black_death` | `set_zombie` · `yellow` | `chase_melee` + `ground_hazard(on_death)` | — |
| `overlord` | `set_fat` · 원색 | `chase_melee` + `heavy_strike` + `war_cry(special)` | — |
| `mud_man` | `set_fat` · `blue`, ×1.15 | 패턴 `melee_slam` + 예고(6.5) | — |
| `fire_clan` | `set_goatmace` · `red` + 발광 | `charge`, `spawn_group [5,7]` | — |
| `corpse_spawn` | `set_zombie` · `grey`, ×0.65 | `chase_melee`(분열로만) | — |
| `rotfeast` / `steelmace` | `set_rotfeast_remaster` ×1.6 + `MordenFleshArt` 3D 몸 / `set_goatmace` · `bhsm` ×1.4 + 붉은 발광 | 중간 보스 패턴(기획 v0.3 의 썩은 거인·타락한 기사 대장 그대로). 모르덴은 2026-12-25에 온몸 그림과 패턴을 새로 만들었다(아래 "모르덴의 몸") | — |
| `blackash` | `set_blackash_remaster` ×1.5 + `IsellaFleshArt` 3D 몸 + 발광 | `kite` + 1페이즈 패턴 8, 2페이즈 7(기획 9.4). 2026-12-25에 패턴을, 2026-12-31에 몸을 새로 만들었다(아래 "이셀라의 몸") | `CinderDrop`·`CinderSnipe`, `points.line`·`stagger` |
| `deathspit` (v0.5.3) | `set_acid` · `bfds` ×1.5 | `ground_hazard(trigger: cooldown)` + 패턴 `projectile_spread(pj_acid)` 둘(사방 / 부채 `clear_sight`) | — |
| `baron_sludge` (v0.5.3) | `set_fat` · `bsm` ×1.5 | 패턴 `summon(mud_man)`·`melee_slam` + 예고, `split_on_death(mud_man)` | — |
| `skeleton_king` / `butcher` | `set_sking` · `genrl` / `set_fatc` · `genrl` ×1.3 | 보스 패턴·페이즈(6.5) | — |

- 기획 v0.3(설계 v0.2)의 `skeleton_mage`·`wraith`·`goatman_shaman`·`plague_zombie`·`fallen_knight`·`bone_brute`·`hell_goat`·`rotting_hulk`·`blood_king` 과 그 투사체는 없앤다(기획 8.2 "v0.3 에서 바뀐 것").
- **확장 후보(E, 기획 8.4)의 비용**: 대부분 "가져오기 표 한 줄 + 정의 1개". 새 부품이 필요한 것만: `scavenger`(`eat_corpse`), `hidden`·`counselor`(`blink`, 자리는 `PlacementResolver`),
  `gargoyle`(`stone_form`), `blood_knight`(`lifesteal` — 접두사 `vampiric` 과 공유, `HitLanded` 사용).
  멀리서 피해를 주는 새 부품(투사체·원거리 즉발·돌진류)은 시작 조건에 `EnemyCtx.SeenClearly` 를 넣는다(v0.5, 6.6 — 보이지 않는 곳에서 맞지 않음). 보스 패턴으로 겨누어 쏘면 `clear_sight`(v0.5.3).
- **헬파이어 몬스터의 비용**(v0.6, 기획 8.5·13.6): "가져오기 표 한 줄(`bundle: hellfire`) + 그림 묶음 정의 + 적 정의 1개(`requires: [hellfire]`) + 그 스테이지 가중치". hellfire.mpq 의 그림 묶음 24개에는 원작 TRN 이 없어 `variants` 는 `[""]` 뿐이고,
  예외로 diabdat 그림(`demskel\demskl`)을 빌리는 스컬윙은 diabdat `monsters\skelaxe\skelt.trn` 을 변종 `skelt` 로 단다(v0.6.1 — 같은 그림의 본 데몬은 원색. 조사 문서 확인),
  고유 셋(호크 데몬·디파일러·나크룰)은 diabdat 의 `monsters\monsters\genrl.trn` 을 변종으로 단다(표 항목은 `bundle: hellfire` 인데 TRN 경로만 diabdat — 찾는 순서 1.4 가 그대로 찾는다).
  기본 스테이지에 넣으면 13.5-20 오류다. 헬파이어 몬스터와 원작 투사체(`ms_*`·`ex_*`)의 연결은 아직 확인하지 않았다 — 그 스테이지를 만들 때 원본으로 본다.
- **중간 보스 늘리기의 비용**(v0.5.3, 기획 9.4 "고르는 기준" ②): 그림 묶음이 그 스테이지 목록에 이미 있는 원작 고유 몬스터면 "가져오기 표 `variants` 한 칸(고유 TRN `monsters\monsters\<이름>.trn`) + 그림 묶음 `variants` 한 칸 + 정의 1개 + `miniboss` 이벤트 한 줄 + 그 구간 줄임" 이다.
  쓰는 클립이 그 묶음 정의에 아직 없으면(이셀라·데스스핏의 `special`) 클립 한 줄과 소리 연결 `special` 한 줄이 더 든다(WP5·WP8).

**"새 적 = JSON 1개" 를 자동으로 확인하는 시험** (WP4, 10.1 `Enemies`)

- **적 정의 전수 연기 시험**(`Theory`, 실제 `Data/` 의 생성 가능한(`abstract` 아님) 적 전부 + `Fixtures/variants/`): 빈 맵에 무적 주인공과 150px 떨어뜨려 하나 생성 →
  10초(600틱) 동안 예외·NaN 없음 → 근접형은 주인공 쪽으로 움직였거나 피해 요청을 냈고, 원거리형은 거리 띠 안에서 투사체를 냈음 → HP 0 으로 만들면 죽음 훅이 돌고 저장소에서 빠지고 보석 1개.
  보스·중간 보스는 패턴 하나 이상이 실행됐는지를 본다. **새 적을 데이터에 넣으면 이 시험이 저절로 늘어난다.** 그림이 없어도 돈다(그림은 정의 값만 쓴다).
  v0.5.3: 빈 맵은 시야가 꺼진 시험 월드(`Enabled = false` — 질의 늘 참, 4.11)라 `clear_sight` 패턴도 돈다(이셀라는 150px 에서 띠 220 까지 물러난 뒤 부채를 쏜다).
- **코드 없는 변형 증거**: `tests/…/Fixtures/variants/ash_skeleton.json`(`extends: skeleton` + 색조 + `behaviors_add: [ground_hazard on_death]` + `behaviors_patch`)을 위 시험에 넣는다.
  이 파일을 바꾸면서 C# 을 고쳐야 했다면 구조가 깨진 것이다.
- `--preview enemies` 는 배치를 고정한다(9절): 적 정의마다 한 행(ID·변종, 방향 0·고정 프레임으로 걷기/공격/특수/죽음 칸 + 8방향을 도는 칸) → 같은 시각 캡처가 늘 같은 그림이라 정의를 고친 전후를 나란히 비교할 수 있다.
- 검증 규칙이 "그 적이 쓰는 클립(`attack`·`special`)이 그림 묶음에 있는가", "`event_frame` ≤ 그 클립 프레임 수", "`variant` 가 그림 묶음 `variants` 안에 있는가" 를 본다.
- 데이터 경고 두 개(6.14)가 "늘렸는데 화면에서 안 보이는" 경우를 잡는다: 어느 스테이지에서도 나오지 않는 적, 같은 스테이지에서 구별되지 않는 두 적(같은 묶음 + 같은 변종 + 비슷한 덧입힘).

### 6.14 정의 간 참조 검증 목록

| 규칙 | 내용 | 위치 |
|---|---|---|
| 13.5-1 | 종류 안 ID 유일, 모든 `DefRef` 존재(그림·그림 묶음·이펙트·투사체·버프·타일셋·맵·입구 `entry:`·기준점·몬스터·드롭 표·진화 재료·보스), 맵의 테두리·문·조각 이름이 타일셋에 있음, 적 `variant` ∈ 그림 묶음 `variants`. **v0.7.1**: 스테이지의 이벤트·점 빛이 가리키는 기준점·입구는 "그 스테이지 맵 하나" 가 아니라 13.5-23 ⑤ 의 **풀 전체** 규칙으로 본다 | Data (WP7) |
| 13.5-2 | 레벨 표 길이 = 최대 레벨, 키 = 패턴 `LevelKeys`, 단조성. `null` 은 `NullableKeys` 에서만 | **Data(발사 패턴 등록 여부 — `WeaponDef.Pattern` 의 `[PartType(FirePattern)]`) + WP3 검사기(레벨 키·단조성·null)** (WP1 코드) |
| 13.5-3 | 생성 구간이 0:00 부터 빈틈·겹침 없이, 가중치 합 > 0, `during: boss` 는 보스 있을 때만. **v0.7**: 구간은 t 이고 0:00 부터 **보스 방 t 시작**(보스 방이 없는 `slice` 판은 마지막 방 t 끝)까지 빈틈 없이 덮는다, `during: boss` 는 보스 방이 있을 때만 | Data |
| 13.5-4 | 배치가 M×M 안, 쓰는 메가타일이 모두 성질 표에 있음, **성질 표의 키 = 타일셋이 이름 붙인 번호**(13.5-12), 문 칸이 비어 있음, 놓은 조각이 테두리와 겹치지 않음(v0.6: `over_border` 놓기는 문 칸만 아니면 됨), 놓기마다 `at`·`line`·`grid` 중 하나, `grid` 칸 이름이 타일셋에 있음. 충돌 도형 묶음끼리·경계와 80px 이상 또는 붙음 | Map(WP1b 배치) + Nav/Validation (WP2) — **자원 없이 늘 돈다** |
| 13.5-5 | 길 검사: 반경 14(주인공 시작 → 모든 입구 진입점·도달 칸 — v0.6.1: 모든 직업의 `radius` ≤ 14 는 13.5-21 이 지킨다), `NavConst.FieldS`·`FieldM`(16·26)과 34(입구 진입점 → `center`, **v0.6: 그리고 모든 방 기준점 `room_*`** — v0.6.1: 반쯤 막힌 구역 기준점 포함, 6.11), 주인공이 설 수 있는 모든 칸에서 `S` 필드 시작점 ≥ 1. **v0.6 갇힌 바닥 칸(오류)**: 주인공 시작에서 반경 14 로 닿는 내비 칸(clearance ≥ 14, 8방향·코너 자르기 금지 채우기)을 구하고, 걷기 막힘이 없는 맵 안 하위 칸마다 "닿는 내비 칸 중심이 그 칸 마름모에서 14px 안에 있다"(주인공 몸이 그 칸에 걸칠 수 있다)가 아니면 `갇힌 바닥 칸 (tx,ty)` — 칸 목록을 메가타일로 묶어 한 줄씩. 자동으로 막힘 처리하지 않는다(그림과 충돌이 어긋남, 기획 10.1) | Nav/Validation (WP2) — 늘 돈다 |
| 13.5-6 | 입구 진입점·시작 위치의 clearance ≥ 38, 바깥 시작점은 맵 밖(바깥 마름모 밖), **v0.6: 입구 진입점에서 둘레가 아닌 걷기 막힘 도형(안쪽 방·짧은 벽·기둥·창살)까지 > 60px**(기획 10.1 "방은 진입점에서 60px 넘게") | Nav/Validation (WP2) — 늘 돈다 |
| 13.5-7 | **정의끼리**(늘): grid 시트 = 프레임 × 개수(+slack), atlas 는 방향·프레임 > 0·`origin` 이 칸 안, 클립 존재, `event_frame` ≤ 프레임 수. **실제 자원**(있을 때만): manifest 판, atlas 메타의 칸·방향·프레임 = 정의, 사각형이 페이지 안, PNG IHDR = 메타 페이지(변종마다), grid PNG = `sheet`, 맵 `arena.json` 의 `layout_hash` = 배치 | Data / Art (WP5) |
| 13.5-8 | 진화 재료 무기의 최대 레벨, 재료 패시브 존재 | Data |
| 13.5-9 | 패시브 키 ∈ `StatKey`, 접두사·버프 키 ∈ `EnemyStatKey` | Data |
| 13.5-10 | 정의가 가리키는 파일 이름(atlas 페이지 × 변종, 메타, grid PNG, 맵 `art` 폴더의 파일 — `arena.json`·`columns.*`·`minimap.png`·바닥 조각 이름 규칙(1.4)으로 계산한 `floor_*`, 소리·음악 파일, 소리 색인) ⊂ **가져오기 표가 만드는 이름 + `Table/exe.json`** — 자원 없이 돈다(기획 13.5-10). 두 쪽으로 나눈다: ① 표 → 이름 목록(`ImportTable`, 기본 분류) ② 정의 → 이름 추출과 대조(실제 `Data/` 를 WP7 로더로 읽으므로 `Integration`). **v0.6 묶음판**: ② 에서 정의 D(적·스테이지·직업·무기·음악 — 그림 묶음·소리·이펙트처럼 `requires` 가 없는 정의는 그것을 가리키는 D 들의 것으로)가 닿는 파일 이름의 묶음(`ImportTable.OutputBundles(arenas)`)이 기본이거나 D 의 `requires` 안. **v0.6.1 귀속 규칙**: 맵 그림(`art` 폴더의 파일) → 그 맵을 쓰는 스테이지 D(그래서 "스테이지 `requires` ⊇ 맵 타일셋 항목의 `bundle`" 이 여기서 서다). 소리 연결 표 줄 → `hero.<id>` 는 그 직업, `enemies.<id>` 는 그 적, `sprite_sets.<s>` 는 `s` 를 쓰는 적·직업들, `weapons.<w>` 는 그 무기, `music.<스테이지>` 는 그 줄이 가리키는 음악 정의(음악 D), `projectiles`·`effects`·`hazard_loops` 는 그것을 가리키는 D 들(없으면 기본), `ui`·`pickups`·`music.title` 은 기본. ② 의 "정의 → 이름(주인 D 포함)" 추출은 Core 함수 하나 `DefAssetNames.For(GameDefs, arenas) → (D, 파일)` 목록(WP7, D 가 없으면 기본 — v0.6.2)이고 시작 검사 ③ 의 교차 확인(1.4 끝)이 같은 함수를 쓴다 | 시험 `tests/…/Assets/` (WP0 작성, ② 는 통합 때 기본으로) |
| 13.5-11 | 아래 "추가(경고)" 의 구별 경고(기획 13.5-11) | Data |
| 13.5-12 | 성질 표의 키 = 타일셋이 이름 붙인 번호(`floor`·`borders`·`gates`·`pieces`, 번호 ≥ 0 — `ArenaLayout.ValidateTileset`), 성질·`sol`·`use` 글자가 8글자(`.wLWmxMX`, 6.11 — v0.5) 안, `sol_known_diffs`·`design_diffs` 원소의 메가타일이 성질 표에 있음, `why` 가 비면 오류, **v0.6: `marks` 의 번호가 이름 붙인 번호 안**, **v0.8 짝 표**(`mirror` — 6.11 "거울판"): 이름이 `pieces` 안·한 번만, 짝은 **최종** 성질이 전치(위-오른 ↔ 아래-왼)로 같고 `self` 는 자기 전치와 같음(v0.8.1: v0.8 의 "보정 칸도 짝에서 전치 자리" 는 없앰), **v0.8.1 자리 짝**: 둘레 `edge_nw` ↔ `edge_ne`·`edge_sw` ↔ `edge_se`·`corner_w` ↔ `corner_e`(`corner_n`·`corner_s` 는 자기 전치), 문 변 nw ↔ ne·sw ↔ se 의 `open`·`end_a`·`end_b` 가 전치로 같음, 맵 `mirror: true` 인데 짝 표에 없는 조각을 씀 | Map(WP1b `MapDataReader`, 글자 WP1c, `marks` WP1d, 짝 표 WP1f) — 늘 돈다 |
| 13.5-13 | 큰 피해 패턴·부품의 예고(6.5 판정, `rules.enemies.telegraph_required`): 예고 필수인데 없거나 `min_time` 보다 짧으면 **오류**, 무거운 근접 단일 대상의 타격 프레임까지 시간이 `heavy_melee_windup` 미만이면 **오류** | Data + 부품(WP4 매개변수 검사) |
| 13.5-14 | 정의 `scale` 이 0.65~1.6 밖, 또는 정의 `scale` × 받을 수 있는 가장 큰 등급 배율 > `rules.ranks.max_scale` 이면 경고(넘는 쪽은 생성 때 잘림, 6.5) | Data |
| 13.5-15 (v0.5) | 스테이지마다 주인공 빛 반경(= 시야 반경 — 정의 값과 그 스테이지 `light_change` 가 넣는 `hero_light.radius` 값 모두)이 **380 이상(기획 10.5-3 하한 — v0.5.1, 원거리 적이 없는 스테이지에도) 화면 가로 반폭(`ViewSize.X / 2` = 480) 이하**이고, **그 스테이지에 나오는 적**(구간 가중치·이벤트·소환·분열·호위 — v0.6.1: `StageReach.Enemies`, 아래 "나오는 적 계산") 중 `kite` 를 가진 적의 `range_band` 최대 + `rules.sight.edge` + `rules.sight.ranged_margin`(40 + 20 = 60) **이상**. 어기면 오류: `stage_catacombs: 빛 반경 360 < burning_archer 거리 유지 최대 340 + 60`. 주인공 빛(`hero_light`)이 없거나 반경 0 이하면 같은 오류다 — 그래서 `VisibilityField.Enabled` 가 거짓인 것은 맵 없는 시험 월드뿐이다(4.11) | Data(380·반폭) + WP4 검사기(`kite` 매개변수를 읽음) |
| 13.5-16 (v0.5.1) | **원본 유래 값의 출처 주석**(오류)(사용자 결정 B 의 조건, 1.4): JSON 주석은 로더가 버리므로 원문 문자열로 본다. `Data/tilesets/*.json` 의 `props`·`sol_known_diffs`, `Data/sprites/*.json` 의 `frame_time`·`event_frame`, 가져오기 표 `Table/tilesets.json` 의 `overlay` 가 있는 줄마다, 그 줄 끝 또는 그 줄을 담은 객체·배열을 여는 줄 끝에 `// 출처: 원본 확인` 또는 `// 출처: DevilutionX 참고` 가 있다(줄 단위 + 괄호 깊이 추적) | 시험 `Data/SourceCommentTests`(기본 분류, WP0a 작성 — 실제 `Data/`·가져오기 표 원문만 읽음) |
| 13.5-18 (v0.5.3, v0.7 고침) | **중간 보스 리듬**(경고, 기획 13.5-18 v0.8): 같은 액트의 정예 방끼리, 마지막 정예 방과 보스 방 사이에 일반 방이 1개 미만이면 경고, 정예 방들의 t 시작끼리 2:00 미만이면 경고(v0.6 의 "이벤트 시각끼리 2:00" 을 방으로). 정예 방이 쓰는 생성 구간 — v0.7.1: t 시작 하나가 아니라 **정예 방 전체 `[t 시작, to)` 에 걸치는 모든 구간** — 의 `max_alive`·`per_second` 중 하나라도 정예 방 바로 앞 구간보다 크면 경고(같으면 통과 — 액트 2 의 3:00 구간). 같은 액트의 중간 보스 둘(`rooms[].miniboss`)이 같은 그림 묶음(`sprites`)을 쓰면 경고. 자원 없이 늘 돈다 | WP4 검사기(`rooms`·`PartDef.At` 를 읽음 — 13.5-15 와 같은 자리) |
| 13.5-19 (v0.6) | **안쪽 방**(기획 13.5-19): 맵의 `open_center` 안 메가타일은 바닥 또는 `marks.pillar` 이고 기둥 ≤ 2(오류), `open_center` 가 맵 안·테두리 밖(오류). `marks.closed_door`·`arch` 번호를 놓은 놓기에 `decor_why` 가 없으면 경고. 방 기준점(`room_*`)마다 맵 안·그 칸 걷기 막힘 없음(오류). **v0.6.1 하위 칸 검사**(오류, 반경·격자 없이 성질만): ① **갇힌 바닥** — 걷기 막힘 없는 맵 안 하위 칸을 주인공 시작 칸에서 4이웃으로 채워 못 닿는 칸(띠·막힌 방), ② **하위 1칸 틈** — 걷기 막힘 없는 칸인데 좌우 둘 다 또는 위아래 둘 다 걷기 막힘(맵 밖 포함): 벽 맞물림 구멍·벽 두 겹 사이 띠·아치 틈(6.11 "벽 맞물림"). 칸 목록을 메가타일로 묶어 한 줄씩. `over_border` 의 막힘 줄어듦은 `Expand` 가 낸다(6.11). WP2 의 13.5-4(80px)·13.5-5(반경 14 격자)는 그 위의 정밀 검사로 남는다. **v0.6.3 방 영역**(오류): `room_*` 기준점마다 `room_areas` 하나, 키는 `room_*` 기준점, 맵 안·서로 겹치지 않음, 기준점이 영역 안, 방 바닥에서 영역 밖으로 이어지는 걷기 칸이 있음(문 0 = 오류, 6.11). **방 보급**(v0.6.3, 정의 검사 — 스테이지 + 맵): `room_supply` 의 `anchor` 가 그 스테이지 맵의 `room_*` 이고 `RoomFloor.OneDoor`, `pickup` 이 있는 획득물(오류). 자원 없이 늘 돈다 | Map(`ArenaLayout.ValidateRooms`, WP1d-구현 — 부르는 곳 `MapDataReader.Read`), 방 보급 검사 WP7 |
| 13.5-20 (v0.6) | **자원 묶음**(오류, 기획 13.5-20): `requires` 에 `hfvoice` 없음(원본 우선순위 전용, 1.4). 참조 덮기 — 스테이지가 내는 적(**`StageReach.Enemies`** — 구간·이벤트·보스·`summon`·분열·호위, v0.6.1), 직업의 시작 무기·특성 패시브가 가리키는 정의의 `requires` ⊆ 가리키는 쪽의 `requires`. 스테이지 음악(`music.<스테이지>`)은 `requires` 가 스테이지 것 밖이면 `fallback` 이 있어야 함. `rules.hero.class` 의 직업은 `requires` 가 빔(기본 직업). 음악 `fallback` 은 `requires` 가 비고 다시 `fallback` 이 없음. **v0.6.1 해금 사슬 → v0.7 다음 액트 사슬**: `requires` 가 빈 액트의 `next_act` 가 `requires` 가 비지 않은 액트를 가리키면 오류(6.12), `rooms[].miniboss`·`boss` 도 참조 덮기에 든다(`StageReach` 가 셈). 맵에는 `requires` 가 없다 — 맵 그림 묶음과 스테이지의 대조는 13.5-10 묶음판(v0.7: 맵 그림 → 그 맵을 `room_maps` 에 둔 스테이지들) | Data (WP7) + 13.5-10 시험(WP0) |
| 13.5-21 (v0.6) | **직업**(오류, 기획 13.5-21): 시작 무기 ≥ 1 이고 모두 그 직업이 고를 수 있음(`classes` 가 비었거나 그 직업 포함), 특성(v0.6.1: `traits` 의 패시브)은 `trait: true`·`max_level` 1·진화의 짝 패시브가 아니고 그 패시브의 `classes` 가 비었거나 그 직업 포함, **직업 `radius` ≤ 14**(v0.6.1 — 13.5-5 길 검사의 주인공 등급. 미리보기로 키우려면 길 검사 등급을 같이 올린다, 기획 13.5-21), `stats` 키 ∈ `StatKey`(형이 보장), 그림 묶음에 `idle`·`walk`·`cast_fire`·`cast_lightning`·`cast_magic`·`die` 클립, 시작 무기 중 `cast_clip: attack` 이 있으면 `attack` 클립, 시전 클립 `event_frame` ≤ 프레임 수(13.5-7 과 같은 자리), 직업 ID 마다 소리 연결 `hero.<id>` 가 있음(경고 — WP8 검사기) | Data (WP7), 소리 WP8 |
| 13.5-22 (v0.6.1) | **원작 방 DUN 칸 배열을 옮기지 않음**(오류, 기획 13.5-22, 사용자 결정 B): 원본이 있을 때 표 `audit_dun` 의 DUN 과 `Data/maps/*.json` 을 펼친 메가 격자에 4×4 창이 같은 곳(바닥·0 을 하나로 보고, 그 창의 바닥 아닌 칸 ≥ 8)이 있으면 실패. DUN 은 메모리에서만 읽음. **v0.7.1**: 맵이 본뜬 원작 방(맵 JSON 첫머리 주석 `// 본뜬 원작 방: bonecha1.dun, …`)은 모두 그 타일셋 항목의 `audit_dun` 에 있어야 한다 — 시험 `Data/SourceCommentTests` 가 원문으로 대조(자원 없이 늘 돎, WP0) | 도구 `audit`(WP0) — 원본이 없으면 건너뜀 표시 |
| 13.5-23 (v0.7) | **방 구조**(오류, 기획 13.5-23 — 자원 없이 늘 돈다). ① **순번 표**(Data, WP7): 일반 방 6~8개, 보스 방은 마지막 하나뿐, 1번 방은 일반 방, 일반 방 생존(`to − from`) 1:00~2:00, t 범위가 0:00 부터 빈틈·겹침 없이(보스 방은 `from` 만), 정예 방마다 `miniboss` 가 있고 그 적이 `rank: miniboss`, 보스 방 `boss` 가 `rank: boss` 이고 `boss` 이벤트의 적과 같음. `slice: true` 면 "일반 방 6~8"·"보스 방"·"빈틈" 셋을 끈다. v0.7.1: `number` 가 1부터 커지기만 함, `slice` 가 아니면 배열 자리 + 1 과 같음. ② **방 맵 풀**(Data, WP7): 순번 표에 있는 종류마다 맵 ≥ 1, 풀의 맵마다 `room_kinds` 가 그 종류를 담음, 보스 맵 하나. ③ **맵 쪽**(`ArenaLayout.ValidateRooms`, WP1e — `room_kinds` 가 빈 목록이 아닌 맵): 문 넷 이름·변·입구 넷·`center`·**입구가 같은 ID 문 앞**(v0.8.1 — `inside` 에서 가장 가까운 문 틈 칸이 같은 ID 문, 6.11 "방 맵"), 작은 방(N ≤ 36) 문 하나인 방 바닥 없음·진입점 150px 안 둘레 아닌 막힌 칸 없음(6.11 "방 맵"). 풀의 맵마다 13.5-4~6·19 는 그대로. **v0.7.1 문 틈 닿음**(Nav/Validation, WP2 — 반경 격자가 필요해 `ValidateRooms` 가 아님): 문 넷마다 나가는 자리 칸(`GateZones.Cells`) 중 하나 이상에 주인공 시작에서 반경 14 내비로 닿음(13.5-5 와 같은 "닿는 내비 칸 중심이 그 칸 마름모에서 14px 안"). 아니면 `문 틈에 못 닿음 gate_ne` — 문 틈 옆 끝 조각·`over_border` 벽이 틈을 좁히면 사람 판이 문 단계에서 멈춘다(봇은 `DOOR_SKIP` 으로 덮여 드러나지 않음). ④ **문 보상**(Data, WP7): 가중 > 0 인 보상 ≥ 2(출구 문 둘을 채움), `first_room` 있음, `rules.rooms.fallback_reward` 있음, 참조(물체 획득물 `kind: reward`·아이콘·축복 패시브) 존재, 축복 패시브는 `blessing: true` 이고 `trait` 아님. `rules.rooms` 의 `gates` 이름이 문 넷 안(v0.7 의 "`reward_anchor` 가 `center`" 는 v0.8 에 키와 함께 없앰). ⑤ **이벤트**(WP4 검사기, 13.5-18 자리): 모든 이벤트의 `At` 이 어느 방 범위 안이고 그 방 생존 안(정예 방은 `elite_spawn_cap` 안, 보스 방 제한 없음), `room_supply` 의 기준점이 그 방(보스 방) 맵의 `room_*`·`OneDoor`, `miniboss`·`boss` 이벤트가 그 정예·보스 방 t 시작에 있음. **v0.7.1**: 정예 방 범위의 `miniboss` 이벤트가 **정확히 하나**이고 그 `enemy` == `rooms[].miniboss`(다르면 정예 방 생존이 끝나지 않음 — 3.6), 보스 방 범위의 `boss` 이벤트도 정확히 하나. 이벤트가 가리키는 기준점(`toward`·`anchor`)이 그 t 가 든 방 종류 풀의 **모든 맵**에 있음, 점 빛 `at` 은 방 맵이 둘 이상인 액트에서 기준점 ID 만이고 그 기준점이 액트의 모든 방 맵에 있음(6.12). 들어온 문 바꾸기(v0.8.1 시작 문 기준 바꾸기 — v0.7.1 은 서로 바꾸기, 들어올 수 있는 문마다·v0.8.1: 거울판을 쓰는 맵이 그 방 풀에 있으면 거울판 이름으로도)를 했을 때 **바꾼 뒤 이벤트의 시작 문(`miniboss`·`boss`·`at_entry`) = 들어온 문이면 오류**(v0.8.1 — 바꾸는 규칙의 구현도 이 검사가 잡는다), 행진의 시작 문 = 목표 문이면 **오류**, 같은 방 시계·같은 문에 두 이벤트가 겹치면 **경고**. **v0.8**(기획 v0.8.1 13.5-23): ① 에 `floor` 규칙(모두 적거나 모두 안 적음, ≥ 1, 줄지 않음), ③ 을 **거울판에도**(`mirror: true` 맵은 `MapMirror.Of` 결과로 ③·13.5-4~6·19 를 한 번 더 — 문 틈 닿음 포함), ④ 에서 `reward_anchor` 조건을 빼고 "시작 칸 수 + `stairs` × (액트 수 − 1) ≤ 6"·`rules.level_up.temper` 가 `fillers` 안·성소 보상의 `pick_max_level` ≥ 1 을 더함, ⑤ 의 점 빛 조건에 "거울판이 있는 액트", **⑥ 방 이벤트 자리**(`RoomEvents.CheckPlacement`, WP1f 구현·WP4 등록 — 3.6 결정 5): 강적·포위가 방 시계 0:20 전 **오류**, 2번 방부터의 일반 방에 끝 0:45 안 절정 없음 **경고** | Data (WP7) + Map(WP1e·WP1f 거울판) + Nav(WP2, 문 틈 닿음) + WP4 검사기 |
| 소리 | 소리 연결 표의 대상(무기·투사체·이펙트·그림 묶음·적·획득물·스테이지·**직업**(v0.6)·**보상**(v0.7))과 소리 ID 가 있음, 분류가 `rules.audio` 에 있음, 소리 파일 ≥ 1 | Audio (WP8) |
| 추가(오류, v0.5) | 스테이지가 있는데 `rules.sight` 가 없음(6.10) | Data (WP7) |
| 추가(오류) | `extends` 순환·없는 부모, `abstract` 정의를 생성에 씀, 부품 `(종류, type)` 미등록, 부품 매개변수 검사, `*_patch` 의 없는 id, 클립·이벤트 프레임 범위, 큰 피해 패턴의 예고 필수(13.5-13), 참조 쪽 덮어쓰기는 색조·크기만, 부품 슬롯 > 12, 여러 틱 동작이 `actions` 마지막이 아님, `rules` 하위 키 중복, atlas 그림에 `sheet`·`color_key`·`slack` 속성, 쓰는 클립(`special`·`cast_*`)이 그림 묶음에 없음, `tilesets`·`maps` 에 `extends`·`*_add`·`*_patch` | Data + 부품 |
| 추가(경고) | flow 유닛 반경 > 26, 명시한 `radius` 가 `round(base_radius × scale)` 와 2 넘게 다름, 크기 범위(13.5-14), 사거리가 몸 반경 합 + `melee_reach_over_contact` 를 넘는 단일 대상 근접(6.5), **생성 가능한 적인데 어느 스테이지에서도 나오지 않음**, **같은 스테이지에 나오는 두 적이 같은 그림 묶음 + 같은 변종이고 색조 거리(RGB 유클리드) < 60, 크기 차 < 0.15, 알파·발광도 같음**, 소리 연결이 없는 그림 묶음을 쓰는 생성 가능한 적(소리 없는 적, WP8), **13.5-17 `include_bosses: true` 인 오라·함성·범위 버프**(v0.5.1 — MVP 데이터에는 없어야 함, 결정 C. WP4 매개변수 검사) | Data + 부품 |

- 13.5-15 의 "`kite` 를 가진 적" 은 등급과 상관없다 — v0.5.3 에 스테이지 1 이셀라(`kite` 최대 320 + 60 = 380 ≤ 420)가 든다. 13.5-13 예고 검사는 새 중간 보스의 불비(18, 예고 0.8s)·진흙 강타(반경 75 피해 26, 0.6s)도 본다.
- 구별 경고는 변종이 다르면 구별되는 것으로 본다(원작 TRN 은 색이 크게 다르다 — 기획 8.2). 기준값(60·0.15)은 설계 제안이고 최종 판정은 `--preview enemies` 캡처를 사람이 본다.
- v0.2 에서 "그림이 있을 때만" 이던 기하 검사(13.5-4~6)는 v0.3 에서 **늘 돈다**(충돌을 저장소 데이터로 만들므로, 4.2). 기획 13.5-4 의 "다각형이 없으면 건너뜀" 은 필요 없어졌다. `[해석]`
- (v0.6) **갇힌 바닥 칸**의 기준을 "반경 14 로 설 수 있는 칸" 이 아니라 "**주인공 몸이 걸칠 수 있는 바닥 칸**" 으로 둔 이유: 벽 두 겹 사이 하위 1칸 띠는 폭이 약 28.6px 라 띠 가운데 clearance 가 14 를 겨우 넘거나 못 넘는다 —
  "clearance ≥ 14 인데 못 닿는 칸" 만 보면 격자 표본 위치에 따라 띠를 놓칠 수 있다. 바닥 칸(그림이 바닥인 칸)을 기준으로 보면 띠는 늘 걸리고, 벽에 붙은 보통 바닥 칸은 몸이 걸쳐 통과한다(벽 옆 칸 중심의 벽까지 거리 ≈ 14.3px).
  시험(WP2, 합성 맵): 둘레 벽 바로 옆 메가에 안쪽 벽 줄을 둔 배치 → 갇힌 칸 오류, 같은 벽을 `over_border` 로 둘레에 겹친 배치와 하위 3칸 띄운 배치 → 통과(10.1 `Nav`).
- (v0.6) 13.5-20 의 참조 덮기는 "기본 내용이 묶음 내용을 가리키지 못한다" 보다 넓다 — 묶음 정의끼리도 `hellfire` 스테이지가 `hfmonk` 적을 내면 오류다. 그래서 `ContentAvailability` 는 스테이지·직업 자신의 `requires` 만 보면 된다(6.17).
- (v0.6.1) **나오는 적 계산 `StageReach`** — "스테이지에서 나올 수 있는 적" 을 함수 하나로 둔다. 13.5-15·13.5-20·"안 나오는 적" 경고·`TextureStore`·`SoundBank`·시작 검사 ③ 교차 확인이 모두 이것을 부른다(같은 닫힘 계산을 여러 벌 짜다 엇갈리는 일 막기 — 소환으로만 나오는 헬파이어 적을 놓치면 R30 이 다시 생긴다).

```csharp
// Core Data/Registry/StageReach.cs (계약 WP1d-형, 구현·시험 WP1d-구현, 그 뒤 소유 WP4)
public static class StageReach
{
    public static IReadOnlyList<EnemyDef> Enemies(StageDef stage, GameDefs defs);   // ID 서수 순, 결정적
}
// Defs/PartDef.cs: PartDef 에 `IReadOnlyList<DefRef<EnemyDef>> ReferencedEnemies { get; init; } = []` — 그 부품 매개변수 안의 모든 DefRef<EnemyDef>.
//   로더(WP7)가 매개변수의 DefRef 를 채우는 연결 단계에서 같이 모은다(매개변수 형을 몰라도 됨 — 부품을 만드는 묶음은 코드를 더하지 않는다).
```

  계산: 시작 집합 = 구간 `weights` 의 적 + 이벤트 부품(`PartKind.StageEvent`)의 `ReferencedEnemies`(보스·중간 보스·행진·고리·호위 대장 등) + (v0.7) 순번 표의 `miniboss`·`boss`. 그 뒤 고정점까지 — 집합의 각 적이 가진 모든 부품(행동·패턴·페이즈·훅·죽음 훅)의 `ReferencedEnemies`(`summon`·`split_on_death`·호위 등)를 더한다.
  시험(WP1d-구현, 합성 정의): 소환으로만 나오는 적·분열체의 분열체·페이즈 패턴의 소환이 들어감, 고리가 있어도 끝남, 같은 입력 같은 순서.

- (v0.6.1) **하위 칸 검사(13.5-19 ①②)와 13.5-5 의 관계**: ①② 는 반경·격자 없이 성질 글자만 보므로 WP1d-구현이 `ArenaLayout` 에 넣고 WP0a 의 실제 맵이 WP2 를 기다리지 않고 통과를 확인한다(v0.6 의 "시제품 길 검사를 다시 돌림" 대신).
  ① 은 4이웃이라 하위 1칸 띠도 끝이 막혔으면 잡고, 띠 끝이 열린 경우는 ② 가 잡는다. 13.5-5 의 반경 14 갇힌 칸·13.5-4 의 80px 는 WP2 가 실제 충돌 도형으로 다시 본다(정밀 검사).

### 6.15 소리 데이터 `sounds`, `music`, `sound_bindings`, `rules.audio` (v0.3, WP8)

```json
// Data/audio/sounds.json
{
  "sounds": [
    { "id": "snd_cbolt",       "files": ["d1/sound/sfx/misc/cbolt.wav"], "category": "weapon_fire" },
    { "id": "snd_zombie_hit",  "files": ["d1/sound/monsters/zombie/zombieh1.wav", "d1/sound/monsters/zombie/zombieh2.wav"],
      "category": "monster_hit", "pitch_jitter": 0.05 },
    { "id": "snd_hero_hurt",   "files": ["d1/sound/sfx/sorceror/mage69.wav", "d1/sound/sfx/sorceror/mage69b.wav"],
      "category": "hero" },
    { "id": "snd_hero_death",  "files": ["d1/sound/sfx/sorceror/mage71.wav"], "category": "hero" },   // 기획 4.0: mage71 은 죽음, sfx/misc/dead.wav(전사)는 안 씀
    { "id": "snd_gem",         "files": ["d1/sound/sfx/items/invgrab.wav"], "category": "pickup", "volume": 0.4, "min_interval": 0.06 },
    { "id": "snd_wallloop",    "files": ["d1/sound/sfx/misc/wallloop.wav"], "category": "ambient", "loop": true }
  ],
  "music": [
    { "id": "mus_title",     "file": "own/sound/ossuary_title.wav", "volume": 1.8 },
    { "id": "mus_cathedral", "file": "own/sound/ossuary_cathedral.wav", "fade_in": 0.5 },
    { "id": "mus_morden",    "file": "own/sound/ossuary_morden.wav" },
    { "id": "mus_isella",    "file": "own/sound/ossuary_isella.wav" },
    { "id": "mus_catacombs", "file": "d1/sound/music/dlvlb.wav" },
    // (헬파이어 스테이지 단계 예, v0.6) 묶음이 없으면 fallback 곡
    { "id": "mus_crypt", "file": "d1/sound/music/dlvlf.wav", "requires": ["hfmusic"], "fallback": "mus_cathedral" }
  ]
}

// Data/audio/bindings.json — 무엇이 일어나면 어느 소리를 내나
{
  "sound_bindings": {
    "weapons":      { "magic_missile": { "fire": "snd_cbolt" }, "firebolt": { "fire": "snd_fbolt" }, "fireball": { "fire": "snd_fireball" } },
    "projectiles":  { "pj_enemy_arrow": { "fire": "snd_bfire" }, "pj_acid": { "fire": "snd_acids" } },
    "effects":      { "fx_fire_explosion": "snd_firimp", "fx_bolt_hit": "snd_elecimp", "fx_acid_pool": "snd_puddle" },
    "hazard_loops": { "fx_hellfire_pool": "snd_wallloop" },
    "sprite_sets":  { "set_zombie": { "attack": "snd_zombie_attack", "hit": "snd_zombie_hit", "death": "snd_zombie_death", "special": "snd_zombie_special" } },
    "enemies":      { "skeleton_king": { "voice": "snd_arken_arrival", "phase_voice": "snd_arken_phase" } },
    // 체력·마나·회복 물약과 방 보상 엘릭서는 생성 시 코르크 소리, 낙하 시 물소리, 착지 시 유리병 소리를 공유한다. 먼저 주우면 남은 단계는 생략한다.
    "pickups":      { "gold": { "collect": "snd_gold" },
                      "healing_potion": { "collect": "snd_invpot", "drop": "snd_flippot", "fall": "snd_potion_fall", "land": "snd_potion_land" },
                      "obj_tome": { "drop": "snd_tome_rise", "land": "snd_tome_land" } },
    "hero":         { "sorcerer": { "hurt": "snd_hero_hurt", "death": "snd_hero_death" } },     // v0.6: 키 = 직업 ID(6.16)
    "ui":           { "menu_move": "snd_titlemov", "menu_select": "snd_titlslct", "level_up": "snd_magic", "chest_open": "snd_chest",
                      "door_open": "snd_dooropen", "potion_drink": "snd_drink" },   // v0.7: 출구 문 열림(sfx\items\dooropen.wav — 원작 문 소리, 기획 12.7). v0.9(WP1g): room_clear 는 걸지 않는다(기획 12.7 v0.8 — 방 정리는 소리 없이), belt_potion → potion_drink
    "rewards":      { "reward_tome": { "collect": "snd_invbook", "open": "snd_readbook" }, "reward_chest": { "collect": "snd_chest" },
                      "reward_potion": { "collect": "snd_invpot" }, "shrine_enchanted": { "collect": "snd_magic" }, "shrine_fascinating": { "collect": "snd_magic", "open": "snd_magic" },
                      "shrine_gloomy": { "collect": "snd_magic" } },   // v0.7: 키 = 보상 ID(6.18). open = 보상 창이 열릴 때. v0.8: 성소 셋(reward_shrine 없앰), ui.belt_potion = 허리띠 저절로 마심(CueKind.BeltPotion)
    "music":        { "title": "mus_title", "stage_cathedral": "mus_cathedral", "stage_catacombs": "mus_catacombs", "morden_battle": "mus_morden", "isella_battle": "mus_isella", "arken_arrival": "mus_arken_battle", "arken_phase": "mus_arken_ruin" }
  }
}

// Data/rules/audio.json — rules 하위 키 audio (WP8 파일, 6.1 규칙대로 다른 묶음과 겹치지 않음)
{
  "rules": { "audio": {
    "voices": 24, "same_sound": 3, "min_interval": 0.05, "monster_hit_interval": 0.12,
    "monster_death": { "voices": 3, "same_kind_interval": 0.16 },   // 같은 종 = 같은 음원(해골류는 하나로 센다)
    "crowd": { "free": 2, "step": 0.11, "floor": 0.55, "fade": 0.45 },   // 2026-12-28, 몬스터가 맞고 죽는 소리가 몰린 만큼 뒤의 것을 여리게(SoundMixer.Crowded)
    "offscreen_margin": 100, "pan": 0.5,
    "defaults": { "master": 0.8, "sfx": 0.8, "music": 0.6, "voice": 0.8 },
    "music_fade": 0.5, "voice_duck": { "to": 0.5, "time": 2.0 }, "pause_music": 0.5,
    "mix": { "ceiling": 0.7, "max_cut": 9, "release": 0.3, "music_yield": 0.35, "loop_fade": 0.12 },   // 2026-12-22, 7.9 "합 조절"
    "reverb": { "level": 0.3, "decay": 1.4, "high_decay": 0.6 },   // 2026-12-22, 7.9 "방 잔향"
    "categories": [
      { "id": "boss_voice",  "volume": 1.0, "yield": 0.0, "send": 0.0,  "offscreen": true },
      { "id": "hero",        "volume": 1.0, "yield": 0.2, "send": 0.35, "offscreen": true },
      { "id": "ui",          "volume": 0.7, "yield": 0.2, "send": 0.0,  "offscreen": true },
      { "id": "boss",        "volume": 1.2, "yield": 0.25, "send": 0.6,  "offscreen": true },
      { "id": "weapon_fire", "volume": 0.6, "yield": 0.6, "send": 0.45, "offscreen": true },
      { "id": "weapon_hit",  "volume": 0.5, "yield": 0.8, "send": 0.6,  "offscreen": false },
      { "id": "monster",     "volume": 0.5, "yield": 0.8, "send": 0.6,  "offscreen": false },
      { "id": "monster_hit", "volume": 0.5, "yield": 1.0, "send": 0.5,  "offscreen": false },
      { "id": "pickup",      "volume": 0.4, "yield": 0.8, "send": 0.2,  "offscreen": true },
      { "id": "ambient",     "volume": 0.6, "yield": 0.8, "send": 0.6,  "offscreen": true } ] } }
}
```

- **소리 ID 를 각 정의에 두지 않고 연결 표 한 곳에 둔다**(기획 12.7·13.1 은 "소리 ID 는 정의에 두고 가리킨다" 였다). `[해석]` 이유:
  ① 시뮬레이션(Core `Sim/`)이 소리를 전혀 모르게 된다 — 신호(`CueEvent`, 7.9)는 "무엇이 일어났나" 만 싣는다.
  ② 소리 데이터와 연결을 WP8 하나가 맡아 무기(WP3)·적(WP4)·이펙트(WP5) 데이터 파일을 고치지 않는다(파일 소유, 11.3). 소리 단계(기획 14.1 의 2단계)가 다른 묶음을 기다리지 않는다.
  ③ 새 적은 그림 묶음이 같으면 소리도 저절로 따라온다(연결 키 = 그림 묶음). 새 그림 묶음에 소리 연결이 없으면 경고(6.14)가 잡는다.
- `sounds[]`: `files`(여럿이면 무작위 — 게임 쪽 난수, 시뮬레이션 난수와 따로), `category`(`rules.audio.categories` 의 ID — 우선순위는 목록 순서, 앞이 높음 = 기획 12.7 순서),
  `volume`(분류 배율에 곱함), `max_instances`(기본 `same_sound`), `min_interval`(기본 `rules.audio.min_interval`), `pitch_jitter`(± 비율), `offscreen`(분류 값 덮어쓰기), `loop`, `hear_radius`(들리는 거리), `hazard_fade_out`(장판 종료 전 음량을 줄이는 시간, 초), `soften_clicks`(녹음에 박힌 짧은 '딱' 소리를 읽을 때 누름 — 7.9 `ClickSoftener`).
- `music[]`: `file`, `loop`(기본 true), `volume`(기본 1, 0 초과 4 이하 — 설정 음량에 곱하고 1 에서 자른다). 기획 12.7 의 곡 목록. v0.6: `requires`(6.17)·`fallback`(음악 ID — `requires` 묶음이 없으면 대신 트는 곡, 기획 19.4: 지하실 → `dlvla`, 둥지 → `dlvlc`).
  음악은 그림과 달리 묶음이 없어도 그 스테이지를 끄지 않는다 — 스테이지의 `requires` 에 `hfmusic` 을 넣지 않고 음악 정의에만 둔다. 고르기는 게임 쪽(WP8 `MusicPlayer`)이라 시뮬레이션과 무관하다.
- **주인공 소리**(v0.6, 기획 4.5·12.7): `hero` 의 키는 **직업 ID** 다(v0.5 는 객체 하나). `AudioSystem` 이 `World.HeroClass.Id` 로 고른다. 소리 정의는 직업 단계에 `snd_<직업>_hurt`·`_death`
  (전사 파일 철자 `warior69`·`wario69b`·`warior71` 섞임, 수도사 `monk69`·`69b`·`71` — `72` 없음, 기획 4.5. 번호는 들어 보고 확정 — 기획 열린 질문 29).
- 연결 키의 대상은 그 종류의 정의 ID 다. `sprite_sets` 의 소리를 적 정의가 덮어쓰려면 `enemies.<id>.{attack,hit,death,special}`. 보스·중간 보스(정의 `rank`)가 낸 몬스터 소리는 분류를 `boss` 로 올린다(기획 12.7 "보스·중간 보스 소리").
  v0.5.3: 새 중간 보스는 그림 묶음이 같아 소리가 저절로 따라온다. 다만 `special` 을 처음 쓰는 묶음(`set_skelbow` — 이셀라 해골 일으키기, `set_acid` — 데스스핏 산성 분출)은 `sprite_sets.<묶음>.special` 한 줄과 그 WAV(`monsters\skelbow\sklbws*.wav`·`monsters\acid\acids*.wav`)를 가져오기 소리 표에 더한다. 중간 보스에는 등장 대사(`voice`)가 없다(기획 12.7).
- 파일 이름은 가져오기 출력(1.4: 원작 경로를 소문자로 `d1/sound/` 아래에 그대로)이다. 13.5-10 시험이 표와 맞춘다.
- (v0.7, 기획 11.4·12.7) 문 보상 소리: 계약 `SoundBindingsDef.Rewards`(보상 ID → `RewardSoundsDef(Collect, Open)`), 신호 `CueKind.RewardCollected`(Subject = `RewardDef`)·`DoorsOpened`·`RoomCleared`(3.6). 13.5-10 귀속: `rewards.<id>` 줄 → 그 보상(묶음이 없으면 기본).
  새 WAV 는 `sfx\items\dooropen.wav`·`invbook.wav`·`readbook.wav` 셋(가져오기 소리 표, WP0). `chest`·`magic`·`invpot` 은 이미 있다.
- 소리 길이는 정의에 적지 않고 가져오기 출력 `d1/sound/index.json`(Core `Assets/SoundIndex`: 파일마다 표본 수·표본율·채널)에서 읽는다. 무음에서도 읽는다(7.9 고르기).
- 정의 형(`SoundDef`, `MusicDef`, `SoundBindingsDef`, `AudioRulesDef`)은 Core `Defs/`(데이터 모양, 계약 WP1b)이고, 검사기·고르기 규칙은 Core `Audio/`(WP8), 재생은 게임 `Audio/`(WP8). `Sim/` 은 어느 것도 쓰지 않는다.

### 6.16 직업 `hero_classes` (v0.6, 사용자 결정 K, 기획 4.5·13.1)

MVP 는 마법사 하나지만 주인공을 **처음부터 직업 정의로** 만든다. 직업을 더할 때 늘어나는 것은 정의 파일·그림 묶음·가져오기 표 줄·소리 연결 줄뿐이고, 계약(형·월드·소리 키·저장 모양)은 그대로다.

```json
// Data/heroes/sorcerer.json (WP3) — 직업마다 파일 하나
{ "hero_classes": [
    { "id": "sorcerer", "name": "마법사", "description": "마법 무기의 쿨다운이 조금 짧다",
      "sprites": "set_sorcerer", "radius": 14,
      "stats": {},                                         // rules.hero.stats 를 키별로 덮어씀(기획 4.1 기본값 = 마법사 값이라 비어 있음)
      "start_weapons": ["magic_missile"],
      "traits": ["trait_arcane_affinity"] } ] }                // v0.6.1: 특성 = 패시브 정의 ID(아래 passives.json)

// Data/passives.json 에 더함 (WP3) — 특성 패시브. 아이콘은 직업 단계(WP9)에 WP5 가 단다(MVP 는 HUD 에 특성 아이콘을 그리지 않음)
{ "passives": [
    { "id": "trait_arcane_affinity", "name": "마력 친화",          // 설명 문구는 패시브 카드처럼 per_level 에서 만든다(쿨다운 감소 +5%)
      "trait": true, "max_level": 1, "per_level": { "cooldown_pct": 0.05 }, "classes": ["sorcerer"] } ] }

// (직업 단계 예) Data/heroes/monk.json
{ "hero_classes": [
    { "id": "monk", "name": "수도사", "description": "…", "sprites": "set_monk", "radius": 14,
      "stats": { "max_hp": 115, "move_speed": 100 }, "start_weapons": ["staff_sweep"],
      "traits": ["trait_discipline"],                     // 패시브 trait_discipline: per_level { "regen": 0.2 }, trait, classes ["monk"]
      "requires": ["hfmonk"] } ] }
```

```csharp
// Core Defs/HeroDefs.cs (계약, WP1d)
public sealed record HeroClassDef : IDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public IconDef? Icon { get; init; }                                   // 직업 고르기 카드(직업 단계). 없으면 서기 그림 첫 프레임
    public required DefRef<SpriteSetDef> Sprites { get; init; }           // idle·walk·cast_*·die(+ attack) — 13.5-21
    public float Radius { get; init; } = 14f;
    public IReadOnlyDictionary<StatKey, float> Stats { get; init; } = new Dictionary<StatKey, float>();   // 덮어쓰기
    public required IReadOnlyList<DefRef<WeaponDef>> StartWeapons { get; init; }
    public IReadOnlyList<DefRef<PassiveDef>> Traits { get; init; } = [];   // v0.6.1: 특성 = 레벨 없고 슬롯을 안 쓰는 패시브(v0.6 의 HeroTraitDef 를 대신함)
    public IReadOnlyList<ContentBundle> Requires { get; init; } = [];
}
// WeaponDefs.cs (v0.6.1, 기본값 있는 칸 더하기)
//   PassiveDef:   bool Trait(`trait`, 기본 false — 참이면 레벨업·상자 후보에 안 나오고 직업 특성으로만 붙음),
//                 IReadOnlyList<DefRef<HeroClassDef>> Classes(`classes`, 기본 빈 = 모든 직업 — 직업 전용 패시브)
//   EvolutionDef: IReadOnlyList<DefRef<HeroClassDef>> Classes(기본 빈 = 모두 — 직업 전용 진화)
// RulesDefs.cs: HeroRulesDef 에서 Sprites·Radius·StartWeapons 를 빼고 `required DefRef<HeroClassDef> Class` 를 더함. Stats(기본값)·InvulnAfterHit·CrowdSlow 는 그대로
// World.cs:     public World(GameDefs defs, ulong seed, StageDef? stage = null, HeroClassDef? heroClass = null)
//               public HeroClassDef? HeroClass { get; }   // heroClass ?? defs.Rules.Hero?.Class.Def. 맵·규칙 없는 시험 월드는 null
//               Hero.Radius = HeroClass?.Radius ?? 14
```

- **고른 직업이 들어오는 길**: 앱(WP6·WP7)이 `--hero` → 저장의 마지막 직업 → `rules.hero.class` 순으로 정하고, `ContentAvailability`(6.17)로 꺼진 직업이면 기본 직업으로 바꾼다(`--hero` 로 꺼진 직업을 고르면 시작하지 않음 — 9절).
  그 정의를 `World` 생성자에 넘긴다. 시뮬레이션은 묶음을 모른다. 같은 씨앗·스테이지·직업이면 같은 결과다(3.4 — 첫 로그 줄과 `RESULT` 에 `hero=<id>`).
- **주인공 만들기**(WP3 `HeroSetup`): 능력치 = `rules.hero.stats` → `HeroClass.Stats` 로 키별 덮어쓰기 → 특성 패시브(`Traits`, 1레벨 `per_level`·`on_acquire`)를 더함 → 고른 패시브(4.1 적용 규칙). 시작 무기 = `HeroClass.StartWeapons`(Lv1).
  그림 = `HeroClass.Sprites`(시전 클립은 `cast_clip` 으로, 5.3). 특성은 슬롯을 쓰지 않고 레벨이 없다 — HUD 지속 효과 줄에 아이콘 하나(직업 단계, WP6. 아이콘 그림은 WP5 가 그때 단다 — 원작 exe PNG 나 주문 아이콘).
- **특성을 패시브로 둔 이유**(v0.6.1, 기획 리뷰): 직업 단계에서 특성 둘 이상·`on_acquire`·직업 전용 패시브·진화를 원해도 직업 형을 고치지 않는다. 능력치 키로 안 되는 특성(피격 반격·이동 중 막기 같은 효과)이 필요해지면
  그것은 **패시브 일반의 확장**(패시브 효과 부품)이라 직업 계약 밖이다(R31 남는 위험). `trait` 패시브는 레벨업·상자·`--passives` 후보에서 빠진다(WP3, 6.9).
- **시전 길이·발동 프레임**은 직업 정의가 아니라 그 직업 그림 묶음의 시전 클립(`frames`·`event_frame`, 출처 주석)이다(6.3) — 그림 맞춤 값이고 규칙이 쓰지 않는다(기획 4.5 "시전 그림은 보여 주기만"). `[해석]`
- **무기는 직업 공통 목록**이다. 직업 전용 무기만 무기 정의의 `classes` 로 묶는다(6.8 — v0.6.1: 패시브·진화도 같은 `classes`). 레벨업 후보·진화·상자는 `classes` 와 6.17 의 묶음 조건으로 거른다(WP3).
- **소리**는 직업 정의에 두지 않는다 — `sound_bindings.hero.<직업 ID>`(6.15).
- **직업 고르기 화면·근접 무기 `melee_arc`·전사·도적·수도사 데이터**는 직업 단계(WP9, 11.1)다. MVP 의 WP1d·WP3 은 형·로딩·주인공 만들기·`sorcerer` 한 파일까지.

### 6.17 자원 묶음 `requires`·`ContentAvailability` (v0.6, 사용자 결정 H, 기획 19.4)

```csharp
// Core Defs/ContentBundle.cs (계약, WP1d)
public enum ContentBundle : byte { Hellfire, Hfmonk, Hfmusic, Hfvoice }     // JSON: "hellfire" "hfmonk" "hfmusic" "hfvoice"
public static class ContentBundles { public static string MpqName(ContentBundle b); }   // "hellfire.mpq" …
// 정의에 더하는 칸(모두 기본 빈 목록): EnemyDef.Requires, StageDef.Requires, HeroClassDef.Requires, WeaponDef.Requires, MusicDef.Requires (+ MusicDef.Fallback: DefRef<MusicDef>?)

// Core Assets/ContentAvailability.cs (계약·구현 WP1d)
public sealed class ContentAvailability
{
    public static ContentAvailability All { get; }                         // 시험·자원 없이 도는 경로
    public static ContentAvailability From(AssetManifest manifest);        // skipped_bundles 에 없는 묶음 = 있음
    public bool Has(ContentBundle b);
    public IReadOnlyList<ContentBundle> Missing(IReadOnlyList<ContentBundle> requires);   // 빈 목록 = 켜짐
    public IReadOnlyList<ContentBundle> MissingFor(StageDef s);            // = Missing(s.Requires)  (13.5-20 이 적·무기를 덮어 줌)
    public IReadOnlyList<ContentBundle> MissingFor(HeroClassDef c);
    public DisabledContent Disabled(GameDefs defs);                        // v0.6.1(v0.6 의 DisabledInDefs 를 대신함): 꺼진 스테이지·직업과 그 묶음
    public ManifestSkippedBundle? Skipped(ContentBundle b);                // v0.6.1: 건너뛴 이유(없음·--skip-bundles·열 수 없음·판 다름) — 타이틀 한 줄의 앞말. All 이면 늘 null
}
public sealed record DisabledContent(IReadOnlyList<StageDef> Stages, IReadOnlyList<HeroClassDef> Heroes, IReadOnlyList<ContentBundle> Bundles)
{
    public bool Any => Stages.Count > 0 || Heroes.Count > 0;              // 타이틀 한 줄·ASSETS disabled= 는 이것이 참일 때만(음악만 대체되면 거짓)
}
```

- **꺼짐 단위는 스테이지·직업**이다(기획 19.4 "그 정의를 쓰는 스테이지·직업이 통째로 꺼진다"). 적·무기·음악은 스테이지·직업을 거쳐서만 쓰이고 13.5-20 이 `requires` 를 위로 덮게 하므로, 스테이지·직업 자신의 `requires` 만 보면 된다.
  음악은 꺼지지 않고 `fallback` 으로 바뀐다(6.15). 그래서 `hfmusic` 만 없으면 `Disabled(defs).Any` 가 거짓이고 타이틀 한 줄도 없다 — 로그 `AUDIO music=… fallback=…` 만 남는다(v0.6.1).
- **시뮬레이션은 묶음을 모른다**: `Sim/` 은 `ContentAvailability` 를 쓰지 않는다(소스 문자열 시험, 10.1 `Sim`). 레벨업 후보도 PC 의 묶음이 아니라 **정의**로 거른다 — 무기 `requires ⊆ 스테이지 requires ∪ 직업 requires`(6.8).
  그래서 같은 씨앗·스테이지·직업이면 헬파이어 MPQ 유무와 상관없이 결과가 같고(기획 19.4 "결정성"), 꺼진 스테이지·직업은 애초에 시작되지 않는다.
- **쓰는 곳**: 시작 검사 ③ "꺼짐"(WP7, 1.4 끝), 타이틀 한 줄(WP6, 8.1 — v0.7: 스테이지 카드는 스테이지 선택 화면과 함께 없앰), 직업 고르기 카드(WP9), 음악 대체(WP8), `--hero`·`--stage`·`--room` 이 꺼진 것을 고르면 종료 코드 5 와 이유(WP7, 9절).
  (v0.7) 판 중간에 꺼진 액트로 넘어가는 일은 13.5-20 다음 액트 사슬 규칙이 막는다(기본 액트 → 기본 액트만).
  시험·`--validate-data` 는 `All` 을 쓴다(자원 없이 모든 정의를 검사).
- 카드 문구의 MPQ 이름은 `ContentBundles.MpqName` 이 만든다: `헬파이어 자원 필요(hellfire.mpq)`(기획 12.5). 타이틀 한 줄의 앞말은 `Skipped(b).Reason` 으로 "없음" / "읽지 못함" 을 가른다(1.4 끝, v0.6.1).

### 6.18 문 보상 `rewards` (v0.7, 사용자 결정 R, 기획 11.4·13.1)

```json
// Data/rewards.json (WP3) — v0.8(기획 v0.8.1 11.4 다시 짬): 문 보상은 레벨업 창에 없는 것을 준다
{ "rewards": [
    { "id": "reward_tome",   "name": "마법서",         "kind": "weapon_cards",  "object": "obj_tome",   "icon": { "sprite": "obj_book_icon" },
      "cards": { "owned_weapon": 100, "new_weapon": 100 }, "skip": { "heal": 10 } },                       // 건너뛰기 = 체력 10(레벨업 건너뛰기와 같음)
    { "id": "reward_chest",  "name": "보물 상자",      "kind": "weapon_bundle", "object": "obj_chest",  "icon": { "sprite": "obj_chest_icon" },
      "bundle": { "weapon_levels": 1, "belt_potions": 1, "gold": [30, 60] } },                              // 고르지 않음: 무작위 무기 +1(없으면 단련) + 허리띠 1 + 금화 × gold_scale
    { "id": "reward_potion", "name": "완전 회복 물약", "kind": "belt_potions",  "object": "obj_potion", "icon": { "sprite": "obj_potion_icon" }, "belt_potions": 2 },
    { "id": "shrine_enchanted",   "name": "마법에 걸린 성소", "kind": "shrine", "object": "obj_shrine",       "icon": { "sprite": "obj_shrine_icon" },
      "shrine": { "all_weapons": 1, "random_weapon": -1 } },                                                // 모두 +1, 그중 무작위 하나는 대신 −1(Lv1 은 안 맞음, 진화 빼고)
    { "id": "shrine_fascinating", "name": "피의 서약", "kind": "shrine", "object": "obj_shrine_fascinating", "icon": { "sprite": "blood_oath_icon" },
      "shrine": { "pick_weapon": 2, "pick_max_level": 7, "stats": { "max_hp_pct": -0.10 } } },              // 획득 즉시 최대 체력 −10%, 선택 창에서 주문 하나 최대 +2레벨
    { "id": "shrine_gloomy",      "name": "음산한 성소",     "kind": "shrine", "object": "obj_shrine_dark",  "icon": { "sprite": "obj_shrine_dark_icon" },
      "shrine": { "stats": { "armor": 2, "damage_pct": -0.05 } } } ] }                                      // 방어 +2, 대가 피해 −5%. 어두운 그림(색조 0.6)은 그림 정의 쪽(WP5)
// 피의 서약은 기존 보상·물체 ID를 유지한다. obj_shrine_fascinating의 floor는 전용 아틀라스 blood_oath를 쓴다.
// 금서는 마법서처럼 튀어 올랐다가 바닥에 펼쳐진 채 남는다. 생성음과 착지음은 마법서와 같다.
// glow.light는 전용 발광 맵 blood_oath_light를 쓴다. 빛기둥 없이 한쪽 책장에 피로 그린 성배 문양이 맥동한다.
// 나머지 보상 물체도 kind는 reward, magnet은 false다.
//   (원작 물체 그림 검증 전까지 exe PNG·코드 그림이 정식 대체 — 기획 v0.8.1 11.4·열린 질문 32)
```

```csharp
// Core Defs/RewardDefs.cs (계약 WP1e → v0.8 WP1f)
public enum RewardKind : byte { WeaponCards, WeaponBundle, BeltPotions, Shrine }   // JSON weapon_cards / weapon_bundle / belt_potions / shrine (v0.7 의 blessing_cards·level_up·full_heal 없앰)
// v0.9(WP1g — 6.19·11.1 #1): BeltPotions 없앰, HealNextRoom(heal_next_room — 회복 문)·Merchant(merchant) 더함, Object null 허용(그 둘만)·Merchant·Drop 칸, BeltPotions 칸 → Bundle.Potions
public sealed record RewardDef : IDef
{
    public required string Id { get; init; }   public string Name { get; init; } = "";
    public required RewardKind Kind { get; init; }
    public required DefRef<PickupDef> Object { get; init; }      // 방 안 물체(kind: reward 획득물)
    public IconDef? Icon { get; init; }                           // 문 위 아이콘(48px)·HUD 방 줄
    public RewardCardsDef? Cards { get; init; }                   // weapon_cards: 후보 가중(owned_weapon·new_weapon)
    public RewardSkipDef? Skip { get; init; }                     // 창의 건너뛰기 = 회복(heal, 체력 값). v0.8: gold 없앰
    public RewardBundleDef? Bundle { get; init; }                 // weapon_bundle
    public int BeltPotions { get; init; }                         // belt_potions: 허리띠에 넣는 수(차 있으면 그 자리에서 마심)
    public ShrineDef? Shrine { get; init; }                       // shrine
    public IReadOnlyList<ContentBundle> Requires { get; init; } = [];
}
public sealed record RewardBundleDef { public int WeaponLevels { get; init; } = 1; public int BeltPotions { get; init; } public int[]? Gold { get; init; } }   // Gold [최소, 최대] × 액트 gold_scale
public sealed record ShrineDef
{
    public int AllWeapons { get; init; }        // 진화 아닌 가진 무기 모두 +n(만렙은 안 오름)
    public int RandomWeapon { get; init; }      // 0 이 아니면 그중 무작위 하나는 AllWeapons 대신 이 값(Lv1 무기는 고르지 않음, 방 난수 Drop)
    public int PickWeapon { get; init; }        // 0 이 아니면 고른 무기 하나 +n — 창(LevelUpOffer.Source = Shrine), 후보 = PickMaxLevel 이하 진화 아닌 무기
    public int PickMaxLevel { get; init; }
    public IReadOnlyDictionary<StatKey, float> Stats { get; init; } = new Dictionary<StatKey, float>();   // 판 끝까지(짐 Mods)
}
// GameDefs.Rewards(DefTable<RewardDef>), Kinds 에 "rewards". 종류마다 필요한 칸이 없거나 다른 종류의 칸이 있으면 로딩 오류(13.5-23 ④)
```

- **정예 상자 보상**(기획 `reward_elite`)은 정의를 두지 않는다 — 중간 보스·보스가 떨군 정예 상자(드롭 표 `dt_miniboss`, 6.9)를 `RoomFlow` 가 `GatesExit` 로 묶는다(3.6). 같은 일을 두 곳에서 정하지 않게. `[해석]`
  v0.8: 정예·보스 방에는 여기에 **덤 보상**(그 방으로 들어온 문의 보상 — `RoomState.Reward`)이 더해진다. 둘 다 보상 자리 줄에 놓인다(3.6 "보상 자리").
- **성소는 종류마다 한 판에 한 번**: 받은 성소 ID 는 짐 `Shrines` 에 쌓이고 `RewardAvailable` 이 거른다(같은 판에 두 번 오면 음산한 성소 방어가 돌 피부와 합쳐 7 을 넘는다 — 기획 6절).
- **`GatesExit` 를 다는 곳 둘**(v0.7.1): 문 보상 물체는 `SpawnPickup` 이 `PickupSpawn.Reward != null` 이면 만들 때 단다(WP3), 정예 상자는 `Reward` 시작 때 `RoomFlow` 가 단다(이번 틱에 생긴 상자 포함). 그 밖의 획득물은 달지 않는다.
- **받는 길**(WP3, `Pickups` 단계 — v0.8): 보상 물체를 주우면 `Kind` 마다 — `WeaponCards` → 보상 대기 +1(`IProgression.PendingRewards`, 창은 레벨업 오버레이 재사용 — 8.1, `Source = Tome`),
  `WeaponBundle` → 진화 아니고 만렙 아닌 가진 무기 중 무작위 하나 +`WeaponLevels`(방 난수 `Drop`, 없으면 `단련`) + 허리띠 `BeltPotions`(단계 2 부터 데이터) + 금화 `Gold × gold_scale`,
  `BeltPotions` → 허리띠에 넣고 넘치는 만큼은 그 자리에서 마심(체력 전부), `Shrine` → `AllWeapons`·`RandomWeapon` 바로 적용 + `Stats` 를 짐 `Mods` 에 + ID 를 `Shrines` 에, `PickWeapon` 이 있으면 보상 대기 +1(`Source = Shrine`, 고른 무기 +`PickWeapon`). 신호 `RewardCollected`.
  v0.7 의 `LevelUp`("큰 영혼석" — 레벨업 1회)·`FullHeal`(줍는 순간 전부 회복)·`BlessingCards` 는 없앴다(기획 v0.8.1 11.4 — 레벨업 창과 같거나, 위험이 지난 뒤에 오던 것).
- **보상 물체는 상태와 상관없이 늘 집힌다**(v0.7.1, 물약 포함 — 획득물 체력 물약의 "체력이 가득이면 안 집힘"(기획 11.1)은 `kind: reward` 에 쓰지 않는다. 쓰면 체력이 가득일 때 문이 영영 안 열린다).
  **0장 보상**(v0.8): 줍는 순간 그 보상이 줄 카드가 0장이면(문을 연 뒤 레벨업으로 무기 칸이 차고 모두 만렙, 피의 서약에 Lv7 이하 무기가 없음) 대기를 만들지 않고 **`단련`**(`rules.level_up.temper`)으로 바로 처리한다 — 거르기(`RewardAvailable`)는 문을 열 때 한 번뿐이라(3.6) 그 사이 바뀐 상태를 여기서 받는다.
  (v0.7.1 은 그 보상의 `skip` 금화 25 — 금화는 MVP 에 쓸 곳이 없다, 기획 v0.8.1 26.) 그래서 보상 창은 늘 카드 ≥ 1장으로 열리고 자동 조작이 0장 창에서 멈추지 않는다(9절).
- **거르기** `RewardAvailable`(WP3, 문을 열 때 한 번 — 3.6): 마법서 = 줄 무기 카드 ≥ 1, 물약 = 허리띠가 차지 않음, 성소 = 짐 `Shrines` 에 없음 + (`RandomWeapon` 이면 진화 아닌 무기 ≥ 2, `PickWeapon` 이면 `PickMaxLevel` 이하 진화 아닌 무기 ≥ 1), 보물 상자 = 늘 참. v0.7 의 `skip_when_hp_at_least` 는 없앴다.
- **보상 창 계약**(WP1e 형, WP3 구현 — `Sim/Contracts/Progression.cs`):

```csharp
public enum OfferSource : byte { LevelUp, Tome, Shrine }      // v0.8: Shrine = 피의 서약에서 강화할 주문을 고르는 창(축복 창 아님)
public sealed record LevelUpOffer(int Level, IReadOnlyList<LevelUpCard> Cards, int RerollsLeft, OfferSource Source = OfferSource.LevelUp);
// IProgression 에 더함
int PendingRewards { get; }
LevelUpOffer RewardOffer();            // 대기 중인 마법서·피의 서약 창(Source = Tome·Shrine). 카드 = 무기만
void ChooseReward(int index); void RerollReward(); void SkipReward();   // 재추첨은 레벨업과 같은 수를 나눠 씀(기획 4.4). 건너뛰기 = RewardDef.Skip(체력)
bool RewardAvailable(RewardDef reward); // 문 열기 거르기(3.6, 위 "거르기")
int PicksLeft { get; }                 // v0.8: 빌드에 남은 칸 레벨(열린 칸마다 (최대 − 지금), 빈 칸은 최대) — 0 이면 만렙. ROOM 로그 picks_left
// ChoiceKind 에 Reward. EndTick 의 대기 순서 = LevelUp → Chest → Reward
```

- 대기 순서를 레벨업 → 상자 → 보상으로 둔 이유: 끌어당긴 보석이 만든 레벨업과 정예 상자 진화를 먼저 끝내야 마법서 카드가 지금 칸 상태로 만들어진다. 출구 문은 셋이 다 비어야 열린다(3.6 `Reward` 줄).
- **허리띠**(v0.8, 기획 v0.8.1 11.4 — 계약 `Hero.Belt`(int, 공통 조각 — HUD 가 읽음)·`rules.hero.belt`, 구현 WP3): 체력이 최대 × `threshold` 아래로 내려가는 순간 하나를 저절로 마신다(전부 회복, `cooldown` 초에 한 번 — 버튼 없음). 짐 `Belt` 로 방·액트 사이에 이어진다.
  (v0.9) 허리띠는 기획 v0.9.1(사용자 결정 V9)에서 **물약 칸**으로 바뀌었다 — 저절로 마심·`Hero.Belt`·`rules.hero.belt` 를 없애고 `Drink` 명령·서서히 회복으로(6.19 "물약 칸", WP1g). 이 줄은 v0.8 기록이다.
- 소리는 정의에 두지 않고 `sound_bindings.rewards.<id>`(6.15). 문 위 표시·방 안 물체 그리기는 7.11.

### 6.19 장비·상인·물약 칸 `items`·`affixes`·`merchants`·`rules.equipment`·`rules.hero.potions` (v0.9, 기획 v0.9.1 11.4~11.7·12.1·12.8·33·34)

기획서 v0.9(33절, 사용자 결정 V1~V5)와 v0.9.1(34절, V6~V12)이 판 안의 **장비·금화·상인·물약 칸**을 더했다. 모두 판 수명 상태라 짐(`HeroCarry`)·계단 저장(`RunSnapshot`)에 들어가고(3.6 "판 수명 상태는 짐·`RunState` 에만"),
고르기·굴림은 판 씨앗에서 나온 난수 흐름으로 정해 같은 씨앗·같은 명령이면 같은 물건·같은 값이다. 계약은 WP1g(11.1)가 형과 순수 로직까지 한 번에 낸다.

**정의 — 기본 아이템·접사**(`Data/items/bases.json`, `Data/items/affixes.json` — 기획 11.6 표 그대로)

```csharp
// Core Defs/ItemDefs.cs (v0.9 — 계약 WP1g)
public enum EquipKind : byte { Head, Body, Shield, Staff, Ring }                 // JSON head / body / shield / staff / ring
public enum EquipSlot : byte { Head, Body, Shield, Staff, Ring1, Ring2 }          // 칸 여섯(기획 11.6 — 목걸이 없음). HUD 장비 줄 순서와 같다
public enum ArmorWeight : byte { None, Light, Medium, Heavy }                     // JSON - / light / medium / heavy (v0.9.1 V6 — 지팡이·반지는 None)
public sealed record ItemBaseDef : IDef
{
    public required string Id { get; init; }   public string Name { get; init; } = "";   // 원작 영어 이름 그대로(기획 11.6 "이름")
    public required EquipKind Kind { get; init; }
    public ArmorWeight Weight { get; init; }                                      // 방어구만. 이동 감소는 rules.equipment.weight_move 에서(정의에 이동을 따로 적지 않음)
    public IReadOnlyDictionary<StatKey, float> Stats { get; init; } = new Dictionary<StatKey, float>();   // 기본 능력치 — 굴리지 않음
    public required int Price { get; init; }
    public IReadOnlyList<int> Acts { get; init; } = [1, 2];                        // 나오는 액트 번호
    public bool AlwaysMagic { get; init; }                                        // 반지(기획: 늘 마법)
    public SpriteRef? Icon { get; init; }                                         // 인벤토리 그림 objcurs 프레임(가져오기 전 코드 그림 — 6.3 대체 규칙)
    public SpriteRef? Floor { get; init; }                                        // 바닥 그림 items\*(장비 드롭은 E — 지금은 읽기만)
    public IReadOnlyList<ContentBundle> Requires { get; init; } = [];
}
public sealed record AffixDef : IDef
{
    public required string Id { get; init; }   public required string Name { get; init; }
    public required bool Prefix { get; init; }                                    // 거짓 = 접미사
    public required IReadOnlyList<EquipKind> Kinds { get; init; }                 // 붙는 칸 종류
    public required StatKey Stat { get; init; }
    public required float Min { get; init; }   public required float Max { get; init; }   public float Step { get; init; } = 1;   // v0.9.1 V7: 범위 굴림 — Min == Max 면 고정
    public required int Price { get; init; }                                      // 범위 가운데의 값
    public int Stage { get; init; } = 1;                                          // 1 = 두 액트, 2 = 액트 2 만
}
// GameDefs.ItemBases·Affixes(DefTable), Kinds 에 "items"·"affixes"
```

**장비 인스턴스**(굴린 결과 — 정의 ID + 굴린 값. 짐·저장·상인 카드가 같은 형을 쓴다)

```csharp
// Core Sim/Items/EquipItem.cs (v0.9 — 계약 WP1g)
public readonly record struct RolledAffix(string Id, float Value);
public sealed record EquipItem(string BaseId, RolledAffix? Prefix, RolledAffix? Suffix, int Price)   // Price = 굴림 반영 값(사는 순간 그대로)
{
    public bool Magic => Prefix is not null || Suffix is not null;
}
public static class ItemRoller   // 순수 함수 — WP1g 가 본문과 시험까지
{
    // 마법 확률(액트별) → 접사 수(하나 1-two_affix / 둘) → 접사(그 칸·그 액트 단계 중 균등, 하나면 접두사·접미사 반반) → 값(단계 균등) → 값 = Price + Σ affix.Price × (0.75 + 0.5 × 위치), 5 단위 반올림
    public static EquipItem Roll(ItemBaseDef b, int act, EquipmentRulesDef rules, GameDefs defs, ref DetRng rng);
    public static EquipItem RollMagic(ItemBaseDef b, int act, EquipmentRulesDef rules, GameDefs defs, ref DetRng rng, IReadOnlySet<string> avoidAffixes);  // 반지 둘 = 서로 다른 접사
}
```

- **난수 수 고정**: `Roll` 은 마법 여부·접사 수·접사 고르기·값 굴림마다 **늘 같은 수**의 난수를 뽑는다(쓰지 않는 갈래도 뽑아 버림 — 3.6 "뽑기 단계마다 난수 개수 고정" 과 같은 규칙). 정의 표에 접사를 더해도 다른 카드의 굴림이 밀리지 않게, 카드마다 흐름을 따로 낸다(아래 "상인 물건").
- **능력치 합산**: 장비 능력치는 4.1 능력치 키 합산의 한 출처(`StatSources.Equipment`)다 — 절댓값 키 더하기, `_pct` 같은 키끼리 더해 한 번 곱하기. **방어 상한 15**(v0.9.1 — 기획 v0.9.2 열린 질문 52 답, v0.9 는 10)·**무게 이동 하한 −15%**·쿨다운 상한 60% 는 모든 출처를 합친 **뒤** 자른다(`rules.equipment.armor_cap`·`weight_move_floor`).
  무게 이동은 끼운 방어구마다 `rules.equipment.weight_move[칸 종류][무게]` 를 `move_pct` 에 더한다. 최대 체력이 바뀌는 순간 지금 체력 = `max(1, 지금 + 오른 만큼)` 을 새 최대에서 자른다(기획 11.6).
- **칸끼리 막지 않는다**(v0.9.1 — 기획 v0.9.2 열린 질문 53 답): 끼우기는 그 칸만 바꾸고 다른 칸을 비우지 않는다 — 지팡이(`Staff`)와 방패(`Shield`)를 함께 든다(원작 양손 규칙 없음). 그래서 상인 카드에 "빠지는 것" 줄이 없고, `ShopCard` 에 빠지는 칸 자리를 두지 않는다.

**규칙 데이터**(`Data/rules/equipment.json` → `rules.equipment`, `rules.hero.potions`, `rules.rooms.rewards`)

```jsonc
// rules.equipment (v0.9 — 기획 11.6·11.7 첫 값)
{ "magic_chance": [0.35, 0.60],                // 액트 1·2
  "two_affix_chance": 0.25,                    // v0.9.1 V7
  "price_roll": [0.75, 0.5], "price_round": 5,
  "armor_cap": 15,                             // v0.9.1 — 기획 v0.9.2(10 에서 올림)
  "weight_move": { "body": { "light": 0, "medium": -0.05, "heavy": -0.10 }, "head": { "light": 0, "medium": -0.02, "heavy": -0.04 }, "shield": { "light": 0, "medium": -0.02, "heavy": -0.04 } },
  "weight_move_floor": -0.15,
  "reroll_price": 30, "reroll_step": 30 }
// rules.hero.potions (v0.9.1 V9 — v0.8 의 rules.hero.belt 를 바꿈: slots·threshold·cooldown 없앰)
{ "slots": 2, "slots_max": 5, "heal_pct": 0.40, "durations": [3.0, 2.0, 1.2], "bot_threshold": 0.35 }
// rules.rooms.rewards (v0.9 — 문 보상 뽑기의 값. 6.18)
{ "heal_skip_at_least": 0.75, "heal_guarantee_below": 0.40, "heal_low_hp": 0.50, "heal_low_hp_weight": 30,
  "heal_amount": 0.5,                          // v0.9.3 — 기획 v0.9.4: 회복 문이 채우는 양 = 최대 체력 × 이 값(최대를 넘지 않음)
  "merchant_first_room": 3, "merchant_per_act": 2, "merchant_guarantee_room": [4, 5], "merchant_met_other": 1.5,
  "healer_boost": 1.5, "healer_boost_below": 0.50 }
```

**상인 정의**(`Data/merchants/<id>.json` — 그리스월드·아드리아·페핀)

```csharp
// Core Defs/MerchantDefs.cs (v0.9 — 계약 WP1g)
public enum MerchantStock : byte { Equipment, Potions }                      // 그리스월드·아드리아 = Equipment, 페핀 = Potions(v0.9.1 V11)
public sealed record MerchantDef : IDef
{
    public required string Id { get; init; }   public required string Name { get; init; }   // 그리스월드·아드리아·페핀
    public required MerchantStock Stock { get; init; }
    public IReadOnlyList<EquipKind> Kinds { get; init; } = [];                  // Equipment: 카드 칸 종류 목록(그리스월드 head·body·shield, 아드리아 staff·ring·ring)
    public IReadOnlyList<PotionUpgradeDef> Upgrades { get; init; } = [];        // Potions: 물약 주머니·빠른 물약·물약 채우기
    public bool Rerollable { get; init; } = true;                               // 페핀 거짓
    public required DefRef<SpriteSetDef> Sprite { get; init; }                  // 원작 towners 그림(서기 반복) — 문 위 아이콘·창 머리·방 안 상인
    public string? GreetSound { get; init; }                                    // 소리 연결 키(6.15)
}
public enum PotionUpgrade : byte { Slots, Speed, Refill }
public sealed record PotionUpgradeDef { public required PotionUpgrade Kind { get; init; } public IReadOnlyList<int> Prices { get; init; } = []; public int PerSlot { get; init; } }  // Refill = 빈 칸 × PerSlot
```

**상인 방 상태와 구매 명령**

```csharp
// Core Sim/Contracts/ShopState.cs (v0.9 — 계약 WP1g, 방 수명 → RoomState.Shop)
public enum ShopCardKind : byte { Equip, Potion }
public sealed record ShopCard(ShopCardKind Kind, EquipItem? Item, PotionUpgrade Upgrade, int Price, bool Bought);
public sealed class ShopState
{
    public required string MerchantId { get; init; }
    public List<ShopCard> Cards { get; } = [];
    public int Rerolls { get; set; }                       // 이 방에서 누른 다시 굴리기 수(값 = reroll_price + reroll_step × Rerolls)
    public bool Open { get; set; }                         // 창이 열려 있음(시간 멈춤 — 레벨업 창과 같은 멈춤)
    public bool Visited { get; set; }                      // 한 번이라도 닫았음 = 보상 받음(문이 열림)
    public int RingPending { get; set; } = -1;             // 반지 둘이 찬 채 반지를 고른 카드 번호 — 창이 "바꿀 반지" 둘로 바뀜
}
// IProgression 옆에 IShop(WP3): ShopState? Shop { get; }  void Buy(int card); void Reroll(); void Leave(); void ReplaceRing(int ring);
// OfferSource 에 Merchant 를 더하지 않는다 — 상인 창은 LevelUpOffer 가 아니라 ShopState 를 그린다(화면 모양만 같다, 기획 12.8)
```

- **물건을 정하는 때**: 상인 방(다음 방 보상이 `merchant`)에 **들어오는 틱**(`RunSession.Advance` ⑤ 새 `World` 직후, 정리 전)에 `ShopState` 를 만든다. 난수는 **상인 전용 흐름** `DetRng.For(seed, act, room, "shop", rerolls, card)` — 방 난수(`Drop`·`Spawn`)를 하나도 소비하지 않아 상인 방이든 아니든 적·드롭이 같다.
  다시 굴리기는 같은 식에 `rerolls` 만 바꿔 **사지 않은 카드만** 새로 굴린다(산 카드는 자리를 지킴). 같은 씨앗·같은 누른 수면 같은 결과.
- **명령**: `CommandButtons` 에 **`Drink = 1 << 10`**(아래 물약) 하나만 더한다. 상인 카드는 셋(기획 v0.9.1 — v0.9 의 아드리아 넷째 칸 허리띠 물약이 페핀으로 감)이라 `Choice1~3` 으로 된다.
  창이 열려 있는 동안 `Choice1~3` = `Buy`(또는 `RingPending` 이면 `ReplaceRing`), `Reroll` = 다시 굴리기, `Skip` = 떠나기. 선택 입력 잠금 0.4s 는 레벨업 창과 같은 자리(`rules.level_up.input_lock`)에서. 모두 판 명령이라 재생·자동 조작·사람이 같은 길이다.
- **열고 닫기**: 상인(정리 뒤 보상 자리에 놓인 물체 — `RewardKind.Merchant`)에 닿으면 `Open = true`. `Leave` = `Open = false; Visited = true`(→ 보상 받음 신호 = 문이 열림, 3.6 "집어야 문이 열린다"). 문 단계에 다시 닿으면 다시 연다.
- **금화**: 지갑은 짐 `HeroCarry.Gold`(판 안 쓸 금화)이고, `RunStats.Gold`(얻은 금화 — 결과 화면·누적)는 그대로 늘기만 한다. 쓴 금화 `RunStats.GoldSpent`(새 멤버). `Buy` 는 `Gold ≥ Price` 일 때만, 모자라면 아무 일 없음 + `CueKind.ShopDenied`.

**물약 칸과 서서히 회복**(v0.9.1 V9 — v0.8 의 허리띠 저절로 마심을 바꿈)

- 상태: 짐 `HeroCarry.Potions`(가진 수)·`PotionSlotsLevel`(0 → 칸 = `slots` + 단계, 상한 `slots_max`)·`PotionSpeedLevel`(`durations` 의 번호). 마시는 중 회복은 `Hero.Heal`(`HealOverTime` — 남은 틱·틱당 양) 하나.
- **마시기**: `CommandButtons.Drink` 가 들어온 틱에 (창 없음 ∧ 회복 중 아님 ∧ `Potions > 0` ∧ 체력 < 최대)이면 `Potions -= 1`, `Heal = (ticks = round(durations[lv] × 60), total = max_hp × heal_pct)`. 아니면 `CueKind.PotionDenied`.
  회복은 `HeroSystem` 차례에서 틱마다 `total / ticks`(마지막 틱에 나머지 — 합이 정확히 `total`), 최대 체력에서 자른다. 피해로 끊기지 않는다. 판 시간이 멈추면(창·넘김) 같이 멈춘다(틱이 돌지 않으므로 따로 할 일 없음).
- **줍기**: `healing_potion`(`PickupDef.Effect = potion_stack`)은 `Potions < 칸` 일 때만 집힌다(가득이면 그대로 남음 — 6.9 집기 조건). 마력 폭주는 지금처럼 닿는 순간.
- **계단 저장**: 계단 문을 나가는 틱(`Suspend` 의 ①)에 남은 회복을 바로 채우고 `Heal` 을 비운다 — 짐에 회복 중 상태를 넣지 않는다(기획 11.5).
- **없앰**: `rules.hero.belt`·`HeroCarry.Belt`·`RewardDef.BeltPotions`·`RewardBundleDef.BeltPotions`·`CueKind.BeltPotion`, WP3 의 30% 저절로 마심 경로. 새 `CueKind.PotionDrink`·`PotionDenied`·`ShopOpen`·`ShopBuy`·`ShopDenied`.
- **자동 조작**(WP4): 체력 < `bot_threshold` ∧ 회복 중 아님 ∧ `Potions > 0` → 그 틱 명령에 `Drink`. 상인 창 규칙은 기획 12.8(살 수 있는 카드 중 최대 체력·방어 차이 최대 하나, 페핀은 채우기 → 주머니 → 빠른 물약).

**회복 문**(v0.9 V1 — `RewardKind.HealNextRoom`)

- 방 안 물체가 없다(`RewardDef.Object` = null 허용, 이 종류만). 그 문으로 나가는 틱에 `RunState.HealOnEnter = true`, `RunSession.Advance` 가 새 방을 만든 뒤 **들어옴 단계 첫 틱**(넘김 어둠이 걷힌 틱 — `RoomFlow` 가 `Phase == Enter` 로 바꾼 첫 틱)에 체력 += 최대 체력 × `rules.rooms.rewards.heal_amount`(0.5 — 최대를 넘지 않음, 값은 0~1 로 자름), `HealOnEnter = false`, `CueKind.HealOnEnter`.
  (v0.9.3, 기획 v0.9.4) v0.9 는 "체력 = 최대"(전부)였다 — 2026-11-12 사용자 결정으로 최대 체력의 절반으로 줄였다. 빠짐 75%·보장 40% 문턱은 그대로.
- 정예·보스 방 앞 문의 덤이면 그 방에 들어올 때 회복이고, 그 방 정리 뒤 보상 자리에는 정예 상자만 놓인다. 계단 문은 보상이 없으므로 `Suspend` 때 `HealOnEnter` 는 늘 거짓이다(스냅숏에 넣지 않고, `Suspend` 가 거짓임을 단언).
- 거르기·보장(기획 11.4 "뽑기")은 **문이 열리는 틱의 상태**의 함수다(체력 비율·이 액트 상인 방 수·바로 앞 방이 상인 방·만난 상인) — 그 틱은 결정적이라 같은 씨앗·같은 명령이면 같은 문이다.
  보장 순서: 회복 문 보장(체력 < 40% → 첫 문 `gate_nw`, 거울판이면 짝) → 상인 보장(그 액트에 상인 문이 안 보였고 액트 1 4번·액트 2 5번 방으로 가는 문이면 둘째 문) → 나머지 가중 뽑기. 보장으로 정한 문도 뽑기 난수 수는 그대로 소비한다(난수 수 고정).

**보상 물체 둘레 아이콘**(v0.9.1 V8)

- `RewardDef.Drop`(`DefRef<PickupDef>?`): 물체에 닿으면 열리고 이 물체가 떨어지는 보상(보물 상자 → `pk_book` = `items\fbook`). 두 단계 상태 `RewardPickup.Stage`(`Closed` → `Dropped`) — 상자에 닿으면 `Dropped`, 책에 닿으면 받음. 책 자리 = 상자 앞 30px(`RewardSpot.Row` 의 당김 규칙).
- 둘레 아이콘 목록은 **표시 전용 순수 함수** `RewardOsd.Icons(RewardDef, World) → IReadOnlyList<OsdIcon>`(WP3 본문, 그리기 WP5). 보물 상자의 올릴 무기는 **상자를 여는 틱**에 방 난수 `Drop` 으로 정해 `RewardPickup.Chosen` 에 둔다 — 책을 집는 틱에 다시 뽑지 않는다(보이는 것과 받는 것이 같게). 카드 보상은 다른 획득물처럼 `floor` 그림이 바닥에 떨어지고 `PickupDef.Beam` 이 있으면 `LootLightArt`가 착지 뒤 빛기둥을 더한다(기획 75). `PickupGlowDef.Light`(약액의 빛만 구운 그림, `floor` 와 같은 칸·프레임)도 `LootLightArt`가 방의 어둠을 곱한 뒤 더한다. 보급 상자(강화 없는 두 단계 꾸러미)는 여는 틱이 아니라 **놓이는 틱**에 `ProgressionService.FillChest`가 물약 종류(`Pickup.Potions`)와 금화(`Pickup.Value`, 위험 문의 두 배 포함)를 정한다. 그림은 `PickupDef.Heaps`(금화 단계·두 병)와 `PickupDef.Bottles`(병마다 겹치는 그림, 방향 칸 = `PickupArt.BottleCell`)가 그대로 보이고, `DropReward`가 쏟아진 것에 옮기며, `CollectReward`는 다시 뽑지 않는다. 열리면 `PickupDef.Opened`(빈 상자)로 바뀐다. 정예 상자(`elite_chest`)도 같은 길을 쓴다. `Pickup.Value`(강화 횟수)가 `Heaps`에서 한 권·세 권을 고르고 책빛은 `PickupHeapDef.Light`(없으면 `Glow.Light`)가 따라간다. 한 단계 상자라 `Collect`가 받은 즉시 `Pickup.Emptied`가 되고 `GatesExit`를 내린 채 빈 상자로 남는다. `Emptied`는 다시 줍기, 방 정리 때의 보상 줄, 미니맵, 자동 조작에서 모두 빠진다. `RewardOsd`는 이름 하나만 돌려주고, 상자(`OsdIconKind.Contents`)는 이름 아래 담긴 것 한 줄(`Detail` — 물약·금화 또는 강화 횟수)을 붙인다. 카드는 집는 순간 정한다.

**주인공 겉모습**(v0.9.1 V10)

- `HeroClassDef.Looks`(`IReadOnlyDictionary<string, DefRef<SpriteSetDef>>` — 키 `lt`·`mn` 처럼 무게 글자 + 든 것 글자, 아홉)와 `HeroClassDef.Look`(기본 키 `lt` — 못 가져온 벌의 대신).
- 고르기는 순수 함수 `HeroLook.Key(equip) = 무게(갑옷 칸: 없음·경 → l, 중 → m, 판금 → h) + 든 것(지팡이 → t, 방패만 → u, 없음 → n)`. 지팡이와 방패를 함께 들면 `t`(v0.9.1 — 기획 v0.9.2 열린 질문 53: 함께 든 그림이 원작에 없어 지팡이 벌을 쓰고 방패는 능력치만). 그리기(WP5)가 프레임마다 키로 묶음을 고른다 — 시뮬레이션은 키만 안다(그림 크기·프레임은 그리기 몫, 동작 시간은 묶음마다 같음을 13.5 검사가 확인).
  묶음이 `ContentAvailability` 에 없거나 가져오기에서 빠졌으면 `Look` 으로.

**가져오기 표**(1.4 — WP0. 이름은 모두 기획서가 기억으로 적은 것이라 원본 목록으로 확인)

| 쓰임 | 원본 | 출력 | 비고 |
|---|---|---|---|
| 무기 아이콘 (5.9 v0.9.1) | `ctrlpan\spelicon.cel` | `d1/icons/<무기>.png` 56×56(줄이지 않음) | 프레임 머리 없는 CEL(부록 A.2) — 칸 크기를 표에 적어 읽음. `Table/icons.json` 의 무기 항목 = `cel` + 칸 번호(1부터 — 파이어볼 12·매직 미사일 39·비전 구체 42, DevilutionX 마법 아이콘 표에서 손으로 옮김). **됨**(코드 `9128cc9`) — 옛 "투사체 한 프레임" 항목은 표에서 뺐고 가산 굽기는 하지 않음(아래) |
| 체력 구슬 (12.1 V12) | `ctrlpan\panel8.cel`(구슬 자리·허리띠 칸 자르기), `ctrlpan\p8bulbs.cel`(붉은 액체) | `d1/ui/orb_frame.png`·`orb_fill.png`·`belt_slot.png` | 자를 사각형은 표에 적음 |
| 바닥 아이템 (V8) | `items\fbook`·`fbttle*`·`goldflip` | `d1/items/<이름>.png` + 메타(떨어짐 프레임) | 몬스터 CEL 길과 같은지 확인(열린 질문 32) — 됨(`b34f44e`, `Table/missiles.json` 의 CEL 그림 묶음 줄) |
| 경험치 보석 (v0.9.2 — 기획 v0.9.3 열린 질문 55) | `items\rock.cel`(마법의 돌) | `d1/items/rock.png` + 메타 | 다른 바닥 아이템 줄과 같은 모양(`shadow_alpha` 0.5). 쓰는 것은 마지막 프레임 하나(6.9 "보석 그림") — 칸 폭·프레임 수·팔레트는 원본으로 확인 |
| 인벤토리 그림 (11.6) | `data\inv\objcurs.cel` | 아이템 프레임 표 | 장비 18 + 물약 |
| 상인 (11.7 V5·V11) | `towners\smith\smithn`·`towners\townwmn1\witch`·`towners\healer\healer` | `d1/towners/<id>` | 서기 첫 프레임 = 문 아이콘. 인사 대사 `sfx\towners\bsmith*`·`witch*`·`healer*` |
| 주인공 아홉 벌 (4.0 V10) | `plrgfx\sorceror\s{l,m,h}{n,u,t}\*` 의 `as`·`aw`·`fm`·`lm`·`qm` | 지금 `slt` 와 같은 모양 | 죽기는 `sln` 하나 |

- 확인 전·실패 때는 코드 그림 대체(6.3 대체 규칙 — 단계가 그림 때문에 막히지 않는다). 아이콘이 어둡던 문제(통합 뒤 플레이)의 원인은 `IconBaker` 가 미리 곱한 색을 255 로 두 번 나눈 굽기 버그였다(`9128cc9` 에서 고침 — 불투명 칸도 바탕색 가까이 검게 구워짐). 원작 아이콘으로 바꾸면서 그 버그도 고쳤으므로 대체 아이콘을 가산으로 굽는 일은 두지 않는다(v0.9.1).

### 6.20 보스 탄막과 주인공 회피 (v0.9.4, 기획 v0.9.5 38절·9.5·9.4·8.3·3절·6절·12.1·15절 — 사용자 결정 V17~V21)

기획서가 수치·패턴 순서를 정했고(9.5 두 표, 38.1), 이 절은 그것을 담는 계약이다. 묶음 A(적 탄막)가 ①~⑪, 묶음 B(주인공 이동)가 ⑫~㉒ 를 구현한다. 계약 형을 바꾸는 줄에는 **계약** 을 붙였다(13.24 목록).

**A. 적 탄막**

① **`barrage` 동작**(`IEnemyAction`, WP4 `Sim/Enemies/Parts/Barrage.cs`, 레지스트리 `EnemyAction`) — 기획 9.5 패턴 종류 다섯은 이 동작 하나의 쓰임이다.

```json
{ "id": "ring", "type": "barrage", "shape": "ring", "projectile": "pj_sk_orb", "count": 16, "speed": 120, "damage": 14, "aim": "hero", "offset": 11.25 }
{ "id": "spiral", "type": "barrage", "shape": "ring", "projectile": "pj_sk_orb", "count": 2, "speed": 110, "damage": 14, "waves": 15, "interval": 0.2, "turn": 24 }
{ "id": "burst", "type": "barrage", "shape": "fan", "projectile": "pj_sk_orb", "count": 7, "arc": 70, "speed": 165, "damage": 14, "waves": 3, "interval": 0.35, "reaim": true }
{ "id": "wall", "type": "barrage", "shape": "wall", "projectile": "pj_sk_orb", "speed": 85, "damage": 16, "waves": 3, "interval": 1.6,
  "wall": { "distance": 260, "width": 560, "spacing": 24, "gap": 3, "gap_range": 160, "gap_shift": 100 } }
{ "id": "glob", "type": "barrage", "shape": "fan", "projectile": "pj_rot_glob", "count": 5, "arc": 70, "speed": 150, "damage": 10, "range_to_hero": [0.7, 1.3] }
```

| 키 | 기본 | 뜻 |
|---|---|---|
| `shape` | (필수) | `ring` 사방 등간격 · `fan` `arc` 안 등간격(1발이면 가운데) · `wall` 아래 벽 |
| `projectile` | (필수) | 투사체 정의. 탄 판정·그림·사거리는 정의에서 |
| `count` | 1 | 파도 하나의 발 수(`ring`·`fan`). `wall` 은 폭/간격이 정함 |
| `arc` | 0 | `fan` 의 전체 퍼짐각(도) |
| `speed` | 0 | 0 이면 정의 속도 |
| `damage` | null | 기본 피해(null = 그 적의 `damage`). 최종 = `EnemyCtx.FinalDamage` |
| `aim` | `hero` | `hero` 주인공 쪽 · `facing` 바라보는 쪽 · `fixed` 화면 남(0°)에서 `angle` |
| `angle`·`offset` | 0 | 더하는 각(도). `offset` 은 "빈틈 조준"(고리16 = 11.25) 용 이름 |
| `waves`·`interval` | 1 · 0 | 파도 수·간격(초). `waves > 1` 이면 여러 틱 동작 |
| `delay` | 0 | 첫 파도를 늦추는 시간(초). 한 패턴의 여러 탄막을 엇갈려 낸다(여러 틱 동작). 예고 그림은 `delay` 가 0 인 탄막만 보인다 |
| `turn` | 0 | 파도 k 에 더하는 각 = k × `turn`(나선) |
| `reaim` | false | 참이면 파도마다 그 틱의 주인공 쪽을 기준으로(노린 연사) |
| `range_to_hero` | null | `[a, b]` — `fan` 의 i번째 탄(왼쪽부터) 사거리 = 주인공까지 거리 × (a + (b − a) × i/(n − 1)), [40, 정의 사거리]로 자름(바닥액) |
| `wall` | null | `shape: wall` 일 때 필수: `distance`(주인공에서 보스 쪽으로 줄까지), `width`, `spacing`, `gap`(빈 탄 수), `gap_range`(첫 빈틈 가운데 ± 범위), `gap_shift`(다음 파도 빈틈 이동 한도) |

- **상태를 들고 다니지 않는다**: 파도 k(0부터)는 `ActionState.BeginTick + round((delay + k × interval) / Dt)` 틱에 나간다. `Begin` 이 (`delay` 가 없으면) 파도 0 을 내고, `Tick` 은 "BeginTick 부터 지금 틱까지 나갈 차례가 된 파도" 를 낸다(한 틱에 둘 이상이면 차례로). 마지막 파도를 낸 틱에 Done.
  그래서 한 패턴의 여러 `barrage` 가 같은 `ActionState` 로 **함께** 돈다(고리+나선 겹침 — ② 의 "여러 틱 동작" 규칙).
- 기준 방향: `reaim` 이 아니면 `ActionState.Dir`(② — 이벤트 프레임에 그 틱 주인공 쪽으로 다시 씀), `reaim` 이면 그 파도 틱의 주인공 쪽. `aim: facing` 은 `Self.Facing`, `fixed` 는 각 그대로. 파도 k 의 각 = 기준 + `angle` + `offset` + k × `turn`.
- 나오는 자리: `ring`·`fan` = 보스 발 + 방향 × 몸 반경. `wall` = 줄 가운데 C = 주인공(Begin 틱) − 기준 방향 × `distance`, 줄 방향 = 기준에 수직, 탄 j 자리 = C + 수직 × (j × spacing − width/2), 날아가는 방향 = 기준 방향(주인공 쪽).
  벽의 빈틈: 파도 0 은 `Rng`(=`World.Rng.Ai`) 한 번으로 [−gap_range, gap_range] 에서 고른 가로 자리, 파도 k 는 앞 빈틈 + U(−gap_shift, gap_shift) 를 [−gap_range, gap_range] 로 자름(앞 빈틈은 `ActionState.Point.X` 에 둠 — 한 패턴에 `wall` 은 하나만, 검사). 빈틈 가운데에 가장 가까운 `gap` 발을 뺀다.
  벽 탄 자리가 맵 밖이거나 C 에서 그 자리까지 투사체 길이 막혔으면(`INavWorld.ProjectileLineClear(C, 자리)` 거짓) 그 탄만 만들지 않는다.
- **생성 금지**(기획 공정 장치 ③): 어느 모양이든 탄 자리가 주인공 발에서 `rules.enemies.barrage.spawn_clear`(48) 안이면 그 탄만 만들지 않는다. `dash` 꼬리 탄·⑦ 도 같은 도우미(`EnemyShots.FireClear`)를 탄다.
- 발사는 지금 `EnemyShots.Fire`(`SightGated` = 패턴 `clear_sight`) 그대로, 사거리를 덮을 때만 ⑥ 의 `Range`. 소리는 투사체 `fire` 연결(같은 틱 같은 투사체는 WP8 의 동시 제한이 묶음).

② **`PatternAbility` 바뀜**(WP4 `Decorators.cs`):
- 이벤트 프레임에서 동작을 `Begin` 하기 **전에** `action.BeginTick = Tick`, `action.Dir = DirToHero`(그 틱 주인공 쪽 — 예고 동안 주인공이 움직였으면 지금 자리를 노린다).
- **여러 틱 동작 규칙**(6.5 "마지막에만" 을 바꿈): `barrage` 는 몇 개든 함께 돈다(Stage 1 에서 `MultiTick` 인 동작을 모두 `Tick`, 모두 Done 이면 끝). 상태를 쓰는 여러 틱 동작(`dash`·`teleport`)은 목록의 **마지막 하나**이고 그 패턴에 다른 여러 틱 동작이 없어야 한다(로딩 검사).
- **시뮬레이션 예고 모양**(계약 — `TelegraphDef`): `{ "effect": "fx_warning_line", "time": 0.5, "shape": "line", "length": 160 }`. `shape` = `circle`(기본 — 지금처럼 보스 자리, 반경 = 첫 범위 동작 반경 또는 몸 반경 × 2) / `line`(보스 → 그 틱 주인공 쪽, 폭 = 몸 지름, 길이 = `length`(기본 160) — 마지막 동작이 `dash` 면 속도 × 시간).
- **보스 화면 예고** — `BossWarningArt`가 현재 패턴의 첫 파도 방향과 생성 제한을 발사 코드에서 읽는다. 빈틈 벽은 난수를 뽑기 전에 생성선만 밝힌다. 돌진은 고정 방향과 접촉 반폭으로 표시한다. 담즙(`Bile`)의 돌진·탄·원 표시는 계산만 하고 그리지 않는다(`ShownOnBody`). 이셀라의 화살과 폭발 표시도 그리지 않고, 저격의 길만 `CinderArt.Lane`이 달군다. 자리를 옮겨 다시 당길 때는 `BossWarningArt.Drawing`이 `CinderSnipe.Progress`를 읽어 첫 발과 같은 시점에 번뜩인다. 모르덴은 `RotfeastArt.TryHeave`가 준비하는 공격(`HeaveKind`)과 시각, 방향을 주고 `RotAcidArt.AddHeave`가 몸에서 그린다. 담즙 내려찍기의 담즙은 `MordenBody.Fist`가 주는 주먹 자리를 따라가고, 맨주먹 공격은 `TryHeave`가 거짓이라 아무 이펙트도 없다. 붙었을 때 세 맨손 공격 가운데 무엇을 쓸지는 `BossTactics.Fist`가 직전 공격의 시작 틱으로 정한다. 내려찍은 효과 `fx_venom_crush`는 `FxSystem.Crushes`에 남아 `RotAcidArt.AddCrush`가 실제 피해 반경으로 그린다. 부식액 셰이더를 못 읽으면 바닥 표시로 돌아간다. `Telegraph.BossWarning`이 있는 예약 폭발은 주인공 발 중심의 피격 경계까지 룬과 균열이 차오른다. 보스 순간이동에는 위험 원을 그리지 않는다.
- **몸을 덮는 불 걷기** — 주인공 깃을 드는 `RimLight.Lift`는 `RimLight.Fray`(적이 `FrayRange` 안에 있음)일 때만 켜진다. `Core/Art/Clearing`이 주인공의 머리와 어깨, 보스가 쓰러진 자리(`FxSystem.Fallen`)의 타원과 세기를 정한다. `WorldRenderer`가 프레임마다 `ClearingShade`로 묶어 `VolumeFire.fx`, `Meteor.fx`, `RimLight.fx`에 넘기고, 세 셰이더의 `Clear`는 `Clearing.Keep`과 같은 식이다. `BurstPS`는 임시 레지스터가 한도에 가까워 섬광을 남기는 시간 램프를 `VolumeFireArt`에서 세기에 곱한다. 불비 자리의 용암은 `CinderArt.Omens`를 받아 `VolumeFireArt.Quench`가 끈다.
- **앞의 적 너머로 비치는 주인공** — `DrawLayer4`가 주인공보다 나중에 그린 적 가운데 가까운 것(`Clearing.Veils`)이 있으면 같은 그림을 `HeroThrough` 짙기로 한 번 더 그린다. 3D 방의 깊이 검사를 그대로 타므로 벽은 비치지 않는다. 창살이나 문처럼 단단한 것을 그리기 전에 끝낸다. 바닥 y 버퍼는 앞에 선 적의 것을 그대로 둔다.
- **탄막 예고 필수**(13.5-13 보탬): `barrage` 가 든 패턴은 `telegraph.time ≥ rules.enemies.barrage.telegraph_min`(0.4) — 없으면 로딩 오류(투사체라도 — 기획 12.6 v0.9.5).

③ **정해진 순서 `sequence`**(계약 — `EnemyDef.Sequence`·`PhaseDef.Sequence`, 새 형 `SequenceDef`):

```json
"sequence": { "start": 1.5, "steps": [ { "pattern": "fan5", "wait": 0.8 }, { "pattern": "ring16a", "wait": 0.8 }, { "pattern": "dash1", "wait": 1.2 } ] }
```

- 정의의 `sequence` = 첫 페이즈, 페이즈의 `sequence` = 그 페이즈(페이즈 `patch` 로 물려받지 않음 — 페이즈마다 새로 적고, 없으면 그 페이즈는 순서 없음). `start` = 그 페이즈가 시작될 때(등장·전환) 첫 칸까지 쉼.
- 순서가 가리키는 패턴 ID 는 그 페이즈의 완성 목록(`PhaseDef.Patterns`, 정의 `patterns`)에 있어야 한다. **순서 패턴은 조건 키(`cooldown`·`hp_once`·`range_band`·`clear_sight`)를 두지 않는다**(로딩 오류). 조건 키가 하나도 없는 패턴은 어느 순서엔가 들어 있어야 한다(아니면 오류 — 쉼 없이 되풀이되는 일을 막음).
- 순서 패턴은 개별 슬롯을 쓰지 않는다. `PatternSequence` 하나가 모든 페이즈에서 슬롯 하나를 공유한다. 지금 데이터에는 순서 패턴을 쓰는 보스가 없다(2026-12-30, 아르켄이 `ArkenKing`으로 옮겼다).
- `Counter`는 다음 칸, `Cooldown`은 남은 대기 시간이다. `approach`가 있으면 거리와 시야를 확인하고 `Timer`로 추격 시간을 잰다. `sequence.ranged`가 있으면 0.85초 뒤 그 칸을 원거리 패턴으로 대체하고 해당 패턴의 `wait`와 `rest`를 쓴다. 없으면 2.4초 뒤 다음 칸으로 넘어간다. 완료 시 `rest`를 `Fired`에 기록해 대기 중 이동을 막는다.
- `sequence.pursuit`(2026-12-26)는 걸어서 따라붙지 못한 근접 칸 앞에 끼우는 돌진이다. 추격한 시간이 원거리로 바꿀 때(0.85초, 전황에 따라 0.35초나 0.55초)의 절반에 이르면 칸마다 한 번 쓴다(`PartSlot.Pursued`). 끝나도 칸을 넘기지 않으므로 붙었으면 미뤄 둔 근접 공격을 바로 잇고, 그래도 닿지 않으면 곧 `ranged`로 바꾼다. 돌진할 길이 막혔으면 건너뛴다. 지금 대신 쓰는 공격은 `PartSlot.Stead`(`SequenceStead`)에 적어 예고·실행·중단이 같은 패턴을 읽는다.
- `summon`에 `replenish`를 켜면 같은 소환자의 생존 수를 병종별로 뺀 뒤 `alive_cap` 안에서 보충한다. 소환은 즉시 끝나므로 여러 틱에 걸친 돌진·순간이동·탄막 앞에 둔다. 페이즈의 `clear_summons`는 자신이 부른 소환수만 `Collapse` 처리한다.
- `DeathHooksSystem`은 피해로 사망한 보스의 직속 소환수를 개별 죽음 훅보다 먼저 정리한다. 피해 판정에서 결정한 `WeakPoint`를 숫자와 타격 연출에 함께 전달한다. 절단 위치는 보스가 이동해도 고정한다.
- `OssuaryPose`는 행동 시간과 방향으로 궁수·구울의 전용 동작을 고른다. 구울은 3D 몸을 못 읽었을 때만 이 그림을 쓴다. `tools/PackOssuaryActions.ps1`로 5방향 원화와 좌우 반전 3방향을 발 위치에 맞춰 묶는다. 원화·프롬프트·검수 자료는 `G:/Workspace/art-previews/DiabloDefenceRemastered/ossuary-actions-1797540102417/`에 보관한다. 전용 효과음은 `tools/make_ossuary_sounds.py`로 생성한다.
- `-TroopsOnly`는 이 폴더의 `knife.png`와 `roll.png`로 단검 4장과 벽 충돌 5장을 방향별로 묶는다. 2배 그림의 칸은 256×256, 기준점은 (128, 200)이다. 각 방향은 대기 자세의 발 위치를 따른다. 대장 집결은 검과 방패가 바뀌지 않도록 기존 공격 그림을 집결 시간에 맞춰 재생한다. 불타는 해골과 대장의 사망 첫 장은 `origin_by_dir`로 대기 자세에 맞춘다.
- **모르덴의 몸**(2026-12-25, 3D는 2026-12-27): 대기·걷기·모든 공격·죽음이 1/15초 간격으로 489장이고, 게임은 `MordenFleshArt`의 실시간 3D 몸을 그린다. 뿔이 왼쪽 어깨에만 있어 좌우 반전은 하지 않는다. `MordenBody.Frame`이 행동 시계로 장을 고르고, 주먹·입·배·발의 자리는 동작 모형에서 뽑은 `MordenBodyTable`에서 읽는다. 판정(`FistBlow`·`Pounce`·`Submerge`·`Vomit`·`Dash`)과 이펙트(`RotAcidArt`)가 같은 표를 쓰므로 그림과 맞는 자리가 어긋나지 않는다. 판정은 실제로 겨눈 쪽(`drawn: false`), 이펙트는 그림의 여덟 방향(`drawn: true`)을 쓴다. 뛰어오른 높이는 그림에만 더하고 그림자·깊이·판정은 바닥에 남는다.
  - 원화·동작 모형·프롬프트·최종 장은 `G:/Workspace/art-previews/DiabloDefenceRemastered/morden-moves-1225/`에 있다. 포장은 `tools/UnitScalePack/README.md`의 "모르덴"을 본다.
  - **3D 몸**(2026-12-27): 스프라이트처럼 여덟 방향으로 끊고 장마다 자세 하나만 보인다. 장과 장 사이를 잇는 판도 만들어 견줬으나 사용자가 끊어 보이는 쪽을 골랐다.
    `own/bosses/morden.flesh`(`FleshMesh`)에 54,258점·107,600면의 자세 489개가 주성분의 합으로 들어 있고, 방향마다 원화 윤곽에 맞춘 밀림과 자세마다의 밝기가 따로 있다. `FleshPose.Solve`는 장이나 방향이 바뀔 때만 몸을 풀고, `Shake`는 그릴 때마다 배의 밀림을 얹는다.
    살결은 `own/bosses/morden.skins`(`FleshSkin`)에 방향마다 한 장, 수염과 허리천이 한 장씩이다. 줄인 그림까지 BC3로 담아 그래픽 메모리에 그대로 올린다(12.8MB). 살결의 알파는 젖은 정도라 색에 곱하지 않는다.
    `Flesh.fx`가 월드 타깃을 걸기 전에 화면 화소와 1:1인 판에 두 곱으로 그려 줄이고, 먹선과 앞의 것이 드리우는 그늘과 젖은 반사를 얹는다. 유닛 그림 대신 이 판을 쓰므로 그림자·테두리·가림·시체는 다른 적과 같다. 면이 보는 쪽과 젖은 정도는 `NormalWrite.fx`의 `Body`로 넘겨 방의 빛을 받는다.
    `ArtServices`가 모르덴이 나오는 층에서만 들고 있다. 로딩 화면이 다른 그림을 푸는 동안 뒤에서 읽고, 그가 없는 층으로 가면 내린다. 콘솔로 다른 층에 부르면 그 자리에서 읽는다. 파일이나 셰이더를 못 읽으면 `FLESH mesh=off`를 남기고 `set_rotfeast_remaster`의 기본 그림으로 그린다.
  - **살의 출렁임**(배 2026-12-27, 온몸 2026-12-31): 몸은 장마다 끊기지만 배·가슴·등·팔뚝·허벅지의 살은 매 프레임 흔들린다. 머리·손·발과 뿔이 박힌 어깨는 굳었다.
    `own/bosses/morden_fat.map`(`FatMap`)이 거죽에 고르게 심은 마디 960개의 무른 정도·초당 흔들림·가장 멀리 밀리는 거리와, 몸의 점마다 따라갈 마디 여섯을 담는다. 무른 정도는 모형의 뼈 무게에서 뽑았다.
    `FleshJelly`가 고정 틱마다 마디를 푼다. 마디는 제자리와 이웃에 이어진 용수철에 매달려 있어 물결이 옆 살로 번진다. 흔드는 힘은 장마다 옮겨 간 마디의 자리, 걸음·도약·도는 속도의 변화이고, 맞으면 맞은 쪽 살이 먼저 들어간다(`Jolt`). 처진 배는 옆으로 퍼지고(`Spill`) 바닥에 닿은 살은 더 내려가지 않는다(`Sole`). 얼면 굳는다. 세기는 `FleshJelly.Sway`이고 2.1이 사용자가 고른 "보통"이다. 크게 흔들릴 때는 두고 작아진 잔동작만 일찍 재운다(`Hush`).
    `FleshPose.Shake`가 점의 자리와 함께 거죽이 보는 쪽과 밝기도 바꾸므로 젖은 반사와 그늘이 출렁임을 따라간다. 몸의 틀에서 풀어 보는 방향과 상관없다. 판정과 `MordenBodyTable`에는 영향이 없다.
  - **수염**(2027-01-01): 구운 가닥 14개를 `FleshBeard`가 턱에 셋, 두 귀 앞에 하나씩 굵은 덩어리 다섯으로 모은다. 모든 장에서 마디 일곱을 미리 뽑아 두고, 뿌리는 그 장의 자리에 붙들고 나머지 여섯은 고정 틱마다 용수철로 푼다. 몸이 한 자세에 머무는 동안에도 끝은 늦게 따라온다. 뿌리 쪽을 여섯 배 세게 붙들고, 얼굴과 가슴의 거죽을 뚫지 않게 밀어낸다(`Clear`). 순간이동하면 제자리에서 다시 시작하고 얼면 굳는다. `FleshPose.Shake`가 점의 자리를 쓰므로 `morden.flesh`는 바뀌지 않았다. 셰이더(`Flesh.fx`의 `TrimPS`)는 수염 그림을 뚫지 않고 가닥 사이를 어두운 골로 그린다.
  - **살의 질감**(2026-12-31): `Flesh.fx`의 `Shaded`가 살(`raw` = 1)의 밝은 쪽을 눌러 방의 빛을 곱할 자리를 남기고, 둘레보다 어두운 결을 주름으로 보아 짙은 핏기를 넣는다. 배와 등은 흠뻑, 팔과 머리는 땀이 비칠 만큼만 젖는다. 얼굴·어깨·두 팔(`high`)은 그늘을 덜 받아 방의 어두운 구석에서도 몸짓이 읽힌다. 허리천과 수염(`raw` = 0)에는 쓰지 않는다.
  - **살 속의 담즙**(2026-12-31): `MordenBile`이 공격 준비의 시각에서 덩어리 스무 개(대기 자세의 자리, 미는 높이, 반경, 비치는 세기)를 만든다. 사방 분사와 복부 파열은 배와 옆구리, 등의 물집, 토하기는 배에서 목을 지나 입까지, 담즙 내려찍기는 가슴과 어깨를 지나 오른주먹까지다.
    `Flesh.fx`의 `Bile`이 그 자리의 살을 면이 보는 쪽으로 밀고 황록색으로 비치게 한다. 바닥이나 허공에서 배로 모여드는 줄기는 그리지 않는다. 토하는 줄기와 침은 그려진 몸의 입술 사이(`MordenFleshArt.Mouth`)에서 시작한다. 토하기의 판정은 표의 입(`MordenBody.Mouth`)을 그대로 쓴다.
  - **도는 몸**(2026-12-31): 보는 방향이 바뀌면 `BodyTurn`이 사이 각도를 1/15초에 한 장씩 거친다. 45도는 한 장, 반 바퀴는 넉 장(0.27초)이고 머리가 조금 앞서 돈다. 발은 한 장에 한 발씩 떼어 옮긴다. 디딘 발은 그 자리에 있고 나중 발은 몸이 다 돈 다음 장에 따라붙는다. 걷거나 달리는 중에는 걸음이 발을 옮긴다. 몸의 자리마다 얼마나 더 돌고 들리는지는 `BodyStance`가 정하고, 이펙트의 자리(`MordenBody.Drawn`)도 같은 값을 쓴다. 사이 각도의 살결은 두 방향의 그림을 섞는다(`Flesh.fx`의 `Mix`). 그림만의 일이라 `Facing`과 판정은 바로 새 방향이다.
  - 예전 모르덴의 `rotfeast_actions`, `morden_spray` 원화와 `boss_moves`의 내려치기·포식 줄, `ossuary_motion`의 앞 25자세는 게임이 더는 쓰지 않는다.
- **거리 좁히기**(2026-12-26, 기획 9.4): `hurry`(`EnemyDef.Hurry` — `speed_mul`·`from`·`full`)는 추격하는 걸음을 `from` 부터 `full` 까지 서서히 빠르게 한다. 벽이 가로막으면 거리와 상관없이 가장 빠른 값이다.
  `pounce` 의 `chain` 은 이어 뛰는 횟수다. 박힌 주먹을 뽑는 순간 주인공이 `chain_from` 보다 멀면 다시 웅크려 뛰고, `follow_range` 안이면 자세를 다 되찾기 전에 끝내 주먹을 잇는다.
  `fist_blow` 의 `lunge` 는 겨누기를 멈춘 뒤 내딛는 거리다. `FistBlow.StartRange` 가 그만큼 먼 곳에서 시작하게 하고, `Footing` 이 판정과 그림에 같은 발자리를 준다.
- **이셀라의 몸**(2026-12-25, 3D는 2026-12-28, 지금 몸은 2026-12-31): 대기부터 죽음까지 1/15초 간격으로 759장이고(1페이즈의 힘없는 동작과 2페이즈의 절도 있는 동작이 따로 있고, 1페이즈 쪽이 1.4배쯤 길다), 게임은 `IsellaFleshArt`의 실시간 3D 몸을 그린다. 활은 늘 오른손, 뼈팔은 왼쪽이라 좌우 반전은 하지 않는다. `IsellaBody.Frame`이 행동 시계로 장을 고른다. 시각 0은 화살이 나가는 순간이고, 내려찍기는 베인 자리가 터지는 순간이다. 활·시위·촉·칼끝·눈의 자리는 동작 모형에서 뽑은 `IsellaBodyTable`에서 읽어 화살의 출발점과 이펙트(`EnemyMagic`·`CinderArt`)가 같은 표를 쓴다. 데이터의 예고·간격·회복 시간은 모두 1/15초의 배수로 맞췄다. 연사 한 발의 길이는 1페이즈 4장, 2페이즈 3장이다(`VolleyBeat`). 연사가 다섯 발보다 많으면 `Paced`가 가운데의 당김을 되풀이한다. 뛰어오른 높이는 그림에만 더하고 그림자·깊이·판정은 바닥에 남는다.
  - 활을 놓으면 상체가 되밀리고(`IsellaBody.Kick`의 `Sway.Kick`), 연사에서는 시위를 당기는 왼쪽 어깨만 뒤로 간다(`Sway.Pull`). 셰이더(`IsellaBones.fx`의 `Kick`)와 활의 빛, 화살이 떠나는 자리가 `IsellaBody.Recoil` 하나로 같이 밀린다.
  - `CinderArt`(`CinderCut.fx`)가 베인 자리와 폭발, 저격의 길, 꽂힌 화살, 활에 모이는 불, 광란 뒤의 잔상을 그린다. 난타의 칼이 긋는 순간은 `Wind`가 `KnightSlash.Band`로 `GraveSweep.Slash`에 보태고(`WindIn`·`WindOut`·`WindLife`), 셰이더의 `Cut`은 그 뒤에 달아오르는 금과 폭발만 그린다. 내려찍은 자국은 터지기 전 `Tighten`초 동안 `Tightest`까지 오므라들고(`Taut`) 불티가 빨려 들며(`Inhale`), 광란은 둘레의 불길을 감아 들인다(`Gather`). 1페이즈에는 `Force`가 0.5라 불티·빛·연기의 속불·왜곡이 절반이고, 활은 빛나지 않고 `Ember`가 시위에 건 화살촉(`IsellaFleshArt.Heads`)의 불씨만 그린다. 불씨는 놓기 0.36초 전부터 달아오른다(`Left`). 쏘려는 순간 길이 막혀 그만두면(`IsellaBody.Faltered`) 준비를 세 장 되짚어 시위를 풀고 활을 늘어뜨리며 불씨도 꺼진다. 그림만의 일이라 그만두는 조건과 걸리는 시간은 그대로다. 셰이더는 `CutPS`의 `C.w`와 `BlastPS`의 `B.y`로 이 세기를 받는다. 셰이더를 못 읽으면 입자와 바닥 표시로 돌아간다. 검기와 고리는 `BladeWaveArt`·`ShockRingArt`에 `wave.ember`를 켜서 불빛으로 그린다.
  - 원화·동작 모형·프롬프트·최종 장은 `G:/Workspace/art-previews/DiabloDefenceRemastered/isella-moves-1225/`에 있다. 포장은 `tools/UnitScalePack/README.md`의 "이셀라의 3D 몸"을 본다.
  - **3D 몸**(2026-12-31): 겉모습은 고개가 늘어진 완전한 언데드다. 오린 그림을 쓰던 2026-12-28의 몸(`IsellaMesh`, `isella.flesh`)은 지웠다.
    `own/bosses/isella.rig`(`IsellaRig`, 3.6MB)에 점 15만 9천 개짜리 몸 하나와 장마다의 뼈 47개의 틀이 들어 있다. 점마다 여덟 방향에서 본 원화의 색이 있어, 부품이 몸에서 돌아간 만큼 옆 방향의 색을 섞는다(`IsellaBones.fx`의 `Share`). 그래서 방의 빛을 새로 얹지 않는다. 천과 머리카락의 그림 넷은 `own/bosses/isella.skins`에 있다.
  - **원화 덧칠**(2027-01-01): 게임의 자세 그대로 여덟 방향에서 그린 밑그림에 GPT가 덧칠한 색을 모형으로 되돌렸다. 몸의 색은 `isella.rig`의 점 색이고, 천과 머리카락의 색은 방향마다 한 장씩인 `own/bosses/isella.paint`다. `isella.skins`는 천의 해진 가장자리(알파)와 쇠붙이에 쓴다. 덧칠에는 명암까지 들어 있으므로 빛을 새로 주지 않고, `Flesh.fx`의 `Paint`가 덧칠받은 자세의 밝기(`IsellaFleshArt.Calm`)와 지금 밝기의 비율을 0.6만큼만 따른다. 천 한 장과 머리카락 한 갈래마다 그림에 제 칸이 있다(`IsellaWeave.Corner.Own`, `IsellaWeaveTests`). 머리카락은 덧칠에서 천천히 바뀌는 색만 받고 가는 결은 가닥의 길이를 따라 다시 넣는다. 덧칠을 그대로 두르면 붓결이 가닥을 가로질러 각진 얼룩이 된다. 그래픽 메모리는 캐릭터마다 21.3MB다. 무덤지기도 같다(`own/monsters/gravedigger.paint`). 원본과 도구는 `G:/Workspace/art-previews/DiabloDefenceRemastered/paint-full-0101/`에 있다.
    몸은 여덟 방향으로 끊고 장마다 자세 하나만 보인다. 고개·턱·반가면·망토·치마·머리카락·사슬은 `IsellaRags`가 틱마다 풀어 이어서 움직이고, `IsellaWeave`가 그 점을 면으로 편다. 매단 자리와 부딪히는 몸은 한 장을 네 틱에 걸쳐 따라간다. 보이는 것만의 일이라 판정에는 쓰지 않는다.
    화면 화소와 1:1인 판에 프레임마다 두 곱으로 그리고, 시체도 같은 판을 쓴다. 읽고 내리는 때는 모르덴과 같다. 못 읽으면 `ISELLA mesh=off`를 남기고 `set_blackash_remaster`의 기본 그림으로 그린다.
  - **페이즈마다 다른 몸짓**(2026-12-31): 1페이즈는 줄에 매달린 듯 힘이 없고 쏘는 순간에만 힘이 든다. 2페이즈는 2026-12-25에 만든 절도 있는 동작이다. 구간의 장 수와 시각 0이 같아 쏘는 때와 판정은 달라지지 않는다. 어느 쪽인지는 `IsellaBody.Of(e)`가 고른다. 대기만 1페이즈 쪽이 두 배 길다.
  - **2페이즈로 넘어감**(2026-12-31): 광란의 예고가 3.6초다(`IsellaBody.Rouse`). 방의 불이 꺼지고(`CinderArt.Hush`) 무릎이 꺾인다(`Kneel`). 가장 가까운 횃불에서 뜯긴 불줄기 하나가 활에 걸려(`CinderArt.Snare`) 활 쥔 팔부터 두 번 끌어 올리고(`Tugs`의 앞 둘), 줄을 놓으면(`LetGo`) 턱을 떨어뜨린 채 겨우 선다. 등이 다 펴져 멎고 세 장 뒤에 첫마디와 함께 고개를 단번에 들고(`Lifting`) 눈에 불이 켜진다(`Kindle`). 그동안은 다른 불을 비워 두고, 나머지 불길과 바닥의 불씨는 그 뒤에 옮겨붙는다(`Tugs`의 뒤 둘). 다 옮겨붙으면 터진다. 전환이 끝날 때까지 4.63초 동안 다치지 않는다. 그 뒤로는 죽을 때까지 고개를 들고 있다.
  - **머리카락이 가리는 정도**: 얼굴 앞을 지나는 머리카락은 `IsellaRags.Part`가 난 쪽으로 민다. 늘어진 고개에서는 얼굴뼈가 조금 비치고(`Parted`), 든 고개에서는 얼굴이 드러난다(`Bared`). 얼굴 바로 앞의 덩어리는 가늘게 둔다(도구 `cloth.py`의 굵기). 위로 솟는 머리카락은 더 붙들어(`Sink`) 몸이 급히 일어서도 가볍게 뜨지 않는다.
  - **머리카락의 모양**(2027-01-01): 풀어 둔 끈 22가닥을 `IsellaWeave.Clump`가 저마다 젖어 엉킨 덩어리 하나로 세운다. 덩어리는 굵은 심에 두 갈래가 감긴 육각 관이라 옆에서 봐도 납작해지지 않는다. 뿌리는 두피에 묻어 어둡게 하고, 덩어리마다가 아니라 머리채 전체가 받는 빛을 앞세운다. 그림(`isella.skins`)의 가닥 사이는 어두운 색으로 메워 덩어리에 구멍이 나지 않게 했다. 무덤지기도 같은 코드를 쓴다.
  - **말할 때의 턱**: `IsellaSpeech`가 녹음의 크기(`LevelEnvelope`)로 턱을 움직인다. 자막은 첫 줄의 `at`이 0보다 크면 그때 뜬다(`SoundPipeline`).
  - **죽음**: 마지막으로 빈 시위를 당긴 다음 줄이 끊긴 인형처럼 무너진다(도구의 `fall.py`가 구운 장). 유언이 끝날 때까지 몸을 비추던 빛이 천천히 꺼지고(`IsellaFleshArt.Fading`), 불에 타 죽어도 다른 시체의 0.4배만 그을려 몸짓이 보인다.
  - 예전 이셀라의 `isella_bow` 원화, `boss_moves`의 도약 사격, `ossuary_motion`의 이셀라 6자세(26~31번째)는 게임이 더는 쓰지 않는다. `boss_moves.png`는 올리지도 않는다.
- **해골 대장의 규칙**(2027-01-01): `Parts/Captain.cs`(공격과 비키기)와 `Parts/CaptainThralls.cs`(부하와 사슬, 받는 피해)가 맡는다. 시각과 범위는 부품의 상수이고 자료에는 피해와 쉬는 시간만 둔다.
  - 시각 0에서 `Captain.Windup`까지가 준비이고 그 순간에 친다. 셈 베기는 타마다 시각을 0으로 되돌리고 `ActionState.Count`에 몇 번째인지, `ActionState.Sub`에 모두 몇 번인지 적는다. 굳은 방향은 `ActionState.Dir`, 뛰어내릴 자리는 `ActionState.Point`다.
  - 그리기와 소리는 `Captain.Acting`·`Blow`·`Exposed`·`Hopping`과 `Captain.Slot`이 주는 `CaptainState`만 읽는다. 신호는 `CueKind.Captain` 하나이고 무엇인지는 `Pattern`에 적는다.
  - **사슬 메치기**(2027-01-02)는 `Parts/CaptainSlam.cs`가 맡는다. 부하마다 떨어지는 때와 자리는 `CaptainState.Throws`에 있고, 자리는 떨어지기 `SlamAimed`초 전에 부하마다 따로 굳는다. 메쳐진 부하도 `Aloft`가 0보다 커서 걷지 않는다. 대장이 얼었다 풀리면 남은 도끼를 없애고, 다음 부하가 떨어지기까지 0.25초가 안 남았으면 `CaptainState.Hang`만큼 멈췄다가 잇는다. 벽 판정은 탄과 같은 선을 쓰므로 낮은 돌은 넘어간다. 찍기에 맞은 주인공은 멈칫하지 않고 16px 밀린다(주인공의 피격 경직은 없다).
  - 병사 추에 들린 부하는 `Enemy.Aloft`(0~1)가 0보다 크다. 그동안 걷지 않고 다른 몸과 부딪치지 않는다. 대장을 축으로 한 각과 거리는 `CaptainState.Swing`에 있다.
  - 무방비의 2.5배와 부하에게 번지는 몫은 `Captain.Taken`이, 50%에서 멈추는 체력은 `Captain.Hold`가 `DamageResolve`에서 정한다.
- **해골 대장의 몸**(2027-01-01): 무덤지기와 같은 방식의 실시간 3D 몸이다. 1/15초 간격으로 716장이고 `CaptainBody.Frame`이 행동 시계로 장을 고른다. 시각 0은 치거나 내려앉는 순간이며 `CaptainBodyTests`가 구간과 규칙의 시각이 맞는지 확인한다. 깃대를 뽑기 전과 뒤는 구간이 다르다.
  - `own/monsters/captain.rig`(`IsellaRig`, 2.9MB)에 점 12만 3천 개와 장마다의 뼈 41개가, `own/monsters/captain.skins`에 명부 가죽·외투·머리카락·쇠붙이의 그림이, `own/monsters/captain.paint`에 천의 덧칠이 들어 있다. `CaptainFleshArt`가 그리고(`CaptainBones.fx`), 못 읽으면 적 정의의 기본 그림으로 그린다.
  - 명부 가죽·외투·머리카락·사슬·작은 종·걸린 턱·빠진 못은 `CaptainRags`가 틱마다 푼다. 명부 가죽은 깃대를 뽑아 종이 엉기는 0.22초 동안 종 속으로 말려 들어가고(`Wind`) 둘째 단계에는 없다. 보이는 것만의 일이라 판정에는 쓰지 않는다.
  - **종 망치**: `Gong` 뼈는 깃대가 등에 박혀 있는 동안 크기가 0이고, 뽑는 동안 `CaptainBody.Belled`가 키운다. 종과 발이 바닥에 하는 일(끌기, 구르기, 당기기, 빠지기, 처박히기)은 `CaptainBody`의 `Toils` 표에 장마다 적는다. `CaptainWake`의 먼지와 불꽃, `CreatureSounds`의 소리가 같은 표를 읽으므로 동작을 고치면 이 표도 고친다. 둘레의 천을 밀어 올리는 바람(`Blast`)도 장에 붙어 있다.
  - 화면이 흔들리는 때(`Captain.SweepBite`·`DrawBite`·`TripBite`·`RamBite`)는 종이 실제로 닿는 장이다. `CaptainBodyTests`가 종의 높이로 확인한다.
  - **궤적**은 미늘창의 셈 베기와 못박기에만 있다(2027-01-02 사용자 결정). `CaptainWake.Carve`가 창날의 자리에서 문지기 기사와 같은 크기의 유리 띠(`KnightTrail`)를 만든다. 종 망치와 내달리기에는 띠를 넣지 않고 불꽃과 먼지만 낸다.
  - **끌리는 부하**: 사슬이 초당 90px보다 빨리 당겨지면 `CaptainWake.Haul`이 쓰러지는 몫을 키우고, `Fallen`이 그 몫으로 부하의 쓰러지는 장을 골라 턱이 걸린 쪽으로 머리를 두고 엎드려 끌리게 한다. 멎으면 0.42초에 걸쳐 일어난다. 병사 추의 사슬은 갈비가 아니라 왼손에서 나온다. 보이는 것만의 일이고 부하의 자리와 판정은 `CaptainThralls`가 정한다.
  - **메쳐지는 부하**: 떨어지는 때와 자리는 규칙이 정하고 물리는 그 사이의 모습만 바꾼다. 사슬은 마디 30개의 줄(`CaptainWake.Rope`)이고, 몸은 턱에 매달린 추(`Tumble`)에 도끼를 든 자세로 버티는 힘을 더했다. 도끼날의 붉은 빛은 그림마다 날의 자리를 적은 표(`Blades`)를 쓴다. 부하의 자세와 사슬을 대장 쪽에서 셈하므로, 메치는 동안에는 대장이나 부하 가운데 하나만 보여도 모두 그린다(`WorldRenderer.DrawEnemy`).
  - **튀어 찍기의 울림**: 찍은 뒤 0.05~0.30초에 먼지가 판정 반경(`Captain.SpringRadius`)에서 60px 더 번진다. 모습뿐이고 피해는 없다.
  - **깨진 바닥돌**(2027-01-02): 종 망치가 바닥을 찧으면 `CaptainWake.Shatter`가 각진 돌을 튀긴다. `GraveDirtArt.Break`가 떨어질 자리를 받아 두 번 튀고 눕게 하고, 그림은 한 바퀴를 열여섯 장으로 나눈 돌 여섯 줄(`own/monsters/rubble.png`)이다. 튀어 찍기에서는 대부분이 판정 반경 안에 떨어진다. 끌어 쓸기에서는 종이 긁은 돌이 판정 끝(`Captain.SweepReach`)까지 튄다.
  - 걸린 턱 셋은 공격 횟수를 미리 세는 표시라 높이를 계단처럼 벌려 건다(모형의 `HUNG`, `DROP`).
  - **벽**: 벽에 부딪히면 `Captain.Against`가 몸을 가까운 벽 쪽으로 돌려 세운다. 비스듬히 박아도 무기가 벽에 닿게 하려는 것이고 시각과 빈틈은 그대로다. 종이 닿는 자리에 벽이 없으면(모서리나 작은 물건에 걸렸을 때) `CaptainWake`가 벽가루를 내지 않고 바닥에 떨어진 것으로 그린다.
- **무덤지기의 몸**(2026-12-31): 이셀라와 같은 방식의 실시간 3D 몸이다. 대기부터 죽음까지 1/15초 간격으로 390장이고, `GraveBody.Frame`이 행동 시계로 장을 고른다. 시각 0은 치거나 던지는 순간이며 `GraveBodyTests`가 규칙의 시각과 맞는지 확인한다. 삽팔이 오른쪽이라 좌우 반전은 하지 않는다.
  - **내디디는 삼연타**(2027-01-01): `Gravedigger.Tread`가 칠 때마다 겨눈 쪽으로 한 걸음 내보낸다. 거리는 치기 0.30초 전에 `Room`이 정해 `ActionState.DashLength`에 적고(-1은 아직 정하지 않음, 0은 제자리), 나아간 거리는 `Strode`가 준다. 몸은 그때 상체가 같고 두 발만 다른 장(`SweepTread`·`ReturnTread`·`SlamTread`, 여덟 장씩)으로 바뀐다. 이동, 디딘 발, 삽의 띠(`GraveDirtArt.Left`), 위험 판단(`Danger`)이 모두 `Strode`를 읽는다.
  - `own/monsters/gravedigger.rig`(`IsellaRig`, 4.2MB)에 점 20만 2천 개와 장마다의 뼈 40개가, `own/monsters/gravedigger.skins`에 앞치마·치마·머리카락·쇠붙이의 그림이, `own/monsters/gravedigger.paint`에 천과 머리카락의 덧칠이 들어 있다. `GraveFleshArt`가 이셀라의 판과 셰이더 구조를 따라 그리고(`GraveBones.fx`), 못 읽으면 `CryptSheet`의 2D 시트로 그린다. 읽고 내리는 때는 이셀라와 같다.
  - 앞치마·치마·머리카락·허리의 사슬과 열쇠, 턱, 매달린 등불, 배를 조인 쇠고리 셋은 `GraveRags`가 틱마다 푼다. 푸는 법은 `IsellaRags`와 같고 등불과 쇠고리를 더했다. 머리카락 11가닥은 `IsellaWeave`가 이셀라와 같은 덩어리로 세운다. 보이는 것만의 일이라 판정에는 쓰지 않는다.
  - **등**(2027-01-01): 뒤 원안(`gpt/concept-back.png`)을 따라 살갗을 기워 붙인 혹등, 꺾쇠와 철사로 물린 비스듬한 틈, 드러난 등뼈, 어깨를 넘어와 쇠고리에 묶인 사슬, 허리의 밧줄과 뼈 묶음을 모형으로 만들었다. 꿰맨 틈은 뒤에서 읽는 공격 신호라 자리와 점 종류를 바꾸지 않았다.
  - 등불과 삽날의 불은 `GraveBody.Signal`이 정한다. 몸의 셰이더, 바닥빛(`WorldRenderer`), 삽날의 불(`VolumeFireArt.AddShovel`)이 같은 값을 읽는다. 밝은 빨강은 치기 0.30초 전부터만 쓴다. 뒤나 옆에서는 등불이 몸에 가리므로 셰이더가 꿰맨 틈 둘레의 등살(점 종류 206~219)에도 새는 빛을 입히고, `WorldRenderer.GraveHaze`가 몸 뒤에 붉은 안개를 깐다. 안개는 판정 범위를 나타내지 않는다. 등불의 빛은 등 둘레까지만 닿아 높이 든 팔과 날이 까맣게 뭉쳤으므로, 날이 등불에서 멀고 높이 떴을 때만 `GraveFleshArt.Glint`가 그 둘레에 작은 주황빛을 더한다. 반경이 날의 높이보다 작아 바닥의 신호는 바뀌지 않는다.
  - 삽의 궤적은 `GraveSweep`이 삽날의 자리에서 띠를 만들고 `KnightSlash.fx`의 `EarthPS`가 흙갈색의 갈라진 끝으로 그린다. 튀는 흙덩이와 먼지, 박힌 자국은 `GraveDirtArt`(`own/monsters/grave_clods.png`), 갈고리와 사슬은 `GraveHookArt`(`own/monsters/grave_chain.png`), 불붙은 금은 `CinderArt.Seam`이 그린다. 끼얹은 흙과 금의 불기둥은 피해보다 조금 먼저 떠나 맞는 순간에 끝까지 닿는다. 파내기의 흙과 소리는 `Gravedigger.Bites`의 세 시각을 읽는다. 흙덩이와, 몸보다 뒤쪽 땅에서 이는 먼지는 `DrawKind.Clod`로 몸과 앞뒤를 가린다.
  - 문에서 나온 뒤와 해골을 들어 던지는 동안에는 `Gravedigger.Shown`이 `EnemyVisual.Shown`(0~1)을 채우고 `FogMath.EnemyAlpha`가 안개 알파와 견줘 큰 쪽을 쓴다. 다른 공격의 조건(`EnemyCtx.SeenClearly`)과는 상관없다. 얼음에 갇힌 틱은 `EnemyThinkSystem`이 `Gravedigger.Freeze`로 적어 두고, 풀린 뒤 첫 진행이 행동 시계를 되돌려 예고를 0.25초 남긴다. 몸과 등불, 소리는 모두 그 시계를 읽으므로 함께 되돌아간다.
  - 날에 얹힌 해골은 던지는 해골과 같은 그림(`GraveArt.DrawSkull`)이고, 던지는 장에서 날이 비어 둘로 보이지 않는다.
  - 도구와 원본은 `G:/Workspace/art-previews/DiabloDefenceRemastered/gravedigger-3d-1231/`에 있다. 굽는 순서는 그 폴더의 README를 본다. 소리는 `sound/`에 있다.
- **구울의 몸**(2027-01-01): 네 발로 돌진하는 일반 적을 실시간 3D 몸으로 그린다. 1/15초 간격으로 132장이고 `GhoulBody.Frame`이 행동 시계로 장을 고른다. 돌진의 시각은 `GhoulChargeArt`와 같다. 발소리와 포효, 눈빛이 그쪽의 장 번호를 읽으므로 손이 바닥을 치는 장이 같은 틱에 보여야 한다. 구간과 시각은 `GhoulBodyTests`가 확인한다. 공격 규칙과 판정은 2D일 때와 같다.
  - `own/monsters/ghoul.rig`(`IsellaRig`, 0.5MB)에 점 1만 8천 개, 면 3만 5천 개와 장마다의 뼈 56개, 점마다 여덟 방향의 GPT 덧칠 색이 들어 있다. 못 읽으면 `ghoul_charge.png`를 비롯한 2D 시트로 그린다. 읽고 내리는 때는 이셀라와 같다.
  - 한 방에 여럿이 나오므로 몸마다 판을 두지 않는다. `GhoulFleshArt`가 화면에 보이는 구울을 큰 판 하나에 모아 그리고 먹선과 줄이기를 한 번에 한다(`GhoulBones.fx`). 판에 다 못 담은 몸은 2D 시트로 그린다. 다 쓰러진 시체는 그림 한 장으로 굳혀 더는 풀지 않는다.
  - 허리의 자락 아홉은 천 대신 뼈 둘짜리 끈이고 `GhoulRags`가 틱마다 푼다. 보이는 것만의 일이라 판정에는 쓰지 않는다.
  - 죽는 동작은 뒤로 무너지는 것과 앞으로 엎어지는 것 둘이고 `GhoulBody.Fall`이 개체마다 하나를 고른다. 벽에 부딪혀 등으로 누운 산 몸은 덧칠의 배 쪽 그늘이 위를 보므로 가슴이 하늘을 보는 만큼 밝힌다.
- **도끼 해골의 3연타**(2026-12-25): `chase_melee`의 `combo`(`light`·`heavy` 피해 배율, `impact` 이펙트)가 있으면 한 번 휘두르는 대신 `AxeCombo`가 돈다. 이때 `cooldown`은 연타가 끝난 뒤 쉬는 시간이다. 몸은 `CryptSheet.BoneCombo`(`own/monsters/bone_combo.bc3`, 2페이지) 78장 × 5방향을 1/30초마다 넘기고 나머지 세 방향은 반전한다. 시각은 `BoneAxe` 하나이며 몸 그림, 내딛는 걸음, 소리, 날의 빛, 궤적, 충돌이 모두 여기서 나온다.
  - `BoneAxeTable`에는 1/60초마다 쥔 손과 날의 두 귀가 화면 어디에 있고 바닥에서 얼마나 들렸는지가 있다. `BoneAxe.Touches`는 두 틱 사이를 여섯으로 나눠 손에서 날 끝까지의 일곱 점을 바닥으로 내려 주인공의 원과 견준다. 세로는 눌린 바닥이라 1.4배로 편다. 막타는 찍은 뒤 끝점만 16px로 넓다.
  - 막타는 `Leap`(45장)에 뛰어들 자리를 한 번 정하고(`LeapTo`) 그 뒤로는 겨눈 쪽도 바뀌지 않는다. 몸이 닿으면 앞으로 더 들어가지 않는다.
  - 감아 드는 동안(`Aiming`) 상대가 `Lost`보다 멀면 `ActionState.Sub`를 `Lowering`으로 바꾼다. 그때부터 `T`는 도끼를 내리는 그림의 시각이고, 이미 그은 궤적이 마저 사그라들도록 연타의 시각은 `DashLength`가 잇는다. 이어 붙일 장은 몸이 가장 비슷한 장이다(1타 뒤에는 64장부터 일어서고, 2타 뒤에는 든 길을 되짚어 내린다). 쿨은 도끼를 내리기 시작할 때부터 다시 센다.
  - 궤적은 `GraveSweep.AddAxe`가 같은 표로 띠를 만든다. 쇳빛 자국은 더해 그리고, 굴절은 `GraveSweep.DrawBend`가 꼭짓점 색에 미는 방향을 담아 `Distortion`의 왜곡 지도에 더한다(`Apply`의 `more`). 굴절이 자국보다 1.5배 오래 남는다.
  - 조각·동작 모형·최종 장은 `G:/Workspace/art-previews/DiabloDefenceRemastered/skeleton-combo-1225/`에 있다. 포장은 `tools/UnitScalePack/README.md`의 "도끼 해골의 3연타"를 본다.
- **좀비의 공격**(2026-12-25): `chase_melee`의 `maul`이 있으면 `ZombieMaul`이 후려치기·덮치기·낚아채기를 고르고 돌린다. 이때 `cooldown`은 한 동작이 끝난 뒤 쉬는 시간이다. `flail`·`catch`·`bite`·`snatch`는 피해 배율, `crawl_hp`는 쓰러진 뒤 남는 체력의 비율, `crawl_speed`는 기는 속도, `overkill`은 다시 일어나지 못할 만큼 넘게 맞은 피해의 비율이다. 어느 동작인지는 `ActionState.Sub`(`ZombieMove`)에 있다.
  - 몸은 `CryptSheet.Zombie`(`own/monsters/zombie_body.bc3`, 8페이지, 그래픽 메모리 약 114MB) 408장 × 5방향을 1/30초마다 넘기고 나머지 세 방향은 반전한다. 걷기와 대기는 기존 시트를 쓴다. `ZombieBody`가 장을 고르고, `ZombieBodyTable`에는 1/60초마다 나아간 거리와 두 손·오른 팔꿈치·입·가슴의 3D 자리가 있다. 걸음, 충돌, 그림이 모두 이 표를 읽는다. `ArmTouches`는 두 틱 사이를 넷으로 나눠 팔꿈치에서 손끝까지를 바닥으로 내려 주인공의 원과 견준다.
  - `DamageResolveSystem`은 체력이 다한 적에게 `ZombieMaul.TryTopple`을 먼저 묻는다. 참이면 `Enemy.Downed`가 서고 적은 그대로 살아 있어 `EnemyKilled`·보상·시체가 생기지 않는다. 소리는 `EnemyToppled`가 죽는 소리를 그대로 낸다. 얼었거나 `shatter_kill` 무기로 다했으면 묻지 않거나 거절한다.
  - 기는 몸의 그림은 시간이 아니라 실제로 나아간 거리(`Enemy.Haul`, 팔 한 바퀴에 40px)로 넘긴다. 팔을 당길 때만 나아가므로 짚은 손이 미끄러지지 않는다. 기던 몸이 숨지면 `CorpseSpawned`의 `PoseFrom`·`PoseTo`가 엎드린 시체의 장을 넘기고, 얼어 깨지거나 숯이 되는 연출도 그 장을 쓴다. 끌린 핏자국은 다른 바닥 자국을 밀어내지 않게 `FloorMarks.Drags`에 따로 둔다.
  - 죽은 척하는 몸(`ZombieMaul.Feigning`)은 공포에 달아나지 않고, 포위 순서와 궁수의 퇴로 견제에서 전열로 치지 않는다.
  - 조각·동작 모형·최종 장은 `G:/Workspace/art-previews/DiabloDefenceRemastered/zombie-maul-1225/`에 있다. 포장은 `tools/UnitScalePack/README.md`의 "좀비의 공격"을 본다.
- **압축 그림 `.bc3`**(`BlockImage`): 그래픽 카드가 압축된 채로 읽는 DXT5 블록(알파를 미리 곱함)을 바이트 자리별로 모아 Brotli로 묶은 파일이다. 시트 정의의 파일 이름이 `.bc3`이면 `TextureStore`가 풀어서 `SurfaceFormat.Dxt5`로 올린다. 처음 쓴 모르덴 시트는 그래픽 메모리가 617MB에서 157MB로 줄었다(2026-12-27에 3D 몸으로 바꾸며 시트를 지웠다). 지금은 해골의 3연타와 좀비, 순례자의 시트가 쓴다. 폭과 높이가 4의 배수여야 하고, 어두운 영역의 색 단계가 조금 거칠어지므로 새 시트에 쓸 때는 게임 화면에서 PNG 판과 견준다.
  - 스프라이트 정의(`Data/sprites`)의 시트도 `.bc3`일 수 있다. 메타(`SpriteMeta`)의 배율은 반드시 3(`AssetScale.Block`)이고, `LoadScale` 설정으로 줄이지 않는다. `ArtAssetValidator`가 배율과 쪽 크기를 검사한다.
- **순례자의 몸**(2026-12-26, 규칙은 6.21): `own/monsters/pilgrim_<차림>.bc3`(지팡이 노인 `staff`, 짐꾼 `bearer`, 앞장 `lantern`)에 열한 동작 188장 × 8방향이 반전 없이 들어 있다. 3D 모형을 굽고 게임 원화의 붓질을 입혀 만들며(`tools/PilgrimSprites`), `tools/UnitScalePack --pilgrim`이 묶는다. 최종 칸과 천 풀이는 `G:/Workspace/art-previews/DiabloDefenceRemastered/pilgrims-1227/`에 있다. 차림마다 다섯에서 일곱 쪽이고, 셋을 합쳐 파일 65MB, 그래픽 메모리 257MB다. 칸은 160×192에 발 (80, 136)이고, 지팡이나 촉수가 멀리 나가는 `swing`·`attack`·`die`만 240×208에 발 (120, 136)이다.
  - 서기·걷기·후려치기·쓰러짐은 클립이고, 나머지 몸짓은 그림 묶음의 `poses`(`SpriteSetDef.Poses`)에 적는다. 어느 장을 그릴지는 `PilgrimBody.Pose`가 `ActionState`에서 고른다. `poses`에 적은 그림은 클립과 함께 미리 읽는다(`ActPreload`).
  - `PilgrimBody.CastTip`은 시전하는 동안 촉수 끝의 바닥 자리와 높이다(방향 8 × 24장). 모으는 볼트(`PilgrimArt.Held`)와 쏘는 자리가 이 표를 함께 쓴다. `PilgrimBody.Staff`는 휘두르는 지팡이의 손과 끝(1/60초마다)이고, `Lunge`는 그동안 달려든 거리다. 지팡이와 촉수의 판정(`StaffTouches`·`LashTouches`)과 굴절 궤적(`GraveSweep`)이 같은 표를 읽는다. 모형이나 동작을 바꾸면 `tools/PilgrimSprites/measure.py`로 다시 잰다.
  - `PilgrimArt.Glow`는 손가락 촛불이 둘레를 비추는 세기다. 쓰러지면 그림 속 불꽃과 함께 꺼진다.
- 예전 이셀라 도약 사격의 기본 원화는 4자세 × 8방향이다(지금은 쓰지 않는다). `tools/PackBossMoves.ps1`에 `G:/Workspace/art-previews/DiabloDefenceRemastered/boss-six-1797663855038/`를 `-Source`, `src/DiabloDefenceRemastered/OwnAssets/bosses/boss_moves.png`를 `-Output`으로 전달한다. 384px 칸의 발 기준점은 (192, 330)이다.
- `tools/PackOssuaryMotion.ps1 -Source G:/Workspace/art-previews/DiabloDefenceRemastered/motion-six-1797676100109`로 중간 자세 47개를 8방향으로 묶어 `OwnAssets/monsters/ossuary_motion.png`에 저장한다. 2배 그림을 19열로 배치하며 칸 크기는 208×204, 발 기준점은 (104, 170)이다. `OssuaryMotion.First`부터 이 시트를 사용한다.
- 기존 공격·기절 시간에 맞춰 구울(3D 몸을 못 읽었을 때의 2D) 벽 충돌과 기상은 12장, 공중 도약은 5장, 해골 궁수 단검은 10장으로 재생한다. 불타는 해골은 사망 마지막 장과 이후 시체에 같은 방향별 위치 보정을 적용한다.
- `tools/PackOssuaryCadence.ps1 -Source G:/Workspace/art-previews/DiabloDefenceRemastered/motion-rate-1797677528209`는 원화와 `registration.json`의 칸·발 기준점·배율·색상으로 `OwnAssets/monsters/ossuary_heavy.png`와 `ossuary_stride.png`를 만든다. 무덤지기 내려찍기와 투척 각 11장, 모르덴 기상 9장을 첫 시트에 넣는다. 비탄의 신부 발사 9장과 좀비 붙잡기 7장은 두 번째 시트에 넣는다. 좀비 붙잡기는 `grab_every`를 쓰는 적이 없어져 게임에는 나오지 않는다(2026-12-25). 두 시트는 16열이며 정면부터 후면까지 다섯 방향을 그리고 대각선과 측면은 발 축을 기준으로 반전한다.
- 신부·좀비의 이동은 기존 보행·부유 시트만 사용하고, 무덤지기는 기존 보행 5장과 그 사이를 계산한 5장(아래 `ossuary_idle`)을 쓴다. 서로 다른 원화를 매 프레임 교차하면 몸통과 발 접지가 흔들린다. 공격과 기상은 한 묶음의 자세를 순서대로 재생한다. `OssuaryCadence`는 내려찍기 7번째, 투척 8번째, 신부 발사 6번째, 좀비 붙잡기 4번째 자세를 실제 판정 시점에 맞춘다. 모르덴은 기상 9장 뒤에 대기로 돌아간다.
- `OwnAssets/monsters/ossuary_idle`(2026-12-22, 2페이지, `tools/UnitScalePack --idle`)은 해골·방패 해골·좀비·무덤지기의 대기 각 10장과 무덤지기 걷기 10장이다. 새 원화가 아니라 기존 시트에서 계산한다. 대기는 첫 장을 발은 고정한 채 휘어 만들고, 걷기는 이웃한 두 장의 움직임을 따라 중간 자세를 만든다(`Tween`). 두 장을 맞춘 결과가 1% 넘게 어긋나면 팔다리가 겹쳐 보이므로 앞 장의 다리를 그대로 두고 몸통만 반 걸음 옮긴다(25짝 중 11짝). 공격·사망·다른 걷기는 기존 시트를 그대로 읽는다. 납골당의 그림 메모리는 약 29MB(3%) 늘었다.
- 적의 독늪, 예고 폭발, 자폭은 피해 발생 시점에 `ProjectileLineClear`로 벽과 기둥을 검사한다. 선형 폭발은 선분 위에서 주인공과 가장 가까운 지점을 기준으로 삼는다.
- `charge`와 `dash`는 예고 시작 때 `ActionState.DashLength`를 정하고 연속 돌진은 매번 다시 계산한다. `overrun`이 양수면 목표 거리(최대 450px)에 이 값을 더하되 기본 거리 `speed × time` 이상을 확보한다. 끝 내려찍기(`end_slam`)는 기본 거리와 예고 지점을 유지한다.
- `DashBody.Steer`는 총 선회각 `turn_degrees`를 기본 시간의 절반에 걸쳐 쓸 수 있는 속도로 제한한다. 선회할 때마다 `DashTurnLeft`에서 사용한 각도를 뺀다. 목표가 앞쪽 시야에 없거나 길이 막히면 추적하지 않는다. 접촉 거리 안에 들거나 전체 이동 시간의 75%가 지나면 직진한다. 아직 꺾을 수 있는지는 `DashBody.Turning`이 답한다.
- 아래 `RoyalCombo`·`RoyalStaff`·`RoyalArcArt`·`Tendril` 항목은 2026-12-29 이전 아르켄의 공격이다. 지금 데이터에는 쓰는 적이 없고 코드만 남아 있다. 균열(`Rift`)과 파장(`ShockRing`)은 `ArkenKing`이 이어 쓴다.
- `RoyalCombo`(옛 아르켄 3연타)는 부채꼴 대신 지팡이의 궤적으로 맞음을 잰다. `RoyalStaff`의 표에는 1/60초마다 쥔 손·구슬·끝의 3D 자리가 있고, `Touches`가 지난 틱과 이번 틱 사이를 8등분해 지나간 자루가 주인공의 원에 닿았는지 본다. 시각은 `RoyalStaff.Clock` 하나이며 판정, 몸 그림(`CryptSheet.Combo`), 3D 지팡이, 내딛는 걸음, 휘두르는 소리가 모두 여기서 나온다. 몸 그림은 처음부터 끝까지 한 장이 4틱이다. 늦춘 2타(`ActionState.Sub`)는 두 장을 되짚었다가 돌아오므로 간격이 그대로다. 예고 시간은 틱의 배수여야 한다. 날아가는 검기가 있으면(`slash`) 시작 거리는 순서표의 `approach` 그대로이고, 없으면 궤적의 날이 넉넉히 닿는 거리까지 다가간다(`RoyalCombo.StartRange`).
- 1·2타의 궤적은 `arc_reach`(왕에게서 바닥으로 잰 px)까지 뻗은 날이 되어 함께 돈다. `RoyalStaff.Blade`가 시각과 구슬 0 → 끝 1에서 바닥 자리와 높이를 돌려주고, 날 끝은 `Trailing`만큼 늦게 지나가 휜다. 켜지는 구간은 `Slices`이고 양 끝에서 자라나고 거두어진다. 맞음(`Slashes`)은 두 틱 사이에 날이 쓸고 간 각도에 주인공이 들었는지로 재고, 벽 뒤와 머리 위는 뺀다. 1타의 날은 예고가 끝나기 직전부터 도므로 `Begin`이 지나온 구간을 마저 잰다. 지팡이에 맞은 타는 날에 다시 맞지 않는다(`ActionState.Hit`).
  - 그림은 `BladeWaveArt`가 소유한 `RoyalArcArt`가 같은 `Blade`로 면을 만들어 그린다. 정점은 날이 지나간 뒤 흐른 시간을 갖고, `RoyalArc.fx`의 `Arc`가 결마다 다른 때에 식혀 끊는다. 벽에 막히는 거리는 휘두름마다 각도별로 한 번 재 둔다(`RoyalCombo.Open`). 소리는 `CueKind.StaffArc`다.
  - 굴절은 `Bend`와 `BladeWave.fx`의 `SlashBend`가 `Distortion`의 왜곡 지도에 직접 더한다(`Apply`의 `more`). 지도의 채널 1은 10px이고, 열 왜곡과 충격파의 세기는 예전대로 6px 기준이라 지도에 쓸 때 바꾼다.
- 아르켄의 검기와 균열은 `ProjectileDef.Wave`(`WaveDef`: 반폭 `width`, 휨 `bow`, 두께 `depth`, 바닥을 달리는 `ground`)가 있는 보통 투사체다. `Projectile.Pos`는 호의 가운데 앞날이고, 맞음은 `BladeWave.Touches`가 지난 틱과 이번 틱 사이에 지나간 호로 잰다. 폭을 13갈래로 나눠 떠날 때 갈래마다 벽까지의 거리(`WaveLanes`)를 재 두므로 기둥에 걸린 폭만 끊긴다. 벽은 여기서만 검사하고 `blocked_by_obstacles`는 끈다. 1·2타는 `RoyalStaff.Cuts`(구슬이 정면을 지나는 틱), 3타는 `Lands`에 떠난다. `ActionState.Target`이 이번 타의 검기를 가리켜 지팡이와 검기가 같은 타에 두 번 때리지 않는다. 그림은 `BladeWaveArt`와 `BladeWave.fx`가 같은 호를 읽어 그린다. 날은 구슬 높이에서 떠나 낮아지고(`Slash`, 바닥에 비친 빛은 `Cast`), 균열은 투사체가 사라진 뒤에도 2.7초까지 남는다(`Rift`, 먼지는 `Plume`, 돌은 `MeteorDebris.AddRift`). 자동 조작은 `BladeWave.Approaches`로 닿을 때와 비킬 쪽을 안다.
- 3타의 파장은 `WaveDef.Ring`인 같은 투사체이고 `BladeWave`의 `Launch`·`Touches`·`Approaches`가 `ShockRing`으로 넘긴다. 투사체는 화면 가로로 날아 이동 거리가 곧 바닥 반지름이 된다. 떠날 때 96방향의 벽 거리를 `WaveLanes`에 재 두고, 맞음은 두 틱 사이에 지나간 물마루의 두께(`depth`)로만 재므로 안쪽은 안전하다. 밀리는 방향은 `BladeWave.Push`가 중심에서 바깥으로 준다. 균열과 파장의 차례는 `BossTactics.RingFinisher`가 페이즈별로 세고, 3타를 젖히기 시작할 때 정해 `ActionState.Sub`에 둔다(`RoyalCombo.Rings`). 전조와 판정이 같은 값을 읽는다.
  - 그림은 `BladeWaveArt`가 소유한 `ShockRingArt`가 그린다. `ShockRing.fx`의 `Heave`는 화면에 이미 그린 바닥을 석판 조각으로 나눠 물마루 높이만큼 들어 올리고 깨진 옆면을 채우며, `Dust`는 뒤따르는 낮은 먼지다. 전조에도 `Heave`를 약하게 쓴다(`Raise`). 구슬의 열은 `Gather`가 `StaffArt`에 넘기고, 잔돌은 `MeteorDebris.AddRing`이 뿌린다.
- 아르켄 연타의 몸은 지팡이 없이 그린 5방향 × 48장(`OwnAssets/bosses/arken_combo`, 2페이지)이고 나머지 세 방향은 반전이다. 지팡이는 `StaffArt`가 `RoyalStaff.fx`로 그리는 3D 메시다. 그린 주먹의 자리(`Hand`)에 자루를 끼우고, 자루의 토막마다 몸 앞에 올지 뒤에 갈지(`Front`)를 표에서 읽는다. 휘두른 자리에는 지팡이가 지나간 면(`Trace`)이 잠깐 남는다. 3타의 구슬이 찍은 자리(`fx_staff_slam`, 절차 그림 `staff_slam`)는 `MeteorArt`가 메테오의 깨진 판·돌 파편을 불 없이 작게 써서 그린다. 바닥은 `Meteor.fx`의 `Break`, 밀려나는 먼지는 `Skirt`, 튀는 석판 조각은 `MeteorDebris.AddSlab`이고, 금과 돌은 `FxEvent.Dir`(휘두른 쪽)로 더 뻗는다. 다른 동작의 지팡이는 아직 원화에 그려져 있다. 원화·프롬프트·동작 모형은 `G:/Workspace/art-previews/DiabloDefenceRemastered/arken-combo-1224/`에 보관하고 `tools/UnitScalePack --arken-combo`로 시트와 표를 함께 만든다.
- `Tendril.Path`는 마디마다 다른 시각에 도는 채찍 모양의 중심선이다(`Turn(time, u)`, 끝은 `Lag`만큼 늦음). 마디와 뿌리 사이의 거리는 그대로여서 닿는 범위는 예고한 반원과 같다. 벽에 막힌 뒤의 마디는 빼고 휘두르는 동안 한 번만 판정하며, 렌더러도 같은 중심선을 쓴다. 예고 외곽선은 곧게 편 `Ray`로 그린다. 독 분사는 두 `barrage`가 같은 조준점을 쓰고 예고 종료 `aim_lock_lead`초 전에 방향과 거리를 고정한다. 회전 탄막은 왕홀 예고와 실제 발사에 `Barrage.WaveAngle`을 함께 쓴다.

④ **페이즈 보탬**(계약 — `PhaseDef`): `clear_projectiles`(bool) — 전환 틱에 `Owner == 자신` 인 적 투사체를 모두 지우고(`on_end` 장판 없이), 지운 자리 중 앞 `rules.enemies.barrage.clear_fx_max`(24)곳에 해당 탄의 `hit_effect`. `sequence`(③).
  `PhaseController` 는 전환 때 시퀀서 슬롯을 지우고 `Cooldown = 새 sequence.start`. 무적은 `invulnerable`(초).
  왕의 묘실은 아르켄의 `BossPhase` 신호를 기준으로 `RoyalHall`이 전환 경과 시간과 처치 후 감쇠를 계산한다. `RoomMesh.fx`는 왕좌의 균열을 세 패스에 함께 적용하고 바닥에는 문장에서 뻗은 뿌리 모형(`RoyalRoots`)을 그린다. 뿌리 재질(`briar`)의 정점은 세 패스에서 함께 흔든다(`Writhe`). 사슬과 낙석도 표시 전용이다.
  왕묘의 촉수는 `TentacleMesh`가 중심선을 따라 매 프레임 짓는 3D 관이다. 좌표는 x = 화면 오른쪽, y = 바닥을 따라 카메라 쪽, z = 위이고 단위는 월드 px이다. `RoomDepth`로 방 메시와 같은 깊이를 써서 기둥과 벽 뒤로 가려진다. 살결(`BakeSkin`)은 이어지는 512px 타일 한 장에 기울기, 살빛, 빨판 구멍을 구워 시작할 때 한 번 만든다.
  자세는 마디의 방향으로 다룬다(`TendrilArt.Writhe`·`Bend`). 섞거나 휘어도 길이가 늘어나지 않고, 끝으로 갈수록 늦게 따라온다. 휘두르기(`Strike`)는 예고 끝 0.3초에 뿌리부터 풀려 `Tendril.Path`에 맞춰지고, 뻗은 몸에 더하는 물결은 판정 굵기를 넘지 않는다.
  배경 촉수(`RoyalGrowth.cs`, `DrawGrowth`)는 유닛보다 먼저 색과 깊이를 그린다. 왕의 촉수(`AddKing`)는 유닛의 색·바닥 y·법선 도장 위에 앞뒤를 견줘 다시 찍고(`DrawBody`, `DrawBodyGround`, `DrawBodyNormal`) 적의 최소 밝기도 함께 받는다. `UnitOutlines`는 촉수를 몸으로 찍어(`cover`) 가려진 왕의 윤곽선이 비치지 않게 한다. 셰이더를 읽지 못하면 `BasicEffect` 단색으로 그린다.
  왕의 촉수가 붙는 자리는 그림의 칸마다 정해 둔다. `tools/SpriteSockets`가 모든 칸에서 어깨 혹의 자리와 살색을 찾아 `OwnAssets/rigs/skeleton_king.json`에 적고, `SpriteRig`는 실제로 그린 텍스처와 원본 사각형으로 그 칸을 찾는다. `WorldRenderer`는 왕(시체 포함)의 그림과 색조를 정한 뒤 `TendrilArt.Attach`에 넘긴다. 눈(`RoyalEye`)과 끊어지는 자리도 같은 점을 쓴다. 자리표에 없는 그림이면 방향별 기본 자리로 붙는다. 그림을 바꾸거나 장을 늘리면 도구를 다시 돌린다(`SpriteSocketsTests`가 원화 해시와 장 수를 견준다).
  촉수는 자리표의 살색 네 단계로 칠하고 왕과 같은 색조·덧빛·시체 어둡기를 받는다. 냉기가 쌓이면 몸의 서리(`RimLight.fx`)가 어깨 혹을 덮은 다음 촉수의 뿌리에서 끝으로 번진다(`RoyalGrowth.fx`의 `Frost`). 화상도 이어진다. 살은 `Burn`으로 그을고, 관의 윗면을 위로 끌어 올린 장막(`Flame`)에 몸과 같은 자리의 잡음으로 불길을 그린다. 식은 `RimLight.fx`의 `Smoulder`를 보스 값(`Flare` 0)으로 푼 것이므로 한쪽을 고치면 다른 쪽도 맞춘다. 자세는 왕의 그림이 다음 장으로 넘어갈 때와 초당 열두 번만 바꿔 2D 프레임과 박자를 맞춘다. 휘두르기와 독 분사 중에는 피할 수 있도록 매 프레임 움직인다.

⑤ **탄 판정**(계약 — `ProjectileDef.HeroHitRadius`, JSON `hero_hit_radius`, 선택): `ProjectilesSystem.HitHero` 의 맞음 = 선분-점 거리 ≤ `p.Radius + (Def.HeroHitRadius ?? hero.Radius)`. 그림·장애물·`on_end`·적 쪽 판정은 그대로. 점은 `hero.Pos`(발 — 시뮬레이션의 주인공 자리, 4.1).
  **판정 점 그리기**(WP5): `hero_hit_radius` 가 있는 적 탄이 주인공에서 120px 안에 하나라도 있으면 주인공 발 자리에 흰 점(반지름 3, α0.9)과 엷은 테(반지름 6) — "판정만 작게" 를 읽게. 시뮬레이션과 무관.

⑥ **생성 사거리**(계약 — `EnemyProjectileSpawn.Range`, 기본 0 = 정의 사거리): `CombatSpawner.SpawnProjectile` 이 0 보다 크면 `RangeLeft` 를 덮는다(바닥액 `range_to_hero`).

⑦ **돌진 몸통 `DashBody`**(WP4 static 도우미 — `charge`(일반 적)·`dash`(패턴 동작) 공용, 기획 8.3 V19·9.5):
- 그림: 달리는 단계에 들어갈 때 `Anim.Play(Attack, loop: true, rate = anim_speed)`, 틱마다 `AdvanceClip`(행동 중에는 8번 `Finish` 가 클립을 돌리지 않으므로 이 도우미가 돌린다). 예고(멈춤) 단계는 지금 그대로.
- 돌진하는 동안 `CollisionSystem.ResolveHero`에서 주인공과 돌진하는 적 사이의 밀어내기만 생략한다. 벽과 다른 적의 충돌은 유지한다. `DashBody.Step`이 직전 이동 선분(`ActionState.From`에서 현재 위치까지)과 목표 사이의 거리가 `Contact + 4` 이내이고 사선이 트였을 때 돌진당 한 번만 `DamageCause.Charge` 피해를 요청한다.
- `dash` 새 매개변수: `chain`(1), `chain_pause`(0.45 — 둘째부터 이만큼 서서 줄 예고), `reaim`(true — 둘째부터 그때 주인공 쪽), `tail`(선택 `{ "projectile", "every": 48, "speed", "damage", "range" }` — 지난 꼬리 자리(`ActionState.Point`)에서 `every` 이상 움직였으면 양옆 ±90° 한 발씩, 생성 금지 규칙), `end_slam`(선택 `{ "radius", "damage", "effect" }` — **마지막** 돌진의 줄 예고가 시작되는 틱에 끝 자리 = `PlacementResolver.Throw(nav, 자리, 방향, speed × time, 몸 반경)` 에 원 예고 + `BlastSpec`, 예고 시간 = 남은 줄 예고 + `time` + 0.15).
- `ActionState.Count`는 현재 돌진 순서, `Sub`는 줄 예고(0), 달리기(1), 회복(2), 후속타 준비(3)를 가리킨다. 둘째 돌진부터 `chain_pause` 동안 새 방향을 예고한다. 돌진이 벽에 막히면 해당 구간을 끝낸다. `stop_chain_on_block`이 켜져 있으면 남은 돌진과 후속타를 건너뛰고 바로 회복한다.
- 모르덴의 2페이즈 `dash.splash`(`{ "projectile", "count", "speed", "damage", "range": [최소, 최대] }`)는 `swamp`와 함께만 쓴다. `Dash.Stride`(84px)마다 디딘 발이 독 장판 안이면 `SwampStep` 신호를 내고 같은 자리에서 `EnemyShots.FireClear`로 양옆에 나눠 쏜다. 방향과 거리는 보스 ID·틱의 `StableHash`로 정해 월드 난수를 쓰지 않는다. 탄이 끝나면 `ProjectileLanded`(Subject = 투사체 정의)를 내며 `FxSystem.Splats`가 자국만 그린다. 비행 높이는 `RotAcidMotion.SpatterHeight`로 계산하고 판정은 지면 좌표를 쓴다. 뿌리는 탄막 `pj_rot_shot`도 같은 자국 신호를 내며 높이만 `ShotHeight`로 따로 계산한다. 두 작은 탄은 한꺼번에 많이 떠서 점광원 대신 `RotAcid.fx`의 `Glow`로 바닥 빛만 더한다.
- `commit_on_warning`은 여러 파도에도 쓸 수 있다. 예고에서 고정한 방향으로 남은 파도까지 쏟고 시야를 다시 묻지 않는다.
- 모르덴의 새 부품은 `FistBlow`·`Pounce`·`Submerge`·`Vomit`·`Linger`다. `FistBlow`는 틱마다 주먹과 팔뚝이 지나간 자리를 재서 닿은 몸만 때린다. `Vomit`은 토한 틱마다 겨눈 자리를 `Enemy.VomitAims`에 남기고 `VomitPath`로 줄기의 자리와 높이를 되짚으며, 판정과 그림이 같은 길을 읽는다. `Submerge`는 잠긴 동안 `LifeState.Emerging`이라 겨눌 수 없다. `Linger`는 동작이 나간 뒤 자세를 되찾는 시간이다.
- 이셀라의 새 부품은 `CinderDrop`·`CinderSnipe`다. 둘 다 사라진 동안 `LifeState.Emerging`이고 `WakeTick`에 깨어나 자리를 옮긴다. `CinderDrop`은 떨어지기 시작하는 틱에 표적이 선 자리를 `ActionState.Point`에 고정하고, 칼질이 아니라 그 자리가 터지는 틱에 한 번만 피해를 준다. `chain`은 잇는 횟수, `pace`는 난타의 빠르기(1보다 느리면 일어서는 것도 같이 느려진다), `finish`는 마지막에 나가는 검기다. `CinderSnipe`는 같은 패턴에서 제 앞에 적힌 동작을 자리마다 되풀이하므로 화살과 길 폭발의 수치를 따로 두지 않는다. 옮길 자리는 표적의 옆과 뒤에서 사선이 트인 곳을 찾는다.
- `rest`(초, 적 정의와 페이즈 정의, 중간 보스만): 공격이 끝나면 `Enemy.RestUntil`까지 다음 공격을 고르지 않고 걷기만 한다. 체력 문턱의 한 번뿐인 공격은 쉬는 중에도 나온다. 페이즈가 물려받지 않으므로 이셀라의 2페이즈에는 쉼이 없다.
- `telegraphed_blast`의 `points.line`은 겨눈 쪽으로 `radius` 간격마다 지점을 놓고 벽에서 끊는다. `stagger`는 지점마다 더 늦추는 시간이다.
- `dash.leap`이 있으면 마지막 돌진은 표적보다 그만큼 앞에서 발을 박고(`follow_up_brace`) 뛰어올라 배로 떨어진다(`follow_up_time`). `spill`은 떨어진 자리에서 밀려 나가는 독물의 고리이고 `RotAcidMotion.Spilled`를 그림과 함께 쓴다.
- 모르덴의 2페이즈 `dash.trail`은 실제 이동 거리가 장판 지름에 닿을 때마다 `GroundHazard`를 남긴다. 돌아올 때 같은 소유자·그룹의 장판이 한 틱 간격보다 오래 남았고 중심 간 거리가 반경의 1.5배보다 가까우면 생성을 건너뛴다. `tail`과 동시에 지정할 수 없다.
- 알(`EggClock`)은 `summon.egg`(`EggParams`)가 있을 때만 생긴다. `Summon`이 뿜는 틱·떨어지는 틱·깨기 시작하는 틱과 `WakeTick`을 정하고, `EnemyThinkSystem`이 틱을 지나며 `Emerging → Active`와 `EggLanded`·`EggHatched` 신호를 낸다. 기절·동결이면 남은 일정을 한 틱씩 민다. `WakeTick`에 `Egg`를 비우고 밀림 저항을 되돌린다. 피해로 죽은 알은 `DeathHooksSystem`이 `EggBurst`와 `CorpseSpawned.Egg`로 알린다.
- 틈에서 나오는 새끼(`CrawlClock`)는 `royal_combo.brood`(`RiftBroodParams`)가 있을 때만 생긴다. 균열 투사체가 떠나는 틱에 `RiftBrood.Hatch`가 자리·방향·나오는 틱을 한꺼번에 정한다. 자리는 `BladeWave.Fissure`가 돌려주는 금 위이고, 벽에 끊긴 길이(`WaveLanes`) 안에서 가장 넓게 벌어진 곳(`Widest`)으로 옮긴다. 금의 모양은 `BladeWave.fx`의 `Path`와 같은 식을 C#에서 다시 계산하므로 한쪽을 바꾸면 다른 쪽도 바꾼다. `EnemyThinkSystem`이 `Emerging → Active → 움직임`을 알과 같은 방식으로 넘기고, 머리가 나오는 틱에 `LarvaSpawn` 신호를 낸다.
  - 그림은 `Larva.fx`의 `Climb`이 걷는 몸을 등뼈를 따라 휜다. 땅속에서 곧게 올라와 입술에서 둥글게 돌고 바닥에 눕는다. 바닥 아래는 잘라 낸다. 새 자세나 메시는 없다. `BladeWaveArt`는 나오는 자리의 틈을 조금 넓히고 `MeteorDebris.AddSpill`로 잔돌을 민다.
  - 균열은 시체보다 뒤에 그린다. 균열이 열린 뒤 그 위에 쓰러진 몸은 `BladeWaveArt.Covers`로 골라 바닥 y 버퍼에 유닛처럼 적어야 틈에 덮이지 않는다.
- 부패 기생체의 `spit`은 `PackTactics`가 24틱 간격으로 한 마리씩 허락하고, 소환한 보스의 현재 패턴에 `barrage`가 있으면 막는다(`HostSpraying`).
- `LarvaArt`는 `rot_larva.mesh`가 있으면 새끼와 알을 실시간 3D로 그린다. 월드 타깃을 걸기 전에 한 마리당 72×64 월드 px 칸(6×6, MSAA 4)에 그려 두고, `WorldRenderer`는 유닛 그림의 텍스처·원본·대상 사각형만 그 칸으로 바꾼다. 그래서 깊이 순서·가림 윤곽·피격 번쩍임·그림자는 스프라이트와 같은 길을 쓴다. 칸이 모자라거나 메시가 없으면 스프라이트로 그린다.
  - 자세는 정점 자리·법선을 담은 정점 버퍼이고 `Larva.fx`가 이웃한 두 자세와 넘어오는 앞 자세를 섞는다. 뼈대는 없다. 알의 막은 뒤쪽 면을 먼저, 앞쪽 면을 나중에 반투명으로 그려 속의 새끼가 비친다.
  - 다 쓰러진 몸과 빈 껍질은 따로 둔 시트(8×8)에 한 번 옮기고 다시 그리지 않는다. 새 판은 `World`가 바뀌거나 시각이 0.25초 넘게 되돌아갈 때만으로 본다. 보간한 시각은 한 틱 안에서 조금 뒤로 갈 수 있다.
- 모르덴은 살아 있는 벌레가 한 번에 토하는 수보다 적으면(`Vomit.Hungry`) 복부 파열에서 한 주기가 지난 뒤부터 토하기를 먼저 고른다. 장판이 남아 있으면(`Vomit.Drying`) 분사를, 탄이 날고 있으면(`Barrage.Flying`) 토하기를 미룬다. 포식 성공 시 `DevourHasteUntil`까지 공격 클립을 쓰는 패턴의 재사용 속도만 높인다.
- `charge` 는 매개변수를 바꾸지 않는다(데이터 그대로 — 그림·판정만 바뀜).

⑧ **`teleport` 동작**(WP4, 여러 틱, 목록의 마지막):

```json
{ "type": "teleport", "min": 150, "max": 210, "vanish": 0.25, "appear": 0.6, "tries": 8, "telegraph": "fx_warning_circle", "effect": { "effect": "fx_spark", "scale": 1.5 } }
```

- `Begin`: 자리 고르기 — `Rng` 각 `tries` 번: 주인공 + 방향 × U(min, max) 를 `PlacementResolver.TryPlace(몸 반경, PlaceReach(주인공, path_detour, FromHero: true))`, 주인공에서 `min` 이상인 첫 자리. 없으면 제자리. 자리 = `ActionState.Point`. `InvulnUntilTick = max(지금 값, Tick + 틱(vanish + appear))`.
- `vanish` 동안: 제자리 `Hold`, `Enemy.FadeOutTick`(WP4 조각 — 시작 틱)으로 `Visual.AlphaMul` 1 → 0.
- `vanish` 끝 틱: 떠난 자리에 `effect`, `Pos = PrevPos = 자리`, `Life = Emerging`, `WakeTick = Tick + 틱(appear)`, `Enemy.HiddenUntilTick = WakeTick − 틱(0.15)`(그때까지 `AlphaMul` 0, 남은 0.15s 에 0 → 1), 자리에 원 예고(`TelegraphSpawn` Circle, 반경 = 몸 반경 + 30, `appear` 초, `Blast` 없음) → Done.
  `Emerging` 은 지금 규칙대로 조준·맞음·분리 대상이 아니고(4.8 `IsTargetable`) EnemyThink 1번에서 깰 때까지 `Hold` — 다음 순서 칸(나타남 고리)은 깬 뒤에 시작한다. 보스 막대·늘 보임은 그대로.
- 예고 필수: `appear ≥ telegraph_min`(로딩 검사).

⑨ **규칙·데이터**(WP4 데이터): `rules/enemies.json` — `rules.enemies.barrage = { "spawn_clear": 48, "telegraph_min": 0.4, "clear_fx_max": 24 }`(계약 — `RulesDefs`), `rules.caps.enemy_projectiles` 200 → 280.
  `enemies/bosses/act1.json` — 해골왕 다시 짬(기획 9.5 두 표: `patterns` = 내려치기 + P1 순서 패턴, 페이즈 `p2`(hp_below 0.7)·`p3`(0.4) 의 `add`·`sequence`·`clear_projectiles`·무적 1.5·발광·속도 70·75, 옛 `fire_fan`·`raise` 는 지움),
  모르덴 `spit`·이셀라 `volley`(패턴 차례 = 일으키기 둘 → 불비 → 연사 → 부채)·`fire_fan` 쿨 3.5·탄 `pj_ash_arrow`, 같은 파일 `projectiles` 에 새 탄 넷(기획 13.7). `stages/stage_cathedral.json` "보스 중" 40/1.2. 구울 데이터는 그대로.

⑩ **확인 옵션 `--boss-hp <0~1>`**(계약 — `RunOptions.BossHp` float?, 파싱 WP7 `DevOptions` 이음새): `EnemyFactory.Create` 가 정의 `rank` 가 `miniboss`·`boss` 인 적을 만들 때 `Hp = MaxHp × 값`. 첫 틱의 `PhaseController` 가 문턱대로 페이즈를 넘긴다(전환 연출 포함). 개발 옵션(저장 보호), (0, 1] 밖이면 옵션 오류.
  확인 길(게임): `--room 1:9 --boss-hp 0.69 --god --level 25 --weapons magic_missile:8,fireball:8 --autoplay --capture <임시>\p2.png --capture-at 8,14,20 --quit-after 24`(Core 시나리오는 같은 옵션을 `RunOptions` 로).

⑪ **자동 조작 탄 피하기**(WP4 `AutoplayPolicy`, 기획 15절 v0.9.5 — 결정적, 난수 없음):
- `Dodge(world)`: 주인공 200px 안 적 투사체 p 마다 v = p.Vel, r = 주인공 − p.Pos. 다가오면(v·r > 0) t* = clamp(v·r / |v|², 0, 0.8), 가까움 d = |r − v t*|. d < p.Radius + (HeroHitRadius ?? 몸 반경) + 10 이면 비킴 = normalize(r − v t*)(d ≈ 0 이면 v 의 왼쪽 수직) × (1 − t*/0.8) × 2.0 을 더함.
- `BossOrbit(world)`: 방이 생존 단계이고 `rank: boss`(생성이 멈춘 정예 방이면 중간 보스)가 살아 있으면 거리 dist 를 [180, 280] 로 — dist < 180 이면 멀어지기, > 280 이거나 벽에 가리면 다가가기(길 방향) × 0.6(띠 끝 40px 에서 서서히), 그리고 접선 × 0.4. 도는 쪽(`_orbitSide`)은 처음에 방 가운데 기준점에 가까워지는 쪽으로 정하고 막힐 때만 바꾼다.
- `Decide` 는 `Avoid`·보석·정리 쫓기·`EdgePull`·`BossOrbit` 의 합만 낸다. 탄은 그 다음 `Settle` 이 본다.
- **발 붙들기**(2026-12-26): `Next` 의 마지막 이동은 `Settle`(예고 안이면 `Commit(WarningEscape)`)을 거친다. `Steady` = 합을 틱마다 15% 씩 따라가고(`SteadyRate`), 60도 넘게 꺾은 뒤 `HoldTicks`(30) 안에는 다시 꺾지 않으며, 합이 작으면 선다.
  `Struck(dir)` 이면 떠난 쪽 → `Dodge` 에 가까운 안전한 16방향(`Slip`) 순으로 비키고, `Enters(dir)`(30px 앞이 예고 안)이면 선다. 예고가 둘 이상이면 `WayOut` 이 모두에서 벗어나는 가장 짧은 쪽을 고른다. 상태(`_drift`·`_held`·`_turnTick`·`_orbitSide`)는 `BeginWorld` 에서 비운다. 시험 `AutoplayStepsTests`.

**B. 달리기와 회피 대시 (2026-12-13)**

⑫ **명령**. `CommandButtons.Sprint`(비트 21)는 Shift를 누르고 있는 동안 유지한다. `CommandButtons.Blink`(비트 11)는 Space를 누른 첫 틱에만 보낸다. 명령과 저장에 쓰이는 `blink` 이름은 유지한다.

⑬ **상태**. `Hero.Stamina`와 `StaminaDelay`는 잔량과 회복까지 남은 초다. `Sprinting`은 달리기 여부, `Exhausted`는 소진 후 달리기 제한이다. 대시는 `DashTime`, `DashDistance`, `BlinkDir`, `BlinkInvulnTime`으로 진행한다. 거절 시 `BlinkDeniedTick`을 기록한다.

- 방을 시작하거나 이전 방의 장비와 숙련을 복원한 뒤 `HeroBlink.Fill`이 스태미나를 채우고 회피 상태를 초기화한다.

⑭ **규칙**. `rules.hero.blink`에 스태미나 상한·달리기 배율·초당 소모·회복 속도·회복 대기·대시 비용·지속 시간·거리·무적 시간·최소 거리를 둔다. 수치는 기획 3절을 따른다.

⑮ **능력치**. `blink_charges`는 최대 스태미나, `blink_cast`는 회복 대기 시간, `blink_recharge_pct`는 회복 속도 증가율이다. `blink_distance`와 `blink_invuln`은 대시 거리와 초반 무적 시간을 늘린다.

⑯ **패시브 레벨별 효과**(계약 — `PassiveDef.Levels`, JSON `levels`, 선택): `IReadOnlyList<IReadOnlyDictionary<StatKey, float>>`, `levels[k]` = Lv(k+1) 에 더하는 값. `HeroStats` 합산 = `per_level × L`(지금) 또는 `levels[0..L−1]` 의 합. 둘 다 적으면 오류, `levels` 길이 ≠ `max_level` 이면 오류(13.5 보탬).
  `blink_mastery`(회피 숙련) 레벨별 효과는 기획 6절을 따른다. 최대 스태미나가 늘면 `HeroStats.Recompute`가 증가량만큼 즉시 채운다.

⑰ **진행**. `HeroControlSystem`에서 물약 처리 뒤 `HeroBlink.Step`이 이동 입력 또는 현재 방향을 사용한다.
1. 대시할 공간을 `PlacementResolver.Throw`로 확인한다. 거리가 부족하거나 스태미나가 모자라거나 이미 대시 중이면 소모 없이 거절한다.
2. 성공하면 시전과 넉백을 끊고 방향을 고정한다. 남은 거리 비율은 남은 시간 비율의 제곱이다. 매 틱 이동량을 속도로 변환해 보행과 같은 이동·충돌 처리를 거친다.
3. `CollisionSystem`의 벽·문 처리 후 `HeroBlink.FinishMovement`가 달리기로 실제 전진한 경우에만 비용을 낸다. 대시와 달리기는 같은 스태미나를 쓰며 소모한 틱에는 회복하지 않는다.
4. `WeaponsSystem`이 시전 시작 때 `HeroBlink.SpendForCast`로 대시 비용을 남기고 스태미나를 차감한다. 채널은 시작할 때만 낸다. 유도 주문의 발사 대상이 없으면 `SpellStaminaPaid`만큼 환불한다. 대시로 시전을 취소하면 환불하지 않는다.

⑱ **무적**. 대시를 시작한 틱부터 `BlinkInvulnTime` 동안 적 탄과 적 몸을 통과하며 일반 피해·넉백을 무시한다. `IgnoreInvuln`은 예외다. 마지막 한 틱 이상은 무적이 없다.

⑲ **신호·소리**. `CueKind.Blink`는 시작 시 한 번 `ui.blink` → `snd_blink`를 재생한다. `BlinkDenied`는 소리 없이 HUD에서 알린다.

⑳ **입력·HUD**. 창이 열리면 Space는 선택 키로만 동작한다. 물약 위의 스태미나 막대에 대시 한 번에 필요한 최소량을 표시한다. 막대와 대시 칸에 마우스를 올리면 비용과 회복 규칙을 보여 준다.

㉑ **그리기와 소리**. `staff_mobility`의 8방향 달리기는 16프레임, 회피는 8프레임이다. 걷기와 달리기 사이에서 발의 위상을 유지하고 대시는 남은 시간에 맞춰 한 번 재생한다. `HeroMovementAudio`에서 3D 몸의 발소리는 보이는 발이 땅에 닿는 장에 낸다(`LiveHero.Falls`). 3D 몸이 없으면 실제 이동 거리로 낸다. 짧게 왕복하거나 멈추며 앞 걸음에 바짝 붙은 발은 어느 발이든 5dB 여리게 낸다(`SoundPipeline.StepLevel`). 두 발의 세기 차이와 겹치면 발이 빠진 것처럼 들린다. 둘이 똑같이 울리면 발소리가 두 번씩 뭉쳐 들린다. 망토 소리는 걸음마다 똑같이 찍지 않고 천 풀이의 끝단 빠르기(`CapeCloth.Sweep`)를 따른다(`CapeRustle`, 2026-12-30). 뛰어나가거나 돌아서며 자락이 갑자기 휘날리면 바람을 가르며 크게 쓸고, 걸어 나서거나 멎거나 서서 쏠 때는 깃이 비벼지며 다리에 눕는 소리를 낸다. 고르게 걷고 뛰는 동안은 자락이 거의 처져 있어 발을 디디고 0.1초 뒤에 작게만 낸다. 크게 쓸 때가 발소리와 같은 크기이고 나머지는 그보다 6~10dB 여리다. 대시 중에는 내지 않는다. 숨소리는 달린 시간과 스태미나 비율로 결정한다. 대시 중에는 발소리가 나지 않는다.

㉒ **자동 조작·해시**: WP4 `AutoplayPolicy.ShouldBlink`(기획 15절 — ⓐ 다가오는 탄 0.3s 안 탄 반경 + 판정 + 2, ⓑ 적 `Telegraph` Line 띠 안, ⓒ 체력 < 50% ∧ 닿은 적 ≥ 3. 대시·회피 무적 중이 아니고 스태미나가 충분함. 방향 = ⑪ `Dodge` 합(0 이면 위협에 수직·방 가운데 쪽), `Throw` 거리 < 80 이면 반대쪽, 그래도면 쓰지 않음).
  `StateHasher`는 스태미나·회복 대기·달리기·소진 여부와 대시 시간·거리·방향·무적 시간을 포함한다.

- **결정성**: 탄막의 난수는 `World.Rng.Ai`(벽 빈틈·순간이동 자리)뿐이고, 파도 시각은 틱 정수, 순간이동은 시뮬레이션 안이다. 소리·그리기(판정 점·덧칠)는 시뮬레이션을 읽기만 한다.

### 6.21 길 스테이지 `stages[].road` (2026-12-26, `docs/story.md` 4절의 숲길)

방을 정리하며 나아가는 액트가 아니라, 긴 맵 하나를 걸어 지나며 구간마다 싸우는 스테이지다. 지금은 둘이다. `stage_forest`는 새 게임이 시작되는 곳이고, 그 끝의 성문을 지나면 `stage_shrine`(절벽 위 제사장)이다. 제사장은 `legs`가 빈 길이라 싸움이 없다. 서쪽 묘지 철문 안의 계단을 내려가면 납골당 판이 시작되고, 그 판이 끝나면 제사장의 관 곁에서 깨어난다. 멈춘 자리는 슬롯에 저절로 남는다(8.3).

| 칸 | 뜻 |
|---|---|
| `rooms`·`room_maps.passage` | 방은 `kind: passage` 하나, 맵도 하나 |
| `road.spell` | 이 길에서 주인공이 지닌 하나뿐인 주문. 마나를 쓰는 주문이어야 한다 |
| `road.end` | 숲길에서는 문지기가 깨어나는 기준점. 마지막 전투가 없는 길에서는 도착 지점 |
| `road.start` | 주인공이 서는 앵커(없으면 맵의 시작 자리). 제사장은 끊긴 다리 `bridge` |
| `road.door` | 다른 스테이지로 가는 문. `at`(마지막 구간이 끝날 때까지 막는 선. 늘 열려 있는 문은 비운다), `sill`(넘으면 지나간 것으로 보는 선), `to`(건너갈 스테이지) |
| `road.altar` | 어둠 파편을 바치는 제단의 앵커. 그 앞 118px(땅 기준) 안에서 `F`로 영구 강화 창을 연다. 납골당에서 한 번이라도 돌아왔거나 파편이 있어야 열린다 |
| `road.gifts[]` | 놓여 있는 물건(`pickup`, `at`) |
| `road.legs[]` | 싸우는 구간. `in`·`out`(들어오고 나가는 길목), `wake`(이 구간에서 쓰러지면 깨어나는 자리), `folk[]`(`enemy`, `at`, `prays`, `statue` 석상으로 서 있다가 깨어남, `again` 한 번 깨어난 뒤에 기다리는 자리), `statues[]`(깨어나지 않는 석상). `out`이 없는 마지막 구간에서는 무리를 모두 쓰러뜨리면 `road.door`가 열린다. 문이 없는 길이면 거기서 끝난다 |

- 자리는 모두 맵의 앵커 이름이다. 길목은 `이름`과 `이름_to`를 잇는 선이고, 무리는 `이름`에 서서 `이름_to`를 바라본다. 빠진 앵커, `next_act`, `spawn_intervals`는 데이터 검사가 막는다.
- **액트가 아니다**: `RunPlanner.Root`와 액트 깊이를 셀 때 빠지므로 납골당 판의 번호·씨앗·기록이 바뀌지 않는다. 문·레벨업·영구 강화·판 기록·결과 화면이 없다.
- **진행**(`Sim/Road/RoadFlow`, `RoomFlow`의 생존 단계가 부른다)
  - 주인공이 나가는 길목 112px(땅 기준, 두 칸 반) 안에 들거나 구간 안에서 주문을 쓰면(맞지 않아도) 앞뒤 길목이 함께 막힌다. 0.33초 뒤 가까운 순례자부터 0.22초 간격으로 돌아본다.
  - 안에 있던 무리가 모두 쓰러지면 0.83초 뒤 열리기 시작하고, 다시 1.28초 뒤에 지나갈 수 있다.
  - 처음 겪는 휘두르기나 후려치기 앞에서 한 번만 시간이 느려진다(0.3초부터 1.1초 동안 0.35배).
- **막힌 길목** `World.Barriers`(`Barrier` = 선분): 맵의 충돌 격자는 방을 만들 때 한 번 굳으므로 따로 둔다. 이동 뒤에 `Barrier.Hold`가 떠난 쪽으로 밀어내고, `NavWorld.Clearance`와 `ProjectileLineClear`가 선을 함께 본다. 플로우 필드는 선을 모르지만, 구간 안은 길이 트여 있어 문제가 없다.
- **쓰러지면**: `PlayScene`이 화면을 어둡게 했다가 `RunSession.Rewake`로 같은 방을 새로 연다. 판은 이어지고, 쓰러뜨린 적과 마지막 구간은 `RunState.Road`(`RoadMemory`)가 기억한다. 길에 놓인 물약은 다시 놓이고, 깨어난 주인공은 체력 물약 하나를 지닌다.
- **성문**(2026-12-28 사용자: 기사가 다 쓰러진 뒤 컷신, 컷신이 끝나면 문이 열리고 그 문으로 들어가면 제사장)
  - 규칙(`RoadFlow`): 문지기가 쓰러지고 `Settle`(4.5초 = 쓰러지는 동작 3.3초 + 1.2초) 뒤에 `RoadState.DoorTick`이 선다. `Swing`(100틱) 뒤 문의 선을 `World.Barriers`에서 치우고, 주인공이 `sill`을 넘으면 `RoomPhase.Exit`이다. `RunSession.Advance`가 `to` 스테이지로 건너간다(`Cross`). 규칙은 컷신을 모르므로 컷신 없는 자동 조작도 같은 길을 지난다.
  - 장면(`PlayScene`): `DoorTick`이 서면 1.6초 어두워지고 `RoadFlow.StandAtDoor`가 주인공을 문 앞에 세운 뒤 `FilmCut.Unlock`(0~31.7초)을 튼다. 문이 다 열리기 전에 화면이 어두워지며 끝나고, 게임 속 문이 그때의 각(`WorldRenderer.DoorAjar`)에서 이어 열린다. `sill`을 넘으면 `FilmCut.Through`(32.3~40초)를 틀고, 끝나면 제사장에서 1초 동안 밝아진다. 두 컷은 저마다 건너뛸 수 있다. 자동 조작은 `--cutscene`을 줄 때만 컷신을 튼다.
  - 문짝(`SwingGate`): 방 메시에 구워진 문짝을 읽을 때 떼어 안쪽으로 돌린다. 문 뒤의 숲 바닥은 걷어 내고 문 앞 포석을 두 번 옮겨 돌길을 잇는다. 이 길은 열린 문틈으로만 보인다. 자리·너비·문턱 높이·문 너머 달빛은 `sky.json`의 `door`가 준다.
- **묘지 철문**(2026-12-28 사용자: 컷신 원화처럼 철문으로 납골당에 간다): 제사장의 `road.door`에는 `at`이 없어 처음부터 열려 있다. 주인공이 문턱 `crypt`를 넘어 45px(땅 기준) 안에 있으면 `RoomPhase.Exit`이다. 문턱을 끝없는 직선으로 보면 나선 계단을 걷다가도 넘게 되므로 거리를 함께 본다. `to`가 길이 아니라 액트면 `RunSession.Advance`로 건너가지 않는다. `PlayScene.Descend`가 `Journey.Descend`로 새 판을 연다. 방 순서·시작 마법서·영구 강화·기록은 납골당 판의 규칙 그대로다.
- **성문 컷신**: `Cinema.Gate.cs`와 `Cinema.fx`는 전신과 흉갑 그림의 황동 잠금쇠를 맞춰 확대한다. 목에서 늘어진 팔은 `fallen.png`·`sentinel.png`·`cage.png` 세 장에 같은 그림으로 들어 있다. 문짝 바깥은 `cage.png`에서 읽으므로(`Grating`) 셋 가운데 하나만 고치면 확대하는 도중에 팔이 사라진다. 게임에서 쓰러지는 팔(`KnightArm`의 `Die`)도 같은 왼쪽 어깨 너머로 늘어져 컷신과 이어진다. 흉갑이 열린 뒤 배율을 고정한 채 손과 열쇠를 옮긴다. 돌길의 보폭에 시선과 손, 발소리를 맞춘다. 열쇠를 넣고 뺄 때는 옆모습을 쓴다. 돌릴 때는 정면 원화의 손잡이와 잠금통을 같은 축에 맞춘다. 문을 밀 때는 등 뒤에서 손목을 각 문짝과 함께 회전시키고 어깨와 손목을 기준으로 팔꿈치 위치를 구한다. 손을 놓으면 아래팔이 윗팔과 망토 뒤로 내려간다. 카메라가 오른쪽 어깨 위로 지나가면 제사장 전경이 보인다.
- **순례자**(`Parts/Pilgrim`, 부품 이름 `pilgrim`): 깨어나기 전에는 비석을 보거나 빌기만 한다. 깨어나면 땅 기준 거리로 168px 안에서 지팡이를 휘두르고(`swing_cooldown`마다), 88px 안에서 촉수로 후려치고, 124~360px에서 `spell` 볼트를 쏜다(`bolt_cooldown`마다). 셋 중 하나만 휘두르거나 쏘고, 넷이 깨어 있으면 하나가 휘두르는 동안 다른 하나가 쏠 수 있다. 190px보다 멀면 최대 2.3배까지 서두른다. 공격을 시작하고 0.4초 안에 맞으면 멈추지만, 다음 공격까지 한 번뿐이다.
- **문지기 기사**(`Parts/GateKnight`, 부품 이름 `gate_knight`, 2026-12-27): 마지막 구간의 보스다.
  - 동작은 `Core/Art/GateKnightMoves.cs`의 악보 하나에서 나온다. 규칙(칼 판정, 몸 돌리기, 나아가는 길, 내려찍는 자리)과 그림(뼈, 궤적, 흙)이 같은 표를 읽으므로 보이는 칼날이 곧 판정이다. 표는 `tools/GateKnight`에서 뽑고 손으로 고치지 않는다.
  - 한 틱 사이에 칼날이 쓸고 간 자리가 주인공의 몸통 높이에서 몸에 닿으면 맞는다(`GateKnightBody.BladeTouches`). 한 번 휘두를 때 한 번만 맞는다.
  - 고르기: 거리·바라보는 각·빈도 표(`First`, 투구가 떨어진 뒤 `Later`)에서 뽑는다. 지난 두 동작은 덜 고르고 긴 동작 둘을 잇달아 하지 않는다. 쉬는 동안에는 142px쯤에서 옆으로 돌고, 214px보다 멀면 달린다. 투구가 떨어진 뒤의 첫 공격만은 정해져 있다. 손바닥 내려치기(`Flail`)이고, 104px보다 가까우면 베고 손으로 훑는다(`Sweep`). 206px보다 멀면 다가온 뒤에 치되 4초 안에 닿지 못하면 평소처럼 고른다.
  - 찌르기(`Thrust`)는 돌진기다(2026-12-28 사용자 "찌르기도 돌진기면 좋겠는데"). 126~420px에서 고른다. 뒤로 물러서 칼을 허리에 겨눈 뒤 세 걸음을 달려들어 찌르고, 나아가는 거리는 207px쯤이다. 달리기 시작한 뒤 0.16초만 표적 쪽으로 돌고 그 뒤로는 방향이 굳으므로 옆으로 비키면 지나친다.
  - 투구가 떨어진 뒤에는 콤보 끝에 목의 손이 한 번 더 친다(`Encore`, 2026-12-29). 베기·달려들기·옆으로 빠지기 뒤에는 손바닥 내려치기(`Slap`)다. 곧게 나가는 찌르기(`Thrust`)와 늦게 내려찍기(`Late`)는 상대가 대개 옆으로 비켜서 피하므로 그 뒤에는 옆으로 긁어 올리기(`Rake`)다. 때는 `GateKnightBody.Encore` 표에 있다. 치기 0.52초 전, 칼의 판정이 끝난 뒤에 정한다. 상대가 손 닿는 데 남아 있을 때만 `GateKnightParams.Encore`(0.8) 확률로 치고, 덧친 뒤에는 다음 동작으로 잇지 않는다. 긁기는 0.21초 동안 바닥을 쓸며, 길 전체가 상대 쪽으로 좌우 90°까지 돌아간다(`RakeTurn`, 치기 0.20초 전에 굳는다). 그대로 서 있으면 맞는 자리일 때만 시작한다(`RakeCovers`). 몸 앞쪽만 쓸던 처음 판은 상대가 대개 칼 옆으로 비켜나 있어 헛손질이 됐다. 공중제비로 내려찍은 뒤(`Leap`·`Triple`·`Flips`)에는 하지 않는다. 늘 주인공이 때릴 차례로 남긴다(2026-12-30 사용자, 긁기를 `Leap`·`Triple`에서 `Late`와 `Thrust`로 옮김). 팔은 몸의 동작 표와 따로 풀리므로 악보는 그대로다.
  - 손의 공격은 소리로 먼저 알린다(2026-12-30). 바닥 쓸기와 큰 내려치기, 덧치기는 닿기 0.45초 전에 손목의 사슬이 채인다(`CueKind.KnightReady`, `ReadyLead`). 덧치기를 하지 않는 콤보 뒤에는 나지 않으므로 들리면 반드시 온다. 닿는 소리는 큰 손바닥(`knight_palm`), 덧치기 손바닥(`knight_slap`), 손톱으로 긁기(`KnightRake`)로 나눈다. 휘두르는 바람 소리도 덧치기(손바닥과 긁기)와 바닥 쓸기는 저음을 덜어 낸 것(`knight_lash_light`)을 써서 큰 손이 더 무겁게 들린다. 덧치는 손바닥에 맞은 틱에는 주인공의 신음이 조금 물러선다(`SoundRouter.SlapHurt`). 땅에 손을 박는 소리(`knight_dig`)는 때리는 것이 아니므로 짧고 작다. 칼 내려찍기 소리를 같이 쓰면 뒤이어 솟는 손 넷까지 다섯 번 치는 것으로 들린다. 투구가 떨어질 때는 목이 터지고(`KnightBurst`), 투구가 처음 바닥에 닿고(`KnightHelmet`, `KnightHelm.LandAt`), 팔이 펴지는(`KnightEmerge`, `GateKnightBody.EmergeAt`) 세 소리가 차례로 난다. 땅에서 손이 잇달아 솟을 때 둘째부터의 전조는 앞 손이 솟는 소리와 같은 순간에 시작하므로, 0.18초 비운 짧은 소리(`knight_swell_next`, `GateKnight.Following`)를 쓴다. 때리는 시각과 범위는 그대로다.
  - 동작 사이의 이음은 둘이다. 첫 칼 뒤의 되베기(`Follow`)와, 자세를 되찾지 않고 다음 동작으로 넘어가는 것(`Chain`)이다. 되베기를 늘 이으면 한 동작마다 두 번 굴러야 해서 스태미나가 남지 않으므로 확률로 둔다. 주인공이 이미 닿지 않는 데까지 물러났으면 되베지 않는다. 공중제비로 내려찍는 `Leap`, `Triple`, `Flips`는 다음 동작으로 넘어가지 않는다. 내려찍은 뒤는 늘 주인공이 때릴 차례다(2026-12-28 사용자 "공중제비 내려찍기 뒤에는 다른 동작 안 잇게 해줘").
  - 난이도는 자동 조작 32판으로 맞췄다. 이기기까지 평균 `average` 2.8번, `expert` 1.5번이었다(체력 780, 피해 15, 쉬는 시간 0.8초와 0.45초). 그 뒤 사용자 요청으로 쉬는 시간을 1.3초와 0.9초로 늘려 `average` 1.4번, `expert` 1.1번이 되었고, 찌르기를 돌진기로 바꾼 뒤에도 같다(2026-12-28, 48판). 손의 덧치기를 넣은 뒤에는 `average` 1.5번, `expert` 1.2번이다(2026-12-29, 80판. 덧치기를 끄면 1.4번과 1.2번). 긁기가 상대 쪽으로 돌게 한 뒤에는 `average` 1.5번, `expert` 1.2번으로 같다. 공중제비로 내려찍은 뒤의 이음과 덧치기를 뺀 뒤에는 `average` 1.3번, `expert` 1.2번이고, 찌르기 뒤의 덧치기를 긁기로 바꾼 뒤에도 같다(2026-12-30, 240판). 찌르기는 옆으로 대시하면 칼이 오기 0.55초 전부터 닿는 순간까지 언제 눌러도 피하지만, 가까이서 뒤로만 물러서면 맞는다.
  - 석상(`RoadState.Stones`)은 몸도 투사체도 막는다. 깨어나는 동안과 투구가 떨어지는 동안에는 다치지 않는다.
- **그리기**: 막히는 모습은 `BrierGate`, 조작 안내는 `UI/RoadGuide`가 `World.Road`를 읽어 그린다. 안내는 한 번에 한 줄이고, 그 동작을 하면 다시 나오지 않는다.
- **자동 조작**: `AutoplayPolicy.RoadWay`가 맵의 `walk_n`을 따라 걷는다. 첫 구간은 다가가서, 둘째 구간은 먼저 쏴서 싸움을 연다.
- 시험은 `Run/RoadTests`와 `Enemies/GateKnightTests`에 있다.

---

## 7. 렌더·소리

### 7.1 가상 해상도와 창 (기획 열린 질문 1: 960×540 으로 간다)

- 월드는 **960×540 렌더 타깃**(`WorldRT`)에 1:1 월드 픽셀로 그린다. 창(또는 전체 화면)에 맞출 때:
  1. 정수 배율 k = ceil(min(창W/960, 창H/540)) 로 `WorldRT` 를 점 샘플링(PointClamp)해 960k×540k 중간 타깃에 키운다.
  2. 그것을 선형 샘플링으로 창 안 레터박스 사각형(비율 16:9 유지, 남는 곳 검정)에 줄여 그린다.
  → 정수 배율에서는 그대로 날카롭고, 비정수 배율에서도 번짐이 1px 테두리 정도로 줄어든다(sharp bilinear).
  (2026-11-13) 실행 파일은 `app.manifest` 로 화면 배율을 직접 다룬다(per-monitor v2). 없으면 Windows 가 창을 배율만큼 다시 흐리게 늘려 위 단계가 소용없었다(150% 에서 1280×720 → 1920×1080).
  보통 실행의 기본 창 = FHD 1920×1080(2026-11-23 — 모니터가 작으면 화면 90% 안, `WindowControl.DefaultWindow`). 설정 창 "해상도" 로 1280×720~3840×2160(모니터에 들어가는 16:9)을 고르면 바로 적용되고 저장(`settings.resolution`)한다. 개발 옵션 실행은 1280×720 그대로.
- **그림 배율 s**(v0.8, 사용자 결정 U — 1.4 "AI 확대"): 시작 검사가 manifest `upscale.status` 가 `done` 이면 s = manifest `upscale.output_scale`, 아니면 1 로 정한다(로그 `ASSETS … art_scale=`).
  (2026-11-22 FHD·QHD·4K 지원) 런타임 메타·`arena.json`·manifest는 **1·2·4배**를 지원한다. manifest의 s는 에셋 묶음의 최대 배율이며, 개별 파일의 배율은 s를 나누어야 한다. 4배 마스터와 기존 1·2배 그림을 함께 쓸 수 있다. 가져오기 도구의 `Table/upscale.json`과 Real-ESRGAN 파이프라인은 계속 2배 출력이다. 4배 마스터는 별도 제작한다.
  렌더 배율 r은 `ArtScale.ForDisplay`가 창 안 16:9 화면을 덮는 1·2·3·4 중 가장 작은 값으로 고르되, 에셋 최대 배율 s를 넘지 않는다. 4배 묶음이면 **FHD 1920×1080 → r=2, QHD 2560×1440 → r=3, 4K 3840×2160 → r=4**다. QHD는 2880×1620에서 창 크기로 줄인다(2027-01-02 — 전에는 3840×2160으로 그려 그래픽 카드 시간이 약 1.5배였다). 그림 칸은 2의 배수로만 줄여 읽을 수 있어 r=3이면 4배 그림을 그대로 읽는다(`ArtScale.ForLoad`). 원본·2배 묶음은 가진 배율을 유지해 불필요한 타깃 메모리를 쓰지 않는다.
  `WorldRT`는 **(960·r)×(540·r)**이고 월드 → 타깃 변환에 r을 곱한다. 카메라·`World.ViewRect`·생성 띠는 그대로 960×540 월드 px이다 — **시뮬레이션은 해상도·그림 배율을 모른다**. 그림 좌표를 메타 `scale`로 나눈 뒤 r로 그리므로 4배 그림도 FHD에서 같은 몸집·발 위치를 유지한다. 카메라·개체 위치는 타깃 픽셀(1/r 월드 px)로 내린다. 월드 샘플링은 `PointClamp`, 최종 창 맞추기는 `LinearClamp`다. r=3만 4배 그림을 줄여 그리므로 월드 샘플링이 `LinearClamp`이고, 최종 창 맞추기는 `Brightness.fx`의 Catmull-Rom으로 읽어 결이 무뎌지지 않게 한다. `RENDER present=… world=… asset_scale=… render_scale=…` 로그로 실제 선택을 확인한다.
  빛 지도·안개 타깃은 7.7·7.10의 정책을 따른다. 셰이더 빛 지도는 `WorldRT` 해상도이고, 낮은 해상도 타깃을 합성할 때는 렌더 배율 r을 기준으로 맞춘다. 위 1·2 단계의 960·540은 960·r·540·r로 읽는다(FHD에서 r=2면 k=1).
  9~10층(월드 UI·HUD)은 지금처럼 `PresentRT` 해상도다. 첫 값 "4배 결과를 2배로 줄여 1920×1080" 은 기획 열린 질문 41 이다(화면 배율·성능 — R38). 텍스처는 확대한 그림만큼 4배(큰 방 바닥 약 14MB → 약 58MB, 기획 19.6) — WP5 가 `vram_mb` 로 다시 잰다(R7·R38).
  v0.8.1: 이 어림은 맵 하나 값이다. 액트 단위로 읽는 맵 그림(7.5)에는 `mirror: true` 인 맵의 **거울판 그림 `<art>@m` 이 원판만큼 더해지므로**(거울판 맵마다 ×2) 액트의 맵 그림 합은 (풀의 맵 수 + 거울판 수) × 맵 하나 값으로 본다.
- 최종 결과는 `PresentRT` 에 모은다(월드 + UI). 백버퍼에는 그것을 한 번 늘여 복사한다. 캡처는 `PresentRT` 를 저장한다.
  `PresentRT` 크기는 백버퍼와 따로 정한다: `--window` 값이 있으면 그 크기로 고정(창이 화면 배율·작은 모니터 때문에 줄어도 캡처 크기·배율 k 가 바뀌지 않음), 없으면 창 크기.
- 전체 화면은 테두리 없는 창(`HardwareModeSwitch = false`). F11·Alt+Enter. 개발 옵션 실행에서는 F11 을 받지 않는다(실제 입력을 읽지 않음, 3.2).
- `GraphicsDeviceManager.GraphicsProfile = GraphicsProfile.HiDef` 를 명시한다. `LOGO`(550×3240), 원작 시트 아틀라스(가로 ≤ 4096, 1.4)가 Reach 한도 2048 을 넘는다.
  바닥은 512 조각이라 한도와 상관없다.

### 7.2 카메라

- 카메라 중심 = 보간된 주인공 위치, **외곽 상자**(4.1, 스테이지 1 2560×1408)에 맞춰 자름. **따라가기 지연 없음**: 시뮬레이션의 생성 띠(화면 사각형 바깥 40~200px)와
  보이는 화면이 정확히 같아야 하고, 지연이 있으면 화면 안에서 적이 생기는 일이 생긴다. 시뮬레이션(`World.ViewRect`)과 렌더 카메라가 **같은 함수** Core `CameraMath.ViewRect(heroPos, mapSize, viewSize)` 를 쓴다.
  보스 등장과 페이즈 전환 때는 그리기 중심만 `CameraMath.BossFocus`로 각각 2.1초, 1.25초 동안 옮긴다. 배율과 생성 띠는 고정한다. 화면 흔들림 설정을 끄면 이 이동도 생략한다.
- 보스 막대가 떠 있는 동안에는 `FxSystem.CameraView`가 보스의 몸이 안쪽 여백(위 62, 아래 92, 옆 28px)을 넘은 만큼을 `CameraMath.BossSight`로 재고, `BossGaze`가 임계 감쇠로 따라간다(한도 가로 120·세로 125px, 초속 280px). 보스가 공격하는 동안과 끝난 뒤 1.2초, 나타난 뒤 4초 동안은 한도가 가로 230·세로 130px(`CameraMath.BossAttackLimit`)이라 멀리서 시작하는 돌진도 몸이 화면에 든다. 그리기 중심만 옮기므로 `World.ViewRect`를 쓰는 생성 띠와 시야 판정은 그대로다. 마우스는 `SetCamera`로 받은 그린 화면을 기준으로 바꾸므로 조준이 어긋나지 않는다. 숨은 보스(`HiddenUntilTick`)의 자리는 따라가지 않는다. 문지기 기사가 투구를 벗는 동안(`GateKnight.Unhelming`부터 `GateKnightArt.Revealed`까지)은 `CameraMath.BossTurn`으로 주인공과 기사 사이를 본다. 화면 흔들림 설정을 끄면 이 이동도 생략한다.
- 납골당 원경은 `OssuaryVista`가 1~3번 방의 회랑, 4~6번 방의 석관, 7번 방 이후의 왕묘를 고른다. `HdrScene.fx`에서 법선과 발 위치가 모두 비어 있는 방 외곽에만 합성한다. 앞벽 아래는 바닥의 등각 좌표에 고정한 석벽으로 화면 끝까지 채운다. 앞벽 석재와 조명을 공유하고 모서리 양쪽의 돌층 높이를 맞춘다. 석벽 밖 원경에만 두 축에 같은 시차를 주고 방 시계에 맞춰 안개와 불빛이 변한다.
- 그릴 때 카메라 위치를 정수 픽셀로 내린다(픽셀 그림 떨림 방지). 개체 위치도 그리기 직전에 반올림.
- **흔들림**: 표시 이벤트 `ShakeEvent(Tick, Px, Duration)` 중 지금 남은 것 가운데 가장 센 것(기획 12.6) → ±px 정수 오프셋 = `StableHash(seed, stageTick)`(3.4, 프레임마다 뽑는 난수 아님). 설정에서 끄면 0.
- 화면 → 월드 변환(창 좌표 → 레터박스 → 가상 960×540 → 월드)은 `RenderContext.ScreenToWorld(Point)` 하나다(WP5 구현). 마우스 이동(WP6)이 `AppServices.Render` 로 이것을 쓴다.

### 7.3 그리기 층

| # | 층 | 내용 | 정렬·혼합 |
|---|---|---|---|
| 0 | 바닥 | 아레나 바닥 조각(7.6). 맵 밖은 비운다(검정) | 불투명 |
| 0b | 뒷둘레 벽 | **뒤에 걸을 수 있는 칸이 하나도 없는 막힌 칸**(뒷둘레 벽 줄, 7.4)의 기둥과 그 칸들의 덧그림. 그보다 먼저, 맵 밖 뒤쪽(4.1 의 nw·ne 변 바깥)에 있는 입장 중 유닛 | 칸 줄(tx+ty) 순, 같은 줄은 tx 순 |
| 1 | 바닥 장식 | 장판(조각 흩뿌리기 포함), 예고(원·선), 발밑 원(`foot_ring`), 등장 연출 어두운 원 | 생성 순, 알파/가산 |
| 2 | 시체 | `CorpseLayer` | 오래된 순 |
| 3 | 획득물 | 보석·금화·물약·상자(빛 기둥은 7층) | 알파 |
| 4 | 유닛·벽 | 주인공·적·**안쪽 벽 기둥·바닥 위 조각·아치 덧그림**(7.6) | **y 정렬**(7.4), 벽 불투명(가려진 유닛은 6층 뒤 윤곽선 — 7.6, 2026-11-13), 알파(+발광은 7층에서 가산 두 번째 그리기) |
| 5 | 앞둘레 턱 | **앞에 걸을 수 있는 칸이 하나도 없는 막힌 칸**(앞둘레 턱 줄)의 기둥·덧그림. 그다음 맵 밖 앞쪽(se·sw 변 바깥)의 입장 중 유닛 | 칸 줄 순. 주인공 가림 반투명 판정 대상(7.6) |
| 6 | 빛·안개 | 빛 지도에 안개(보임·기억·검정)를 합친 뒤 곱하기(7.7·7.10, v0.5) | 곱하기 |
| 7 | 발광 | 투사체, 폭발·맞음 이펙트, 장판 이펙트의 빛 부분, 보석 빛, 정예·우두머리의 입체 오라와 피격 효과, **예고(원·선)의 테두리를 한 번 더** | 이펙트 정의의 `blend`(기본 보통), 주인공 투사체는 가산 한 겹 더, 적 투사체는 붉은 테(7.5), 이셀라 불화살과 뼈의 군주 영혼 구체는 `EnemyMagic` 전용 셰이더와 이동 광원, 예고 테두리는 알파 0.6 의 2px 선 |
| 8 | 화면 효과 | 낮은 체력 붉은 비네트, 광폭화 맥동 | 알파 |
| 9 | 월드 UI | 이름(정예·우두머리), 주인공 발밑 체력 막대, 보스 아래 표시, 피해 숫자 | `PresentRT` 해상도로(글자 선명) |
| 10 | HUD·오버레이 | 8절 | `PresentRT` 해상도 |

- 투사체·폭발을 빛 **뒤에** 그리는 이유: 어둠에 묻히지 않게(빛을 내는 것은 빛 영향을 받지 않음). 원작 마법 그림은 보통 혼합으로도 빛 뒤라 밝게 보인다.
  7층 중 **적 투사체·예고 테두리·주인공 마법·폭발 이펙트는 안개에 가리지 않는다** — 시야 밖에서도 보인다(기획 10.7 "늘 그린다, 안개 위에").
  **적 발광·번쩍임·보석 빛은 그 대상의 안개 알파를 따른다**(시야 밖 적·보석이면 그리지 않음 — 아래, 7.10 표). v0.5.1 에서 문구를 나눴다.
- **안개 숨김**(v0.5, 7.10): 층을 따로 두지 않는다. 1~5·7·9층의 각 대상이 그릴 때 안개 알파(`FogMath`)를 곱하고, 0 이면 그 대상의 모든 그리기를 건너뛴다(그림·그림자·발광·번쩍임·이름·발밑 원).
- 9~10층은 가상 좌표(960×540)로 배치하고 `UiCanvas` 가 창 배율로 바꿔 그린다. 글꼴은 크기 × 배율로 요청해 늘 선명하다(FontStashSharp 는 크기별로 그림을 굽는다).
- v0.2 의 "장애물 그림자"(1층)와 "가려진 주인공 실루엣"(7층)은 없앴다 — 원작 타일 그림에 그림자가 있고, 가리는 벽은 반투명으로 그린다(7.6).
- **예고를 두 번 그리는 이유**(기획 12.6 "예고 없이 큰 피해 없음"): 1층 예고(채움)는 4층의 160px 벽 기둥 아래에 깔려, 벽 뒤(화면 위쪽)에 생긴 피의 땅·폭발·강타 예고의 바깥 부분이 가려진다.
  가림 반투명은 주인공보다 앞(화면 아래)의 벽에만 걸리므로(7.6) 주인공 뒤쪽 벽 너머의 예고는 못 살린다. 7층에 테두리만 다시 그려 벽 위에서도 범위가 보이게 한다(빛 뒤라 어둠에도 묻히지 않는다).
  뒷둘레 벽은 0b 층이라 1층 예고가 그 밑동 위에 그려진다.

### 7.4 y 정렬과 그리기 호출

- **벽을 세 무리로 나눈다**(v0.4). y 하나로 모든 벽을 정렬하면 뒤쪽 둘레 벽(ty = 0·tx = 0 줄)에 붙어 선 유닛이 다음 벽 칸에 가려진다
  (반경 14 유닛이 ty ≈ 0.99, tx = k 에 서면 발 y 가 벽 칸 (k+1, 0) 의 중심 y 보다 작아, 그 벽 기둥이 유닛 오른쪽 32px 바깥의 무기·팔을 덮는다).
  - **뒷둘레 벽**: 막힌 칸 중 뒤쪽 이웃((tx−1, ty)·(tx, ty−1)·(tx−1, ty−1))에 걸을 수 있는 칸이 하나도 없는 칸(뒷벽 줄과 그 모서리). 어떤 유닛보다도 뒤라 **0b 층**(바닥 바로 뒤)에 그린다.
  - **앞둘레 턱**: 막힌 칸 중 앞쪽 이웃((tx+1, ty)·(tx, ty+1)·(tx+1, ty+1))에 걸을 수 있는 칸이 하나도 없는 칸. 모든 유닛보다 앞이라 **5층**(4층 뒤)에 그린다. 주인공 가림 판정 대상이다.
  - **안쪽 기둥·벽**(그 밖의 막힌 칸, 문 끝 조각 포함): 4층에서 유닛과 y 정렬.
  - (v0.6) 안쪽 방·짧은 벽·창살도 같은 이웃 판정으로 나뉜다(배치 출처를 보지 않음). 둘레에 겹쳐 놓은 방 바깥 벽(`over_border`)은 뒤가 맵 밖이라 뒷둘레 무리, 방 안쪽 벽·창살 기둥은 4층(기획 10.2).
    창살의 걷기만 막는 칸(`w`)도 Solid 라 원작 바닥 판정(A.4)으로는 바닥이 아니다 — 기둥 그림 항목(4층)이고 가림·안개도 벽 칸 규칙을 따른다(시야는 막지 않으므로 그 너머 칸이 보인다).
  - 무리는 `ArenaGrid` 에서 한 번 계산한다(칸마다 바이트 하나, `ArenaRenderer` 가 맵을 열 때). 맵 밖 입장 중 유닛은 뒤쪽 바깥이면 0b 층(뒷벽보다 먼저), 앞쪽 바깥이면 5층(앞 턱보다 뒤)에 그린다(7.3).
- 4층 항목을 `DrawItem { float SortY; int Tiebreak; Kind; Index }` 배열에 모아 `Array.Sort`(키 = SortY, 같으면 Tiebreak) — 같은 y 에서 깜빡임 없음.
  - 유닛 SortY = 발 y. 단 **덧그림이 있는 칸 안에 발이 있는 유닛**은 `min(발 y, 그 칸 중심 y − 0.5)`(아래 덧그림). Tiebreak = 개체 ID.
  - 안쪽 벽 기둥(7.6) SortY = **그 칸 바닥 마름모 중심 y**. 걸을 수 있는 칸의 바닥 위 조각(덤불·아치 윗부분) = 위 꼭짓점 y. Tiebreak = 칸 번호.
  - 걸을 수 있는 칸의 **아치 덧그림**(L1S) SortY = 그 칸 중심 y. 원작은 칸 줄 순서로 그려 "그 칸 안 유닛 → 덧그림 → 앞 줄 유닛" 이다.
    y 하나로 두면 앞 이웃 칸 위쪽 절반에 선 유닛(발 y 가 C.y ~ C.y+16)과 그 칸 아래쪽 절반에 선 유닛(같은 y 범위)을 가를 수 없다 — 그래서 그 칸 안 유닛만 키를 C.y − 0.5 로 당겨
    덧그림이 덮게 하고, 앞 칸 유닛(발 y ≥ C.y)은 덧그림 뒤에 그린다. 칸 안 여부는 발 위치의 칸 번호(4.1 역변환)와 칸별 "덧그림 있음" 바이트로 바로 찾는다(할당 0).
  - 막힌 칸을 중심 y 로 두는 이유: 유닛은 막힌 칸 안에 설 수 없으므로 그 칸 둘레에 선다. 뒤쪽 두 이웃 칸(왼쪽 위·오른쪽 위)과 맞닿은 변 위의 점은 y ≤ 중심, 앞쪽 두 이웃(왼쪽 아래·오른쪽 아래)은 y ≥ 중심이라
    "앞 칸 유닛은 벽 앞, 뒤 칸 유닛은 벽 뒤" 가 칸 경계에서도 맞는다. 기획 10.2 의 "아래 꼭짓점 y" 로 두면 오른쪽 아래 이웃 칸에 붙어 선 유닛이 벽 뒤로 들어가 보인다. `[해석]`
    이 규칙은 **한 칸짜리 안쪽 기둥**에서 맞다. 여러 칸으로 길게 이어진 벽(스테이지 2 협로 `line`)은 한쪽 축으로만 앞인 유닛이 다음 칸에 가릴 수 있다 — 그 벽은 칸마다 나눠 정렬하고, 캡처(10.2)에서 보이면 협로 벽도 줄 단위 무리로 뺀다(R20).
  - 원작은 칸 단위로 그려 "벽 뒤 물체가 벽을 뚫고 보이는" 땜질이 필요했다(조사 문서). 화면 위치로 정렬하면 그 문제가 생기지 않는다.
- SpriteBatch `Deferred` 로 정렬된 순서대로 낸다. 텍스처가 바뀔 때마다 그리기 호출이 끊긴다. 그래서 그림 페이지를 **(그림 묶음 × 변종) 하나에 모든 동작**으로 묶는다(1.4·6.3) —
  같은 종·같은 변종이면 걷기·공격·죽기 중인 개체가 섞여도 한 텍스처라, 전환은 "종·변종이 바뀔 때" 와 "벽 기둥(맵마다 아틀라스 한 장)과 유닛이 번갈아 나올 때" 로 준다.
  그래도 y 로 섞인 400 개체 + 화면 안 벽 기둥 수십 개는 수백 번 호출일 수 있다. 10.3 으로 재고(기준 ≤ 600, 4.9 표), **단계 1 완료 조건**에 넣는다(WP5). 넘치면 R5 대응.
- 정예 발광·번쩍임처럼 가산이 필요한 그리기는 같은 항목 안에서 혼합 상태를 바꾸지 않도록, **4층을 끝낸 뒤 7층에서 같은 정렬 순서로 가산만 다시 그린다**(혼합 상태 전환 2번).
  두 번째 그리기는 발광·번쩍임이 켜진 항목만 모은 짧은 목록으로 한다(모든 유닛을 다시 돌지 않는다).
  가산 덧그림은 어둠의 영향을 받지 않는데, 발광은 원래 빛나는 것이라 맞다.
  대가: 벽 뒤에 가려진 유닛의 발광·번쩍임이 벽 위로 비친다. 작고 짧아 허용한다(눈에 띄면 앞에 불투명 벽 기둥이 겹친 유닛만 발광을 건너뛴다).

### 7.5 투명·그림자·변종·색조·번쩍임

- 방 배경은 `RoomMesh.LoadMipmapped`가 PNG를 푼 메모리에서 밉맵을 만든다. 완전히 투명한 픽셀의 색만 지우고, 축소할 때마다 네 픽셀의 평균을 낸다. 원본과 각 단계는 GPU에 한 번씩 올린다.

- **투명**: atlas(원작 디아블로 1) 시트는 PNG 알파를 그대로 쓴다(가져오기 때 RLE 투명 → 알파 0). grid(원작 exe) 시트는 v0.2 그대로 색 키(`color_key` 와 같은 픽셀 → (0,0,0,0)).
  둘 다 `Texture2D.FromStream(device, stream, colorProcessor)`(3.8.6, 확인함)의 색 처리 콜백에서 **premultiplied 로 바꾼다**(rgb × a) — 그림자가 알파 0.5 라 이제 곱해야 맞다.
  이 호출은 해독과 GPU 올리기를 같이 하므로 **주 스레드에서 차례로** 부른다(작업 스레드에서 부르면 DesktopGL 이 GL 호출을 주 스레드로 넘겨 기다려 교착될 수 있다).
  시작이 느리다고 재 보면 그때 StbImageSharp(FontStashSharp 가 끌어오는 2.30.16 — 쓰려면 csproj 에 명시 참조)로 작업 스레드에서 해독 → 주 스레드에서 `new Texture2D` + `SetData` 로 바꾼다(R7).
- **그림자**: 원작 그림자(색인 0, 불투명 검정)는 가져올 때 검정 × `shadow_alpha`(0.5 첫 값, 기획 8.1·열린 질문 11)로 바뀐다. 값을 바꾸려면 표를 고치고 다시 가져온다(캐시가 그 작업만 다시 만든다).
  그림자는 rgb 가 0 이라 색조·발광·가산 번쩍임이 더해도 변하지 않고, 알파 배율만 같이 걸린다(기획 8.1 "버그 아님").
  **v0.8 확대한 묶음의 그림자**(사용자 결정 U — AI 로 확대하면 그림자 가장자리에 계단·지저분한 테가 생김, 기획 19.6): 그림자는 AI 에 넣지 않고 가져오기 도구가 원본 그림자 모양을 **매끈하게 2배**(도구 코드 — 결정적) 해
  몸 아래에 같은 시트로 굽는다(1.4 "AI 확대" ⑥). 그래서 게임은 확대 여부와 상관없이 그림자를 따로 그리지 않는다 — 그리기 경로·그리기 호출이 그대로다. 진하기는 같은 `shadow_alpha`(0.5)라 확대 안 한 그림의 그림자와 같다(기획 19.6 확인 항목 ④).
- **변종(TRN)**: 가져올 때 구운 **파일**이다(`zombie@bluered.png` — 묶음 한 페이지의 변종). 실행 중에 색을 바꾸지 않는다. 이유: 커스텀 셰이더를 쓰지 않으므로(2.2) 실행 중 TRN 은 CPU 로 텍스처를 한 벌 더 만드는 것과 같아
  그림 메모리 이득이 없고, 색인 PNG 해독기·팔레트 데이터를 게임에 따로 둬야 한다. 디스크만 변종 수만큼 늘어난다.
- **그림 메모리**: 칸 그대로의 시트면 변종 하나(좀비 묶음 서기·걷기·공격·죽기)가 25MB 안팎, 스테이지 1 의 변종 12개 + 보스면 300MB 를 넘는다. 프레임을 잘라 묶으면 약 1/3 로 본다(추정, WP0 가 잰다 —
  좀비 묶음 한 페이지가 2048² 안이면 16MB).
  게다가 `TextureStore` 는 **스테이지 시작 때 그 스테이지에서 나올 수 있는 것만** 읽는다: 나오는 적(구간 가중치·이벤트·소환·분열·호위 — v0.6.1: `StageReach.Enemies`, 6.14)의 (그림 묶음 × 변종),
  주인공, 모든 무기·이펙트·투사체·획득물·아이콘, 그 맵의 그림. 스테이지를 바꾸면 쓰지 않는 것은 내린다. 로그 `ASSETS stage=… textures=… vram_mb=…`(R7).
  v0.7: 단위는 **액트**다 — 액트 시작 때(판 시작·계단) 그 액트 **방 맵 풀의 모든 맵 그림**·보상 물체·아이콘까지 읽고, 방 이동 때는 읽지 않는다(0.5s 어두워짐 안에 디스크 읽기가 끼지 않게, 기획 28절 넘긴 것 2). 계단에서 앞 액트 것을 내린다.
  v0.8.1: 풀의 맵이 `mirror: true` 면 거울판 그림 `<art>@m` 도 같이 읽는다(방 이동 때 읽지 않는 규칙 그대로 — 7.1 의 메모리 어림에 들어감).
- **색조**: SpriteBatch 색 = 색조 × 알파(premultiplied 이므로 `new Color(r*a, g*a, b*a, a)`). 곱하기라 어둡게만 된다(기획 8.1 그대로).
- **발광**: 같은 프레임을 `BlendState.Additive` 로 발광 색 × 알파로 한 번 더(7층). 발광 색·알파·맥동·번쩍임·발밑 원·알파 배율은 모두 `Enemy.Visual`(6.6)에서 읽는다 — 렌더는 부품 종류를 모른다.
- **적 투사체**: 투사체 진영이 `Enemy` 면 몸체 위에 붉은 테 빛(가산, (255,60,40) 약하게)을 더해 주인공 투사체(가산 한 겹 더)와 구별한다(기획 5.1 — 원작 화살을 양쪽이 같이 써서 더 중요해짐).
- **맞을 때 번쩍임**: 0.08s 동안 같은 프레임을 가산으로 흰색 × 0.8 한 번 더(기획이 허용한 "밝아짐"). 흰 실루엣 텍스처를 따로 만들지 않는다 — 그림 메모리가 두 배가 된다.
- **알파**(`phase_through` 장애물 위 `alpha_over`, 등장 연출, 시체 사라짐): 색 전체에 곱한다.

### 7.6 원작 타일 아레나 그리기 (v0.3, v0.2 "장애물 굽기" 대체 — 기획 10.2)

v0.2 의 `ObstacleBaker`(맵 질감으로 장애물 몸체·옆면·그림자를 CPU 로 굽기)는 쓰지 않는다. 바닥·벽·기둥은 가져오기 도구가 원작 타일로 구운 그림이고,
게임은 그것을 원작 순서대로 늘어놓기만 한다. `Core/Art/ObstacleBaker`·`PixelBuffer` 는 만들지 않는다(WP5 범위에서 뺌).

**가져오기 출력**(`Assets/<맵 art>/`, 1.4)

```json
// arena.json — Core Assets/ArenaArt record(계약 WP1b). 도구(WP0)가 쓰고 렌더(WP5)·시작 검사(WP7)·13.5-10 이 읽는다
{ "format": 1, "map": "cathedral_arena", "layout_hash": "…", "box": [2560, 1408],
  "floor": [ { "file": "floor_0_0.png", "pos": [0, 0] }, { "file": "floor_1_0.png", "pos": [512, 0] } ],
  "columns": "columns",                      // columns.png + columns.json(SpriteMeta 모양, 동작 하나·방향 1, 프레임 = 기둥 그림 수)
  "cells": [ [tx, ty, kind, frame], … ] }    // kind: 0 막힌 칸의 벽, 1 걸을 수 있는 칸의 바닥 위 조각, 2 아치 덧그림. frame 은 1부터(6.1)
```

- `floor` 의 파일 이름·`pos` 는 1.4 의 **바닥 조각 이름 규칙**(`ArenaArt.FloorChunks`) 그대로다 — `pos = (512cx, 512cy)` 월드 px. 시작 검사와 13.5-10 이 자원 없이 같은 목록을 계산한다.
  v0.8: `arena.json` 에 `scale`(1·2, 형식 판 2). 확대한 맵은 바닥 조각이 `512 × scale` 그림 픽셀, 기둥 그림이 `64·scale × 160·scale` 이고 그리는 배율은 7.1 의 s ÷ `scale` — 자리·정렬 키·가림 판정은 모두 월드 px 그대로다.
  벽 기둥은 하나씩 확대하므로 이웃 기둥과 맞닿는 세로 가장자리에 **색** 이음매가 보일 수 있다(1.4 ③ 여백으로 줄임) — `--preview tiles` 로 본다(10.2, R38).
  v0.8.1: 맵 그림의 알파는 원본을 2배 점 확대하므로(1.4 ④) 바닥 조각·기둥의 경계 모양은 원본 2배 그대로다 — 아래 "1px 틈·겹침 없음" 은 확대해도 선다. 이음매는 색만의 문제이고, 번진 색 여백은 이웃 기둥의 질감을 보지 못하므로 여백을 늘려서는 이어지지 않는다.
  보이면 대처는 **벽 줄을 배치째 확대한 뒤 기둥으로 자르기**(같은 그림 한 프레임 규칙을 그 맵 그림에서는 포기 — 아틀라스가 커짐) 또는 **맵 범위에서 기둥 빼기**(바닥 조각만 확대 — 지금 표에는 기둥만 끄는 칸이 없어 `UpscaleTable` 계약 변경, WP1g. 13.20 열린 질문 4).
  `cells` 는 (ty, tx, kind) 순 정렬. 같은 칸에 kind 1 과 2 가 같이 있을 수 있다. 칸의 무리(뒷둘레·앞둘레·안쪽, 7.4)는 파일에 적지 않고 게임이 `ArenaGrid` 로 계산한다.
- **바닥(0층)**: 바닥 칸(성질 `.`·`L`)의 바닥 삼각형 두 조각을 모두 구운 512×512 조각들. 화면에 걸친 조각만 그린다. 한 장으로 구우면 텍스처 한도를 넘는다(기획 10.2).
  원작 "바닥 먼저 전부, 그다음 벽" 순서가 이것으로 지켜진다(한 번에 그리면 앞 칸 바닥이 뒤 칸 벽 밑동을 덮는다).
- **벽 기둥(0b·4·5층)**: 하위 타일마다 64×160 기둥 그림 한 장(같은 그림은 아틀라스에서 한 프레임). 시제품 기준 마름모는 `C.y − 15 .. C.y + 15` 의 31줄이고(맨 위 1줄 빔, 부록 A.3),
  기둥 그림의 마지막 픽셀 줄은 `C.y + 15` 에 온다. 식으로: **기둥 그림 왼쪽 위 = `(C.x − 32, C.y + 16 − Hc)`**(Hc = 160 → 그림 줄 0..159 가 `C.y − 144 .. C.y + 15`).
  바닥 조각도 같은 월드 px 로 굽는다(조각 안 칸의 마름모 줄 = `C.y − 15 .. C.y + 15`). 두 쪽이 같은 `IsoMath.CellCenter` 를 쓰므로 1px 틈·겹침이 생기지 않는다(도구 시험이 맞닿은 줄을 본다, 10.1).
  정렬 키는 7.4. 흙 칸처럼 바닥 단이 비고 위 단만 있는 칸은 그림이 32px 떠 보이지만 그대로 둔다(충돌은 칸 자리, 기획 10.1).
- **가림(반투명)**: 4층·5층을 그릴 때 벽 항목(아치 덧그림 포함)이 주인공보다 앞(4층은 SortY > 주인공 발 y, 5층 앞둘레는 늘 앞)이고 아래 둘 중 하나면 **알파 0.5** 로 그린다(기획 10.2 v0.5).
  ① 그 그림 사각형이 주인공 그림 사각형과 겹친다. ② 그 칸 마름모 중심이 주인공 발에서 빛 반경(`World.Lighting` 의 현재 `hero_light.radius`, 맵 `wall_fade.radius` 가 있으면 그 값) 안이다
  — 협로 벽·앞쪽 높은 벽 너머로 다가오는 무리가 통째로 가려지지 않게. 맵 `wall_fade.mode = "hero"` 면 ① 만(비교용, 6.11). 주인공보다 뒤의 벽이 그 뒤 적을 가리는 것은 그대로다.
  원작의 구역 표(TransList)는 옮기지 않는다. 판정은 4·5층 벽 항목을 모을 때 칸마다 한 번(주인공 발과의 y·거리 비교, 할당 0). 0b 층 뒷둘레 벽은 늘 주인공 뒤라 판정하지 않는다.
  **(2026-11-13 사용자 결정 — 위 반투명을 바꿈)** 벽 항목(4층 안쪽 벽·바닥 위 조각·아치 덧그림, 5층 앞둘레 턱)은 **늘 불투명**. 칸 단위 반투명 덩어리가 지저분하고 벽 너머 바닥까지 비쳤다.
  대신 가려진 유닛은 **경계선만**(`Rendering/UnitOutlines` — 빛·안개 곱한 뒤, 7층 앞): `WorldRT` 를 `Depth24Stencil8` 로 만들고, 셰이더 없이 `AlphaTestEffect` 로
  ① 4층 항목은 정렬 키 y 의 깊이, 5층 턱은 가장 앞 깊이를 씀(색 안 씀, 0b 뒷둘레 뺌) ② 대상 그림 자리(알파 &gt; 200 — 원작 그림자 픽셀 제외)를 스텐실 몸(0x80)으로
  ③ 그림을 상하좌우 1..두께 px 밀어 "몸 아님 ∧ 대상보다 앞 벽이 덮음(깊이 Greater)" 인 픽셀에 종류 값 ④ 종류 값 픽셀을 한 색으로 칠함.
  주인공 밝은 금색 2px, 적 붉은색 1px, 중간 보스·보스 주황 1px, 알파 0.9. 주인공은 발에서 13px(`HeroClear`) 위쪽만 두른다. 안개에 반 넘게 가린 적·맵 밖 입장 중인 적은 뺀다. 획득물은 윤곽 없음. 투사체·예고는 원래 7층이라 벽 위에 보인다.
  문 봉인 창살도 벽처럼 늘 불투명이고, 적이 드나들 때만 `WallFade.Alpha` 로 흐리다(`GateGrates.EnemyPassing` — 그대로). 주인공 가림 판정(`WallFade.Fades`, 맵 `wall_fade`)은 이제 그리기에 쓰지 않는다.
- **빛**: 바닥·벽도 유닛과 같이 빛 지도(7.7)가 곱해진다. 원작의 거리별 어두움(16단계 빛 표)은 쓰지 않는다(기획 10.2).
- **맵 밖**: 마름모 바깥은 그리지 않는다(검정). 빛 지도의 어둠이 원작처럼 바깥을 덮는다. v0.5: 안 가 본 칸도 안개로 검정이 된다(7.10).
- **미니맵**: 가져오기가 구운 `minimap.png`(외곽 상자 1/16 — 스테이지 1 은 160×88, 바닥 밝게·막힌 칸 어둡게)를 HUD 가 가 본 칸만 보이게 가려 그린다(8.2, 기획 12.1). 구운 그림은 바뀌지 않는다. (2026-11-18 기획 40.7: 게임이 `MinimapTerrain`(Core, 배치 격자 → 픽셀 종류)·`MinimapStyle`(색·굵기·해상도 1/8)로 지형을 직접 그리고 구운 `minimap.png` 는 읽지 않는다 — 가져오기는 아직 굽는다)
- **낡은 그림**: 그릴 때 `arena.json` 의 `layout_hash` 를 Core 가 같은 배치로 계산한 값과 비교한다. 다르면 시작 검사(1.4 끝)가 이미 막았어야 하므로, 여기서 다르면 예외(버그).
- **`--preview tiles`**: 맵마다 외곽 상자를 줄여 그린 화면 + 하위 칸 성질 겹침(걷기·투사체·시야 막힘을 세 색으로 겹침 — 8글자, 6.11) + 입구·기준점·충돌 도형. 안개는 그리지 않는다. 가져온 그림과 충돌(성질 표)이 맞는지 사람이 본다.
- **하지 않는 것(MVP, 기획 10.2)**: 맵 장식 물체(`objects\`), 문 열림·닫힘, 색 순환(L3·L4), 원작 자동 지도, 원작 빛 표.

### 7.7 조명

주인공은 실시간 3D다(`LiveHero`, 2026-12-26). 문지기 기사도 실시간 3D지만 스프라이트처럼 끊지 않는다(아래). 나머지 몬스터와 보스는 2D 스프라이트를 쓴다.

- 스프라이트 정의(`Data/sprites/hero.json`)가 고른 동작·장·방향을 그대로 받아 `HeroMesh`가 그 장의 자세를 푼다. 기본 방향은 여덟이고 장 간격은 스프라이트와 같다. 서기·걷기·달리기는 장과 장 사이를 섞지 않고 만들어 둔 자세를 차례로 끊어 보인다(`HeroGait`, 2026-12-30 사용자 "보간쓰지말고 모션를 개선"). 땅을 디딘 발만 위치와 같은 순간의 시계를 따라 다음 장 쪽으로 물러나 발밑에 붙어 있고, 뜬 발과 상체는 그 장에 머문다(`HeroMesh.Follow`의 `planted`). 얼음 검을 들고 걸을 때도 상체는 검을 든 자세를 유지한다. 망토와 허리 자락은 장 사이에도 `CapeCloth`(XPBD)와 용수철로 계속 푼다. 등 한가운데의 긴 깃은 양옆보다 헐겁게 두어 늦게 따라오고, 뒤로 빠지며 들리는 발의 뒤꿈치에는 그쪽 자락만 걸려 올라간다(`Lifted`). 구르거나 뛰다 멎으면 `Nudge`가 남은 빠르기를 천에 더한다.
- 걷기와 달리기는 화면 방향을 등각 바닥으로 되돌린 거리와 원본 걸음의 차이만큼 양발을 번갈아 옮긴다(`HeroBlend.WalkExtra`, `Plant`). 왼발이 먼저 닿는 16장 주기에서 한 발에 체중을 싣는 동안 발바닥을 고정하고(디딘 발만 시계를 따르고 뜬 발과 골반은 장마다 옮긴다), 긴 보폭은 골반을 낮추고 무릎을 다시 풀어 받친다. 골반은 발이 닿을 때와 뗄 때 더 낮고 그 사이에 올라서서, 만들어 둔 걸음의 오르내림과 박자가 같다. 어긋나면 서로 지워져 위아래로 걸을 때 몸이 미끄러지듯 보인다. 위아래로는 화면에서 같은 빠르기라도 땅을 두 배 간다. 보폭만 늘리면 다리가 모자라 발이 끌리므로, 이동 속도와 판의 시계는 그대로 두고 보이는 걸음만 땅을 더 가는 만큼 앞당긴다(`HeroBlend.Cadence`, 위아래로 걷기 1.4배·달리기 1.3배, 옆은 그대로, 2026-12-30 사용자 "총총걸음 피하지않아도되"). 발소리도 보이는 발을 따라 그만큼 잦다. 떠 있는 발은 미리 앞으로 내밀고 디딘 발은 늦게까지 땅에 두며, 발목이 장화 목에서 빠져 보이지 않는 3(몸 좌표)까지만 더 뻗는다. 그래서 어느 쪽으로 가도 한 걸음에 밀리는 거리가 옆으로 갈 때와 비슷하다(`HeroStepsTests.Steps_HoldTheGroundInEveryDirection`).
- 월드 타깃을 걸기 전에 스프라이트와 같은 160×192 칸(발 80,136)에 그려 두고, `WorldRenderer`는 텍스처와 원본 사각형만 그 칸으로 바꾼다. 깊이 순서·가림 윤곽·피격 번쩍임·그림자는 스프라이트와 같은 길을 쓴다. 장이나 방향이 바뀔 때, 자세를 이어 가는 동안, 그리고 0.05초마다(망토) 다시 그린다. 45도만 돌 때는 여덟 방향 사이의 22.5도를 거친다. 90도 이상 돌아설 때는 45도마다 발을 옮겨 딛는 장을 끼운다(`HeroSteps`). 판정에 쓰는 방향은 바로 바뀐다. 천이 걸린 몸은 보이는 몸보다 늦게 돌므로, 그 각도 차이만큼 끝단을 돌던 쪽에 남겨 그린다(`CapeCloth.Trailing`, 어깨와 등은 0이고 아래쪽 끝단만 많아야 0.8라디안). 얼음 검을 휘두르는 동안에는 남기지 않는다. 몸이 크게 돌고 있을 때는 자락이 팔과 지팡이에 부딪히지 않게 한다(`CapeCloth.Step`의 `free`). 팔에 걸린 끝이 어깨 위로 솟아 보이기 때문이다. 도는 동안과 그 뒤 0.5초는 뒤에 남은 자락이 옆구리를 돌아 가슴과 허리를 덮지 못하게도 막는다(`wrap`). 걷거나 뛰며 돌 때는 그동안 끝단을 빠르기에 맞춰 뒤로 들어 둔다(`aloft`). 드는 각에는 끝이 있다(`LiveHero.MostAloft`). 뛸 때 더 들면 끝단이 두건 위로 솟는다. 쪽이 뒤집히는 동안에는 맞바람이 잠깐 멎어, 날리던 망토가 처지면서 디딘 다리를 가리기 때문이다. 돌고 나서 느리게 걸을 때는 들렸던 자락을 아래로 당겨 곧 가라앉힌다(`LiveHero.Settle`). 제자리에서 돌 때는 처지게 둔다.
- 검 휘두르기를 제외한 동작은 장 단위로 끊는다. 서기·걷기·달리기를 오갈 때도 뼈를 이어 가지 않고 그 몸짓을 담은 장을 끼운다. 나설 때는 `walk_on`·`run_on`, 멈출 때는 걷던 장 열여섯마다 따로 둔 `walk_off`·`run_off`, 걷기와 달리기를 바꿀 때는 `jog`다. 갈아 끼우는 순간 망토는 몸에 매단 채 옮긴다(`CapeCloth.Jump`).
- 돌아서기는 `HeroSteps`가 고른다. 서 있거나 쏘는 중이면 `pivot`을 45도에 2틱씩 보이고, 짧은 주문은 지팡이를 내지르기 전에 끝나도록 줄인다. 이때 상체는 주문을 모으는 장에서 가져온다(`HeroMesh.Follow`의 `over`). 걷거나 뛰는 중이면 걷던 걸음마다 따로 둔 `turn_walk`·`turn_run`을 45도에 0.042초씩 보이고, 몸을 밀어내는 `push_walk`·`push_run`을 거쳐 걸음으로 돌아간다. 정반대로 돌 때는 등이 아니라 앞을 보이며 돈다. 판은 이미 새 쪽으로 가고 있으므로 디딘 발은 떼어 낼 때까지 땅의 제자리에 남기고(`HeroMesh.Stay`), 돌고 난 걸음의 시계는 그 발이 있는 자리에서 다시 시작한다(`HeroGait.Land`). 걸음이나 멈추는 장으로 넘어올 때 다리가 닿지 않으면 닿을 만큼만 골반을 낮추고, 그래도 모자라면 발이 끌려간다. 쏘고 나서 걷는 쪽을 틀면 다리가 먼저 돌고 허리 위는 쏜 쪽에 잠깐 남는다(`HeroSteps.Shot.Aim`, 망토가 걸린 몸은 `CapeBody.Twist`). 허리 위는 다리보다 많아야 1.25라디안 뒤에 남고 한 틱에 도는 각도 묶여 있다(`HeroSteps`의 `Twist`·`Swing`). 지팡이는 버티고, 가슴 앞으로 당기고, 세워 드는 장을 차례로 거친다. 다리가 다음 장으로 도는 틱에는 팔이 한 틱 기다린다. 둘이 한꺼번에 넘어가면 지팡이가 한 장에 몸 반대쪽으로 건너뛴다. 90도 넘게 돌 때는 다리가 돌기 전에 지팡이를 먼저 거둔다. 늦으면 지팡이가 두건 위로 눕는다. 도는 도중에 멈추면 돌던 장은 마저 보이고, 디디고 있던 발의 걸음에서 멈추는 장을 골라 선다(`HeroGait.Halt`).
- 불·얼음·번개 주문은 저마다 열두 장(`fire`·`cold`·`bolt`: 들기, 물러 딛기, 모으기, 휘두르기, 발사, 반동, 버티기, 거두기, 내리기, 짚기, 그리고 잇따라 쏠 때의 당기기와 되감기)을 끊어 보인다(`HeroCast`). 쏘기 전은 남은 시간에서 거꾸로 세어 지팡이가 다 나간 뒤에 주문이 나가고, 시전이 짧으면 앞의 장부터 뺀다. 0.35초가 넘는 주문은 그 앞에 기를 모으는 `cast`를 보인다. 쏜 지 10틱 안에 다시 쏘면 일어서지 않는다. 물러 딛기와 모으기 대신 두 발을 박은 채 지팡이만 당겨 낮게 되감는다. 불은 둘째 발과 셋째 발의 몸짓을 따로 만들어(`fire_2`·`fire_3`, 등을 보이면 `fire_back_2`·`fire_back_3`) 번갈아 보인다(`HeroCast.Cell`). 내지른 지팡이의 자리는 첫 발과 같다. 시전 시간이 없는 주문은 쏜 뒤에 휘두르는 장을 두 틱 먼저 보인다. 쏘고 걸어 나가면 다리는 앞발에 실린 몸을 미는 장부터 걷고 상체만 17틱 동안 지팡이를 거둔다. 등을 보이고 불과 번개를 쏠 때는 따로 만든 `fire_back`·`bolt_back`을 쓴다. 지팡이는 탄이 지나는 한가운데 줄이 아니라 두건 오른쪽에 세운다. 줄에 맞추면 두건 위에 겹쳐 뿔처럼 보인다. 원소가 없는 주문은 `cast` 열여섯 장을 쓴다. 채널 주문은 두 손으로 지팡이를 겨누며 `channel_on`으로 시작하고 `channel_off`로 거둔다. 뿜는 동안에는 지팡이를 고정한 채 몸이 0.6초에 크게 한 번, 작게 한 번 눌렸다 돌아온다. 무기는 주인공이 움직인 뒤에 쏘므로 채널을 시작한 틱에는 판의 클립과 방향이 아직 앞 동작의 것이다. 그 한 틱은 `HeroCast.Opening`이 줄기가 나가는 쪽을 알려 주어 처음부터 겨누는 장을 보인다. 한 번 쏘는 주문도 같다. 시전을 시작한 틱에는 `HeroCast.Toward`가 겨눈 적 쪽을 알려 준다. 그러지 않으면 걸으며 뒤로 연사할 때 발마다 한 틱씩 걷는 쪽으로 번쩍 돌아본다. 채널을 멈춰도 판에는 그 주문의 시전 클립이 잠깐 남으므로, 그동안 한 번 쏜 주문의 장을 보이지 않게 `HeroCast.Closing`으로 구분한다. 이 구분은 다음 주문을 쏠 때까지 오므로 거두는 장이 끝나면 `HeroSteps`가 버린다. 거두면서 걷는 쪽을 틀면 상체는 지팡이를 세우는 장부터 다리를 따라 돈다. 보이는 부품은 다리가 향한 쪽으로 고르기 때문에, 상체를 계속 틀어 두면 얼굴과 어깨가 빠져 보인다.
- 그 밖의 동작으로 바뀔 때는 지금 자세에서 다음 자세로 뼈를 이어 간다(`HeroMesh.Follow`, 보통 0.04~0.15초). 팔꿈치와 무릎은 다시 풀어 팔다리 길이가 그대로이고, 옮겨 딛는 발은 살짝 든다. 골반과 다리가 먼저 가고 허리, 가슴과 팔, 머리가 차례로 따라간다. 무엇을 보이고 얼마나 이어 갈지는 `HeroBlend`가 고른다. 사이 그림이던 거두기·일어서기·출발은 3D에서 쓰지 않고, 움직이다 맞으면 상체만 젖히고, 구르기에서 일어서면 상체만 구르던 쪽으로 쏠렸다가 `HeroBlend.Carry`틱에 걸쳐 돌아온다. 판의 시계와 판정은 그대로다.
- 얼음 검(프리징 스트라이크, 기획 80절): 검을 맺고 휘두르는 동작은 `crow.mesh`의 `forge`와 `strike1`~`strike3`, 반대로 기운 짝 `strike1b`~`strike3b`(`tools/HeroModel/swings.py`)이고 시뮬레이션 시간(`Hero.Strike.Time`)을 따라 매 프레임 푼다(`HeroBlade`). 베는 동안 `Step`(몇 번째 타인지)과 `Cut`(어느 동작인지)은 같고, 걸어서 끊은 뒤에는 `Cut`만 남아 검을 마저 되돌린다. 늦게 누른 두 번째 타는 `Strike.Wind`초(많아야 `HeroStrike.Carry`)만큼 음수에서 시작해, 검을 머리 위로 넘겨 왼쪽 뒤로 떨어뜨리는 `carry`·`carryb`를 `HeroBlade.Join`초까지 돌리고 거기서 `strike2`로 넘어간다(`HeroBlade.Sample`). 0초에 넘어가면 `strike2`의 첫머리가 검을 반대로 젖히는 대목이라 되감긴다. `Wind`가 `HeroStrike.Late`보다 짧으면 앞 타의 검이 아직 왼쪽 뒤에 있으므로 넘기지 않고 `strike2`로 바로 들어간다. 화면 오른쪽으로 벨 때 b 짝을 쓴다(`HeroBlade.Cut`). 검이 지나는 면이 시선과 나란해지지 않게 하려는 것이고, 두 짝의 바닥 각도와 때는 같아서 판정은 하나다. `FrostBlade`가 지팡이 뼈에서 날의 두 끝을 읽어 초당 240번 칼자국을 적고, 거기서 궤적 띠·얼음가루·파편·바닥 안개를 짓는다. 맞는 부채꼴은 `HeroStrike.Arcs`에 따로 있으므로 동작을 고치면 `HeroBladeTests`가 어긋남을 잡는다. 날이 자란 데의 지팡이는 `HeroBlade.Swallowed`만큼 가늘어져 사라진다. 날과 몸의 앞뒤는 `LiveHero`가 적은 깊이 그림(`Depths`)으로 화소마다 가른다. 이 그림은 색과 함께 걸고 지우면 지워지지 않으므로(첫째 타깃만 지워진다) 그리기 전에 따로 지운다. 그러지 않으면 지난 자세의 지팡이와 망토가 쌓여 날을 자른다.
  - 앞으로 나아가는 것은 판이 하고(`Swing.Lunge`, `LungeFrom`~`LungeTo`), 동작 속의 발은 그만큼 뒤로 흘러 땅에 박혀 있다. 적이 가까워 덜 내디디면 `HeroBlade.Tread`가 발마다 되돌릴 거리를 내고, `HeroMesh.Follow`가 발을 옮긴 뒤 무릎을 다시 푼다. 거리와 때는 `StrikePattern.cs`의 표, `swings.py`의 `LUNGE`, `HeroBlade`의 걸음 표(`Paces`)가 같아야 하고 `HeroBladeTests`가 발이 미끄러지는지 지킨다.
  - 처음 누르면 검만 맺는다(`Strike.Forging`, 0.5초 = `HeroStrike.Draw`). 이때 `Hero.Strike.Time`은 음수이고, 메시의 `forge` 동작을 그 길이에 맞춰 돌린다. 맺은 키를 떼기 전(`Strike.Spent`)에는 베지 않는다.
  - 다음 타를 누를 수 있는 때는 `HeroStrike.OnBeat`가 정한다. 규칙(`Press`), HUD의 칸, 날을 달리는 빛(`FrostBlade.Signal`), 자동 조작이 모두 이것을 묻는다. 여는 때는 `Swing.Open`, 기다리는 시간은 `HeroStrike.Grace`, 첫 타만 데이터의 `window`다. 어긋나게 누르면 `HeroStrike.Break`가 검을 깨뜨린다.
  - 베는 동안(얼음 검을 휘두르는 장을 `HeroMesh.Follow`의 `next`로 이어 갈 때)에는 검을 든 상체(`wield`)를 얹지 않는다. 얹으면 몸과 궤적은 베는데 두 손과 검은 든 자세에 멈춰 있다.
  - 검을 든 동안(`HeroStrike.HeldSlot`) 다른 칸은 `HeroStrike.Locks`가 막는다. `WeaponsSystem.CanCast`·`CastActive`와 `HeroGuard.Ready`가 이것을 묻고, HUD는 칸을 어둡게 한다.
  - 휘두르지 않을 때의 상체는 `blade` 한 장이다. 걸어서 끊으면(`Step` 0, `Cut`은 남음) 그 휘두르기의 되돌리는 장을 걷는 다리 위에 얹는다(`HeroBlade.Look.Arm`, `HeroMesh.Follow`의 `wield`).
  - 날은 `IceShardMesh.AddBlade`의 `form`(0~1)으로 밑동부터 굵어지고, 얼음이 그 자리에 닿는 때(`IceShardMesh.Reached`)를 빨려 드는 알갱이와 돋는 잔결정(`FrostBlade.Forge`)이 함께 쓴다.
  - 그리는 차례는 가루 덩이 → 궤적 → 검과 파편 → 낱알(`Grain`) → 그 위를 스치는 옅은 가루다. 가루는 화면을 보는 판이고(`IceShardMesh.AddPuff`, `IceShard.fx`의 `Powder`), 땅 밑으로 내려가는 아래쪽은 앞쪽 바닥으로 옮겨 바닥 깊이에 잘리지 않게 한다.
  - 벽 너머로 새지 않게 칼자국을 24칸으로 나눠 칸마다 나아갈 수 있는 거리를 한 번씩만 잰다.
- 서 있다가 나서면 앞에 둔 발이 이미 디디고 있는 장부터 걷는다(`HeroControlSystem.Animate`). 걷기와 달리기는 한 장의 시간이 달라 장 번호로 옮긴다.
- `Hero.fx`는 원화가 이미 빛을 받은 그림이라 게임의 빛을 곱하면 묻히는 것을 막으려고 어두운 데만 밝힌다. 모형의 면이 보는 쪽도 칸 크기로 따로 남기고(`LiveHero.Relief`), `NormalWrite.fx`의 `Body`가 그것을 법선으로 쓴다. 그림의 명암을 요철로 읽으면 바지 주름이 줄무늬가 된다.
- 메시(`OwnAssets/heroes/crow.mesh`, `crow_atlas.png`)는 `tools/HeroModel`이 만든다. 파일이 없거나 메시에 없는 동작이면 예전 2D 시트로 그린다.
- 탄은 손 높이에서 나가고(`StaffLaunch`) 인페르노만 지팡이 끝에서 나간다(`LiveHero.Tip`).
- 3D 주인공이 제자리에서 주문을 쏘면 발사 3틱 뒤에 어깨가 젖혀지고 10틱 뒤부터 팔을 거둔다. 등을 보이고 파이어 볼트를 쏠 때는 오른손이 몸 중심에서 벗어나 있으므로, 휘두르는 장부터 거두는 장까지 허리 위를 틀어 지팡이가 탄도를 가리키게 한다(`HeroCast.Shot.Aim`). 탄의 출발점·방향과 이동·피격·다음 시전의 전환 시점은 그대로다.
- 제자리에서 크게 돌아설 때는 몸을 낮추는 만큼 망토 아랫단을 모아 든다(`CapeCloth.Trailing`). 파이어 볼트를 모으면서 돌아서면 이번 시전의 발밑 불길 높이를 최대 40%, 불길과 빛의 세기를 최대 50% 낮췄다가 발을 디디면서 되돌린다(`FireCastArt.Collect`).

**아르켄**(`ArkenKing`, `ArkenKingArt`, 2026-12-29)은 부품 하나가 세 페이즈를 모두 맡는 보스다.

- `ArkenBody`가 동작마다의 시각·범위·고르는 규칙을, `ArkenMoves`가 모형에서 뽑은 길이와 지팡이가 지나간 자리를 갖는다. 판정(`ArkenKing`)과 그림이 같은 함수를 읽으므로 보이는 자리와 맞는 자리가 같다. 피해와 쉼은 `act1.json`의 `arken_king` 한 줄에만 있다.
- 왕이 불러낸 문과 유령 호위대(`ArkenCourt`)는 왕의 동작과 따로 끝까지 움직이고, 페이즈가 바뀌거나 왕이 쓰러지면 거둔다.
- 벽 너머에는 판정이 닿지 않는다. 벽 뒤로 지나간 지팡이는 맞힌 것으로 치지 않아, 뒤이은 진동이 그대로 온다.
- 몸은 `OwnAssets/bosses/arken`의 모형(Brotli로 줄인 `.br`)을 `ArkenRig`가 읽어 그린다. 1초를 스무 장으로 끊고, 장이 떠 있는 동안 몸이 나아간 만큼 되돌려 디딘 발이 미끄러지지 않게 한다. 동작이 바뀌면 0.2초 동안 두 자세를 섞는다. 읽지 못하면 예전 2D 시트로 그린다.
- `ActPreload.HasBoss`는 해당 층의 방 목록에서 보스와 중간 보스를 찾는다. 층 구분이 없는 길도 그 길의 방만 살핀다. 제사장과 숲에서는 모르덴·이셀라·아르켄을 미리 읽지 않는다. 아르켄 모형은 4층에서 방을 옮겨도 유지하며 다른 층에 콘솔로 소환하면 그때 읽는다.
- 보스 체력 막대는 `ActPreload.Sprites`가 해당 층이나 길에서 만날 수 있는 적의 `ShowBossBar`를 보고 준비한다. 숲길 문지기도 포함한다. `ArtServices`는 로딩 막대와 공유하는 틀을 유지하고 `BossBarArt.Prepare`로 체력·피격 잔량·빈 홈을 미리 만든다. 로딩 화면에서 이미 만들었다면 그대로 쓴다.
- 젖은 정도(`.wet`)는 점마다 네 바이트다. 살은 27 이상이고, 1(뿌리)~24(끝)는 머리칼의 자리다(2027-01-01, 도구 `room/hair.py`). `ArkenBody.fx`가 관에 눌린 뿌리를 조금 어둡게 묻고 끝으로 갈수록 결을 따라 가늘게 빛나게 한다. 확정한 겉모습이라 머리칼의 모양과 색은 바꾸지 않았다.
- 땅에서 솟는 촉수는 `ArkenSprouts`, 문과 유령은 `ArkenCourtArt`, 문빛은 `ArkenShineArt`, 촉수가 때린 자국은 `ArkenSlime`이 그린다.
- 모형을 고칠 때는 환경 변수 `ARKEN_RIG`에 1페이즈 몸 파일을 적으면 그 폴더의 줄이지 않은 파일을 읽는다. `ARKEN_DATA`는 수치만 바꾼 `act1.json` 사본을 읽는다.

**문지기 기사**(`GateKnightArt`, 2026-12-27)는 석상인 척 서 있다가 깨어나는 보스라 배경과 같은 사실적인 쇠와 돌로 그린다. 장으로 끊지 않고 모든 프레임에 새로 그린다.

- 싸우는 몸은 440×324 칸(발 220,206) 하나에 그려 유닛 그림처럼 쓴다. 가림, 방의 빛, 테두리, 그림자가 다른 적과 같은 길을 간다. 움직이지 않는 석상·꽂힌 칼집·다시 굳은 몸은 한 번만 그려 둔다. 석상이 없는 스테이지에서는 아무것도 읽지 않는다.
- 갑옷은 부품마다 뼈 하나에 단단히 매달려 있다(`GateKnightRig`). 뼈는 `GateKnightBody.Pose`가 준 손·발·칼의 자리에서 푼다. 공중제비로 내려찍은 뒤에는 칼끝이 박힌 자리에 남고 손과 몸이 칼을 따라간다(`KnightStance.St`). 골반이 먼저 돌고 가슴, 손, 칼이 차례로 끌려온다.
- 걷기·달리기·옆걸음·제자리 돌기는 `KnightGait`가 발을 땅에 박아 두고 푼다. 빠르기와 방향이 바뀌어도 발이 미끄러지지 않는다. 발이 닿는 때에 발소리를 낸다(`WorldRenderer.KnightSteps`).
- 망토와 자락(`KnightCloth`)은 틱마다 물리로 풀고, 목의 팔(`KnightArm`)은 여섯 마디와 손가락을 뼈 34개로 푼다. 팔 모형은 꼭짓점마다 뼈 넷에 나눠 매달린다(`tools/GateKnight/arm.py`). 팔은 목 테두리 안에서 나오므로 멀리 뻗을 때 테두리 위로 솟았다가 넘어간다(`Pose.Arch`, `KnightArm.Over`). 어깨 뒤에서 난 팔로 보이지 않게 하려는 것이다. 뻗은 팔은 한 평면에서 가운데 관절 하나로만 크게 꺾고(`Elbowed`) 그 팔꿈치를 위로 세운다. 마디마다 고르게 굽히면 지그재그로 접혀 고무관처럼 보인다. 모형에서도 팔꿈치 자리만 뼈가 불거지고 나머지 마디는 살 밑에 있다. 힘을 빼고 거둘 때는 팔꿈치를 화면에서 옆으로 벌려 위팔과 아래팔이 한 기둥으로 겹치지 않게 한다. 거두는 팔은 처지는 만큼 목 안으로 끌려 들어가고(`Withdraw`), 동작이 바뀌어도 나와 있던 길이가 한순간에 사라지지 않는다. 치켜든 손은 넓은 면을 화면 쪽으로 튼다(`Plain`). 땅에 박은 손은 손목을 고정하고 팔꿈치와 어깨로만 누른다. 쇠고랑 밑은 밀려 올라온 흙과 돌(`KnightMound`)로 덮어 땅 위에 세워 둔 것처럼 보이지 않게 한다. 흙은 몸과 다른 칸에 그린다(`GateKnightArt.Mound`). 한 칸에 그리면 보스의 테두리빛과 대상 표시가 흙까지 두른다. 땅에서 솟는 손은 솟기 0.5초 전부터 상대의 발 양옆에서 돌판이 들리고, 0.46초 전부터 손가락 끝이 그 틈을 비집고 나온다(`KnightSpikes.Stone`, `Sprout`). 돌판은 안쪽 끝이 들리고, 볕을 받던 윗면은 바닥보다 밝고 뜯긴 옆과 밑은 어둡다. 바닥 자갈과 같은 색이면 들린 줄 모른다. 손이 솟고 나면 돌판은 0.3초 안에 젖은 흙빛으로 가라앉고 손보다 먼저 내려간다. 밝은 채로 남으면 다음 손의 돌판과 섞여 어디가 새 자리인지 알 수 없다. 돌판과 손가락은 상대의 다리보다 앞에 그린다. 옆으로 쓸기(`Sweep`)는 닿기 0.43초 전부터 팔을 옆으로 눕혀 위에서 치는 손과 나눈다. 옆이나 등을 보일 때는 벤 칼도 같은 쪽에 있으므로 손을 칼보다 높이 들고 위로 돌아 떨어뜨린다. 긁기(`Rake`)는 손가락을 오므리며 끝까지 당겨 준비하는 동안 멈춰 보이지 않게 한다. 바닥을 긁는 두 동작(`Sweep`·`Rake`)은 손톱이 지나간 길을 따라 잔돌이 밀려난다(`GateKnightArt.Scrape`, `MeteorArt.AddSpill`). 손바닥이 덮은 자리에는 파편과 흙먼지를 그리지 않는다(`FxSystem.Knock.Clear`). 덮어 그리면 닿는 순간의 손이 보이지 않는다. 손끝은 규칙이 정한 자리와 때에 맞춘다(`Hand_IsWhereTheRuleSaysItIs`). 화면은 두 틱 사이를 이어 그린다. 망토는 뼈마다 잰 갑옷 뒤쪽 윤곽(`KnightRelief`) 밖으로 밀어 등판과 엉덩이 갑옷이 천을 뚫지 않는다.
- 벗겨진 투구(`KnightHelm`)는 떨어져 튀고 구른 뒤 그 자리에 남는다. 몸에 붙은 투구 조각은 떼어 놓으면 투구로 읽히지 않아 떨어지는 순간부터 따로 빚은 모형(`tools/GateKnight/helm.py`)으로 그린다. 기사가 어느 쪽을 보고 있었든 눈구멍이 화면 쪽을 보게 멎는다.
- 칼 궤적은 `KnightTrail`이 칼날의 화면 자리를 1/240초 칸으로 적어 두고 `KnightSlash`가 그린다. 날 전체가 훑은 면이 두께 있는 유리처럼 남아 뒤 풍경(불길과 튀는 돌까지)을 꺾고 색을 가른다. 지금 날이 있는 쪽이 가장 밝고 꼬리로 고르게 옅어진다. 가는 줄만 남지 않도록 끝줄이 몸보다 먼저 꺼진다. 칼이 도는 면을 옆에서 보면(정면 내려찍기) 폭이 선으로 눌리므로 두께를 `Edgewise`만큼 벌리고 유리의 빛도 절반까지만 줄인다. 찌르기는 칼을 감싼 창 모양이고, 달려드는 동안에는 띠를 남기지 않고 찌르는 순간에만 낸다. 밝은 끝줄이 실제로 베이는 끝이다. 색은 투구가 떨어진 뒤에도 흰 쇳빛 그대로다(2026-12-30 사용자 결정, 그 전에는 핏빛이었다). 적어 둔 자리에서 사그라들어 기사가 돌아서도 따라 돌지 않는다. 화면 전체를 비트는 왜곡 지도(`Distortion`)는 성겨서 또렷한 테를 내지 못하므로 바닥을 쓰는 손(`Sweep`)에만 쓴다. 긁어 올리는 손에 쓰면 곁의 관과 돌이 휘어 보인다.
- 모형을 읽지 못하면 같은 모형에서 뽑은 여덟 방향 정지 그림(`own/monsters/gate_knight.png`)으로 그린다. 메시와 그림을 다시 굽는 법은 `tools/GateKnight/README.md`에 있다.

주인공의 광택은 `NormalWrite.fx`가 픽셀의 색과 밝기로 천·가죽·금속·지팡이 보석을 추정해 다르게 기록한다. `TiltShiftRenderer`는 가로·세로 1/4 크기의 초점 마스크에 유닛과 투사체를 표시해 화면 상하단에서도 전투 대상을 읽을 수 있게 한다.

처치 원소(`CorpseSpawned.KillingElement`)는 연출에만 쓴다. 시체 사용 여부와 효과음은 기존 `DeathMark` 판정을 따른다. 빙결 파쇄는 냉기 주문과 같은 3D 얼음 조각을 쓰고, 화상으로 그을린 일반 적은 `SpriteNoShadow.fx`에서 몸과 접촉 그림자가 함께 타들어간다. 일반 화염 직격은 재만 흩날리고 번개로 죽으면 몸 안에서 0.32초 동안 방전한다.

- **(2026-11-14 사용자 결정) 검은 안개 칠 끔**: `rules.sight.paint_fog: false` 면 ③ 안개 합치기를 건너뛴다 — 안 보이는 곳도 셰이더 빛의 어둠(주변 밝기)으로만 보이고 문·벽에 검은 안개가 끼지 않는다.
  시야(`VisibilityField`)·적 숨김(`FogMath.EnemyAlpha`)·공정성·미니맵은 그대로라 `f.Fog` 도 참으로 둔다. 기본값은 참(예전 그림 — 시험 월드).
- **(2026-11-14 사용자 요청) 블룸 ⑦b**: 7층 발광 뒤·디버그 겹침·8층 화면 효과 앞에 `Rendering/BloomRenderer` 가 `WorldRT` 를 받아
  ① `BloomExtract.fx` 로 ½ 크기 밝은 부분(RGB 최댓값 − 문턱 0.62, 부드러운 무릎 0.2 — 색 비율은 그대로) → ② ¼ 로 줄여 `BloomBlur.fx` 가로·세로(9탭 가우스를 선형 표본 5번)
  → ③ ⅛ 로 한 번 더 줄여 흐림 → ④ ¼ ×0.55·⅛ ×0.45 를 `WorldRT` 에 가산. 빛을 곱한 뒤라 어두운 던전 바닥은 문턱 아래고 불덩이·폭발·번개·발광만 번진다.
  셰이더를 못 읽으면 블룸 없음(로그 `BLOOM shader=off`). 화면 UI(9층)는 번지지 않는다.
- **(2026-11-13 사용자 결정 — 셰이더 빛, 벽 그림자는 은은하게)** 셰이더 파일(`Shaders\GroundWrite.mgfxo`·`LightAdd.mgfxo`)을 읽으면 `Rendering/ShaderLight` 가 아래 ② 를 대신하고 `LightRT` 는 `WorldRT` 크기(전체 해상도)다.
  MGCB 없이 저장소 로컬 도구 `dotnet-mgfxc`(3.8.6.1, `.config/dotnet-tools.json`)가 빌드 때 `Shaders\*.fx` 를 OpenGL 용으로 컴파일한다(`CompileShaders` 대상 — 바뀐 것만). 못 읽으면 로그 `LIGHT shader=off reason=…` 뒤 아래 480×270 방식 그대로.
  ① 바닥 y 버퍼(`GroundRT`): 0~5층 그림 중 벽 항목·주인공·적을 같은 차례로 다시 찍어 픽셀마다 "서 있는 바닥 y"(카메라 기준 (y + 512) × 16 을 16비트 RG)를 쓴다. 유닛 = 발 y(문이 된 기사처럼 팔과 칼을 발보다 앞으로 길게 뻗는 몸은 그 땅이 발보다 얼마나 앞인지를 A 에 1 − px ÷ 512 로 덧적는다 — `GroundWrite.fx` 의 `Reach`. 고인 물만 읽어 뻗은 손목을 물이 덮지 않게 하고, 나머지는 A 를 "값 있음"으로만 본다),
  벽 기둥 = 2px 세로 조각마다 칸 가운데 y 를 화면 x ±32 이웃 막힌 칸 가운데 y 쪽으로 선형(벽 줄을 따라 바닥선이 이어짐), 바닥 위 조각·덧그림 = 칸 가운데 y. 값 없는 픽셀(바닥)은 자기 자리.
  ② 빛마다 둘레 사각형(위로 176px 더 — 바닥은 반경 안이고 그림은 위인 벽·유닛)을 `LightAdd` 로 더함: 감쇠 = smoothstep(1 − 바닥 자리 거리/반경)(예전 텍스처 곡선),
  벽 그림자 = 바닥 자리 → 빛 사이 칸 막힘 지도(시야 막힘 칸 N×N, 선형 표본)를 16번 보고 최댓값 × 0.8(2026-11-15 "구조물들도 그림자" — 0.45 에서 올림) 만큼 어둡게(앞뒤 36px 는 건너뜀 — 벽 자기 칸·벽에 붙은 횃불).
  ③ 안개 RT 는 480×270 그대로 늘려 합치고, ④ 최소 밝기는 `LightRT` 크기 보조 RT 를 쓴다. SpriteBatch 는 패스 적용 뒤 0번 텍스처 칸을 그리는 텍스처로 덮으므로 셰이더의 바닥·막힘 샘플러는 s1·s2 에 고정한다.
  **뜬 빛(2026-11-13 사용자 요청 "파이어볼·미사일도 바닥에 빛이 비치게, 그린 빛이 아니라 3D 로")**: 점 빛(`PointLight`)에 높이가 있다. 투사체 정의 `light`(색·반경·세기·높이 — 파이어볼 170px·40px 등)가
  날아가는 동안 짧은 빛으로 들어가고, `LightAdd` 는 높이 > 0 인 빛만 3D 거리 √(바닥 거리² + (빛 높이 − 픽셀 높이)²) 를 쓴다(픽셀 높이 = 바닥 y − 픽셀 y, 바닥은 0).
  바로 아래 바닥은 높이만큼 덜 세고 벽은 빛 높이 부근이 가장 밝다. 주인공·맵 점 빛·폭발 빛은 높이 0 이라 예전과 같다. 예전 빛 텍스처 경로는 높이를 쓰지 않는다.
  적 정의에도 같은 `light`(`CarriedLightDef`)를 둘 수 있다 — 불타는 해골 110px 주황(몸에서 나는 불빛, 해골과 갈리게).
  **유닛 그림자(2026-11-13 사용자 요청 "그림자도 셰이더로 3D 효과")**: 원작 그림에 구운 그림자(색인 0 = 검정 × 알파 0.5)는 한 방향으로 고정이라 빼고 빛에서 다시 만든다.
  ① 0~5층 SpriteBatch 를 `SpriteNoShadow.fx` 로 그려 "그림 알파 < 0.7 이면서 거의 검정" 픽셀만 버린다(빛 텍스처처럼 흰색에 부드러운 알파인 그림은 그대로).
  ② 빛을 더한 직후 `LightRT` 에 `UnitShadow.fx` 로 빛을 깎는다(dest × (1 − 알파), 바닥 y 버퍼에 값이 있는 벽·유닛 픽셀은 뺌 — 그림자는 바닥에만):
  유닛마다 발밑에 가장 세게 닿는 빛 2개(자기 자리 빛 제외)의 반대쪽으로 실루엣을 눕힌다. 주인공 등불은 별도 길이와 농도를 쓴다.
  실루엣 꼭짓점 = 발 F + 가로 축 × (x − F.x) + 빛 반대 방향 × (F.y − y) × 길이를
  바닥 공간(세로 ×2)에서 계산해 화면으로 되돌린 기울인 사각형. 가로 축은 빛이 앞뒤면 화면 가로, 옆이면 빛과 직각 쪽(몸 두께가 남게).
  길이 = 바닥 거리 / 빛 높이(높이 0 빛은 110px 로 봄) 0.3~1.5, 기본 진하기 = 발밑 빛 세기(감쇠 × 밝기 × 세기) × 0.75, 상한 0.6 × 모양 알파.
  발 가까이는 진하게, 높이 있는 부위는 옅게 투영한다. 부드러운 그림자를 켜면 현재 프레임 안에서 높이에 따라 최대 4.2px까지 표본을 넓힌다. 비탄의 신부는 그림자만 기본 농도의 34%로 줄인다.
  `NormalWrite.fx`는 적의 피부·뼈·갑옷·수의에 서로 다른 요철과 광택을 적용한다. 개체 ID와 생성 틱으로 색조와 마모도를 고정한다.
  유닛의 큰 굴곡은 `BodySlope`가 만든다(2026-12-22). 픽셀 둘레 18px을 32번 훑어 그림의 알파가 많은 쪽을 찾고, 윤곽에서 가장 가파르고 몸 가운데로 갈수록 평평한 법선을 낸다. 미리 구운 법선 그림을 쓰지 않으므로 몬스터를 더해도 따로 할 일이 없다.
  `LightAdd.fx`는 이 법선으로 빛마다 `UNIT_BACK` 0.3 ~ `UNIT_FRONT` 1.8배를 준다. 적 300마리(`--stress 300 --freeze-ai`)에서 프레임 시간 차이는 측정 오차 안이었다(p50 4.2~4.4ms).
  `FxSystem`은 비탄의 신부가 지나간 위치를 21틱 동안 보관한다. `EnemyMagic.fx`에서 수의 아래 연기와 발사 전후의 골편을 그린다.
  `SpellSurface`는 달리기·대시의 실제 이동 거리와 폭발 위치를 기록한다. `GroundFog`(2026-12-22 부터 기본 끔, 콘솔 `fog on`)는 최대 48개 흔적을 기존 안개 흐름에 합성하고 1.15초에 걸쳐 원래 밀도로 되돌린다.
  셰이더를 못 읽으면 ①·② 모두 없고 원작 구운 그림자가 그대로 보인다. 시체·획득물은 그림자를 드리우지 않는다(구운 그림자도 ① 로 빠짐).
- `LightRT`(480×270, 월드의 절반 해상도 — 부드러운 빛, 채움 비용 ¼)를 `주변광 × (1 − 어둠)` 으로 지운다.
- 빛마다 미리 만든 방사형 그라데이션 텍스처(코드로 생성, 256px)를 색 × 세기로 **가산**해 그린다(주인공·점 빛·폭발·지옥불). 깜빡임·맥동은 세기에.
  깜빡임 = `StableHash(seed, lightId, stageTick)`, 맥동 = 스테이지 틱의 사인(3.4). 현재 조명 값(주변광·어둠·점 빛)은 `World.Lighting` 에서 읽는다(`light_change` 가 바꿈).
- `WorldRT` 위에 `LightRT` 를 **곱하기 혼합**(`ColorSourceBlend = DestinationColor, ColorDestinationBlend = Zero`)으로 늘려 그린다.
  → 주변광 곱하기와 어둠 뚫기가 한 번에 된다(기획 10.5 의 두 단계와 같은 결과, 단 빛이 겹쳐도 1 을 넘지 않음). 마름모 바깥도 같이 어두워진다.
- 빛 상한 64: 주인공·점 빛을 먼저, 남는 자리를 짧은 빛(폭발) 중 주인공에게 가까운 순으로.
- **`LightRT` 를 만드는 순서**(v0.5): ① 바탕(`주변광 × (1 − 어둠)`)으로 지움 → ② 빛 가산 → ③ **안개 합치기**(7.10: 보이는 정도로 곱하고 기억 밝기를 더함) → ④ 유닛 최소 밝기(아래) → `WorldRT` 에 곱하기.
  ③ 이 ② 뒤라 폭발·장판 빛도 보이는 정도로 잘린다 — 시야 밖 땅을 밝히지 않는다(기획 10.7). ④ 가 ③ 뒤라 시야 경계·기억 칸에 선 대상도 하한을 받는다. `--reveal` 이면 ③ 을 건너뛴다.
- **혼합 상태 규칙**(v0.5.1): 셰이더가 없으므로 SpriteBatch 기본 효과의 결과는 **텍스처 색 × 틴트**이고, 최댓값 혼합(`BlendFunction.Max`)은 혼합 계수를 무시한다.
  그래서 "그림 모양을 값 g 로 찍기" 를 색 채널로 하면 들어가는 값이 g 가 아니라 **그림 색 × g** 다(어두운 벽·적 픽셀일수록 값이 작아짐). 값은 늘 **알파 채널**에 담는다 —
  틴트 (255,255,255,g) 의 결과 알파는 그림 알파 × g 로 그림 색과 무관하다. 쓰는 혼합 상태는 7.10 표(`FogBlend`)에 모았다.
- **유닛 최소 밝기**(`lighting.unit_min_light` = m > 0, 6.12, v0.5.1 다시 씀): 안개까지 합친 `LightRT`(L) 에서, **그리는**(안개 알파 > 0) 주인공·획득물(3층)·적(기획 10.5 "유닛 밝기 하한" 의 대상)
  (2026-12-22: 적은 m = `enemy_min_light` 로 아래 순서를 한 번 더 돈다. 시체(2층)는 숨진 뒤 `CorpseDimTime` 1.2초 동안만 적의 하한을 줄여 가며 받고 그 뒤에는 받지 않는다)
  모양 안만 max(L, m) 으로 올린다. 보조 렌더 타깃(`MemRT` 를 다시 씀 — 7.10 ③ 뒤라 비어 있음)으로 네 번 그린다.
  1. 보조 RT 를 (0,0,0,0) 으로 지우고 `LightRT` 를 색만 복사(`CopyRgb`).
  2. 1px 흰 텍스처를 화면 전체에 틴트 (m,m,m,1) 로 `MaxRgb` → 보조 RT 의 색 = max(L, m).
     (2026-12-22: 셰이더 빛이면 `LightAdd.fx` 의 `UnitFloor` 기법으로 칠한다. 유닛 법선이 있는 픽셀은 m 에 0.5~1.15 를 곱하고, 획득물처럼 법선이 없는 픽셀은 m 그대로다 — `ShaderLight.DrawUnitFloor`)
  3. 대상들의 현재 프레임을 절반 크기로, 틴트 (255,255,255, a) 로 `MaxA` → 보조 RT 의 알파 = 그림 알파 × a. a = **안개 알파 × 그림 알파**(`AlphaMul`·등장·사라짐).
  4. 보조 RT 를 `LightRT` 에 `LerpRgbBySrcA`(SourceAlpha / InverseSourceAlpha) → `LightRT` = max(L, m)·a + L·(1 − a).
  → 불투명한 대상 픽셀은 그림 색과 상관없이 빛 ≥ m(유닛은 굴곡에 따라 0.5m~1.15m) 이다(색 채널에 찍던 v0.5 방식은 어두운 픽셀에서 하한이 m × 색으로 떨어졌다). 바닥·벽은 원작처럼 어둡다(기획 10.5 의 판독성).
  흐림 띠·0.15s 바뀜 중인 적(a 작음)은 둘레 땅보다 a 만큼만 밝아진다 — v0.5 처럼 m 을 그대로 쓰면 반투명한 적의 실루엣 안 **바닥까지** m 을 받아, 거의 투명한 적 자리에
  둘레보다 2~3배 밝은 바닥 모양이 먼저 드러났다(기획 리뷰). 그림 알파도 같은 이유로 곱한다(`phase_through` 0.3, 등장 연출). 그림자 픽셀(알파 0.5)은 반만 오르지만 색이 검정이라 보이지 않는다.
  적 투사체·발광은 이미 7층(빛 뒤)이라 영향 없다. 시체(최대 150)·획득물(보석 최대 300)도 같은 목록에 넣는다 — 절반 해상도에 작은 그림이라 채움 비용이 작고, 같은 텍스처끼리 모으면 호출도 몇 번이다.
  대가: 유닛 앞에 안쪽 벽 기둥·앞둘레 턱이 겹치면 그 벽 위에 유닛 모양으로 밝은 자리가 생긴다 — 가림 판정과 같은 사각형 검사로 **앞 벽이 겹친 유닛은 건너뛴다**(7.4 발광과 같은 처리).
  `LightRT` 가 절반 해상도라 테두리 1px 정도가 바닥에 번진다(부드러운 테로 허용). 값이 0 이면 이 단계 전체를 건너뛴다.
  시야 밖이라 그리지 않는 대상은 이 목록에도 넣지 않는다(기획 10.5 "하한은 시야 안에서만"). 늘 보이는 중간 보스·보스·닿은 적·점화 중 자폭 적은 a = 1 로 늘 넣는다.
  확인은 10.2 "안개 고정 장면" 의 빛 지도 PNG(대상 모양 안 값 ≥ m)다.

### 7.8 손맛

| 요소 | 구현 |
|---|---|
| 피해 숫자 | 게임 쪽 풀 120개. 시뮬레이션의 `DamageNumber(Tick, Target, Pos, Value, Crit, ToHero)` 표시 이벤트를 받아 같은 대상 0.1s 안이면 합침. 0.6s 동안 24px 위로 + 알파 감소. 9층. 설정에서 끄면 그리지 않음 |
| 번쩍임·발광 | 7.5 |
| 넉백·히트 스톱·슬로모션 | 시뮬레이션(4.6, 3.3) |
| 흔들림 | 7.2 |
| 처치 연출 | 시체 층 + 작은 보석 튀어 오름(표시만, 0.25s, 실제 보석은 시뮬레이션 위치에 바로 있음) |
| 위험 예고 | `Telegraph` 개체를 1층에 원/선으로, 남은 시간 비율만큼 안쪽이 차오름 |
| 레벨업 빛 기둥·정예 상자 | 표시 이벤트 → `FxSystem`(`fx_levelup_pillar` = 원작 `ressur1`). 선택 뒤 주변 적 밀어내기는 시뮬레이션(3.3, `level_up_push`) |
| 커서 | `DIInop.cur`(원작 exe) 를 `CursorLoader` 가 읽음(ICO 머리글 → 첫 항목, PNG 면 그대로 / BMP 면 32비트·AND 마스크 해석) → `MouseCursor.FromTexture2D(tex, 0, 0)` |

### 7.9 소리 (v0.3, WP8, 기획 12.7)

**흐름** — Core 의 시뮬레이션은 소리를 모른다.

```
시뮬레이션 단계들 ── 표시 이벤트 ──▶ PresentationBuffer { Effects(FxEvent), Corpses, DamageNumbers, Shakes, Cues(CueEvent) }
                                                      │ 프레임 끝, PlayScene: FxSystem.Consume → Audio.Consume → Clear
                                                      ▼
            AudioSystem(게임) ── 연결 표(6.15)로 소리 ID ──▶ SoundMixer(Core, 고르기) ──▶ SoundBank·MusicPlayer(재생)
씬(타이틀·오버레이) ── PlayUi("menu_move") / PlayMusic("title") ─┘
```

**신호 `CueEvent`**(Core `Sim/Contracts/Presentation.cs`, 계약 WP1b) — "무엇이 일어났나" 만 싣는다.

```csharp
public enum CueKind : byte { WeaponFired, EnemyAttack, EnemySpecial, EnemyWindup, EnemyHit, EnemyShot, HeroHurt, HeroDied,
                             PickupCollected, PickupDropped, BossArrived, BossPhase }
public readonly record struct CueEvent(int Tick, CueKind Kind, Vector2 Pos, IDef? Subject, EntityId Source = default);
// PresentationBuffer.Cues + Cue(in CueEvent) — Enabled 가 false(그래픽 없는 시험)면 쌓지 않는다
```

| 신호 | 내는 곳(단계) | `Subject` | 연결 키(6.15) | 분류 |
|---|---|---|---|---|
| `WeaponFired` | WP3 `Weapons`(발동 한 번에 하나 — 여러 발이어도) | `WeaponDef` | `weapons.<id>.fire` | weapon_fire |
| `EnemyAttack` / `EnemySpecial` | WP4 `EnemyThink`(능력·패턴이 `attack`·`special` 클립을 시작할 때) | `EnemyDef` | `enemies.<id>` → 없으면 `sprite_sets.<묶음>` 의 `attack`/`special` | monster(보스면 boss) |
| `EnemyHit` | WP3 `DamageResolve`(적에게 실제로 들어간 피해) | `EnemyDef` | 같음, `hit` | monster_hit |
| `EnemyFrozen` | `Elements.Freeze`에서 빙결이 처음 걸리고 프레임 끝까지 살아 있는 적 | `EnemyDef` | `ui.enemy_frozen` | weapon_hit |
| `EnemyWindup` | 휘두르는 소리를 스스로 늦춰 내는 패턴이 시작할 때. 대사만 듣는다. `EnemyAttack`은 실제로 휘두르는 순간에 따로 낸다 | `EnemyDef` | 없음 | — |
| `EnemyToppled` | 좀비가 죽지 않고 쓰러질 때. 정말 죽은 줄 알게 죽는 소리를 낸다 | `EnemyDef` | `enemies.<id>` → 없으면 `sprite_sets.<묶음>` 의 `death` | monster |
| `EggHit` | 같음(깨지 않은 알이 맞고 버팀. 터뜨린 타격은 `EggBurst`만) | `EnemyDef` | `ui.egg_hit` | monster |
| `ProjectileReleased` | 아이스 볼트 개별 발사·프로즌 오브 비행 중 파편 방출 | `ProjectileDef` | `projectiles.<id>.fire` | weapon_fire |
| `StrikeReady` / `StrikeCarry` / `StrikeStep` | 얼음 검 완성 / 늦은 2타 준비 / 내디딤(3타는 발구르기) | `WeaponDef` | `ui.strike_ready` / `ui.strike_carry` / `ui.strike_step`·`ui.strike_stomp` | weapon_fire |
| `StrikeSwing` / `StrikeWave` | 베기(2타 return, 3타 heavy) / 칼끝에서 분리되는 검기(3타 heavy) | `WeaponDef` | `ui.strike_swing`·`ui.strike_return`·`ui.strike_heavy` / `ui.strike_wave`·`ui.strike_gale` | weapon_fire |
| `StrikeHit` / `StrikeBurst` / `StrikeMelt` | 첫 접촉 / 빙결·둔화 폭발(틱마다 한 번) / 검을 거둠·이른 입력으로 부러짐 | `WeaponDef` | `ui.strike_hit` / `ui.strike_burst`·`ui.strike_chilled` / `ui.strike_melt`·`ui.strike_snap` | weapon_hit·weapon_fire |
| `ProjectileBounced` | 아이스 블라스트 첫 착지 | `ProjectileDef` | `projectiles.<id>.bounce` | weapon_hit |
| `EnemyShot` | WP4 `shoot_projectile`·`projectile_spread` | `ProjectileDef` | `projectiles.<id>.fire` | monster(보스면 boss) |
| `HeroHurt` / `HeroDied` | WP3 `DamageResolve`(피격 무적이 아닐 때 한 번) / 죽음 처리 | — | `hero.<World.HeroClass.Id>.hurt` / `.death`(v0.6) | hero |
| `PickupCollected` / `PickupDropped` | WP3 `Pickups` / 드롭 생성 | `PickupDef` | `pickups.<id>.collect` / `.drop` | pickup |
| `BossArrived` / `BossPhase` | WP4 `boss`·`miniboss` 이벤트 / `PhaseController`(페이즈 `voice: true`) | `EnemyDef` | 등장 `voice`, 전환 `phase_voice`(없으면 `voice`) | boss_voice |
| 보스 공격·저체력·승패 | `BossDialogue`가 `CueEvent.Pattern`, 체력, 사망 신호를 확인 | `EnemyDef` | `enemies.<id>.dialogue`에 지정한 공격 또는 상황별 대사 | boss_voice |

- 이미 있는 표시 이벤트에서 나오는 소리: `FxEvent` → `effects.<이펙트 ID>`(무기 맞음·폭발·산 웅덩이·피 분수, 분류 weapon_hit), `CorpseSpawned` → 그 적의 `death`(분류 monster, 같은 종 0.1s 에 한 번).
  화살처럼 맞음 이펙트가 없는 것은 소리도 없다(기획 12.7 "화살은 없음").
- `FxEvent.ProjectileId`가 있는 적중·폭발은 `projectiles.<id>.impact`를 먼저 찾는다. 지정하지 않으면 기존 `effects` 연결을 쓴다. 같은 이펙트를 쓰는 아이스 블라스트와 글레이셜 스파이크도 서로 다른 소리가 난다.
- `HazardLoops`는 `World.Hazards`에서 `hazard_loops`에 연결된 장판을 찾는다. 같은 소리를 쓰는 장판이 여럿이면 거리와 남은 시간을 반영한 음량 중 최댓값으로 하나만 재생한다. 블리자드의 바람은 장판 가장자리에서 620px 떨어지면 들리지 않고, 종료 0.45초 전부터 잦아든다.
- 씬 소리: 레벨업 창(`ui.level_up`)·상자 열기(`ui.chest_open`)·메뉴 이동/선택은 오버레이·씬(WP6)이 `IAudioServices.PlayUi` 로 직접 부른다. 음악은 씬이 `PlayMusic("title")`, `PlayScene` 이 `PlayMusic(<스테이지 ID>)`.
  v0.7: `PlayScene` 은 **액트가 바뀔 때만**(판 시작·계단) `PreloadStage(액트)` → `PlayMusic(<액트 ID>)` 를 부른다. 같은 액트의 방 이동에서는 부르지 않아 곡이 이어진다(기획 12.7). `MusicPlayer` 도 지금 곡과 같은 키면 아무것도 안 한다(이중 안전).
  문 열림은 신호 `DoorsOpened` → `ui.door_open`, 보상 줍기·창 열림은 `RewardCollected` → `rewards.<id>.collect`, 보상 창은 오버레이가 `rewards.<id>.open`(6.15).

**고르기 `SoundMixer`**(Core `Audio/`, 순수 로직 — 시험 대상)
- 한 프레임에 들어온 요청을 (분류 우선순위, 생긴 틱, 들어온 순서)로 정렬해 차례로 본다 → 결정적.
- 버리는 규칙(기획 12.7 표, 값은 `rules.audio`): 같은 소리 ID 최소 간격 0.05s, 같은 소리 동시 3(정의 `max_instances`), 몬스터 맞음 전체 0.08s 에 한 번, 몬스터 죽음 동시 4·같은 종 0.1s,
  보석 0.06s, **일반 24자리와 경보용 여분 3자리, 보스 대사 1자리**(이미 나는 소리는 끊지 않음, 기획 12.7).
- 화면 밖: 그 분류가 `offscreen: false` 이면 `ViewRect` 를 `offscreen_margin`(100px)만큼 넓힌 사각형 밖에서 난 소리를 버린다(보스·중간 보스·이벤트는 늘 냄).
  **안개와 무관**(v0.5, 기획 10.7·12.7): 기준은 화면 사각형뿐이라 화면 안이면 시야 밖(안개 속) 적의 소리도 낸다 — 어둠 속 적의 단서다. `AudioSystem`·`SoundMixer` 는 `World.Visibility` 를 읽지 않는다.
  그래서 "그리지 않는 적의 소리" 가 정상이다. `--reveal` 은 소리 수를 바꾸지 않는다(`AUDIO` 수 같음).
- 좌우: `(x − 화면 가운데 x) / (화면 폭 / 2) × pan(0.5)`, 높낮이: ± `pitch_jitter`. 무작위는 게임 쪽 난수(시뮬레이션 `SimRandom` 과 따로 — 기획 12.7, 15절).
- **자리가 비는 시각은 소리 길이로 센다**: 동시 재생 수(기본 24·같은 소리 3·몬스터 죽음 4)를 세려면 이미 나는 소리가 언제 끝나는지 알아야 한다.
  길이 = `d1/sound/index.json`(1.4, `SoundIndex`)의 표본 수 / 표본율 ÷ 높낮이 배율을 앱 틱으로 올림한 값. 고른 소리는 (끝 앱 틱)을 기록하고, 그 틱이 지나면 자리를 비운다. 반복 소리는 끌 때까지.
  `SoundEffectInstance.State` 는 고르기에 **쓰지 않는다**(장치 지연·벽시계에 따라 달라 로그 수 재현이 깨진다). 재생 칸이 실제로 아직 소리를 내고 있으면 그 칸만 다음 프레임에 다시 본다(고르기 결과와 무관).
- 시간 기준은 앱 틱(벽시계가 아님) — 같은 실행이면 같은 고르기 결과(로그 수까지 재현). 무음과 소리 켬도 같은 길이 색인을 쓰므로 `AUDIO` 수가 같다(10.1 `Audio` 시험).

**재생**(게임 `Audio/`)
- 프리징 스트라이크는 검을 맺기 시작할 때 `WeaponFired`를 내고, 실제로 굳을 때 `StrikeReady`를 낸다. 발 디딤은 `tools/HeroModel/swings.py`의 앞발 착지, 칼바람은 `HitFrom`, 검기는 `WaveOf(step).Cue`를 따른다. 검기 소리는 칼끝에서 검기가 나아갈 거리의 절반만큼 앞에 둔다. 재편집용 원음과 배합은 `G:/Workspace/art-previews/DiabloDefenceRemastered/freezing-strike-1227/sound/`의 `raw/`와 `blade/mix.py`에 보관한다.
- `SoundBank`: `WavTrim`이 WAV 를 다듬어 `SoundEffect`로 만든다(파이프라인 없이, 16비트 PCM — 가져오기가 바꿔 둠). 스테이지 시작 때 연결 표에서 그 스테이지에 쓸 소리만 읽는다(`TextureStore` 와 같은 "나올 수 있는 것" 계산 = `StageReach.Enemies` — v0.6: 고른 직업의 `hero.<id>` 포함). 효과음 전부 수 MB.
  v0.6: 꺼진 스테이지·직업은 시작되지 않으므로 건너뛴 묶음의 소리를 읽을 일이 없다. 음악은 `MusicPlayer` 가 그 곡의 `requires` 를 `ContentAvailability` 로 보고 없으면 `fallback` 을 튼다(6.15, 로그 `AUDIO music=… fallback=…`).
- 단발음은 일반 24자리와 경보 여분 3자리를 쓰며 보스 대사는 따로 보장한다. 장치의 재생 종료 지연에 대비해 `SoundBank`에 여유 칸을 둔다.
- `BossDialogue`는 등장 대사의 현재 자막에 `phase_after`가 있으면 원음의 해당 시각(초)까지 전환 대사만 보류한다. 승패가 나거나 방을 나가면 대기 중인 대사를 버린다.
- 프로스트 노바는 `WeaponFired`로 전용 얼음 파열음을 한 번 낸다. `pj_frost_nova`는 적중음만 재생한다. 숲길 발걸음, 문지기 갑주, 냉기 고리, 프리징 스트라이크 막타의 음원 편집 과정과 원본은 저장소 옆 `art-previews/DiabloDefenceRemastered/sound-tune-1228/`에 보관한다.
- `CreatureSounds`는 방이 바뀌면 재생 시계를 비운다. 돌진하는 구울은 마리마다 `GhoulChargeArt`의 프레임이 바뀌는 순간에 두 손이 바닥을 짚는 소리(`Pounds`)와 포효(`LeapFrame`)를 낸다. 이동 중인 무덤지기·기생체·모르덴과 멀리 있는 신부는 종류별로 가까운 한 마리를 고른다. 왕묘의 저음은 전환 대사와 함께 중앙에서 재생하고, 촉수는 네 박자에 한 번 보스 위치에서 울리며 공격 예고와 겹치면 한 박자씩 미룬다. 약점 개방·기생체 출현·집결 응답과 알이 떨어지고 맞고 깨지고 터지는 소리는 행동이 실제로 시작되는 순간의 신호를 쓴다.
- `RoomAcoustics.At`은 단발 전투음이 시작될 때 주인공으로부터의 거리와 투사체가 통과할 수 있는지를 확인한다. 65px부터 415px까지 음량이 줄고 벽 너머에서는 음량을 추가로 낮춘다. `alert` 소리는 거리 배율을 최소 87%로 유지한다.
- **자리 따라가기 `SoundFollow`**(Core, 2026-12-22 사용자 승인): 재생 중인 단발음은 `SoundPlay.Id` 로 구별하고, 프레임마다 소리를 낸 적·주인공·화면의 지금 자리로 좌우와 거리 음량을 다시 구해 `ISoundSink.Place` 로 옮긴다. 식은 시작할 때와 같은 `SoundMixer.Place` 다.
  적의 몸에서 28px 안에서 난 소리만 그 적을 따라간다. 적이 죽거나 한 틱에 40px 넘게 움직이면(순간이동) 마지막 자리에 남는다. 값은 약 0.15초에 걸쳐 옮겨 벽에 가리는 순간에도 튀지 않는다. 반복음은 `HazardLoops.Pan` 이 크게 들리는 장판·횃불 쪽으로 기울인다.
- **방 잔향**(2026-12-22 사용자 승인): 단발음을 OpenAL 의 EAX 잔향 하나에 함께 보낸다(`DeviceReverb`, 로그 `AUDIO reverb=on`, 장치가 못 하면 `reverb=off reason=…` 로 남기고 잔향 없이 낸다). 보내는 양은 분류의 `send` 를 거리 배율의 제곱근으로 나눈 값이라 멀거나 벽에 가린 소리일수록 직접음보다 울림이 더 남는다(`RoomAcoustics.Send`).
  울림 길이는 `decay`(폭 2048px 방 기준)에 방 폭을 비례해 곱한다. 대사·경보·메뉴·반복음·음악은 보내지 않는다. MonoGame 이 내주지 않는 소스 번호는 `DeviceSource` 가 읽는다.
- **표본율 바꾸기**: 원작 효과음 상당수가 22kHz 라 장치 기본 보간으로는 11kHz 위에 원본에 없는 고음이 생긴다. `DeviceSource` 가 재생할 때마다 `23rd order Sinc` 를 고른다(로그 `AUDIO resampler=…`, 없으면 장치 기본값).
- **'딱' 소리 누르기 `ClickSoftener`**(Core, 2026-12-22 사용자 "해골궁수가 활 쏠 때도 딱딱소리"): `soften_clicks` 를 켠 소리는 읽을 때 2kHz 위 고역이 앞뒤 25ms 보다 갑자기 튀는 1ms 칸만 주변 크기로 줄인다. 원본 파일과 소리 길이는 그대로다. 디아블로 II 활 당김(`bowpull1`·`2`)과 인페르노 반복음에만 켰다.
- 녹화는 `AudioTape`가 장치 대신 다시 섞고 `PeakLimiter`(5ms 앞을 보고 0.97 을 넘는 구간만 줄임)로 마무리한다. 로그 `RECORD audio … peak_db=` 는 리미터 전 피크다. 좌우(`StereoPan`)와 잔향(`ReverbTail`)은 장치 출력을 재어 맞춘 근삿값이다.
- **틀기 전 다듬기 `SoundShaping`**(Core, 2026-12-22 사용자 "인페르노 한틱 쏠 때도 딱딱소리 … 이런 게 많을 것 같은데"): `WavTrim`(실시간)과 `AudioTape`(녹화)가 같은 순서로 다듬는다. 원본 파일은 바꾸지 않는다.
  단발음은 `envelope.fade_end`(앞을 자른 뒤 초)로 원음보다 짧게 끝낼 때 뒤 절반을 부드럽게 줄인다. `SoundMixer`도 이 길이에 맞춰 재생 칸을 돌려준다. `envelope.target_peak`(0~1)는 클릭을 누른 뒤의 최대 진폭을 맞춘다. 두 값은 0이면 적용하지 않고 실시간·녹화의 캐시 키에 함께 넣는다.
  읽기는 `WavFile` 하나다. 덩어리를 차례로 찾아(`LIST`·`bext`·홀수 길이 채움 바이트 포함) 8·16·24비트 PCM 과 32비트 float 를 표본으로 바꾸고, MonoGame 에는 16비트로 넘긴다.
  파형 중간에서 시작하면 1ms, 크게 울리는 중에 잘려 끝나면 5~60ms 를 0 으로 잇는다. 모든 소리의 시작을 5ms 씩 줄이면 처음부터 세게 치는 139개 중 67개의 첫 타격이 3dB 넘게 약해지므로 필요한 소리만 짧게 다듬는다. 반복음은 끝과 시작의 크기가 12dB 넘게 다를 때만 0.1초를 겹쳐 잇는다(인페르노·독 끓는 소리).
  MonoGame 3.8.6 의 `SoundEffect(buffer, offset, …)` 는 OpenAL 에서 `offset` 을 무시한다. WAV 전체를 넘기면 머리글 44바이트가 소리로 나므로 표본만 담은 배열을 넘긴다. 이 때문에 효과음 295개 중 179개가 원본에 없던 '딱' 소리로 시작했다.
- `WavTrim`과 `AudioTape`는 직접음에 EQ를 적용하지 않는다. 거리와 차폐에 따라 23·47·79ms의 짧은 반사를 섞고 파일 길이를 유지한다. 메뉴와 대사, 주인공의 제자리 시전에는 적용하지 않는다.
- 보스 대사 중에는 주문(0.45)과 일반 몬스터 소리(0.50)를 낮춘다. 불타는 해골의 점화와 구울의 웅크림·도약(`Notice`)이 울리는 앞 0.3초에도 둘레를 조금 낮춘다. 보스 경보 중에는 일반 전투음을 줄인다. `SoundPipeline`이 선택한 배율을 재생 중인 단발음과 녹화에 함께 반영한다.
- **말하는 순간의 보스 소리 `SpeechDuck`**(Core, 2026-12-28 재리뷰): 재생 중인 대사 파일의 지금 크기(`LevelEnvelope`)를 틱마다 읽어, 말이 나는 순간에만 보스 분류를 0.5배(예고음 0.7배), 주문을 0.75배 더 낮춘다. 0.03초에 낮추고 0.2초쯤에 되돌린다. 목소리가 작은 대사는 `sounds.json`의 `hush`(이셀라의 전환 대사 0.28)만큼 보스·주문·적의 소리를 더 낮춘다. 이런 대사는 말로 치는 크기의 문턱도 `hush`만큼 낮추고 되돌리기도 그만큼 늦춰, 힘없이 잦아드는 끝마디까지 들리게 한다. 예고음과 주인공의 소리는 그대로다. 대사 구간 전체를 낮추지 않는 것은 대사가 싸움의 절반을 차지하기 때문이다. 이셀라의 조준 확정 때 대사를 0.63배로 줄이던 규칙은 대사를 가장 자주 묻던 자리라 없앴다. 마지막 길목이 닫히는 소리는 문지기 석상이 깨어나는 소리와 겹치므로 0.74배로 낸다(`SoundRouter.KnightShut`).
- 점화음은 적 핸들로 추적해 취소·사망·방 이동 시 중단한다. 투사체의 직접 충돌은 적중 이펙트, 벽 충돌은 `ProjectileLanded`, 저격 화살이 비껴가는 소리는 `LancePass`가 담당한다.
- **합 조절 `MixBalance`**(Core, 2026-12-22 사용자 "출력초과를 방지하면서 사운드는 풍부하게"): 겹친 소리의 합이 출력 한계를 넘지 않게 한다. 두 단계다.
  1. 앱 틱마다, 그리고 새 소리를 튼 프레임마다 재생 중인 효과음·반복음·음악의 지금 크기를 모아 합을 어림한다. 크기는 파일마다 미리 구한 틱별 최댓값(`LevelEnvelope`)과 앱 틱으로 센 재생 위치로 안다. 다른 파일끼리는 제곱합, 같은 파일이 겹치면 그대로 더한다.
     합이 `mix.ceiling`(0.7) 이하면 아무것도 바꾸지 않는다. 넘으면 넘은 만큼만 분류의 `yield`(0~1)에 비례해 dB 로 나눠 줄인다(`max_cut` 9dB 까지). `alert` 소리와 보스 대사는 0 이라 줄지 않는다. 줄이기는 바로, 되돌리기는 0.3초에 걸쳐 한다.
  2. 어림이 빗나간 피크는 최종 출력에서 막는다. OpenAL Soft 는 Float32 로 내보낼 때 리미터를 기본으로 끄므로 `OutputLimiter` 가 시작할 때 `ALC_SOFT_output_limiter` 로 켠다(로그 `AUDIO limiter=on`, 못 켜면 경고 `limiter=off`). 효과음과 음악이 모두 합쳐진 신호에 걸린다.
  소리 고르기(`SoundMixer`)에는 관여하지 않으므로 `AUDIO` 수는 무음 실행과 같다. `ceiling` 은 같은 녹음을 다시 섞어 정했다. 최대 음량의 난전 네 장면에서 리미터 전 피크가 −0.36~+1.43 dBFS → −1.74~−0.99 dBFS 가 되고, 줄이는 시간은 4~15% 였다. 0.6 이면 줄이는 시간이 최대 47% 로 늘어 소리가 얇아진다.
  실제 출력을 재려면 `ALSOFT_DRIVERS=wave` 와 `ALSOFT_CONF`(`[general] sample-type=float32`, `[wave] file=…`)를 두고 `--sound --sound-device default` 로 돌린다. 스피커로 나지 않고 WAV 로 남는다(장치를 다시 맞춰 머리가 두 번 쓰이므로 마지막 `data` 부터 읽는다).
- 반복 소리는 켤 때 0.05초에 걸쳐 커지고 끌 때 `mix.loop_fade`(0.12초)에 걸쳐 잦아든다. 도중에 끊는 점화음과 보스 대사도 같은 시간에 걸쳐 잦아든다. 일시정지 중이면 바로 끊는다.
- `MusicPlayer`: 곡은 최대 두 곡만 메모리에(바뀌는 동안 옛 곡·새 곡, 일반 전투곡 약 20MB), `SoundEffectInstance.IsLooped`. 보스 대사가 재생되는 동안과 종료 후 2초 동안 음악을 50%로 낮춘다(`voice_duck`).
- `SoundPipeline`은 `own/sound/boss_voices.json`에 있는 녹음 길이와 `sounds.json`의 `captions[].at`(초)에 맞춰 한국어 자막을 바꾼다. 일시정지 중에는 대사와 자막이 함께 멈춘다. 마지막 대사는 결과 화면에서 이어지며 방 이동이나 결과 화면 종료 시 정지한다.
  중간 보스는 등장 신호에 따라 모르덴 또는 이셀라 전용곡을 튼다. 정예 방이 정리 단계에 들어가면 일반 전투곡으로 복귀한다.
  `PlayScene` 은 아르켄의 `BossArrived`·`BossPhase` 신호를 `SoundRouter.BossMusicKey` 로 전용곡에 연결한다. 낮은 체력으로 2페이즈부터 시작하면(아르켄은 `ArkenKingParams.Wake` 아래) 곧바로 두 번째 구간을 튼다.
  장면이 바뀌면 **파일 읽기는 작업 스레드**에서(`File.ReadAllBytes` → `byte[]`) 시작하고 옛 곡을 `music_fade`(0.5s)에 걸쳐 줄인다. 새 곡은 처음부터 제 음량으로 켜고, `fade_in`(초)을 준 곡만 그만큼에 걸쳐 키운다(납골당 곡은 반복점이 파형 중간이라 바로 켜면 톡 튄다). 읽기가 끝난 뒤 첫 프레임에 주 스레드가 `SoundEffect` 를 만들어 튼다
  (`SoundEffect.FromStream` — OpenAL 버퍼 올리기는 주 스레드). 플레이 씬의 곡은 `PreloadStage` 가 미리 읽는다. 페이드가 끝나는 프레임에 15MB 읽기·버퍼 올리기가 겹쳐 멈추지 않게 한다.
  `slow_frames`(10.3) 로그로 장면 바뀜 프레임을 확인한다.
  일시정지 오버레이가 열리면 효과음 인스턴스를 `Pause()`, 음악을 `pause_music`(50%)로 — 닫히면 되돌린다(기획 12.3). 페이드·덕킹은 앱 틱으로 센다.
- **장치**: MonoGame DesktopGL 3.8 은 `Game` 을 만들 때 OpenAL 로 **기본 오디오 장치를 연다**(게임 코드로 막을 수 없다 — `MonoGame.Framework.dll` 3.8.6 에서 `Failed to init OpenALSoundController` 문자열 확인).
  그래서 개발 옵션 실행은 `new GameApp()` 전에 환경 변수 **`ALSOFT_DRIVERS=null`** 을 둔다(MonoGame 이 싣는 OpenAL Soft 의 출력 없는 드라이버 — `openal.dll` 에 `ALSOFT_DRIVERS`·`No Output` 문자열 확인, SDL 힌트와 같은 방식).
  장치는 "No Output" 으로 열리고 스피커로는 아무 소리도 나지 않는다. `--sound-device default`(9절)를 줄 때만 이 변수를 두지 않는다(사용자 동의를 받고).
  보통 실행(개발 옵션 없음)은 기본 장치. 장치 초기화가 예외로 끝나면 `GameApp` 생성을 감싼 `Program` 이 로그를 쓰고 `ALSOFT_DRIVERS=null` 로 한 번 다시 만든다. 그것도 실패하면 종료 코드 1(R21, WP7 이 첫 실행에서 확인).
- **무음**: `AppOptions.Muted`(9절 `--mute`, 개발 옵션 실행의 기본값)이면 재생하지 않고 효과음 파일도 읽지 않는다. 길이 색인(`d1/sound/index.json`)은 읽고 `SoundMixer` 를 그대로 돌려 수를 센다(재생만 안 함).
  무음이어도 MonoGame 이 장치를 여는 것은 막을 수 없다 — 개발 옵션 실행은 위 null 드라이버라 상관없다. 오디오 장치를 못 열면(`NoAudioHardwareException` 등) 로그 경고 후 무음으로 계속한다.
- **소리 켬 확인 경로**: 개발 옵션 실행의 `--sound` 는 null 장치로 **WAV 읽기·`SoundEffect` 만들기·재생·제한을 끝까지** 돈다 → 스피커 없이도 실제 재생 경로가 확인된다(10.2).
- 로그: 시작 때 `AUDIO device="<장치 이름>"`(null 드라이버면 `No Output`), 종료 때 `AUDIO muted=… requested=… played=… dropped_cap=… dropped_interval=… dropped_offscreen=…`.
- **결정성**: 소리는 시뮬레이션을 읽기만 한다. 같은 씨앗이면 소리를 켜든 끄든 상태 해시가 같다 — Core 쪽은 `Presentation.Enabled` 켬/끔 시험(10.1 `Sim`),
  게임 `AudioSystem` 이 `World` 를 받는 경로는 `--mute` 실행과 null 장치 `--sound` 실행의 `--log-hash` CSV 비교(10.2 "재현"). `Core/Sim` 소스가 `Core.Audio` 를 참조하지 않는지 시험이 본다(10.1 `Audio`).

```csharp
public interface IAudioServices            // 게임 App/Contracts (계약 WP1b, 구현 WP8 Audio/AudioServices.cs 가 만든다)
{
    bool Muted { get; }
    void PreloadStage(StageDef stage);                     // PlayScene 시작
    void Consume(PresentationBuffer buffer, World world);  // PlayScene 프레임 끝: FxSystem.Consume 다음, buffer.Clear 전
    void PlayUi(string key);                               // "menu_move", "menu_select", "level_up", "chest_open"
    void PlayMusic(string key);                            // "title" 또는 스테이지 ID
    void SetPaused(bool paused);
    void SetVolumes(float master, float sfx, float music, float voice);  // 설정 화면·시작 때
    void SetTorches(IReadOnlyList<Vector2> spots);          // PlayScene: 화면에 켜진 횃불의 바닥 자리
    void Update(AppTick now);                              // 앱 틱마다: 페이드·덕킹
}
```

### 7.10 안개 그리기 `FogRenderer` (v0.5, WP5, 기획 10.7)

시야(4.11)를 읽어 땅을 **보이는 곳 / 가 본 곳(기억) / 안 가 본 곳(검정)** 셋으로 그리고, 시야 밖 대상을 숨긴다. 셰이더 없이(2.2) SpriteBatch 혼합 상태와 반해상도 렌더 타깃만 쓴다.
`--reveal`(`AppOptions.Reveal`, 9절)이거나 `World.Visibility.Enabled` 가 거짓이면 이 절 전체를 건너뛴다(땅은 7.7 빛 지도만, 모든 대상 알파 1, 미니맵 전체).

**값은 알파 채널에 담는다**(v0.5.1, 7.7 "혼합 상태 규칙"): SpriteBatch 기본 효과의 결과는 텍스처 색 × 틴트이고 최댓값 혼합은 혼합 계수를 무시하므로,
v0.5 처럼 "벽·대상 모양을 값 g 의 회색으로 최댓값 혼합" 하면 들어가는 값이 g 가 아니라 **벽·적 그림의 색 × g** 다. 그러면 보이는 뒷벽 윗부분이 검정 대신 색² 밝기로 어둡게 남고(R28 이 막으려던 결과),
시야 밖에서 늘 그리는 보스·닿은 적도 색² 로 어두워진다. 그래서 `FogRT`·`MemRT` 의 값은 알파에 두고, 색은 합치기에서만 쓴다.

**혼합 상태 `FogBlend`**(정적 객체로 한 번 만든다. "A 만" = `ColorWriteChannels = Alpha`, "RGB 만" = `Red | Green | Blue`)

| 이름 | 설정 | 결과 |
|---|---|---|
| `WriteA` | A 만, Alpha Add, One / Zero | dst.a = src.a |
| `MaxA` | A 만, `AlphaBlendFunction = Max` | dst.a = max(dst.a, 그림 알파 × 틴트 알파) |
| `MulA` | A 만, Alpha Add, `AlphaSourceBlend = Zero`, `AlphaDestinationBlend = SourceAlpha` | dst.a ×= src.a |
| `MulInvA` | A 만, Alpha Add, Zero / `InverseSourceAlpha` | dst.a ×= 1 − src.a |
| `MulRgbBySrcA` | RGB 만, Color Add, `ColorSourceBlend = Zero`, `ColorDestinationBlend = SourceAlpha` | dst.rgb ×= src.a |
| `AddRgbBySrcA` | RGB 만, Color Add, SourceAlpha / One | dst.rgb += src.rgb × src.a |
| `LerpRgbBySrcA` | RGB 만, Color Add, SourceAlpha / InverseSourceAlpha | dst.rgb = src.rgb·src.a + dst.rgb·(1 − src.a) (7.7 ④) |
| `MaxRgb` | RGB 만, `ColorBlendFunction = Max` | dst.rgb = max(dst.rgb, src.rgb) (7.7 ④) |
| `CopyRgb` | RGB 만, Color Add, One / Zero | dst.rgb = src.rgb (7.7 ④) |

**칸 값 텍스처** (CPU, 프레임마다)

- `SightTex`(확장 격자 크기, 스테이지 1 80×80): 칸마다 색 흰색, **알파** = `FogMath.CellLevel`(4.11 — 보임 0/1 을 칸이 바뀐 뒤 F = 9틱에 걸쳐 잇는 값, 스테이지 틱 시계 3.4).
  `ExploredTex`(N×N): 알파 = 가 본 칸 1. 둘 다 배열을 다시 쓰지 않고 채워 `SetData`(합쳐 30KB 안팎). `ExploredTex` 는 `ExploredVersion` 이 바뀐 프레임에만.
- **땅 위 투영**: 두 텍스처를 `SpriteBatch.Begin(transformMatrix: 칸 좌표 → LightRT 화면 좌표, blend: WriteA)` 로 한 장씩 그린다. 등각 변환(4.1 `IsoMath`)이 아핀이라 행렬 하나로 텍셀 = 칸 마름모가 되고(텍셀 중심 = 칸 중심),
  `LinearClamp` 이중선형이 칸 중심 사이 알파를 이어 벽 그림자 경계가 칸 반 폭쯤(기획 10.7 "약 32px") 부드러워진다. 칸 모양 계단이 드러나지 않는다.

**보이는 정도 `FogRT`**(480×270, `LightRT` 와 같은 크기, `SurfaceFormat.Color`) — 값 V ∈ [0, 1] = 알파

1. (0,0,0,0) 으로 지우고 `SightTex` 를 투영한다(`WriteA`).
2. **경계 흐림**: 보간된 주인공 발(그리기 위치 — `FogMath` 그리기용 오버로드와 같은 값, 4.11)에 둥근 띠 텍스처(코드로 생성 — 알파가 반경 `R − edge` 안 1, `R` 에서 0, R 밖 0. R = `Visibility.Radius`)를
   `MulA` 로 그린다. 띠 사각형은 반경 R + 64(시야 계산 범위)까지 덮는다 — 그보다 먼 칸은 `SightTex` 가 이미 0 이다. → 거리 R − 40 … R 에서 땅이 보이는 밝기에서 기억 밝기로 바뀐다(기획 10.7).
3. **벽 기둥은 자기 칸 값**: 화면 안 막힌 칸(0b·4·5층 벽 항목, 7.4)의 기둥 그림을 틴트 (255,255,255, `그 칸 CellLevel × 칸 중심의 경계 흐림 값`) 로 `MaxA` 덧그린다.
   벽 그림은 칸 위로 144px 솟아 화면에서 뒤 칸(맵 밖·벽 너머 안 보이는 칸) 자리에 걸치므로, 땅 투영만 쓰면 보이는 뒷벽의 윗부분이 검게 잘린다. 원작도 벽 조각은 그 칸의 빛을 받았다.
   (2026-11-13) 이 찍기(대상 모양·`MemRT` 가 본 벽 포함)는 `LightRenderer.StampToLight` — 월드 0.25px 밀어 찍는다. 빛 RT 픽셀 중심이 월드 정수 좌표(그림 텍셀 경계)라 그대로면
   벽 반쪽 기둥 이음매에서 투명한 쪽 텍셀을 집어 32px 마다 어두운 세로 줄이 생기고, 카메라가 1px 움직일 때마다 깜빡였다.
   (2026-11-13) 기둥 하나에 값 하나면 이웃 기둥과 값이 다를 때 64px 칸 단위 밝기 계단이 보인다 → 보이는 벽 값을 먼저 다 구한 뒤, 기둥을 월드 2px 세로 조각으로 나눠
   화면 x ±32(이웃 벽 기둥 가운데 — 칸 (tx±1, ty)·(tx, ty∓1) 중 보이는 벽, 둘이면 평균)의 값까지 선형으로 잇는다(`ArenaRenderer.DrawItemShaded`). 가 본 벽(`MemRT`)은 0/1 이라 그대로.
   두 줄 벽(앞 턱·모서리·스테이지 2 협로)의 바깥 줄은 4.11 의 "두 줄 벽은 함께 보인다" 로 안쪽 줄과 같은 값을 받는다 — 벽 하나가 밝은 반·검은 반으로 갈리지 않는다.
4. **그리는 대상의 모양**(필요한 것만, v0.5.1): 그리는 유닛(안개 알파 > 0)·장판·예고 채움 중 ① 그림 사각형이 시야 원 `R − edge` 밖에 걸치거나 ② 사각형 네 귀퉁이·발의 칸 중 `CellLevel < 1` 인 칸이 있는 것,
   그리고 ③ 늘 그리는 중간 보스·보스·닿은 적·점화 중 자폭 적을, 틴트 (255,255,255, 안개 알파 × 그림 알파 — 장판·예고는 1) 로 `MaxA`.
   그 밖의 대상은 그 자리 `FogRT` 가 이미 1 이라 빼도 같다(--stress 300 에서 유닛을 한 번 더 300개 넘게 내지 않게). → 머리가 뒤 칸 화면 자리에 걸친 적, 시야 밖에 선 보스, 안개 속 적 장판도 빛 지도를 그대로 받는다(밝기 하한이 꺼진 맵에서도).

**기억 정도 `MemRT`**(480×270) — 값 (1 − V)·E = 알파

1. **(255,255,255,0)** 으로 지우고(색 흰색) `ExploredTex` 를 투영(`WriteA`) → 2. 가 본 벽 칸의 기둥 그림을 틴트 알파 1 로 `MaxA`(3번과 같은 이유) →
3. `FogRT` 를 `MulInvA` 로 그려 알파에 (1 − V) 를 곱한다.

**`LightRT` 에 합치기** (7.7 순서 ③ — 빛 가산 뒤, 유닛 최소 밝기 앞)

- `FogRT` 를 흰 틴트로 `MulRgbBySrcA` → `LightRT` = L × V. 이어서 `MemRT` 를 틴트 (M, 1) 로 `AddRgbBySrcA` → `LightRT` += M × (1 − V)·E(`MemRT` 색이 흰색이라 src.rgb = M).
  M = `주변광 × (1 − 어둠) × rules.sight.memory_ratio`(스테이지 1 약 0.2, 스테이지 2 약 0.14, 기획 10.7).
- 결과 = **V·L + (1 − V)·E·M** (L = 빛 지도). 보이는 곳은 지금까지와 같고, 가 본 곳은 빛 없는 바닥보다 한 단 어두운 고정 밝기, 안 가 본 곳은 0(검정)이다.
  L 은 V 로 잘리므로 폭발·장판의 빛이 벽 너머·시야 밖 땅을 밝히지 않는다. 어둠이 `light_change` 로 바뀌면 M 도 같은 프레임에 따른다. 맵 밖은 바닥을 그리지 않아 원래 검정이다.
  벽·적 그림의 색은 이 값에 들어가지 않는다 — 색은 `WorldRT` 에 곱할 때 한 번만 곱해진다.
- 기억 칸에서는 적·시체·획득물을 그리지 않으므로(아래) 지형만 남는다.
- **남는 한계**: 최댓값은 "자기 칸 값 > 땅 값" 인 경우만 고친다. 다른 시야 막힘 벽 뒤에 숨은 벽이 **보이는 벽·땅의 화면 자리 앞으로** 솟는 배치(앞쪽 벽 두 개가 겹친 협로 등 — 두 줄 벽 규칙이 덮지 않는 것)는
  그 숨은 벽 그림이 밝게 남을 수 있다. MVP 스테이지 1 에는 없다(시야를 막는 것이 둘레 벽뿐). 스테이지 2 캡처에서 보이면 벽 항목만 그리는 순서대로 "지우기(`MulInvA`, 알파 1) + 더하기(Alpha One/One, 자기 값)" 두 번 그리기로
  자기 칸 값으로 덮어쓴다(벽 항목만 묶음이 끊김, R28).

**대상 숨기기 — 안개 알파** (`FogMath`, 4.11)

| 대상 | 안개 알파 |
|---|---|
| 일반·정예·우두머리 적(그림·그림자·발광·번쩍임·발밑 원·이름·등장 연출) | `EnemyAlpha` = `PosAlpha(발)` = 칸 값 × `clamp((R − d) / edge, 0, 1)`(d = 보간된 주인공과 그리는 발 위치의 거리) |
| 중간 보스·보스, 주인공 몸에 닿은 적(거리 ≤ 두 반경 + `TouchReach` — 최소 `touch_margin` 16, 4.11), 점화 중 자폭 적(`Visual.ForceShown`, v0.5.1) | 1(늘 그림, 밝기 하한도 늘 — 기획 10.7) |
| 시체(`CorpseLayer`), 획득물(보석·금화·물약·룬·상자 그림, 보석 빛) | `PosAlpha(자리)` |
| 피해 숫자 | 대상이 주인공이면 1, 적이면 그 적의 `EnemyAlpha`(대상이 없어졌으면 생긴 자리의 `PosAlpha`) |
| 주인공과 그 무기의 투사체·이펙트·장판, 적 투사체, 위험 예고(1층 채움·7층 테두리), 적 장판, 정예 상자 빛 기둥·레벨업 빛 기둥, 표시 이펙트(`FxSystem`) | 1(늘 그림 — 위험은 안개에 가리지 않는다, 기획 10.7·12.6). 장판·예고는 `FogRT` 4단계로 빛도 받는다 |

- 알파 0 이면 그 대상의 그리기 항목을 아예 모으지 않는다(4층 정렬 배열·7층 발광 목록·최소 밝기 목록에서 빠짐 — 그리기 호출도 준다).
- 표시 이펙트를 늘 그리는 이유: 적 쪽 이펙트는 위험(폭발·강타)이고 주인공 쪽은 기획 10.7 이 늘 그리라고 했다. 예외는 적 등장 연출(어두운 원·솟음)과 죽는 그림·시체 — 위 표대로 숨긴다.
- 0.15s 바뀜은 칸 값(`CellLevel`)에만 있다. 벽 모서리를 돌 때 땅과 그 칸의 적이 같이 서서히 나타난다. 바뀌는 중에 다시 바뀌면 지금 값에서 되돌아간다(4.11 "바뀜 값 잇기").
  규칙(사격·돌진)은 바뀐 틱의 값을 바로 쓴다(4.11).

**비용과 확인**

- 반해상도 렌더 타깃 두 장(각 0.5MB — `MemRT` 는 7.7 ④ 의 보조 RT 로 다시 씀), 그리기 호출 + 14 안팎(투영 3·띠 1·`MulInvA` 1·합치기 2·최소 밝기 4·나머지 상태 전환) + **벽·대상 모양 묶음**
  (텍스처마다 끊김 — 대상은 4단계 조건으로 줄인 목록, 벽은 화면 안 벽 항목). 4.9 렌더 예산 안에서 잰다(WP5, 10.3 — 단계별 시간 열 `fog_ms`).
- 확인: `--debug-nav sight`(칸 보임·가 본 칸·시야 막힘 칸, 9절), 10.2 "안개 고정 장면"(`--preview fog` — 자리 고정 캡처 + 빛 지도 PNG 의 값 대조)·"안개 흐름" 행. `--reveal` 캡처와 나란히 놓아 숨김·기억 밝기를 본다.
- 하지 않는 것(MVP): 원작 자동 지도(AMP) 선 그리기, 기억에 적의 마지막 자리 남기기, 화면 가장자리 화살표(기획 10.7), 셰이더 안개.

### 7.11 방 구조 그리기 (v0.7, WP5, 기획 10.8·11.4)

- **문 봉인**: `World.Room.Phase < Doors` 이거나 `Exits` 에 없는 문(들어온 문 포함)은 문 틈 칸(`World.Gates[id].Cells`)에 붉은 봉인(코드 그림, 스테이지 틱으로 느리게 일렁임 — 3.4 표시 시간)을 4층 앞 벽 단계와 같은 자리에 그린다: 칸마다 은은한 붉은 바닥 빛(방사형, 알파 0.3), 방 안쪽 줄(문턱)에 낮은 창살(18px, 칸마다 둘 + 위 가로대), 가운데 작은 바닥 룬 — 모두 문 틈 칸 안(`GateSeals.Shape`). v0.9 플레이 관찰: 칸마다 꽉 찬 마름모 + 벽 높이 사각형을 쌓던 처음 그림은 문 자리마다 계단 모양 붉은 덩어리로 보여 바꿨다.
  열린 출구의 막이 걷히면(0.3s 앱 틱) `PortalLabel`이 보상 메달과 이름, 설명을 표시한다. 정예 방에는 `정예`, 보스 방에는 보스 이름, 계단에는 `지하묘지로`처럼 목적지(`NextActName`)를 쓴다.
  v0.8: 정예·보스 방으로 가는 문에도 덤 보상 아이콘이 있다(이름 `정예 상자 + 마법서` 꼴 — 기획 v0.8.1 11.4), `NextFloor` 가 0 이 아니면 아이콘 아래 `▼ 2층`(계단 문 포함). 성소는 성소 이름.
  막은 그림뿐이다 — 충돌·시야를 바꾸지 않는다(기획 2.5 "봉인 표시만"). 원작 그림으로 바꿀지는 기획 열린 질문 32.
  (v0.9.3) wp5 에서 원작 창살로 바꿈(기획 v0.9.4 10.8 "봉인 표시" — L1 창살 `grate_h` 36·`grate_v` 35 를 벽 높이로 문 틈에, 열리는 출구 문은 창살이 0.6초 동안 바닥 아래로 내려감. 열린 질문 32 의 봉인 부분은 닫힘). 위 코드 그림 문장은 wp5 전의 기록이다.
  **(2026-11-13 나무 문)** 타일셋 `doors`(`TilesetDef.Doors` — 변 방향 `v`·`h` → 문 틈 메가 안 하위 칸마다 닫힌·열린 하위 타일 번호, 열린 문 칸의 아치 덧그림 L1S 프레임)를 가져오기가 방마다 맵 그림 기둥 아틀라스에 덤으로 굽고 `arena.json` `doors`(`ArenaDoorCell` — 프레임 번호)에 적는다. 열린 문 하위 칸(392~395)은 어떤 메가타일에도 없어서다. 문 정의는 `LayoutHash` 에 들어간다(바뀌면 그림이 낡음).
  `Rendering/GateDoorArt` 가 지금 방 맵 그림에서 읽어(방마다 `Attach`) `CollectGrates` 가 창살 대신 4층 정렬 목록에 넣는다: 출구로 열림(`GateGrates.Sink` > 0) 또는 적이 드나드는 동안(`EnemyPassing`) 열린 그림 + 아치 덧그림, 아니면 닫힌 그림. 흐리게 하지 않는다. 문 그림이 없으면(예전 그림) 창살 → 코드 그림 순으로 돌아간다. `--preview tiles` 는 2.5초 주기로 문 닫힘·열림을 보인다.
  **(2026-11-15 한 짝 문)** 사용자 지적 "문 한 짝씩만": `doors` 키를 변(`nw`·`ne`·`se`·`sw`)으로, 자리를 문 틈 첫 메가(변 위 번호가 작은 쪽) 원점 기준 하위 칸으로 바꿨다(`ArenaArt` 형식 3). 벽 줄 하위 4칸에 원작 문 한 짝 — 뒤 벽 = 문틀·문짝·벽·벽(열면 옆 벽 두 칸이 비어 통로), 앞 흙 턱 = 위 끝 마감 벽·문틀·문짝·끝 기둥. 원작처럼 열 때 문짝 칸만 바꾼다(392·394 문틀을 쓰면 갈라져 보였다), 가로 열린 문짝의 아치 덧그림은 원작 오른쪽 문의 8. 하위 번호 0 = 그 상태에서 안 그림, `open_keep_top` = 열린 문짝 위 빈 줄을 닫힌 그림으로(세로 문만).
  **(2026-11-15 포탈 문)** 기획 10.8 "둘레 문 → 포탈": 실제 타일셋 `l1` 에서 `gates`·`doors`·`aliases` 를 뺐다. 타일셋에 그 테두리·변의 문 조각이 없으면 **포탈 문**(`GateZones.IsPortal`) — `ArenaLayout` 3단계가 벽을 뚫지 않고(`at` 범위만 검사), `GateZones.Compute` 의 나가는 자리 = 그 문 입구 진입점에서 가로·세로 1칸 안의 걸을 수 있는 하위 칸, `HeroGateBlock` 은 건너뛴다. 적 입장(`DirectorSpawns.AtEntry`)은 진입점에서 생겨 방 안쪽(진입 방향 28px + 줄)으로 걷고, `rules.rooms.portals.enemy`(`fx_portal_red` — rportal1 열림 → rportal2)를 입구마다 `enemy_cooldown` 초에 한 번 표시 이벤트로 낸다(`World.EnemyPortalTicks`). 출구는 `WorldRenderer.ExitPortals` 가 출구 단계부터 `portals.exit`(`fx_portal_blue` — portal1 → portal2 반복, 빛)를 진입점에 그린다(나이 = 출구 단계에 든 뒤). 문 조각이 있는 타일셋(시험의 합성 타일셋)은 예전 문 틈·창살·문 그림 그대로.
  문 칸은 원작 자리 그대로(앞 두 변은 안쪽 줄 — 앞 턱 선과 맞음, 바깥 줄로 옮기면 턱 밖으로 떠 보였다). 주인공이 문 뒤 바깥 줄로 들어가 문을 통과해 보이던 것은 **닫힌 문 틈을 주인공에게 막아** 없앤다(`CollisionSystem.HeroGateBlock` — 봉인된 문(`GateSeals.IsSealed`)의 문 틈 두 줄 안쪽 선에서 그 변의 타일 축만 되돌림, 몸 반경만큼 앞. 열린 출구 문은 지나가고, 적·충돌 격자는 그대로). 열린 그림은 굽을 때 세로 줄마다 열린 그림 첫 불투명 픽셀 위쪽을 닫힌 그림으로 채운다(원작 열린 문짝 칸에 문 위 벽이 없어 맵 밖 검정이 세로 틈으로 비쳤다).
- **보상 물체**: `kind: reward` 획득물이라 보통 획득물 그리기(시체·보석과 같은 층, 안개 알파 — 7.10)를 그대로 탄다. 정리 끝에 보상 자리(v0.8 — 주인공 앞, 3.6 "보상 자리". v0.7 은 `center`)에 놓이고 가 본 곳이 아니어도 미니맵에 금색 점(8.2).
- **방 이동 어두워짐**: `PlayScene` 이 `rules.rooms.transition`(0.5s — v0.8: 고른 출구의 `NextFloor` 가 0 이 아니면 `transition_floor` 1.0s) 동안 앱 틱으로 검정 덮개를 0 → 1 → 0(가운데에서 `RunSession.Advance`, 새 `World` 의 첫 프레임은 덮개 1). 시뮬레이션은 돌지 않는다. 캡처 시각은 앱 틱이라 그대로 재현된다.
- 카메라는 새 `World` 의 주인공(들어온 문 진입점)에서 바로 시작한다(보간 없음 — `PrevPos = Pos`). 작은 방(2048×1152)도 화면(960×540)보다 커서 카메라 규칙(7.2)은 그대로다.
- **월드 바뀜**(v0.7.1, 계약 WP1e-형 — 게임 `App/Contracts/IWorldBound.cs`): Core 는 새 `World` 라 저절로 새로 시작하지만 게임 쪽 서비스는 월드를 넘어 산다. 그대로 두면 ① `FxSystem` 의 시체·피해 숫자·이펙트가 옛 방의 "생긴 틱" 을 들고 있어 새 `World.Tick`(0)에서 나이가 음수가 되어 안 사라지고
  ② `EntityId` 가 새 저장소에서 다시 쓰여 개체 ID 를 키로 쓰는 소리 반복·쿨다운·Fx 붙임이 다른 개체에 붙고 ③ 안개의 칸 바뀜 값·맵 크기 텍스처, 미니맵 픽셀·가 본 곳 배열, 맵 그림 묶음이 옛 맵을 가리킨다. 묶음마다 따로 고치면 빠뜨리기 쉬우므로 한 곳에 둔다.

```csharp
public interface IWorldBound { void Attach(World world); }   // 새 World 를 받음 = 그 월드에 묶인 상태를 모두 버리고 다시 만듦
```

  `PlayScene` 이 `RunSession.Advance()` 직전에 옛 월드의 `Presentation` 을 `FxSystem.Consume` → `Audio.Consume` 으로 소비하고 `Clear` 한 뒤, 직후에 **이 순서로** `Attach(newWorld)` 를 부른다:
  `WorldRenderer`(맵 그림 묶음·`FogRenderer` 텍스처·칸 바뀜 값 — WP5) → `FxSystem`(남은 항목 버림 — WP6) → `Hud`·미니맵(가 본 곳 배열·문 점 — WP6) → `IAudioServices`(개체 키 반복 소리 멈춤·쿨다운 비움, 곡은 액트가 같으면 이어 틂 — WP8).
  판을 처음 열 때도 같은 함수로 붙인다(첫 월드도 같은 길). 시험: WP6 의 `PlayScene` 통합 완료 기준에 "방 이동 뒤 첫 프레임에 옛 방 Fx 0·개체 키 소리 0" (10.2 "방 흐름").

### 7.12 바깥 방 그리기 (2026-12-26, `docs/story.md` 4·5절의 숲길과 섬)

- 방 메시 옆에 `sky.json` 이 있으면 바깥 방이다(`RoomMesh.Sky` = `RoomSky`). 시야 안개와 실내의 움직임(`AmbientLife` 의 낙수·사슬·쥐)은 그리지 않고, `webs` 가 있으면 거미줄만 건다. 달빛은 `Moonlight` 가 빛 지도에 더하고, 제사장의 `valley` 원경은 `HdrScene.ToValleyDisplay`가 메시 없는 자리에 그린다. 숲은 시차를 두고 움직이며 물안개와 달빛 반사는 시간에 따라 변한다. `candle`(촛불 불꽃 크기)과 `shafts`(불빛이 공기에 번지는 정도)는 방마다 주는 배율이고 없으면 1이다.
- **젖은 돌바닥과 바람**(2026-12-28, 제사장)
  - `sky.json` 의 `wet`(0~1, 없으면 0 = 마른 바닥)이 돌바닥 틈과 얕은 자리에 빗물을 고이게 한다. 제사장 돌바닥 재질(`RoomMesh.IsPaving`)과 숲 성문 앞의 `wild_pave`는 `RoomMesh.fx`의 `WildPaved`로 그려 시차로 깊이를 주고, 고인 만큼 거칠기를 낮춘다. 화면 반사는 납골당과 같은 `HdrScene.fx` 의 `WetMirror` 다.
  - `RoomMesh.PavingVertex`는 포석을 그래픽 카드에 올릴 때 정점 색에 걷는 면에서 팬 깊이(R), 모서리 기울기에 따른 마모(G), 바닥 여부(B)를 담는다. 담 윗면과 난간은 걷는 면에서 0.20칸 이상 떨어져 있으면 제외한다. 제사장은 `Settle`로 포석 무리마다 완만한 기울기와 패인 자리를 만들고, 바뀐 정점으로 그림자용 높이 지도를 만든다. 숲의 포석은 흙과 수면에 맞춘 원래 높이를 쓴다. `TightenJoints`는 같은 위치에 붙은 삼각형을 돌 한 장으로 묶어 가로와 세로만 조금 넓힌다. 숲 성문 앞은 질감에 그려진 줄눈도 좁게 읽어 틈이 겹쳐 보이지 않게 한다. 방 파일의 정점 형식과 걷는 높이는 그대로다.
  - `FloorWear.StoneGrain`은 미세 기울기(RG), 입자 밝기(B), 침식 깊이(A)를 한 장에 담는다. 바깥 방에서만 `FlakeSampler`로 읽는다. 돌 윗면과 마른 흙에는 입자가 드러나고 젖은 흙에서는 약해진다. 닳은 돌의 거칠기는 0.55~0.65를 기준으로 하고 깨진 단면은 반사광이 사라지는 0.85까지 높인다.
  - `RoomMesh.fx`의 `PavingLayers`는 깊이와 그늘, 표면의 요철을 기준으로 돌 틈에 흙과 재를 채우고 축축한 자리에 이끼를 얹는다. 외곽은 깨진 결을 살리고 중앙의 닳은 돌은 법선의 요철과 거칠기를 낮춘다. 흙은 옆 지면과 같은 좌표로 색과 법선을 읽는다. 흙이 덮인 만큼 물의 반사를 줄이고 닳은 모서리에는 빛이 맺히게 한다. 화로 둘레는 마르고 이끼가 적다(`Warmth`).
  - 제사장 조명은 등각 바닥에서 앞뒤로 길게 번지지 않도록 고정등의 감쇠 거리에 세로 배율을 적용한다(`PointLight.FloorAspect`). 주변광 가림을 켜면 `LightAdd.fx`가 각 단의 높이를 기준으로 소품과 발밑의 접촉 그림자를 그린다.
  - 플레이 화면에서만 화로의 불심과 불티를 밝히고, 화로까지의 거리와 방향에 따라 어깨와 망토에 빛을 얹는다(`RimLight.fx`). `HdrScene.fx`의 골짜기 안개는 앞쪽 계단과 절벽에 월드 좌표로 흐른다.
  - 담쟁이와 사이프러스는 바람에 잎이 떨리고(`Flutter`), 담쟁이 잎과 꽃잎이 날린다(`ForestLife`). 절벽 밖으로 나간 잎은 골짜기로 떨어져 사라진다. 날리는 잎은 걷는 격자가 있고 낙엽 재질(`wild_leaf`)이 없는 방에만 나온다.
  - 모두 그리기일 뿐이고 충돌과 시뮬레이션에는 영향이 없다.
- **고인 물** `StillWater`(`StillWater.fx`): 자리와 깊이, 물낯에 비치는 숲은 `sky.json` 의 `water` 와 물 그림이 준다(만드는 법과 그림의 세 채널은 `tools/Room3D/README.md`). 규칙에는 영향이 없다.
  - 순서는 빛 지도 곱하기 → 빛줄기와 스스로 빛나는 면 → 녹은 얼음 웅덩이 → 고인 물 → 바닥 안개·빛줄기 → 표시 색 변환이다. 빛을 곱한 뒤라 바닥이 그대로 비치고, 표시 색 변환 앞이라 반사도 선형 값으로 섞인다.
  - 바닥은 `HdrScene.Snapshot` 이 뜬 사본을 잔물결만큼 비틀어 읽는다. 표시 색 변환이 쓰는 대상을 빌리므로 렌더 타깃이 늘지 않는다. 사본은 바로 다음 그리기에서만 쓸 수 있다.
  - 반사는 두 겹이다. 움직이지 않는 숲은 미리 구운 그림을 거리만큼 흔들어 읽고, 유닛처럼 화면에 보이는 것은 바닥 y 버퍼를 위로 훑어(`REFLECT_STEPS`) 덮는다. 발치 y 가 F 이고 화면 y 가 S 인 점은 2F − S 에 비친다. 걸린 것의 발치로 정확한 높이를 되구해 그 자리의 색을 읽는다. 훑다가 걸린 자리의 색을 그대로 쓰면 칼처럼 가는 것이 걸음 폭만큼 톱니로 끊긴다. 시선이 겉면을 훨씬 지나쳤으면 공중에 뜬 가지를 비켜 간 것으로 본다.
  - 물속에서 움직이는 유닛(`Observe`)과 가지에서 떨어지는 물방울(`Drip`)이 웅덩이마다 여덟까지 고리를 남긴다. 빛도 웅덩이마다 가깝고 밝은 여덟을 고른다. 난수는 `StableHash` 라 같은 자리에는 늘 같은 낙엽이 뜬다.
  - 피 발자국처럼 물을 피해야 하는 표시는 `WorldRenderer.InWater` 로 묻는다.
  - 먼저 구운 숲 메시에는 물이 납작한 판(`wild_water`)으로 들어 있다. `RoomMesh.Load` 가 읽을 때 버리고, 판 밑이라 까맣게 구워진 땅의 주변광 가림을 `Uncover` 로 걷는다. 숲을 다시 구우면 이 판은 생기지 않는다.
  - 시험 `StillWaterSheetTests`(웅덩이 네모가 물 그림 안에서 겹치지 않는지, 걸을 수 있는 자리인지).

---

## 8. UI

### 8.1 씬과 오버레이

```csharp
public interface IScene
{
    bool PausesBelow { get; }    // 오버레이가 아래 씬의 FixedTick 을 막나
    bool DrawsBelow  { get; }    // 아래 씬을 그 뒤에 그리나
    void Enter(SceneStack stack); void Exit();
    void FixedTick(in AppTick t, InputFrame input);   // 60Hz, 위에서부터
    void Draw(RenderContext rc, float alpha);
    void AutoStep(IAutoplayDriver bot) { }             // --autoplay 가 메뉴를 넘길 때 (WP1 코드: 인터페이스, 구현은 WP6 AutoplayDriver)
}
public interface IAutoplayDriver { AppTick Now { get; } bool Ready(IScene scene); int PickCard(LevelUpOffer offer); }
```

| 씬 | 종류 | 들어가는 곳 → 나가는 곳 |
|---|---|---|
| `DataErrorScene` | 씬 | 시작 때 데이터 오류 또는 **자원 없음·낡음**(1.4 끝: 무엇이 없는지 + 가져오기 명령 한 줄) → 종료만 |
| `TitleScene` | 씬 | 시작 → 이어하기(가장 최근 슬롯 → Play) / 새 게임·불러오기(`SaveSlotsOverlay`) / 로어 / 설정 / 종료. 이어 할 슬롯이 없으면 `이어하기`가, 빈 슬롯뿐이면 `불러오기`도 나오지 않는다. 이어하기 위에 슬롯 번호와 이어질 곳을 한 줄로 보인다. v0.6: 꺼진 스테이지·직업이 있으면 메뉴 아래 한 줄(`ContentAvailability.Disabled(defs).Any` — v0.6.1: 음악만 대체되면 없음, 기획 12.5) |
| `SaveSlotsOverlay` | 오버레이 | (2026-12-28) 새 게임과 불러오기가 함께 쓰는 슬롯 세 칸. 새 게임에서 찬 칸을 고르거나 불러오기에서 지울 때는 `ConfirmDialog`로 한 번 묻는다(처음 고른 쪽은 취소) → `Journey.Begin`·`Resume` |
| `HeroSelectScene` (직업 단계, WP9) | 씬 | 카드 4장(서기 그림·이름·설명·특성, 꺼진 직업은 어둡게 + MPQ 이름) → Play. 고른 직업은 저장의 `last_hero` |
| ~~`StageSelectScene`~~ | — | **v0.7 에서 없앰**(기획 12.5 — 액트는 판 안에서 이어지고 해금이 없다). 헬파이어 액트의 갈래(기획 열린 질문 38)가 생기면 다시 본다 |
| `PlayScene` | 씬 | 월드 + HUD. v0.7: **`RunSession` 소유**(3.6) — 지금 방 `World` 를 돌리고 `StageStep.RoomExit` 면 0.5s 어두워짐 가운데 `Advance()`(앞뒤로 표시 이벤트 소비·`IWorldBound.Attach` — 7.11, v0.7.1), 액트가 바뀌면 미리 읽기·음악(7.9). 판 끝(`StageStep.Finished`) → `RunSession.Conclude()` 한 번(v0.7.1) → Result |
| `LevelUpOverlay` | 오버레이(멈춤) | `World.AwaitingChoice == LevelUp` 이면 Play 가 **같은 앱 틱 안에서** 올림(3.3). v0.7: `== Reward` 면 같은 오버레이를 `IProgression.RewardOffer()` 로 연다 — 제목 `마법서`·`피의 서약`(`OfferSource` — v0.8: 성소 창은 무기 고르기, 축복 띠 색은 E), 띠 색(무기 주황, 피의 서약 빨강), 건너뛰기 문구는 그 보상의 `skip`(체력 — v0.8), 빛 기둥 없음(기획 12.2). 어두운 바탕은 `GameFlow.Shade`(`ChoiceShade`)가 창 밖에서 들고 있어 창이 닫힌 뒤에도 `PlayScene`이 이어 그리며 걷는다. 고르기는 `ChooseReward`/`RerollReward`/`SkipReward` |
| `ChestOverlay` | 오버레이(멈춤) | 상자 열기 1.2s 연출 |
| `PauseOverlay` → `SettingsOverlay` | 오버레이(멈춤) | Esc/P. 계속하기 / 설정 / 타이틀로 나가기(`PlayScene.Leave` — 저장되어 있어 이어 할 수 있음) / 포기(납골당에서만, 패배 처리) |
| `TownOverlay` | 오버레이(멈춤) | 영구 강화. 제사장의 제단 앞에서 `F`(6.21 `road.altar`). 타이틀의 `마을` 메뉴는 없앴다 |
| `ResultScene` | 씬 | 승리 3s / 패배 2s 뒤 → 제사장에서 깨어나기(`Journey.WakeAtShrine`) / 바로 다시 내려가기(같은 액트·직업, 새 씨앗. 자동 조작이 고르는 줄) / 타이틀로 나가기. v0.7: 도달한 곳(`RunState.Depth` — `지하묘지 6 / 11`, 승리면 `도살자 처치`)·걸린 시간(`ElapsedTicks`)·방 줄(방마다 받은 보상 아이콘)·무기별 피해(기획 12.4) |
| `PreviewScene` | 씬(개발) | `--preview` |

- 씬 스택은 상태 패턴이다: 위 씬이 입력을 먼저 받고, `PausesBelow` 가 참이면 아래로 내려가지 않는다.
- `PlayScene` 은 시뮬레이션과 그림을 잇는 곳이다: 앱 틱마다 `StageStepper.AppTick(world, command)` 를 부르고(3.3), `World` 를 읽어 `WorldRenderer`·`Hud` 에 넘긴다.
  레벨업 선택은 `world.Progression`(`IProgression`)의 `Choose(index)` / `Reroll()` / `Skip()` 를 오버레이가 직접 부른다(시뮬레이션이 멈춘 사이라 결정성에 영향 없음).
  자동 조작이면 오버레이가 Core `AutoplayPolicy` 인스턴스(v0.6.1 — `AutoplayDriver` 가 판마다 하나 만듦, 9절)의 `PickCard` 답을 정해진 앱 틱 수 뒤에 고른다.
  프레임 끝에 `FxSystem.Consume` → `AppServices.Audio.Consume` → `world.Presentation.Clear()` 순서로 표시 이벤트를 소비한다(3.5·7.9). 마우스 이동은 `AppServices.Render.ScreenToWorld` 로.
- 소리(v0.3): 타이틀·결과는 `PlayMusic("title")`, `PlayScene` 은 `PreloadStage` 뒤 `PlayMusic(<스테이지 ID>)`(v0.7: 액트가 바뀔 때만 — 7.9), 일시정지 오버레이는 `SetPaused`, 레벨업·상자 오버레이와 메뉴는 `PlayUi`(7.9).
- 씬이 바뀔 때마다 로그에 `SCENE <이름> app_tick=…`, 결과 화면이 열릴 때 `RESULT …` 를 쓴다(9절).

### 8.2 HUD (기획 12.1)

- 보스 체력 막대를 그리는 동안에는 방 표시와 미니맵을 접고 맨 위에 보스 이름과 체력 막대를 배치한다. 이때 Tab으로 미니맵 설정이 바뀌지 않는다. 보스가 막대와 겹칠 때는 화면에 그린 몸의 경계와 막대 사이의 거리에 따라 금속 테와 채움을 옅게 한다. 미니맵·주문 칸·자막 바탕도 싸우는 몸과 겹치면 옅어진다. 자막의 자리(아래, 가려지면 위)는 문장이 뜰 때 한 번 고르고 사라질 때까지 지킨다. 방 이름과 메달 줄도 버티기·정리 단계에서 같은 규칙을 쓰되 글자는 덜 옅어진다(`CombatFade.Room`). 모두 `CombatFade`로 빨리 옅어졌다 늦게 돌아와 깜박이지 않는다. 정예 이름표의 높이는 `PlateMotion`이 적마다 이어 가고, 숲길 안내의 자리는 `RoadHintLayout`이 정한다. 셋은 그리는 것과 떼어 `UI/CombatLayout.cs`에 두어 화면 없이 시험한다.
- 제단이 있는 맵(`World.Road.Altar`, 제사장)에서는 `Hud.DrawCalm`이 장소 이름과 보유 파편(`Save.MetaShards`), 미니맵, 줄어든 기력을 그린다. 기력 막대는 `UiCanvas.Opacity`(그 뒤 그리는 모든 것에 곱하는 투명도, `Begin`마다 1)로 나타나고 사라진다.
- 레벨업·상자 창이 맨 위에 있으면 `PlayScene`은 자막을 그리지 않고, 창이 배경을 어둡게 한 뒤 `PlayScene.DrawSubtitle`로 직접 그린다.

- `Hud`는 `World`에서 경험치, 시간, 보스 체력(최종 위·중간 아래), 무기·패시브 칸(`Hero.WeaponSlotsOpen`·`PassiveSlotsOpen`), 미니맵, 체력 구슬, 허리띠, 지속 효과, 알림 문구를 읽어 그린다. 전투 중 오른쪽 위에는 처치 수(`RunStats.Kills`), 현재 금화(`Hero.Gold`), 이번 판에서 모은 파편(`RunStats.Shards`)을 표시한다.
- **방 줄·방 상태**(v0.7, 기획 12.1 — v0.6 의 판 시간 `07:42` 대신): `Hud` 는 `World` 와 함께 `RunState` 를 받는다. 위 가운데 `대성당 4 / 9`(액트 이름·`RoomPlan.Number` / 그 액트 마지막 방 번호 — v0.7.1, `slice` 판은 `6 / 8`) + `rooms` 원소마다 작은 칸 —
  `RoomPathArt`는 지난 방에 `RunState.Rooms[i].RewardId`의 보상과 체크를, 현재 방에 붉은 바탕과 황동 테를, 앞 방에 `RunState.Act.Rooms[i].Kind`에 따른 검·해골·왕관 해골을 표시한다. 그 아래 방 상태: `Survive` = 남은 시간(`SurviveTicks − ClockTicks`, 정예·보스 방은 없음),
  `Cleanup` = `남은 적 n`(살아 있는 적 수), `Doors` = `문을 고르라`. 방 문구 `대성당 — 3`(1.5s)은 `World.Banner` 에 감독이 방 시작 때 쓴다(WP4).
- **미니맵**(v0.7): 그 방 맵의 `minimap.png`. `Cleanup` 이면(v0.8 — 수와 상관없이 정리 시작부터. v0.7 은 `remaining_marker` 10 이하부터) **모든 남은 적**을 붉은 작은 점으로(가 본 곳·시야와 상관없이 — 기획 2.5), 보상 물체·옮겨진 정예 상자는 금색, 열린 출구 문은 보상 색 점(`World.Gates[id]` 가운데).
- **보스 막대 여러 줄**(v0.5.3, 기획 12.1 v0.6.2): `World.BossBars`(`List<BossBar(Id, Name, Final)>`, WP4 씀)는 **등장 순서**로 쌓고 죽거나 무너진 적의 줄을 뺀다. 계약 형은 그대로다.
  HUD 는 `Final` 인 줄을 맨 위 큰 막대(480×10, 2페이즈 선)로, 나머지를 목록 순서대로 그 아래 작은 막대(320×6)로 그린다. `Final` 이 없으면 목록 첫 줄(가장 먼저 나온 중간 보스)이 큰 막대다.
  최대 4줄(중간 보스 3 + 최종 보스 — 기획 12.1). 넘으면 `Final` 과 먼저 나온 중간 보스 3줄만 그리고 로그에 경고 한 번(MVP 데이터로는 생기지 않는다). 체력은 그 적에서 읽는다.
  v0.7: 정예 방·보스 방이 따로라 한 방에 막대는 보통 하나다(소환으로 생긴 중간 보스가 없으면). 여러 줄 규칙은 그대로 둔다(같은 방에 둘이 생기는 데이터를 막지 않으므로).
- 체력 구슬은 코드로: 원 마스크 텍스처(생성) + 붉은 채움 사각형을 비율만큼(원 안만 보이게 그리기 순서로) + 돌 테(코드로 만든 회색 고리 그라데이션).
  v0.2 의 "맵 질감으로 구운 테" 는 장애물 굽기와 함께 없앴다. 원작 UI 그림(`ctrlpan\*.cel`)으로 바꿀지는 기획 열린 질문 17.
- 미니맵: 가져오기 도구가 구운 맵의 `minimap.png`(외곽 상자 1/16, 마름모, 막힌 곳 어둡게 — 7.6)를 알파 0.75 로. 점은 1px 텍스처 늘이기, 좌표는 월드 ÷ 16. 창은 144×76을 넘지 않는다. 그보다 넓은 맵은 같은 축척으로 주인공 둘레만 보이고, 창 밖의 문·보스 같은 표식은 가장자리에 붙는다.
  - **가 본 곳만**(v0.5, 기획 12.1·10.7): 읽을 때 픽셀을 CPU 배열로 한 벌 둔다(160×88 안팎). `World.Visibility.ExploredVersion` 이 바뀐 프레임에 픽셀 (x, y) 마다
    월드 점 `(16x + 8, 16y + 8)` 의 칸(`IsoMath` 역변환)이 가 본 칸이면 원래 색, 아니면 투명(0)으로 표시용 배열을 채워 `SetData`(1.4만 픽셀, 1초에 몇 번).
    셰이더·렌더 타깃 가림을 쓰지 않는 이유: 그림이 작고 바뀌는 때가 드물어 CPU 가 가장 단순하고, 같은 가 본 칸이면 같은 픽셀이다. 칸 하나가 4×2px 라 경계 계단은 미니맵 크기에서 문제가 없다.
    `--reveal` 이면 원래 그림 그대로. 원작 자동 지도처럼 벽 선을 따로 그리지 않는다(기획 10.2).
  - **점 규칙**은 주인공이 그려진 방향(`WorldRenderer.HeroDrawFacing`)을 따라 회전하는 화살표, 상시 표시하는 보스·중간 보스 붉은 해골과 금색 상자, `FogMath.EnemyAlpha > 0`인 일반 적 붉은 점과 정예·우두머리 파란 마름모다. 정리 단계에는 보이지 않는 적도 붉은 점으로 표시한다.
    v0.6.3: 방 보급(`Pickup.SupplyRoom` 이 있는 획득물)은 흰 점으로 늘 — 가 본 곳이 아니어도, 주울 때까지(기획 10.1, 6.12).
- 위젯: `Label`, `Button`, `Card`, `Bar`, `IconSlot` — 즉시 모드에 가까운 작은 클래스. 마우스 올림·방향키 선택·Enter 를 같은 "포커스" 개념으로.
- 글꼴: `C:\Windows\Fonts\malgun.ttf` → `malgunbd.ttf` 순으로 찾고, 모두 없으면 `arial.ttf` + 로그 경고(한글이 네모로 보임).
  `gulim.ttc` 같은 글꼴 묶음(.ttc)은 `FontSystem.AddFont(byte[])` 에 몇 번째 글꼴인지 고를 인자가 없어 목록에서 뺐다. 실제로 넣어 보고 되면 다시 넣는다.

### 8.3 저장 (기획 열린 질문 3)

- 위치: `%LOCALAPPDATA%\DiabloDefenceRemastered\`. 설정은 `save.json`, 진행은 슬롯마다 따로 둔다(아래 "저장 슬롯"). 파일마다 `version` 필드가 있고, 쓰기는 임시 파일 → 바꿔치기다.
- **죽은 판 기록**(2026-12-26, 판 6 — story.md 7절의 시체): `deaths`(전체 죽은 횟수), `fallen`(최근 24판, 오래된 것부터 — `nth`·`look`(`HeroLook` 키)·`spells`(ID·레벨)·`killer`(적 ID, 모르면 없음)·`act`·`room`·`level`), `tutorial_done`. 결과 화면이 파편·이정표와 함께 `RecordRunEnd` 한 번에 쓴다. 이긴 판·포기한 판·개발 옵션 실행(자동 조작 포함)은 남기지 않는다. 깨진 줄은 그 줄만 버리고, 끝난 판 기록이 있는 저장은 튜토리얼을 마친 것으로 읽는다.
- **기록은 시작 액트 × 직업**(v0.6 의 스테이지 × 직업 모양 그대로, 기획 2.5·4.5): `"records": { "<시작 액트 ID>": { "<직업 ID>": { "best_depth": { … }, "victory", "best_time", "level", "kills" } } }`, `"last_hero": "<직업 ID>"`.
  **깊이 모양**(v0.7.1): `"best_depth": { "act": "<액트 ID>", "act_number": 2, "room": 11, "kind": "boss", "rooms_hash": "<그 액트 rooms 표의 StableHash>" }` — 숫자 둘(`[액트, 순번]`)만 두면 방 수 바꾸기(기획 2.5 — 액트 2 일반 방 7 → 6)·순번 흔들기(열린 질문 37)·헬파이어 액트 잇기(38) 뒤에
  옛 `[2,11]` 이 없는 방·다른 방을 뜻해 새 판이 그보다 깊어질 수 없거나 엉뚱하게 비교된다. 읽을 때 `act` 가 지금 사슬에 없거나 `rooms_hash` 가 지금 표와 다르면 **깊이만 비우고**(그 기록의 `victory`·`best_time`·`level`·`kills` 는 남김, 로그 한 줄) 다음 판이 새 깊이를 쓴다.
  비율로 바꿔 잇는 안은 쓰지 않는다 — 방 표가 바뀐 판끼리 깊이를 견주는 뜻이 정해져 있지 않다. `rooms_hash` 는 각 원소의 (`kind`, `number`, `from`, `to`)만 해시한다(맵·보상 가중을 바꿔도 기록은 남게).
  보통 판은 늘 뿌리 액트(`stage_cathedral`)에서 시작하므로 키는 사실상 하나다 — 개발 옵션 판(`--stage`·`--room`)은 저장을 안 쓴다(9절). 키 모양을 남긴 것은 헬파이어 액트 갈래(기획 열린 질문 38)가 "따로 판" 이 되면 그 시작 액트가 키가 되게 하려는 것이다.
  **비교**(v0.7.1 — 기획 2.5 "기록" 도 같은 순서로 고침): 키 = (깊이 `RunDepth`, 승리 여부, −걸린 시간)의 **사전순**. 더 깊으면 새 기록, 같은 깊이면 승리가 패배를 이기고, 둘 다 승리면 짧은 `best_time`, 그 밖은 그대로.
  v0.7 의 "같은 깊이에서 둘 다 승리면 짧은 시간, 그 밖은 그대로" 는 보스 방에서 진 판과 이긴 판이 깊이가 같아(2:11, 단계 1 `1:8`) 옛 기록이 패배면 나중에 이겨도 기록되지 않았다. 깊이가 비워진 기록(위)은 어떤 판보다도 얕다.
  저장에 있는 직업이 데이터에 없거나 꺼져 있으면 `rules.hero.class` 로 시작한다(기록은 지우지 않음).
  v0.6 의 `best_time`(생존 시간)·해금 값은 쓰지 않는다. 저장 구현(WP7) 전이라 옮길 옛 판이 없다(v0.7.1 확인: `%LOCALAPPDATA%\DiabloDefenceRemastered` 가 없고 게임의 저장 계약은 아직 v0.6 모양) — `version` 은 처음부터 v0.7 모양이다.
- **읽기 규칙**(v0.7.1, WP7 — 손으로 고친 파일·다음 판 변경에서 예외나 금화·설정 유실이 없게): 모르는 키는 무시(옛 `unlocked`·`best_depth` 없는 `best_time` 포함), 기록 한 줄(직업 하나)이 깨지면 그 줄만 버리고 로그 한 줄,
  누적 금화·설정은 기록이 깨져도 남김, 파일의 `version` 이 지금보다 높으면 **읽기 전용**(그 판에서는 저장을 덮어쓰지 않고 메모리에만 — 로그 한 줄), JSON 자체가 깨지면 `save.json.bad` 로 옮기고 기본값(지우지 않음).
- **저장 계약**(v0.6.1 → v0.7, 게임 `App/Contracts/AppServices.cs` — WP1e): 직업은 결과에 실려 오고, 저장 구현이 "늘 `sorcerer`" 를 가정하지 않는다(가정하면 WP9 에서 다른 직업의 판이 마법사 기록으로 조용히 저장된다).

```csharp
public sealed record RunResult(string StartActId, string HeroClassId, bool Victory, RunDepth Reached, string ReachedActId, float RunTime, int Level, int Kills, int Gold);
//   HeroClassId = World.HeroClass.Id, Reached·ReachedActId·RunTime = RunSession.Conclude() 뒤의 RunState(v0.7.1). 방 종류·rooms_hash 는 저장 구현(WP7)이 GameDefs 에서 계산해 적는다
public sealed record RunRecord(RunDepth? BestDepth, bool Victory, float BestTime, int Level, int Kills);   // v0.6.1 의 StageRecord 를 대신함. BestDepth null = 방 표가 바뀌어 비운 깊이(v0.7.1)
public interface ISaveService
{
    // … 기존(Settings·TotalGold·SaveSettings·RecordResult) 그대로. v0.7: IsUnlocked 없앰
    string? LastHero { get; }                                   // 저장의 last_hero(없으면 null)
    void SetLastHero(string heroClassId);                       // 직업 고르기(WP9)·--hero 없는 판 시작 때. RecordResult 는 기록만 쓴다
    RunRecord? BestRecord(string startActId, string heroClassId); // 타이틀 한 줄(WP6)
}
```

  쓰는 곳: WP6(판 시작 때 고른 직업으로 `SetLastHero`, 결과에 `HeroClassId`·`Reached`·`RunTime` 을 채워 `RecordResult`, 타이틀이 `BestRecord`), WP7(`SaveStore` 구현).
- **저장 슬롯**(2026-12-28, 사용자 "저장 슬롯을 만들고, 이어하기도 만들자"): 세 칸. 본문은 Core `Save/SaveShelf`이고 앱의 `SaveStore`가 감싼다.

| 파일 | 내용 |
|---|---|
| `save.json` | 모든 슬롯이 함께 쓰는 설정 |
| `slots/<1~3>/save.json` | 그 슬롯의 진행: 기록·파편·강화·이정표·죽은 판, 멈춘 자리(`place`), 플레이 시간(`play_seconds`), 마지막으로 한 때(`last_played`) |
| `slots/<1~3>/run.json` | 납골당 안에서 멈춘 판(`RunSnapshot`). 없으면 멈춘 자리에서 잇는다 |

  - **옛 저장**: `slots` 폴더가 없고 `save.json`에 진행이 있으면 1번 슬롯으로 복사한다. 원래 파일은 설정으로 계속 쓰므로 남는다. 슬롯을 지워도 옛 진행이 되살아나지 않게, `slots` 폴더가 한 번 생기면 다시 하지 않는다. 설정만 있는 저장은 옮기지 않는다. 루트의 옛 `run.json`(계단 저장)은 옮기지 않는다.
  - **멈춘 자리** `PlaceData`(저장 판 7): 길 스테이지 ID, 여는 컷신을 보았는가, 지금 구간, 쓰러뜨린 적과 깨어난 석상, 관 곁에서 깨어났는가(`Returned`). `RoadMemory`와 서로 바꾼다. 자리가 없는 저장은 끝난 판이나 파편이 있으면 제사장, 아니면 숲길이다.
  - **납골당은 방에 들어설 때마다** `RunSession.Checkpoint`를 `run.json`에 덮어쓴다(3.6). 이어 하면 그 방의 처음부터다. 길은 구간·쓰러뜨린 적이 달라질 때마다 쓴다. 저장하는 버튼은 없다. 플레이 시간은 1분마다도 더한다.
  - **죽음은 되돌릴 수 없다**: 주인공이 쓰러지는 틱에 `run.json`을 지운다. 결과 화면을 기다리지 않으므로 그 사이에 꺼도 살아나지 않는다. 포기와 승리도 판이 끝나는 자리에서 지운다. v0.8의 "읽는 순간 지운다"는 없앴다. 방 중간에 꺼도 그 방을 다시 할 수 있어야 하기 때문이다.
  - **이을 수 없는 판**: 형식이나 정의가 달라졌거나(`RunSnapshotMismatchException`) 파일이 깨졌으면 `run.json.bad`로 치우고 제사장에서 시작한다. 슬롯의 진행은 그대로다. `PlayScene.LostRun`이 서고 화면이 한 번 알린다.
  - **슬롯의 상태** `SlotState`: 빈 칸, 이어 할 수 있음, 깨짐(지우거나 덮어쓸 수만 있음), 더 새로운 게임이 쓴 저장(건드리지 않음). 슬롯을 지울 때는 저장이 쓰는 파일만 지우고, 다른 파일이 있으면 폴더를 남긴다.
  - 고른 슬롯이 없으면 메모리에만 있는 빈 저장이다. 자동 조작과 `--stage`·`--room`으로 바로 여는 판은 가장 최근 슬롯을 고르고, 없으면 1번을 만든다.
  - 기록: 이어 한 판도 한 판이다. `RunState`를 되살리므로 결과의 깊이·시간·처치가 판 전체 값이고 `RecordResult`는 판 끝에 한 번 부른다.
- **이야기의 흐름**(`Scenes/Journey`, 2026-12-28): 장면을 만드는 곳이 하나다.
  - `Begin(slot)`: 슬롯을 비우고 숲길의 여는 컷신부터.
  - `Resume(slot)`: `run.json`이 있으면 그 방의 입구, 없으면 멈춘 자리.
  - `WakeAtShrine`: 납골당의 판이 끝난 뒤 제사장의 관 곁(맵의 시작 자리). 처음 건너온 날만 끊긴 다리에서 시작한다.
  - `Descend`: 납골당 1번 방부터 새 판. 묘지 철문과 결과 화면의 `바로 다시 내려가기`가 부른다.
- 설정(`GameSettings`, 계약 변경 WP1b): 전체 화면, 화면 흔들림, 미니맵, 피해 숫자, **음량 넷**(전체·효과음·대사·음악, 0~100% 10% 단위 — 기획 12.3). 저장 파일에 없으면 음량은 `rules.audio.defaults`(80·80·80·60%)이고, 대사 값만 없는 옛 저장은 효과음 값을 쓴다 — `GameSettings` 의 음량은 `float?`(null = 없음)이고 기본값은 rules 한 곳에만 둔다.
- `--save-dir <폴더>` 로 위치를 바꾼다. 개발 옵션 실행(9절 목록)인데 `--save-dir` 가 없으면 사용자 저장 파일을 **읽지도 쓰지도 않는다** — 기본값(창 모드, 기록 없음)으로 시작하고 메모리에만 저장한다.
  읽기까지 막는 이유: 사용자가 켜 둔 전체 화면이 검증 실행에서 화면을 덮고, 사용자의 마지막 직업에 따라 자동 조작의 판이 달라지기 때문이다(brief 7절 — v0.6 까지는 해금 상태도 이유였다).

---

## 9. 개발용 실행 옵션

`Core/Dev/DevOptions.Parse(string[]) → (DevOptions, IReadOnlyList<string> errors)`. 모르는 옵션·잘못된 값은 오류 목록 → 로그 + 종료 코드 64.
시뮬레이션에 걸리는 것은 `RunOptions`(11.4), 앱·화면·소리에 걸리는 것은 `AppOptions`(게임 `App/Contracts`)로 넘긴다.

| 옵션 | 뜻 |
|---|---|
| `--seed <n>` | 시뮬레이션 씨앗. 없으면 시각에서 만들고 로그 첫 줄에 적음 |
| `--autoplay` | 자동 조작(기획 15절). 메뉴도 넘김(각 화면 0.5s 뒤). `--background` 를 함께 켬. 실제 키보드·마우스는 읽지 않음. **안개를 무시한다**(v0.5): `AutoplayPolicy` 는 `World.Visibility` 를 읽지 않고 월드 전체로 판단한다(기획 10.7·15절. `--autoplay-player` 는 예외) — 봇 판단이 그리기 상태에 묶이지 않고, 적 규칙의 시야 조건은 봇이든 사람이든 같다 |
| `--stage <id>` | 타이틀을 건너뛰고 그 **액트의 1번 방**부터 판을 시작(v0.7 — 판이 그 액트에서 시작하는 개발 판. 액트 2 부터면 Lv1 시작 무기라 `--level`·`--weapons` 를 같이 준다, 기획 15절). `stage_cathedral`, `stage_catacombs`. v0.6: 꺼진 스테이지(헬파이어 묶음 없음, 6.17)면 시작하지 않고 로그에 이유 + 종료 코드 5 |
| `--room <액트>:<순번>` (v0.7) | 그 방부터 시작(예: `--room 1:9` = 액트 1 보스 방, 둘 다 1부터 — 액트 번호는 뿌리 액트부터 `next_act` 사슬, 3.6. 순번 = 보이는 방 번호 `RoomDef.Number`(v0.7.1) — `slice` 판의 `--room 1:5` 는 없는 번호라 옵션 오류). `--stage` 를 겸한다(같이 주면 옵션 오류). 앞 방은 건너뛰고(보상 없음) 빌드는 `--level`·`--weapons`·`--passives` 로 준다. 방 맵·들어오는 문·방 씨앗은 처음부터 돈 판의 그 방과 같다(`RunPlanner`·`RunSeeds`, 3.6). 그 방의 보상 = 앞 순번 `RewardOrder` 첫 칸. 범위 밖이면 옵션 오류(64, 데이터를 읽은 뒤). `AppOptions.StartRoom`(`RoomRef?`) → `RunPlanner.ActAt` 로 `RunStart.StartAct`·`StartRoomIndex` |
| `--map <id>` (v0.7) | `--preview tiles`·`--preview fog` 의 맵을 고른다(방 맵이 여럿이 되어 `--stage` 하나로 못 고름). 없으면 `--stage`(없으면 뿌리 액트)의 보스 맵. 그 밖의 실행에서는 옵션 오류. v0.8: `<id>@m` 은 그 맵의 거울판(6.11 "거울판" — `mirror: true` 가 아니면 옵션 오류) |
| `--hero <id>` (v0.6) | 그 직업으로 시작(`AppOptions.HeroClass`, 직업 고르기 화면을 건너뜀 — 기획 15절). 없으면 저장의 `last_hero`(개발 옵션 실행은 저장을 안 읽으므로 `rules.hero.class` = `sorcerer`). 없는 ID 는 옵션 오류(64, 데이터를 읽은 뒤 판정), 꺼진 직업은 종료 코드 5 와 이유. 개발 옵션 판정(저장 보호)에 든다 |
| `--autoplay-visit rooms` (v0.6) | `--autoplay` 와 함께만(아니면 옵션 오류). 자동 조작이 이동 규칙에 더해 맵의 방 기준점(`room_*`)을 이름 순으로 차례로 들른다(기준점 쪽 가중 0.8, 반경 60 안에 닿으면 다음 방, 끝나면 처음부터 — 기획 15절). **v0.6.1**: 기준점 쪽 방향은 직선이 아니라 **길 방향**(`INavWorld.TryPathStep(주인공, 기준점, 14)` 의 다음 꺾임점, 0.5초마다 다시 구함 — 문이 반대쪽 벽에 있는 방에서 벽에 붙어 미끄러지지 않게), 40초 안에 못 닿으면 다음 방으로 넘어간다. 정책 인스턴스가 기록(`Events` — 닿음·넘김 각각 방 ID·스테이지 틱, `RoomStats` — 방마다 들른 수·넘긴 수·방 안에 있던 틱·그동안 받은 피해)을 가지고, WP6 이 새 기록마다 로그 `VISIT room=<id> stage_tick=…` 또는 `VISIT_SKIP room=<id> stage_tick=…` 를, 판 끝에 방마다 `VISITS room=<id> visits=… skips=… inside_s=… damage=…` 를 쓴다(기획 15절). "방 안" 은 방 바닥 칸(v0.6.3: `World.Rooms.IndexAt(주인공 자리)` 가 그 방 — 방 체류 압박과 같은 계산, 6.11). `AppOptions.AutoplayVisit`(Core `AutoplayVisit` 열거형) → WP6 이 `new AutoplayPolicy(visit)` 로 판마다 하나 만듦. 기준점이 없는 맵이면 경고 한 줄 뒤 보통 자동 조작. 결정적이다(봇 입력이 시뮬레이션에 들어가므로 같은 씨앗·같은 옵션이면 같은 해시 — 방 번호 상태는 정책 인스턴스에, 시뮬레이션 상태가 아님). v0.6.3: 이 옵션과 상관없이 판 끝에 방마다 `ROOMS room=<id> doors=… inside_s=… damage=… supplies=…`(WP7, `World.RoomPresence` — 기획 10.1 첫 플레이 로그). **v0.7**: 방 하나가 1~2분이라 들르기는 **판 전체에서 그 판이 쓴 맵마다** 센다 — 정책은 `World` 가 바뀌어도 판마다 하나(`RoomStats` 키 = `(맵 ID, 기준점 ID)` — `RoomVisit`·`RoomVisitStats` 에 `MapId` 를 더함, `VISIT`·`VISIT_SKIP`·`VISITS` 줄에 `map=`), 기준점이 없는 방 맵에서는 이동 규칙만, 방 단계가 `Cleanup` 뒤(보상·문)면 들르기를 쉰다(기획 15절). `ROOMS` 줄은 방이 끝날 때마다 `act=`·`room=`(순번)·`map=` 을 붙이고 기준점은 `anchor=` 로 쓴다(6.12). **v0.7.1**: 줄 이름 `ROOMS` → `INNER_ROOMS`(판 단위 `ROOM` 줄과 한 글자 차이였다), 읽는 속성 `World.InnerRooms`·`World.InnerRoomPresence` |
| `--autoplay-player novice\|average\|expert` (2026-12-25) | `--autoplay` 와 함께만(아니면 옵션 오류, 모르는 값도 옵션 오류). `AppOptions.AutoplayPlayer` → `AutoplayDriver` 가 `new AutoplayPolicy(visit, HumanSkill.Find(id))` 를 만든다. 정책은 상인 창·카드·문을 그대로 맡고, 싸움과 걷기는 `Sim/Autoplay/HumanPilot.cs` 가 맡는다. 솜씨 수치는 `HumanSkill.cs`. 월드 난수를 쓰지 않고 판 씨앗·솜씨·방 번호에서 만든 `RandomStream` 하나만 쓴다. 규칙은 기획 15절 |
| 자동 조작의 방 규칙 (v0.7, 기획 15절) | `--autoplay` 의 정책(WP4 `AutoplayPolicy`)이 `World.Room.Phase` 를 본다: `Cleanup` 에서 남은 적 ≤ 10(v0.8: 정책 상수 — `remaining_marker` 키는 없앰, 6.10)이면 가장 가까운 남은 적 쪽 길 방향(`TryPathStep`)을 가중 0.8 로 더함, `Reward` 에서 보상 물체·`GatesExit` 상자로 길 방향, 보상 창은 `PickCard` 규칙(마법서·피의 서약 = 무기 순위 — v0.8: 축복 창 규칙 없앰), `Doors` 에서 **문 우선순위**(v0.8, 기획 v0.8.1 15절: 체력 < 50% 이고 허리띠가 비었으면 완전 회복 물약 > 마법서(무기 칸이 남았거나 진화 재료 무기가 Lv8 아님) > 보물 상자 > 성소(마법에 걸린 > 피의 서약 > 음산한) > 나머지 — 정예·보스 방 앞 문은 덤 보상으로 같은 순위, 같으면 화면 왼쪽 문 — `Exits` 순서가 아니라 문 틈 가운데의 화면 x, **그것도 같으면 화면 y 가 작은(위) 문, 그다음 `Exits` 순서**(v0.7.1 — 출구 셋일 때 `gate_nw`·`gate_sw` 는 마름모 대칭이라 화면 x 가 같다))로 고른 문의 나가는 자리로 길 방향. `Doors` 가 `rules.rooms.autoplay_door_skip`(20s) 안에 안 끝나면 `PlayerCommand` 에 `CommandButtons.Exit` 깃발 + `ExitIndex = 그 문 번호`(3.6 — 시뮬레이션이 받는 명령이라 결정적, 정책이 상태를 직접 바꾸지 않는다. v0.7.1: 기본값 `PlayerCommand.None`(= `default`)은 깃발이 없어 "안 나감" 이다)와 정책 기록 `DoorSkips`. WP6 이 새 기록마다 로그 `DOOR_SKIP act=<n> room=<n> stage_tick=<틱>`. **v0.7.1 멈추는 단계 덮기**: ① **정예 방**에서 `SpawningOpen` 이 거짓이 되면(2:30 뒤 — 남은 것은 중간 보스와 남은 적) 중간 보스와 보스 거리 띠를 지킨다(6.20 ⑪ `BossOrbit` — `kite` 중간 보스와 서로 멀어지기만 하지 않게. 방 들르기 모드는 길 방향 가중 0.8). ② **보상 창**의 카드가 0장일 수는 없다(6.18 — 줍는 순간 `단련` 으로 처리, v0.8. v0.7.1 은 `skip`). ③ `Reward` 단계가 `autoplay_door_skip`(20s) 안에 안 끝나면 정책 기록 `RewardStalls` → 로그 `REWARD_STALL act=<n> room=<n> phase=<단계> stage_tick=<틱>`(한 번, 상태는 바꾸지 않음 — 원인을 드러내기만). 시험 기준은 `DOOR_SKIP`·`REWARD_STALL` 둘 다 0 |
| `--start-at <mm:ss>` | (v0.7) 시작 방의 **방 시계** 그 시각부터(`RunOptions.StartAt` → 첫 방 `RoomStart.StartClockTicks` — 3.6, 둘째 방부터는 쓰지 않음). 그 전 방 이벤트는 건너뜀 — 단 **상태형 이벤트(`light_change`)는 앞 방들 것과 그 시각 이전 것을 시간 순서로 차례로 적용한 뒤 시작**(v0.5.1 규칙 그대로, `RoomEvents.Schedule` 의 `Replay`). t·구간·배율은 그 시각 값. 보스 방이면 보스 등장(방 시계 0:03)보다 늦은 시각이면 보스를 바로 내보내고 광폭화 시계를 그만큼 흐른 것으로 친다. 시각 상한(v0.7.1 — 방 종류마다, `SurviveTicks` 는 정예·보스 방에서 0 이라 하나로 쓰면 그 방들이 모두 막힘): 일반 방 = 생존 길이, 정예 방 = `elite_spawn_cap`(2:30), 보스 방 = 상한 없음. 넘으면(같음 포함) 옵션 오류(64). v0.6 의 "판 시각 — 보스 시각 이후면 바로 보스" 는 `--room 1:9` 로 바뀜 |
| `--time-scale <n>` | 실제 시간 n 배속. 결과는 n 과 상관없이 같다(3.4) `[해석]` |
| `--god`, `--level <n>`, `--weapons <id:lv,…>`, `--passives <id:lv,…>` | 기획 15절. v0.6: 고른 직업이 고를 수 없는 무기(`classes`)는 옵션 오류(64, 데이터를 읽은 뒤). v0.8.1: 무기·패시브 수가 시작 액트의 열린 칸(`RunSlots.OpenAt` — 액트 1 은 4, 액트 2 는 5, 3.6 "계단 보상")보다 많으면 옵션 오류(64 — 조용히 자르지 않음) |
| `--stress <적 수>[,<투사체 수>]` | 상한을 그 값으로 올리고 스테이지 구성 가중치대로 맵 전체·생성 띠에 즉시 채운다(`--god` 함께 켬, 생성 출처 `Stress`). 투사체 수를 주면 그 수를 유지하는 시험용 발사를 더함. v0.7: `--room` 이 없으면 그 액트의 **보스 방**(큰 방 — v0.6 측정과 같은 맵)에서 돈다. 방 흐름은 생존 단계에 묶어 둔다(정리·문으로 넘어가지 않음) |
| `--freeze-ai` | 적 생각·이동을 멈춘다(렌더 정적 장면, `--stress` 와 함께) |
| `--capture <png>` | 캡처 파일 경로. 상대 경로는 현재 폴더 기준. 원작 그림이 찍히므로 **저장소 밖**(스크래치·임시 폴더)에 둔다(R24 — 저장소의 `out/`·`logs/` 는 `.gitignore` 로 막지만 다른 곳은 못 막는다) |
| `--capture-at <초[,초…]>` | 앱 시간(초) 기준. 여러 개면 파일명 뒤에 `_<초>` 를 붙인다. 그 틱에 정확히 멈춰 보간 없이(alpha = 1) 그린 화면 |
| `--capture-on <levelup\|chest\|boss\|result\|doors\|reward\|kill>` | 그 일이 처음 일어나 화면이 다 열린 프레임을 캡처(시각을 미리 모를 때). v0.7: `doors` = 첫 `Doors` 단계(봉인 걷힘·문 위 아이콘), `reward` = 첫 마법서·성소 창 · (2026-12-03) `kill` = 첫 적 죽음(그 틱) |
| `--capture-every <초> --capture-to <초> [--capture-from <초>]` (2026-12-03) | 연속 촬영: from(기본 0)부터 to 까지 every 초마다(0.001초 반올림)를 `--capture-at` 목록에 펼쳐 합친다(정렬, 최대 2000장). from·to 만 주면 옵션 오류 |
| `--capture-rect <x,y,w,h>` (2026-12-03) | 확대 촬영: 백버퍼에서 그 사각형(px — 창 크기 기준, 밖은 잘라 맞춤)만 저장. `--capture` 가 있어야 한다 |
| `--record <mp4> --record-to <초> [--record-from <초>] [--record-fps <n>]` (2026-12-04) | 동영상 녹화: from(기본 0)~to 를 60/fps 틱(fps 는 60 의 약수, 기본 30)마다 멈춰 alpha = 1 로 그린 백버퍼를 ffmpeg 표준 입력(RGBA)에 넘겨 H.264 mp4(yuv420p·CRF 18·`+faststart`)로. 무거운 장면에서도 프레임이 빠지지 않고 실시간보다 오래 걸릴 뿐. 소리: 녹화는 재생을 켜되(`--mute` 가 아니면) 장치는 출력 없는 것 그대로, 효과음·반복음·곡 인스턴스가 틀고·음량을 바꾸고·멈춘 앱 틱을 `AudioTape` 에 적었다가 끝에 같은 WAV 를 그 틱에 맞춰 48kHz 스테레오로 다시 섞어 AAC 로 합친다(실시간 녹음은 느린 녹화와 어긋나서 — 1/60초 단위로 맞음, 일시정지는 안 적음). ffmpeg 는 환경 변수 `DDR_FFMPEG`, 없으면 PATH. `--quit-after` 가 없으면 마지막 프레임에서 끝내고, 파일이 안 생기면 종료 코드 3. 로그 `RECORD start`·`RECORD done frames=찍은/요청` |
| `--quit-after <초>` | 앱 시간 기준. 종료 코드 0. 캡처가 남아 있으면 먼저 한다 |
| `--exit-on-result` | 결과 화면이 열리면 `RESULT` 로그를 쓰고 종료 코드 0 |
| `--timeout <초>` | **벽시계** 감시. 넘으면 로그에 마지막 앱 틱·씬·스택 요약을 쓰고 종료 코드 4(틱이 안 도는 교착·무한 루프 대비). 개발 옵션 실행 기본 600 |
| `--window <W>x<H>` | 창 클라이언트 크기이자 **캡처 크기**(7.1). 개발 옵션 실행 기본 1280x720 |
| `--background` | 창을 앞으로 끌어오지 않음: `new GameApp()` 전에 환경 변수 `SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN=1`(SDL2 는 힌트를 환경 변수에서도 읽는다 — P/Invoke 없음), 비활성일 때 멈추지 않음(`InactiveSleepTime = 0`), 마우스 가두지 않음 |
| `--vsync <on\|off>` | 수직 동기(기본 on). 부하 측정은 `off` |
| `--mute` (v0.3) | 소리를 재생하지 않고 효과음 파일도 읽지 않는다(길이 색인만 읽어 고르기 수는 그대로 센다, 7.9). **개발 옵션 실행의 기본값**이다. 장치 자체는 MonoGame 이 열므로, 개발 옵션 실행은 늘 `ALSOFT_DRIVERS=null`(출력 없는 장치)로 연다(7.9) `[해석]` |
| `--sound` (v0.3) | 개발 옵션 실행에서 재생 경로를 켠다 — 장치는 여전히 null("No Output")이라 스피커로는 나지 않는다. WAV 읽기·재생·제한 확인용. `--mute` 와 같이 주면 옵션 오류 |
| `--sound-device default` (v0.4) | 개발 옵션 실행에서도 실제 기본 장치를 연다(`ALSOFT_DRIVERS` 를 두지 않음, `--sound` 를 함께 켬). 사용자 스피커로 소리가 나므로 **사용자 동의를 받고만** 쓴다 |
| `--debug-nav [grid,flow,astar,shapes,entries,tiles,sight]` | 격자·막힌 칸(S/M 등급 색)·clearance 열지도·플로우 필드 화살표·A* 원 경로와 다듬은 경로·충돌 원·충돌 도형(평행사변형)·입구(시작점→진입점)·기준점 ID·**하위 칸 성질(걷기·투사체·시야 막힘 세 색, 8글자 6.11)** 을 덮어 그림. **`sight`**(v0.5): 시야 안 칸(초록 마름모, `ChangedTick` 이 9틱 안이면 밝게)·가 본 칸(회색)·시야 막힘 칸(테두리)·주인공 칸, 반경 R 과 R − edge 원, 화면 사각형을 `view_inset` 만큼 줄인 사각형, 또렷이 보이는 원거리 적에 점. 층은 옵션 값으로 고른다(기본 전부). 키 입력으로 바꾸지 않는다 |
| `--reveal` (v0.5) | 안개를 **그리기에서만** 끈다(`AppOptions.Reveal` — `RunOptions` 가 아니라 Core 는 이 값을 모른다): 땅은 빛 지도만, 시야 밖 대상도 그림, 미니맵 전체(7.10·8.2). `World.Visibility` 와 그것을 쓰는 규칙(원거리·돌진)은 그대로라 같은 씨앗이면 `--log-hash` 가 같다(10.2 "재현"). 같은 뜻의 다른 이름(`--no-fog`)은 두지 않는다(기획 15절 이름 그대로). **개발 옵션 판정(저장 보호)에 든다**(v0.5.1 — 안개 없는 판의 기록이 사용자 저장에 남지 않게, 기획 15절 — v0.7: 해금은 없어짐) |
| `--cutscene` (2026-12-26) | 자동 조작에서도 여는 컷신을 건너뛰지 않는다. 컷신 영상을 찍을 때 쓴다 |
| `--preview walk --map <id>` (2026-12-26) | 바깥 맵을 규칙 없이 걸어 본다. 맵의 `walk_n` 자리를 차례로 지난다. 섬(`isle`)은 이것으로만 볼 수 있다 |
| `--preview <sprites\|enemies\|effects\|tiles\|blend\|fog>` | 개발 화면. 그림 + 발 기준점 십자 + ID. 배치는 고정(6.13): 정의마다 한 행, 방향·프레임 고정 칸 + 방향을 도는 칸 하나. `tiles` = 맵 전체 축소 + 성질 겹침(7.6), `blend` = 무기 투사체·이펙트를 보통/가산 두 칸으로(기획 열린 질문 10). v0.2 의 `obstacles` 는 없앴다. **`fog`**(v0.5.1, WP5): `--stage` 의 실제 맵(v0.7: `--map` — 없으면 그 액트 보스 맵)에 **장면 여섯 개를 1초(60틱)씩 차례로** 놓는다 — 주인공 자리와 적 배치·동작 프레임을 코드에 고정하고 적 생각·이동은 멈춤(시야는 매 틱 계산, 바뀜 9틱이 장면 안에 끝남). ① 뒷벽 앞(벽 윗부분이 뒤 칸 자리에 걸침) ② 문 앞(문 틈 밖 입장 중 궁수 하나, 둘레 벽 뒤 맵 밖 적 하나) ③ 기둥 옆(기둥 뒤 적) ④ 시야 경계(머리가 R 에 걸친 적, 흐림 띠 안 적, 닿은 거리 안 적) ⑤ 앞 턱 앞(두 줄 턱 바깥 줄·모서리) ⑥ 어두운 바닥의 적·시체·보석(최소 밝기). 장면 k 는 앱 시간 k 초에 캡처하면 늘 같은 그림이다. 캡처마다 `FOG` 로그 줄을 쓰고, `--capture` 파일 옆에 그 프레임의 `LightRT`(7.7 ④ 뒤)를 `<이름>_light.png`(480×270)로 쓴다 — 빛 값을 그림 색 없이 대조한다(10.2) |
| `--check` | 불변식 계측(10.1)을 켠다(`RunOptions.Check`). `--log-ticks` 에 열로, 종료 요약에 최댓값 |
| `--validate-data` | 창 없이 데이터 검사만, 종료 코드 0/2(자원은 보지 않는다) |
| `--log <파일>` | 로그 파일. 기본: 개발 옵션 실행이면 **현재 폴더** `logs\`, 아니면 저장 폴더 `logs\`. 저장소 뿌리에서 돌리면 `logs\` 가 생기므로 `.gitignore` 에 `logs/` 를 둔다(WP1b) |
| `--log-ticks <csv>` | 틱 시간 기록(10.3) |
| `--log-hash <csv>` | 스테이지 틱 60마다 `act, room, stage_tick, room_hash, run_hash`(3.4 `StateHasher.Room`·`Run` — v0.7.1: 방마다 스테이지 틱이 0 부터라 `act`·`room` 이 있어야 행이 겹치지 않고, 앱 틱은 `--time-scale` 비교를 흐리므로 넣지 않음) |
| `--save-dir <폴더>` | 8.3. 자동 조작·`--stage`·`--room` 없이 이것만 주면 타이틀부터 시작한다 |
| `--press "초:버튼,…"` | (2026-12-28) 그 앱 시각에 버튼을 누른 것으로 친다. 버튼은 `up`·`down`·`left`·`right`·`confirm`·`cancel`·`pause`·`skip`·`reroll`·`minimap`·`targetnext`·`blink`·`choice1`~`choice3`. 사람 없이 메뉴를 확인할 때 쓴다. 로그에 `PRESS`가 남는다. `--autoplay`와 함께 쓸 수 없다 |
| `--meta none\|half\|max` | (2026-11-15 영구 성장 밸런스 측정) 영구 해금 단계를 저장 대신 묶음으로 — half = 해금마다 최대의 절반(올림). 개발 옵션 실행. `tools/balance-sweep.sh` 가 씀 |

- **사용자 데이터 보호**(brief 7절): 개발 옵션(`--autoplay`·`--stage`·`--room`·`--map`·`--capture*`·`--preview`·`--validate-data`·`--stress`·`--reveal`·`--god`·`--level`·`--weapons`·`--passives`·`--hero` 중 하나라도 — v0.5.1 에 다섯, v0.6 에 `--hero`, v0.7 에 `--room`·`--map` 을 더함)이 있고 `--save-dir` 가 없으면
  저장 파일을 **읽지도 쓰지도 않고** 기본값으로 시작한다(창 모드, 기록 없음). `--window` 는 저장된 전체 화면 설정보다 늘 우선한다. 같은 조건이면 소리도 기본 무음이다.
- 자동 실행에서 데이터 오류가 나면 DataError 화면을 띄우지 않고 종료 코드 2 로 끝난다(입력을 기다리며 멈추지 않게). 자원이 없거나 낡았으면 종료 코드 5(1.4 끝 — `--autoplay` 없이 캡처만 주면 안내 화면을 캡처한 뒤 5).
- 개발 옵션 실행은 `new GameApp()` 전에 환경 변수 `SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN=1`(`--background`)과 `ALSOFT_DRIVERS=null`(`--sound-device default` 가 없을 때, 7.9)을 둔다.
- 종료 코드: 0 정상, 1 처리 안 된 예외(로그에 스택), 2 데이터 오류, 3 요청한 캡처가 하나라도 안 생김, 4 벽시계 시간 초과, 5 자원 없음·낡음, 64 옵션 오류.
- 고정 로그 문장(판정용): 첫 줄 재현 정보(3.4 — v0.6: `hero=<직업 ID>` 포함), `ASSETS manifest=… format=… stage=… textures=… vram_mb=… bundles=… skipped=… disabled=…`(v0.6 — 만든 묶음, 건너뛴 묶음, 꺼진 스테이지·직업 ID), `SCENE <이름> app_tick=…`, `RESULT start=<시작 액트 ID> hero=… outcome=victory|defeat depth=<액트>:<순번> run_time=… level=… kills=… seed=…`(v0.7 — v0.6 의 `stage=`·`stage_time=` 대신),
  `ROOM act=<n> room=<n> map=<원판 id> mirror=<0|1> gate_in=<id> reward=<id|-> door=<id|-> clear_tick=<틱> cleanup_s=<초> collapsed=<0|1> boss_s=<초|-> picks_left=<n|-> level=<방을 나갈 때 레벨>`(v0.7 — 방이 끝날 때마다 `RunState.Rooms` 의 새 줄, 사람 판도, 기획 15절. `level=` 은 설계가 더함. v0.8: `mirror`·`boss_s`(`RoomRecord.BossClockTicks`, 일반 방 `-`)·`picks_left`(`RoomRecord.PicksLeft`, WP3 없으면 `-`) — 기획 v0.8.1 15절)·`DOOR_SKIP act=<n> room=<n> stage_tick=<틱>`(v0.7, 자동 조작)·`REWARD_STALL act=<n> room=<n> phase=<단계> stage_tick=<틱>`(v0.7.1, 자동 조작),
  `PERF_ROOM act=<n> room=<n> map=<원판 id> s=<잰 초> fps=<평균> low=<가장 느린 1%> worst_ms=<가장 긴 장> hitches=<33ms 를 넘은 장> cpu=<%> gpu_ms=<한 장의 GPU 시간> gpu=<%> vram_mb=<쓴 것>/<전체>`(2027-01-02 — 사람 판도. 방을 떠날 때마다, 길은 `stage=<id>`. 들어선 직후 반 초와 창이 떠 있는 동안은 빼고, 드라이버가 알려 주지 않는 값은 `-`. 그래픽 메모리는 다른 프로그램 몫까지)·`PERF_DIP act=<n> room=<n> map=<id> at=<초> fps=… avg=… cpu=… gpu_ms=… enemies=… shots=… lights=… draws=…`(반 초 평균이 55 아래이면서 방 평균의 80% 에 못 미칠 때, 5초에 한 번까지). 같은 값을 콘솔 `perf` 로 화면에 띄운다,
  `PERF_GPU act=<n> room=<n> map=<id> <단계>=<ms> …`(2027-01-02 — `PERF_ROOM` 바로 뒤. 한 장의 GPU 시간을 그리기 단계로 나눈 방 평균이고 오래 걸린 차례로 적는다. 단계와 이름은 `Core/Dev/DrawStages.cs`, 재는 자리는 `GpuProbe.Mark`. 한 장에 여러 번 나오는 단계는 더하며 모두 더하면 `gpu_ms` 가 된다). 콘솔 `perf gpu` 는 같은 값을 반 초마다 표로 띄운다,
  `PERF_HITCH`는 33ms를 넘은 프레임을 초당 한 번까지 자세히 기록한다. `PERF_ROOM`은 해당 프레임을 모두 센다. 캡처와 창을 닫은 직후 첫 간격은 뺀다.
  `frame_ms`는 두 측정 사이의 시간이다. `update_ms`는 누적 갱신 시간, `draw_ms`는 그리기 시작부터 HUD 측정 지점까지, `prev_present_ms`는 직전 화면을 내보낸 시간이다. `prev_rest_ms`는 직전 장에서 측정 지점 뒤에 남은 그리기, `between_ms`는 화면을 내보낸 뒤 다음 갱신까지(창 이벤트와 뒤에서 읽은 그림 올리기, 프레임 제한의 대기)의 시간이다. 이 다섯을 더하면 `frame_ms`가 된다. `gpu_ms`는 해당 프레임의 결과를 여섯 장 뒤에 읽고, 바로 읽을 수 없으면 `-`로 남긴다.
  `gpu_top`과 `cpu_top`은 그 프레임을 그리며 오래 걸린 단계 넷의 GPU와 CPU 시간이다. CPU가 명령을 늦게 보내면 기다린 시간이 같은 단계의 GPU 시간에도 들어가므로 둘을 함께 본다. 앞선 세 프레임 가운데 GPU가 더 오래 걸린 것이 있으면 `before`(몇 장 앞인지)·`before_gpu_ms`·`before_gpu_top`을 더 적는다.
  `alloc_b`는 주 스레드 할당량, `gc`와 `pause_ms`는 프로세스의 세대별 수집 횟수와 멈춘 시간이다. `texture_ms`는 캐시에 없던 질감을 기다려 올린 총 시간, `slowest_texture`와 `slowest_ms`는 가장 오래 걸린 파일과 시간이다. `play_save_ms`는 1분마다 플레이 시간을 저장하는 데 걸린 시간이다. 각 시간은 서로 겹칠 수 있다.
  `PERF_CROSS from=<맵|스테이지|-> to=<맵|스테이지> load=<screen|instant|none> load_ms=<시작부터 들어설 때까지> frames=<n> worst_ms=<가장 긴 장> worst_at=<그 장이 끝난 때, 시작부터 초> hitches=<33ms 를 넘은 장> after_s=<들어선 뒤 잰 초>`(2027-01-02)는 구역을 넘는 동안 그린 모든 장의 기록이다. `PERF_ROOM`이 빼는 로딩 화면, 1초 넘는 공백, 들어선 직후를 여기서 잰다. 들어선 뒤 2초까지 보고, 그 전에 다시 넘어가거나 끄면 그때까지를 적는다. `load=instant`는 자동 조작·캡처·끝 시각이 있는 실행이 로딩 화면 없이 한 장에 모두 읽은 것이라 사람 판의 `screen`과 견주지 않는다. 판의 첫 줄은 `from=-`이고 타이틀의 로딩과 첫 화면을 그리기 전의 시간은 들어 있지 않다. 재는 곳은 `Core/Dev/PerfCrossing.cs`이며, 로딩 화면 없이 이어진 구역을 만들면 미리 읽기를 시작할 때 `Start`, 경계를 넘을 때 `Arrive`를 부른다.
  `INNER_ROOMS act=<n> room=<n> map=<id> anchor=<기준점 ID> doors=… inside_s=… damage=… supplies=…`(v0.7 — 방마다, 안쪽 방 기준점마다 한 줄. v0.6.3 의 `room=<기준점>` 은 `anchor=` 로 옮김. v0.7.1 에 `ROOMS` 에서 이름을 바꿈. 판의 마지막 방 것은 `Conclude` 때), `VISIT room=… stage_tick=…`·`VISIT_SKIP room=… stage_tick=…`·`VISITS room=… visits=… skips=… inside_s=… damage=…`(v0.6.1, `--autoplay-visit rooms`),
  `AUDIO device="…"`, `AUDIO muted=… requested=… played=… dropped_cap=… dropped_interval=… dropped_offscreen=…`,
  `FOG stage_tick=… in_sight=… explored=… enemies_drawn=… enemies_hidden=… reveal=0|1`(v0.5.1 — 캡처마다, 그 프레임의 시야 안 칸·가 본 칸·그린 적·숨긴 적 수. `--reveal` 이면 `enemies_hidden=0`), 끝 줄 `EXIT code=…`.
- 실행 파일은 WinExe 다. **Windows GUI 실행 파일은 셸이 끝나기를 기다리지 않으므로** 종료 코드는 아래처럼 받고, 판정 근거는 로그 파일로 한다.
  데이터 검사의 1차 판정은 창이 필요 없는 `dotnet test` 의 실제 데이터 시험이다.
- 검증 담당의 실행 예(PowerShell, 사용자 화면·입력·저장·스피커를 건드리지 않음). 결과 폴더 `$o` 는 **저장소 밖**(스크래치)이다 — 캡처에 원작 그림이 찍힌다(R24):

```powershell
$o = "$env:TEMP\ddr-run"   # 저장소 밖
$p = Start-Process -FilePath .\DiabloDefenceRemastered.exe -Wait -PassThru -NoNewWindow -ArgumentList @(
  '--autoplay','--seed','7','--room','1:2','--window','1280x720',
  '--capture',"$o\s1.png",'--capture-at','30,120','--quit-after','125',
  '--save-dir',"$o\save",'--log',"$o\run.log",'--log-hash',"$o\h1.csv",'--check')
$p.ExitCode
```

---

## 10. 테스트 전략

### 10.1 단위 테스트 (xunit.v3, Core 만, 그래픽 없음, 자원 없음)

| 폴더 | 무엇을 | 담당 |
|---|---|---|
| `Common` | `FacingMath.ToColumn`(8방향: 남 0, 서 2, 북 4, 동 6 / 16방향 / **등각 보정: 화면 (−32, 16) → 8방향 열 1**, 보정 끔이면 45° 열), **`FromColumn` 왕복 8·12·16방향(등각 보정 포함)**, **`ToVector(SouthWest)` → 8방향 열 1·16방향 열 2**, `SimRandom` 재현, `StableHash`, `EntityStore` 핸들(지운 뒤 낡은 핸들은 무효)·압축, 풀 재사용, `AnimClock`(이벤트 프레임 1부터·넘김, 재생 배율), `CameraMath`, `TickAccumulator`(틱 상한·버린 틱·캡처 멈춤, `--time-scale` 1 과 8 이 같은 앱 틱 열), `DefRef` 한 번만 채움, `StageStepper`(히트 스톱·늘임·`AwaitingChoice`, **v0.7.1 판정 순서**: `Phase == Exit` 이고 `AwaitingChoice` 가 켜진 월드 → `AwaitingChoice`, 끝난 판 → `Finished`), `PlayerCommand.None`·`default`·`new PlayerCommand()` 에 `CommandButtons.Exit` 가 없음 | WP1, WP1b, WP1e-형 |
| `Map` | `IsoMath` 칸 중심 ↔ 칸 번호 왕복, 외곽 상자(N 40 → 2560×1408, N 44 → 2816×1536), 바깥 마름모 안/밖, `ArenaLayout.Expand`(합성 타일셋: 테두리 여덟 자리·문 2칸 + 끝 조각·`place`·`line`·바닥 섞기 결정적·둘레 표시), 성질 → 하위 칸(**v0.5: 8글자 → 걷기·시야·투사체 비트, 격자 밖은 시야를 막지 않음, `Prop` 왕복**), `LayoutHash` 가 배치가 같으면 같고 기둥 하나 옮기면·성질 표 한 칸 바꾸면(**시야 글자만 `x` → `X` 여도**) 다름, 성질 표에 없는 메가타일 오류·쓰지 않는 메가타일이 표에 있으면 오류, `MapDataReader`(작은 JSON: 두 종류만 읽음·다른 종류의 오류와 무관·타일셋 연결·`extends` 오류), `ResolvedMap`(타일 → 월드 px, 입구·기준점·시작). **v0.6**: `grid` 놓기(`.` 건너뜀·없는 이름 오류·`piece` 와 같이 쓰면 오류), `over_border`(테두리 칸 덮음·둘레 표시 남음·문 칸이면 오류, 없으면 테두리 겹침 오류 그대로), `marks` 번호가 이름 붙인 번호 밖이면 오류·`marks` 를 바꿔도 `LayoutHash` 같음, 13.5-19(`open_center` 안 기둥 셋 → 오류·둘 → 통과·벽 → 오류, `closed_door` 놓기 경고·`decor_why` 면 없음, 방 기준점이 막힌 칸이면 오류). **v0.6.1**: `grid` 줄의 공백 여러 개·줄마다 다른 칸 수, `marks` 의 `closed_door` 키 읽기, `over_border` 막힘 줄어듦(둘레 왼쪽 열에 `wall_h` → 오류, 모서리 → 통과), 하위 칸 검사(모서리 자리에 가로·세로 조각만 둔 방 → 하위 1칸 틈 오류·모서리 조각 → 통과, 둘레 바로 옆 메가 벽 줄의 끝을 막은 띠 → 갇힌 바닥 오류, 아치 문 → 1칸 틈 오류), **6.11 예 배치 좌표 그대로 만든 합성 맵(합성 타일셋 이름)이 13.5-19 전체 통과**(예와 검사가 다시 어긋나지 않게), `ValidateRooms` 의 경고가 `MapDataReader` 결과에 `DataSeverity.Warning` 으로. **v0.6.3**: `room_areas` 읽기, `RoomFloors`(6.11 예: 문 수 피 방·창살 방 1·ㄱ 안·Γ 안 2, 피 방 바닥 81칸 — 오른쪽 벽 바깥 반 칸·문 틈 빠짐, 칸·월드 px 의 방 번호, 같은 입력 같은 결과, 영역 없으면 `Empty`), 방 영역 오류(없음·키·맵 밖·겹침·기준점 밖·문 0), 빈 `grid`·`.` 만 있는 `grid` 오류. **v0.7**: `room_kinds` 읽기, `GateZones`(합성 맵 네 문: 칸 = 열린 메가 둘의 걷기 칸, 앞 턱 문 두 줄, `Opposite` nw↔se·ne↔sw), `MapArea.WalkableCells`(빈 방 = N² − 막힌 칸, 갇힌 칸은 안 셈, 같은 입력 같은 값), 13.5-23 맵 쪽(문 이름·변이 다르면·`center` 없으면 오류, 작은 합성 방에 문 하나 방 → 오류, 진입점 140px 에 짧은 벽 → 오류·둘레 벽만 → 통과, `room_kinds` 빈 맵은 검사 안 함, 실제 `cathedral_arena` 에 `room_kinds` 를 단 사본이 통과) | WP1b, v0.6 WP1d, v0.7 WP1e |
| `Assets` | `SpriteMeta` 읽기·검사(사각형이 페이지 밖·개수 ≠ 방향 × 프레임·없는 페이지 번호면 오류), `ImportTable`(표 8개 엄격 읽기·모르는 속성 오류, 이름 목록: 묶음 × 변종 페이지, 마법 방향 묶기, 아이콘, 소리 `vars` 펼치기 → `d1/sound/…`, 동작별 `width`·`shadow_alpha` 덮어쓰기 순서), `ArenaArt`(바닥 조각 이름 규칙 — 합성 배치에서 손으로 센 조각 목록과 같음, `cells` frame 1부터), manifest 판 대조. **13.5-10**: ① 표 → 이름 목록(기본) ② 실제 정의가 가리키는 이름 ⊂ 표가 만드는 이름 + `exe.json`(`Integration`, WP7 로더 필요). **도구 경로와 게임 경로의 `LayoutHash` 가 같음**(실제 `Data/`, `Integration`). 자원이 있으면(`DDR_ASSETS`) manifest·메타·PNG IHDR 를 정의와 대조, 없으면 건너뜀 표시, 판·표 해시가 다르면 "낡음" 건너뜀 표시(1.3). **v0.6**: 표 `bundle`·`prefer` 엄격 읽기(`optional` 은 모르는 속성 오류), `OutputBundles(arenas)`(묶음 항목 이름 → 묶음, 기본 → null, **v0.6.1: 합성 `l5` 타일셋 항목 `bundle: hellfire` 를 쓰는 맵의 `arena.json`·`floor_*`·`columns.*`·`minimap.png` → hellfire**), manifest `skipped_bundles`(이유 넷)·파일 `bundle`·`sources` 읽기, `ContentAvailability`(빈 `skipped_bundles` → 모두 있음, `hellfire` 건너뜀 → `requires: [hellfire]` 스테이지만 `MissingFor` 비지 않음, `Disabled(defs)` 가 꺼진 스테이지·직업만·`hfmusic` 만 없으면 `Any` 거짓, `Skipped` 가 이유를 돌려줌), 13.5-10 묶음판(`Integration` — 맵 그림·소리 연결 줄 귀속 규칙 포함) | WP1b(형), WP0(이름 대조), v0.6 WP1d(형·`ContentAvailability`) |
| `Data` | 규칙별 고장 난 작은 JSON(`Fixtures/`)으로 각 오류가 정확한 파일·경로로 나오는지. `extends` 병합·순환, `*_add`·`*_patch`, **페이즈 누적 풀기(patch → add → remove, 같은 ID 자리 지킴)**, 모르는 속성, 비슷한 ID 제안, 항목마다 오류 모음, `rules` 하위 키 합치기·중복, **파일 목록을 뒤섞어 읽어도 `GameDefs` 해시가 같다**, 가중치가 JSON 순서 배열, 변종이 그림 묶음에 없으면 오류. **v0.6**: `hero_classes` 종류 읽기·연결, 13.5-20(기본 스테이지 구간표에 `requires: [hellfire]` 적 → 오류, `requires: [hfvoice]` → 오류, `rules.hero.class` 가 묶음 직업 → 오류, 음악 `fallback` 이 다시 묶음 → 오류), 13.5-21(시작 무기 `classes` 밖·클립 없음·`attack` 클립 없음 → 오류), 소리 연결 `hero` 가 직업 ID 키. **v0.6.1**: 기본 스테이지의 `unlock`(v0.7: `next_act`) 이 묶음 스테이지 → 오류, 특성 패시브가 `trait` 아님·`classes` 밖 → 오류, 맵 정의에 `requires` → 모르는 속성 오류, `StageReach.Enemies`(합성: 소환으로만 나오는 적·분열체의 분열체·페이즈 패턴 소환 포함, 고리가 있어도 끝남, 결정적 순서)와 그것을 쓴 13.5-20(기본 스테이지의 적이 `requires: [hellfire]` 적을 소환 → 오류) | WP7 |
| `Data`(실제, `Integration`) | 실제 `Data/` 를 엄격 모드로 읽어 오류 0(모든 모듈 검사기 포함 — 길 검사·소리 연결 표). 모든 모듈 등록이 필요하므로 통합 때 기본으로 옮김 | WP7 작성, WP6 통합 |
| `Run` (v0.7) | (v0.7.1: 시험마다 **[구현-1]**(단계 1 — 일반 방·한 액트) / **[구현-2]**(단계 2 전 — 정예·보스 분기·계단·넓이 배율·작은 방) 표시는 11.1 WP1e 의 경계를 따른다. 표시가 없는 것은 구현-1.) **`RunPlanner`**(합성 액트 — 일반·정예·보스 방과 작은 맵 둘·큰 맵 하나): 같은 입력 같은 `ActPlan`, 씨앗을 바꾸면 달라짐, **`ActPlan` 전체는 (액트 정의, 액트 번호, 씨앗, `rules.rooms`)의 함수이고 맵은 앞 방 계획에 이어짐, 들어온 문·출구 수·보상 순서는 `Flow(씨앗, 액트, 방 번호)` 만의 함수**(v0.7.1 — 다른 방 번호의 결과를 바꿔 끼워도 그 셋은 그대로), `RunPlanner` 의 공개 함수에 `World` 인자가 없음(플레이와 무관), 풀이 둘이면 이웃 순번 맵이 같지 않음(씨앗 1,000개)·하나면 늘 그 맵, 보스 방 들어온 문 `gate_sw`, 액트 보스 방 출구 하나(`gate_ne` — v0.8: 정예·보스 앞 방은 둘·셋, WP1f)·판의 마지막 방 출구 없음, 셋 비율 0.4 ± 0.03(씨앗 1만), 보상 순서 = 가중 비복원 순열(모든 종류 한 번씩, 첫 칸 분포가 가중 비율 ± 0.02). **`RunSeeds`** 두 줄기가 다름·`RunPlanner` 의 뽑기 순서 고정(맵 → 문 → 출구 → 보상 — 바꾸면 고정 값 시험이 깨짐). **`RoomEvents.Schedule`**: t → 방 시계, 유예 전 이벤트는 0:03, 방 밖 t 버림, 보스 방은 끝 없음, 지난 `light_change` 가 `Replay` 에 시간 순, `startClockTicks` 앞 이벤트 버림(상태형은 `Replay`), 같은 틱 정의 순서. **`RemapEntry`**(v0.7.1 서로 바꾸기): 6:30 행진(`at_entry gate_se`·`toward_entry gate_nw`)이 들어온 문 `gate_sw` 면 그대로, `gate_se` 면 `gate_nw` → `gate_se` 로 시작과 목표가 함께 바뀜(두 경우 모두 시작 ≠ 목표), 들어온 문도 맞은편도 아닌 문은 그대로. **v0.8.1(WP1f)**: 서로 바꾸기를 없앰 — `gate_sw` 로 들어온 방에서 `RemapEntry("gate_ne")` = `gate_ne`(보스·대장이 맞은편 그대로, v0.7.1 시험 `== "gate_sw"` 를 뒤집음), 거울판 보스 방(`gate_se` 로 들어옴)의 보스 `gate_ne` → `gate_nw`, 시작 문이 들어온 문이 아닌 행진은 목표가 들어온 문이어도 그대로. **`LightingState.Apply`**: 경로 다섯 종류, `World(defs, RoomStart)` 가 첫 틱 전에 `Replay` 를 적용(감독 없는 합성 월드에서 앞 방에서 바뀐 어둠·주인공 빛 반경이 첫 틱 시야 계산에 들어감). **`RoomFlow`**(표 3.6 의 줄마다 한 시험, 합성 월드): 유예 3s 동안 `SpawningOpen` 거짓, 일반 방 생존 끝 → 정리, 정예 방 중간 보스 `Damage` 처치 → 정리(`Collapse` 로는 안 넘어감)·2:30 에 `SpawningOpen` 거짓, 보스 방 마지막 → `VictoryPending`·아니면 무너짐 + 보상(정리 없음), 정리 중 분열체도 기다림, `cleanup_limit`(v0.8 25s — 시험은 합성 값) → 무너짐·`Collapsed`, 마지막 일반 방 정리 → 승리, 보상 물체가 보상 자리(v0.8 주인공 앞 — v0.7 은 `center`)에 하나·남은 정예 상자 `GatesExit`, 대기(레벨업·상자·보상) 남으면 문 안 열림, 문 열기 거르기(`RewardAvailable` 거짓 칸 건너뜀·모자라면 `fallback_reward`), 나가는 자리 밖·닫힌 문 틈·들어온 문 틈에서는 안 나감, `CommandButtons.Exit` 로 나감, 주인공 죽음은 어느 단계든 패배, 정리 중 t 멈춤·보스 방 t 안 멈춤. **v0.7.1**: `PlayerCommand.None` 으로 `Doors` 단계를 600틱 돌려도 `Exit` 로 안 감, **보상 물체를 줍기 전에는 문이 안 열림(물약·마법서 각각 — 물약은 체력 가득이어도 집히고 열림)**, 끌려오는 보석이 남아 있으면 보상을 집어도 `Doors` 가 아님, 문 틈에 서서 `Reward` → `Doors` 가 되면 `Exit` 아님(밖으로 한 걸음 → 다시 들어서면 `Exit`), `Doors` 에서 나가는 자리에 선 틱에 레벨업 대기가 생기면 그 틱은 `Exit` 아님, [구현-2] 마지막이 아닌 액트 보스 처치 틱에 떨어진 정예 상자가 `GatesExit`·열기 전에는 `Doors` 아님, [구현-2] 정예 방 t 가 `to` − 1틱에서 멈춤(방 시계 2:00 의 `DifficultyMinutes` < `to`), [구현-2] 정예 방 생존 끝 = `DefIndex` 가 `miniboss` 인 `EnemyKilled`. **`RunSession`**(합성 액트 + 시험용 `FakeHeroCarry`): 방 이동마다 새 `World`(이전 저장소·`Visibility` 를 같이 쓰지 않음), 짐 왕복(레벨·체력·칸이 그대로), `RunStats`·`ElapsedTicks`·`Fairness` 누적(**v0.7.1: 두 방 뒤 `Kills` 가 두 방의 합 — 월드 설치·주인공 만들기가 `RunStats` 를 지우지 않음**), [구현-2] 계단 → 다음 액트 1번 방(`ActPlan` 새로)·`light_change` 다시 적용(앞 방에서 바뀐 어둠이 다음 방에 있음), **`--room` 같음**: 처음부터 돈 판이 방 번호 n 에 들어온 순간과 `RunStart(StartRoomIndex: n 의 배열 자리)` 의 첫 방이 맵·들어온 문·방 씨앗·같은 짐을 넣었을 때 첫 600틱 **방 해시**(3.4 — 판 누적·고른 문 빼고) 열이 같음(주인공 정지 명령), 마지막 방 뒤 `Advance` 는 예외. **`Conclude`**(v0.7.1): 진 방(생존 중 주인공 HP 0)·마지막 방 승리 각각에서 `Conclude` 뒤 `ElapsedTicks` = 모든 방 `World.Tick` 의 합(마지막 방 포함)·`Rooms` 수 = 들어간 방 수(마지막 줄 `Door = null`)·`Fairness` 합, 두 번 불러도 같은 값, `Conclude` 뒤 `Advance` 예외, 판이 안 끝났을 때 `Conclude` 예외 | WP1e(그 뒤 WP4) |
| `Geometry` | 원·사각형·다각형(오목 포함) 부호 거리, 밀어내기 방향, 선분 교차, 원 중심에 놓인 점 | WP2 |
| `Visibility` (v0.5) | `VisibilityField`(합성 맵): 빈 방에서 반경 안 칸 모두 보임·`R + 64` 밖 안 보임, 시야 막힘 벽 뒤 칸 가림·벽 칸 자신은 보임, **꼭짓점 규칙**(대각선으로 이은 벽 새지 않음·기둥 하나 모서리 스침은 안 막음), `x` 기둥 뒤 보임·`X` 기둥 뒤 가림, 맵 밖 칸은 문 틈으로만 보임(둘레 벽 뒤 맵 밖 안 보임), **선 걷기 = 느린 기준 구현**(무작위 격자 200개 × 모든 칸), 같은 칸 안 이동은 다시 계산 안 함(횟수 계측)·칸·반경 바뀜은 다시, 계산 범위 밖으로 나간 칸 `InSight` 거짓, 가 본 칸 N×N 만·단조 증가·6틱 주기·`ExploredVersion`·`ExploredHash`(같은 집합 같은 값, 개수가 같고 집합이 다르면 다른 값), **두 줄 벽(v0.5.1)**: 합성 `XXXX` 메가타일 두 줄 벽에서 안쪽 줄이 보이면 바깥 줄도 보임·가 본 칸, 옆 메가타일로 퍼지지 않음, `L`·`M` 칸은 함께 보임에 들지 않음, `IsClearlyVisible` 경계(R − 40, 화면 안쪽 16px — 아래 254, **위는 몸 위 끝** `pos.y − top`, top 0 이면 254)·`ClearReach`(양옆 = R − 40, 정위 = 254 − top, 대각선은 사각형·원 교점), `Enabled` 거짓이면 질의 늘 참·`ClearReach` +∞, **반경 바뀜은 다음 틱부터**(`light_change` 가 바꾼 틱의 질의는 옛 반경, 다음 틱 새 반경), **첫 계산은 첫 `BeginTick`**(생성자 뒤 `Setup` 이 주인공을 옮기면 옮긴 자리 둘레만 가 본 칸), 첫 계산 `ChangedTick = −9`, **바뀜 값 잇기**(9틱 안에 왕복하면 `ChangedTick = t − (9 − a)`), 할당 0(`Update` 1,000번), `Perf`: 스테이지 1 크기 다시 계산 1회 ≤ 0.1ms. `FogMath`: 칸 바뀜 9틱 경사, **9틱 안 왕복 시 `CellLevel` 연속**(바뀐 틱 앞뒤 차이 ≤ 1/9, 매 틱 뒤집혀도 0·1 로 튀지 않음), 경계 흐림 알파, 그리기용 오버로드(주인공 위치를 바꾸면 알파가 그 위치 기준), 보스·닿은 적(`TouchReach` 가 `touch_margin` 보다 큰 적은 그 거리까지)·`ForceShown` 1, 꺼짐 1 | WP1c |
| `Nav` | `ArenaCollision`: 평행사변형 합집합 = 막힌 칸 합집합(점 표본 1만 개), `w` 칸은 걷기만·투사체 통과, 시야 글자는 도형에 영향 없음(**합성 타일셋 시험** — v0.6 부터 실제 스테이지 1 의 창살 칸으로도), 둘레 도형 `IsBoundary` 는 `phase_through` 도 막음. clearance 알려진 점 값(바깥 마름모 경계 포함), 작은 손 격자에서 플로우 방향, A* 최적성(무작위 격자 200개에서 다익스트라와 비교 — **끈 당기기 전** 경로), 코너 자르기 없음, 다듬은 경로가 막힌 곳을 지나지 않음, 목표 못 갈 때 가장 가까운 곳, 시작이 3칸 밖까지 막힘. **두 스테이지 실제 맵 전수(자원 없이)**: (a) 모든 통과 칸에서 `dir` 을 따라가면 칸 수 이하 걸음에 시작점(고리 없음) (b) 모든 통과 칸 중심의 점 유닛이 이중선형 방향으로 10초 안에 주인공 120px 안 (c) 마름모 네 꼭짓점 쪽·기둥 옆·(스테이지 2) 협로 안·(v0.6) 각 안쪽 방 기준점에 주인공을 둬도 `S`·`M` 필드가 모든 통과 칸에서 dist < 65535 (d) 13.5-4~6. **v0.6**: 갇힌 바닥 칸(합성: 둘레 바로 옆 메가 벽 줄 → 오류, `over_border` 겹침·하위 3칸 띄움 → 통과, 사방이 막힌 방 → 오류), 26·34 등급 진입점 → 모든 `room_*`(문을 2칸 → 1칸으로 좁힌 합성 방 → 34 오류), (v0.6.1) 합성 T 자 접합(세로 벽이 가로 벽 밑에 붙는 메가에 세로 조각만) → 13.5-4 80px 오류·모서리 조각 → 통과, 진입점 60px 규칙, `w` 창살 칸: 걷기 도형만·투사체 선 통과·길 검사에서 막힘, `PathLength`(트인 선 = 직선 거리, 벽 너머 방 안 = 문 돌아가는 길이, `maxLength` 넘으면 +∞, 결정적). **v0.7.1 문 틈 닿음**(13.5-23 ③): 합성 방 맵에서 문 틈 한쪽을 벽 끝 조각으로 막아 반경 14 가 못 들어가게 한 배치 → `문 틈에 못 닿음` 오류, 막지 않은 배치·실제 `cathedral_arena` → 통과 | WP2 |
| `Spatial` | 무작위 점 집합에서 해시 질의 = 전수 비교 결과(거리로 거른 정확한 집합), 결과 순서 결정적, **한 칸에 200개 몰아 넣었을 때 넘침 규칙**(돌려준 개수·반경 줄여 다시) = 전수 | WP2 |
| `Movement` | 두 적 같은 좌표 → 1틱 뒤 둘 다 유한·떨어짐, 20마리 같은 점 행진 → 진입 2초 뒤 모두 유한·겹침 해소, 기둥(평행사변형) 중심 소환 → 밖으로 나옴, 입장 중 적은 해시·분리에서 빠짐, 이동 의도 6종, `PlacementResolver`(마름모 모서리·기둥 옆 소환 → 모두 통과 칸, 생략 수 결정적. **v0.6** `PlaceReach`: 문이 반대쪽인 방 벽 바로 너머 후보는 버리고 다음 후보, 문이 기준 쪽인 방 안은 허용, `Detour` 1.5) | WP2 |
| `Invariants` | 계측기가 일부러 만든 NaN·맵 밖(바깥 마름모)·장애물 안·멈춘 적을 센다 | WP2 |
| `Combat` | `DamageMath` — 기획 4.2 예(오라+함성 = ×1.55, 반올림 마지막, 방어 후 최소 1, 치명), `damage_pct` 한 번만, 발사 시점 고정, 시간 배율 제외 대상, 등급 배율, 피격 무적, `--god`, 승리 대기 중 주인공 피해 무시, 입장 중 적만 있는 월드에서 매직 미사일이 쏘지 않음·장판 위를 지나도 HP 그대로, **투사체 `on_end` 장판(맞음·사거리 끝·장애물)**, 신호(`WeaponFired` 발동당 하나, 피격 무적 중 `HeroHurt` 없음) | WP3 |
| `Weapons` | `WeaponStats.Resolve`(count+projectile_count, 쿨 상한 0.6/마력 폭주 0.8, **damage 는 damage_pct 와 무관**, `null` = 상시), 조준 5종, 패턴별 발사 결과(발 수·퍼짐각·궤도 위치·접선 `Vel`), 관통·튕김이 같은 적을 두 번 안 때림, 적별 타격 간격 | WP3 |
| `Progression` | 경험치 곡선(1→5, 2→15, 19→185, 20→215, 40→825 — v0.8 곡선, 6.10), 레벨업 후보(가중치·칸 참·초반 보장·채움·3장 미만), 재추첨 수, 상자(진화 우선·중간 보스 3회·강화 없으면 금화), 레벨업 밀어내기(반경 150, 80px). **v0.6 직업**: 주인공 만들기(기본 능력치 → 직업 덮어쓰기 → 특성 더하기 — 합성 직업 둘로 `max_hp`·`cooldown_pct` 값), 시작 무기 = 직업 것, `classes` 가 다른 직업의 무기는 후보에 안 나옴, `requires` 가 스테이지·직업 밖인 무기는 후보에 안 나옴, 특성은 슬롯을 쓰지 않음. **v0.6.1**: 특성 = `trait` 패시브(1레벨 `per_level` 이 능력치에 더해짐, 레벨업·상자 후보에 안 나옴), 특성 둘을 단 합성 직업, 패시브·진화 `classes` 거르기. **v0.7 문 보상·축복·짐**: 보상 물체 줍기 → 종류별(마법서 = 무기 카드만·성소 = 축복 카드만으로 `RewardOffer` 의 `Source`, 보물 상자 = 정확히 레벨업 1회 + 금화 × `gold_scale`, 물약 = 체력 전부), `RewardAvailable`(무기 칸이 차고 모두 만렙이면 마법서 거짓, 축복 모두 최대면 성소 거짓, 체력 70% 이상이면 물약 거짓), 재추첨 수를 레벨업과 나눠 씀, 건너뛰기 금화, 대기 순서 레벨업 → 상자 → 보상, 축복은 패시브 칸을 안 쓰고 능력치에 더해짐·레벨업·상자 후보에 안 나옴, `RoomCleared` 다음 틱 보석·금화가 끌어당겨짐·보스 `RoomCleared` 면 체력 전부, `IHeroCarry` 왕복(Capture → 새 월드 Restore → 능력치·칸·레벨·체력·재추첨 수가 같음, 진화 무기 포함). **v0.7.1**: `IHeroCarry` 가 칸 번호를 지킴(무기 둘을 칸 0·2 에 둔 빌드 → 새 월드에서도 0·2, 두 방 뒤 `RunStats.DamageByWeapon[칸]` 이 그 무기 피해의 합), 대기가 남은 월드에서 `Capture` 는 예외, `SpawnPickup(Reward: r)` 의 획득물이 `GatesExit`, **0장 보상**(문 연 뒤 무기 칸이 차고 모두 Lv8 → 마법서 줍기 = 금화 25·`PendingRewards` 0, 축복 모두 최대 → 성소 줍기 = 금화 25), 체력 가득 + 완전 회복 물약 → 집힘, `ResetCombat`·주인공 만들기가 `RunStats` 를 안 건드림 | WP3 |
| `Enemies` | **전수 연기 시험**(6.13), 점화 중 죽으면 폭발 없음, 분열 3마리 일반 등급·튕김 80px(장애물에서 멈춤)·0.3s 대기, 대장 죽음 → **직속 호위와 해당 대장의 호령으로 돌격 중인 해골** 공포 1.5s, 나머지 주변 해골 공포 없음, **`panic_on_ally_death`(반경 150 안 같은 종 죽음 → 0.8s 도망, 1.5s 안에 다시 안 겁먹음, 정예는 안 겁먹음, `Collapse`·`Culled` 로는 안 겁먹음)**, `escort` 대형 120·풀림 250·출처별 호위 수(이벤트 값 / 기본 8 / 구간 0), 행진 직진 시간 뒤 보통 행동(`toward`·`toward_entry`), `kite` 거리 띠·물러날 수 없으면 제자리 사격, `shoot_projectile` 가리면 안 쏨, **시야 조건(v0.5): 또렷이 보이지 않는 궁수는 쏘지 않고 다가옴(시야 막힘 벽 뒤·R − 40 밖·화면 위아래 밖 세 경우), 보이게 되면 그 틱부터 쏨, 돌진은 또렷이 보일 때만 시작·돌진 중 안 보여도 안 끊김, 보스 패턴·근접·자폭은 시야 무관**. v0.5.1 — 시야 조건이 판정을 바꾸는지 드러나게 짠다: 벽 뒤 경우는 **시야만 막는 `L` 줄**(걷기·투사체는 트임) 뒤에 궁수·돌진 적을 둔다(`X` 벽이면 `ProjectileLineClear`·`HasClearLine` 이 먼저 막아 `SeenClearly` 를 빼먹어도 통과한다). R − 40 밖 경우는 `TestWorldBuilder` 로 빛 반경을 띠 최대 + 20 쯤으로 낮춘다(13.5-15 를 거치지 않음). 화면 위 경우는 몸 위 끝이 화면 안쪽 16px 밖이고 발은 안인 자리. **각 시험은 같은 배치에서 시야를 끈 월드(`Enabled = false`)로 쏘거나 돌진하는지 대조군을 같이 본다**. **떨림(R29)**: 주인공 바로 위에 궁수를 두고 ① 주인공이 위로 다가갈 때 ② 멈춰 있을 때 10초 동안 `kite` 상태(다가감·물러남·쏨) 전환 수 ≤ 6, ③ 주인공이 아래로 물러날 때 궁수가 따라옴, 위쪽 궁수가 그 자리에서 쏨(위쪽 한계가 띠 최소보다 작아도). **자폭 점화 중 `ForceShown`**, 생성 때 `BodyTop`·`TouchReach`(사거리 여분 + 10 이 16 을 넘는 합성 근접 적). **중간 보스(v0.5.3)**: `clear_sight` 패턴은 `L` 줄 뒤(대조군: 시야 끈 월드에서는 시작)·R − 40 밖에서 시작하지 않고 조건 없는 패턴(사방 산성 분출)은 시작함, 시작 뒤 이벤트 프레임 전에 주인공을 `L` 줄 뒤로 옮기면 투사체 0·쿨은 씀(`shoot_projectile` 도 같은 시험), `clear_sight` 패턴 투사체의 `SightGated` 가 참, `rank: miniboss` 의 `kite` 가 `L` 줄 뒤에서 다가옴(시야 끈 대조군은 멈추고 쏨), 클립 없는 `trigger: cooldown` 동작이 그 틱의 이동 의도를 막지 않음(걷는 중 2s 마다 장판), 중간 보스 `split_on_death` → 머드맨 3 일반 등급·`Source = Split`·같은 틱 `EnemyKilled` 하나·히트 스톱 5틱, `Collapse` 면 분열 없음, `BossBars` 가 등장 순서·죽으면 빠짐(최종 보스는 `Final`). **함성 대상(결정 C)**: `buff_area` 를 쓰는 `rank: miniboss` 적이 자기 자신과 반경 안 다른 중간 보스·보스에게 버프를 걸지 않음, 오버로드 정예 함성 반경 안 도살자의 식칼 피해가 35 그대로(`DamageMath` 까지 통과한 값), 돌진 예고·시간, `ground_hazard` 동시 20 상한, `war_cry` 겹치지 않음(큰 값 하나), 버프 면역(`slow`), `phase_through` 경계만 막힘·`alpha_over`, `heavy_strike` 넉백, `summon` 상한 30·절대 상한 360, 보스 페이즈 50% 1회·패턴 덮어쓰기·쿨다운이 같은 패턴에 남음·`voice` 신호, 패턴 `actions` 두 개가 같은 프레임, 접두사 합치기·제외 조건, `attack_cooldown_pct` 가 모든 능력 쿨에, 승리 때 `Collapse`(분열·폭발·드롭 없음) | WP4 |
| `Director` | 누적기(무리 1~3, `spawn_group`, 최대 수에서 3 고정), 생성 위치가 생성 띠 안·걸을 수 있음·여유 거리(v0.5 의 "보이지 않음" 조건은 v0.5.1 에서 뺌 — 6.12), 12번 실패 → 먼 입구, **마름모 모서리 주인공에서 입구 대체 비율 기록**(R23), 상한 300/360 과 출처별 막는 순서·지우는 순서(`Culled` 는 보상·시체 없음), 포위 고리 반경 줄이기·생략(마름모 밖 자리, v0.6: 벽 너머 방 안 자리 — 길 거리 > 직선 × 1.5), 강한 적은 한 번에 하나(처치 후 15초 간격, 방마다 종류별 최대 한 번), `--start-at` 이 지난 이벤트 건너뜀·**지난 `light_change` 는 차례로 적용**(12:00 시작 스테이지 2 의 `World.Lighting` = 처음부터 돈 판의 12:00 값 — v0.7: `--room 2:11` 의 보스 방 = 처음부터 돈 판의 그 방)·보스 시각 이후면 보스 바로(v0.7: 방 시계 판, 9절), **생성 수**: 상한 무한·처치 없음 월드에서 구간마다 `floor(초당 × 구간 길이)` ± 3, **중간 보스 이벤트(v0.5.3)**: 앞 중간 보스가 살아 있어도 다음 `miniboss` 가 제 시각에 나옴, 13.5-18 검사기가 고장 난 작은 스테이지 셋(간격 1:30, 중간 보스 구간이 앞보다 큼, 같은 묶음 중간 보스 둘)에서 경고 하나씩·실제 두 스테이지에서 경고 0. **v0.7 방**: 감독이 `World.DifficultyMinutes` 로 구간·배율을 고름(방 시계 0:30·t 시작 3:30 → 4:00 구간), `SpawningOpen` 이 거짓이면 누적기·이벤트가 멈춤(유예·정리·정예 방 2:30), 생존 끝에 남은 방 이벤트 버림, 정리 중 분열은 나옴, `max_alive × AreaScale`(0.65 → 200 이 130), 정예 판정 = t 시작 ≥ 2:00 인 일반 방에서 방 시계 0:30 한 번(정예·보스 방에서는 없음), 이벤트 `entry:` 가 들어온 문이면 맞은편 문(행진 목표 문도), 위치 후보가 없는 일반 생성은 들어온 문을 빼고 가장 먼 문, 방 시작 때 지난 `light_change` 다시 적용(액트 2 10번 방 1:30 의 어둠 0.7 이 11번 보스 방에 있음), 방 문구 `대성당 — n` 을 `Banner` 에, 방 없는 월드(`Room == null`)는 v0.6 그대로. 13.5-18 방 판(정예 방 사이 일반 방 0 → 경고)·13.5-23 ⑤(방 밖 이벤트·정예 방 2:30 밖 이벤트 → 오류, 바꾼 문 겹침 → 경고). **v0.7.1**: 정예 방 방 시계 2:00(중간 보스가 1:00 넘게 삶)에도 감독이 그 정예 방 구간(5:00–6:00 줄)을 쓰고 다음 구간의 새 종이 안 나옴, 13.5-18 이 정예 방 전체 `[t 시작, to)` 에 걸친 구간을 봄(정예 방 가운데서 구간이 커지는 고장 스테이지 → 경고), 13.5-23 ⑤ 고장 픽스처(정예 방 `miniboss` 이벤트 적 ≠ `rooms[].miniboss` → 오류, `miniboss` 이벤트 둘 → 오류, 서로 바꾼 뒤 행진 시작 문 = 목표 문 → 오류, 풀의 맵 하나에만 있는 기준점을 `toward` 로 → 오류, 방 맵 둘인 액트의 점 빛 `[tx,ty]` → 오류), 감독이 `toward_entry` 를 `RemapEntry` 로 바꿈(들어온 문 `gate_se` 인 방의 6:30 행진이 `gate_nw` → `gate_se` 로 가로지름). **v0.8.1**: 행진은 `RemapMarch`, 13.5-23 ⑤ 고장 픽스처에 "바꾼 뒤 시작 문 = 들어온 문"(맞은편 문이 없는 합성 맵) → 오류, 실제 두 액트(원판·거울판, 들어올 수 있는 문마다) 오류 0 | WP4 |
| `Audio` | `SoundMixer`: 전체 24·같은 소리 3·최소 간격 0.05·몬스터 맞음 0.08s 한 번·죽음 4·같은 종 0.1s·보석 0.06s, 자리가 없으면 새 소리를 버리고 높은 우선순위가 먼저 자리를 얻음, **자리는 길이 색인의 끝 틱에 빔(높낮이 배율 반영)**, 화면 밖 버림(분류별), 좌우 값, 같은 입력 같은 결과, **같은 신호 열 → 무음과 소리 켬의 `AUDIO` 수가 같음**. 연결 표 검사기(없는 대상·없는 소리·없는 분류 → 오류, 소리 없는 그림 묶음 → 경고). **`Sim/` 소스 파일이 `Core.Audio` 를 참조하지 않음**(저장소 소스 문자열 검사) | WP8 |
| `Art` | 아틀라스 메타·PNG 대조 검사기(자원 있을 때만), PNG IHDR 읽기 | WP5 |
| `Dev`·`Save` | `DevOptions` 파싱(값 형식, 여러 캡처 시각, 오류 메시지, 개발 옵션이면 저장 안 읽음·기본 무음 판정 — **`--reveal`·`--god`·`--level`·`--weapons`·`--passives` 하나만 줘도 개발 옵션**(v0.5.1), `--sound`/`--mute`, `--preview fog`), `StateHasher` 가 같은 상태에 같은 값·가 본 칸 집합만 다르면 다른 값, 저장 직렬화·버전(음량 넷 포함). **v0.6**: `--hero`(개발 옵션 판정, 없는 ID·꺼진 직업), `--autoplay-visit rooms`(`--autoplay` 없으면 오류), 저장 기록 스테이지 × 직업·`last_hero`. **v0.6.1 저장 왕복**: 합성 직업 둘(`a`·`b`)로 같은 스테이지 `RecordResult` → 다시 읽어 `BestRecord(stage, a)`·`(stage, b)` 가 따로 남음, `SetLastHero` → `LastHero` 왕복. **v0.7**: `--room 1:9`·`--room` 범위 밖(64)·`--room` 과 `--stage` 같이(64)·`--map` 이 미리보기 밖(64)·`--start-at` 이 방 생존 이상(64), `--room`·`--map` 이 개발 옵션, 기록 비교(더 깊음 → 새 기록, 같은 깊이 승리 둘 → 짧은 시간, 얕은 승리 없음·같은 깊이 패배 → 그대로), `RunDepth` 사전순, `StateHasher` 가 판 흐름·방 상태만 다르면 다른 값. **v0.7.1**(합성 액트): `--room 1:9 --start-at 03:10`(보스 방) 통과·`--room 1:5 --start-at 02:40`(정예 방 2:30 넘음) 오류(64)·일반 방 생존 길이와 같은 시각 오류, `slice` 판의 없는 번호 `--room 1:5` 오류, 기록 비교 키 **(깊이, 승리, −시간)**(같은 깊이 패배 → 승리 = 새 기록, 같은 깊이 승리 → 패배 = 그대로, 둘 다 승리 → 짧은 시간), **저장 읽기**(v0.6 모양 픽스처 — `unlocked`·`best_depth` 없음 → 예외 없음·금화·설정 유지·기록 없음, 기록 한 줄 깨짐 → 그 줄만 버림, 더 높은 `version` → 읽기 전용(저장해도 파일 바이트 그대로), 방 수가 줄어든 데이터(`rooms_hash` 다름)로 옛 기록 읽기 → 예외 없음·깊이만 비움·새 승리가 기록됨), `StateHasher.Room` 은 `RunStats`·판 흐름만 다르면 같은 값·`Run` 은 다른 값 | WP7 |
| `Sim` | **결정성**: 같은 씨앗·자동 조작으로 30초(기본) / 3분(`Scenario`) 두 번의 상태 해시 열이 같다. **묶음 독립성**: `TickAccumulator` 로 프레임당 1틱 / 4틱으로 묶어 `StageStepper` 를 돌려도 해시 열이 같다(레벨업 오버레이 흉내 포함). **표시 이벤트 켬/끔**(`Presentation.Enabled`)과 상관없이 해시 같음. **시야(v0.5)**: 같은 씨앗 두 번의 가 본 칸 수 열이 같음, `Sim/Autoplay/` 소스가 `Visibility` 를 참조하지 않음(소스 문자열 검사 — 봇은 안개 무시). **묶음(v0.6)**: `Sim/` 소스가 `ContentAvailability`·`AssetManifest` 를 참조하지 않음(소스 문자열 검사 — 시뮬레이션은 묶음을 모름), 같은 씨앗을 `World(…, heroClass)` 의 합성 직업 둘로 돌리면 해시가 다르고 같은 직업이면 같음. **할당**: 정상 상태 틱 1,000번 동안 증가 0(방 이동은 틱 밖이라 세지 않음). `Scenario`: **액트 1 실행**(v0.7 — `RunSession` 으로 1번 방부터 액트 끝까지, 자동 조작 + `--god`. 단계 1 = 일반 방 여섯, 예외 없음, 불변식 기준 통과 — 공정성 열 포함, `DOOR_SKIP` 0, 같은 씨앗 두 번의 해시 열·`RoomRecord` 목록이 같음. v0.6 의 "`stage_cathedral` 10분"). **v0.7.1 방 틱 상한**: 시나리오는 방마다 방 시계 상한(일반 방 = 생존 길이 + `cleanup_limit` + 60s, 정예 방 = `elite_spawn_cap` + `cleanup_limit` + 60s, 보스 방 = 10:00 — 시나리오 상수)과 `Reward`·`Doors` 단계 상한(각 `autoplay_door_skip` + 10s)을 두고, 넘으면 그 액트·방 번호·단계를 적고 실패한다(시간 초과만으로 끝나 원인을 모르는 일이 없게). `REWARD_STALL` 0. **판 전체**(v0.7.1, 단계 3 완료 기준 — `[Trait("Long")]` 로 따로 돈다): `RunSession` + `AutoplayPolicy` + `--god`, 실제 `Data/`, 씨앗 2개, 액트 1 첫 방부터 판 끝까지(계단 → 액트 2). 기준: 예외 없음, `DOOR_SKIP`·`REWARD_STALL` 0, 공정성 세 열 0, 계단 앞뒤 `RoomRecord.Level` 이 이어짐, 액트 2 첫 방 보상이 `first_room`(보물 상자), 같은 씨앗 두 번의 `RoomRecord` 목록·판 해시 열이 같음. **공정성 합성 맵**(v0.5.1, `Scenario`): 안쪽 `L`·`X` 벽과 문 틈이 있는 `TestDefs` 합성 맵 + 궁수·돌진·자폭·근접 섞은 구간표로 자동 조작 + `--god` 3분, 공정성 세 열 0·`kite_switches` 기준(아래). `Perf`: 4.9 표 | WP4 |

| 프로젝트 `DiabloAssetImporter.Tests` | 무엇을 | 담당 |
|---|---|---|
| `Formats` | 시험 인코더로 만든 CL2: 그룹/평면 판별(그룹 머리가 평면 표로도 읽히는 경우), RLE 세 종류, 32줄 건너뛰기 표로 폭 추정(표 `width` 와 다르면 종료 코드 4 경로), 줄이 넘어가는 런. 레벨 CEL 조각 여섯 종류(삼각형 패딩 앞/뒤), MIN 뒤집기, TIL 펴기(0 기반), SOL 세 비트 대조(`sol & 7` → 8글자, v0.5 — 다른 비트·함정 128 무시, SOL 13 → `x`·15 → `X`·159/175/191 → `X`), TRN → PAL 순서, 색인 0 → 그림자 알파(값이 없는 표는 검정 그대로), WAV 8비트 → 16비트 값·머리·소리 색인 값 | WP0 |
| `Bake` | 잘라 묶기: 겹침 없음·페이지 안·순서 고정·빈 프레임·**그림자만 있는 줄이 사각형 안에 남음(알파 > 0 기준)**·페이지 넘침 → 다음 페이지, 변종끼리 메타 같음, 마법 16파일 → 방향, `arrows` 프레임 → 방향, 아이콘 겹침, 아레나 바닥 조각 경계·이름 = `ArenaArt.FloorChunks`·기둥 중복 제거, **`IsoMath` 로 놓은 기둥 아래 줄과 구운 바닥 마름모가 같은 줄에서 맞닿음(1px 틈·겹침 없음)**, 성질 대조(표 ≠ SOL → 실패, `sol_known_diffs` 면 통과, **시야 비트만 다른 칸도 실패**) | WP0 |
| `Pipeline` | 시험이 만든 작은 MPQ(War3Net 으로 생성)로 전체 실행: 두 번 = manifest 같음, **`--jobs 1` = `--jobs 8`**, 캐시 적중 결과 = 새로 만든 결과, `--force`, **표에 있는데 원본에 없는 항목 → 종료 코드 3·manifest 없음·없는 목록 전부 보고**, 원본에 표 밖 파일이 많아도 성공, `d1/` 밖 파일 안 건드림, 원본 MPQ 파일 바이트·시각 그대로, **다른 현재 폴더에서 실행해도 저장소 뿌리 기준 `--out`**, 저장소 안 무시되지 않는 `--out` 거절.
  **묶음(v0.6)**: 시험 표에 `bundle` 항목을 넣고 ① 묶음 MPQ 없음 → 그 항목 없음·`skipped_bundles` 기록·종료 코드 0 ② `--skip-bundles hellfire` → 같은 결과 ③ (v0.6.1) 묶음 MPQ 는 있는데 파일 없음 → 그 묶음 전체 건너뜀(`판 다름: <목록>`)·기본 항목 그대로·종료 코드 0·끝 보고 `경고:` 줄, 같은 MPQ 를 `--hellfire` 로 직접 주면 3 ④ 같은 이름이 diabdat·묶음 MPQ 에 있으면 diabdat 바이트 ⑤ `prefer` 묶음이 있으면 그 바이트, 없으면 다음 순서 ⑥ 묶음을 켰다 끈 두 실행에서 기본 항목 출력 바이트 같음 ⑦ `--hellfire` 기본 = `--diabdat` 폴더(대문자 파일 이름도 찾음)
  ⑧ (v0.6.1) 깨진 묶음 MPQ(머리를 망친 파일) → `열 수 없음` 건너뜀·종료 코드 0, `--hellfire` 직접 지정이면 2 ⑨ (v0.6.1) 합성 `l5` 타일셋 항목 `bundle: hellfire` + 그것을 쓰는 합성 맵 → 묶음 건너뜀이면 그 맵 그림 없음·기본 맵 그림 그대로, 그 manifest 로 시작 검사 시험(WP7)이 꺼짐 1·오류 0
  ⑩ (v0.6.1) 파일 줄 `sources`: diabdat TRN + 묶음 CL2 출력 → 두 이름 정렬. **`audit` DUN 대조**: 시험 인코더로 만든 합성 DUN(우리 배열을 4×4 그대로 담은 것 → 4, 바닥만·벽 모서리 하나만 같은 것 → 0). **실제 표 전체 경우**: 실제 `Table/*.json` 이 펼치는 모든 원본 경로에 합성 파일(프레임 수는 정의 JSON 값, TRN 256바이트, TIL 은 쓰는 메가타일 번호보다 크게)을 넣은 MPQ + 실제 `Data/maps`·`tilesets` 로 종료 코드 0, 만든 이름 = 13.5-10 이름 목록. 합성 MPQ 는 War3Net 이 쓸 수 있는 범위에서 원본과 같은 플래그(암호화·파일 이름 키 fix key·PKWARE implode)로 만든다 — 못 쓰는 플래그(파형 압축 등)는 "실제 원본 실행에서만 확인"(WP0 완료 기준).<br>**AI 확대(v0.8 — v0.8.1 에 나눔, 1.4 "AI 확대 — 시험")**: 가짜 실행 파일 `tests/FakeUpscaler`(시험이 빌드)로 `Process` 경로 전체(인자·`-m`·종료 코드·진행 없음·`-t 128` 다시·결과 파일 없음·크기 틀림·0xC0000135 → `Vulkan 런타임 없음`·묶음 나누기, 시험이 허용 해시를 주입), `IUpscaler` 가짜로 처리 ①~⑦·세 단계·`--jobs 1` = `--jobs 8`·일부 중간 캐시 적중 + 실패 → 전부 원본·다음 실행이 남은 판만·맵 알파 점 확대·몬스터 알파 프레임마다 한 번(변종 사각형 같음), Vulkan 런타임이 없다고 꾸민 실행 → 띄우지 않고 6 | WP0 |
| `RealMpq`(선택) | 환경 변수 `DDR_DIABDAT` 가 있을 때만 돈다(없으면 건너뜀 표시): 표의 원본 항목이 모두 열리고 머리(CL2 그룹 수·WAV RIFF·SOL 크기)가 맞음, 출력은 임시 폴더. 원본 바이트는 시험 출력에 남기지 않는다. **v0.6.1**: `DDR_HELLFIRE_DIR`(묶음 MPQ 폴더)가 있으면 묶음마다 대표 항목(`plrgfx\monk\mlt\mltas.cl2`, `sfx\monk\monk69.wav` — hfmonk·hfvoice 둘 다, `nlevels\l5data\l5.sol`, `music\dlvle.wav`, `monsters\nkr\nkrn.cl2` 등)이 War3Net 으로 열리고 머리가 맞음 — MVP 표에 묶음 항목이 없어 WP9·WP10 전까지 아무도 실제 묶음 항목을 읽지 않는 빈틈을 메움 | WP0 |

- **v0.8 시험**(WP1f — 거울판·(맵, 방향) 뽑기·출구 둘·덤 보상·보상 자리·층·짐 왕복·계단 저장 왕복과 판 해시·`--start-at` 상한·입장 이벤트·방 이벤트 자리·짝 표·새 보상 정의·AI 확대 메타 모양)는 11.1 WP1f 완료 기준에 적었다. 각 폴더(`Run`·`Map`·`Data`·`Assets`·`Save`)에 들어간다.
- 도구 시험의 바이트 픽스처는 **시험 코드의 인코더**(CL2·CEL·MIN·TIL·SOL·WAV 를 쓰는 작은 함수)가 만든다. 원본에서 잘라 낸 바이트를 저장소에 넣지 않는다(R24).

- 부품·시스템 테스트는 `TestWorldBuilder`(WP1 제공, WP1b 갱신: 코드로 만든 작은 타일셋·맵·정의, 전수 공간 질의, 직선 내비)로 만든다. 실제 데이터에 기대는 테스트와 분리한다.
- **불변식 계측 `InvariantChecker`**(Core, WP2): WP2 가 `SpatialRebuild` 안에서 60틱(1초)마다 부른다 — `nan`(유한하지 않은 위치), `out_of_map`(입장 중이 아닌데 바깥 마름모 밖), `in_obstacle`(통과·입장 중이 아닌데 걷기 막힘 도형 부호 거리 < −2px),
  `stuck`(입장·공포·기절·`Hold`·독점 행동이 아니고 주인공까지 거리 > 공격 사거리 + 32 인데 3초 동안 8px 미만 이동), `over_cap`(상한 초과).
  기준: `nan = out_of_map = over_cap = 0`, `in_obstacle` 이 같은 적에서 1초 넘게 이어지지 않음, `stuck` 최댓값 ≤ 살아 있는 적의 2%. 시나리오 시험은 늘 켜고, 게임은 `--check`(`RunOptions.Check`)로 켠다.
- **공정성 열**(v0.5.1, 기획 10.7 공정성 1~5 — 부품마다 단위 시험만으로는 새 부품·접두사·소환 경로에서 깨져도 못 잡는다). `World.Fairness`(계약 WP1c, 누적 수)를 쓰는 곳이 세고 `InvariantChecker` 가 열로 낸다. 기준은 셋 다 **0**.
  - `unseen_shots`: 적 진영 투사체를 만드는 순간(`ICombatSpawner` 한 곳, WP3) 쏜 적이 보스·중간 보스가 아니거나 **`SightGated` 인 발사**이고(v0.5.3 — `clear_sight` 패턴, 기획 10.7 "세지 않는 것" 의 예외), `IsClearlyVisible(발, BodyTop)` 이 거짓. 중간 보스와 보스는 방 전체를 보므로 화면 밖(`InView` 거짓)에서 쐈을 때만 센다(2026-12-26).
    발사 프레임에 다시 보는 규칙(6.6)이 있어 기준 0 이 지켜진다.
  - `unseen_charges`: 돌진(`charge`)을 시작하는 순간(WP4) 같은 조건.
  - `hidden_hits`: `DamageResolve`(WP3)가 주인공 피해를 적용할 때(`--god`·피격 무적으로 피해를 버리기 전에 센다 — `--god` 시나리오에서도 셈) 원인이 적 본체(근접·자폭·돌진 — 적 투사체·장판·예고 패턴은 뺌)이고 보스·중간 보스가 아니며 그 순간 `FogMath.EnemyAlpha`(틱 값) = 0.
    자폭은 점화 중 `ForceShown` 이라 폭발 순간 1 이다 — 점화를 시야 밖에서 시작해도 번쩍임이 보이므로 맞다.
  - `kite_switches`: `kite` 상태 전환 수(6.6). 기준은 살아 있는 `kite` 적 하나당 초당 ≤ 1(떨림이면 수십). 10.2 "안개 흐름" 실행의 `--log-ticks` 에서도 숫자로 본다.
  - 2026-12-26: `cathedral_arena` 의 안쪽 방을 걷어 내 실제 맵에는 `room_*` 기준점이 없다. 아래 방 들르기 실행은 합성 시험 맵(`TestDefs.RoomMapExample`)으로 `Stage1ScenarioTests` 가 대신한다.
  - v0.6: 스테이지 1 에 안쪽 방이 생겨 실제 맵에서도 벽 가림이 생긴다(기획 10.7). `stage_cathedral` 10분(v0.7: 액트 1 실행) `Scenario` 를 **방 들르기 자동 조작**(`AutoplayPolicy` 의 rooms 모드 = `--autoplay-visit rooms`)으로 한 번 더 돌려 세 열 0 을 본다. 창살 너머 원거리 적 시나리오 하나(궁수를 창살 방 안에 두고 주인공이 창살 앞 — 쏘고 `unseen_shots` 0, 주인공 투사체도 창살을 지나 맞음).
    **v0.6.1 — 빈 통과 막기**: 세 열 0 이 "벽 가림 경우가 생기지 않아서" 나온 것이 아님을 같이 본다. ① 그 실행에서 정책의 `RoomStats` 가 **모든 `room_*` 를 2번 이상**(넘김 수·방 안 시간·받은 피해는 따로 보고), ② `InvariantChecker` 의 새 열 `occluded`(60틱마다 표본: 입장 중이 아닌 일반 적(보스·중간 보스 아님) 중 주인공에서 시야 반경 R 안인데 `Visibility.IsVisible` 이 거짓인 적 수, 합계) **> 0** — 실제로 벽 너머 적이 있었다는 증거. 둘 중 하나라도 못 미치면 통과가 아니다.
    **v0.7**: "`stage_cathedral` 10분" 은 **액트 1 실행**(`RunSession`, 기획 10.7)이다. ① 의 "2번 이상" 은 판 전체에서 **그 판이 쓴 맵마다** 센다(같은 맵을 여러 방이 쓰면 합침 — 단계 1 은 `cathedral_arena` 하나라 여섯 방의 합), 공정성 세 열·`occluded` 는 `RunState.Fairness`·방마다 열의 합이다.
    방 하나가 1~2분이라 한 방 안에서 모든 기준점을 두 번 못 돌 수 있다 — 그래서 합친다. 단계 2 이후 작은 방 맵은 문 하나인 방이 없어 기준점이 구역뿐이다.
  - 이 열은 액트 1 실행 `Scenario`(v0.7 — v0.6 의 `stage_cathedral` 10분), 공정성 합성 맵 3분 `Scenario`(`Sim` 행), 10.2 "길찾기" 실행에 들어간다. 합성 맵에는 `L` 벽 모서리 + 자폭 적 배치를 넣어 `hidden_hits` 가 그 경우를 실제로 잡는지 확인한다(점화 중 `ForceShown` 을 쓰지 않는 시험 전용 자폭 부품으로 바꿔 등록하면 > 0).

### 10.2 실행 캡처로 확인하는 것 (게임 실행, 검증 담당 — 자원이 있어야 한다)

결과는 행마다 **확인 / 문제 / 판정 못 함** 셋 중 하나로 적는다. "빌드 통과" 와 "화면 확인" 을 따로 적는다. 소리는 캡처로 확인할 수 없으므로 `AUDIO` 로그 수로만 보고, 귀로 들은 확인은 "판정 못 함" 으로 둔다.
캡처·로그·견본은 **저장소 밖**(스크래치)에만 둔다 — 원작 그림이 찍힌다(R24). `docs/media` 에도 원작 그림이 든 캡처를 넣지 않는다.

| 확인 | 명령 핵심 | 통과 = |
|---|---|---|
| 사용자 화면·데이터·스피커 보호 | 아래 모든 실행 | 실행 전후 사용자 `save.json` 수정 시각 같음, 포그라운드 창(`GetForegroundWindow`, 검증 쪽 PowerShell 에서 읽기만) 같음, 로그 `AUDIO device="No Output"` 과 `AUDIO muted=true`(`--sound` 행은 `muted=false`) |
| 자원 없음 안내 | `dotnet build -p:DdrAssetDir=<빈 폴더> -p:SkipAssetCheck=true -o <임시>` 로 만든 exe 로 `--autoplay --quit-after 5` | 종료 코드 5, 로그에 없는 파일 목록과 가져오기 명령 |
| 자원 없음 안내 화면 | 같은 exe 로 `--capture-at 1 --quit-after 2`(`--autoplay` 없음) | 종료 코드 5, 캡처에 한글 문장(무엇이 없는지)과 가져오기 명령 한 줄이 보임(네모 없음) |
| 타이틀 | `--autoplay --capture-at 1` | 로고 애니메이션·메뉴·한글이 보임(네모 없음) |
| 그림 규칙 | `--preview enemies`, `--preview sprites` | 걷는 방향이 칸의 방향과 맞음(8방향, 등각 대각선), 발 기준점 십자가 발바닥 ±4px, 그림자가 반투명, 같은 스테이지 적끼리 구별됨(변종 색) |
| 타일 아레나 | `--preview tiles` + `--stage stage_cathedral --capture-at 3` | 벽·아치·기둥이 원작처럼 맞물림, 성질 겹침이 벽 줄·기둥 칸과 맞음, 바닥 조각 경계에 틈 없음, 마름모 밖은 어둠 |
| 벽 가림·정렬 | `--room 1:1 --autoplay --god --capture-at 5,10,15,20` (자동 조작이 기둥 둘레를 지남) | 기둥 뒤 주인공 위 벽이 반투명, 주인공보다 앞이고 빛 반경 안인 벽·앞 턱도 반투명(뒤쪽 벽은 불투명), 기둥 앞 유닛이 기둥 위에 그려짐, 기둥 오른쪽 아래에 붙은 유닛이 벽 뒤로 들어가지 않음 |
| 뒷벽·앞 턱·아치 | `--room 1:4 --start-at 00:30 --autoplay --god --capture-at 10,30,60`(v0.7 — 옛 4:00 = 4번 방 t 3:30 + 0:30. 무리가 뒷벽을 타고 돎) + `--debug-nav entries` | **뒷벽에 붙어 선 적의 무기·팔이 다음 벽 칸에 잘리지 않음**, 앞둘레 턱이 그 앞 유닛을 덮음(주인공이면 반투명), 아치 문 아래 유닛은 아치 앞면에 덮이고 문 앞 칸 유닛은 아치 위에 그려짐, 뒤쪽 문으로 들어오는 적이 뒷벽 위에 떠 보이지 않음 |
| 예고·빛 | `--room 1:6 --start-at 01:00 --autoplay --god --capture-at 5,15`(v0.7 — 옛 7:00) | 벽 뒤쪽에 생긴 예고의 테두리가 벽 위로 보임(7층), `unit_min_light` 0.6(두 스테이지 모두)으로 시야 안 가장자리 적의 몸통·시체·보석이 보이고 바닥은 어두움 |
| 안개 고정 장면 (v0.5.1) | `--preview fog --map cathedral_arena --capture <png> --capture-at 1,2,3,4,5,6`(v0.7: `--stage` 대신 `--map`) 과 같은 명령에 `--reveal` 을 더한 실행(장면 ①~⑥, 9절) | 그림과 `FOG` 줄·`_light.png` 를 같이 본다. ① **보이는 뒷벽 윗부분이 검게도 어둡게도 잘리지 않음**: `_light.png` 에서 그 벽 그림 자리의 빛 값 = `--reveal` 실행의 같은 자리 값(±2/255 — 벽이 시야 원 R − 40 안이면 V = 1 이라 같아야 한다. 벽 그림 색과 무관) ② 문 틈 밖 입장 중 궁수는 보이고 둘레 벽 뒤 맵 밖 적은 안 보임(`enemies_hidden` = 1) ③ 기둥(`x`) 뒤 적이 보임 ④ 머리가 R 에 걸친 적이 검게 잘리지 않음, 흐림 띠 적 둘레에 **밝은 바닥 실루엣이 없음**(`_light.png` 에서 그 적 모양 안 값 ≤ 둘레 땅 + 안개 알파 × (m − 둘레) + 2/255), 닿은 거리 안 적은 시야와 상관없이 보임 ⑤ **앞 턱 바깥 줄·모서리가 검게 잘리지 않음**(바깥 줄 그림 자리 빛 값 = `--reveal` 실행의 같은 자리 값, ±2/255) ⑥ **어두운 그림 픽셀도 하한**: `_light.png` 에서 적·시체·보석 모양 안 값 ≥ m(0.6, −2/255) — 그림의 어두운 픽셀 자리 포함. `--reveal` 캡처는 안개 없음·`enemies_hidden=0`, 두 실행의 `FOG` 줄 `in_sight`·`explored` 같음 |
| 안개 흐름 (v0.5.1) | `--room 1:1 --autoplay --god --seed 7 --check --log-ticks <csv> --capture-at 1,20,60`(v0.7 — 1번 방 1:00 안) 과 같은 명령에 `--reveal` 을 더한 실행 + `--debug-nav sight` 한 장 | 1초: 방 가운데 원만 보이고 둘레가 검정. 20·60초: 지나온 자리가 흐린 기억(바닥·벽만, 적·시체·보석 없음), 보이는 곳 경계가 칸 계단 없이 부드러움, 예고·적 투사체·적 장판이 안개 위에 보임. 숨김이 맞는지는 그림 대신 `FOG` 줄로 대조(그린 적 + 숨긴 적 = `--reveal` 실행의 그린 적). `--log-ticks` 의 공정성 열 0·`kite_switches` 기준(10.1). `--reveal` 캡처는 안개 없음 |
| 안개 재현 | 위 두 실행(`--reveal` 유무)의 `--log-hash`·`AUDIO` 줄 | CSV 같음, `AUDIO` 수 같음(안개는 그리기만 바꾼다) |
| 미니맵 기억 (v0.5.1, WP6·단계 2) | "안개 흐름" 과 같은 명령, `--capture-at 20,60` | 미니맵이 가 본 곳만(앞 턱 바깥 줄 포함 — 두 줄 벽 규칙), `--reveal` 이면 전체. 점 규칙(8.2) |
| 안쪽 방 (v0.6 — 2026-12-26 부터 실제 맵에 안쪽 방이 없어 쓰지 않음) | `--preview tiles --map cathedral_arena` + `--autoplay --autoplay-visit rooms --god --seed 7 --check --log-ticks <csv> --capture-at 20,60,120`(v0.7: 판 처음부터 — 단계 1 의 방은 모두 이 맵. 단계 2 부터는 `--room 1:9`) + `--debug-nav entries,tiles` 한 장 | 피 방·창살 방·짧은 벽이 원작처럼 맞물리고 둘레에 겹친 바깥 벽에 틈·겹침 그림 없음, 방 문 틈 끝이 벽 끝 기둥으로 마무리, 성질 겹침의 창살 칸이 걷기만 색, 방 안·벽 뒤가 안개로 가려지고 창살 너머는 보임, 자동 조작이 방 안까지 들어갔다 나옴(v0.6.1: 캡처가 아니라 로그 `VISIT` 줄로 판정 — 120초 안에 모든 `room_*` 가 한 번 이상, `VISIT_SKIP` 이 있으면 그 방 이름을 적음), `--log-ticks` 의 공정성 세 열 0·`occluded` > 0·`stuck`·`in_obstacle` 기준 통과 |
| 헬파이어 없음 (v0.6) | 도구 `import --skip-bundles all --out <저장소 밖 임시 폴더>`(원작 exe PNG 는 지금 `Assets` 뿌리에서 그 폴더로 복사) → 그 폴더로 빌드한 exe(`-p:DdrAssetDir=<그 폴더> -o <임시>`)로 `--autoplay --stage stage_cathedral --quit-after 30` 과 `--capture-at 1 --quit-after 2` | 가져오기 종료 코드 0·`import.log` 에 묶음 넷 "건너뜀", 게임 종료 코드 0(꺼짐만 있으면 안내 화면 아님), `ASSETS … skipped=hellfire,hfmonk,hfmusic,hfvoice disabled=`(MVP 는 꺼질 정의 없음), 같은 씨앗의 묶음 있는 실행과 `--log-hash` CSV 같음. 헬파이어 정의가 생긴 뒤에는 타이틀 한 줄·꺼진 카드 캡처를 더함 |
| 혼합 비교 | `--preview blend` | 무기마다 보통/가산 두 칸이 나란히 보임 — 판정은 기획 담당(열린 질문 10) |
| 길찾기 | `--room 2:11 --stress 180 --debug-nav flow,shapes --god --check --capture-at 5,20`(v0.7 — 협로는 보스 방 `catacombs_arena`, 단계 3. 작은 방은 `--room 2:2 --stress 120` 한 번 더 — 문 넷·짧은 벽 둘레) | 앞쪽 협로로 몰리는 흐름, 큰 유닛 우회, 로그의 `stuck`·`in_obstacle` 기준(10.1) 통과 |
| 전투·손맛 | `--room 1:4 --start-at 00:30 --level 15 --weapons …` | 투사체(원작 마법 그림·16방향)·폭발·피해 숫자·번쩍임이 보임 |
| 레벨업 창 | `--capture-on levelup` | 카드 3장 문구가 `피해 14 → 18` 꼴, 기획 12.2 배치, 무기 아이콘이 원작 마법 프레임 |
| 보스 | 기획 15절 예 | 패턴 예고·보스 막대·페이즈 |
| 정예 방 (v0.7 — v0.5.3 의 "중간 보스 겹침" 을 바꿈: 정예 방이 따로라 겹침이 없다, WP6·단계 2·3) | `--room 1:5 --autoplay --god --level 12 --capture-at 20,170`(170 ≈ 방 시계 2:30 뒤 — 생성 멈춤) + 단계 3 `--room 2:9`. `--preview enemies` | 중간 보스 막대 한 줄, 2:30 뒤 일반 생성 없음(`--log-ticks` 의 적 수가 줄기만 함), 처치 뒤 정리 → 보상 = 정예 상자 + 덤 보상(v0.8 — v0.7 은 상자만) → 출구 문 둘(셋)에 다음 방 표시와 덤 아이콘(v0.8 — v0.7 은 하나). 슬러지 남작 `bsm`·데스스핏 `bfds`·이셀라 `bashtb` 가 같은 묶음 일반 적과 색으로 구별됨(기획 열린 질문 16) |
| 방 흐름 (v0.7, WP6) | `--autoplay --god --seed 3 --capture-on doors --capture-on reward --log <로그>` 와 `--room 1:2 --capture-at 3,70` | 들어올 때 주인공이 앞 문 진입점·방 문구, 생존 중 HUD 남은 시간·방 줄, 정리 중 `남은 적 n`·미니맵 붉은 점(v0.8: 정리 시작부터 모두), 보상 물체가 주인공 앞에(v0.8 — v0.7 은 `center`), 층이 바뀌는 문에 `▼ n층`(v0.8), 마법서 창 제목·카드가 무기만, 문 봉인이 걷히고 문 위 아이콘·이름, 다른 문 틈은 붉은 막. 로그 `ROOM` 줄이 방마다 하나·`DOOR_SKIP` 0, 방 이동 프레임에 `slow_frames` 가 기준 안(R33). v0.7.1: 방 이동 뒤 첫 캡처에 옛 방의 시체·피해 숫자·이펙트가 없음(`IWorldBound`, 7.11), 결과 화면 걸린 시간 = `ROOM` 줄 방 시간 합(마지막 방 포함 — `Conclude`) |
| 결과 | `--capture-on result --exit-on-result` | 무기별 피해 표, v0.7: 도달한 곳·걸린 시간·방 줄, `RESULT` 로그 줄(`depth=`·`run_time=`) |
| 소리 고르기 | `--sound --autoplay --god --room 1:6 --start-at 01:00 --quit-after 60 --seed 3` (null 장치 — 스피커로 나지 않음, 동의 필요 없음) | 오류 없이 끝남, `AUDIO device="No Output"`, `AUDIO` 줄의 `played` 가 초당 기준 안(전체 24 동시), 같은 씨앗의 `--mute` 실행과 `requested`·`played`·`dropped_*` 가 같음 |
| 재현 | 같은 명령 두 번(한 번은 `--time-scale 8`). 그리고 같은 명령을 `--mute` 와 null 장치 `--sound` 로 한 번씩 | 두 `--log-hash` CSV 같음, 같은 `--capture-at` PNG 바이트 같음(안개 0.15s 바뀜도 스테이지 틱이라 같음), `--mute` 와 `--sound` 의 `--log-hash` CSV 같음 |
| 실제 스피커 | `--sound-device default …`(**사용자 동의를 받고만**) | 판정 못 함(귀로 들은 확인은 사용자 몫) |
| 거울판 (v0.8, WP5·WP6) | `--preview tiles --map cathedral_room_a` 와 `--map cathedral_room_a@m`(단계 2), `--autoplay --god --seed 3 --log <로그>` | 거울판 그림이 원판의 좌우 뒤집힌 배치로 맞물림(벽·벽 끝·창살·닫힌 문 짝 조각), 성질 겹침이 그림과 맞음. `ROOM` 줄에 `mirror=1` 이 나오고 바로 앞 방과 같은 (맵, 방향) 이 없음 |
| AI 확대 (v0.8, WP0·WP5) | 도구 `import --upscale realesrgan-x4plus --out <저장소 밖 임시 폴더>` 로 만든 자원으로(위 "헬파이어 없음" 과 같은 방법), `--preview tiles --map cathedral_arena`·`--preview enemies`·`--room 1:9 --autoplay --god --capture-at 5,20` + 같은 씨앗 원본 자원 실행 | 종료 코드 0(또는 되돌아가면 6 과 경고 줄), `ASSETS … upscale=done art_scale=2`, 기획 19.6 확인 항목 ①~⑦ 판정(못 하면 "판정 못 함"): ① 바닥·벽 질감·색, ② 바닥 조각·벽 기둥 이음매, ③ 투명 가장자리(계단·검은 테·후광), ④ 그림자가 몸과 붙고 확대 안 한 그림과 진하기가 같음, **⑤ 걷기 프레임 떨림**(`--preview enemies` 의 반복 재생 캡처 여러 장 — 정지 칸에서 몸 윤곽이 프레임마다 흔들리는지), ⑥ 확대 배경 위 원본 캐릭터가 떠 보이는지, ⑦ 빛·안개·벽 가림과 겹친 모습. 두 실행의 `--log-hash` CSV 같음(시뮬레이션은 그림 배율을 모름). ⑧ 되돌아감은 WP0 완료 기준 |
| 저장 슬롯 (2026-12-28) | 같은 `--save-dir <임시 폴더>`로 여러 번 켠다. `--press "2:confirm,…"`로 메뉴를 누르고 `--cheat`로 자리를 옮긴다 | `slots/1/`에 `save.json`이 생기고 방에 들어설 때 `run.json`이 생김. 방 중간에 끄고 켜서 이어하기를 고르면 같은 방의 처음(로그의 방 씨앗이 같음). 포기하거나 죽으면 `run.json`이 없음. 방마다 이은 판의 해시가 같은지는 `CheckpointTests`가 본다 |
| 단계 끝 | `--autoplay --god --seed 1..5 --exit-on-result`(v0.7 — `--stage` 없이 판 처음부터) | 단계 1: 다섯 번 모두 `RESULT outcome=victory depth=1:8`(v0.7.1 — 방 번호가 기획 번호라 기획 14.1 "8번 방 정리 = 결과" 와 같은 값. 일반 방 여섯 — `slice` 판의 마지막 방 정리), `ROOM` 여섯 줄(`room=1,2,3,4,6,8`)·`DOOR_SKIP`·`REWARD_STALL` 0·`collapsed=1` 은 적어 둠. 단계 2: `outcome=victory depth=1:9`, `run_time ≤ 20:00`(기획 2.5 약 15분). 단계 3: `depth=2:11`, `run_time ≤ 45:00`(약 35분), 계단 앞뒤 `ROOM` 줄의 `level=` 이 이어짐(빌드 넘기기) |

### 10.3 성능 측정

- `TickProfiler`(Core): 시스템 단계별 `Stopwatch` 누적. `--log-ticks perf.csv` 는 1초마다 한 줄:
  `app_s, stage_s, enemies, hero_proj, enemy_proj, hazards, tick_avg_ms, tick_max_ms, <단계별 평균 ms…>, draw_ms, fog_ms, frame_ms, slow_frames, draw_calls, alloc_bytes, dropped_ticks, <--check 열…>`
  (`fog_ms` = `FogRenderer` 와 7.7 ④ 의 CPU 시간, v0.5.1).
  `draw_ms` = `Draw` 시작부터 `Present` 직전까지 CPU 시간, `slow_frames` = 16.7ms 넘은 프레임 수. 종료 때 첫 5초를 뺀 p50/p95/p99/max 를 로그에 요약한다. `draw_calls` 는 `GraphicsDevice.Metrics.DrawCount`.
- 렌더 측정: `--stage stage_catacombs --stress 300 --freeze-ai --vsync off --window 1280x720 --quit-after 30 --log-ticks perf.csv`. 결과에 "백그라운드 창에서 잼" 을 적는다.
  단계 1 에는 스테이지 2 맵이 없으므로 `--stage stage_cathedral` 로 같은 측정을 한다. `draw_calls` p99 ≤ 600(4.9 표)은 **단계 1 완료 조건**이다(WP5).
  v0.7: `--stress` 는 `--room` 이 없으면 그 액트 보스 방(큰 방)에서 돌므로(9절) 위 명령은 v0.6 과 같은 맵을 잰다. 작은 방은 상자가 작아 같은 수의 적이 더 빽빽하다 — 단계 2 에 `--room 1:2 --stress 300` 을 한 번 더 재 4.9 와 견준다.
- **방 이동 시간**(v0.7, R33): `RunSession.Advance` 한 번(짐 챙기기 + `World` 생성 + 시뮬레이션 설치 = 배치 풀기·충돌 도형·clearance·첫 필드)을 `Perf` 시험으로 잰다 — 큰 방·작은 방 각각 ≤ 150ms(0.5s 어두워짐의 가운데에서 한 프레임이 길어져도 덮개 1 이라 보이지 않는 범위). 게임에서는 그 프레임이 `slow_frames` 에 하나로 잡히는 것만 허용한다.
- 안개(v0.5.1): 안개를 켠 `--stress` 장면은 시야 밖 적을 그리지 않아 오히려 가벼워 최악이 재지지 않는다. 그래서 같은 명령을 `--reveal`(모든 적을 그림, 안개 단계 없음)과 안개 켬으로 두 번 재고,
  **최악 추정 = `--reveal` 실행의 p99 + 안개 켬 실행의 `fog_ms` p99**, 호출 수도 `--reveal` 의 `draw_calls` + 안개 켬과 `--reveal` 의 차이로 4.9 기준과 비교한다.
- 그래픽 없는 기준 측정과 합격 기준은 4.9 표 하나다.

---

## 11. (지움)

구현 작업 묶음(WP)의 맡는 것·계약·순서를 적은 절이다. 묶음이 모두 끝나 2026-12-25에 지웠다. 옛 내용은 `git show 859a847:docs/architecture.md`로 본다.

---

## 12. 위험과 대응

| # | 위험 | 영향 | 대응 |
|---|---|---|---|
| R1 | 방향 열 규칙(등각 보정)·발 기준점·입구 칸·크기 배율이 추정(기획 열린 질문 7) | 유닛이 엉뚱한 방향·위치로 그려짐, 입구가 벽에 걸림 | `FacingMath` 상수 둘·`origin` 데이터·맵 `entries` 한 곳에 모음. `--preview sprites/enemies/tiles`·`--debug-nav entries,tiles` 캡처로 WP5 가 단계 1 안에 맞춤 |
| R2 | 플로우 필드 무리가 협로·장애물 모서리에서 뭉쳐 멈춤 | 스테이지 2 앞쪽 협로가 막혀 재미·난이도가 틀어짐 | 분리 가중·가속 제한·끼임 감지(4.3), 이중선형 방향. `--debug-nav` 로 협로 캡처를 단계 3 완료 조건에 넣음 |
| R3 | 큰 유닛(반경 26~34)이 좁은 틈에서 비빔 | 보스가 안 옴 | A* 는 자기 반경 clearance, 목표 못 가면 가장 가까운 곳, 검증 13.5-5 를 반경 등급별로 |
| R4 | 결정성 깨짐(사전 순회, 벽시계, 프레임 묶음에 의존한 입력·표시 난수, 데이터 파일 순서, 소리가 시뮬레이션을 건드림) | 재현 안 되는 버그, 캡처 비교 실패 | 3.4 규칙 + `Sim` 결정성(30초 판)·묶음 독립성·파일 순서 뒤섞기 시험을 기본 시험으로, `--log-hash` 로 게임 실행도 비교. 소리 켬/끔 해시 같음 시험, `Sim` 소스가 `Core.Audio` 를 참조하지 않음(10.1) |
| R5 | y 정렬 때문에 그리기 호출 수백 번(벽 기둥까지 섞임) | 렌더 예산 초과 | 처음부터 (그림 묶음 × 변종) 한 페이지에 모든 동작(1.4·7.4), 둘레 벽은 정렬 밖 단계(0b·5층), 발광 두 번째 그리기는 발광 항목만. 10.3 로 측정하고 단계 1 완료 조건(WP5). 그래도 넘치면: 한 스테이지에 나오는 묶음 여러 개를 한 장으로 합치기, 그다음 불투명 유닛·벽을 **알파 테스트(AlphaTestEffect) + 깊이 버퍼**로 텍스처별로 묶고 반투명(그림자·가림·사라짐)만 정렬(그림자가 반투명이라 이득이 작다) |
| R6 | 셰이더 없이 번쩍임·실루엣이 약해 보임 | 손맛 부족 | 가산 덧그리기 2회까지 허용. 그래도 부족하면 mgfxc 로 미리 컴파일한 효과 파일(`.mgfx`)을 저장소에 넣는 길을 따로 검토(빌드에 도구 추가 필요) |
| R7 | 그림 메모리(TRN 변종마다 시트 한 벌)와 시작 때 PNG 해독 시간 | 낮은 사양 PC 에서 실패·느린 시작 | 프레임을 잘라 묶은 아틀라스(약 1/3, 7.5), 스테이지별 미리 읽기·내리기, 로그 `vram_mb`. 느리면 StbImageSharp 작업 스레드 해독 + 주 스레드 `SetData`(7.5). WP5 가 스테이지 1 의 실제 값을 이 칸에 적는다 |
| R8 | SDL 힌트(환경 변수)가 이 MonoGame 의 SDL 판에서 안 먹어 창이 앞으로 옴, 최소화·가린 창에서 `Draw` 가 안 불림 | 검증 실행이 사용자 화면을 뺏음, 캡처가 안 생김 | WP7 이 첫 실행에서 포그라운드 창 비교·최소화 캡처로 확인. 안 되면 숨긴 창(`SDL_WINDOW_HIDDEN`)으로 시작 + 렌더 타깃 캡처로 바꾸고 결과를 이 칸에 적음. 캡처 크기는 `--window` 로 고정이라 창 상태와 무관 |
| R9 | 묶음 병렬 작업 중 계약 변경 | 빌드 깨짐·되돌리기 | WP1b 로 계약을 먼저 한 번에 고정, 진행 중 변경은 메인 세션 경유·모아서(11.3). 한 묶음 상태는 자기 partial 조각에 두므로 계약 변경이 드물다(11.2). 각 묶음은 `TestKit` 으로 다른 묶음 없이 시험. v0.7: 방 구조가 커밋된 형(`StageDef`·저장·`SimPhase`)을 바꿨지만 WP2~WP8 시작 전이라 WP1e-형 하나로 낸다(11.1) — 시작 뒤였다면 여러 묶음을 되돌려야 했다 |
| R10 | 기획 수치·정의가 데이터와 어긋남 | 조용히 다른 밸런스 | 데이터가 정본, 기획서 표와 맞추는 테스트는 핵심 몇 개만(경험치 곡선, 매직 미사일 표). 수치 변경은 데이터 + 기획서 함께 |
| R11 | 표시 쪽 시체·이펙트를 시뮬레이션 밖에 둔 결정 | 나중에 "시체로 소환"·"시체 먹기"(E `scavenger`) 같은 규칙이 생기면 옮겨야 함 | 그때 `Corpse` 저장소를 Core 로 옮긴다(표시 이벤트 형은 그대로). 지금 MVP 규칙에는 없음 |
| R12 | 한글 글꼴이 없는 PC | 글자 네모 | 8.2 대체 순서 + 로그 경고 |
| R13 | 자원 없는 클론 | 빌드 실패·실행 안 됨 | DDR0001 문장 + `SkipAssetCheck`, 실행은 안내 화면(명령 한 줄), Core 시험은 자원 없이 전부 통과(길 검사 포함, 4.2) |
| R14 | E 단계 아군(가디언 포탑, 기획 11.3)을 넣을 때 계약 변경 | WP2·WP3·WP4 계약을 함께 고쳐야 함 | 지금 `Faction`·`IHostileQuery` 자리만 둠(5.1). 넣을 때 바뀌는 것: `Ally` 저장소·공통 조각, `IHostileQuery` 가 아군 해시도 봄, 적 투사체 맞음 판정 대상 목록, 포탑 자리 `PlacementResolver`, 무기 패턴 `summon`. 포탑은 움직이지 않고 피해를 받지 않아 v0.2 의 수호 검사보다 작다 |
| R15 | partial 조각에 필드를 아무 데나 둠 | 소유가 흐려져 같은 필드를 두 묶음이 씀 | 11.2 표에 없는 공용 필드는 계약 변경 절차(11.3). 각 묶음 조각에는 그 묶음만 쓰는 필드만 |
| R16 | 몬스터를 늘렸는데 구별이 안 되거나 어느 스테이지에도 안 나옴 | 사용자 요구 8 이 화면에서 안 보임 | 6.14 경고 두 개(같은 묶음·변종·덧입힘, 안 나오는 적) + `--preview enemies` 고정 배치 캡처를 검증 담당이 판정(10.2) |
| R17 | 원작 형식 해석 오류(CL2 그룹·평면 겹침, 프레임 폭 추정, MIN 뒤집기, 삼각형 패딩, 0/1 기반 섞임) | 그림이 깨지거나 밀림 | 시제품이 확인한 규칙을 저장소의 부록 A 로 옮겨 정본으로 둠(조사 문서·시제품은 임시 폴더라 사라질 수 있음), 시험 인코더로 만든 바이트 시험(10.1), 폭은 파일 추정 + 표 대조(1.4), WP0 `contact` 견본을 눈으로 확인 |
| R18 | 사용자 원본 판이 다름(다른 설치본, 파일 이름·크기 차이) | 가져오기 실패 또는 다른 그림 | 기본 내용은 `diabdat.mpq` 에만 기댐, 없는 파일은 목록과 종료 코드 3, manifest 에 원본 크기·SHA-256 을 적어 문제 보고 때 비교. v0.6: 헬파이어 MPQ 도 원본 줄에 적고, **있는 묶음 MPQ 의 빠진 파일은 "없음" 으로 덮지 않고 실패**(1.4) — 판이 다른 MPQ 로 반쯤 켜진 묶음이 생기지 않게 |
| R30 | (v0.6) 헬파이어 묶음 유무가 PC 마다 다름 | 같은 씨앗의 결과·최고 기록이 PC 마다 달라짐, 기본 스테이지에 헬파이어 몬스터가 섞이면 없는 PC 에서 소리·그림 없는 적 | 시뮬레이션은 묶음을 모름(6.17 — 소스 문자열 시험), 꺼짐 단위 = 스테이지·직업, 13.5-20 이 `requires` 를 위로 덮게 함(기본 내용이 묶음 내용을 못 가리킴), 레벨업 후보는 정의로 거름(6.8). 10.2 "헬파이어 없음" 행이 같은 씨앗 해시를 비교 |
| R31 | (v0.6) 직업을 더할 때 계약을 다시 고침(결정 K 의 반대) | WP2~WP8 끝난 뒤 계약 변경 묶음 | 형·월드 인자·소리 키·저장 모양을 WP1d 에서 직업 단위로 정함. MVP 도 `sorcerer` 정의 하나로 돌려 경로를 매일 씀. 남는 위험: `melee_arc` 의 맞음 판정·근접 시전 클립 재생 — WP9 에서 처음 쓰임(패턴 등록·무기 정의는 데이터라 계약 밖). v0.6.1: 저장 계약에 직업(`RunResult.HeroClassId`·`LastHero`·`BestRecord`), 특성 = 패시브(`Traits`, 6.16) — 능력치 키로 안 되는 특성 효과는 패시브 일반의 확장(효과 부품)이라 직업 계약 밖이지만 그때 `PassiveDef` 를 고친다 |
| R32 | (v0.6) 안쪽 방 배치의 갇힌 바닥 띠·좁은 틈 | 그림은 바닥인데 아무도 못 감, 큰 적이 방에 못 들어가 주인공이 숨음 | `over_border` 로 둘레에 겹쳐 놓기(6.11), 13.5-5 갇힌 바닥 칸 오류(자동 막힘 처리 안 함)·26·34 → 방 기준점, 13.5-4 의 80px 규칙, 합성 띠 시험(WP1d 맵 → WP2). v0.6.1: 벽 맞물림 규칙(꺾이는 자리 = 모서리 조각, 6.11)·`over_border` 막힘 줄어듦 오류·13.5-19 하위 칸 검사(갇힌 바닥·하위 1칸 틈 — 자원·격자 없이 WP0a 에서 바로)·6.11 예 배치를 그대로 쓴 합성 맵 시험, 그 위에 WP2 가 실제 격자로 확인. 시제품 길 검사는 저장소 배치를 읽지 않으므로 확인 수단에서 뺐다 |
| R33 | (v0.7) 방마다 `World` 를 새로 만드는 비용(배치 풀기·충돌 도형·clearance·첫 필드·저장소 풀) | 방 이동 프레임이 길어 멈칫함 | 0.5s 어두워짐 가운데(덮개 1)에서 한 번만, 텍스처는 액트 시작 때 미리 읽음(7.5). `Perf` 로 ≤ 150ms(10.3), 게임은 `slow_frames` 하나만 허용. 넘으면 ① 맵별 펼친 격자·충돌 도형·clearance 를 판 수명 캐시(`RoomMapCatalog` — 맵은 바뀌지 않으므로 공유해도 상태가 새지 않음) ② 저장소 풀을 `RunSession` 이 다음 월드에 넘겨 재사용(지운 상태 확인 시험 필요) 순으로 줄인다 |
| R34 | (v0.7) 방 흐름이 멈춤(구석에 박힌 적, 안 열리는 문, 집을 수 없는 보상) | 판이 끝나지 않음 | 정리 안전장치 25s(v0.8 — v0.7 45s, 무너짐) + 사냥 모드, 보상 자리 = 주인공 앞(v0.8 `RewardSpot` — 주인공에서 직선으로 이어진 clearance ≥ 30 자리라 늘 닿음. v0.7 의 `center` 는 13.5-5 길 검사가 봤다), 정예 상자·덤도 같은 줄에, 나가는 자리 = 문 틈 칸(v0.7.1: 주인공이 닿는지는 13.5-23 ③ 문 틈 닿음 검사 — 13.5-5 는 진입점까지만 봄), 자동 조작은 20s `DOOR_SKIP`·`REWARD_STALL`(로그로 드러남 — 시험 기준 0), 정예 방 2:30 뒤 중간 보스 쫓기, 0장 보상은 줍는 순간 `단련`(v0.8 — v0.7.1 `skip`), 보상 물체는 늘 집힘(v0.7.1), 시나리오 방 틱 상한(넘으면 방·단계를 적고 실패). `ROOM` 줄의 `collapsed`·`cleanup_s` 로 첫 플레이에서 본다 |
| R35 | (v0.7) 방을 넘기며 결정성이 깨짐(넘기지 않은 상태가 남거나, 넘긴 상태가 빠짐, 뽑기 순서가 바뀜) | 같은 씨앗이 다른 판, `--room` 재현 실패 | 넘기는 것을 `HeroCarry`·`RunState` 두 형으로 한정(3.6 표), 판 흐름은 `RunPlanner` 순수 함수·뽑기 순서 고정 시험, 방 씨앗 분리, 해시에 판 흐름·방 상태, 액트 실행 두 번 같은 해시·`--room` 같음 시험(10.1 `Run`·`Sim`). v0.7.1: 방 해시 / 판 해시를 나눠 `--room` 비교가 판 누적에 걸리지 않게, 게임 쪽 월드 수명 상태는 `IWorldBound` 한 곳(7.11), 판 전체 시나리오(단계 3) |
| R36 | (v0.7) 한 판 약 35분 + 판 중간 저장 없음 | 사람이 판을 끝까지 못 함, 검증 실행이 길어짐 | 기획 열린 질문 33. v0.8: **계단 저장**(3.6·8.3 — `RunSnapshot`, 불러오면 지움)으로 액트 사이에서 끊고 잇는다. 이어 한 판 = 끊지 않은 판(판 해시 시험). 검증은 `--room`·`--start-at` 으로 방 단위(10.2), 전체 판은 단계 끝 실행·Core "판 전체" 에만 |
| R38 | (v0.8, 사용자 결정 U) AI 확대 자원으로 그리기 비용·그림 메모리가 늘고, 확대한 그림과 원본 그림(주인공·마법)이 한 화면에 섞임 | `WorldRT` 4배 픽셀(채움), 확대 묶음 4배 바이트·페이지 수 증가(그리기 호출), 벽 기둥 이음매·걷기 프레임 떨림, 작은 캐릭터만 거친 픽셀로 보임 | 기본 끔(선택 기능). 범위 첫 값을 맵 그림 + 칸 160 이상 몬스터로 좁힘, 렌더 측정을 s = 2 로도(WP5 — `draw_ms`·`vram_mb` 를 R7 에), 이음매·떨림은 10.2 "AI 확대" 행에서 사람이 판정. 나쁘면 범위를 표에서 고쳐 다시 가져온다(코드 변경 없음 — v0.8.1: `output_scale` 은 첫 판 2 고정이라 바꾸려면 WP1g, 기둥 이음매는 여백이 아니라 벽 줄째 확대·기둥 빼기 — 7.6). v0.8.1: 맵 그림 메모리에 거울판 `<art>@m` 이 원판만큼 더해짐(7.1·7.5). 작은 캐릭터 확대·화면 배율은 열린 질문(13.20) |
| R39 | (v0.8) 가져오기가 사용자 PC 의 외부 실행 파일을 띄움 | 모르는 실행 파일이 돌거나, 같은 입력에 GPU 마다 다른 결과 | 표의 허용 SHA-256(실행 파일·DLL·모델 모두)과 다르면 띄우지 않고 원본 픽셀로(종료 코드 6), 셸 없이 인자 목록으로·창 없이·`-m` 으로 확인한 모델만·진행 기준 시간 제한(v0.8.1 — 전체 10분 대신 묶음마다 "출력이 2분 동안 안 늚"), `vulkan-1.dll` 이 없으면 띄우지 않고 오류 창이 뜨지 않게 오류 모드를 정함(v0.8.1). 결과 바이트는 결정론 대상에서 빼고(1.4) manifest 에 도구·모델 해시만 — 시뮬레이션·해시는 그림 배율과 무관(7.1). 가짜 실행 파일로 `Process` 경로를 시험(10.1 `Pipeline`) |
| R40 | (v0.8) 거울판의 짝 조각이 그림·성질에서 원판과 어긋남(원작 타일은 빛 방향이 있어 뒤집지 않고 짝으로 바꿈) | 거울판 방만 충돌·시야가 그림과 다르거나 벽이 맞물리지 않음 | 짝 표 검사(성질 전치 같음 — 13.5-12), 거울판에도 13.5-4~6·19·23 과 `audit`, 맞물림은 `--preview tiles --map <id>@m`(10.2). 짝이 없는 조각을 쓴 맵은 `mirror` 를 못 단다(오류) |
| R41 | (v0.8) 계단 저장이 다른 판의 데이터·다른 판 코드로 읽힘(게임을 고친 뒤 이어 하기) | 이어 한 판이 다른 방 표·없는 직업으로 시작하거나 예외 | `RunSnapshot.Format`·다음 액트 `rooms_hash`·직업 존재, v0.8.1: 짐의 정의 ID(무기·패시브·축복·성소)·`IHeroCarry.Validate`·`Carry` null 여부를 생성자가 `Restore` 전에 확인해 `RunSnapshotMismatchException` → 저장은 이미 지웠고 한 줄 안내(8.3). **필드를 더할 때의 규칙은 하나**(v0.8.1 — v0.8 의 "필드가 늘어도 옛 저장을 읽는다(없는 값 = 기본)" 는 `required` 멤버(없으면 STJ 예외)·`WeaponSlotsOpen` 처럼 기본 0 이 틀린 값인 필드와 맞지 않아 지웠다): 짐·`RunStats`·`FairnessCounters`·`RunSnapshot` 모양이 바뀌면 `CurrentFormat` 을 올리고 옛 저장은 버린다 — 모양 지문 시험이 올리기를 잊지 않게 한다(3.6) |
| R37 | (v0.7) 작은 방(32×32)에서 생성 띠의 큰 부분이 맵 밖 → 입구(문) 대체가 잦음 | 무리가 문에서만 쏟아져 흐름이 바뀜 | R23 측정을 작은 방에서도(WP2·WP4), 30% 넘으면 기획 열린 질문 35 의 다음 수(N 36). 들어온 문은 대체 입구에서 뺌(기획 2.4) |
| R19 | 타일 성질 표가 원본 SOL 과 어긋남 | 충돌과 그림이 어긋남(요구 3) | 가져오기가 대조해 실패(1.4), 의도한 차이는 `sol_known_diffs` 에 이유와 함께. `--preview tiles` 겹침 캡처 |
| R20 | 등각 y 정렬 규칙 오류(벽이 유닛을 잘못 가림, 아치 아래 유닛, 길게 이어진 벽) | 화면이 이상해 보임 | 둘레 벽은 정렬 밖 단계(0b·5층), 안쪽 기둥만 y 정렬, 아치 덧그림 칸 안 유닛 키 당김(7.4), `--preview tiles` 와 기둥·뒷벽 둘레를 도는 자동 캡처(10.2). 협로 벽이 틀리면 줄 단위 무리로 뺌 |
| R21 | 소리 장치 없음·8비트 WAV·긴 음악 메모리·MonoGame 이 늘 장치를 엶 | 시작 실패·소리 없음·검증 실행이 스피커를 씀 | 가져오기에서 16비트로 변환(7.9), 개발 옵션 실행은 `ALSOFT_DRIVERS=null`, 장치 초기화 예외는 null 드라이버로 다시 만들기, 못 열면 무음으로 계속 + 로그, 음악은 두 곡까지·읽기는 작업 스레드 |
| R22 | 자원이 낡음(형식 판 올림, 가져오기 표 바뀜, 굽기 코드 바뀜, 가져오기 중간 실패 뒤 섞인 출력) | 낡은 `Assets` 로 조용히 이상하게 그려짐 | 캐시 키 = 도구·Core 어셈블리 해시, 굽기 결과가 바뀌면 `AssetFormat.Version` 올림(WP0 규칙), 시작 검사 ①~⑤(판·표 해시·이름·파일 크기·`layout_hash`(타일셋 포함)) → 안내 화면, 원본 manifest 가 없으면 빌드가 출력 manifest 를 지움(1.3·1.4) |
| R23 | 마름모 맵에서 생성 띠의 큰 부분이 맵 밖 | 주인공이 모서리에 있으면 12번 시도가 자주 실패 → 입구로만 들어와 흐름이 바뀜 | WP4 가 모서리 주인공 시험에서 입구 대체 비율을 잼. 높으면 띠 후보를 "띠 ∩ 맵 경계 상자" 에서만 뽑거나 시도 수를 늘린다(`rules.spawn.tries`). v0.7: 작은 방은 R37 |
| R24 | 저작물·사용 조건(Blizzard 자원, DevilutionX "Sustainable Use License") | 공개 저장소에 올라가면 문제 | ① 자원: `.gitignore`(`Assets/*`, `out/`, `logs/`, 원작 형식 확장자), 도구 출력 경로가 저장소 안 무시되지 않는 곳이면 거절(1.4), 캡처·견본·로그는 저장소 밖에(9절·10.2, `docs/media` 포함), 도구 시험 픽스처는 시험 인코더가 만듦(원본에서 자른 바이트 금지), `audit` 명령(추적 파일 해시를 출력·원본 항목 해시와 대조 + 확장자 목록)을 WP0 완료 기준에. ② DevilutionX: 도구·게임이 `*.tsv`·DUN 을 읽거나 저장소에 넣지 않는다(v0.6.1 예외 하나: `audit` 가 유출 대조를 위해 원본 DUN 을 메모리에서만 읽음 — 내용을 출력·저장하지 않음). **원작 방을 본뜬 배치는 크기·문 방향·벽 재료만 따르고 칸 배열은 우리 조각 이름으로 새로 짠다 — DUN 을 칸마다 옮겨 적지 않는다**(6.11 "원작 방 본뜨기", 1.4 `audit` 의 4×4 배열 대조. `Data/maps/*.json` 은 13.5-16 출처 주석 검사 대상이 아니므로 이 대조가 유일한 자동 그물이다). **원작 게임 동작을 재현하는 사실 수치만**(칸 폭·프레임 간격·타격 프레임·SOL 보정 칸·아치 덧그림 번호표) 우리가 확인해 손으로 적고, 파일·코드·표 구조·주석은 옮기지 않으며, 값마다 출처 주석(`원본 확인`/`DevilutionX 참고`)을 남긴다(1.4). 성질 표 키 ⊆ 쓰는 메가타일 검사가 SOL 덤프를 막는다(6.11). 수치 사실을 이 범위로 옮기는 것은 **사용자가 확인했다**(v0.5, 기획 열린 질문 19 닫힘·기획 19.1). 배포할 일이 생기면 다시 정함 |
| R25 | `Assets` 복사 양(출력 폴더마다) | 빌드가 느림·디스크 | `PreserveNewest`. 느리면 하드 링크 복사를 켬(1.3). 다른 출력 폴더(`-o`) 빌드가 잦으면 잰 뒤 판단 |
| R26 | MPQ 를 여러 스레드가 같이 읽음 | 바이트가 섞여 그림·소리가 깨지거나 실행마다 다름(캐시 키도 깨진 바이트로) | 원본 읽기는 주 스레드에서 차례로 `byte[]`, 병렬은 해독·굽기·압축만(1.4), 시험 `--jobs 1` = `--jobs 8` |
| R27 | 핀드(장애물 통과)가 둘레 벽 칸 안으로 들어감 | 벽에 가려 안 보이고 투사체로 못 맞히는 자리에서 공격 | 둘레 도형 `IsBoundary` 는 통과 유닛도 막음(4.2·4.7) |
| R28 | 안개를 화면 공간 가림(반해상도 `FogRT`)으로 합침(v0.5) | 벽 윗부분·유닛 머리가 뒤 칸의 화면 자리에 걸쳐 검게 잘림, 경계가 번지거나 칸 계단이 보임 | 벽은 자기 칸 값, 그리는 대상은 자기 알파로 최댓값 덧그림(7.10 3·4단계) — v0.5.1: 값은 **알파 채널**에(색 채널이면 벽·적 그림 색이 곱해져 색² 로 어두워짐), 두 줄 벽은 함께 보임(4.11). 10.2 "안개 고정 장면" 의 빛 값 대조를 단계 1 완료 조건에(WP5). 남는 경우(숨은 벽이 앞으로 솟는 겹벽)는 벽 항목만 "지우기 + 더하기" 로 덮어씀(7.10). 그래도 어긋나면 원작처럼 **그리기 항목마다 자기 칸 값을 틴트로 곱하는** 길로 바꾼다(셰이더 없이 되고 땅만 투영이 남음) |
| R29 | 시야 조건 경계에서 원거리 적이 쏘기·다가가기를 오감(띠 끝·벽 모서리·화면 위아래) | 궁수가 떨며 제자리걸음, 쏘는 수가 기획과 다름 | 빛 반경 ≥ 띠 최대 + 60(13.5-15)으로 띠 끝에서 늘 또렷이 보이게. v0.5.1: 화면 위아래는 v0.5 의 "254 > 띠 최소" 로는 정위에서 14px 창뿐이었고 몸 위 끝까지 보면 창이 없다 → `kite` 띠 당기기(기획 v0.6.1: 최대' = min(최대, L − 10), 최소' = min(최소, 최대' − 40), 띠 폭 ≥ 40 — 6.6). 시험(10.1 `Enemies` 정위 궁수 전환 수)·`kite_switches` 열(10.1)·`--debug-nav sight` 캡처로 확인 |

### 12.1 기획서와 다르게 해석·보탠 것

기획 v0.5·v0.5.1 이 이 표의 몇 줄을 기획서에 옮겼다(10.1 `H`·충돌 정본, 13.5-4, 10.2 정렬 키, 소리 ID 자리, `--mute`·`--sound`, 낮은 턱, 걷기 재생 배율, 큰 피해 기준, 조명 판독성).
그 줄은 "기획서" 열에 옛 문구를 남긴 기록이고, 지금 두 문서는 같다(v0.4.1, 13.6).

| 자리 | 기획서 | 설계 | 이유 |
|---|---|---|---|
| 15절 `--time-scale` | (v0.2) "화면 한 장마다 고정 틱을 n 번" | 실제 시간 n 배속(60Hz 화면에서는 같은 뜻). 기획 v0.3 에서 문구를 맞춤 | 화면 주사율이 달라도 같은 속도. 결과는 어느 쪽이든 같다(결정성) |
| 12.6 피해 숫자·처치 연출, 8.1 시체 | 규칙처럼 적힘 | 표시 쪽(게임) 처리 | 규칙 영향 없음, 시뮬레이션 단순화. 시간은 스테이지 틱으로 계산해 재현됨 |
| 10.5 조명 두 단계 | 주변광 곱하기 + 어둠 덮고 뚫기 | 빛 지도 한 장 곱하기 | 같은 결과를 한 번에. 빛이 겹쳐도 1 을 넘지 않는 차이 |
| 1절 카메라 | 따라가다 경계에서 멈춤 | 지연 없이 따라감 | 생성 띠와 화면을 정확히 맞추기 위해 |
| 8.1 정예 길찾기 | 플로우 필드 | 플로우 필드 2등급(S/M) | 몸 반경 20~26 정예가 좁은 칸에 끼지 않게 |
| 13.5-5 길 검사 반경 | 14 / 26 / 34 | 14 / 16·26(필드 문턱 `NavConst`) / 34 | 무리 필드 문턱(16)과 검사 반경이 어긋나 "검사 통과·실제로 못 감" 띠가 생기지 않게 |
| 9.4 전투 함성 버프 | "버프 이름 `war_cry`" | `buffs` 정의 `war_cry` 하나를 오버로드·스틸메이스가 같이 씀 | 같은 버프는 큰 값 하나만 남는 규칙으로 "겹치지 않음" 이 저절로 됨 |
| 2.4 무리 크기 | 1~3 | 종류를 먼저 뽑고, 그 종류에 `spawn_group` 이 있으면 그 범위 | 폴른 원·핀드·불꽃 부족 무리 |
| 데이터 | — | `extends`, `*_add`/`*_patch`, `spawn_group`, `base_radius`, `elite_eligible`, `buffs` | 몬스터 변형을 정의 몇 줄로(6.13) |
| 열린 질문 1·3·4 | 설계에서 정할 것 | 960×540 유지 / `%LOCALAPPDATA%` 의 save.json / JSON | 7.1, 8.3, 6.1 |
| 10.1 좌표 기준 `Y0 = 160` | 외곽 높이 32N + 160 | `H = 기둥 높이 − 32 = 128`, 외곽 높이 32N + 128(스테이지 1 1408) | 맨 위 칸 벽 꼭대기가 y = 0. 시제품 `arena40` 과 같음(4.1) |
| 10.1 충돌 정본 | 원작 SOL, 가져오기가 다각형을 `Assets/` 에 씀 | 저장소의 배치 + 타일 성질 표가 정본, 가져오기는 SOL 과 대조만 | 충돌이 자원에 묶이면 길 검사·내비 시험이 자원 없이 못 돈다. 대조 실패 시 가져오기가 멈추므로 결과는 같다(4.2) |
| 13.5-4 자원 없을 때 | 기하 검사 4~6 은 건너뜀 표시 | 늘 돈다 | 위와 같은 이유(6.14) |
| 10.2 벽 정렬 키 | 그 칸 바닥 마름모 아래 꼭짓점 y | 뒷둘레 벽 = 바닥 바로 뒤 단계, 앞둘레 턱 = 유닛 뒤 단계, 안쪽 막힌 칸 = 마름모 중심 y, 걸을 수 있는 칸의 위 조각 = 위 꼭짓점, 아치 덧그림 = 중심 y + 그 칸 안 유닛 키 당김 | 오른쪽 아래 이웃 칸에 붙어 선 유닛이 벽 뒤로 들어가 보이는 것, 뒷벽에 붙은 유닛의 무기가 잘리는 것, 아치 앞 칸 유닛이 덧그림에 덮이는 것을 막음(7.4) |
| 8.1·4.0 방향 | brief 4절 45° 단위 열 | 같은 열 순서, 열을 고르기 전에 화면 y 를 2배(등각 보정) | 원작 그림의 대각선은 화면 (−32, 16) 쪽이다(4.1). 미리보기로 확인, 상수 하나로 끌 수 있음 |
| 12.7·13.1 소리 ID 자리 | 정의(무기·투사체·이펙트·그림 묶음·적·획득물)에 소리 ID | 소리 연결 표 한 곳(`sound_bindings`) + 시뮬레이션은 신호만 | 시뮬레이션이 소리를 모르게, WP8 이 다른 묶음 파일을 고치지 않게(6.15) |
| 12.7·15 `--mute` | 개발 실행에서도 소리를 냄 / `--mute` 를 기본으로 켜는 것을 권함 | 개발 옵션 실행은 기본 무음 + 늘 출력 없는 장치(`ALSOFT_DRIVERS=null`), `--sound` 는 그 장치로 재생 경로만 켬, 실제 스피커는 `--sound-device default`(동의). 보통 실행은 소리 냄, `--mute` 로 끔 | 검증 실행이 사용자 스피커로 소리를 내지 않게(brief 7절 취지). MonoGame 이 장치를 늘 열어 "장치를 열지 않음" 은 지킬 수 없다. 무음에서도 길이 색인으로 고르기 수는 같게 센다(7.9) |
| 10.1·10.2 낮은 턱 | 앞쪽 둘레는 낮은 턱 — 걷기만 막고 투사체는 넘어감(`blocks_projectiles: false`) | 원본 SOL 대로 앞둘레 턱도 `X`(걷기·투사체 둘 다 막힘 — v0.5 글자로는 시야까지 셋 다). 걷기만 막는 칸은 MVP 맵에 없음. 의도한 차이가 필요하면 `design_diffs` | diabdat 직접 확인: 메가타일 18·19·20·24 = SOL 15(4.2). 문서대로 두면 가져오기 성질 대조가 실패한다 — 기획 v0.5 10.1·10.2 가 같은 사실로 고쳤다(차이 없음) |
| 8.2·9.5 오라·함성 대상 | 대장 오라는 해골 4종과 다른 대장에만, "다른 종에는 걸리지 않음". 보스 본체 언급 없음 | `command_aura`·`war_cry`·`buff_area` 의 `include_bosses` 기본 `false`(정의 `rank` 가 miniboss·boss 면 안 걸림), 해골왕에 `skeleton` 태그를 달지 않음 | 9:00 호위 대장 오라가 10:00 해골왕의 이동·피해를 경고 없이 올리는 일을 막음(6.5). 지휘 오라는 기획 8.2 대로 확정. 함성(`war_cry`·`buff_area`)도 보스 본체에 안 걸림 — v0.5 에 사용자 결정으로 확정(기획 4.2·열린 질문 21 닫힘, 기획 v0.6 이 같은 문구라 이제 차이 없음) |
| 4.1·8.1 걷기 재생 배율 | 실제 속도 / 기준 속도 | 땅 기준 속도(`vx`, `2·vy` 벡터의 길이) / 기준 속도 | 원작 걷기 그림은 땅 위 걸음 기준이라 화면 세로 이동에서 발이 미끄러짐(4.1). `--preview` 로 확인 |
| 12.6 큰 피해 | (v0.4) "예고 없이 큰 피해 없음"(기준값 없음). v0.5: 범위 즉발·돌진 + 기본 피해 ≥ 10 → 예고 ≥ 0.4s, 근접 단일(사거리 ≤ 몸 반경 합 + 50)은 면제·피해 ≥ 25 면 타격까지 ≥ 0.35s, 투사체·장판 틱 면제 | 기준값을 `rules.enemies.telegraph_required` 한 곳에 두고 **부품 종류**로 범위·돌진·근접·투사체·장판을 가른다(6.5). 오류. 단일 대상인데 사거리가 기준을 넘는 근접은 경고 | 기획 기준을 그대로 담음. 두 갈래에 들지 않는 경우만 설계가 경고로 보탬 |
| 10.5 조명 판독성 | (v0.4) 빛 밖은 거의 보이지 않음. v0.5: 유닛 밝기 하한 0.6(주인공·적·시체·획득물), 어둠 ≤ 0.7, 빛 반경 380~480, 그리는 방법은 설계 | `unit_min_light` = 빛 지도에서 대상 모양 안만 max(L, m) 으로 올림(모양은 알파 채널, 안개 알파 × 그림 알파만큼 — v0.5.1), 앞 벽이 겹친 대상은 건너뜀(7.7). 값은 기획서 그대로(6.12) | 값은 기획, 그리는 방법은 설계(기획 10.5) |
| 10.2 가림 ② | 주인공보다 앞이고 "주인공 빛 반경 안" 의 벽 | 벽 칸 마름모 중심과 주인공 발의 거리 ≤ 현재 주인공 빛 반경. `wall_fade.mode = "hero"` 로 ① 만 쓸 수 있음(비교용) | 판정을 칸마다 한 번의 거리 비교로(7.6) |
| 10.3 목표 문 행진 | 목표 문의 진입점에 "닿으면" 보통 행동 | 진입점에서 48px 안 또는 진입점을 지나치면(`MoveOrder.Target`, 6.6) | 20마리 무리는 분리에 밀려 모두 그 점을 밟지 못한다 |
| 19.2 프레임 수 | 도구가 원본 파일에서 읽음 | 도구가 읽고, 정의에도 적어 자원이 있을 때 대조 | 자원 없이 이벤트 프레임 범위를 검사하려면 정의에 수가 있어야 함(6.3) |
| 19.2 PNG 묶는 방식 | 첫 단계는 고정 칸 시트(단순) | 처음부터 프레임을 잘라 묶은 아틀라스 | TRN 변종마다 시트가 한 벌씩이라 고정 칸이면 스테이지 1 만 300MB 를 넘음(7.5). 렌더 쪽 복잡도는 사각형 하나 더 읽는 정도 |
| 10.4 단계 1 구간표 | "1단계용 구간표를 따로 둔다 — 설계" | 단계 1 에는 단계 1 판 스테이지 파일만 두고 단계 2 에서 바꿈(두 판을 같이 두지 않음) | 같은 ID 두 판은 검증·자동 조작 명령을 헷갈리게 함(6.12) |
| 10.7 선이 칸 꼭짓점을 지날 때 (v0.5) | "칸의 중심까지 가는 선이 시야 막힘 칸을 지나지 않으면 보임"(꼭짓점은 정하지 않음) | 꼭짓점 양옆 두 칸이 **둘 다** 막힘일 때만 막힘 | 꼭짓점끼리 이은 대각선 벽으로 시야가 새지 않고, 기둥 하나의 모서리를 스치는 선은 막히지 않는다(4.11) `[해석]` |
| 10.7 시야 갱신 주기 | 늦어도 6틱마다 + 주인공이 다른 칸에 들어선 틱 | 선 계산은 주인공 칸·반경이 바뀐 틱에만(그 사이 결과가 같다), 가 본 칸 표시는 6틱마다 + 그 틱 | 같은 결과에 계산이 적다. 규칙은 늘 최신 시야를 본다(4.11) |
| 10.7 맵 밖 칸 범위 | 맵 밖 칸은 시야를 막지 않음 | 맵 둘레 20칸까지만 계산(확장 격자), 그 밖은 "안 보임" | 반경 상한 480 + 64 보다 늘 멀어 결과가 같다(4.11) |
| 10.7 경계 흐림·벽 | 벽 그림자 경계는 칸 반 폭쯤 흐림, 그리는 방법은 설계 | 칸 값 텍스처의 이중선형 투영 + 벽 기둥은 자기 칸 값 + 그리는 대상은 자기 알파(최댓값, 값은 알파 채널 — v0.5.1) | 셰이더 없이 같은 모양. 화면 공간 가림만 쓰면 보이는 벽 윗부분이 검게 잘림(7.10, R28) |
| 10.7 두 줄 벽 (v0.5.1) | 칸의 중심까지 가는 선이 시야 막힘 칸을 지나지 않으면 보임(벽 칸 자신은 선이 닿으면 보임) | 걷기·시야를 둘 다 막는 칸은 같은 메가타일의 그런 칸 하나가 보이면 함께 보임(가 본 칸도) | 두 줄 벽(앞 턱·모서리·협로)의 바깥 줄은 선이 안쪽 줄을 지나 영원히 안 보여, 벽 하나가 밝은 반·검은 반으로 갈리고 미니맵에서 빠진다. 막힌 칸에는 적이 서지 않아 규칙(사격·돌진)은 바뀌지 않는다(4.11) `[해석]` |
| 10.7 바뀜 0.15s (v0.5.1) | 칸이 보이게·안 보이게 될 때 0.15s 에 걸쳐 바뀜 | 바뀌는 중에 다시 바뀌면 지금 값에서 되돌아감(`ChangedTick` 당김) | 경계에서 1px 씩 밀리며 매 틱 뒤집히는 칸이 0·1 로 깜빡이지 않게(4.11) |
| 10.7 또렷이 보임·8.3 `kite` (v0.5.1) | v0.6.1: 발과 몸 위 끝이 안쪽 16px 안, `kite` 띠 당기기(L = 그 방향 또렷이 보이는 가장 먼 거리, 벽 제외) | 몸 높이 = 그림 묶음 `body_height` × 최종 크기(`Enemy.BodyTop`), L = `VisibilityField.ClearReach(방향, BodyTop)` 를 틱마다 적 방향으로 한 번 | 기획 값 그대로 담음 — 차이 없음(이름·자리만 설계, 기획 24절 넘긴 것 1) |
| 13.1 안개 값 자리 | 스테이지마다 또는 모든 스테이지 같은 값이면 공통 규칙에 한 번 | 공통 `rules.sight` 한 곳(+ 시야 쪽 값 `refresh_ticks`·`view_inset`·`touch_margin`·`ranged_margin`), 키별 소유(시뮬레이션 값은 메인 세션 합의, v0.5.1) | 두 스테이지 값이 같다. 달라질 때 스테이지 `lighting.fog` 덮어쓰기를 더한다(6.10) |
| 10.7·12.6 닿은 적·자폭 (v0.5.1) | 주인공에 닿은 적은 늘 보임, 근접·자폭은 닿아야 맞음 | 닿은 거리는 적마다 `TouchReach`(최소 `touch_margin`, 근접 사거리 여분 + 10 까지), 자폭 점화 중 적은 늘 그림 | 근접 사거리가 긴 적이 1칸 벽 너머에서, 점화한 자폭 적이 벽 모서리 너머에서 숨은 채 때리지 않게(공정성 3·5) |
| 10.7 피해 숫자·표시 이펙트 | 피해 숫자는 시야 밖 적이면 숨김, 주인공 무기 이펙트는 늘 | 피해 숫자는 대상의 안개 알파, 표시 이펙트(`FxSystem`)는 적 쪽도 늘 그림(적 등장 연출·죽는 그림·시체만 숨김) | 적 쪽 이펙트는 위험(폭발·강타)이라 안개에 가리지 않는 쪽이 공정성(기획 10.7)에 맞다. `FxSystem` 이 이펙트 주인을 몰라도 된다(7.10) |
| 9.4·10.7 보스의 시야 (2026-12-26) | 중간 보스와 보스는 방 전체를 본다. 곧게 쏘는 공격만 화면 안이고 길이 트였을 때 시작 | `SeenClearly` 는 등급이 보스면 늘 참, 발사는 `ShotOpen`(`InView` + `ProjectileLineClear`), `kite` 는 `ViewReach` | 등불 밖에서 걷기만 하던 시간을 없앤다. v0.5.3 의 "등급과 상관없이 실제 시야" 를 되돌린 것이고, 화면 밖에서 날아오는 탄은 여전히 없다 |
| 4.5·13.1 시전 맞춤 자리 (v0.6) | 직업 정의에 시전 길이·발동 프레임 | 그 직업 그림 묶음의 시전 클립(`frames`·`event_frame`, 출처 주석 — 6.3) | 원본 유래 수치는 그림 묶음 클립 한 곳에 둔다(1.4·13.5-16). 규칙은 쓰지 않는 그림 맞춤 값이라 직업 정의의 칸이 되면 두 곳이 어긋날 수 있다 `[해석]` |
| 4.1·4.5 기본 능력치 자리 (v0.6) | `rules.hero` 에서 `stats` 를 직업 정의로 옮기고 `rules.hero` 는 공통 규칙과 고른 직업만 | `rules.hero.stats` = 모든 직업의 기본값(기획 4.1 표)으로 남기고, 직업 `stats` 는 덮어쓸 키만 | 기획 4.1 "다른 직업은 몇 키를 덮어쓴다" 와 같은 모양. 직업마다 키 열다섯 개를 다 적지 않아도 된다(마법사는 빈 객체) `[해석]` |
| 5.1·13.1 근접 시전 그림 `at` (v0.6) | `cast_clip: at` | `"cast_clip": "attack"`(`ClipKind.Attack`) | 클립 이름은 정의 전체가 `idle`·`walk`·`attack`… 으로 통일돼 있고 원작 글자(`at`)는 가져오기 표만 안다(6.3) |
| 19.4 `hfvoice` 묶음 (v0.6) | 묶음 넷, 정의의 `requires` 는 묶음 목록 | `hfvoice` 는 원본 우선순위(`prefer`)에만, `requires`·표 `bundle` 에 쓰면 오류 | hfvoice 가 없어도 8비트판이 같은 이름을 만들어 꺼지는 내용이 없다 — `requires` 에 쓰면 내용을 쓸데없이 끈다 `[해석]` |
| 13.5-5 갇힌 칸 (v0.6) | 반경 14 로 걸을 수 있는 칸인데 시작에서 닿지 않는 칸 | 걷기 막힘 없는 하위 칸에 시작에서 닿는 반경 14 몸이 걸칠 수 없으면 오류 | 하위 1칸 띠는 clearance 가 14 언저리라 "걸을 수 있는 칸" 기준이면 격자 표본에 따라 놓친다(6.14) `[해석]` |
| 19.4 음악 대체 (v0.6) | 음악에 `requires`·대체 곡 | `MusicDef.Requires`·`Fallback`, 스테이지 `requires` 에는 `hfmusic` 을 넣지 않음 | 음악은 없어도 스테이지를 끄지 않는다(기획 표 "대체 곡으로 돈다") — 꺼짐 단위(스테이지·직업)와 섞지 않게 |
| 10.1 방 기준점 (v0.6) | 맵에 방 기준점 `room_<이름>` | `anchors` 의 키 이름 규칙(`room_` 접두) — 새 칸 없음 | 기준점은 이미 `anchors` 이고 다른 묶음(행진 목표·빛)도 같은 표를 읽는다 |
| 2.5·28 방을 바꿀 때 월드 (v0.7) | `World` 를 방마다 새로 만들지 맵만 갈지 설계가 정함 | 방마다 새 `World` + `RunState`·`HeroCarry` 로 넘김, 조명은 넘기지 않고 지난 `light_change` 를 다시 적용 | 월드 수명 = 맵 수명 가정을 지킴(3.6 결정 1). `--room` 시작과 같은 함수로 조명이 맞는다 `[해석]` |
| 2.5 시간 효과 (v0.7) | 액트 사이에 "레벨·무기·패시브·축복·금화·재추첨" 이 이어짐(시간 효과는 정하지 않음) | 마력 폭주·버프·피격 무적은 방이 바뀌면 끝남 | 방 이동은 0.5s 어두워짐 뒤 들어옴·유예 3초라 남은 몇 초를 넘길 이득이 작고, 넘기면 짐 형이 버프 표까지 커진다 `[해석]` — v0.7.1: 기획 v0.8.1 이 2.5 "방 사이" 표로 정하는 중(리뷰 지적), 정해지면 이 줄을 닫는다(13.18 열린 질문 1). **v0.8 닫음**: 기획 v0.8.1 2.5 대로 시간 효과의 남은 틱을 짐(`HeroCarry.Effects`)으로 넘기고 생존·정리 단계에서만 흐르게 했다(3.6 결정 1 "시간 효과 시계") — 이제 두 문서가 같다. 피격 무적·무기 쿨다운은 방마다 새로(기획도 같음) |
| 10.8 나가는 자리 (v0.7) | "문 틈 하위 4칸 × 벽 안쪽 면에서 하위 2칸" | 그 문의 열린 메가타일 둘의 걷기 칸(`GateZones`) — 뒷벽 문·앞 턱 문 모두 메가 두께라 4 × 2 | 데이터 없이 배치에서 바로 나오고 문 틈 그 자체다. 주인공이 닿는지는 v0.7.1 의 13.5-23 ③ 문 틈 닿음 검사가 본다(13.5-5 는 진입점까지만) `[해석]` |
| 14.1 단계 1 의 방 순번 (v0.7 → v0.7.1) | 순번 1·2·3·4·6·8 만 돌고 t 범위는 표 그대로 | 스테이지 `slice: true` 로 순번 표 여섯 줄(원래 t 범위), 13.5-23 의 빈틈·방 수·보스 방 규칙만 끔. v0.7.1: 각 줄에 `number`(기획 번호) — HUD `6 / 8`·로그·`--room`·씨앗·깊이가 기획 번호 | v0.7 은 번호 칸을 두지 않고 배열 순서로 보였으나, 같은 `--room 1:6` 이 단계마다 다른 방이 되고 씨앗이 단계 2 에서 밀려 리뷰 지적으로 바꿨다(13.18). 이제 `[해석]` 아님 |
| 2.5 정예 방의 t (v0.7.1) | "정예 방의 t 범위는 이름뿐인 1:00, 오래 못 잡으면 t 는 끝에서 멈춘다" | t 는 `to` − 1틱에서 멈춤 | 구간을 `[from, to)` 로 찾으므로 `to` 에서 멈추면 다음 방 구간(센 생성·새 종)이 정예 방에 나온다. 기획 v0.8.1 이 같은 뜻으로 고침 — v0.7.2: 기획 v0.8.1 2.5 대로 일반 방(정리 단계)도 같게 |
| 15 자동 조작 문 동률 (v0.7.1) | 같으면 화면 왼쪽 문 | 그다음 화면 y 가 작은 문, 그다음 `Exits` 순서 | 출구 셋일 때 `gate_nw`·`gate_sw` 는 마름모 대칭이라 화면 x 가 같다 — 구현마다 봇 판이 달라지지 않게. 기획 v0.8.1 15절도 같게 |
| 11.4 0장 보상 (v0.7.1) | 보상 거르기는 문을 열 때 | 줍는 순간 카드 0장이면 그 보상의 `skip` 으로 처리, 보상 물체는 상태와 상관없이 늘 집힘 | 문을 열고 집기까지 한 방이 지나 상태가 바뀐다. 0장 창·"가득이면 안 집힘" 은 문이 영영 안 열리는 길이다. 기획 v0.8.1 11.4 도 같게. v0.8: 대체는 `skip` 이 아니라 `단련`(기획 v0.8.1 11.4·26) — 두 문서가 같다 |
| 15 `--room` 시작 방의 보상 (v0.7) | 앞 방은 건너뛰고 보상도 없음 | 시작 방의 보상 = 앞 순번 보상 후보 순서의 첫 칸(상태 거르기 없음) | 방 흐름이 늘 보상 단계를 지나야 문이 열려(3.6) "보상 없음" 이 별도 경로가 된다. 정해진 값이라 재현된다 `[해석]` |
| 15 `DOOR_SKIP` (v0.7) | 문 단계가 20초 안에 안 끝나면 "그 문으로 옮긴다" | 정책이 `CommandButtons.Exit` + `ExitIndex` 명령(v0.7.1 — 기본값이 "안 나감" 인 깃발)을 내고 `RoomFlow` 가 받아 나감 | 정책이 시뮬레이션 상태를 직접 바꾸지 않는다(명령 패턴, 2.1) — 사람과 봇이 같은 길, 결정적 |
| 10.8·13.5-23 작은 방 검사 상수 (v0.7) | 작은 방 N ≤ 36, 문 진입점 150px 안 막힌 칸 없음 | Core `RoomMapRules` 상수(데이터 아님), 150px 는 **둘레가 아닌** 막힌 칸(13.5-6 의 60px 와 같은 대상) | 맵 검사는 `rules` 를 모른다(6.2 — 도구도 같은 검사). 둘레 벽은 진입점에서 약 100px 라 넣으면 모든 맵이 실패한다 `[해석]` |
| 13.4 이벤트 시각 자리 (v0.7) | 이벤트는 시각 + 종류 + 매개변수 | 로더가 `at` 을 꺼내 `PartDef.At` 에 | 방 이벤트 옮기기·검사가 매개변수 형(WP4 소유)을 몰라도 시각을 읽는다 |
| 11.4 정예 상자 보상 (v0.7) | `reward_elite` 를 문 보상 표의 한 줄로 | 정의 없음 — 정예·보스 방은 보상 없음 + 떨군 정예 상자를 `GatesExit` 로 묶음 | 상자는 이미 드롭 표가 낸다. 같은 일을 보상 정의와 드롭 두 곳에서 정하지 않게 `[해석]`. v0.8: 정예·보스 방에도 덤 보상(`RoomState.Reward` — 들어온 문의 보상)이 더해진다. 상자는 여전히 정의 없음 |
| 8.1·10.7 "또렷이 보일 때만 쏜다" (v0.5.3) | 쏘는 조건(시점은 적지 않음) | 시작 조건 + **발사 프레임에 다시 봄**, 그때 안 보이면 그 발사만 버림(클립은 끝까지, 쿨은 씀). `shoot_projectile`·`clear_sight` 패턴 둘 다 | 시작에서 발사까지(약 0.5s) 주인공이 움직여 안 보이게 되면 공정성 `unseen_shots`(투사체가 생기는 순간을 셈)가 0 이 안 된다(6.6·10.1) `[해석]` |
| 11.4 보상 자리 (v0.8) | 주인공이 바라보는 쪽 100px 에서 가장 가까운 걸을 수 있는 칸(주인공과 길로 이어진 칸 — 경계·장애물에서 30px 이상), 여럿이면 40px 간격 | 방향 후보 8개(바라보는 쪽 → ±45° … 180°)마다 주인공 발에서 직선으로 8px 씩 걸어 clearance ≥ 30 인 동안만, 100px 까지 간 첫 방향의 끝(3.6 "보상 자리"). 여럿은 바라보는 방향의 수직 줄 | "길로 이어진 가장 가까운 칸" 을 찾으려면 길찾기(WP2)가 필요한데 그것을 기다리지 않고, 직선이 끊기지 않으면 이어짐이 보장된다. 결과는 같은 자리·같은 방향이면 같다(난수 없음) `[해석]` |
| 10.8 거울판의 맵 이름·바닥 (v0.8) | 맵마다 거울판을 쓸 수 있음, 고르기는 (맵, 방향) | 거울판 = 따로 만든 `MapDef`(`<id>@m`, 정의 표 밖), 로그는 `map=<원판> mirror=1`, 바닥 섞기는 거울판 ID 로(무늬가 원판과 다름 — 성질은 같음) | ID 로 정의를 찾는 코드가 원판을 조용히 받지 않게. 바닥 무늬까지 뒤집으려면 배치 풀기에 거울판 분기가 생긴다 `[해석]` |
| 19.6 확대한 묶음의 그림자 (v0.8, 사용자 결정 U) | 그림자는 AI 에 넣지 않고 원본 모양을 매끈하게 늘린 판을 몸 아래에 따로 — 도구가 미리 굽을지 게임이 그릴지는 설계 | 가져오기 도구가 마스크를 매끈하게 2배(결정적) 해 몸 아래에 같은 시트로 굽는다(1.4 ⑥) — 게임은 그림자를 따로 그리지 않음 | 게임 쪽 그리기 경로·그리기 호출·텍스처가 늘지 않고, 확대 안 한 묶음과 같은 길로 그린다. 도구 쪽은 결정적이라 GPU 와 무관 |
| 13.5-23 방 이벤트 자리의 종류 (v0.8) | 강한 적·포위 고리, 절정 = 이벤트 하나 | 강적 = `escort`·`ring`, 절정 = `march`·`ring`·`escort`(`banner`·`light_change`·`room_supply`·입장 이벤트는 아님) | 검사가 이벤트 종류 이름만으로 판정해야 한다(매개변수 형은 WP4) `[해석]` |
| 2.5 버린 계단 저장 (v0.8) | 새 게임을 시작하면 남은 저장을 지운다고 묻는다(기록은 정하지 않음) | 버린 판은 기록하지 않는다 | 판이 끝나지 않았으므로 결과(깊이·승리·시간)가 없다. 기획이 "버린 판도 깊이를 기록" 으로 정하면 `DiscardRun` 이 `RecordResult` 를 부르게 바꾼다(13.20 열린 질문) `[해석]` |

---

## 13. (지움)

리뷰와 기획 변경을 어떻게 반영했는지, 묶음마다 구현하며 무엇을 정했는지 적은 기록이다. 2026-12-25에 지웠다. 옛 내용은 `git show 859a847:docs/architecture.md`로 본다.

---

## 부록 A. 원작 형식 규칙 (조사 문서·시제품에서 옮김)

세션 임시 폴더의 조사 문서(`diablo-inv/inventory-levels.md`·`inventory-sprites-sounds.md`)와 시제품(`d1conv`·`d1map`)이 확인한 규칙을 저장소로 옮긴 것이다(v0.3 리뷰 V10).
원작 바이트는 없다 — 비트 뜻·저장 순서·함정만 적는다. DevilutionX 소스에서 읽은 내용은 사실 요약이고 코드는 옮기지 않았다. WP0 은 이 부록과 1.4 만으로 해석기를 만들 수 있어야 하고,
도구 시험(10.1 `Formats`)의 기대값도 여기서 정한다. 모두 리틀 엔디언.

### A.1 MPQ

- `diabdat.mpq`(이 PC 판 517MB, MPQ 형식 0, `(listfile)` 없음). 경로 구분자는 `\`, 대소문자 무관(War3Net `MpqArchive.Open` + `OpenFile`).
- 파일 목록이 없으므로 이름은 표가 안다(1.4). 저장 단계의 압축(PKWARE implode·파형 압축)과 파일 이름 키 암호화는 War3Net 이 푼다 — 소리 1435개의 RIFF 길이가 실제 길이와 모두 맞았다.
- 같은 이름이 `diabdat.mpq` 와 `hellfire.mpq` 양쪽에 있는 것이 있다 — diabdat 를 먼저 본다.
- (v0.6, 2차 조사) 헬파이어 MPQ 넷: `hellfire.mpq` 항목 584개(이름 찾음 476), `hfmonk.mpq` 336개(전부), `hfvoice.mpq` 90개(88), `hfmusic.mpq` 2개. 역시 `(listfile)` 이 없어 이름은 표가 안다.
  헬파이어 층 폴더는 `nlevels\l5data`·`nlevels\l6data` — 실행 파일에 남은 문자열 `Levels/L5Data/…` 로 찾으면 없다고 나온다.
  수도사 목소리·헬파이어 대사는 같은 이름이 `hfvoice`(16비트)와 `hfmonk`·`hellfire`(8비트)에 둘 다 있다(찾는 순서는 1.4 `prefer`).

### A.2 스프라이트 CL2·CEL

- **묶음 머리**: 8방향 묶음은 앞에 그룹 오프셋 8개(`u32`), 그 뒤 그룹마다 `u32 프레임 수, u32 오프셋[프레임 수 + 1]`(그룹 머리 기준). 평면 파일은 바로 `u32 프레임 수, u32 오프셋[n + 1]`.
  **함정**: 그룹 머리 `[0x20, 0x88, …]` 는 "프레임 32개, 첫 프레임 0x88" 인 평면 파일로도 읽힌다. 몬스터·주인공은 8그룹, 마법은 평면으로 **종류별로 정해 둔다**(판별이 필요하면 마지막 프레임 끝 = 파일 길이인 쪽).
- **프레임 머리**(CL2): 10바이트 = `0x000A` + 32줄 단위 건너뛰기 위치 4개. 첫 위치까지가 32줄이라 그 구간 픽셀 수 ÷ 32 = **폭**, 높이 = 전체 픽셀 수 ÷ 폭.
  32줄보다 낮은 프레임은 이 방법이 안 되므로 표 `width` 를 쓴다(1.4).
- **CL2 RLE**: 바이트 v 가 `0x00~0x7F` 면 투명 v칸, `0x80~0xBE` 면 다음 한 바이트 색을 (−v−65)칸 반복(부호 있는 바이트로 보아), `0xBF~0xFF` 면 뒤따르는 (−v)바이트를 그대로.
  **CEL RLE**: `0x80` 이상이면 투명 (−v)칸, `0x01~0x7F` 면 v바이트 그대로. 둘 다 **아래 줄부터 위로**, 칸 수가 줄 끝을 넘으면 다음 줄로 이어진다.
- **투명은 RLE 로만** 정해진다. 색인 0 은 불투명 검정이고 몬스터·주인공의 **그림자**가 이 픽셀이다(1.4 `shadow_alpha`).
- **팔레트**: 스프라이트는 색인 0 과 128~255 만 쓰고, 128~255 는 층 팔레트끼리 같아 `levels\l1data\l1.pal` 하나로 다 풀린다. 팔레트는 768바이트(256 × RGB 8비트, 6비트 아님).
- **TRN**: 256바이트 색인 → 색인 표, **팔레트 전에** 적용. 고유 몬스터 TRN 은 `monsters\monsters\` 아래(해골왕 `genrl`).
- **경로 규칙**: 몬스터 `monsters\{묶음}\{묶음}{동작}.cl2`(n 서기 w 걷기 a 공격 h 맞기 d 죽기 s 특수), 몬스터 소리 `monsters\{소리묶음}{a/h/d/s}{1,2}.wav`,
  마법은 방향이 있으면 `missiles\{이름}{1..N}.cl2`(파일 하나 = 방향 하나, 1번 = 아래, 시계 방향), 없으면 `missiles\{이름}.cl2`. `arrows.cl2` 는 파일 하나에 프레임 번호가 방향.
  주인공 `plrgfx\{직업}\{c}{갑옷}{무기}\{c}{갑옷}{무기}{동작}.cl2`(마법사 `sorceror` 철자 그대로, 동작 as·aw·at·ht·lm·fm·qm·dt, 죽기는 맨손 벌 `{c}{갑옷}n` 에만).
- **표와 실제 파일이 다를 수 있다**: 표에 0프레임인데 파일이 있음(좀비 `s`), 13프레임 중 11만 씀(`firewal2`), 빈 파일(`dmagew.cl2`). 프레임 수는 파일에서 읽고, 쓸 범위만 표로 정한다.
  (v0.6) 주인공도 그렇다: 전사 `hn`·`mn` 벌 죽기 15프레임, 활 벌 서기 8프레임처럼 DevilutionX 표와 파일이 다른 곳이 있다.
- (v0.6) **주인공 네 직업**: 시전 파일 프레임·칸 = 전사 20·96, 도적 16·96, 마법사 12·128, 수도사 18·114(원본 확인). 세 시전 파일(`fm`·`lm`·`qm`)에는 효과가 그림에 박혀 있다.
  죽기는 전사·도적·마법사가 맨손 벌(`{c}{갑옷}n`)에만 있고 **수도사는 27벌 모두 자기 죽기·막기**가 있다 — "죽기는 맨손 벌에서" 를 공통 규칙으로 두지 않고 표 항목마다 경로를 적는다(1.4).
  수도사 `plrgfx\monk\` 291개(48.2MB)는 칸 폭이 동작마다 다르다(서기·걷기 112, 공격 130, 맞기·막기 98, 시전 114, 죽기 160).
- (v0.6) **헬파이어 몬스터**: 그림 묶음 24개(hellfire.mpq) + 그림은 diabdat 의 것을 쓰는 셋(펠트윈 `tsneak`, 스컬윙·본 데몬 `demskel`). hellfire.mpq 의 그림 묶음에는 TRN 이 없다.
  (v0.6.1 바로잡음) 그 셋의 소리: 펠트윈만 hellfire 에 있고(`newsfx\ftwin`), 스컬윙·본 데몬의 원작 소리 묶음 `demskel\demskl` 은 원본 어디에도 없다(0/8). 스컬윙은 diabdat `monsters\skelaxe\skelt.trn` 변종을 쓴다(본 데몬은 원색).
  칸 폭은 나크룰 226(서기 2프레임), 마법 폭발 `ex_red3`·`ex_blu3` 292 까지 — 원작 최대 160 을 넘는다. 헬파이어 팔레트도 색인 128~255 가 `l1.pal` 과 같아 스프라이트는 `l1.pal` 하나로 풀린다.

### A.3 레벨 타일 TIL·MIN·레벨 CEL

- **TIL**: 메가타일 하나 = `u16 × 4` = 하위 타일 번호(**0 기반**) 위-왼, 위-오른, 아래-왼, 아래-오른. 메가타일 (x,y) → 하위 타일 (2x,2y),(2x+1,2y),(2x,2y+1),(2x+1,2y+1).
- **MIN**: 하위 타일 하나 = `u16 × 조각 수`(L1·L2·L3 10, 마을·L4 16 — L4 그리기는 12까지). 값 = `종류(비트 12~14) | CEL 프레임 번호(비트 0~11, 1 기반)`, 0 = 빈 칸.
  **파일은 위 단부터 저장**된다 — 바닥 단(맨 아래)은 파일의 마지막 두 칸이다. 짝수 칸 = 왼쪽 32px, 홀수 칸 = 오른쪽 32px, 단마다 32px 위로. 조각 수는 MIN 크기 / SOL 크기로도 확인된다.
- **레벨 CEL**: 머리 = `u32 프레임 수, u32 오프셋[n + 1]`, 프레임 n(1 기반) = `오프셋[n]` 부터. **조각 종류는 CEL 이 아니라 MIN 값 비트 12~14** 에 있다. 모두 아래 행부터 위로.

| 종류 | 이름 | 크기 | 저장 |
|---|---|---|---|
| 0 | 평면 사각형 | 32×32 | 1,024바이트 그대로 |
| 1 | 투명 사각형 | 32×32 | 행마다 RLE: `i8 v`, 양수면 v 개 색, 음수면 −v 개 투명. 행을 넘는 런 없음 |
| 2 | 왼쪽 삼각형 | 32×31 | 31행, 폭 2,4,…,32,30,…,2 를 **오른쪽에 붙여**. 짝수 행(0,2,…) **앞에** 0 두 바이트. 544바이트 |
| 3 | 오른쪽 삼각형 | 32×31 | 같은 폭을 **왼쪽에 붙여**. 짝수 행 **뒤에** 0 두 바이트. 544바이트 |
| 4 | 왼쪽 사다리꼴 | 32×32 | 왼쪽 삼각형의 아래 16행(패딩 포함) + 위 16행 32px 평면. 800바이트 |
| 5 | 오른쪽 사다리꼴 | 32×32 | 오른쪽 삼각형 아래 16행 + 위 16행 평면. 800바이트 |

- 삼각형 두 장(왼·오른)이 바닥 마름모 64×31 을 만든다(맨 위 1행은 비어 있음) → 칸 중심 C 기준 마름모 줄은 `C.y − 15 .. C.y + 15`(7.6).
- (v0.6) **헬파이어 층**: L5(지하실) CEL 1,836장·MIN 650개 × 10칸·TIL 217개·팔레트 `l5base.pal` 하나, L6(둥지) CEL 1,763장·MIN 606개·TIL 166개·팔레트 `l6base1~5`(조각 수는 WP10 이 MIN 크기 / SOL 크기로 확인).
  **번호 함정**: L5 는 L1 메가타일 번호 1~43 과 바닥 13 만 같은 구실이고 44 이상은 다르다(L1 바닥 변종 162·163 이 L5 에서는 기둥). L6 은 L3 번호와 아예 맞지 않는다. 그래서 타일셋은 층마다 따로다(6.11).
  헬파이어 미리 만든 방(모퉁이 돌, 나크룰 방)은 MPQ 에 없다. 색 순환이 있는 층이다(이 게임은 멈춘 그림).
- (v0.6) **벽 메가타일은 반만 막힌다**(L1 1 = 왼쪽 열, 2 = 위 줄). 그래서 벽 메가 두 개를 바로 이웃에 두면 사이에 하위 1칸 바닥 띠가 남는다(6.11 `over_border`, 13.5-5).
  (v0.6.1) 같은 이유로 가로·세로 벽이 만나는 메가에 한쪽 조각만 두면 하위 1칸 구멍이 남는다 — 위 줄과 왼쪽 열을 둘 다 막는 조각은 모서리 4(7770)·피 묻은 모서리 168(7770 — 167 은 세로 7070, 13.16)(6.11 "벽 맞물림").
- (v0.6.1) **DUN**(`audit` 대조에만, 1.4): `u16 폭, u16 높이`(메가타일 수) 뒤에 칸마다 `u16`(줄 = y, 칸 = x 순), 0 = 비움, 그 밖 = 메가타일 번호(우리 타일셋 `pieces`·`floor` 번호와 같은 체계 — WP0 이 `rnd6` 으로 확인).
  그 뒤에 물체·몬스터 층이 더 있을 수 있으나 읽지 않는다. 내용은 출력·저장하지 않는다.
- 덧그림 CEL(L1S): 폭 64, 아래 행부터, 바이트 `b < 0x80` 이면 b 개 색 복사, 아니면 `256 − b` 개 투명. 프레임 머리말 없이 바로 데이터.
- 투영(원작 기준점): 하위 타일 (x, y) 의 바닥 마름모 왼쪽 아래 = 화면 `((x − y)·32, (x + y)·16)`. 벽 기둥은 기준점에서 위로 `(조각 수 / 2)·32`px(L1 160px).
  이 게임의 월드 좌표는 4.1 `IsoMath` 가 정본이고, 이 식은 해석 확인용이다.

### A.4 SOL

하위 타일마다 1바이트. 비트: 0 Solid(걷기 막힘), 1 BlockLight, 2 BlockMissile(투사체 막힘), 3 Transparent, 4 TransparentLeft, 5 TransparentRight, 7 Trap(128).

- 원작의 "바닥" 판정 = Solid 도 BlockMissile 도 아님. 바닥 칸은 바닥 단을 먼저 그리고, 아니면 벽 단계에서 그린다 → 이 게임의 성질 `.` = 바닥 조각, 그 밖 = 기둥 그림(1.4 아레나).
- 성질 대조는 bit0·bit1·bit2 를 본다(v0.5 — v0.4 까지는 bit0·bit2, 1.4). `sol & 7` 이 6.11 의 8글자와 1:1 이다(13 → `x`, 15·159·175·191 → `X`). 다른 비트가 섞인 값이 흔하다.
  원작에서 bit1 은 빛·시야를 막는 비트다(이 게임의 시야 막힘, 4.11).
- **원본 SOL 오류**(DevilutionX 참고): L1 아치 조각 일부에 시야·투사체 막힘이 빠져 있다(고치지 않으면 아치 밑으로 투사체가 지나가고 시야가 샌다). 쓰는 메가타일의 칸만 `sol_known_diffs` 에 번호와 이유로 적는다(6.11).
  L3·L4 에도 같은 종류의 오류가 있다 — 그 층을 쓸 때 확인한다.
- 원작에는 SOL 말고도 "대각선 걸음은 두 옆 칸이 비어야 함"(코너 자르기 금지)이 있다 — 이 게임은 격자의 코너 자르기 금지가 대신한다(4.2).

### A.5 그리는 순서와 덧그림

- 원작 순서: ① 화면에 걸친 모든 바닥 칸의 바닥 삼각형 ② 화면 위 행부터(x + y 작은 순), 같은 행은 왼쪽부터, 칸마다 벽 조각(바닥 단 → 위 단) → 그 칸의 물체·유닛 → 아치 덧그림.
  이 게임은 ① 을 바닥 조각, ② 를 0b·4·5층(7.3·7.4)으로 옮긴다.
- L1 아치 덧그림: 하위 타일의 조각 번호가 정해진 목록에 있으면 L1S 의 해당 프레임을 그 칸 위에 덮는다(번호표는 `Table/tilesets.json` 의 `overlay`, 출처: DevilutionX 참고). L2 는 번호표가 다르다(단계 3 에 확인).
- 흙·막힌 칸은 바닥 단이 비고 위 단만 있어 그림이 32px 위로 떠 보인다 — 막힘은 원래 칸에 있는 것이 정상(4.2).
- 원작의 투명 구역(`TransList`)·거리별 빛 표(16단계)·색 순환(L3 용암·L4)·자동 지도(AMP)는 쓰지 않는다(7.6).

### A.6 소리

- 모두 RIFF PCM(형식 1), RIFF 안에 ADPCM 없음. diabdat: 모노 8비트 22050Hz 1004개, 모노 16비트 22050Hz 91개, 모노 8비트 11025Hz 4개, 모노 8비트 44100Hz 1개, 스테레오 16비트 3개(음악 등).
- 변환: 8비트(부호 없음) → 16비트 `(b − 128) << 8`, 표준 44바이트 머리로 다시 씀, 다른 덩어리 버림(1.4). 소리 색인의 표본 수 = 데이터 바이트 ÷ (채널 × 2).
- 음악 `music\dlvl{a..f}.wav`·`dtowne`·`dintro`(이미 16비트 스테레오), `dlvlb` 가 가장 길다(약 15MB PCM).
- (v0.6) 헬파이어 음악 `dlvle`(둥지)·`dlvlf`(지하실)는 `hfmusic.mpq`(스테레오 16비트). 헬파이어 몬스터 소리 `monsters\newsfx\*`, 대사 `sfx\hellfire\nakrul1~6`·`defiler6~8`.
  주인공 소리는 직업 폴더마다 철자가 섞여 있다(전사 `warior`·`wario`), 수도사는 `monk72` 가 없다. 소리는 머리만 읽었고 듣지 않았다(기획 열린 질문 29).
