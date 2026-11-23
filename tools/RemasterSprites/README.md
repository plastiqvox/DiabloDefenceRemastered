# 스프라이트 리마스터 팩

이미 가져온 1배 PNG를 Real-ESRGAN x4plus로 처리하고, 원본 동작·방향·프레임 순서·칸·발 위치를 유지한 4배 스프라이트를 별도 폴더에 만든다. atlas와 grid를 모두 처리하며 배경 맵과 공용 렌더러는 수정하지 않는다.

색과 알파를 분리해 추론한다. 알파 결과는 원본 윤곽 주변으로 제한하며, 반투명 검정 그림자는 원본 마스크로 합성한다. 동일한 RGBA 프레임은 한 번만 처리하고, 결과 캐시로 중단 뒤 이어갈 수 있다. atlas 페이지 한 변은 4096px 이하로 묶는다. grid는 원래 시트 배치를 유지하므로 한 변이 16384px까지 허용되며 HiDef 그래픽 프로필이 필요하다.

Real-ESRGAN은 저장소에 포함하지 않는다. 실행 파일과 모델은 기존 `DiabloAssetImporter/Table/upscale.json`의 SHA-256에 맞는 공식 Windows 배포판을 별도로 준비한다. 모델 추론은 `realesrgan-x4plus`, 4배, 타일 128을 사용한다.

## 실행

`inventory.json`은 `{ "assets": [{ "file": "d1/monsters/zombie.png" }, ...] }` 형태다. 다른 조사 필드가 있어도 허용한다. 원본 Assets와 작업 폴더는 분리한다.

grid 파일은 `{"file":"Arrow.png","grid":{"frame":[96,96],"directions":16,"frames":1,"color_key":[0,0,0]}}`처럼 칸·방향·프레임·색 키를 함께 적는다. `color_key`를 생략하면 검정이며, `null`이면 PNG 알파를 그대로 사용한다. 8비트 색인 PNG의 팔레트·tRNS도 RGBA로 복원한다. 정의 파일 변경까지 추적하려면 최상위 `definitions`에 원본 JSON의 절대 경로 목록을 적는다.

```powershell
dotnet run -c Release --project tools/RemasterSprites -- prepare <작업폴더> <원본Assets> <inventory.json>
dotnet run -c Release --project tools/RemasterSprites -- run <작업폴더> <확대도구폴더> tools/DiabloAssetImporter/Table/upscale.json
dotnet run -c Release --project tools/RemasterSprites -- masks <작업폴더>
dotnet run -c Release --project tools/RemasterSprites -- run-masks <작업폴더> <확대도구폴더> tools/DiabloAssetImporter/Table/upscale.json
dotnet run -c Release --project tools/RemasterSprites -- pack <작업폴더>
dotnet run -c Release --project tools/RemasterSprites -- verify <작업폴더>
dotnet run -c Release --project tools/RemasterSprites -- install <작업폴더> <시험판Assets>
dotnet run -c Release --project tools/RemasterSprites -- validate-game <작업폴더> <시험판실행폴더>
```

`pack/Assets/`와 `pack/overlay.json`이 결과다. `verification.json`에는 프레임 계약·출력 해시·원본 불변 검사를 기록한다. `install`은 원본 Assets 경로를 거부하며, 별도 출력 폴더의 manifest에 새 파일과 배율을 반영한다. 설치 전에 원본과 출력 해시를 다시 확인한다.

grid는 PNG만 배포한다. 방향은 가로, 프레임은 세로인 원본 시트를 4배로 유지하며 manifest의 파일 배율을 4로 기록한다. 비교 화면용 `grid-metadata/`는 런타임 아틀라스가 아니므로 Assets에 설치하지 않는다. `reference/Assets/`는 색 키를 적용한 원본 비교 이미지다.

선택한 물체의 재질 보정은 `polish <작업폴더> <보정명세.json>`으로 등록한 뒤 `pack`을 다시 실행한다. 기존 팩의 보정 물체만 갱신할 때는 `pack-polished <작업폴더>`를 쓴다. 명세는 `asset`, 생성 이미지 절대 경로 `image`, 원본 프레임 순서의 `[x,y,w,h]` 배열 `crops`를 가진 목록이다. 생성 이미지에서 확인한 물체 사각형을 원본 프레임 크기로 맞춘다. 칸·프레임 사각형·발 위치는 유지하고, 보정한 물체의 실루엣은 생성 이미지 알파에서 잔광을 제거해 사용한다(알파 220 이하는 제외, 220~255는 재매핑). 선택한 프레임을 다른 방향이나 전체 동작에 복제하지 않는다.

일반 화살은 `polish-arrow <작업폴더> <생성PNG>`로 보정할 수 있다. 입력은 왼쪽을 향한 가느다란 가로 화살 하나이며 투명 배경이어야 한다. 원본의 밝은 화살촉과 주축으로 16방향을 구분해 같은 생성본을 배치한다. 작은 게임 크기에서 축이 사라지지 않게 중앙 폭을 확보하며, 각 방향의 원래 사각형과 중심 위치를 유지한다. 등록 후 `pack-polished`, `verify`, `install` 순서로 적용한다.

일반 화살의 재질 보정은 `polish-arrow <작업폴더> <생성PNG>` 다음 `pack-polished`로 적용한다. 왼쪽을 향한 가로 화살 한 개와 투명 배경인 생성본이 필요하다. 원본 Arrow.png의 밝은 무채색 촉과 주축을 기준으로 16방향에 맞추며, 원본 칸·사각형 안에서 작은 축의 가시성을 확보한다. `arrow-corrections.json`에 생성본 경로·해시와 방향별 프레임 키를 기록한다.

검증은 데이터·그림의 계약 일치를 확인한다. 모든 프레임의 미술 품질과 애니메이션의 시각적 일관성을 보장하는 검사는 아니므로, 게임과 방향·동작별 비교 화면에서 따로 확인한다.
