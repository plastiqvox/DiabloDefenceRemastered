---
name: reborn-performance
description: Diablo Defence Reborn(DiabloDefenceRemastered)의 MonoGame DesktopGL 최적화와 실측에 쓴다. 프레임 끊김, 보스 첫 등장, 방·구역 전환 멈칫, GPU·VRAM, 렌더 해상도, 창모드·HDR 출력, 몬스터별 비용 또는 PERF_ROOM·PERF_HITCH·PERF_DIP 로그를 분석할 때 사용한다.
---

# Reborn 성능 측정

먼저 **특정 순간 한 장이 느린지, 같은 장면이 계속 느린지, 출력 형식을 확인하려는지** 구분한다. 기존 로그가 있으면 먼저 읽는다. 측정하지 않은 개선 폭이나 병목은 가설로 둔다. 경로는 게임 루트 기준이고, 아래 도구만 이 스킬 폴더에 있다.

## 같은 조건을 재현한다

1. `src/DiabloDefenceRemastered/DiabloDefenceRemastered.csproj`의 실제 패키지와 빌드 설정을 확인한다. 비교할 두 실행에서 코드 버전, Release 여부, 기기, 창 모드, 수직 동기화와 프레임 제한, 시드, 방·맵, 적 수, 주문, 시간 배율을 맞춘다. 같은 시드라도 행동이 갈라지면 같은 장면을 다시 찾는다.
2. `GRAPHICS`에서 실제 백버퍼와 VSync를, `RENDER`에서 `present`·`world`·`render_scale`을 확인한다. `src/DiabloDefenceRemastered.Core/Art/ArtScale.cs`의 가상 화면은 960×540이다. 예를 들어 에셋 배율이 충분한 QHD 창에서 3배 월드 타깃은 2880×1620이다. 창 크기만으로 비용을 환산하지 않는다.
3. 재현 실행이 필요하면 `src/DiabloDefenceRemastered.Core/Dev/DevOptions.cs`에서 인수를 확인한다. 예시로 `--autoplay --background --sound-device Realtek --seed 42 --room 1:9 --level 25 --weapons magic_missile:8,fireball:8 --god --window 2560x1440 --vsync off --quit-after 45`를 쓸 수 있다. 실제 대상 방과 플레이 시간에 맞춘다. `--level`이 없으면 레벨 1로 보스를 만나 측정이 일찍 끝날 수 있다. 시험 소리는 사용자가 쓰는 기본 장치로 내지 않고 `--mute`도 붙이지 않는다(2026-12-30 사용자 결정). 이름이 맞는 장치가 없으면 게임이 소리 없이 돈다. 동작 비교용 캡처·녹화와 성능 측정은 따로 실행한다.
4. Windows에서는 `~/agent-config-home/tools/Start-AgentTest.ps1`에 실행자·목적·시험용 작업 폴더·인수와 `-Wait`를 넘긴다. 개발 실행의 저장 보호를 확인하고 저장을 시험하면 비어 있는 시험용 `--save-dir`를 따로 쓴다. `src/DiabloDefenceRemastered/App/Log.cs` 기준 개발 실행 로그는 작업 폴더의 `logs/run-*.log`다. 사용자 창·저장·캐시를 공유하지 않는다.
5. 처음 실행과 같은 프로세스에서의 재등장을 나눠 반복한다. 프로세스를 다시 띄워도 운영체제 파일 캐시가 남을 수 있다. 동기화를 끈 비용 비교와 사용자 설정에서의 체감 검증은 따로 남긴다.

## 기존 로그 읽기

[read_perf.py](scripts/read_perf.py)는 표준 라이브러리만 쓴다. 아래 예시를 스킬 폴더에서 실행하거나 스크립트의 절대 경로를 쓴다. Windows에서 `python`이 Store 바로가기라면 `uv python find --offline 3.12` 또는 `$env:APPDATA/uv/python/`에서 실제 `python.exe`를 찾아 쓴다.

