"""문지기 기사의 동작. 쓰는 법은 score.py 에 있다. 때(초)와 자리는 규칙(칼 판정, 돌아서기, 나아가는 길)도 그대로 읽는다."""
from score import GUARD, Act


def at(t, **k):
    return t, k


# ── 자주 쓰는 몸 ─────────────────────────────────────────────
# 오른쪽 뒤로 끌어 둔 칼(낮게 · 어깨 높이로), 앞을 지나는 순간, 왼쪽으로 다 휘두른 몸과 그 반대
TAIL = dict(hp=9, hy=-32, cp=17, cy=-42, cr=5, kp=-6, ky=54, ha=-60, he=-44, hl=4.0, ba=-152, be=-24, bl=-32)
COIL_R = dict(hp=4, hy=-34, cp=6, cy=-46, cr=-3, kp=0, ky=54, ha=-68, he=-12, hl=3.7, ba=-160, be=16, bl=0)
FRONT_L = dict(hp=9, hy=4, cp=18, cy=4, cr=3, kp=-6, ky=-2, ha=-2, he=-29, hl=5.3, ba=-6, be=-15, bl=0)
OPEN_L = dict(hp=8, hy=34, cp=15, cy=44, cr=6, kp=-4, ky=-46, ha=64, he=-20, hl=4.2, ba=140, be=0, bl=0)
RISE = dict(hp=-3, hy=28, cp=-9, cy=36, cr=-12, kp=8, ky=-38, ha=44, he=30, hl=4.6, ba=108, be=56, bl=-35)
COIL_L = dict(hp=4, hy=32, cp=5, cy=44, cr=3, kp=0, ky=-52, ha=68, he=-10, hl=3.7, ba=158, be=17, bl=0)
FRONT_R = dict(hp=9, hy=-2, cp=18, cy=0, cr=-3, kp=-6, ky=2, ha=6, he=-29, hl=5.3, ba=8, be=-15, bl=0)
OPEN_R = dict(hp=8, hy=-34, cp=15, cy=-44, cr=-6, kp=-4, ky=46, ha=-64, he=-20, hl=4.1, ba=-138, be=0, bl=0)
ABOVE = dict(hp=-7, hy=-8, cp=-17, cy=-6, cr=0, kp=20, ky=8, ha=0, he=55, hl=4.7, ba=0, be=130, bl=90)
CHOP = dict(hp=14, hy=0, cp=33, cy=0, cr=0, kp=-6, ky=0, ha=0, he=-44, hl=5.0, ba=0, be=-17, bl=90)
STUCK = dict(hp=15, hy=0, cp=37, cy=0, cr=0, kp=-10, ky=0, ha=0, he=-49, hl=4.9, ba=0, be=-23, bl=90)
FREE = dict(lo=1, la=118, le=-34)


# ── 1페이즈 ──────────────────────────────────────────────────
def cuts():
    a = Act('Cuts', '올려 베고, 그 힘으로 한 바퀴 돌아 벤다')
    # 칼을 뒤로 끌며 가라앉는다
    a.k(.30, TAIL, pz=-1.9, py=.5).k(.47, TAIL, hy=-36, cy=-46, ba=-158, be=-28, pz=-2.25, py=.3)
    a.foot('l', .30, .58, 2.0, -5.0, 4, lift=.7).heel('r', .40, .62, 34, -24)
    # 땅에서 왼쪽 위로
    a.k(.62, FRONT_L, bl=-35, cp=12, cr=8, he=-34, be=-12, pz=-1.35, py=-2.7)
    a.k(.72, RISE, ba=86, be=44, pz=-.70, py=-3.7).k(.84, RISE, pz=-.55, py=-4.1)
    # 돌면서 칼이 몸 뒤로 처진다
    a.k(.80, sp=0).k(1.30, sp=360)
    a.k(1.02, hp=6, hy=-24, cp=12, cy=-40, cr=0, kp=0, ky=30, ha=-60, he=-22, hl=4.0, ba=-112, be=4, bl=0, pz=-1.0, py=-4.7)
    a.foot('r', .68, 1.16, -2.2, -8.8, -8, lift=1.3, toe=34, mid=(-1.4, -4.2)).heel('l', .80, 1.05, 40, 30).drag('l', 1.10, 1.34, 3.4, -4.6, 40, land=26)
    a.k(1.17, FRONT_L, ba=-14, pz=-1.7, py=-5.4).k(1.27, FRONT_L, hy=24, cy=30, ky=-26, ha=40, he=-25, hl=4.9, ba=90, be=-8, pz=-2.05, py=-5.9)
    a.k(1.42, OPEN_L, pz=-2.2, py=-6.2).k(1.85, OPEN_L, hy=30, cy=38, cp=19, ba=132, be=-10, pz=-2.0, py=-6.2)
    a.back(1.80, 2.45, -6.2, spin=360, first='l')
    a.chain = 1.72
    return a.blow(.55, .76, .85, 14).blow(1.00, 1.36, 1., 20).aim((0, .44, 3.2), (.80, 1.02, 2.6)).pace(.45, 1.2)


