# 캐릭터 프레임 제작과 배율 보정

## 불타는 해골

작업 폴더는 `art-previews/DiabloDefenceRemastered/burning-charge-1223r/painted`이다. 도감 원화 `model.png`를 기준으로 납골당 일반 몬스터처럼 남·남서·서·북서·북 5방향을 2D로 그렸다. 제작 지시문과 원화는 `source`에 있다.

```sh
dotnet run --project tools/UnitScalePack -c Release -- --burning-dead <work> <work>/pack
```

5×5 시트마다 달리기 10장, 대기 2장, 점화 8장, 사망 5장이 들어간다. 발 기준점 (80, 136)을 중심으로 좌우를 반전해 8방향을 만든다. `review`에서 손끝과 접지를 확인한 뒤 `pack`의 기본판과 4배판을 함께 설치한다. 점화 자세를 바꾸면 `OssuaryPose.IgnitionHeight`에 기록한 갈비뼈 높이도 확인한다.

서쪽은 팔을 바로잡은 `profile.png`를 쓴다. 대각선 달리기는 `stride.png`의 앞 두 줄이 남서쪽, 뒤 두 줄이 북서쪽이다. `BurningPack.cs`의 보폭 순서와 `StepOffsets`는 이 원화 기준이다.

## 납골당 해골·방패 해골·좀비

해골과 방패 해골의 작업 폴더는 `art-previews/DiabloDefenceRemastered/ossuary-undead-2026-12-17-e6c45ad5`이다. `dotnet run --project tools/UnitScalePack -c Release -- --ossuary <work> <output>`으로 제작한다. 이 명령이 함께 만드는 구형 좀비는 설치에서 제외한다.

마른 좀비는 `art-previews/DiabloDefenceRemastered/withered-zombie-2026-12-17-bdd01651`에서 `dotnet run --project tools/UnitScalePack -c Release -- --withered <work> <output>`으로 제작한다. `model.png`가 체형 기준이고 `source/stride.png`는 대각선 걸음과 북서쪽 준비 자세를 보완한다. 대기 높이는 논리 66px이고 발 기준점은 (80, 136)이다.

`source`의 `bone`, `guard`, `flesh` 시트는 남쪽부터 북쪽까지 5방향을 담고 나머지 3방향은 발 축을 기준으로 반전한다. 각 방향에 걷기 10장, 대기 2장, 공격 8장, 사망 5장이 있다. 좀비는 `clasp.png`에서 방향별 붙잡기 5장을 더 쓴다. `review` 검수 후 기본판과 4배판의 PNG 한 장씩과 JSON을 함께 설치한다.

## 납골당 적 대기 10장·무덤지기 걷기 10장 (2026-12-22)

```sh
dotnet run --project tools/UnitScalePack -c Release -- --idle src/DiabloDefenceRemastered/OwnAssets <출력 폴더> <검수 폴더>
```

설치된 4배 시트 `bone`·`guard`·`flesh`·`gravedigger`에서 `ossuary_idle` 한 묶음(2페이지)을 만든다. 입력 시트는 고치지 않으므로 같은 입력에 다시 실행해도 결과가 누적되지 않는다. 입력 시트의 대기나 무덤지기 걷기를 바꿨으면 이 명령도 다시 실행한다.

- 대기(`IdlePack.cs`): 대기 첫 장을 발 기준점은 고정하고 가슴·머리·팔이 시간차를 두고 움직이도록 휘어 10장을 만든다. 마지막 장은 첫 장으로 이어진다.
- 걷기(`Tween.cs`): 원래 5장 사이마다 중간 자세를 하나 넣는다. 두 장을 움직임대로 맞춘 뒤 어긋난 넓이가 1%를 넘으면 섞지 않고 앞 장의 몸통만 반 걸음 옮긴다. 이때 다리는 앞 장의 자세를 한 박자 더 유지한다. 짝마다 어긋난 비율과 선택한 방식을 출력한다.

검수 폴더의 방향별 시트를 확인한 뒤 출력의 `monsters`와 `remaster/own/monsters`에서 PNG 2장과 JSON을 함께 설치한다. `remaster/overlay-own.json`에 세 파일이 있어야 한다. 다리까지 새로 움직이는 보행은 중간 자세 원화를 따로 그려야 한다.

## 몰락한 현왕 아르켄

작업 폴더는 `art-previews/DiabloDefenceRemastered/arken-2026-12-16`이다. `reference.png`, `prompts.txt`, `source`에 원화와 제작 지시를 보관한다.

`dotnet run --project tools/UnitScalePack -c Release -- --arken <work> <output>`으로 제작한다. `king0.png`부터 `king4.png`까지 4열 6행에 보행·지팡이·시전·사망 동작이 들어 있다. `stride.png`로 정면과 남서쪽의 반대발 걸음을 보완하고 `idle.png`로 대기 동작을 만든다. 옆과 사선은 발 축을 기준으로 반전한다.

