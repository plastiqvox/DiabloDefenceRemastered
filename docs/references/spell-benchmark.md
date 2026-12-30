# 원소 마법 레퍼런스

2026-12-26 조사. 패스 오브 엑자일 1·2와 디아블로 3·4의 기술을 전투 방식 20가지로 묶었다. 화염·냉기·번개 각 20개, 총 60개 설계안이다.

- [시전 자료와 후보 비교 화면](spell-benchmark.html)을 브라우저로 열면 캡처 102장과 POE 2 무음 영상 42개를 오프라인으로 볼 수 있다.
- 시전 동작과 이펙트의 박자는 [주문 이펙트와 시전 동작 레퍼런스](spell-effects.md)에서 다룬다. 이 영상들을 프레임으로 재고 우리 주문과 비교했다.
- 주문명과 서클은 제안 단계다. 현재 게임 규칙은 [기획서](../gdd.md)와 [게임 데이터](../../src/DiabloDefenceRemastered/Data/)를 기준으로 확인한다.
- 후보별로 적용 방법과 기존 주문과의 차이를 먼저 적었다. 아래 출처 목록은 원작에서 참고한 동작이다. 룬이나 패치에 따라 시전 화면과 설명이 다를 수 있다.

## 먼저 시험할 세 가지

| 원소 | 후보 | 확인할 점 |
|---|---|---|
| 화염 | 잿빛 태양 | 적을 모으고 다른 주문으로 터뜨리는 조작이 하이드라의 자동 사격과 구별되는가? |
| 냉기 | 빙정 장벽 | 해골 궁수의 화살을 막으면서 몬스터 이동과 이셀라 저격 전조를 방해하지 않는가? |
| 번개 | 벼락 종 | 단독 보스전에서도 배치가 의미 있고 한 번의 시전으로 종이 여러 번 울리지 않는가? |

## 전투 방식별 색인

우선 검토 15개와 후속 신규 후보 29개, 자원·방어 밸런스를 살펴볼 실험안 6개, 기존 주문 변형 10개로 나눴다.