def thrust():
    a = Act('Thrust', '뒤로 물러서 칼을 허리에 겨누고, 그대로 달려들어 꿰찌른 뒤 비틀어 빼며 벤다')
    a.k(.08, pz=-1.7, py=.3)
    a.foot('r', .06, .34, -2.6, 6.6, -52, lift=.9, toe=10).foot('l', .10, .36, 1.7, 2.6, 6, lift=1.1, toe=-10)
    a.k(.20, pz=-.7, py=2.7)
    aim = dict(hp=9, hy=-40, cp=20, cy=-46, cr=6, kp=-6, ky=72, ha=-66, he=-36, hl=2.8, ba=-2, be=0, bl=14)
    a.k(.36, aim, hp=8, hy=-34, cp=16, cy=-40, cr=4, ky=62, ha=-58, he=-34, hl=3.0, ba=-6, be=3, bl=20, pz=-2.2, py=4.5)
    a.k(.58, aim, pz=-2.55, py=5.0)
    # 칼끝을 상대에게 겨눈 채 낮게 달려든다. 손과 칼은 허리에 붙어 있고 골반만 걸음을 따라 돈다
    a.heel('r', .50, .60, 40, -30).foot('r', .60, .76, -1.5, -3.6, -12, lift=1.3, toe=54)
    a.heel('l', .58, .70, 44).foot('l', .72, .89, 1.4, -11.2, 4, lift=1.4, toe=56)
    a.k(.67, aim, hp=15, hy=-30, cp=27, kp=-14, pz=-2.1, py=2.2).k(.78, aim, hp=16, hy=-46, cp=28, cy=-48, kp=-15, pz=-2.35, py=-4.4)
    a.k(.89, aim, hp=15, hy=-34, cp=27, cy=-46, kp=-13, ha=-64, pz=-1.95, py=-11.2)
    # 왼손을 놓고 마지막 걸음을 길게 뛰어들며 뻗는다
    a.k(.88, lo=0).k(1.00, FREE)
    a.foot('r', .86, 1.08, -.8, -24.6, -6, lift=.9, toe=46, land=-6).heel('l', .89, .97, 48).foot('l', .98, 1.14, 2.6, -16.6, 48, lift=.3, toe=50, land=40)
    a.k(.96, hy=-10, cy=-8, cp=25, cr=1, ky=20, ha=-32, he=-26, hl=4.2, pz=-1.9, py=-15.4)
    a.k(1.08, hp=12, hy=30, cp=24, cy=34, cr=-4, kp=-10, ky=-56, ha=-8, he=-14, hl=6.2, ba=-1, be=-5, bl=0, pz=-2.45, py=-20.6)
    a.drag('l', 1.14, 1.36, 2.6, -18.8, land=44).drag('r', 1.10, 1.36, -.8, -26.6)
    a.k(1.34, hp=13, hy=33, cp=27, cy=36, ky=-60, ha=-6, he=-16, hl=6.2, be=-7, pz=-2.65, py=-22.6)
    a.k(1.50, hp=11, hy=32, cp=22, cy=38, ky=-60, ha=6, he=-18, hl=5.0, ba=16, be=-4, pz=-2.3, py=-22.6)
    # 비틀어 빼면서 왼쪽 뒤로 감았다가 되베기
    a.k(1.48, FREE).k(1.66, lo=0)
    a.k(1.76, COIL_L, pz=-1.7, py=-21.8).k(1.84, COIL_L, hy=36, cy=48, ba=164, pz=-1.75, py=-21.6)
    a.foot('l', 1.68, 1.94, 2.6, -24.6, 10, lift=.8).drag('r', 1.86, 2.06, -1.7, -20.2, -30)
    a.k(1.95, FRONT_R, pz=-1.9, py=-22.3).k(2.03, FRONT_R, hy=-22, cy=-28, ky=24, ha=-38, hl=4.9, ba=-86, be=-10, pz=-2.0, py=-22.7)
    a.k(2.18, OPEN_R, pz=-2.0, py=-22.8).k(2.51, OPEN_R, hy=-30, cy=-38, cp=18, ba=-128, be=-12, pz=-1.8, py=-22.8)
    a.back(2.46, 3.06, -22.8)
    a.chain, a.glide = 2.40, (.60, 1.12, 21., 16.8, .3, 1.35)
    # 달려 나간 뒤에는 거의 돌아서지 못한다. 옆으로 비켜서면 지나친다
    return a.blow(.92, 1.22, 1.25, 26, True).blow(1.88, 2.10, .85, 14).aim((0, .52, 3.6), (.60, .76, 1.2), (1.46, 1.76, 1.6)).pace(.5, 1.2)