### 지팡이 3연타 (2026-12-24)

```sh
dotnet run --project tools/UnitScalePack -c Release -- --arken-combo G:/Workspace/art-previews/DiabloDefenceRemastered/arken-combo-1224 src/DiabloDefenceRemastered/OwnAssets src/DiabloDefenceRemastered.Core/Art/RoyalStaffTable.cs
dotnet run --project tools/SpriteSockets -c Release -- tools/SpriteSockets/skeleton_king.json src/DiabloDefenceRemastered/OwnAssets <검수 폴더>
```

`d0`(아래)부터 `d4`(위)까지 `fix`에 지팡이 없는 몸 48장이 등록을 마친 칸(640×544, 발 (320, 444), 논리 크기의 2배)으로 들어 있다. `grip.json`은 장마다 그린 주먹의 자리, `staff.json`은 동작 모형에서 뽑은 지팡이 궤적이다. 명령은 시트 두 장과 게임이 읽는 표(`RoyalStaffTable.cs`)를 함께 만든다. 한쪽만 바꾸면 손과 지팡이가 어긋나므로 표를 손으로 고치지 않는다. 몸을 바꾸면 촉수 자리표도 다시 만든다.

동작은 `model`의 Blender 스크립트로 세운 뼈대에서 먼저 정하고 `scripts`로 방향별 안내 그림을 뽑은 다음 그렸다. 장마다 1/15초로 고정하며, 타격은 0부터 세어 7·16·29번 장에서 일어난다.

논리 칸 256×256의 발 기준은 (128,232)다. 8방향마다 걷기 8장, 공격 8장, 시전·사망·대기 각 4장이다. 공격 5번째, 시전 4번째에 판정이 난다. `review` 검수 후 `bosses`와 `remaster/own/bosses`의 `skeleton_king` 4페이지와 JSON을 함께 설치한다. 목록은 `remaster/overlay-own.json`의 해당 항목만 맞춘다.

## 모르덴 (2026-12-25)

모르덴은 시트로 묶지 않는다. 처음에는 여덟 방향 그림을 한 시트(`morden_body`)로 묶어 썼지만 2026-12-27에 아래 "모르덴의 3D 몸"으로 바꾸고 시트를 지웠다. 3D 몸은 이 그림의 윤곽과 색에 맞춰 만들었으므로 그림은 원본으로 남긴다.

그림은 `G:/Workspace/art-previews/DiabloDefenceRemastered/morden-moves-1225`의 `frames/<구간>/d<방향>_<장>.png`이고 등록을 마친 칸(504×432, 발 (252, 348), 논리 크기의 3배)이다. 방향은 0(정면)부터 왼쪽으로 돌아 7(오른쪽 앞)까지 여덟이고 반전하지 않는다. `seg.json`은 구간의 순서와 장 수다. 순서나 장 수를 바꾸면 `MordenBody`의 구간 표도 함께 고친다.

동작은 `model`의 Blender 스크립트로 세운 뼈대에서 먼저 정하고, `scripts/track.mjs`가 주먹·입·배·발의 자리를 뽑아 `MordenBodyTable.cs`를 쓴다. 그림은 방향별 안내 그림을 뽑아 그린 다음 `paint`의 스크립트로 배경을 빼고 발 기준점과 색을 맞췄다. 동작의 시각을 바꾸면 표와 그림, 3D 몸, 살 지도를 함께 다시 만든다.

## 모르덴의 살 (2026-12-31)

온몸의 살이 어디가 얼마나 무른지를 담은 `bosses/morden_fat.map`을 만든다. 완성된 `morden.flesh`와 모형의 뼈 무게(`body.npz`)만 읽으므로 몇 초면 끝난다. numpy, scipy, brotli가 든 Python 3.12로 부른다. 그림 경로를 덧붙이면 무른 정도를 색으로 보여 준다(붉을수록 무르다).

```sh
python -X utf8 G:/Workspace/art-previews/DiabloDefenceRemastered/morden-moves-1225/mesh3d/fat.py src/DiabloDefenceRemastered/OwnAssets/bosses/morden.flesh src/DiabloDefenceRemastered/OwnAssets/bosses/morden_fat.map 살펴볼그림.png
```

부위마다 무른 정도, 초당 흔들림, 가장 멀리 밀리는 거리는 `fat.py`의 `SOFT` 표에 있다. 전체 세기는 게임의 `FleshJelly.Sway`로 바꾼다. `morden.flesh`의 점이 바뀌면 이 파일도 다시 만든다. 어긋나면 `FleshJellyTests`가 잡는다.

## 모르덴의 3D 몸 (2026-12-27)