```sh
python -I -X utf8 scripts/read_perf.py --top 5 run.log
python -I -X utf8 scripts/read_perf.py --compare before.log after.log
```

`--log-ticks`로 만든 CSV와 `PERF_ROOM`이 담긴 실행 로그는 형식이 다르다. 이 도구의 입력은 후자다. 로그마다 JSON 한 묶음이 나온다. `run`은 로그 첫 줄의 시드, Release 여부, 데이터 해시, 실행 인수다. `settings`는 백버퍼·VSync·월드 크기·GPU 시각 질의 지원 같은 조건 줄이다. 두 로그의 `run`과 `settings`가 다르면 수치를 바로 견주지 않는다. 프레임 제한은 창 크기나 VSync를 함께 바꿨을 때의 `WINDOW` 줄에만 나오므로 따로 확인한다. 개발 실행에는 제한이 없다. `rooms`는 등장 순서 그대로다. 반복된 방과 `stage`를 합치지 않는다. `line`으로 원문을 찾는다. `exit_code`가 없거나 `skipped_lines`가 있으면 잘린 로그와 형식 변경부터 살핀다. 성능 줄이 전혀 없는 입력이 있으면 도구가 종료 코드 1을 반환한다. 값이 없으면 `null`이며 0으로 채우지 않는다. 로그 줄의 모든 칸은 `docs/architecture.md`의 "고정 로그 문장"에 있다.

`--compare`는 로그 둘을 받아 `condition_differences`(서로 다른 실행 조건)와 `rooms`·`crossings`의 전·후·차이를 낸다. 같은 구역이 여러 번 나오면 나온 차례끼리 짝짓고, 짝이 없는 기록은 `only_before`·`only_after`에 남긴다. 조건 차이 목록이 비어 있어도 적 수와 행동이 같았는지는 따로 확인한다. 한 번씩 잰 차이는 실행마다의 흔들림과 구별되지 않으므로 같은 조건을 세 번 안팎 되풀이한다.

