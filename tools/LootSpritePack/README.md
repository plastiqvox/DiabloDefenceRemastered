# 바닥 물약·금화 리마스터 팩

내장 imagegen으로 만든 투명 시트에서 프레임을 잘라 기존 아이템 아틀라스 계약에 맞춘다. 그림을 합성하거나 중간 프레임을 반복해서 만들지 않는다.

```powershell
dotnet run --project tools/LootSpritePack -c Release -- src/DiabloDefenceRemastered <work-folder>
```

작업 폴더의 `frames.json`은 `{ id, file, frames, cols, rows }` 배열이다. 같은 폴더에 `<id>-sheet.png`가 있어야 한다. 생성 프롬프트·원본 시트·반려 결과는 작업 폴더에 보관한다.

물약 네 종류는 각각 16프레임(4×4), 금화는 10프레임(5×2)이다. 마지막 프레임을 기존 발 기준점에 맞추는 변환을 모든 프레임이 공유하므로 낙하·튕김의 상대 움직임을 유지한다. 놓인 병은 최대 22×25 월드 픽셀, 금화는 최대 56×32 월드 픽셀이다. 색 매트의 흐린 배경만 제거하고 알파를 유지해 축소한다.

결과는 `<work-folder>/pack/`에만 쓴다. 원본 가져오기 자원이나 현재 게임에는 자동으로 설치하지 않는다. 메타의 원본 프레임 수, 빈 칸·경계 잘림, 4x·2x·1x에서의 좌표·메타 유효성 및 모든 프레임의 고유성을 검사한다. 같은 최종 병으로 28×28 HUD 칸의 4x 아이콘 세 종류도 만든다.

설치는 `pack/overlay-loot.json`의 파일만 `OwnAssets/remaster/`와 작업 PC의 `Assets/remaster/`로 복사하고, 기존 `overlay-own.json`에 경로별로 병합한다. 가져온 `overlay.json`과 1x 원본은 보존한다. 빌드 시 프로젝트가 OwnAssets를 출력 Assets로 복사한다. 금 반짝임은 WorldRenderer의 가산 반사광이며 원본 낙하 프레임·획득 규칙과 별도로 동작한다.

실행 확인: `--preview loot`. 첫 줄은 낙하 반복, 둘째 줄은 놓인 모습이다. 기존 개발 미리보기와 같이 `--save-dir` 없이 실행하면 메모리 전용이다.