게임이 읽는 파일은 `bosses/morden.flesh`(자세와 밝기)와 `bosses/morden.skins`(살결)이다. 도구와 원본은 `G:/Workspace/art-previews/DiabloDefenceRemastered/morden-moves-1225/mesh3d`에 있고, 굽는 순서는 그곳의 `README.md`를 본다. 거기서 `out`에 나온 PNG 열 장은 이 명령으로 묶는다.

```sh
dotnet run --project tools/UnitScalePack -c Release -- --morden-skins G:/Workspace/art-previews/DiabloDefenceRemastered/morden-moves-1225/mesh3d/out src/DiabloDefenceRemastered/OwnAssets/bosses/morden.skins
```

그림마다 줄인 그림까지 만들어 BC3로 압축하고 채널당 오차를 적는다. 2 안팎이 정상이다. 동작의 장 수를 바꾸면 `.flesh`를 다시 만들고 살 지도도 새로 굽는다. 어긋나면 `FleshMeshTests`와 `FleshJellyTests`가 잡는다.

## 이셀라 (2026-12-25)

이셀라도 시트로 묶지 않는다. 처음의 여덟 방향 그림(`isella-moves-1225`의 `frames`)과 그 그림에서 겉면을 옮긴 2026-12-28의 몸은 게임이 더는 쓰지 않지만, 동작 모형(`isella-moves-1225/model`)은 지금 몸도 그대로 쓴다.

## 이셀라의 3D 몸 (2026-12-31)

게임이 읽는 파일은 `bosses/isella.rig`(몸, 뼈의 틀, 물리로 푸는 점)와 `bosses/isella.skins`(망토·치마·머리카락·쇠붙이의 그림)이다. 도구와 원본은 `G:/Workspace/art-previews/DiabloDefenceRemastered/isella-3d-1231`에 있고, 굽는 순서는 그곳의 `README.md`를 본다. `.rig`는 거기서 만든 `out/isella.rig`에 아래 "이셀라와 무덤지기의 덧칠"의 색을 넣어 옮긴다. 그림 넷은 이 명령으로 묶는다.

```sh
dotnet run --project tools/UnitScalePack -c Release -- --isella-skins G:/Workspace/art-previews/DiabloDefenceRemastered/isella-3d-1231/skins src/DiabloDefenceRemastered/OwnAssets/bosses/isella.skins
```

압축과 오차 표시는 모르덴과 같다. 동작의 시각이나 장 수를 바꾸면 `IsellaBody`의 구간 표, `.rig`, `IsellaBodyTable.cs`(도구의 `spots.py`가 쓴다)를 함께 고친다. 어긋나면 `IsellaRigTests`와 `IsellaBodyTests`가 잡는다.

## 도끼 해골의 3연타 (2026-12-25)

```sh
W=G:/Workspace/art-previews/DiabloDefenceRemastered/skeleton-combo-1225
dotnet run --project tools/UnitScalePack -c Release -- --bone-combo $W/frames $W/tab src/DiabloDefenceRemastered/OwnAssets src/DiabloDefenceRemastered.Core/Art/BoneAxeTable.cs
```

새로 그린 그림이 아니다. 설치된 `bone` 시트의 공격 그림을 관절마다 오려(`paint/g`) 동작 모형(`model/combo.py`)에 맞춰 움직이고 Blender로 구웠다. `frames/d<방향>/<장>.png`는 704×704 칸(논리 크기의 4배, 발 (352, 496)) 78장이고, 도구가 3배인 528×528로 줄여 담는다. 방향은 0(정면)부터 왼쪽으로 돌아 4(뒷면)까지 다섯이고 나머지 셋은 반전한다.

동작을 바꾸면 `paint`에서 그림과 표를 함께 다시 만든다. 왼쪽 옆(2)만 조각이 달라 동작 모듈이 `side3`이고(`DIR`을 주지 않는다) 나머지는 `dirs`다.

```sh
DIR=<0·1·3·4> blender -b --factory-startup --python-exit-code 1 -P draw2.py -- <frames 폴더>/d<방향> all 4 dirs
blender -b --factory-startup --python-exit-code 1 -P draw2.py -- <frames 폴더>/d2 all 4 side3
DIR=<0~4> blender -b --factory-startup --python-exit-code 1 -P blade.py -- <tab 폴더>/b<방향>.json
```

`blade.py`는 쥔 손과 날의 두 귀, 바닥에서 들린 높이, 가슴이 옮겨 간 만큼, 나아간 거리를 뽑는다. 도구는 이 값으로 `BoneAxeTable.cs`를 쓰고 시트를 `monsters/bone_combo`로 압축한다. 쪽마다 적는 PSNR은 34dB 안팎이 정상이다. 타격 시각을 바꾸면 `BoneAxe`의 `Blows`·`Winds`도 고친다. `near.py`는 연타를 멈출 때 이어 붙일 장을 찾는다.

## 좀비의 공격 (2026-12-25)