- **방 통계** — `Core/Dev/PerfMeter.cs`의 `PerfRoom`은 입장 직후 약 0.5초를 제외한다. `Scenes/PlayScene.cs`는 유효 시간이 1초 이상인 방을 기록한다. `fps`, `low`(느린 1% 경계의 추정 FPS), `worst_ms`, `hitches`, `gpu_ms`를 같은 방끼리 본다. 잰 시간이 다르면 `hitches_per_min`으로 견준다. VSync를 켠 로그의 `fps`는 주사율에서 멈추므로 비용은 `gpu_ms`로 본다. `cpu`는 모든 코어를 합친 비율이라 낮아도 주 스레드가 꽉 찼을 수 있다. `reported_room_hitches`는 기록된 방의 33ms 초과 프레임 합이다.
- **방·구역 전환** — `PERF_ROOM`과 `PERF_HITCH`로 전환 멈칫의 합격을 판정하지 않는다. `PerfMeter`는 1초 넘는 공백을 로딩으로 보고 버린다. `Scenes/PlayScene.cs`의 `AttachWorld`가 기록을 새로 시작하고 첫 0.5초도 빠진다. 그래서 1.9초를 멈춰도 `hitches`는 0이다. 대신 `crossings`를 본다. `PERF_CROSS` 줄(`Core/Dev/PerfCrossing.cs`)에서 온 것으로, 넘어가기 시작한 때부터 들어선 뒤 2초까지 로딩 화면을 포함한 모든 장을 잰다. `docs/soulslike-draft.md` 10절의 33ms 기준은 이 `worst_ms`로 판정한다. `load`가 `instant`이면 자동 조작이나 `--quit-after` 실행이 로딩 화면 없이 한 장에 모두 읽은 것이므로 사람 판의 `screen`과 견주지 않는다. 로딩 화면이 없는 이어진 구역은 미리 읽기를 시작할 때 `Start`, 경계를 넘을 때 `Arrive`를 부르도록 시험판에 연결해야 잡힌다. `PERF_CROSS`가 없는 로그는 전환을 미측정으로 보고한다. 무엇이 오래 걸렸는지는 `loads`의 `ROOM3D`(방 메시를 읽은 시간)와 `ASSETS`(그림을 준비한 시간)의 `load_ms`로 좁힌다.
- **상세 표본** — `hitch_sample_count`는 상세 로그 수다. 초당 한 번으로 제한되므로 전체 끊김 횟수와 다르다. `slowest_samples`는 기록된 표본 중 느린 순서다. `prev_rest_ms`는 이전 장의 HUD 마무리, `between_ms`는 화면을 내보낸 뒤 다음 갱신까지(창 이벤트, 뒤에서 읽은 그림 올리기, 프레임 제한의 대기)다. `other_ms`는 `frame_ms`에서 이 둘과 `update_ms`·`draw_ms`·`prev_present_ms`를 뺀 값이라 0에 가깝다. 두 칸이 없는 옛 로그에서는 `other_ms`에 그 시간이 들어 있다. `dips`에는 반 초 평균이 55FPS 아래이면서 방 평균의 80%에 못 미친 구간만 남는다. 처음부터 끝까지 느린 방은 평균도 함께 낮아 잡히지 않으므로 `fps`와 `gpu_ms`로 찾는다. 오버레이·캡처 중에는 집계가 제한된다.
- **GPU** — `Rendering/GpuProbe.cs`가 OpenGL 시각 질의 결과를 몇 프레임 뒤에 읽는다. 상세 로그에 나중에 붙인 `gpu_ms`를 쓴다. 당장 보이는 `FrameMs`를 현재 프레임에 대입하지 않는다. 방을 떠나거나 드라이버가 지원하지 않으면 값이 빌 수 있다. 어느 단계가 비싼지는 `rooms`의 `gpu_stages`(로그 `PERF_GPU`, 방 평균 ms)로 본다. 플레이 중에는 콘솔 `perf gpu`가 같은 값을 표로 띄운다. 단계 목록은 `Core/Dev/DrawStages.cs`에 있다. 그리는 일을 새로 더하면 그 뒤에서 `GpuProbe.Mark`를 부른다. 부르지 않으면 다음 단계의 시간에 섞인다. `gpu`는 시간으로 추산한 비율이고 `vram_mb`에는 다른 프로세스의 사용량이 포함된다.

스킬 안의 `Core/`는 `src/DiabloDefenceRemastered.Core/`, `Scenes/`·`Rendering/`·`Loading/`·`Shaders/`는 `src/DiabloDefenceRemastered/` 아래다.

## 원인을 가르는 비교

