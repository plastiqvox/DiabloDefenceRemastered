# Diablo Defence Remastered

2011년에 C# WinForms 로 만든 개인 프로젝트 "DiabloDefence" 를 새로 설계해 다시 만드는 프로젝트.
어두운 납골당의 방을 하나씩 깨며 키 주문으로 언데드 무리와 보스를 쓰러뜨리는 등각 시점 액션 로그라이트다.

## 원작 (2011)

![원작 DiabloDefence 플레이 화면](docs/media/original-gameplay.webp)

원작 코드를 그대로 돌려 녹화한 화면이다. 클릭으로 이동하고, 우클릭으로 매직 미사일·파이어볼을 쏜다.

## 리마스터 (진행 중)

![리마스터 초기 플레이 화면](docs/media/remastered-gameplay.gif)

2026-11-11 초기 판의 화면이다. 그 뒤로 공격 방식(자동 공격 → 키 주문)과 방·캐릭터 그림이 바뀌어 지금 모습과 다르다.

- **한 판**: 납골당 방 9개. 방을 깨고 문에 걸린 보상을 골라 다음 방으로 간다. 5번 방 모르덴, 7번 방 이셀라, 9번 방 아르켄이 보스다.
- **주문**: 불·냉기·번개 주문 22종 중 네 개를 골라 키로 쏜다. 마나와 스태미나를 나눠 쓴다.
- **성장**: 판 안에서는 레벨업 능력치·주문 강화·패시브·장비, 판이 끝나면 모은 어둠 파편으로 마을에서 영구 강화.

| 키 | 동작 |
|---|---|
| 방향키 · `Shift` · `Space` | 걷기 · 달리기 · 회피 |
| `Q` `W` `E` `R` | 주문 |
| `F` | 짧게 = 대상 고정·다음 대상, 길게 = 고정 해제 |
| `A` `S` `D` | 체력·마나·회복 물약 |
| `Tab` · `K` · `Esc` | 미니맵 · 마법 트리 · 일시정지 |

## 원작에서 바꾼 것

- **장르**: 클릭 이동·우클릭 공격의 디펜스 → 키 주문과 회피로 싸우는 방 단위 액션
- **엔진**: WinForms + GDI+ → .NET 9 + MonoGame (고정 틱 시뮬레이션, 보간 렌더, GPU 스프라이트 배치)
- **이동·길찾기**: 정수 픽셀·틱 단위 이동 → 실수 좌표·초당 속도. 무리는 플로우 필드, 보스·정예는 A*
- **맵**: 충돌 정보가 없던 맵 → 벽·기둥이 있는 방. 같은 정의로 길찾기 격자를 만든다
- **구조**: 유닛 종류마다 if/else 로 복사하던 코드 → 데이터 정의(적·주문·패시브·스테이지)를 더하면 늘어나는 구조
- **그림**: 주인공·몬스터·보스·방을 직접 만든 그림으로 바꾸고 있다. 남은 원작 그림·소리는 아래 방법으로 가져온다

## 문서