```sh
W=G:/Workspace/art-previews/DiabloDefenceRemastered/zombie-maul-1225
dotnet run --project tools/UnitScalePack -c Release -- --zombie-body $W/frames $W/tab.json src/DiabloDefenceRemastered/OwnAssets src/DiabloDefenceRemastered.Core/Art/ZombieBodyTable.cs
```

새로 그린 그림이 아니다. 좀비 원화(`withered-zombie-2026-12-17-bdd01651/source`)를 관절마다 오려 동작 모형(`model/moves.py`)에 맞춰 움직이고 Blender로 구웠다. `frames/<동작>/d<방향>_<장>.png`는 528×528 칸(논리 크기의 3배, 발 (264, 372))이고 동작은 `flail` 62, `lunge` 84, `miss` 62, `feign` 70, `crawl` 36, `snatch` 54, `snatch2` 10, `perish` 30장이다. 방향은 0(정면)부터 왼쪽으로 돌아 4(뒷면)까지 다섯이고 나머지 셋은 반전한다. 장 수나 순서를 바꾸면 `ZombieBody`의 구간과 `ZombieBodyPack`의 `Moves`를 함께 고친다. 쪽마다 적는 PSNR은 34~35dB가 정상이다.

동작을 바꾸면 그림과 표를 함께 다시 만든다. 2,040장에 약 5분이 걸린다. Blender는 한 번에 넷까지만 띄운다. 더 띄우면 비디오 메모리 12GB가 차서 멈춘다.

```sh
sh $W/paint/all.sh <frames 폴더>
TABLE=<tab.json> blender -b --factory-startup -P $W/model/zom.py -- . flail 2 1
```

## 무덤지기의 3D 몸 (2026-12-31)

게임이 읽는 파일은 `monsters/gravedigger.rig`(몸, 뼈의 틀, 물리로 푸는 점)와 `monsters/gravedigger.skins`(앞치마·치마·머리카락·쇠붙이의 그림)이다. 도구와 원본은 `G:/Workspace/art-previews/DiabloDefenceRemastered/gravedigger-3d-1231`에 있고, 굽는 순서는 그 폴더의 `README.md`에 있다. 천 그림만 다시 묶을 때는 아래를 쓴다.

```sh
dotnet run --project tools/UnitScalePack -c Release -- --grave-skins G:/Workspace/art-previews/DiabloDefenceRemastered/gravedigger-3d-1231/skins src/DiabloDefenceRemastered/OwnAssets/monsters/gravedigger.skins
```

## 이셀라와 무덤지기의 덧칠

방향마다의 천·머리카락 덧칠 여덟 장(`_0.png`~`_7.png`)은 `--weave-paint <폴더> <나올 파일>`로 `bosses/isella.paint`와 `monsters/gravedigger.paint`에 묶는다. 몸의 점 색은 `.rig` 안에 있다. `bind.py`가 만든 `.rig`에는 덧칠 전의 색이 들어 있으므로, 몸을 다시 구웠으면 아래 폴더의 `pack.sh`로 덧칠한 색을 넣은 파일을 만들어 옮긴다. 도구와 원본은 `G:/Workspace/art-previews/DiabloDefenceRemastered/paint-full-0101`에 있다.

## 구울의 3D 몸 (2027-01-01)

게임이 읽는 파일은 `monsters/ghoul.rig` 하나다. 몸과 뼈의 틀, 점마다의 덧칠 색이 모두 들어 있다. 도구와 원본은 `G:/Workspace/art-previews/DiabloDefenceRemastered/ghoul-3d-0101`에 있고, 굽는 순서는 그 폴더의 `README.md`에 있다.

## 무덤지기 (이전 2D 시트)

지금은 3D 몸을 읽지 못했을 때만 쓴다.

`dotnet run --project tools/UnitScalePack -c Release -- --gravedigger <work> <output>`

작업 폴더는 `art-previews/DiabloDefenceRemastered/gravedigger-20261215/sweep-decay`다. `source/grave0.png`부터 `grave4.png`까지의 5×5 원화에서 걷기·내려찍기·파내기·대기를 가져온다. `source/arc0.png`부터 `arc4.png`까지의 4×4 원화는 위 두 줄이 휘두르기, 아래 두 줄이 부패하며 쓰러지는 동작이다. 옆과 뒤에서 본 휘두르기는 `source/profile.png`로 보완한다.

걷기는 키 중앙값으로, 휘두르기와 사망은 시작 자세로 배율을 잡아 동작 중 유지한다. 발 기준은 1배에서 아래쪽 경계 y=139로 같고, 삽 끝이 잘리지 않게 휘두르기 셀만 224×160으로 넓힌다. 1배·4배 팩은 출력 폴더에, 검수 시트는 작업 폴더의 `review`에 저장한다.

