# 문지기 기사

숲길 끝 성문 앞 보스의 동작과 모형을 만든다. 게임은 이 모형을 실시간으로 그리고, 칼 판정도 같은 동작 표에서 읽는다. 규칙은 `docs/architecture.md` 6.21, 그리기는 7.7, 이야기는 `docs/story.md` 4.1에 있다.

## 동작 고치기

동작은 모두 `acts.py`에 있다. 고친 뒤 게임 코드로 뽑는다. `GateKnightMoves.cs`는 손으로 고치지 않는다.

```sh
python tools/GateKnight/score.py src/DiabloDefenceRemastered.Core/Art/GateKnightMoves.cs
```

표준 라이브러리만 쓴다. 좌표와 각도, 칸 이름은 `score.py` 머리말에 있다. 표의 시간이 그대로 규칙이다. 칼이 닿는 때(`blow`), 몸을 돌릴 수 있는 때(`aim`), 나아가는 길(`py`, `wx`, `glide`), 내려찍는 자리(`slam`)를 바꾸면 피하는 법도 함께 바뀐다.

### 알아 둘 점

- **뻣뻣하지 않게**: 손·칼·골반·가슴의 때를 서로 다르게 찍는다. 한 줄에 모두 찍으면 온몸이 한꺼번에 멈춰 인형처럼 보인다. 골반이 먼저 돌고 칼이 끌려오는 시간차는 게임이 더한다(`GateKnightBody.Lead`).
- **둔하지 않게**: 휘두르기 전에 몸을 낮추고 뒤로 감았다가 발을 크게 옮기며 벤다. 한 번 벤 힘으로 돌거나 미끄러지며 다음 칼로 넘어간다. 제자리에서 팔만 휘두르지 않는다.
- **박힌 칼은 움직이지 않게**: 내려찍은 뒤 `stick(t0, t1)`으로 칼끝을 그 자리에 묶는다. 발, 무릎, 어깨, 투구가 차례로 내려앉는 동안 손이 칼을 따라간다. 뽑을 때는 `wrench`가 뒤로 몸을 실어 버티다가 칼이 한 번에 빠지게 한다. 박힌 자리(`sx`, `sy`)는 게임이 채우므로 악보에 적지 않는다.
- **피할 수 있게**: `aim`은 때리기 직전에 끝낸다. 그 뒤로는 몸이 굳어 있으므로 비켜나면 놓친다. 이 틈을 없애면 보고 피할 수 없다.
- **스태미나**: 주인공은 구르기 세 번이면 스태미나가 바닥난다. 한 동작은 구르기 한두 번으로 피할 수 있어야 하고, 뒤에 숨 돌릴 틈이 있어야 한다. 되베기와 이어 치기의 확률은 `GateKnightParams`에 있다.
- 다리 길이보다 멀리 디디면 발이 뜬다. 아래 미리보기의 `check`가 그런 때를 알려 준다.
- `Enemies/GateKnightTests`가 칼 판정, 궤적과 칼날의 일치, 뼈와 팔의 이상, 손끝과 규칙의 어긋남을 잡는다.
- **손의 덧치기**: 콤보가 끝난 뒤 목의 손이 한 번 더 치는 때는 악보가 아니라 `GateKnightBody.Encore`에 있다. 칼이 마지막으로 닿는 때를 옮겼으면 이 표도 함께 옮긴다. 덧칠지 정하는 때(치기 0.52초 전)가 칼의 판정이 끝난 뒤라야 한다.

## 모형과 미리보기

작업 원본은 저장소 바깥 `../art-previews/DiabloDefenceRemastered/gate-knight-1227/`에 있다.

| 자리 | 내용 |
|---|---|
| `concept.png`, `gpt/` | 사용자가 고른 원안과, 그것을 보고 GPT로 그린 앞·뒤·옆·칼 그림 |
| `model/` | 원안을 부품으로 짓고 입히는 도구. 짓는 순서는 그 위 폴더의 `README.md`에 있다 |
| `model/pack.py` | 게임에 넣을 세 파일을 굽는다. `NS=36 SUBS=3 FN=9 sh go.sh pack` |
| `preview/` | 게임의 그리기 코드로 동작만 뽑아 보는 프로그램과, 여덟 방향 그림을 묶는 `pack8.py` |
| `arena/` | 자동 조작으로 싸움을 여러 판 돌려 이기기까지 몇 번 죽는지 재는 프로그램 |

`model/`의 `acts.py`와 `moves.py`는 게임에 옮기기 전의 첫 동작이다. 지금 동작은 이 폴더의 `acts.py`에만 있다. `preview/`와 `arena/`의 프로젝트 파일은 빌드해 둔 게임 DLL과 저장소를 절대 경로로 가리키므로, 쓸 때 경로를 먼저 맞춘다.

## 팔과 벗겨진 투구

투구가 떨어진 뒤 목에서 나오는 팔과 바닥에 남는 투구는 거리장으로 빚는다. `numpy`, `numba`, `scikit-image`가 필요하다.

```sh
python tools/GateKnight/arm.py  src/DiabloDefenceRemastered/OwnAssets/monsters/gate_knight_arm.mesh
python tools/GateKnight/helm.py src/DiabloDefenceRemastered/OwnAssets/monsters/gate_knight_helm.mesh
```

색과 그늘은 꼭짓점에 굽는다. 팔뼈의 차례는 `Core/Art/KnightArm.cs`와 같아야 한다. 움직임은 `KnightArm.cs`, 투구가 떨어지는 길은 `KnightHelm.cs`에 있다.

## 게임 파일

`src/DiabloDefenceRemastered/OwnAssets/`에 둔다.

| 파일 | 내용 |
|---|---|
| `monsters/gate_knight.mesh` | 갑옷 부품, 칼집, 천 세 장의 격자. gzip |
| `monsters/gate_knight_color.png` | 색. 알파는 뚫린 자리(0)와 쇠의 매끈함(0.5~1) |
| `monsters/gate_knight_shape.png` | 뼈를 기준으로 한 법선과 가려진 정도 |
| `monsters/gate_knight_arm.mesh` | 목에서 나오는 팔과 쇠고랑, 사슬. gzip |
| `monsters/gate_knight_helm.mesh` | 벗겨져 바닥에 남는 투구. gzip |
| `monsters/gate_knight.png`, `.json` | 모형을 읽지 못할 때 대신 그리는 여덟 방향 정지 그림. 같은 모형에서 뽑았다 |
| `ui/lore/gate_knight.png` | 도감 삽화. 원안 그대로다 |

뼈의 차례(`GateKnightRig.cs`의 `KnightBones`)와 `pack.py`의 `NAMES_B`는 같아야 한다.
