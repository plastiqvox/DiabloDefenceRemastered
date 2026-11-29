# 보스 재질 리마스터

현재 상태: 실험용 후보. 2026-11-25 게임 비교에서 픽셀 뭉침과 새 디자인의 전체 동작 대응 품질이 부족해 프로젝트 적용은 복원했다. 생성형 시안은 참고용이며 현재 게임 그래픽이 아니다. 후보를 완성본으로 취급하지 않는다.

로트피스트(`zombie@eth`), 블랙 애시(`skelbow@bashtb`), 해골왕(`sking@genrl`) 전용 도구다. 일반 몬스터와 배경·렌더러·게임 규칙은 수정하지 않는다.

`boss_remaster.py`는 기존 색 재설계와 anime 모델 확대 도구다. 이번 `MaterialRemaster.csproj`는 anime 모델의 큰 색 면과 강한 반사 인상을 줄이는 후속 재질 보정이다. Python 도구를 다시 실행하면 이번 보정 결과를 덮어쓸 수 있다.

새 재질 기준은 내장 `image_gen.imagegen`으로 만든 8방향 시트다. 이 시트의 색 편차와 미세 표면 질감을 참고하되, 실제 프레임은 기존 일반 `realesrgan-x4plus` 확대본의 자세·실루엣·알파를 유지한다. 재질별 명도 곡선으로 피부·멍든 살·그을린 뼈·가죽·철갑·검을 나누고 원본의 국소 명도 차이를 복원한다. 생성형 시트를 전체 애니메이션에 그대로 대입한 전면 재작화는 아니다. 자동 변형에서 윤곽이 깨지는 후보는 배포하지 않는다.

## 입력

- 원본 `Assets/d1/monsters/`와 현행 4배 `Assets/remaster/d1/monsters/`.
- 작업 폴더 `baseline/`: 동일한 아틀라스 배치의 기존 일반 x4plus 결과 11개 PNG.
- 작업 폴더의 `rotfeast-material-clean.png`, `blackash-material-clean.png`, `skeleton-king-material-clean.png`: 4열·2행의 8방향 재질 시트.

2026-11-25 작업 기록과 생성 프롬프트는 `G:/Workspace/art-previews/DiabloDefenceRemastered/boss-material-v2-2026-11-25/`에 있다. 생성본의 반투명 잔광은 재질 표본에서 제외하며 게임에 직접 설치하지 않는다.

## 실행

```powershell
dotnet run -c Release --project tools/BossRemaster/MaterialRemaster.csproj -- sample <Assets> <work>
dotnet run -c Release --project tools/BossRemaster/MaterialRemaster.csproj -- pack <Assets> <work>
dotnet run -c Release --project tools/BossRemaster/MaterialRemaster.csproj -- verify <Assets> <work>
dotnet run -c Release --project tools/BossRemaster/MaterialRemaster.csproj -- install <Assets> <work>
dotnet run -c Release --project tools/BossRemaster/MaterialRemaster.csproj -- restore <Assets> <work>
```

`sample`은 대기 동작, `pack`은 전체 1,632프레임을 처리한다. 출력은 `pack/d1/monsters/`의 보스 변종 PNG 11장이다. 메타·방향·프레임 수·칸·발 위치는 그대로다. `backup/`에 적용 전 PNG를 보존하고 `material-report.json`에 입력·출력 해시, `frame-quality.json`에 프레임별 몸 픽셀 비율을 기록한다.

`verify`는 원본·생성 기준·메타·출력 해시와 11페이지 전체 150,814,720픽셀의 알파를 비교한다. `install`은 적용 전 PNG가 준비 때와 같은지, 출력이 보스 변종 11파일에만 해당하는지 먼저 확인하고 보스 PNG와 `Assets/remaster/overlay.json`의 해당 해시·크기만 갱신한다. 열린 게임은 다시 실행해야 새 텍스처를 읽는다. 검증은 프레임 계약과 파일 일치를 확인하며 모든 프레임의 미술 품질 검수를 대신하지 않는다.