def late():
    a = Act('Late', '늦게 내려찍고, 박힌 칼을 긁어 올린다')
    a.k(.16, hy=-20, cy=-24, cp=10, ha=-30, he=-30, hl=4.0, ba=-40, be=20, bl=70, pz=-1.5, py=.2)
    a.foot('r', .10, .40, -2.2, 3.4, -46, lift=.6)
    a.k(.44, ABOVE, be=112, cp=-10, pz=-.75, py=1.3).k(.92, ABOVE, cp=-20, hp=-9, be=136, he=58, pz=-.95, py=1.9)
    a.foot('l', .70, 1.09, 1.6, -7.2, 4, lift=1.5, toe=-16, mid=(1.8, -2.4)).heel('r', .90, 1.0, 40).foot('r', 1.0, 1.20, -2.3, -1.2, -34, lift=.25, toe=44, land=42)
    a.k(1.00, hp=0, cp=-6, he=44, hl=5., be=108, pz=-.7, py=-.6)
    # 공중제비로 내려찍을 때(flip)처럼 칼끝은 땅에 박혀 멈추고 무릎, 어깨, 투구가 차례로 그 위에 실린다
    a.k(1.10, CHOP, pz=-2.2, py=-4.0).k(1.17, STUCK, pz=-2.8, py=-4.6).k(1.23, pz=-3.25, hp=18).stick(1.10, 1.46)
    a.k(1.15, kp=-16).k(1.28, cp=47, cy=2, cr=-3).k(1.35, kp=22)
    # 박힌 칼에 매달려 몸을 틀어 넣는다
    a.k(1.46, STUCK, hy=-8, cy=-12, cp=39, ky=14, ha=-10, ba=-8, be=-24, pz=-2.85, py=-4.5)
    a.k(1.66, TAIL, ha=-52, he=-50, hl=4.4, ba=-112, be=-31, pz=-2.4, py=-4.4).k(1.72, TAIL, ha=-54, he=-50, hl=4.4, ba=-122, be=-31, pz=-2.45, py=-4.6)
    a.foot('r', 1.52, 1.82, -1.7, -8.0, -14, lift=.7).heel('l', 1.66, 1.86, 30)
    a.k(1.84, FRONT_L, bl=-45, cp=10, cr=10, he=-36, be=-16, pz=-1.5, py=-6.2).k(1.94, RISE, ba=78, be=54, pz=-.45, py=-7.4)
    a.k(2.08, RISE, he=38, ba=104, be=70, pz=-.35, py=-7.8).k(2.30, RISE, hp=1, cp=-4, he=33, ba=110, be=60, pz=-.65, py=-7.8)
    # 온 힘을 쏟은 칼이 제 무게로 떨어지며 몸을 끌어내린다. 칼끝이 땅에 끌리고, 어깨가 그 위로 접혔다가 한 박자 뒤에야 일어선다
    a.k(2.50, hp=9, hy=18, cp=20, cy=24, cr=9, kp=2, ky=-20, ha=34, he=-28, hl=4.7, ba=78, be=-16, bl=30, pz=-1.9, py=-7.7)
    a.k(2.60, hp=14, hy=12, cp=33, cy=16, cr=7, ha=26, he=-44, ba=70, be=-28, pz=-2.55).k(2.68, cp=37, kp=20, pz=-2.6)
    a.back(2.76, 3.22, -7.8)
    a.chain = 2.30
    return a.blow(1.01, 1.18, 1.35, 20, True).blow(1.77, 2.00, .9, 24).slam(1.10, crater=30).aim((0, .90, 2.6), (1.24, 1.66, 2.0))


def flip(a, s, y, far, coil=.44, burst=36, crater=42, last=True):
    """s 에 떨어지는 공중제비. y 에서 웅크려 far 만큼 앞에 선다. last 가 아니면 곧바로 다음 공중제비로 넘어가고, 맞으면 wrench 로 칼을 뽑는다."""
    a.k(s - coil, TAIL, pz=-2.3, py=y + .5).k(s - coil + .08, TAIL, cp=24, pz=-2.6, py=y + .2)
    a.k(s - .30, hp=2, hy=-8, cp=0, cy=-10, cr=0, kp=6, ky=8, ha=-14, he=20, hl=4.4, ba=-30, be=76, bl=70, pz=-.4, py=y - far * .16)
    a.k(s - .18, hp=16, hy=0, cp=14, cy=0, kp=8, ky=0, ha=0, he=48, hl=4.6, ba=0, be=118, bl=90, pz=3.0, py=y - far * .52)
    a.k(s - .07, hp=8, cp=2, he=50, hl=4.8, be=122, pz=1.6, py=y - far * .83)
    # 칼끝은 땅에 박혀 멈추고 몸무게가 그 위로 차례로 실린다. 발이 닿고, 무릎이 꺾이고, 어깨가 내려앉고, 투구가 맨 나중에 떨어진다
    a.k(s, CHOP, pz=-1.9, py=y - far + .4).k(s + .07, STUCK, cp=36, pz=-2.9, py=y - far).k(s + .13, pz=-3.4, hp=18)
    a.k(s + .05, kp=-16).k(s + .18, cp=49, cy=3, cr=-3).k(s + .25, kp=24)
    if last:
        # 눌린 채로 한 호흡 머문 뒤 어깨부터 들린다
        a.k(s + .24, pz=-3.35, py=y - far).k(s + .30, cp=47).k(s + .40, hp=15, hy=4, cp=38, cy=6, cr=-5, pz=-2.9).k(s + .44, kp=-4)
    else:
        a.k(s + .24, pz=-2.9, hp=15).k(s + .30, cp=34, cy=0, cr=0)
        a.stick(s, s + .36)
    turn = a.keys['fl'][max(a.keys['fl'])]
    a.k(s - .36, fl=turn).k(s - .24, fl=turn + 62).k(s - .10, fl=turn + 266).k(s, fl=turn + 352).k(s + .05, fl=turn + 360)
    lx, ly = 1.7, y - far - 3.5
    rx, ry = -2.1, y - far + 2.9
    for side, x, dy, end, t, turnto, land in (('r', rx, 1.2, ry, 0, -30, 44), ('l', lx, -.8, ly, .03, 6, 0)):
        px, py, _, pw, pt = a.plant[side]
        a._sole(side, s - .37 + t, px, py, pw, pt)
        a._sole(side, s - .29 + t, px * .8, py - 1.0, pw, 46, .5)
        a._sole(side, s - .17 + t * .5, x * .7, y - far * .55 + dy, turnto, 30, 5.6)
        a._sole(side, s - .06, x * .9, y - far * .9 + dy * 1.4, turnto, 0, 2.6)
        a._sole(side, s + .01, x, end, turnto, land)
        a.plant[side] = [x, end, 0, turnto, land]
    a.slam(s, burst=burst, crater=crater)
    return y - far


