# 새 주인공 3D 모형

까마귀 깃 망토를 두른 주인공의 메시와 그림을 만든다. 게임은 이 메시를 실시간으로 그리되 여덟 방향, 스프라이트와 같은 장 수와 간격으로만 보여 준다. 망토만 그 사이에도 물리로 움직인다. 그리는 쪽 설명은 `docs/architecture.md` 7.7에 있다.

나오는 파일은 둘이고 `src/DiabloDefenceRemastered/OwnAssets/heroes/`에 둔다. 둘 가운데 하나라도 없으면 게임은 예전 2D 시트(`staff_*`)로 그린다.

| 파일 | 내용 |
|---|---|
| `crow.mesh` | 부품(몸, 깃, 지팡이), 장마다의 뼈 자리, 망토 격자. gzip |
| `crow_atlas.png` | 부품에 입히는 그림 |

## 작업 원본

원화 네 장(`concept.png`은 사용자가 준 디자인, `back.png`·`left.png`·`right.png`은 그 그림을 보고 GPT로 그린 뒤·옆모습), 배경을 뺀 `matte.png`·`bg.npy`, 부품 그림 `strip/`, 망토 풀이 `sim/`이 저장소 바깥 `../art-previews/DiabloDefenceRemastered/hero-crow-1226/`에 있다. GPT에 쓴 안내 그림과 프롬프트는 그 안의 `astra/`에 있다.

## 만들기

모두 **작업 원본 폴더에서** Blender에 든 파이썬(numpy, OpenImageIO)으로 부른다. Blender 자체는 쓰지 않는다.

| 순서 | 명령 | 하는 일 |
|---|---|---|
| 1 | `paint.py`, `paint_b.py`, `paint_s.py R`, `paint_s.py L` | 원화를 `trace*.py`의 선대로 잘라 펴서 `strip/`에 둔다. 원화나 선을 바꿨을 때만 |
| 2 | `cape.py idle,walk` | 망토를 풀어 `sim/`에 둔다. 서는 자세나 걷는 자세를 바꿨을 때만 |
| 3 | `mesh.py <나올 폴더>` | 모든 동작 177장을 풀어 두 파일을 만든다(약 12초). `check.bin`은 게임 쪽 셈과 견주는 자료라 저장소에 넣지 않는다 |

`moves.py`를 그대로 부르면 손과 발이 닿지 않는 장을 알려 준다.

## 파일

- `body.py`: 뼈대, 체격(`GIRTH`, `SHOULDER`), 화면 크기(`SIZE`), 서기와 걷기, 부품. 뼈대 셈과 천 풀이는 `tools/PilgrimSprites`의 `rig.py`·`cloth.py`를 함께 쓴다.
- `moves.py`: 달리기, 구르기, 시전, 채널, 쓰러짐, 이음 자세(`action`, `response`). 장 수와 차례는 `docs/hero-staff-sprite-spec.md`와 같아야 한다.
  달리기의 보폭(`STRIDE`)은 `Data/sprites/hero.json`의 `staff_run` 한 장 시간(`BEAT`)에서 나온다. 한쪽만 바꾸면 발이 미끄러지고 `HeroBlendTests`가 잡는다.
- 동작이 바뀌는 사이는 게임이 뼈를 이어 만든다(`HeroMesh.Follow`). 뼈의 차례와 수(`mesh.py`의 `BONES` 20개)를 바꾸면 그쪽도 고친다.
- 허리: 골반의 돌림·처짐(`hip`, `list`)과 가슴의 돌림·기울임(`chest`, `roll`)은 서로 반대로 간다. 허리(`M`)는 그 가운데로 휜다(`body.solve`). 폭을 줄이면 몸통이 통나무처럼 보인다. 대기는 뒷발에 무게를 싣고 골반과 어깨를 엇갈려 선다. 그림을 입히는 기준 자세는 원화의 차렷 그대로 둔다(`BUILD`).
- 옆모습의 배: 앞판과 옆자락(`side`)은 허리에서 좁고 등 쪽과 망토 밑으로 갈수록 어둡다. 넓고 고르게 밝은 한 판이면 숙이고 달릴 때 배가 통처럼 보인다.
- 키는 예전 2D 주인공의 두건 끝에 맞췄다(`SIZE=.82`). 팔다리는 디자인 그림보다 굵다. 그대로 세우면 게임 각도에서 말라 보여서 사용자가 키우게 했다.