## 블랙애시 2D 원화 팩

작업 폴더는 `art-previews/DiabloDefenceRemastered/ash-archer-*/painted-2d/production`이다. `source`에 방향별 원화와 프롬프트를, `backup`에 교체 전 팩을 보관한다.

```sh
dotnet run -c Release --project tools/UnitScalePack -- --blackash-2d <작업 폴더> <별도 출력 폴더>
```

`PaintedBlackash.cs`는 대기 9장, 걷기 8장, 사격·소환·사망 각 16장을 5방향에서 읽는다. 정면부터 뒤까지의 원화에 대각선과 옆모습을 발 축 기준으로 반전한 3방향을 더한다. 비대칭 장비도 반전된다. 보행은 `move`의 첫 두 행과 `step`의 반대발 동작을 사용한다. 시트별 배율과 색 보정은 동작 중 고정한다. 등록 기준은 4배 칸 640×640의 (320,544)이며 기존 12번째 프레임 발사 판정을 유지한다.

1·2·4배에서 빈 칸과 프레임 중복, 등록 범위를 검사한다. `review`의 방향별 시트와 시험판을 확인한 후 출력의 `bosses`, `remaster/own/bosses`에서 블랙애시 PNG 3장씩과 JSON을 함께 설치한다. `remaster/overlay-own.json`에 세 번째 페이지가 필요하다.

## 이전 해골 궁수와 블랙애시 3D 시안

아래 명령의 블랙애시 출력은 이전 시안이다. 해골 궁수 보정 시에는 `monsters/archer` 묶음만 복사한다.

입력은 `78fd2c4`의 `src/DiabloDefenceRemastered/OwnAssets`다. 작업 원본과 검수표는 `art-previews/DiabloDefenceRemastered/ash-archer-*/`에 보관한다. 보정이 누적되므로 새 출력본을 입력으로 쓰지 않는다.

```sh
dotnet run -c Release --project tools/UnitScalePack -- --archers <원본> <별도 출력 폴더>
dotnet run -c Release --project tools/UnitScalePack -- --archer-review <별도 출력 폴더> <검수 폴더>
```

해골 궁수는 활 높이를 빼고 걷기와 대기·사격의 정수리부터 발까지를 비교한다. 대기·사격은 방향마다 세로 배율을 고정하고 옆모습 대기에서 뜨던 발 위치를 보정한다. 블랙애시는 `BlackashRig`의 비대칭 몸체로 다섯 동작을 만들고 `AshSculpt`에서 방향별 깊이와 명암을 계산한다. 사격 12프레임에 화살이 분리된다. 두 묶음 모두 1·2·4배 중복 프레임 검사를 거친다. 검수 뒤 출력 폴더의 PNG와 JSON을 함께 설치한다.

## 이전 버전의 공통 보정

이미 설치한 일반 몬스터·보스의 크기 변동을 기존 RGBA 그림에서 줄이는 후처리다. 새 포즈를 생성하거나 프레임을 추가하지 않는다. 데이터 정의, 전투 수치, 애니메이션 시간, 이벤트 프레임은 수정하지 않는다. 주인공은 디자인을 다시 만들 예정이므로 이번 방향 보정에서 제외한다.

현재 v3 대상은 일반 몬스터 4몸체(`axe/archer/zombie/captain`, 실제 적 6종), 보스 3종의 총 3,696프레임이다. `calibration-walk-v3-2026-11-27.json`이 현재 설치용이다. v3는 v2에서 걷기 704프레임의 배율과 대각선 등록 위치만 바꾼다. 다른 동작 2,992프레임은 그림과 등록 좌표가 같다. 주인공은 제외한다.

`calibration-directions-v2-2026-11-27.json`은 방향 보정 기반이다. v2에 남은 프레임별 걷기 배율 변화와 대각선 추가 확대는 v3에서 제거한다. 앞서 만든 14몸체 보정표 `calibration-2026-11-27.json`은 v1 기록이며, 머리 폭으로 방향 배율을 정해 정면·뒷모습이 커지는 문제가 있어 현재 방향 보정에 사용하지 않는다.

## 구버전 블랙애시 팔뼈와 활 윤곽 복구

방향과 배율 보정을 마친 뒤 실행한다. 입력은 `154414d`의 `src/DiabloDefenceRemastered/OwnAssets`이며 4배 원본 두 장의 SHA256이 다르면 중지한다.

```sh
dotnet run -c Release --project tools/UnitScalePack -- --blackash-arms <보정 전 OwnAssets> <별도 출력 폴더>
```

걷기 첫 프레임의 위팔과 아래팔을 어깨·팔꿈치·손목 위치에 맞춰 기존 그림 뒤에 합성한다. 활은 5개 기준 방향에서 동작별로 손 위치와 기울기를 지정한 뒤 발 축을 기준으로 반전한다. 원래 사각형 밖으로 나오는 양끝까지 담도록 논리 칸에서 다시 잘라 4배 기준 최소 4픽셀의 투명 여백을 둔다.