| 문서 | 내용 |
|---|---|
| [게임 기획과 제작 자료](https://app.notion.com/p/4458cc968cd181ce8d10ec8bb03881a8) (비공개 노션) | 2026-12-29 기준 게임 개요부터 공개 자료까지 10개 항목. 이야기 콘티, 보스·주문별 GIF, 성장 실측과 음원을 현재 구현·시험판·기획으로 구분해 정리 |
| [docs/gdd.md](docs/gdd.md) | 기획서 — 게임 규칙과 그렇게 정한 이유. 지금 들어 있는 것은 14절 |
| [docs/story.md](docs/story.md) | 이야기 초안 — 아직 게임에 들어가지 않음 |
| [docs/architecture.md](docs/architecture.md) | 설계서 — 코드 구조와 형식 |
| [docs/brief.md](docs/brief.md) | 처음 요구사항, 원작 분석, 그림 자원 표 |
| [docs/skill-icon-art.md](docs/skill-icon-art.md) | 주문·패시브 아이콘 만드는 방법 |
| [그래픽·전투 자료 색인](docs/references/README.md) · [AAA 그래픽 사례](docs/references/aaa-graphics.md) | 배경·캐릭터·마법 이펙트의 공식 제작 자료, 비교 그림과 우리 게임에서 시험할 항목 |
| [원소 마법 레퍼런스](docs/references/spell-benchmark.md) · [시전 자료실](docs/references/spell-benchmark.html) | 패스 오브 엑자일 1·2와 디아블로 3·4 비교. 전투 방식별 주문 후보 60개와 원작 출처는 마크다운, 캡처·영상은 HTML에서 확인 |
| [주문 이펙트와 시전 동작 레퍼런스](docs/references/spell-effects.md) | 패스 오브 엑자일 2의 시전 영상을 60프레임으로 재고 우리 주문과 비교 |
| [보스 동작 레퍼런스](docs/references/boss-benchmark.md) | 다크 소울 3, 엘든 링, 노 레스트 포 더 위키드, 패스 오브 엑자일 2의 보스 공격과 문지기 기사 비교 |
| [tools/BalanceRun/README.md](tools/BalanceRun/README.md) | 화면 없이 여러 판을 돌려 밸런스를 재는 도구 |

## 그림·소리 자원

디아블로 1 그림·소리는 Blizzard Entertainment 의 저작물이라 이 저장소에 넣지 않는다(가져온 결과도 `.gitignore` 로 막는다).
원작 디아블로 1 의 `diabdat.mpq` 와 원작 DiabloDefence 실행 파일을 가지고 있으면, 클론한 뒤 한 번 아래 명령으로 `src/DiabloDefenceRemastered/Assets/` 를 채운다.
원본 파일은 읽기만 한다.

```powershell
powershell -ExecutionPolicy Bypass -File tools\import-all.ps1 -Diabdat "<디아블로 폴더>\diabdat.mpq" -Exe "<원작 경로>\bin\Debug\DiabloDefence.exe"
```

- 원작 exe 그림(`tools\import-assets.ps1`)을 먼저, 그다음 `diabdat.mpq`(`tools\DiabloAssetImporter`)를 가져온다. 두 번째 실행부터는 캐시로 빨리 끝난다.
- 헬파이어 MPQ(`hellfire.mpq`·`hfmonk.mpq`·`hfmusic.mpq`·`hfvoice.mpq`)는 `diabdat.mpq` 와 같은 폴더에 있으면 저절로 쓴다. 없으면 그 내용만 꺼진다.
  다른 폴더면 `-Hellfire "<폴더>"`, 헬파이어 없이 가져오려면 `-SkipBundles all`.
- 자세한 옵션·종료 코드는 `docs/architecture.md` 1.4.
- 빛 셰이더는 빌드 때 저장소 로컬 도구 `dotnet-mgfxc`(`.config/dotnet-tools.json`)로 컴파일한다. 첫 빌드가 `dotnet tool restore` 로 받아 온다(Windows).

### AI 확대(선택)

`-Upscale realesrgan-x4plus` 를 주면 맵 그림과 큰 몬스터를 [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN) ncnn-vulkan 으로 확대한 그림으로 가져온다(기본은 끔 — 원본 픽셀).
가져오기 도구는 이 프로그램을 내려받지 않는다. 쓰려면 직접 받는다.

- 받는 곳: Real-ESRGAN 의 GitHub 릴리스 **v0.2.5.0** 의 Windows 판 `realesrgan-ncnn-vulkan-20220424-windows.zip`(BSD-3-Clause). 도구는 이 판의 파일 해시만 받아들인다.
- 풀 곳: `%LOCALAPPDATA%\DiabloDefenceRemastered\realesrgan-ncnn-vulkan\`(기본값, 저장소 밖). 다른 폴더면 `-UpscaleBin "<폴더>"`.
  `dotnet run --project tools/DiabloAssetImporter -- upscaler-check` 로 해시·Vulkan 런타임·GPU 를 먼저 확인할 수 있다.
- 확대를 못 하면(파일 없음·해시 다름·Vulkan 런타임 없음·실패) 원본 픽셀로 가져오고 경고를 보인다.
- 이 프로그램은 저장소·`Assets`·가져온 결과 어디에도 들어가지 않고 배포하지 않는다.

## 제3자 고지

| 구성 요소 | 쓰는 곳 | 라이선스 |
|---|---|---|
| [MonoGame](https://github.com/MonoGame/MonoGame) `MonoGame.Framework.DesktopGL` | 게임 | Ms-PL |
| [FontStashSharp](https://github.com/FontStashSharp/FontStashSharp) | 게임 | Zlib |
| [War3Net](https://github.com/Drake53/War3Net) `War3Net.IO.Mpq`(`War3Net.IO.Compression`·`War3Net.Common` 포함)·[SharpZipLib](https://github.com/icsharpcode/SharpZipLib) | 가져오기 도구(MPQ 읽기) | MIT |

Real-ESRGAN ncnn-vulkan(BSD-3-Clause)은 사용자가 따로 받아 쓰는 선택 프로그램이라 이 저장소에 들어 있지 않다.