| 관찰 | 다음에 확인할 것 |
|---|---|
| 특정 보스 첫 등장만 느리다 | `texture_ms`, `slowest_texture`, `slowest_ms`, `pause_ms`, `play_save_ms`를 본다. `Loading/ArtServices.cs`의 보스 체력바처럼 파일 읽기와 최초 준비가 모두 끝나는지 본다. 미리 읽었다면 방 입장 시간과 메모리 증가도 잰다. |
| 적 수가 늘수록 느리다 | 같은 적 수와 점유 면적에서 `update_ms`·`draw_ms`·`gpu_ms`를 분리한다. 적 종류 또는 렌더 단계 하나만 바꾼다. 삼각형 수 외에 개체당 갱신, 그림자, 반투명 중첩, 화면을 덮는 픽셀 수, 타깃 교체와 드로 호출을 본다. |
| CPU 쪽 그리기나 화면 교체가 길다 | `draw_ms`에는 GPU를 기다린 시간도 들어가므로 `gpu_ms`와 함께 본다. `prev_present_ms`는 이전 화면 교체 시간이다. 0이어도 동기화 대기가 없다는 뜻은 아니다. 2027-01-02 로그에서 VSync를 켠 멈칫 3건은 모두 0.0이었고 `other_ms`가 12~19ms였다. 새 로그에서는 그 시간이 `prev_rest_ms`와 `between_ms`로 나뉜다. `draw_ms`가 길면 `cpu_top`(그 장에서 CPU가 오래 걸린 단계)을 본다. CPU가 명령을 늦게 보내면 기다린 시간이 같은 단계의 `gpu_top`에도 들어가므로 둘을 함께 본다. 이전 장의 GPU가 밀렸는지는 `before_gpu_ms`로 본다. 텍스처 업로드와 `Rendering/UploadWait.cs`의 실제 적용 로그도 확인한다. `gpu_ms`와 `texture_ms` 같은 하위 작업은 다른 시간과 겹치므로 더해서 프레임 시간으로 보고하지 않는다. |
| 해상도에 따라 GPU 시간이 크게 변한다 | 월드 크기를 확인하고 같은 프레임에서 광원·안개·블룸 등 한 단계씩 비교한다. 첫 셰이더 사용 비용과 안정 구간을 나눈다. GPU 값이 없으면 해상도 변화만으로 병목을 확정하지 않는다. |

## 이미 겪은 함정

- **셰이더를 미리 묶지 않는다.** MonoGame은 프로그램을 링크할 때마다 정점 셰이더의 속성 자리를 덮어쓴다. 한 정점 셰이더를 여러 픽셀 셰이더와 미리 묶었더니 주인공이 검게 나왔다(2027-01-02).
- **첫 전투에서 튀는 장은 JIT부터 의심한다.** 처음 불린 C# 함수를 그 자리에서 컴파일하느라 한 장에서 16ms를 넘겼다. `App/CodeWarmup.cs`가 로딩 중에 미리 컴파일한다. `WARMUP` 줄이 없거나 `failed`가 늘었는지 본다. 제네릭은 미리 컴파일되지 않는다.
- **깊이를 먼저 그리는 빠른 길은 NVIDIA에서만 쓴다.** `Rendering/RoomMesh.cs`가 다른 회사 카드에서는 여유를 둔 느린 길을 고른다. 그쪽은 실제 기기로 확인하지 못했으므로 조건을 넓히지 않는다.
- **화질이 바뀌는 안은 먼저 묻는다.** 내부 해상도, 그림자, 그늘을 줄이기 전에 화면이 그대로인 낭비부터 찾는다. 같은 그림인지는 같은 시드로 전후 빌드를 녹화해 모든 장을 견준다. 불티 같은 무작위 입자가 있으면 같은 빌드끼리도 다르다.
- **다른 게임 창이 떠 있으면 재지 않는다.** 다른 세션의 시험 실행이나 빌드, Blender가 GPU와 CPU를 나눠 쓴다. 측정 전후로 프로세스를 확인한다.

## HDR과 창모드

`HDR scene=...`은 `Rendering/HdrScene.cs`의 내부 렌더 경로만 뜻한다. 모니터로 HDR이 나가는지는 백버퍼 형식과 출력 색 공간, OS와 모니터 상태를 따로 확인하기 전에는 지원한다고 적지 않는다. `ToneMap`의 검사 모드처럼 GPU 픽셀을 읽어 오는 프레임은 비용 비교에서 뺀다.

## 보고

장면과 반복 횟수, 전후 수치와 변동 폭, 숨은 비용이 옮겨간 곳, 같은 조건의 화질·예고·입력 검증 여부를 적는다. 새로 잰 값, 과거 로그, 합성 시험을 표시한다. 수치가 없는 항목은 무엇을 더 재야 하는지 남긴다. 구역을 나눠 읽는 구조를 새로 짤 때는 게임 저장소의 `docs/references/external-skills.md`에 있는 `world-streaming`을 참고한다.
