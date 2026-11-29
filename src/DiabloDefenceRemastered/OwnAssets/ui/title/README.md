# 시작 화면 원화

2026-11-28 내장 imagegen으로 생성한 원본 `cathedral-wanderer.png`다. 승인된 새 주인공의 `ln-model.png`를 외형 참조로 사용했다. 후드·짧은 낡은 망토·가죽·쇠사슬·소형 철제 견갑을 유지하고, 주인공 한 명을 폐성당 오른쪽에 배치했다. 왼쪽은 실제 제목과 메뉴를 위한 어두운 여백이다.

- 원본은 1672×941 RGBA PNG이며 배경은 불투명하다. 픽셀을 수정하거나 늘려서 저장하지 않고 생성 결과 그대로 복사했다. 지원 해상도에 맞춰 비율 유지로 표시하며 제목과 메뉴 글자는 화면 해상도로 별도 렌더링한다.
- 주인공 모델 참조: `art-previews/DiabloDefenceRemastered/hero-darkfantasy-v2-2026-11-27/references/ln-model.png`.
- 생성 원본: `C:/Users/plast/.codex/generated_images/01a2035e-2d3f-7b13-998a-1c09d0599ec6/exec-98082cda-497f-43e2-be72-e08a500d49df.png`.
- 정확한 생성 프롬프트: `cathedral-wanderer.prompt.txt`.
- 제목과 메뉴는 원화에 포함하지 않았다. `UI/TitleArt.cs`가 배경·별도 문자·메뉴 강조·작은 잿불을 그린다. 상표 로고를 본뜨지 않고 표준 세리프 글꼴로 게임 이름을 표시한다.
- 출력 경로: `Assets/own/ui/title/`. SDK의 기존 직접 제작 자원 복사 규칙을 따른다.
- FHD·QHD·4K 검수와 실행 기록: `art-previews/DiabloDefenceRemastered/title-screen-v1-2026-11-28/`.

## 조명 애니메이션

`TitleArt.DrawLights`는 2026-11-28 추가한 촛불과 마법 불빛의 런타임 연출이다. 원본 PNG는 그대로 유지한다. 처음의 작은 후광 변화가 눈에 잘 띄지 않아 촛불 8곳에 길이·굽힘·점멸이 뚜렷하게 변하는 불꽃을 더했다. 손의 마법은 세 갈래 불꽃과 빠른 맥동, 더 빠르게 솟는 불티 10개를 그린다. `Flame`은 이어지는 밝은 층으로 끝이 가늘어지는 형태를 만들며, `Primitives.Light`를 재사용하므로 새 텍스처나 매 프레임 파일 읽기는 없다.

촛불과 손의 위치는 이 원화의 픽셀 좌표다. 원화를 다른 구도로 교체하면 좌표를 다시 맞춰야 한다. FHD·QHD·4K의 실제 확대·중앙 채움 변환을 같은 방식으로 적용해 위치가 어긋나지 않게 한다. 초기 연출은 `art-previews/DiabloDefenceRemastered/title-ambience-v2-2026-11-28/`, 강화한 최종 연출과 비교 결과는 `art-previews/DiabloDefenceRemastered/title-flames-v5-2026-11-28/`에 보존한다.

## 망토 바람

원화 전체의 좌표를 변형하던 v3은 배경까지 꿀렁여 사용하지 않는다. 현재 `Shaders/TitleCape.fx`는 고정 원화·고정 보충 배경·투명 망토를 분리해 합성한다. 시간에 따라 샘플 좌표를 바꾸는 것은 투명 망토뿐이다. 뒤쪽 망토의 느슨한 부분에 물결을 흘리고 고정된 윗부분에서 끝으로 갈수록 진폭을 키운다. 얼굴·팔·몸통·다리는 고정한다.

- `cape-layer.png`: 내장 imagegen으로 원화의 뒤쪽 망토를 추출한 1672×941 RGBA 레이어. 위치·크기는 원화와 같은 캔버스이며 바깥·찢어진 틈은 투명하다. 원본 생성 경로는 `C:/Users/plast/.codex/generated_images/01a2035e-2d3f-7b13-998a-1c09d0599ec6/exec-682121bb-e0bf-480a-b872-22f17af18e39.png`.
- `cathedral-cape-cleanplate.png`: 같은 원화와 위 추출 레이어를 참조해 내장 imagegen으로 망토 뒤의 성당을 메운 1672×941 고정 배경. 원본 생성 경로는 `C:/Users/plast/.codex/generated_images/01a2035e-2d3f-7b13-998a-1c09d0599ec6/exec-9eef6794-79af-4a3d-9278-3ed2a3dc8dc1.png`.
- 각 PNG의 정확한 요청은 같은 이름의 `.prompt.txt`에 보존한다. 원본 `cathedral-wanderer.png`는 변경하지 않았다. 보충 배경은 망토가 있던 주변에만 사용하고 몸 앞쪽은 원래 원화로 유지한다.
- `UiCanvas.EffectTexture`는 추가 레이어를 슬롯 1·2에 선형 샘플러로 연결하고 합성 뒤 이전 텍스처·샘플러와 일반 UI 배치를 복구한다.

좌표는 이 원화의 구도에 맞춰져 있다. 원화를 교체하면 망토 뿌리와 몸 앞쪽 가림 경계도 다시 검수한다. 셰이더나 분리 자원이 없으면 원래 정지 원화를 쓴다. 현재 검수와 미리보기는 `art-previews/DiabloDefenceRemastered/title-cape-layers-v4-2026-11-28/`에 보존한다. 배경 검사 지점은 움직이는 망토의 전체 범위와 의도한 불빛·잿불을 제외하고 픽셀 변화가 없는지 검사한다.
