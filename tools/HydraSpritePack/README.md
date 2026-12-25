# 화염 하이드라 스프라이트 제작

직접 생성한 화염 용 원화를 공통 칸에 등록한다. 기존 디아블로 그림은 입력으로 사용하지 않는다. PNG 생성·재작화는 imagegen으로 진행하고 이 도구는 자르기·고정 배율 등록·반전·아틀라스 패킹만 한다.

```powershell
dotnet run --project tools/HydraSpritePack -- <작업폴더> inspect
dotnet run --project tools/HydraSpritePack -- <작업폴더> pack
dotnet run --project tools/HydraSpritePack -- <작업폴더> extras
dotnet run --project tools/HydraSpritePack -- <작업폴더> bolt
```

작업 폴더에는 `production.json`과 `source/idle_d0.png`부터 `idle_d4.png`, `attack_d0.png`부터 `attack_d4.png`가 필요하다. 각 시트는 4열×3행, 왼쪽 위부터 12프레임이다. `source/bolt.png`는 4열×4행 16프레임, `source/icon.png`는 단일 아이콘이다.

`production.json`은 `anchor: [0.5,0.88]`, `body_fraction: 0.85`, `body_height: 56`, `jobs: [{action:"idle",direction:0,file:"source/idle_d0.png"}, ...]`를 사용한다. `body_fraction`은 원화의 공통 중립 체격이 차지하는 행 높이 비율이다. 개별 실루엣에 맞춰 배율을 다시 정하지 않는다. 원화의 등록 오차가 있으면 시트 전체에 한 번 적용하는 `jobs[].anchor`를 명시하고 원화와 함께 검수한다.

- 논리 칸 160×192, 바닥 기준 (80,136), 4x 칸 640×768. 방향은 S·SW·W·NW·N을 직접 그리고 NE·E·SE를 발 축 주위에서 반전한다.
- 대기 12프레임×0.08초 반복, 공격 12프레임×0.035초 1회. 발사 판정은 공격 첫 프레임이므로 첫 포즈부터 입을 열고 발사하며 이후 반동·복귀를 그린다.
- 알파를 보존한다. 생성 잔여물 알파 8 이하만 비우며, 반투명 화염을 불투명 캐릭터처럼 알파 재매핑하지 않는다. 축소는 premultiplied 색으로 계산한다.
- `inspection/`에 동작·방향별 기준선 확인 시트와 검사 결과를 쓴다. 빈 프레임·칸 경계 접촉·흰 배경·중복 프레임·칸 밖 등록을 검사한다. 해시 검사만으로 동작 품질을 판정하지 않는다.
- `pack/OwnAssets/`에 4x·1x format 3 아틀라스를 만든다. 메타데이터의 2x·1x 축소 가능성도 검사한다. 완성된 대기·공격 10개 시트가 모두 있어야 몸체를 패킹한다. 저장소나 게임 출력에 자동 설치하지 않는다.
- `extras`는 최초 팩 재현용 불 탄·48/192px 아이콘과 1초 소환음을 만든다. 현재 투사체는 아래 `bolt` 모드로 제작한다. 소환음은 고정 난수 기반 저음·잡음 합성이며 원작 소리를 입력으로 쓰지 않는다.

원본·참조 역할·프롬프트·해시·등록 값은 작업 폴더에 보존한다. 전 방향 반복 경계와 대기↔공격 전환, 실제 세 머리의 독립 발사, FHD·QHD·4K를 별도 저장 폴더의 게임으로 확인한다.

## 방향성 화염탄

최종 화염탄은 `bolt` 모드로 제작한다. `production.json`의 `bolt`에 `columns: 4`, `rows: 4`, `frames: 16`, `directions: 16`, `cell: 192`, `span: 128`, `source_origin: [0.70,0.50]`을 지정한다. 원화는 오른쪽으로 날아가는 불꽃의 실제 연소 16프레임이며, 같은 화염심 기준으로 고정 배율 등록한다. `source_origin`은 모든 프레임에 함께 적용하는 화염심 위치다. 원화의 화염심 위치가 다르면 공통 기준을 먼저 검수해 명시한다.

`FacingMath.FromColumn`의 등각 화면 각도로 16방향을 만들고 알파를 보존해 패킹한다. 프레임별 경계 상자에 맞춰 중심이나 크기를 다시 정하지 않는다. 논리 칸 192×192, 원점 (96,96), 4x 칸 768×768이다. 원화의 화염심·불꼬리는 시간에 따라 바뀌고 방향 변환은 진행 방향만 결정한다. 게임은 `pj_hydra_bolt`에만 30fps를 적용한다. 몸체·아이콘·소리는 이 모드에서 출력하지 않는다.