페이지 내 배치가 바뀌므로 검수 후 출력된 `bosses`와 `remaster/own/bosses`의 `blackash.png`, `blackash_p2.png`, `blackash.json`을 반드시 함께 복사한다.

## 보정 기준

- 무기·팔·망토까지 포함한 전체 높이를 매 프레임 같게 만들면 공격 자세가 작아지는 문제가 있어 사용하지 않는다.
- 대기 첫 프레임의 머리를 같은 방향의 참조로 삼는다. 주인공 외형들은 `sln`을 공통 참조로 사용한다. 머리 영역은 자동 후보와 검토한 `head-reference-overrides-2026-11-27.json`으로 정한다.
- 상관 점수 0.88 이상, 시간축 보정 배율 0.85~1.15인 측정만 채택한다. 대기의 불확실한 프레임은 신뢰할 수 있는 값 사이를 반복 주기의 로그 배율로 보간한다. 걷기의 v1·v2 시간축 배율은 v3의 고정값으로 대체한다.
- 공격·시전은 머리가 가려지거나 돌아가는 자세를 따라 확대하지 않도록 동작 전체에 하나의 중앙 배율을 적용한다. 신뢰할 측정이 없으면 시간축 배율은 유지한다.
- v1의 머리 실루엣 내부 반경은 중간 분석값으로만 남긴다. v2는 머리 윗부분부터 발까지의 몸 높이로 동작·방향별 고정 배율을 다시 계산한다. 머리 위치 추정에는 상관 점수 0.7 이상을 사용하되 머리 폭을 몸 배율로 쓰지 않는다. 머리 위 무기·들어 올린 팔은 높이에서 제외한다. 공격·시전은 첫 두 포즈와 마지막 두 포즈를 기준으로 삼아 중간의 접힌 자세를 매번 확대하지 않는다.
- 방향 5~7은 보정된 방향 3~1의 같은 포즈를 발 기준점 주위에서 픽셀 그대로 반전한다. 기존 반전 그림은 최초 등록 배율과 재샘플링이 달랐으므로 다시 확대·축소하지 않고 기준 포즈로부터 만든다. 8방향 값을 각각 저장하고 패커가 정확한 방향 키를 우선한다. 사망·특수 동작은 대기의 방향 배율만 이어받고, 접힌 포즈의 프레임별 높이는 유지한다.
- 그림 전체를 발 기준점 주위에서 균일하게 조절한다. 원래 칸, 프레임 수와 방향 수는 유지한다. 1% 미만의 변화는 적용하지 않는다.
- v3 걷기는 동작·방향마다 하나의 배율을 사용한다. 대각선의 굽힌 자세를 높이만 보고 키우지 않도록 보정 전 등록 크기보다 확대하지 않는다. 머리 위치의 신뢰도 있는 표본을 순환 보간하고 주기 성분 0~2만 남겨 걸음의 좌우·상하 움직임은 유지한다. 정수 좌표에서도 마지막→첫 프레임을 함께 맞춰 반복 경계가 튀지 않도록 한다. 대각선 등록 이동은 최대 6논리 픽셀이며, 이동이 더 커지는 클립은 위치 보정을 적용하지 않는다. 반전 방향은 보정된 같은 포즈를 반전한다.

이 방식은 보수적인 확대·축소 보정이다. 생성 그림의 해부학적 변형, 무기 모양 변화, 가려진 프레임의 크기 차이를 전부 복구하지 않는다. 더 자연스러운 보행에는 일관된 중간 포즈를 별도로 그려야 한다.

## 검토한 보정표 재현

입력은 **보정 전** 4x PNG와 메타데이터다. `baseline/high/heroes`, `baseline/high/monsters`, `baseline/high/bosses`에 둔다. 이미 보정한 그림을 다시 입력하면 원본 SHA-256 검사에서 거부한다.

```powershell
dotnet run -c Release --project tools/UnitScalePack -- <baseline> tools/UnitScalePack/calibration-walk-v3-2026-11-27.json <stage>
python -I tools/UnitScalePack/VerifyDirections.py <stage>
python -I tools/UnitScalePack/VerifyWalk.py <v2-stage> <stage>
powershell -NoProfile -ExecutionPolicy Bypass -File tools/UnitScalePack/Install.ps1 -Stage <stage> -Target src/DiabloDefenceRemastered -Backup <별도 백업 폴더>
powershell -NoProfile -ExecutionPolicy Bypass -File tools/UnitScalePack/Install.ps1 -Stage <stage> -Target <게임 폴더> -Backup <다른 백업 폴더> -Game
```