def wrench(a, s, y, t1, flip):
    """s 에 내려찍어 박힌 칼을 뽑고 t1 까지 겨눈 자세로 돌아온다. 뒤로 몸을 실어 버티다가 칼이 한 번에 빠지고, 그 힘에 상체가 젖혀진다."""
    pull = s + .66
    a.k(s + .56, STUCK, hp=11, hy=-9, cp=33, cy=-12, cr=6, kp=2, ky=12, pz=-3.05, py=y + .3)
    a.k(pull, hp=5, hy=-12, cp=22, cy=-16, cr=8, kp=-8, pz=-2.35, py=y + .6).stick(s, pull)
    a.back(pull - .04, t1, y, flip=flip)
    # 돌아오는 앞머리를 뽑히는 힘으로 바꾼다
    for n, v in dict(hp=-1, cp=0, cy=-24, cr=2, kp=6, pz=-1.5, py=y + .75).items():
        a.keys[n].pop(round(pull - .04, 4), None)
        a.keys[n][round(pull + .13, 4)] = v
    for n, v in dict(ha=-26, he=-24, hl=4.4, ba=-42, be=26, bl=86).items():
        a.keys[n].pop(round(pull - .04, 4), None)
        a.k(pull, **{n: STUCK[n]}).k(pull + .15, **{n: v})


def leap():
    a = Act('Leap', '달려들며 공중제비를 돌아 내려찍는다')
    a.k(.20, TAIL, pz=-1.7, py=.4)
    a.foot('r', .06, .26, -1.8, -1.0, -24, lift=.5)
    y = flip(a, .94, 0, 16.6)
    wrench(a, .94, y, 2.10, flip=360)
    # 내려찍은 뒤는 늘 때릴 차례다. Triple, Flips처럼 다른 동작으로 잇지 않는다
    a.glide = .60, .94, 14.0, 15.6, .1, 1.35
    return a.blow(.84, 1.02, 1.3, 26, True).aim((0, .58, 3.6), (.58, .68, 1.2))


def stomp():
    a = Act('Stomp', '발을 구르고 낮게 한 바퀴 쓸어 벤다')
    a.foot('r', .08, .46, -2.2, -2.6, -14, lift=3.6, toe=-14, mid=(-1.9, -.9))
    a.k(.26, hp=-6, hy=-4, cp=-8, cy=-14, kp=10, ky=16, ha=-48, he=-30, hl=4.0, ba=-110, be=0, bl=40, px=.7, pz=-.5, py=.5)
    a.k(.47, hp=8, hy=-14, cp=20, cy=-22, kp=-4, ky=34, ha=-56, he=-30, hl=3.9, ba=-124, be=4, bl=10, px=-.2, pz=-1.9, py=-.6)
    a.k(.74, COIL_R, he=-24, be=2, hy=-38, cy=-50, cp=14, px=0, pz=-2.2, py=-.4)
    a.k(.78, sp=0).k(1.24, sp=360)
    a.k(.94, hy=-26, cy=-34, cp=20, ky=30, ha=-50, he=-36, hl=4.9, ba=-96, be=-16, bl=0, pz=-2.3, py=-.9)
    a.foot('l', .76, 1.10, 1.6, -4.0, 14, lift=.9, toe=30, mid=(1.7, .2)).heel('r', .74, .96, 36)
    a.k(1.12, FRONT_L, he=-38, be=-20, pz=-2.5, py=-1.8).k(1.24, OPEN_L, he=-28, ba=96, be=-14, pz=-2.4, py=-2.2)
    a.k(1.38, OPEN_L, pz=-2.2, py=-2.3).k(1.74, OPEN_L, cp=19, hy=30, cy=36, ba=132, be=-10, pz=-1.9, py=-2.3)
    a.back(1.70, 2.30, -2.3, spin=360)
    a.chain = 1.62
    return a.blow(.86, 1.26, 1., 20).slam(.46, -2.2, -3.6, burst=46, crater=34, round_=True).aim((0, .40, 3.), (.50, .74, 2.6)).pace(.4, 1.2)