| 번호 | 전투 방식 | 화염 | 냉기 | 번개 |
|---|---|---|---|---|
| 01 | [표식을 새기고 터뜨리기](#group-01) | 장송의 낙인 | 동상의 쐐기 | 천둥 사슬 |
| 02 | [길목과 경계선](#group-02) | 불씨의 관문 | 빙정 장벽 | 뇌옥 |
| 03 | [이동을 공격으로 바꾸기](#group-03) | 잿길 | 서리 귀환 | 질주하는 번개 |
| 04 | [거리와 탄도](#group-04) | 유황 탄환 | 빙하의 창 | 회귀 전륜 |
| 05 | [예고 후 떨어지는 일격](#group-05) | 화형 기둥 | 서리 묘비 | 낙뢰의 피뢰침 |
| 06 | [흡수와 반격](#group-06) | 잿빛 갑주 | 얼음 관 | 반뢰 |
| 07 | [몰아치는 연속 타격](#group-07) | 산개 화구 | 서리 부채 | 갈림 벼락 |
| 08 | [소환물의 위치 고르기](#group-08) | 잿빛 태양 | 서리 파수꾼 | 매설 전극 |
| 09 | [집중과 방출](#group-09) | 화형진 | 백야의 실 | 창뢰 |
| 10 | [근접 마법과 끝거리](#group-10) | 화인장 | 서리 낫 | 뇌편 |
| 11 | [처치 후 이어지는 공격](#group-11) | 혼불 | 쇄빙의 서약 | 뇌운의 유산 |
| 12 | [지면을 따라 갈라지는 공격](#group-12) | 용맥 | 쇄빙 능선 | 천둥 골 |
| 13 | [표적을 쫓는 마법](#group-13) | 잿불 까마귀 | 설원의 눈 | 추적 뇌창 |
| 14 | [한 자리에 남아 얻는 보상](#group-14) | 희생의 화로 | 겨울 피난처 | 과충전 성역 |
| 15 | [적을 유인하는 함정](#group-15) | 화약 인장 | 살얼음 | 벼락 종 |
| 16 | [날아가는 동안 조작하기](#group-16) | 유성의 꼬리 | 원격 서리꽃 | 벼락 징검다리 |
| 17 | [몸 주변을 지키는 궤도](#group-17) | 등불 행렬 | 서리 위성 | 전하 고리 |
| 18 | [포위에서 빠져나오기](#group-18) | 불뱀의 턱 | 혜성 후퇴 | 자기 소용돌이 |
| 19 | [지속 피해를 한 번에 거두기](#group-19) | 잔불 회수 | 해빙의 칼 | 방전 명령 |
| 20 | [오래 준비하는 대마법](#group-20) | 붉은 분화구 | 서리 군단 | 폭풍의 심판 |

<a id="group-01"></a>

## 01. 표식을 새기고 터뜨리기

다음 공격의 시점이나 위치에 따라 보상이 달라진다.

### 장송의 낙인 · 화염 3서클 · 우선 검토

첫 불씨와 함께 낙인을 새긴다. 직전과 다른 주문을 맞히면 불씨가 하나 더 켜진다. 세 번째 불씨가 터지며 주위에 불을 옮긴다.

파이어 볼과 달리 적을 모은 뒤 터뜨릴 수 있다. 지속 피해는 시전당 한 번만 세고, 옮겨붙은 불은 전염시키지 않는다.

- POE 1 [Explosive Arrow](https://poedb.tw/us/Explosive_Arrow) — 꽂힌 화살 수가 폭발에 영향을 준다. · [캡처](https://www.poewiki.net/wiki/File:Explosive_Arrow_skill_screenshot.jpg)
- 디아블로 4 [Fire Bolt](https://www.purediablo.com/diablo4/Fire_Bolt) — 부착 후 연속 폭발하는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,25,Feuerblitz.html)
- POE 2 [Ember Fusillade](https://poe2db.tw/us/Ember_Fusillade) — 머리 위에 불씨를 모아 시간차로 날린다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/EmberFusilade.webm)

### 동상의 쐐기 · 냉기 3서클 · 신규 후보

둔화된 적을 관통하는 쐐기를 박는다. 다음 냉기 적중 때 뒤쪽으로 쪼개진다.

글레이셜 스파이크의 원형 빙결과 구분한다. 보스에게도 둔화 대신 쐐기 자체로 발동한다.

- POE 2 [Freezing Mark](https://poe2db.tw/us/Freezing_Mark) — 표적이 얼면 징표가 발동한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/FreezingMark.webm)
- POE 1 [Ice Shot](https://poedb.tw/us/Ice_Shot) — 피격 지점 뒤로 냉기가 퍼진다. · [캡처](https://www.poewiki.net/wiki/File:Ice_Shot_skill_screenshot.jpg)
- 디아블로 4 [Ice Shards](https://www.purediablo.com/diablo4/Ice_Shards) — 여러 파편을 큰 가시로 합치는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,31,Eissplitter.html)
- POE 2 [Ice Shot](https://poe2db.tw/us/Ice_Shot) — 정면에서 첫 목표를 타격하는 냉기 화살의 실루엣을 본다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/IceShot.webm)

### 천둥 사슬 · 번개 3서클 · 우선 검토

표적 한 명과 번개로 연결된다. 시야와 거리를 유지하며 옆으로 피하면 줄기가 굵어지며 마지막에 벼락이 친다.

체인 라이트닝으로 처리하기 힘든 단독 보스용이다. 거리와 벽으로 끊기며 연결 중 표적을 바꿀 수 없다.

- POE 2 [Lightning Conduit](https://poe2db.tw/us/Lightning_Conduit) — 감전된 대상을 노려 강한 낙뢰를 부른다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/LightningConduit.webm)
- POE 1 [Galvanic Field](https://poedb.tw/us/Galvanic_Field) — 감전된 적에 전기장이 생긴다.
- 디아블로 4 [Chain Lightning](https://www.purediablo.com/diablo4/Chain_Lightning) — 다음 표적이 부족할 때 마지막 대상의 피해를 보완한다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,32,Kettenblitz.html)

<a id="group-02"></a>

## 02. 길목과 경계선

좁은 복도에서 누구를 통과시키고 무엇을 막을지 고른다.

### 불씨의 관문 · 화염 2서클 · 기존 주문 변형

파이어 월을 통과한 내 투사체가 불씨 하나를 얻어 적중 지점에 짧은 불길을 남긴다.

기존 벽의 강화 선택지다. 한 투사체에 한 번만 붙고 다중 발사도 한 묶음으로 계산한다.

- POE 2 [Flame Wall](https://poe2db.tw/us/Flame_Wall) — 통과시킨 투사체에 화염이 더해진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/FlameWall.webm)
- POE 1 [Flame Wall](https://poedb.tw/us/Flame_Wall) — 불길을 가로질러 쏘는 위치가 중요하다.
- 디아블로 4 [Firewall](https://www.purediablo.com/diablo4/Firewall) — 지속시간과 위력을 맞바꾸는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,43,Feuerwand.html)

### 빙정 장벽 · 냉기 2서클 · 우선 검토

바라보는 쪽에 반달 모양 얼음판을 세운다. 일반 화살을 막을 때마다 금이 가고 깨질 때 전방으로 파편을 쏜다.

프로스트 실드와 달리 설치 후 자리를 떠날 수 있다. 이동 경로와 보스의 관통 사격은 막지 않는다.

- POE 2 [Frost Wall](https://poe2db.tw/us/Frost_Wall) — 충격에 깨지는 얼음 결정으로 통로를 막는다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/FrostWall.webm)
- POE 1 [Frost Wall](https://poedb.tw/us/Frost_Wall) — 적과 시전자 사이에 벽을 만든다. · [캡처](https://www.poewiki.net/wiki/File:Frost_Wall_skill_screenshot.jpg)
- POE 2 [Glacial Bolt](https://poe2db.tw/us/Glacial_Bolt) — 비행이 끝나는 지점에 얼음벽 두 줄을 만든다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/GlacialBolt.webm)

### 뇌옥 · 번개 4서클 · 실험안

적 무리를 둘러싼 고리가 잠시 후 닫힌다. 테두리를 넘은 적만 감전되고 중심은 안전하다.

기존 노바와 달리 적을 밖으로 유인해야 한다. 삭제한 번개벽처럼 길을 계속 막지 않으며 개체당 한 번만 발동한다.

- POE 1 [Shock Nova](https://poedb.tw/us/Shock_Nova) — 바깥 고리에 별도 타격이 있다.
- POE 2 [Orb of Storms](https://poe2db.tw/us/Orb_of_Storms) — 전기 구체가 주변에 연쇄 번개를 쏜다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/OrbofStorms.webm)
- 디아블로 3 [Slow Time · Point of No Return](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/slow-time) — 경계를 드나드는 적에게 반응한다.

<a id="group-03"></a>

## 03. 이동을 공격으로 바꾸기

대시 한 번의 방향과 도착점이 피해를 결정한다.

### 잿길 · 화염 2서클 · 우선 검토

다음 회피가 지나간 자리에 발자국이 남는다. 추격자가 밟은 자리부터 역순으로 불이 붙는다.

파이어 월보다 추격전에서 유리하다. 추가 무적이나 무료 회피를 주지 않고 같은 적은 한 번만 점화한다.

- POE 1 [Flame Dash](https://poedb.tw/us/Flame_Dash) — 돌진한 자리에 타는 길이 남는다. · [캡처](https://www.poewiki.net/wiki/File:Flame_Dash_skill_screenshot.jpg)
- 디아블로 3 [Arcane Orb · Scorch](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/arcane-orb) — 굴러간 길에 불이 남는다.
- 디아블로 4 [Inferno](https://www.purediablo.com/diablo4/Inferno) — 주인을 따라다니는 화염 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,46,Inferno.html)

### 서리 귀환 · 냉기 4서클 · 신규 후보

얼음 발톱을 앞으로 보낸다. 날아가는 동안 다시 누르면 발톱으로 이동하고, 놓아두면 발톱이 돌아오며 적을 벤다.

텔레포트와 달리 이동과 회수 피해 중 하나를 고른다. 벽 너머 이동은 막고 키를 뗐다 다시 눌러야 이동한다.

- POE 2 [Frostbolt](https://poe2db.tw/us/Frostbolt) — 느리게 관통하다 지형에 닿아 터진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Frostbolt.webm)
- POE 1 [Frostblink](https://poedb.tw/us/Frostblink) — 출발과 도착 지점에 냉기 효과가 난다.
- 디아블로 3 [Teleport · Reversal](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/teleport) — 두 번째 입력으로 출발점에 돌아간다.

### 질주하는 번개 · 번개 4서클 · 기존 주문 변형

텔레포트의 이동 거리를 줄이는 대신 통과한 적에 전하를 붙이고 도착 시 가장 가까운 전하만 폭발시킨다.

기존 텔레포트의 근접 진입형 선택지다. 대시 무적과 겹치지 않게 피격 가능 상태를 유지한다.

- POE 2 [Lightning Warp](https://poe2db.tw/us/Lightning_Warp) — 적이나 번개 구체를 목적지로 쓸 수 있다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/LightningWarp.webm)
- POE 1 [Lightning Warp](https://poedb.tw/us/Lightning_Warp) — 거리와 지연을 계산해 이동한다.
- 디아블로 3 [Teleport · Calamity](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/teleport) — 착지 시 충격파를 낸다.
- 디아블로 4 [Teleport](https://diablo.4fansites.de/diablo-4-fertigkeiten,35,Teleportation.html) — 진입과 착지를 한 동작으로 읽게 한다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,35,Teleportation.html)

<a id="group-04"></a>

## 04. 거리와 탄도

가깝게 붙을지 멀리 떨어질지 선택하게 한다.

### 유황 탄환 · 화염 2서클 · 신규 후보

불붙은 유황이 바닥을 두 번 튀며 두 번째 착지에서 가장 크게 터진다. 직격하면 그 자리에서 멈춘다.

아이스 블라스트의 단일 바운드와 달리 두 번째 지점에 적을 맞추는 주문이다. 같은 적에게 폭발이 중첩되지 않는다.

- POE 1 [Rolling Magma](https://poedb.tw/us/Rolling_Magma) — 바닥을 튀며 연속 폭발한다. · [캡처](https://www.poewiki.net/wiki/File:Rolling_Magma_skill_screenshot.jpg)
- POE 2 [Rolling Magma](https://poe2db.tw/us/Rolling_Magma) — 변신 후 용암 덩이를 던져 튕긴다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/RollingMagma.webm)
- 디아블로 4 [Fireball](https://www.purediablo.com/diablo4/Fireball) — 매 착지 시 폭발하는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,29,Feuerball.html)

### 빙하의 창 · 냉기 3서클 · 우선 검토

가까이서는 가는 창 하나다. 일정 거리를 넘으면 얼음 껍질이 벗겨지며 가속하고 첫 대상 뒤로 갈라진다.

아이스 볼트의 자동 일제 사격과 달리 거리를 벌려야 한다. 가까운 표적에는 파편이 돌아오지 않는다.

- POE 1 [Ice Spear](https://poedb.tw/us/Ice_Spear) — 비행 도중 두 번째 형태로 바뀐다. · [캡처](https://www.poewiki.net/wiki/File:Ice_Spear_skill_screenshot.jpg)
- POE 1 [Ice Spear of Splitting](https://poedb.tw/us/Ice_Spear_of_Splitting) — 첫 명중 후 분산된다.
- POE 2 [Glacial Cascade](https://poe2db.tw/us/Glacial_Cascade) — 연속 균열 끝에서 큰 가시가 솟는다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/GlacialCascade.webm)
- POE 1 [Frostbolt](https://poedb.tw/us/Frostbolt) — 느린 직진탄과 가속형의 차이를 비교한다. · [캡처](https://www.poewiki.net/wiki/File:Frostbolt_skill_screenshot.jpg)

### 회귀 전륜 · 번개 3서클 · 신규 후보

허리 높이의 전기 고리가 퍼졌다 돌아온다. 바깥 끝에서 맞히면 두 번의 파동이 겹친다.

즉시 주변을 비우는 노바와 달리 최적 거리가 있다. 시전 위치에 중심을 고정하고 왕복 각각 한 번만 맞힌다.

- POE 1 [Shock Nova](https://poedb.tw/us/Shock_Nova) — 바깥 고리로 거리 보상을 준다.
- POE 2 [Storm Wave](https://poe2db.tw/us/Storm_Wave) — 전방 지면에 전격을 보낸다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/StormWave.webm)
- 디아블로 3 [Wave of Force · Static Pulse](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/wave-of-force) — 파동으로 적을 맞혀 자원을 돌려받는다.
- 디아블로 4 [Spark](https://diablo.4fansites.de/diablo-4-fertigkeiten,27,Funke.html) — 짧은 전격이 여러 번 닿는 기본 공격이다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,27,Funke.html)

<a id="group-05"></a>

## 05. 예고 후 떨어지는 일격

몬스터의 공격 후 빈틈이나 접근 속도를 읽고 쓴다.

### 화형 기둥 · 화염 3서클 · 신규 후보

표적의 현재 발밑에 재가 소용돌이치고 잠깐 뒤 좁은 불기둥이 솟는다. 한가운데 맞히면 불씨가 되돌아온다.

메테오보다 빠르고 잔류 지대가 없다. 표식이 생기면 위치가 고정돼 빠른 적은 빗나갈 수 있다.

- POE 1 [Flameblast](https://poedb.tw/us/Flameblast) — 충전한 원형 범위가 한꺼번에 폭발한다. · [캡처](https://www.poewiki.net/wiki/File:Flameblast_skill_screenshot.jpg)
- 디아블로 3 [Meteor](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/) — 잠시 뒤 하늘에서 낙하물이 떨어진다.
- 디아블로 4 [Meteor](https://www.purediablo.com/diablo4/Meteor) — 빈도와 범위를 맞바꾸는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,42,Meteor.html)

### 서리 묘비 · 냉기 2서클 · 신규 후보

조준한 지점에 얼음 덩이가 자란다. 시간이 지나거나 돌진하는 적과 부딪히면 부서지면서 둔화를 건다.

글레이셜 스파이크와 달리 미리 놓는다. 보스 돌진은 끊지 않고 깨지는 피해만 준다.

- POE 2 [Frost Bomb](https://poe2db.tw/us/Frost_Bomb) — 냉기 구체가 맥동하다 터진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/FrostBomb.webm)
- POE 1 [Frost Bomb](https://poedb.tw/us/Frost_Bomb) — 마지막 폭발까지 지연이 있다. · [캡처](https://www.poewiki.net/wiki/File:Frost_Bomb_skill_screenshot.jpg)
- POE 2 [Glacial Bolt](https://poe2db.tw/us/Glacial_Bolt) — 착탄 위치에 부술 수 있는 결정을 남긴다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/GlacialBolt.webm)

### 낙뢰의 피뢰침 · 번개 3서클 · 우선 검토

바닥에 청동 못을 꽂고 잠시 뒤 낙뢰를 부른다. 그 순간 원 안에 서 있으면 마나 일부를 돌려받는다.

썬더 스톰과 달리 내 위치를 걸고 자원을 되찾는다. 같은 낙뢰에서 회복은 한 번만 가능하다.

- POE 2 [Stormcaller Arrow](https://poe2db.tw/us/Stormcaller_Arrow) — 박힌 화살에 뒤늦게 벼락이 친다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/StormcallerArrow.webm)
- POE 1 [Storm Call](https://poedb.tw/us/Storm_Call) — 표시한 위치에 낙뢰가 떨어진다.
- 디아블로 3 [Electrocute · Surge of Power](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/electrocute) — 타격에 자원 회복을 결합한다. · [캡처](https://assets.diablo3.blizzard.com/d3/media/screenshots/wizard-casting-electrocute-large.jpg)

<a id="group-06"></a>

## 06. 흡수와 반격

피해야 할 공격과 일부러 받아낼 공격을 가른다.

### 잿빛 갑주 · 화염 3서클 · 신규 후보

마른 재로 갑옷을 두른다. 막아낸 첫 근접 공격의 방향으로 뜨거운 재가 터진다.

프로스트 실드의 여러 차례 피해 감소와 구분해 근접 한 번만 받아낸다. 독늪과 화상에는 작동하지 않는다.

- POE 1 [Molten Shell](https://poedb.tw/us/Molten_Shell) — 흡수한 피해가 보호막 종료 시 폭발로 바뀐다. · [캡처](https://www.poewiki.net/wiki/File:Molten_Shell_skill_screenshot.jpg)
- 디아블로 3 [Diamond Skin · Diamond Shards](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/diamond-skin) — 방어가 끝나며 파편을 뿜는다.
- 디아블로 3 [Arcane Torrent · Flame Ward](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/arcane-torrent) — 공격을 유지하는 동안 생존력을 보탠다.

### 얼음 관 · 냉기 4서클 · 실험안

스스로 얼음에 갇혀 짧게 피해를 버틴다. 일찍 깨고 나오면 남은 시간만큼 큰 파편을 쏜다.

공격과 이동을 포기해야 한다. 대시와 연달아 써 무적 시간이 과해지지 않는지 본다.

- 디아블로 4 [Deep Freeze](https://www.purediablo.com/diablo4/Deep_Freeze) — 얼음에 자신을 가두고 주위에 냉기를 준다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,45,Tieffrieren.html)
- POE 1 [Arctic Armour](https://poedb.tw/us/Arctic_Armour) — 멈춰 서는 행위에 방어 보상이 있다. · [캡처](https://www.poewiki.net/wiki/File:Arctic_Armour_skill_screenshot.jpg)
- 디아블로 3 [Ice Armor · Ice Reflect](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/ice-armor) — 근접 피격 시 서리 폭발이 생긴다.

### 반뢰 · 번개 1서클 · 기존 주문 변형

라이트닝 실드로 받아친 전기를 손에 모은다. 다음 주문에 실어 사수 대신 내가 고른 표적에게 쏜다.

현재의 자동 반격과 사방으로 퍼지는 차지드 볼트를 포기한다. 탄막을 여러 발 막아도 저장할 수 있는 전하는 하나다.

- POE 1 [Tempest Shield](https://poedb.tw/us/Tempest_Shield) — 막기에 성공하면 번개로 응수한다.
- 디아블로 3 [Storm Armor · Reactive Armor](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/storm-armor) — 피격한 공격자에게 전격을 돌려준다.
- 디아블로 4 [Chain Lightning](https://www.purediablo.com/diablo4/Chain_Lightning) — 한 지점에서 다른 대상으로 번개를 옮기는 궤적을 비교한다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,32,Kettenblitz.html)

<a id="group-07"></a>

## 07. 몰아치는 연속 타격

첫 적 뒤에 선 적과 옆으로 퍼진 적을 다르게 상대한다.

### 산개 화구 · 화염 3서클 · 기존 주문 변형

파이어 볼이 처음 맞은 적 뒤쪽으로만 작은 불덩이를 쏟는다. 앞줄의 방패병을 기점으로 삼는다.

원형 폭발을 줄인 파이어 볼 변형이다. 첫 표적은 뒤쪽 파편에 다시 맞지 않는다.

- POE 2 [Fireball](https://poe2db.tw/us/Fireball) — 조건에 따라 추가 화구가 고리로 퍼진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Fireball.webm)
- POE 2 [Molten Blast](https://poe2db.tw/us/Molten_Blast) — 충돌 뒤 작은 용암 파편을 흩뿌린다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/MoltenBlast.webm)
- POE 1 [Fireball](https://poedb.tw/us/Fireball) — 충돌 지점에서 터지는 기본형이다. · [캡처](https://www.poewiki.net/wiki/File:Fireball_skill_screenshot.jpg)

### 서리 부채 · 냉기 2서클 · 신규 후보

여러 갈래 얼음살을 넓게 뿌린다. 서로 다른 적을 맞힌 수에 비례해 마지막 한 발이 굵어진다.

아이스 볼트의 단일 집중과 구분한다. 한 보스에게 여러 발을 겹쳐도 강화 횟수는 하나다.

- POE 2 [Freezing Salvo](https://poe2db.tw/us/Freezing_Salvo) — 저장한 횟수만큼 투사체를 연발한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/FreezingSalvo.webm)
- 디아블로 4 [Ice Shards](https://www.purediablo.com/diablo4/Ice_Shards) — 파편을 한 발로 합치는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,31,Eissplitter.html)
- POE 1 [Freezing Pulse](https://poedb.tw/us/Freezing_Pulse) — 거리가 멀수록 위력이 줄어든다. · [캡처](https://www.poewiki.net/wiki/File:Freezing_Pulse_skill_screenshot.jpg)

### 갈림 벼락 · 번개 3서클 · 기존 주문 변형

체인 라이트닝 첫 적중 시 다음 두 적에게 동시에 갈라진다. 남는 갈래는 마지막 적에게 약하게 합쳐진다.

체인 라이트닝을 보스전에서도 쓸 선택지다. 같은 적 사이를 무한히 왕복하지 않는다.

- POE 2 [Arc](https://poe2db.tw/us/Arc) — 가까운 적에게 차례로 이어진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Arc.webm)
- 디아블로 3 [Electrocute · Chain Lightning](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/electrocute) — 연쇄 대상을 늘린다. · [캡처](https://assets.diablo3.blizzard.com/d3/media/screenshots/wizard-casting-electrocute-large.jpg)
- 디아블로 4 [Chain Lightning](https://www.purediablo.com/diablo4/Chain_Lightning) — 남는 연쇄 횟수를 단일 피해로 돌린다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,32,Kettenblitz.html)
- POE 1 [Lightning Arrow](https://poedb.tw/us/Lightning_Arrow) — 명중한 적 주변을 추가 타격한다.

<a id="group-08"></a>

## 08. 소환물의 위치 고르기

소환체를 두는 위치가 다음 주문의 발사점을 바꾼다.

### 잿빛 태양 · 화염 4서클 · 우선 검토

작은 태양이 느리게 맥동한다. 다음 화염 주문을 태양에 맞히면 그 지점에서 한 번 크게 폭발한다.

하이드라처럼 자동 사격을 반복하지 않는다. 구체는 하나만 유지하고 다른 주문의 마나도 정상 소모한다.

- POE 2 [Solar Orb](https://poe2db.tw/us/Solar_Orb) — 반복해서 열기를 내며 다른 주문의 중심이 될 수 있다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/SolarOrb.webm)
- POE 1 [Cremation](https://poedb.tw/us/Cremation) — 한 지점에서 불붙은 투사체가 계속 솟는다. · [캡처](https://www.poewiki.net/wiki/File:Cremation_skill_screenshot.jpg)
- 디아블로 4 [Hydra](https://www.purediablo.com/diablo4/Hydra) — 머릿수와 공격 방식이 바뀌는 소환이다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,38,Hydra.html)

### 서리 파수꾼 · 냉기 3서클 · 신규 후보

등 뒤에 얼음 단검이 떠 있다가 내 뒤로 접근하는 적에게 날아간다. 정면의 적은 무시한다.

아이스 볼트와 시각적으로 구분하도록 허리 높이에 둔다. 자동 방어는 한 번뿐이며 공격을 지워주지 않는다.

- 디아블로 4 [Ice Blades](https://www.purediablo.com/diablo4/Ice_Blades) — 얼음 칼날이 시전자와 별개로 싸운다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,39,Eisklingen.html)
- 디아블로 3 [Familiar · Icicle](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/familiar) — 동행하는 사역마가 냉기 공격을 돕는다.
- POE 1 [Winter Orb](https://poedb.tw/us/Winter_Orb) — 충전한 구체가 이동 중에도 투사체를 쏜다.

### 매설 전극 · 번개 2서클 · 신규 후보

표적 옆 바닥에 전극을 꽂는다. 번개가 전극을 경유하면 반대편 적에게 한 번 더 뻗는다.

센트리와 달리 혼자서는 사격하지 않는다. 전극 사이의 연쇄는 한 번으로 제한한다.

- POE 2 [Lightning Rod](https://poe2db.tw/us/Lightning_Rod) — 남겨진 화살이 연쇄 번개의 경유지가 된다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/LightningRod.webm)
- POE 1 [Orb of Storms](https://poedb.tw/us/Orb_of_Storms) — 범위 안에서 번개 주문 시전과 호응한다.
- POE 2 [Storm Lance](https://poe2db.tw/us/Storm_Lance) — 지면에 박힌 창이 주기적으로 방전한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/StormLance.webm)

<a id="group-09"></a>

## 09. 집중과 방출

얼마나 오래 서 있을 수 있는지 판단하게 한다.

### 화형진 · 화염 4서클 · 우선 검토

발밑의 숯 문양이 넓어진다. 키를 놓으면 한꺼번에 터진다. 빨리 놓으면 좁고 빠르게 적을 떼어낸다.

인페르노는 지속 피해, 화형진은 마지막 한 번에 집중한다. 최대 충전 시 자동 방출하고 대시로 취소할 때는 폭발하지 않는다.

- POE 2 [Flameblast](https://poe2db.tw/us/Flameblast) — 집중한 만큼 넓고 강해진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Flameblast.webm)
- POE 1 [Flameblast](https://poedb.tw/us/Flameblast) — 충전을 끝낼 시점이 핵심이다. · [캡처](https://www.poewiki.net/wiki/File:Flameblast_skill_screenshot.jpg)
- 디아블로 3 [Explosive Blast · Short Fuse](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/explosive-blast) — 지연이 짧은 자기 중심 폭발이다.

### 백야의 실 · 냉기 3서클 · 신규 후보

한 적에게 가느다란 냉기 광선을 잇는다. 손을 떼면 연결선이 얼어 칼날처럼 부서진다.

인페르노보다 폭이 좁다. 보스는 빙결 대신 마지막 파열 피해만 받는다. 자동으로 다른 적에게 옮겨가지 않는다.

- 디아블로 3 [Ray of Frost · Snow Blast](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/ray-of-frost) — 광선에 맞은 적이 이후 냉기 피해를 더 받는다. · [캡처](https://sullla.com/D3/snowbelle1.html)
- POE 1 [Creeping Frost](https://poedb.tw/us/Creeping_Frost) — 명중 후 냉기 영역이 적을 따라간다. · [캡처](https://www.poewiki.net/wiki/File:Creeping_Frost_skill_screenshot.jpg)
- 디아블로 4 [Frost Bolt](https://www.purediablo.com/diablo4/Frost_Bolt) — 한 표적에게 냉기를 쌓는 기본형이다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,26,Frostblitz.html)
- POE 1 [Scorching Ray](https://poedb.tw/us/Scorching_Ray) — 다른 원소의 지속 광선과 회전 속도를 비교한다. · [캡처](https://www.poewiki.net/wiki/File:Scorching_Ray_skill_screenshot.jpg)

### 창뢰 · 번개 4서클 · 우선 검토

충전할수록 번개가 가늘고 길어지며 손을 떼면 일직선으로 관통한다. 최대 충전 때 한 번 섬광이 난다.

예전 직선 라이트닝과 구분해 충전 중 방향 전환을 늦춘다. 적의 저격 예고선과 색이 섞이지 않게 한다.

- POE 1 [Crackling Lance](https://poedb.tw/us/Crackling_Lance) — 반복 시전할수록 갈래가 모인다.
- POE 2 [Plasma Blast](https://poe2db.tw/us/Plasma_Blast) — 오래 모은 뒤 강한 관통탄을 쏜다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/PlasmaBlast.webm)
- 디아블로 3 [Electrocute · Lightning Blast](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/electrocute) — 직선 관통형 전격으로 바뀐다. · [캡처](https://assets.diablo3.blizzard.com/d3/media/screenshots/wizard-casting-electrocute-large.jpg)

<a id="group-10"></a>

## 10. 근접 마법과 끝거리

위험한 근접 거리로 들어가야 얻는 이득을 둔다.

### 화인장 · 화염 2서클 · 신규 후보

손바닥에 불을 모아 코앞의 적에게 찍는다. 이미 불타는 적을 맞히면 남은 화상 일부를 즉시 터뜨린다.

파이어 볼트만으로는 화상이 걸리지 않는다. 단독으로도 짧게 밀쳐내며 보스에게는 밀치기를 적용하지 않는다.

- POE 1 [Flame Surge](https://poedb.tw/us/Flame_Surge) — 불타는 적을 노릴 이유를 준다. · [캡처](https://www.poewiki.net/wiki/File:Flame_Surge_skill_screenshot.jpg)
- 디아블로 3 [Spectral Blade · Flame Blades](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/spectral-blade) — 가까운 적을 베어 화염 공격을 강화한다.
- POE 2 [Incinerate](https://poe2db.tw/us/Incinerate) — 먼저 소모한 마나를 불길의 연료로 쓴다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Incinerate.webm)

### 서리 낫 · 냉기 3서클 · 신규 후보

지팡이를 휘둘러 반원을 벤다. 낫 끝에 걸린 적만 길게 둔화하고 안쪽 적은 살짝 밀려난다.

프로스트 노바보다 뒤가 빈다. 다수의 적을 동시에 얼리는 효과는 넣지 않는다.

- POE 2 [Ice Strike](https://poe2db.tw/us/Ice_Strike) — 연속 근접 공격의 마지막 타격에 무게를 둔다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/IceStrike.webm)
- 디아블로 3 [Spectral Blade · Ice Blades](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/spectral-blade) — 빙결 대상과 근접 칼날을 연결한다.
- POE 1 [Ice Crash](https://poedb.tw/us/Ice_Crash) — 중심에서 바깥으로 단계별 충격이 이어진다. · [캡처](https://www.poewiki.net/wiki/File:Ice_Crash_skill_screenshot.jpg)

### 뇌편 · 번개 2서클 · 우선 검토

전방을 채찍으로 훑고 지팡이 끝에서 가느다란 번개가 더 뻗는다. 끝을 맞히면 마나를 조금 돌려받는다.

차지드 볼트와 달리 사거리 끝이 가장 효율적이다. 한 번 휘둘러 여러 적을 맞혀도 회복은 한 번이다.

- 디아블로 4 [Arc Lash](https://www.purediablo.com/diablo4/Arc_Lash) — 앞쪽을 휘어진 전격으로 친다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,24,Elektropeitsche.html)
- 디아블로 3 [Electrocute · Arc Lightning](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/electrocute) — 짧은 부채꼴로 전격을 퍼뜨린다. · [캡처](https://assets.diablo3.blizzard.com/d3/media/screenshots/wizard-casting-electrocute-large.jpg)
- POE 2 [Falling Thunder](https://poe2db.tw/us/Falling_Thunder) — 내려찍는 동작으로 전방을 덮는다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/FallingThunder.webm)

<a id="group-11"></a>

## 11. 처치 후 이어지는 공격

잡몹이 쓰러진 자리를 다음 공격의 재료로 쓴다.

### 혼불 · 화염 3서클 · 신규 후보

적이 죽은 자리에 남은 재를 세 덩이까지 불러낸다. 가장 가까운 적부터 각기 다른 적을 쫓는다.

시체가 없는 보스전에는 작은 기본 불씨 한 발을 준다. 소환수 처치와 혼불의 막타는 새 재를 만들지 않는다.

- POE 1 [Volatile Dead](https://poedb.tw/us/Volatile_Dead) — 시체를 소모해 추적 구체를 만든다. · [캡처](https://www.poewiki.net/wiki/File:Volatile_Dead_skill_screenshot.jpg)
- POE 1 [Detonate Dead](https://poedb.tw/us/Detonate_Dead) — 시체가 폭발의 중심이 된다.
- 디아블로 3 [Disintegrate · Volatility](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/disintegrate) — 광선으로 쓰러뜨린 적이 폭발할 수 있다. · [캡처](https://assets.diablo3.blizzard.com/d3/media/screenshots/wizard-vs-skeleton-king2-large.jpg)

### 쇄빙의 서약 · 냉기 3서클 · 우선 검토

잠시 동안 얼어 죽은 적이 서릿조각을 퍼뜨린다. 조각은 주변 적의 둔화만 갱신한다.

기존 빙결 피해 보너스를 또 곱하지 않는다. 보스는 빙결 누적이 찼을 때 작은 파열로 대체한다.

- POE 1 [Herald of Ice](https://poedb.tw/us/Herald_of_Ice) — 얼어 깨진 적을 중심으로 폭발한다. · [캡처](https://www.poewiki.net/wiki/File:Herald_of_Ice_skill_screenshot.jpg)
- POE 2 [Herald of Ice](https://poe2db.tw/us/Herald_of_Ice) — 공격으로 산산이 부순 적이 주변을 타격한다.
- 디아블로 3 [Ray of Frost · Black Ice](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/ray-of-frost) — 냉기 광선 처치 후 얼음 지대가 남는다. · [캡처](https://sullla.com/D3/snowbelle1.html)
- POE 1 [Ice Nova](https://poedb.tw/us/Ice_Nova) — 바깥으로 퍼지는 냉기 파동의 경계를 비교한다. · [캡처](https://www.poewiki.net/wiki/File:Ice_Nova_skill_screenshot.jpg)

### 뇌운의 유산 · 번개 3서클 · 신규 후보

적이 죽으면 남은 전하가 지팡이로 돌아온다. 다음 직접 공격이 적중할 때 그곳에 추가 낙뢰가 떨어진다.

썬더 스톰처럼 계속 자동으로 떨어지지 않는다. 저장은 한 발뿐이고 추가 낙뢰로 다시 충전할 수 없다.

- POE 2 [Herald of Thunder](https://poe2db.tw/us/Herald_of_Thunder) — 감전된 적을 처치해 뒤이은 공격에 벼락을 싣는다.
- POE 1 [Herald of Thunder](https://poedb.tw/us/Herald_of_Thunder) — 감전 처치가 번개 폭풍을 부른다.
- 디아블로 3 [Electrocute · Forked Lightning](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/electrocute) — 치명타 때 작은 전격이 퍼진다. · [캡처](https://assets.diablo3.blizzard.com/d3/media/screenshots/wizard-casting-electrocute-large.jpg)
- POE 2 [Spark](https://poe2db.tw/us/Spark) — 방전 후 바닥으로 갈라지는 전기 궤적을 비교한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Spark.webm)
- 디아블로 4 [Charged Bolts](https://diablo.4fansites.de/diablo-4-fertigkeiten,33,Comboblitze.html) — 여러 갈래 전격이 바닥을 타고 퍼진다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,33,Comboblitze.html)

<a id="group-12"></a>

## 12. 지면을 따라 갈라지는 공격

바닥의 선으로 도달 지점과 마지막 한 방을 읽게 한다.

### 용맥 · 화염 4서클 · 신규 후보

표적까지 용암 틈을 낸다. 다른 화염 주문이 틈에 닿으면 처음부터 끝까지 한 차례 더 분출한다.

메테오의 넓은 용암과 달리 가는 선만 남긴다. 재분출은 최초 한 번이고 다른 용맥을 깨우지 않는다.

- POE 2 [Volcanic Fissure](https://poe2db.tw/us/Volcanic_Fissure) — 갈라진 지면이 다른 내려찍기에 반응한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/VolcanicFissure.webm)
- 디아블로 3 [Hydra · Mammoth Hydra](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/hydra) — 길쭉한 불길을 뿜는다.
- 디아블로 4 [Firewall](https://www.purediablo.com/diablo4/Firewall) — 바닥의 긴 구간을 태운다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,43,Feuerwand.html)

### 쇄빙 능선 · 냉기 4서클 · 기존 주문 변형

글레이셜 스파이크가 맞은 지점에서 짧은 얼음 능선이 바깥으로 이어진다. 마지막 조각만 높게 솟는다.

첫 폭발 반경을 줄이고 끝거리 보상을 준다. 한 적은 가장 강한 가시 하나만 맞는다.

- POE 1 [Glacial Cascade](https://poedb.tw/us/Glacial_Cascade) — 연속 분출이 적을 밀어낸다. · [캡처](https://www.poewiki.net/wiki/File:Glacial_Cascade_skill_screenshot.jpg)
- POE 2 [Glacial Cascade](https://poe2db.tw/us/Glacial_Cascade) — 끝의 큰 가시가 절정을 만든다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/GlacialCascade.webm)
- POE 1 [Ice Crash](https://poedb.tw/us/Ice_Crash) — 시간차로 범위를 넓힌다. · [캡처](https://www.poewiki.net/wiki/File:Ice_Crash_skill_screenshot.jpg)

### 천둥 골 · 번개 3서클 · 신규 후보

땅에 긴 전격 틈을 긋는다. 틈을 가로질러 처음 달려드는 적이 밟으면 양 끝에서 전기가 마주 달린다.

오래 남는 벽 대신 한 번 터지는 함정이다. 전조 중인 돌진의 진행 방향은 바꾸지 않는다.

- POE 2 [Storm Wave](https://poe2db.tw/us/Storm_Wave) — 지면을 타고 직선 전격이 전진한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/StormWave.webm)
- POE 2 [Lightning Arrow](https://poe2db.tw/us/Lightning_Arrow) — 벽이나 적을 맞힌 자리에서 추가 번개가 뻗는다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/LightningArrow.webm)
- POE 1 [Lightning Trap](https://poedb.tw/us/Lightning_Trap) — 기폭 지점에서 전격이 퍼진다.

<a id="group-13"></a>

## 13. 표적을 쫓는 마법

빠른 적에게 한 번 더 맞힐 방법을 만든다.

### 잿불 까마귀 · 화염 4서클 · 신규 후보

불붙은 까마귀가 표적을 한 번 스친 뒤 선회해 시전자에게 돌아온다. 첫 비행 중 방향을 틀면 귀환 경로가 바뀐다.

하이드라와 차별화하려면 돌아오는 길을 직접 맞추는 비중을 높인다. 벽을 만나면 곧바로 귀환한다.

- POE 1 [Volatile Dead](https://poedb.tw/us/Volatile_Dead) — 작은 불덩이가 스스로 대상을 찾는다. · [캡처](https://www.poewiki.net/wiki/File:Volatile_Dead_skill_screenshot.jpg)
- 디아블로 3 [Magic Missile · Seeker](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/magic-missile) — 투사체가 적을 추적한다.
- POE 2 [Ember Fusillade](https://poe2db.tw/us/Ember_Fusillade) — 불씨가 시간차로 표적에 날아간다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/EmberFusilade.webm)
- POE 1 [Bodyswap](https://poedb.tw/us/Bodyswap) — 목표가 두 번째 폭발의 중심이 된다. · [캡처](https://www.poewiki.net/wiki/File:Bodyswap_skill_screenshot.jpg)

### 설원의 눈 · 냉기 5서클 · 기존 주문 변형

블리자드 중심이 가장 많은 적이 모인 방향으로 천천히 옮겨간다. 적이 사라지면 그 자리에서 끝난다.

고정 지대보다 범위나 시간을 줄인다. 보스의 순간이동까지 추적하지 않도록 이동 거리를 제한한다.

- 디아블로 4 [Blizzard](https://www.purediablo.com/diablo4/Blizzard) — 적을 찾아가는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,41,Blizzard.html)
- POE 1 [Creeping Frost](https://poedb.tw/us/Creeping_Frost) — 장판이 주변 적을 향해 기어간다. · [캡처](https://www.poewiki.net/wiki/File:Creeping_Frost_skill_screenshot.jpg)
- 디아블로 3 [Blizzard](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/) — 고정 지역에 지속 피해를 주는 기준형이다.
- POE 1 [Vortex](https://poedb.tw/us/Vortex) — 자리에 남는 냉기 소용돌이를 비교한다. · [캡처](https://www.poewiki.net/wiki/File:Vortex_skill_screenshot.jpg)

### 추적 뇌창 · 번개 4서클 · 신규 후보

창 한 자루가 잠깐 떠서 고정 표적을 향한다. 첫 명중 후 다른 적이 있으면 둘로 갈라진다.

센트리와 달리 표적을 쫓는 단발이다. 외톨이에게 갈라진 두 발을 몰아주지 않는다.

- 디아블로 4 [Lightning Spear](https://www.purediablo.com/diablo4/Lightning_Spear) — 소환된 창이 적을 찾아간다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,40,Blitzspeer.html)
- POE 2 [Lightning Spear](https://poe2db.tw/us/Lightning_Spear) — 충돌하면 여러 적을 향해 갈라진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/LightningSpear.webm)
- 디아블로 3 [Shock Pulse · Living Lightning](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/shock-pulse) — 떠다니는 번개가 근처를 지진다.

<a id="group-14"></a>

## 14. 한 자리에 남아 얻는 보상

안전한 위치를 확보한 뒤 화력을 높인다.

### 희생의 화로 · 화염 5서클 · 실험안

작은 화로에 서서 체력 일부를 불씨로 바꾼다. 원을 나가면 저장한 불씨가 가까운 적을 태운다.

포션과 횃불을 강요하지 않도록 낮은 체력에서는 자동 종료한다. 자해로 피격 회복 효과가 발동해서는 안 된다.

- POE 1 [Righteous Fire](https://poedb.tw/us/Righteous_Fire) — 스스로 타면서 주변을 태운다. · [캡처](https://www.poewiki.net/wiki/File:Righteous_Fire_skill_screenshot.jpg)
- POE 2 [Solar Orb](https://poe2db.tw/us/Solar_Orb) — 한 자리에 고정된 열원이 맥동한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/SolarOrb.webm)
- 디아블로 4 [Inferno](https://www.purediablo.com/diablo4/Inferno) — 큰 뱀이 고리 모양으로 불길을 만든다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,46,Inferno.html)

### 겨울 피난처 · 냉기 3서클 · 신규 후보

얕은 서리 원 안에 서 있으면 얇은 결정층이 생긴다. 밖으로 나가는 순간 남은 층을 한 번에 흩뿌린다.

프로스트 실드와 함께 쓸 때 흡수량은 합산하지 않는다. 좁은 방에서 상시 방어가 되는지 확인한다.

- POE 1 [Frost Shield](https://poedb.tw/us/Frost_Shield) — 고정 지역에서 피해를 분담한다.
- POE 1 [Arctic Armour](https://poedb.tw/us/Arctic_Armour) — 멈췄을 때 방어 이득이 있다. · [캡처](https://www.poewiki.net/wiki/File:Arctic_Armour_skill_screenshot.jpg)
- 디아블로 3 [Ice Armor · Chilling Aura](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/ice-armor) — 가까운 적에게 냉기를 준다.
- 디아블로 4 [Ice Armor](https://diablo.4fansites.de/diablo-4-fertigkeiten,36,Eisruestung.html) — 마법사 몸에 서리 보호막을 입힌다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,36,Eisruestung.html)

### 과충전 성역 · 번개 4서클 · 실험안

작은 원 안에서 마나를 더 써 다음 번개 주문 한 발을 두 갈래로 만든다. 원을 벗어나면 즉시 종료한다.

마나 회복 주문과 무한 순환하지 않게 복제한 주문은 회복과 추가 발동을 막는다.

- POE 2 [Mana Tempest](https://poe2db.tw/us/Mana_Tempest) — 마나를 소모해 영역 안의 마법을 강화한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/ManaTempest.webm)
- POE 1 [Sigil of Power](https://poedb.tw/us/Sigil_of_Power) — 영역 안에서 소모한 마나가 위력을 올린다.
- 디아블로 3 [Slow Time · Stretch Time](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/slow-time) — 영역 안 아군이 공격 속도 혜택을 얻는다.

<a id="group-15"></a>

## 15. 적을 유인하는 함정

추격자의 다음 한 걸음을 노린다.

### 화약 인장 · 화염 2서클 · 신규 후보

발밑에 타다 남은 인장을 심는다. 적이 지나가면 터지고 폭발 중심에 짧은 잔불이 남는다.

파이어 월보다 좁게 잡아 길목 전체를 봉쇄하지 않는다. 최대 두 개만 남긴다.

- POE 1 [Fire Trap](https://poedb.tw/us/Fire_Trap) — 접촉 폭발 뒤 불붙은 땅이 남는다. · [캡처](https://www.poewiki.net/wiki/File:Fire_Trap_skill_screenshot.jpg)
- POE 2 [Fire Trap](https://poe2db.tw/us/Fire_Trap) — 적이 건드리면 점화에 유리한 폭발이 난다.
- 디아블로 3 [Arcane Torrent · Arcane Mines](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/arcane-torrent) — 투사체 대신 지뢰를 배치한다.

### 살얼음 · 냉기 2서클 · 우선 검토

후퇴하며 작은 얼음 조각을 흩뿌린다. 잠깐 뒤 무장한 조각을 밟으면 발목 높이에서 터진다.

프로스트 노바와 달리 이미 붙은 적에게는 약하다. 보스에게는 속박 대신 파편 피해를 준다.

- POE 2 [Ice Shards](https://poe2db.tw/us/Ice_Shards) — 지면에 남은 파편이 시간을 두고 작동한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/IceShards.webm)
- POE 1 [Ice Trap](https://poedb.tw/us/Ice_Trap) — 함정 주위가 연속해서 폭발한다. · [캡처](https://www.poewiki.net/wiki/File:Ice_Trap_skill_screenshot.jpg)
- POE 1 [Icicle Mine](https://poedb.tw/us/Icicle_Mine) — 설치한 지점에서 고드름을 뿌린다.
- POE 1 [Cold Snap](https://poedb.tw/us/Cold_Snap) — 냉기 지대가 넓어지며 지속 피해를 준다. · [캡처](https://www.poewiki.net/wiki/File:Cold_Snap_skill_screenshot.jpg)

### 벼락 종 · 번개 3서클 · 신규 후보

작은 종을 떨어뜨린다. 다른 주문으로 종을 치면 좁은 충격파가 퍼지고 세 번째 울림에 깨진다.

센트리와 달리 직접 작동시켜야 한다. 인페르노 한 번으로 전부 울리지 않게 시전당 한 번만 센다.

- POE 2 [Tempest Bell](https://poe2db.tw/us/Tempest_Bell) — 공격으로 종을 울려 충격파를 만든다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/TempestBell.webm)
- POE 1 [Lightning Spire Trap](https://poedb.tw/us/Lightning_Spire_Trap) — 일정 시간 반복 타격한다.
- POE 2 [Storm Lance](https://poe2db.tw/us/Storm_Lance) — 창을 꽂아 지속 방전의 중심으로 쓴다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/StormLance.webm)

<a id="group-16"></a>

## 16. 날아가는 동안 조작하기

첫 발을 쏜 뒤 위치를 바꾸거나 기폭 시점을 선택한다.

### 유성의 꼬리 · 화염 3서클 · 신규 후보

불덩이를 천천히 굴려 보내고 다시 눌러 옆으로 불꽃을 펼친다. 그대로 두면 끝에서 좁게 터진다.

파이어 볼의 즉시 폭발과 구분한다. 발사 키를 계속 누르고 있을 때는 수동 기폭으로 해석하지 않는다.

- POE 2 [Molten Blast](https://poe2db.tw/us/Molten_Blast) — 충돌 뒤 파편이 갈라진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/MoltenBlast.webm)
- POE 1 [Fireball](https://poedb.tw/us/Fireball) — 충돌 지점의 폭발을 기준으로 삼는다. · [캡처](https://www.poewiki.net/wiki/File:Fireball_skill_screenshot.jpg)
- 디아블로 4 [Fireball](https://www.purediablo.com/diablo4/Fireball) — 튕기는 변형으로 경로를 바꾼다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,29,Feuerball.html)

### 원격 서리꽃 · 냉기 3서클 · 우선 검토

서리 구체를 보내고 다시 누르면 현재 구체 위치에서 노바가 퍼진다. 끝까지 가면 작게 자동 폭발한다.

프로스트 노바를 배웠다면 강화 선택지로도 가능하다. 직접 기폭할 때만 넓게 얼린다.

- POE 2 [Ice Nova](https://poe2db.tw/us/Ice_Nova) — 날아가는 서리탄 근처에서 파동을 일으킨다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/IceNova.webm)
- POE 1 [Ice Nova of Frostbolts](https://poedb.tw/us/Ice_Nova_of_Frostbolts) — 서리탄을 원격 폭발의 기점으로 쓴다.
- 디아블로 4 [Frost Nova](https://www.purediablo.com/diablo4/Frost_Nova) — 주변 적을 얼리는 기준형이다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,37,Frostnova.html)
- 디아블로 3 [Frost Nova](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/) — 주변을 한꺼번에 얼리는 기준형이다. · [캡처](https://features.slashdot.org/story/08/10/10/1852229/blizzcon-begins-diablo-3-wizard-class-unveiled)

### 벼락 징검다리 · 번개 4서클 · 기존 주문 변형

볼 라이트닝이 날아갈 때 텔레포트를 쓰면 구체 자리로 옮겨가 남은 전하를 터뜨린다.

두 주문을 이미 가진 경우에만 추가하는 조합이다. 벽 너머와 이동 불가 위치는 제외하고 기본 방향 이동을 보장한다.

- POE 2 [Ball Lightning](https://poe2db.tw/us/Ball_Lightning) — 천천히 날아가며 주변을 반복 타격한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/BallLightning_1.webm)
- POE 2 [Lightning Warp](https://poe2db.tw/us/Lightning_Warp) — 전기 구체를 이동 대상으로 쓴다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/LightningWarp.webm)
- 디아블로 4 [Ball Lightning](https://www.purediablo.com/diablo4/Ball_Lightning) — 이동하는 구체의 반복 방전을 비교한다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,44,Kugelblitz.html)

<a id="group-17"></a>

## 17. 몸 주변을 지키는 궤도

주문을 미리 준비해 돌진이나 포위에 대응한다.

### 등불 행렬 · 화염 3서클 · 신규 후보

두 개의 불씨가 서로 반대편을 돈다. 적과 닿은 불씨만 깨지며 부채꼴로 불꽃이 퍼진다.

하이드라처럼 별도 조준이 필요 없다. 계속 재생성하지 않고 불씨를 다 쓰면 끝난다.

- POE 2 [Ember Fusillade](https://poe2db.tw/us/Ember_Fusillade) — 불씨를 먼저 준비한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/EmberFusilade.webm)
- 디아블로 3 [Arcane Orb · Arcane Orbit](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/arcane-orb) — 여러 구체가 주위를 돌며 충돌한다.
- 디아블로 4 [Flame Shield](https://www.purediablo.com/diablo4/Flame_Shield) — 몸 주변을 불로 감싼다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,34,Flammenschild.html)
- POE 1 [Anger](https://poedb.tw/us/Anger) — 발밑에 표시되는 화염 오라와 구분한다. · [캡처](https://www.poewiki.net/wiki/File:Anger_skill_screenshot.jpg)

### 서리 위성 · 냉기 5서클 · 기존 주문 변형

프로즌 오브가 발사 직전 내 주위를 짧게 한 바퀴 돌고 그동안 남은 파편을 정면으로 쏟는다.

방어와 사출을 모두 얻는 만큼 기존 총 파편 수는 유지한다. 근거리에서 전부 겹쳐 맞지 않아야 한다.

- POE 2 [Eye of Winter](https://poe2db.tw/us/Eye_of_Winter) — 나선형 파편을 뿌리며 날아간다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/EyeOfWinter.webm)
- 디아블로 3 [Arcane Orb · Frozen Orb](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/arcane-orb) — 이동 중 여러 방향으로 얼음살을 흩뿌린다. · [캡처](https://sullla.com/D3/snowbelle2.html)
- 디아블로 4 [Frozen Orb](https://www.purediablo.com/diablo4/Frozen_Orb) — 추가 목표를 찾는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,30,Gefrorene-Kugel.html)

### 전하 고리 · 번개 2서클 · 기존 주문 변형

센트리 구슬이 주위를 돌다가 돌진 중인 적과 접촉하면 방전한다. 남은 구슬은 시간이 끝날 때 발사된다.

원래 센트리의 즉시 견제와 맞바꾼다. 첫 접촉에 여러 구슬이 한꺼번에 빠지지 않게 한다.

- POE 2 [Orb of Storms](https://poe2db.tw/us/Orb_of_Storms) — 영역 안의 적과 구체가 전격으로 이어진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/OrbofStorms.webm)
- 디아블로 3 [Storm Armor · Thunder Storm](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/storm-armor) — 주기적인 자동 낙뢰를 강화한다.
- 디아블로 4 [Lightning Spear](https://www.purediablo.com/diablo4/Lightning_Spear) — 별도 공격체가 움직이며 표적을 찾는다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,40,Blitzspeer.html)

<a id="group-18"></a>

## 18. 포위에서 빠져나오기

밀어내기와 끌어당기기로 다음 이동 공간을 만든다.

### 불뱀의 턱 · 화염 5서클 · 실험안

화염 뱀이 원을 그리며 일반 적만 가운데로 한 번 끌어당긴다. 마지막에 꼬리가 있던 한쪽이 열린다.

메테오와 함께 쓰면 지나친 몰이가 될 수 있다. 보스와 돌진 중인 정예는 끌지 않는다.

- 디아블로 4 [Inferno](https://www.purediablo.com/diablo4/Inferno) — 거대한 뱀이 구역을 휘감는다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,46,Inferno.html)
- 디아블로 3 [Black Hole · Blazar](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/black-hole) — 끌어당긴 뒤 화염 폭발이 난다. · [캡처](https://sullla.com/D3/snowbelle2.html)
- POE 2 [Solar Orb](https://poe2db.tw/us/Solar_Orb) — 고정된 열원이 주위에 피해를 준다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/SolarOrb.webm)

### 혜성 후퇴 · 냉기 4서클 · 우선 검토

정면 가까이에 얼음 운석을 떨어뜨리는 반동으로 한 걸음 물러난다. 멀리 조준하면 제자리에서 시전한다.

블리자드와 달리 단발이며 무적은 없다. 뒤가 벽이면 그 앞에서 멈추고 낙하 지점은 바뀌지 않는다.

- POE 2 [Comet](https://poe2db.tw/us/Comet) — 가까이 시전할 때 뒤로 뛰어오른다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Comet.webm)
- POE 2 [Wave of Frost](https://poe2db.tw/us/Wave_of_Frost) — 후퇴하며 전방으로 냉기를 보낸다.
- 디아블로 4 [Meteor](https://www.purediablo.com/diablo4/Meteor) — 운석을 얼음 혜성으로 바꾸는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,42,Meteor.html)

### 자기 소용돌이 · 번개 4서클 · 신규 후보

전하를 띤 작은 소용돌이가 적의 일반 투사체를 흡수하고 끝날 때 흡수한 수만큼 약한 전격을 돌려준다.

라이트닝 실드가 한 번의 대응이라면 이 주문은 탄막 일부를 치운다. 보스 고유 탄과 저격은 통과시킨다.

- 디아블로 3 [Black Hole · Event Horizon](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/black-hole) — 주변의 투사체까지 흡수한다. · [캡처](https://sullla.com/D3/snowbelle2.html)
- 디아블로 3 [Wave of Force · Impactful Wave](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/wave-of-force) — 투사체를 발사자에게 돌린다.
- POE 2 [Mana Tempest](https://poe2db.tw/us/Mana_Tempest) — 한정된 영역을 전투 거점으로 만든다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/ManaTempest.webm)

<a id="group-19"></a>

## 19. 지속 피해를 한 번에 거두기

상태 이상을 남길지 지금 끝낼지 결정한다.

### 잔불 회수 · 화염 3서클 · 우선 검토

정면에 남은 화상을 거둬 가장 오래 타던 적에게 작은 폭발을 모은다. 화상이 없으면 짧은 불티만 남긴다.

파이어 월·인페르노·메테오와 조합한다. 소모한 화상만큼 남은 피해를 차감해 두 번 계산하지 않는다.

- POE 2 [Snap](https://poe2db.tw/us/Snap) — 점화 등 상태의 에너지를 소모해 폭발시킨다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Snap.webm)
- POE 1 [Flame Surge](https://poedb.tw/us/Flame_Surge) — 타는 적에게 후속 공격을 한다. · [캡처](https://www.poewiki.net/wiki/File:Flame_Surge_skill_screenshot.jpg)
- 디아블로 4 [Incinerate](https://www.purediablo.com/diablo4/Incinerate) — 지속해서 불을 뿜는 선행 주문을 비교한다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,28,Flammentod.html)
- POE 1 [Incinerate](https://poedb.tw/us/Incinerate) — 부채꼴 화염을 오래 모은 후 마지막 불길로 방출한다. · [캡처](https://www.poewiki.net/wiki/File:Incinerate_skill_screenshot.jpg)

### 해빙의 칼 · 냉기 3서클 · 신규 후보

얼어붙은 적을 즉시 깨서 뒤쪽 적을 벤다. 빙결이 풀리기 직전이라면 다음 적의 둔화 시간이 길어진다.

빙결 중 피해 보너스를 포기하는 선택이다. 보스는 빙결 누적 완성 직후의 짧은 시간만 기회를 준다.

- POE 2 [Snap](https://poe2db.tw/us/Snap) — 빙결 에너지를 터뜨린다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Snap.webm)
- POE 1 [Herald of Ice](https://poedb.tw/us/Herald_of_Ice) — 산산이 깨질 때 주변이 폭발한다. · [캡처](https://www.poewiki.net/wiki/File:Herald_of_Ice_skill_screenshot.jpg)
- 디아블로 3 [Black Hole · Absolute Zero](https://eu.diablo3.blizzard.com/en-gb/class/wizard/active/black-hole) — 다수 적중을 후속 냉기 강화와 연결한다. · [캡처](https://sullla.com/D3/snowbelle2.html)

### 방전 명령 · 번개 3서클 · 신규 후보

최근 번개 직격을 받은 적의 머리 위에 점이 찍힌다. 명령을 쓰면 화면 안에 표시된 세 적까지 동시에 친다.

확률 기절과 별개로 직격에만 표식을 준다. 체인 라이트닝처럼 가까운 적끼리 이어질 필요는 없다.

- POE 1 [Lightning Conduit](https://poedb.tw/us/Lightning_Conduit) — 감전된 적을 한 번에 친 뒤 감전을 거둔다.
- POE 2 [Lightning Conduit](https://poe2db.tw/us/Lightning_Conduit) — 전방의 감전된 적에게 더 강하다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/LightningConduit.webm)
- POE 2 [Snap](https://poe2db.tw/us/Snap) — 전기 상태를 폭발로 바꾼다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Snap.webm)

<a id="group-20"></a>

## 20. 오래 준비하는 대마법

큰 동작을 읽고 직접 빈틈을 만들어 쓰는 후반 주문이다.

### 붉은 분화구 · 화염 5서클 · 신규 후보

땅을 솟구치게 해 작은 화산을 만든다. 직접 공격을 맞히면 분화구에서 용암탄이 한꺼번에 튄다.

메테오의 잔류 용암과 구분해 분화구를 때릴 타이밍이 중요하다. 동시 투사체와 연속 발동에 상한을 둔다.

- POE 2 [Volcano](https://poe2db.tw/us/Volcano) — 솟은 화산에서 용암이 분출한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Volcano.webm)
- POE 2 [Firestorm](https://poe2db.tw/us/Firestorm) — 여러 불덩이를 한 구역에 흩뿌린다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Firestorm.webm)
- POE 1 [Firestorm](https://poedb.tw/us/Firestorm) — 큰 낙하와 뒤이은 작은 낙하가 이어진다. · [캡처](https://www.poewiki.net/wiki/File:Firestorm_skill_screenshot.jpg)

### 서리 군단 · 냉기 5서클 · 실험안

등 뒤에 얼음 석상 셋이 솟는다. 차례로 지팡이를 내리쳐 한 방향으로 얼음 파동을 겹쳐 보낸다.

프로즌 오브의 전방위 공격과 구분한다. 보스 전조가 가려지지 않게 석상은 반투명으로 두고 타격 방향을 먼저 고정한다.

- POE 1 [Frozen Legion](https://poedb.tw/us/Frozen_Legion) — 소환된 조각상이 함께 공격한다.
- POE 2 [Glacial Cascade](https://poe2db.tw/us/Glacial_Cascade) — 균열을 따라 타격 시점이 이어진다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/GlacialCascade.webm)
- 디아블로 4 [Ice Blades](https://www.purediablo.com/diablo4/Ice_Blades) — 여러 칼날을 한자리에 모으는 변형이 있다. · [캡처](https://diablo.4fansites.de/diablo-4-fertigkeiten,39,Eisklingen.html)

### 폭풍의 심판 · 번개 5서클 · 신규 후보

먹구름이 한 지점에 비를 내린다. 비 속의 적을 직접 맞힐 때마다 구름이 한 번씩 번쩍이고 끝에 큰 낙뢰가 떨어진다.

썬더 스톰의 이동형 자동 낙뢰와 구분한다. 마법 하나마다 한 번만 번쩍이며 먹구름은 바닥 전조를 가리지 않는다.

- POE 2 [Thunderstorm](https://poe2db.tw/us/Thunderstorm) — 비와 번개를 같은 장소에 집중한다. · [시전 영상](https://cdn.poe2db.tw/image/Art/Videos/SkillTutorials/Thunderstorm.webm)
- POE 1 [Storm Burst](https://poedb.tw/us/Storm_Burst) — 지속 중 모은 에너지를 마지막에 터뜨린다.
- 디아블로 4 [Unstable Currents](https://www.purediablo.com/diablo4/Unstable_Currents) — 번개 주문 시전에 추가 기술이 따라붙는다.
