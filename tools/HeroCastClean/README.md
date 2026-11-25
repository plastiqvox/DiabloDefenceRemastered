# 주인공 시전 몸 동작 정리

주인공 시전 그림(`cast_lightning`·`cast_magic`·`cast_fire`)에서 원작 효과(번개·불·마법 빛)를 걷어내고, 같은 몸 동작만 남긴 4배 리마스터 그림으로 바꾼다. 효과는 게임 엔진 효과와 광원이 그린다.

세 시전 동작은 몸 동작이 같고 효과만 다르다. 그래서 두 동작 이상에서 같은 픽셀을 몸으로 본다. 효과가 있던 자리는 다음처럼 처리한다.

- 몸 안이면 이웃 색으로 메운다.
- 그림자 자리는 그림자로 메운다.
- 몸과 떨어진 작은 조각은 지운다.

결과 그림은 게임 자원 폴더(`Assets/`)에만 둔다. 이 폴더는 저장소에 넣지 않는다.

## 준비

- [uv](https://docs.astral.sh/uv/)(Python 3, `pillow`·`numpy`·`scipy` 를 실행할 때 받는다)
- Node.js
- `tools/RemasterSprites` 를 돌릴 준비(Real-ESRGAN — 그 README)

## 실행

```sh
# 1. 겉모습 아홉 벌의 효과를 걷어낸 1배 아틀라스(<겉모습>cc.png·json, 동작 cast)와 inventory.json
uv run --no-project --with pillow --with numpy --with scipy python -I tools/HeroCastClean/clean_cast.py src/DiabloDefenceRemastered/Assets <cc 원본 폴더>

# 2. 4배로(tools/RemasterSprites README 와 같은 순서)
dotnet run -c Release --project tools/RemasterSprites -- prepare <작업 폴더> <cc 원본 폴더> <cc 원본 폴더>/inventory.json
dotnet run -c Release --project tools/RemasterSprites -- run <작업 폴더> <확대 도구 폴더> tools/DiabloAssetImporter/Table/upscale.json
dotnet run -c Release --project tools/RemasterSprites -- masks <작업 폴더>
dotnet run -c Release --project tools/RemasterSprites -- run-masks <작업 폴더> <확대 도구 폴더> tools/DiabloAssetImporter/Table/upscale.json
dotnet run -c Release --project tools/RemasterSprites -- pack <작업 폴더>
dotnet run -c Release --project tools/RemasterSprites -- verify <작업 폴더>

# 3. 리마스터 주인공 그림에 합치기
node tools/HeroCastClean/merge_cast.cjs <작업 폴더>/pack src/DiabloDefenceRemastered/Assets/remaster <백업 폴더>
```

- `clean_cast.py` 뒤에 겉모습 이름(`sln slt …`)을 주면 그 겉모습만 만든다.
- `merge_cast.cjs` 가 하는 일:
  - 겉모습 메타 `remaster/d1/hero/<겉모습>.json` 에 cc 페이지를 뒤에 붙인다.
  - 시전 세 동작이 그 페이지를 가리키게 한다.
  - `remaster/overlay.json` 의 크기·SHA-256 을 고친다.
- 처음 돌 때 원래 메타와 `overlay.json` 을 백업 폴더에 둔다. 다시 돌리면 늘 백업에서 다시 만든다. 그래서 메인 리마스터 팩을 새로 깔았다면 백업 폴더도 새로 쓴다.
- 확인: `--room 1:2` 로 판을 열고 시전 동작을 찍어 효과 조각이 남지 않았는지 본다.