def triple():
    a = Act('Triple', '세 번 몰아 베고 뛰어올라 내려찍는다')
    a.k(.24, COIL_R, be=34, he=6, bl=30, pz=-1.6, py=.4).k(.40, COIL_R, hy=-38, cy=-50, be=38, he=8, bl=30, pz=-1.8, py=.2)
    a.foot('l', .30, .54, 1.9, -4.6, 2, lift=.7).heel('r', .36, .56, 32)
    a.k(.55, FRONT_L, bl=30, cr=-6, pz=-1.9, py=-2.6).k(.63, FRONT_L, hy=26, cy=32, ky=-28, ha=42, he=-34, hl=4.8, ba=88, be=-26, bl=30, pz=-2.1, py=-3.2)
    # 되돌려 올려 벤다
    a.k(.76, COIL_L, he=-30, ba=150, be=-18, bl=30, cp=12, pz=-2.1, py=-3.4)
    a.foot('r', .68, .94, -1.8, -7.6, -10, lift=.7).heel('l', .74, .94, 30)
    a.k(.92, FRONT_R, bl=30, cp=12, cr=-8, pz=-1.5, py=-5.6).k(1.00, hp=0, hy=-26, cp=-2, cy=-34, cr=8, ky=36, ha=-44, he=16, hl=4.6, ba=-92, be=36, bl=30, pz=-1.0, py=-6.4)
    a.k(1.13, COIL_R, be=26, pz=-1.3, py=-6.6)
    # 세 번째는 가장 크게
    a.foot('l', 1.06, 1.32, 2.0, -11.2, 4, lift=.8).heel('r', 1.10, 1.32, 36)
    a.k(1.30, FRONT_L, pz=-2.1, py=-9.0).k(1.38, FRONT_L, hy=26, cy=32, ky=-28, ha=42, he=-26, hl=4.9, ba=92, be=-10, pz=-2.3, py=-9.8)
    a.k(1.54, OPEN_L, pz=-2.3, py=-10.1).k(1.76, OPEN_L, hy=20, cy=26, ky=-20, ha=40, he=-34, ba=60, be=-30, bl=30, pz=-2.2, py=-10.1)
    y = flip(a, 2.40, -10.1, 9.4, coil=.50, burst=36, crater=36)
    wrench(a, 2.40, y, 3.60, flip=360)
    a.glide = (2.06, 2.40, 8.6, 15.6, .1, 1.3)
    a.blow(.48, .68, .7, 10).blow(.85, 1.05, .7, 10).blow(1.23, 1.45, .8, 14).blow(2.30, 2.48, 1.3, 26, True)
    return a.aim((0, .38, 3.2), (.66, .80, 2.4), (1.04, 1.16, 2.4), (1.56, 2.1, 3.0)).pace(.38, 1.3)


def rush():
    a = Act('Rush', '칼을 끌며 낮게 달려와 베고, 미끄러지며 되벤다')
    run = dict(hp=16, cp=26, kp=-22, cr=0, ha=-56, he=-44, hl=4.5, ba=-158, be=-32, bl=-10)
    a.k(.14, run, hy=-14, cy=-24, ky=34, pz=-2.0, py=.2).k(.14, FREE, la=30, le=-30)
    a.foot('r', .06, .24, -1.2, -4.6, -12, lift=1.3, toe=50).foot('l', .16, .36, 1.1, -10.2, 2, lift=1.5, toe=56)
    a.foot('r', .30, .50, -1.1, -16.0, -10, lift=1.5, toe=56).foot('l', .44, .68, 1.9, -23.4, 6, lift=1.3, toe=50)
    a.k(.26, run, hy=8, cy=-30, ky=22, la=70, le=-34, pz=-1.5, py=-4.4).k(.40, run, hy=-10, cy=-22, ky=30, la=10, le=-24, pz=-1.7, py=-10.0)
    a.k(.52, COIL_R, cp=16, be=-8, he=-26, pz=-1.7, py=-14.6).k(.50, la=10, le=-24).k(.62, lo=0)
    a.k(.60, COIL_R, cp=14, hy=-38, be=-4, he=-24, pz=-1.6, py=-17.6)
    a.k(.71, FRONT_L, pz=-2.0, py=-20.8).k(.79, FRONT_L, hy=26, cy=32, ky=-28, ha=42, he=-26, hl=4.9, ba=94, be=-9, pz=-2.4, py=-22.2)
    # 디딘 발로 미끄러진다
    a.foot('r', .62, .84, -2.4, -19.4, -46, lift=.5, land=26).drag('l', .74, 1.10, 1.9, -26.6).drag('r', .86, 1.10, -2.4, -22.4, land=30)
    a.k(.94, OPEN_L, cp=8, pz=-2.6, py=-24.4).k(1.14, OPEN_L, hy=38, cy=50, ky=-60, ba=156, be=8, pz=-2.6, py=-25.0)
    a.foot('r', 1.10, 1.34, -2.6, -26.6, -14, lift=.8).heel('l', 1.14, 1.34, 30)
    a.k(1.32, FRONT_R, pz=-2.0, py=-25.2).k(1.40, FRONT_R, hy=-24, cy=-30, ky=26, ha=-40, hl=4.9, ba=-90, be=-8, pz=-2.1, py=-25.5)
    a.k(1.56, OPEN_R, pz=-2.1, py=-25.6).k(1.86, OPEN_R, hy=-30, cy=-38, cp=18, ba=-128, be=-12, pz=-1.8, py=-25.6)
    a.back(1.82, 2.40, -25.6, first='l')
    a.chain, a.glide = 1.78, (.12, .74, 21., 16.6, .25, 1.5)
    return a.blow(.63, .85, 1.1, 22).blow(1.25, 1.47, .8, 14).aim((0, .42, 3.4), (.92, 1.14, 1.8)).pace(.56, 1.5)


