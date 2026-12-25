# 바닥에 떨어지는 전리품

물약 셋·엘릭서·마법서·금서·금화 더미·보급 상자·정예 상자의 3D 모델과 낙하 동작을 게임 카메라 각도로 구워 `OwnAssets/items`(1배)와 `OwnAssets/remaster/own/items`(4배)에 묶는다. `vault`는 정예 상자, `blood_oath`는 피의 서약, `loot`는 나머지다. 모델은 모두 `loot.py` 안에서 만들며 금서의 양피지에는 `blood_oath_pages.png`를 입힌다. Blender 5.2 이상이 필요하다.

```sh
blender -b --factory-startup --python-exit-code 1 -P tools/LootModels/loot.py -- <작업 폴더> <대상> all 128
blender -b --factory-startup --python-exit-code 1 -P tools/LootModels/loot.py -- <작업 폴더> <대상> all 128 light
blender -b --factory-startup --python-exit-code 1 -P tools/LootModels/loot.py -- <작업 폴더> <대상> icon 256
blender -b --factory-startup --python-exit-code 1 -P tools/LootModels/pack.py -- <작업 폴더> <OwnAssets 폴더> [loot|vault|blood_oath]
```

- 대상: `heal` `mana` `rejuv` `elixir` `tome` `few:0` `few:1` `few:2` `pile:0` `pile:1` `hoard` `chest:0~2`(떨어져 열리는 보급 상자) `bottle:0~11`(그 상자에 꽂힌 물약 한 병) `empty`(비운 상자, 한 장) `vault:0`(정예 상자, 마법서 한 권) `vault:1`(세 권) `vault:2`(비운 정예 상자, 83 프레임 한 장). 아이콘은 앞 다섯과 `few:1`(금화)·`chest:2`만 굽는다. 프레임 번호를 `0,30,65`처럼 주면 그 장만 굽는다.
- 보급 상자는 담긴 것에 따라 겹쳐 그린다. `chest`의 변형은 금화의 단계(적음·많음·두 배)이고 병 자리를 비워 둔다. `bottle`의 변형은 (금화 단계 + 몇 번째 병) × 3 + 종류이며, 앞을 가리는 금화와 테두리는 뺀 채 병만 찍는다. 자리와 동전 수는 `FILL`, 차례는 게임의 `PickupArt.BottleCell`과 같아야 한다. 뚜껑이 열리기 전에는 세 상자가 같은 그림이라 `chest:1` `chest:2`는 41~83, 병은 41~64 프레임만 구우면 된다(`pack.py`의 `LID`·`STILL`).
- 정예 상자의 책 자리는 `SHELF`다. `vault:0`은 처음부터, `vault:1`은 41부터, 둘의 `light`는 41~64만 구우면 된다. `pack.py`에 이름을 주지 않으면 기존 `loot`와 `vault` 두 벌을 묶는다.
- 피의 서약은 대상 `oath`로 본체 0~65, 잉크 발광(`light`) 37~65, 아이콘(`icon`)을 구운 뒤 `pack.py`에 `blood_oath`를 지정한다. 일반 마법서와 같은 궤도로 날아가 36 프레임에 착지하고 펼쳐진다. 잉크의 밝기는 게임에서 `PickupArt.Heartbeat`로 조절한다.
- 길이 1 = 10cm. 주인공 키(화면 63px)를 1.78m로 보고 배율(`PX`)을 정하므로 모델 치수가 곧 게임 안 크기다. 물약과 금화는 작은 화면에서 알아보기 쉽게 `pickups.json`의 `scale`로 1.2배 키운다.
- `light`를 붙이면 조명을 끄고 약액이 내는 빛만 찍는다. `heal` `mana` `rejuv` `elixir` `bottle:0~11` `vault:0` `vault:1`에 필요하다(정예 상자는 마법서의 빛). `pack.py`가 유리 밖으로 옅게 번지는 빛을 보태 `*_light` 동작으로 넣고, 게임은 방의 어둠을 곱한 뒤 이 그림을 더한다.
- 낙하는 60fps이고 바닥에 닿는 시각 `LAND`는 게임의 `PickupArt.LandTime`과 같아야 한다. 금화는 Blender 물리로 떨어뜨린다. 멀리 굴러간 동전은 처음부터 그리지 않는다.
- 칸(`CELLS`)·프레임 수·원점을 바꾸면 `pack.py`의 `ACTIONS`와 `Data/sprites/items_own.json`도 함께 바꾼다. `pack.py`는 칸 가장자리에 닿은 그림을 오류로 본다.
- 그래픽 카드로 구우며 한 개가 메모리를 1.5GB쯤 쓴다. 게임을 켠 채 여러 개를 한꺼번에 돌리면 게임이 느려진다.

확인: `--preview loot`. 첫 줄은 낙하 반복, 둘째 줄은 놓인 모습이다.
