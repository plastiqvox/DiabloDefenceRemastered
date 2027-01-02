# 참고할 외부 스킬

2027-01-02에 원문을 확인했다. 모두 **미설치** 상태다. 해당 문제가 생기면 링크한 본문에서 필요한 점검 방법만 참고한다. 링크는 읽은 커밋에 고정했다. 새 판을 쓰려면 다시 읽고 커밋을 바꾼다. 출처는 [open-game-skills](https://github.com/jammyfu/open-game-skills)(`cdd133e`, MIT)와 [awesome-gamedev-agent-skills](https://github.com/gamedev-skills/awesome-gamedev-agent-skills)(`1963ef1`, Apache-2.0)이고, `audio-design`만 뒤의 것이다.

| 원문 | 언제 볼지 | Reborn에서 확인할 것 |
|---|---|---|
| [world-streaming](https://github.com/jammyfu/open-game-skills/blob/cdd133e8fd71b45fb519c49cd3532b1bed3ec83c/skills/disciplines/world-streaming/SKILL.md) | 구역 경계나 쇠우리에서 멈출 때. 이어진 던전에서 가장 먼저 본다 | 경계를 왕복하며 표시·충돌·길 찾기 준비 순서와 취소된 로딩 뒤 남은 자원을 확인한다. 멈칫은 `PERF_CROSS`로 잰다. |
| [death-carry](https://github.com/jammyfu/open-game-skills/blob/cdd133e8fd71b45fb519c49cd3532b1bed3ec83c/skills/disciplines/death-carry/SKILL.md) | 죽을 때 파편을 떨어뜨리고 되찾게 할 때 | 죽음 한 번이 정확히 한 번만 정산되는지 본다. 되찾기 전에 또 죽거나 정산 도중 게임을 꺼도 파편이 두 번 생기거나 이유 없이 사라지지 않아야 한다. |
| [rest-site](https://github.com/jammyfu/open-game-skills/blob/cdd133e8fd71b45fb519c49cd3532b1bed3ec83c/skills/disciplines/rest-site/SKILL.md) | 쉼터의 회복, 저장, 적 다시 놓기를 만들 때 | 세 가지가 한 묶음으로 끝나는지 본다. 쉬는 도중 꺼도 절반만 적용되지 않고, 쓰러뜨린 강한 적과 보스는 되살아나지 않아야 한다. |
| [encounter-design](https://github.com/jammyfu/open-game-skills/blob/cdd133e8fd71b45fb519c49cd3532b1bed3ec83c/skills/disciplines/encounter-design/SKILL.md) | 문이 잠기는 방의 입장·실패·재도전 규칙을 정할 때 | 잠기는 조건, 이긴 조건, 죽고 돌아왔을 때의 상태를 적는다. 따라 들어온 적과 세 무리가 겹쳐 나오거나 보상이 다시 나오지 않는지 본다. |
| [attack-tell](https://github.com/jammyfu/open-game-skills/blob/cdd133e8fd71b45fb519c49cd3532b1bed3ec83c/skills/disciplines/attack-tell/SKILL.md) | 공격을 봐도 피할 때를 모르겠을 때 | 문지기 기사의 첫 자세, 방향 고정, 판정 시작을 나눠 소리를 꺼도 찌르기와 내려찍기가 구분되는지 본다. |
| [level-design](https://github.com/jammyfu/open-game-skills/blob/cdd133e8fd71b45fb519c49cd3532b1bed3ec83c/skills/disciplines/level-design/SKILL.md) | 숲길·성문·수직 던전을 연결할 때 | 고정 시점에서 먼저 본 장소와 나중에 여는 지름길이 연결되는지, 가려야 할 방 안이 노출되는지 본다. |
| [group-tactics](https://github.com/jammyfu/open-game-skills/blob/cdd133e8fd71b45fb519c49cd3532b1bed3ec83c/skills/disciplines/group-tactics/SKILL.md) | 강한 적과 무리가 동시에 덮칠 때 | 공격 순서와 빈틈을 본다. 지금 납골당은 일반 생성 속도를 유지한 채 보고, 전환안의 길목과 잠기는 방은 따로 다룬다. |
| [save-systems](https://github.com/jammyfu/open-game-skills/blob/cdd133e8fd71b45fb519c49cd3532b1bed3ec83c/skills/disciplines/save-systems/SKILL.md) | 저장 형식을 판 단위에서 세계 상태로 바꿀 때 | 시험용 슬롯에서 구버전 불러오기와 저장 도중 중단을 시험한다. 저장 형식만 다루므로 파편이 겹치는 문제는 `death-carry`로 본다. |
| [audio-design](https://github.com/gamedev-skills/awesome-gamedev-agent-skills/blob/1963ef1e45628f2e7ade9acf23ef5f2cb09c0c74/skills/disciplines/audio-design/SKILL.md) | 주문이 적의 준비 소리를 덮을 때. 급하지 않다 | 큰 주문과 예고가 겹치는 순간에 음량과 우선순위를 비교한다. Godot·Unity 믹서 설명은 쓰지 않는다. |
| [hitbox-hurtbox](https://github.com/jammyfu/open-game-skills/blob/cdd133e8fd71b45fb519c49cd3532b1bed3ec83c/skills/disciplines/hitbox-hurtbox/SKILL.md) | 보류. 판정을 층별로 나누기로 하면 본다 | 지금은 판정이 평면 한 겹이라 계단 높이 문제가 없다. 같은 공격의 중복 피격과 회피 경계는 `reborn-combat`으로 확인한다. |

처음 골랐던 둘은 뺐다. `rpg`는 경험치 곡선이 중심인데 경험치를 없애기로 했고, 쓸 만한 처치 수 기준은 `reborn-combat`에 있다. `game-ui-ux`는 패드로 메뉴를 점검하려던 것인데 게임에 패드 입력이 없다. 패드를 넣기로 하면 다시 본다. [3d-arpg-skills.md](3d-arpg-skills.md#외부-개발-스킬은-언제-쓸까)는 전환 방향을 정하기 전의 조사 기록이므로, 고를 때는 이 표를 따른다.

게임 전용 절차는 저장소의 [skills/](../../skills/)에 있는 `reborn-combat`, `reborn-art-direction`, `reborn-performance`, `sprite-production`에 둔다. 전투 수치와 동작은 해당 시점의 게임 데이터와 코드를 기준으로 삼는다. 외부 예제의 일반 타격 정지, 섬광, 위협도에 따른 적 수 차감은 자동 적용하지 않는다.