def slip():
    a = Act('Slip', '낮게 옆으로 빠졌다가 파고들며 벤다')
    a.k(.06, pz=-1.7, wx=0, px=0)
    a.k(.10, hp=9, hy=-20, cp=18, cy=-30, cr=-10, hr=-6, kp=-6, ky=44, ha=-54, he=-38, hl=4.0, ba=-128, be=-14, bl=0, pz=-1.9)
    a.k(.22, cr=-16, hr=-9, pz=-1.6, wx=5.6, px=5.6, py=.4)
    a.k(.36, COIL_R, cr=8, hr=3, he=-20, be=2, pz=-2.4, wx=9.4, px=9.4, py=.2).k(.46, COIL_R, cr=4, hr=0, hy=-38, cy=-50, he=-18, be=4, pz=-2.4, wx=9.8, px=9.8, py=-.2)
    a.foot('l', .06, .30, 12.0, -1.6, 10, lift=.9, toe=20).foot('r', .12, .36, 7.3, 1.8, -44, lift=.8, toe=30)
    a.foot('l', .40, .62, 11.8, -6.4, 4, lift=.6).heel('r', .46, .62, 36, -26).foot('r', .63, .86, 7.4, -3.0, -34, lift=.4, toe=40, land=30)
    a.k(.62, FRONT_L, pz=-2.1, py=-3.8).k(.70, FRONT_L, hy=26, cy=32, ky=-28, ha=42, he=-26, hl=4.9, ba=90, be=-10, pz=-2.2, py=-4.9)
    a.k(.84, OPEN_L, pz=-2.1, py=-5.3).k(1.06, OPEN_L, hy=30, cy=38, cp=18, ba=132, be=-8, pz=-1.9, py=-5.3)
    for n in ('wx', 'px'):
        a.hold(1.0, n)
    g = dict(a.plant)
    a.back(1.02, 1.56, -5.3)
    for side, x in (('r', GUARD['rx']), ('l', GUARD['lx'])):      # 옆으로 옮겨 간 자리에서 선다
        name = side + 'x'
        last = sorted(a.keys[name])[-2:]
        a.keys[name][last[1]] = x + 9.8
        a.keys[name][last[0]] = (x + 9.8 + g[side][0]) / 2
    a.keys['px'].pop(max(a.keys['px']))
    a.chain = 1.0
    return a.blow(.55, .76, .9, 14).aim((0, .50, 6.0)).pace(.46, 1.12)


# ── 2페이즈 ──────────────────────────────────────────────────
NECK = ((.55, -1.9, 3.5), (16, 0, -6))


def neck(*marks):
    return [(t, *(m or [NECK])[0]) if len(m) < 2 else (t, *m) for t, *m in marks]


def sweep():
    a = Act('Sweep', '베고, 목의 손으로 바닥을 훑는다')
    a.k(.24, COIL_R, he=-20, be=6, pz=-1.8, py=.4).k(.42, COIL_R, hy=-38, cy=-50, pz=-2.0, py=.2)
    a.foot('l', .32, .58, 2.0, -5.0, 4, lift=.7).heel('r', .40, .58, 34).foot('r', .62, .84, -2.5, -1.6, -34, lift=.4, toe=38, land=20)
    a.k(.58, FRONT_L, pz=-1.9, py=-2.8).k(.66, FRONT_L, hy=26, cy=32, ky=-28, ha=42, he=-26, hl=4.9, ba=90, be=-10, pz=-2.1, py=-3.6)
    a.k(.82, OPEN_L, cp=4, cr=0, pz=-1.7, py=-3.9).k(1.10, hp=0, hy=42, cp=-12, cy=54, cr=8, ha=64, he=-24, hl=4.0, ba=138, be=-2, pz=-1.3, py=-3.6)
    # 상체를 던져 팔을 휘두른다
    a.k(1.24, hp=12, hy=8, cp=36, cy=4, cr=-6, ha=58, he=-34, hl=4.2, ba=128, be=-8, pz=-2.3, py=-4.6)
    a.k(1.40, hp=14, hy=-12, cp=40, cy=-24, cr=-10, ha=48, he=-40, ba=112, be=-14, pz=-2.6, py=-5.0)
    a.foot('r', 1.12, 1.36, -2.6, -6.4, -20, lift=.6)
    a.k(1.62, hp=12, cp=34, he=-37, be=-10, pz=-2.35, py=-5.0)
    a.k(1.90, hp=12, hy=-8, cp=30, cy=-16, cr=-4, ha=40, he=-44, ba=100, be=-20, pz=-2.2, py=-5.0)
    a.back(1.86, 2.50, -5.0, first='l')
    a.chain = 1.90
    a.neck = neck((0,), (.60,), (1.02, (2.2, 1.6, 2.8), (-26, 34, 24)), (1.28, (-1.8, -3.4, 1.0), (52, -24, -24)), (1.8, (-1.0, -2.6, 1.8), (40, -10, -14)), (2.4,))
    return a.blow(.51, .72, .85, 12).aim((0, .40, 3.2), (.80, 1.10, 2.4)).pace(.45, 1.2)      # GateKnightBody.LashAt 도 함께 옮긴다


def flips():
    a = Act('Flips', '공중제비를 세 번 이어 덮친다')
    a.k(.20, TAIL, pz=-1.7, py=.4)
    a.foot('r', .06, .26, -1.8, -1.0, -24, lift=.5)
    y = flip(a, .92, 0, 12.4, burst=34, crater=34, last=False)
    a.k(1.32, STUCK, hy=-10, cy=-14, ky=14, pz=-2.6, py=y)
    y = flip(a, 1.86, y, 12.4, coil=.46, burst=34, crater=34, last=False)
    a.k(2.26, STUCK, hy=-10, cy=-14, ky=14, pz=-2.6, py=y).k(2.50, TAIL, cp=22, pz=-2.6, py=y + .5)
    y = flip(a, 3.00, y, 13.6, coil=.46, burst=42, crater=44)
    wrench(a, 3.00, y, 4.30, flip=1080)
    a.blow(.82, 1.0, 1.1, 20, True).blow(1.76, 1.94, 1.1, 20, True).blow(2.90, 3.08, 1.3, 26, True)
    return a.aim((0, .60, 3.6), (1.06, 1.54, 3.4), (2.06, 2.68, 3.0))