패커는 원본 해시, 칸 밖 잘림, 메타데이터와 4x·2x 프레임의 고유성을 검사한다. 1x·4x PNG/JSON, 대상 자원 목록, 보고서와 해시 목록을 만든다. `unit-scale-manifest.json`을 마지막에 기록하므로 불완전한 출력은 설치 전에 해시 검사에서 거부된다.

설치기는 대상 프레임 계약을 대조하고 보정표에 포함한 몸체의 그림·메타데이터·고해상도 목록만 교체한다. 다른 오버레이 항목과 `Data/`는 보존한다. 변경 전 파일과 설치 해시는 백업 폴더에 남긴다. 실행 중인 게임 폴더는 건너뛰고 종료 코드 3을 반환한다. 건너뛴 출력 폴더는 게임을 종료한 뒤 설치를 다시 실행하거나 다시 빌드해야 한다. 재시작만으로 건너뛴 파일이 복사되지는 않는다.

## 측정값 다시 만들기

별도 Python 환경에 `requirements.txt`의 패키지를 설치한다. 분석 스크립트는 수치 JSON만 출력하며 그림 파일을 수정하지 않는다. `HeadScaleAnalysis.py`는 `review-data.json`이 없으면 `baseline/high/`에서 생성한다. 기준 영역을 바꿀 때는 참조 크롭과 실제 동작 비교를 다시 검토한다.

```powershell
Copy-Item tools/UnitScalePack/head-reference-overrides-2026-11-27.json <work>/head-reference-overrides.json
python -I tools/UnitScalePack/HeadScaleAnalysis.py <work> analyze
python -I tools/UnitScalePack/ViewScale.py <work>
python -I tools/UnitScalePack/Export-Calibration.py <work>
# 참조 영역과 보정 전후 동작을 검토한 다음에만 reviewed 상태로 출력한다.
python -I tools/UnitScalePack/Export-Calibration.py <work> --reviewed
python -I tools/UnitScalePack/BodyDirectionAnalysis.py <work> <direction-work> --exclude-heroes
# 몸 기준선과 8방향 비교를 검토한 다음 설치용 보정표를 출력한다.
python -I tools/UnitScalePack/BodyDirectionAnalysis.py <work> <direction-work> --exclude-heroes --reviewed
python -I tools/UnitScalePack/WalkStabilityAnalysis.py <work> <direction-work> <walk-work>
# 대각선 한 주기의 위치·크기를 비교한 다음 설치용으로 출력한다.
python -I tools/UnitScalePack/WalkStabilityAnalysis.py <work> <direction-work> <walk-work> --reviewed
```