def burrow():
    a = Act('Burrow', '칼을 짚고 손을 땅에 박아 넣는다').rows([
        at(0, **GUARD), at(.60, cp=-12, hp=-4, pz=-.3, ha=0, he=20, hl=4.4, ba=0, be=-80, bl=90, hy=0, cy=0),
        at(.95, cp=26, hp=12, pz=-2.3, ha=0, he=-30, hl=4.7, ba=0, be=-66, ry=2.8, rt=36),
        # 손이 솟을 때마다 어깨를 들었다가 짓눌러 팔을 밀어 넣는다
        *(row for n in range(4) for row in (at(1.26 + .5 * n, cp=21, hp=10, cr=-4 * (-1) ** n, cy=3 * (-1) ** n, pz=-2.05), at(1.48 + .5 * n, cp=36, hp=14, cr=5 * (-1) ** n, cy=-4 * (-1) ** n, pz=-2.75))),
        at(3.2, cp=27, hp=12, cr=0, cy=0, pz=-2.35),
        at(3.55, cp=14, pz=-1.5, ha=2, he=-36, be=-20, ry=2.0, rt=0), at(4.2, **GUARD)])
    a.neck = neck((0,), (.6, (0, .6, 3.4), (-14, 0, 0)), (1.05, (.4, -3.2, .2), (80, 0, 0)), (3.2, (.4, -3.2, .4), (76, 0, 0)), (4.0,))
    # 땅은 칼끝이 아니라 손이 박히는 자리에서 갈라진다(KnightArm.Planted)
    return a.slam(.95, 6.4, -5.4, crater=20, round_=True).aim((0, .8, 1.8))


def flail():
    a = Act('Flail', '손바닥으로 내려친다')
    a.k(.30, hp=-6, hy=16, cp=-14, cy=22, ha=-44, he=-40, hl=4.2, ba=-104, be=-10, bl=50, pz=-1.2, py=.7)
    a.foot('r', .12, .44, -2.4, 3.2, -50, lift=.6)
    a.k(.92, hp=-9, hy=22, cp=-24, cy=30, cr=6, ha=-50, he=-38, ba=-116, be=-4, pz=-1.0, py=1.0)
    a.foot('l', .84, 1.14, 1.8, -5.0, 4, lift=1., toe=-10).heel('r', .96, 1.14, 38)
    a.k(1.12, hp=13, hy=5, cp=36, cy=-5, cr=0, ha=-52, he=-36, ba=-124, be=0, pz=-2.4, py=-2.6).k(1.21, cp=33, cy=-6, cr=-3, pz=-2.15, py=-2.8)
    # 닿은 뒤에는 멈추지 않는다. 튕겨 들린 어깨가 한 번 더 깊이 꺼져 손을 짓누르고, 그 뒤에 윗몸을 젖히며 손을 두 번에 나눠 끌어온다
    a.k(1.34, hy=7, hp=17, cp=52, cy=1, cr=7, pz=-3.5, py=-2.9).k(1.40, cp=53, pz=-3.55, py=-2.9).k(1.52, hp=12, cp=37, cy=-8, cr=-1, pz=-2.6, py=-2.8).k(1.62, cp=40, cy=-6, pz=-2.75, py=-2.8).k(1.84, cp=22, hy=-3, cy=-16, cr=-4, pz=-1.9, py=-2.8)
    a.back(1.84, 2.50, -2.8)
    # 손바닥이 지나는 길의 밑그림이다. 손을 치켜들었다가 앞으로 내려치고 끌어온다
    a.neck = neck((0,), (.40, (1.5, .5, 5.2), (10, 16, 10)), (.78, (1.7, 2.7, 6.4), (6, 30, 14)), (.94, (1.0, 3.3, 6.5), (-16, 14, 8)), (1.04, (.4, -4., 6.8), (20, 0, 0)),
                  (1.16, (0, -18., -9.4), (96, 0, 0)), (1.60, (0, -18., -9.7), (100, 4, 16)), (2.0, (.4, -9., -8.), (100, 0, -10)), (2.45,))
    return a.slam(1.16, 0, -20.5, burst=27, crater=27).aim((0, .98, 2.6))