`analyze`는 같은 방향만 비교한다. `explore`는 조사용이며 설치용 보정표에 사용하지 않았다. v3는 `WalkStabilityAnalysis.py`가 만든 보정표를 최종 패킹에 사용한다. 기준 자료와 PNG는 `<work>`·`<direction-work>`에 보존하고 출력은 `<walk-work>`에 따로 둔다. `reviewed=false`인 보정표는 패커가 거부한다. `VerifyDirections.py`는 반전 포즈 1,386쌍의 RGBA 픽셀과 발 기준 대칭 좌표를 대조한다. `VerifyWalk.py`는 걷기 56방향 클립의 고정 배율과 대각선 확대 제한, 다른 동작 2,992프레임의 그림·등록 좌표 보존을 검사한다. `<v2-stage>`는 v2 보정표와 같은 원본으로 만든 비교 기준이다. 상관 비교는 [OpenCV 템플릿 매칭 문서](https://docs.opencv.org/4.13.0/d4/dc6/tutorial_py_template_matching.html)의 정규화 방식을 사용한다.

원본 팩을 다시 만들면 `HeroSpritePack`·`MonsterSpritePack`·`BossSpritePack` 다음에 이 후처리가 필요하다. 그림이 바뀌었다면 기존 보정표를 재사용하지 말고 다시 측정·검토한다.

## 레오릭 공격 접지 보정 (2026-11-29)

`LeoricAttackCalibration.py <source-root> <빈 work>`는 현재 4x 레오릭 팩을 보존하고 공격 전용 보정표를 만든다. 앞쪽 두 방향에서 머리·무릎에 함께 나타난 팽창을 2~8% 줄이고, 5개 원화 방향의 공격 접지를 같은 방향의 대기 첫 프레임에 맞춘다. 나머지 세 방향의 체격 배율과 모든 걷기·대기·특수·사망 프레임은 유지한다. 반전 세 방향은 보정한 원화에서 만든다. 공격 16프레임, 0.05초, 판정 프레임, 논리 칸과 원점은 바꾸지 않는다.

검수한 보정표의 `max_offset_4x`로 등록 이동 한도를 명시할 수 있다(기본 24, 상한 64, 4의 배수). 이번 공격은 발이 최대 11.5 논리 px 떠 있었으므로 64를 지정했고 실제 최대 이동은 44였다. 프레임별 실루엣 높이나 신뢰도가 낮은 얼굴 측정값으로 몸 전체를 맞추는 방식은 쓰지 않는다. 원화의 관절 비율 변형까지 복구하는 보정은 아니다.

`calibration-king-attack-v4-2026-11-29.json`은 **v3가 설치된 수정 전 팩** 전용이다. 최초 제작 팩이나 이미 이 보정을 적용한 팩에는 다시 적용하지 않는다. 입력 해시가 다르면 패커가 거부한다. 다른 몬스터에는 기존 v3 보정표를 유지한다.

## 레오릭 시전 체격 보정 (2026-11-29)

공격 v4는 시전(`special`)을 수정하지 않아 대기에서 시전으로 전환할 때 몸통·하체가 커지는 문제가 남아 있었다. `LeoricCastCalibration.py <source-root> <빈 work> --reviewed`는 현행 팩을 보존하고 시전 전용 보정표를 만든다. 전방부터 후방까지 원화 5방향에 각각 고정 배율 0.90·0.89·0.88·0.88·0.90을 적용한다. 머리 폭이나 무기까지 포함한 전체 실루엣만으로 배율을 정하지 않았으며, 측면에서 다리를 더 펴는 자세는 유지한다. 시전 중 프레임별 배율 변화는 추가하지 않는다.

발은 같은 방향 대기의 접지선에 맞추며 실제 등록 이동은 최대 2논리 px이다. 3개 반전 방향은 보정한 원화에서 만든다. 시전 12프레임·0.05초·이벤트 8프레임, 칸 256×256·발 원점 (128,232), 나머지 공격·걷기·대기·사망 프레임은 유지한다. 이는 체격과 등록 보정이며 원화의 관절·장비 모양 차이를 다시 그리는 작업은 아니다.

`calibration-king-cast-v5-2026-11-29.json`은 **공격 v4가 적용된 이번 작업 직전 팩** 전용이다. 이미 시전 보정을 적용한 팩이나 다른 원본에 중복 적용하지 않는다. 저장된 원본 해시가 다르면 패커가 거부한다. 재현은 생성된 `baseline`·`calibration.json`을 위 `UnitScalePack` 명령에 넘긴다. `--reviewed` 없이 만들면 검수 전 보정표이므로 패킹을 거부한다.

## 팔다리 사이의 불투명 배경 복구 (2026-11-29)

가죽 지팡이 걷기(`smt`, 방향 1·7), 판금 지팡이 걷기(`sht`, 방향 0), 로트피스트 걷기(방향 0·2·6)의 빈틈에 생성 배경이 불투명하게 남아 있었다. 기존 검사는 바깥 흰 테두리의 비율만 보아 안쪽 흰 띠를 놓쳤다. `RepairWhiteGaps.py`는 검수한 빈틈 영역 안에서 밝고 무채색인 배경 성분만 제거한다. 밝은 뼈·검날·판금 하이라이트를 전역 색 키로 지우지 않는다. 기준 원화와 imagegen 배경 분리 참고, 전후·마스크 시트를 함께 보고 영역을 정했다. 재작화된 몸으로 기존 프레임을 덮지 않는다.

```powershell
# cv2·numpy가 설치된 Python 사용. 작업 폴더는 새로 만든다.
Copy-Item tools/UnitScalePack/white-gap-regions-2026-11-29.json <work>/regions.json
python -I tools/UnitScalePack/RepairWhiteGaps.py src/DiabloDefenceRemastered <work>
# pack·changes-*.png·repair-report.json을 시험 실행본에서 검수한 뒤 설치
python -I tools/UnitScalePack/RepairWhiteGaps.py src/DiabloDefenceRemastered <work> --install
```

영역 표는 이 작업 직전 팩의 입력 SHA256 14개를 고정한다. 크기 보정이나 원화 재생성 뒤에는 그대로 쓰지 말고 다시 검수한다. 기본 명령은 작업 폴더에만 준비하며 `--install`이 명시된 경우만 저장소의 해당 PNG를 복사한다. 최초 백업 이후 입력이 바뀌면 거부한다. 이미 설치된 작업은 해시만 확인한다.

고해상도에서 제거한 픽셀 외에는 바이트 그대로 보존하고, 1배에서는 해당 4×4 블록만 알파 가중 평균으로 갱신한다. 나머지 칸·메타데이터·등록 좌표·동작 시간은 유지한다. 반전 방향은 원래 픽셀·발 축 대칭을 먼저 확인한 뒤 기준 방향과 똑같이 제거한다. 이번 출력은 PNG 8개·88프레임(1배·4배 합계 176프레임)이며 `smt`·`sht`의 각 1페이지와 로트피스트의 2·3페이지뿐이다. 해골왕·블랙애시는 밝은 뼈와 금속으로 확인되어 보존했다.