def unhelm():
    a = Act('Unhelm', '투구가 떨어지고 목에서 팔이 나온다').rows([
        at(0, **GUARD), at(.50, hy=8, cy=14, cp=-6, kp=-10, pz=-.8, py=.6, ha=-20, he=-40, hl=4.2, ba=-50, be=-40, ry=2.6, rz=.0),
        at(1.05, hy=0, cy=0, hp=14, cp=30, kp=26, pz=-2.7, py=.4, ha=2, he=-34, hl=4.7, ba=0, be=-62, bl=90, rx=-2.2, ry=3.6, rz=.1, rt=48, lx=2.0, ly=-1.9),
        at(1.40, cp=36, kp=44, pz=-2.9, kr=10), at(1.55, cp=34, kp=50), at(1.85, cp=22, hp=8, pz=-2.8), at(2.35, cp=30, pz=-2.8), at(2.9, cp=24, hp=10, pz=-2.2),
        at(3.45, hp=-2, cp=-10, pz=-.4, ha=-24, he=-44, hl=4.3, ba=-50, be=-30, bl=80, ry=1.8, rt=0, rz=0), at(4.1, **GUARD)])
    a.neck = neck((0, (0, -.4, .3), (40, 0, 0)), (1.55, (0, -.6, .35), (58, 0, 6)), (1.72, (1.6, -2.6, -.4), (110, 20, 24)), (1.92, (2.9, -3.2, -3.6), (165, 24, 30)),
                  (2.08, (3.0, -3.0, -2.9), (150, 20, -16)), (2.28, (2.9, -3.1, -3.6), (168, 16, 14)), (2.65, (2.8, -3.4, -2.9), (150, 6, -4)), (3.15, (1.9, -3.8, 1.4), (70, 0, -4)),
                  (3.6, (.55, -1.9, 3.9), (8, 0, -10)), (4.1,))
    return a.aim((3.2, 4.1, 1.8))


# 석상인 척 서 있다가 깨어난다. 칼집을 앞에 꽂고 칼만 곧게 뽑아 올린다. 칼집(열쇠)은 싸움이 끝날 때까지 그 자리에 꽂혀 있다.
def wake():
    a = Act('Wake', '석상이 깨어난다').rows([
        at(0, **{**GUARD, **dict(px=-.45, py=0, pz=-.22, hp=2, hy=10, hr=0, cp=7, cy=8, cr=2, kp=12, ky=-20, kr=3, ha=55, he=-29, hl=4.76, ba=-94, be=-48, bl=90, rx=-2.12, ry=-.65, rz=0, rw=4, lx=2.33, ly=1.05, lz=0, lw=52, rt=0, lt=0)}),
        at(.75, kp=12, ky=-20), at(1.15, kp=2, ky=0, cp=5), at(1.55, cp=4),
        at(2.05, px=0, hy=0, cy=0, cr=0, hp=10, cp=18, kp=6, ky=0, kr=0, pz=-1.7, py=.6, ha=0, he=-20, hl=4.2, ba=0, be=-88, lx=2.3, ly=-.4, lw=22, rx=-2.4, ry=1.4, rw=-24), at(2.4, cp=20, pz=-1.8),
        at(2.95, hp=-2, cp=-8, kp=-6, pz=-.15, py=.2, he=60, hl=5.), at(3.15, hp=-3, cp=-10, pz=-.1),
        at(3.45, cp=0, ha=30, he=20, hl=4.8, ba=90, be=20, bl=20, hy=8, cy=14), at(3.75, **{**GUARD, 'ba': -30, 'be': -6, 'cp': 18, 'hy': -20, 'cy': -22, 'pz': -1.6}), at(4.3, **GUARD)])
    return a.slam(2.0, -.4, -4.1, crater=15).aim((3.5, 4.3, 1.8))


# 무릎이 꺾였다가 뒤로 휘청이고, 칼을 짚고 무릎 꿇은 채 굳는다. 손은 늘어져 함께 굳는다.
def die():
    a = Act('Die', '쓰러진다').rows([
        # 맞은 자리에서 곧바로 무릎이 꺾이고 칼이 처진다. 가까스로 버텨 섰다가 뒤로 휘청인다
        at(0, **GUARD), at(.05, **GUARD), at(.20, hp=12, cp=27, cr=7, kp=20, ky=6, pz=-2.35, py=-.3, ha=-30, he=-58, hl=4.4, ba=-66, be=-34), at(.28, cp=30, kp=26, pz=-2.4),
        at(.56, hy=6, cy=10, cp=-13, cr=0, hp=-6, kp=-4, ky=10, pz=-.75, py=1.1, ha=-14, he=-34, hl=4.2, ba=-40, be=-44, ry=3.3, rz=.0, rt=4),
        at(.95, hy=-2, cy=-4, hp=6, cp=16, pz=-1.5, py=.9, ha=0, he=-30, hl=4.6, ba=0, be=-70, bl=90, rx=-2.2, ry=3.6, rt=26),
        at(1.45, hy=0, cy=0, hp=13, cp=26, pz=-2.75, py=.5, ha=2, he=-34, hl=4.7, ba=0, be=-64, rx=-2.2, ry=3.7, rz=.1, rt=48, lx=2.0, ly=-1.9), at(1.62, cp=30, pz=-2.95),
        at(2.4, cp=34, hp=14, pz=-2.95), at(3.3, cp=40, hp=15, cr=4, pz=-3.05, he=-38)])
    a.neck = neck((0,), (.40, (1.0, .9, 3.4), (-24, 10, 18)), (1.05, (.5, -2.6, 2.2), (46, 0, -10)), (1.45, (.9, -3.9, -2.2), (96, 20, 14)), (1.75, (1.3, -4.6, -7.7), (150, 30, 20)),
                  (1.95, (1.4, -4.7, -7.0), (168, 24, 8)), (2.2, (1.5, -4.8, -7.8), (172, 30, 14)))
    return a


ALL = [wake(), cuts(), thrust(), late(), leap(), stomp(), triple(), rush(), slip(), unhelm(), sweep(), burrow(), flail(), flips(), die()]
