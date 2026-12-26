"""순례자의 뼈대와 동작. 단위 = 화면 1배 px, 초. 몸 좌표: x = 자기 오른쪽, y = 앞, z = 위.

지팡이는 밑동 자리·향·쥔 거리로 적고 손은 거기서 정한다. 그래서 손이 지팡이에서 떨어지지 않는다.
동작마다 장 수(FRAMES)와 장 간격(STEP)이 정해져 있고, 반복 동작의 마지막 장 다음은 첫 장이다.
"""
import math
import numpy as np

V = lambda *a: np.array(a, float)
rad = math.radians
unit = lambda v: v / max(1e-9, float(np.linalg.norm(v)))
clamp = lambda x, a=0.0, b=1.0: min(b, max(a, x))


def smooth(a, b, x):
    u = clamp((x - a) / (b - a))
    return u * u * (3 - 2 * u)


def rot(turn, lean=0.0, roll=0.0):
    """오른쪽으로 돌기, 앞으로 숙이기, 오른쪽으로 기울이기(도)."""
    a, b, c = -rad(turn), -rad(lean), rad(roll)
    Z = np.array([[math.cos(a), -math.sin(a), 0], [math.sin(a), math.cos(a), 0], [0, 0, 1]])
    X = np.array([[1, 0, 0], [0, math.cos(b), -math.sin(b)], [0, math.sin(b), math.cos(b)]])
    Y = np.array([[math.cos(c), 0, math.sin(c)], [0, 1, 0], [-math.sin(c), 0, math.cos(c)]])
    return Z @ X @ Y


UPPER, FORE, THIGH, SHIN = 13.6, 12.8, 18.5, 17.5
SHOULDER = 8.4
SPEED = 30.0

STEP = dict(idle=0.16, walk=0.06, hit=0.06, die=0.08, gaze=0.16, pray=0.16, notice=1 / 15, rise=1 / 15, cast=1 / 15, swing=1 / 15)
FRAMES = dict(idle=12, walk=24, hit=6, die=16, gaze=12, pray=12, notice=12, rise=14, cast=24, swing=32)
LOOP = ('idle', 'walk', 'gaze', 'pray')
BEFORE = dict(hit='idle', die='idle', notice='gaze', rise='pray', cast='idle', swing='idle')   # 바로 앞에 이어지는 동작

# ---------- 자세 값. butt·axis = 지팡이 밑동과 향(위쪽), gr·gl = 밑동에서 오른손·왼손까지, holdr·holdl = 쥠(0이면 rh·lh 자리),
# hip·chest = 골반·어깨 돌림, tip = 골반 숙임, lean = 등 숙임, roll = 옆으로 기울임, head·look = 얼굴 숙임·돌림,
# curl = 빈손 오므림, palm = 빈 왼손의 손바닥 돌림(0 아래·앞, 1 위)
SCALARS = ('gr', 'gl', 'holdr', 'holdl', 'hip', 'chest', 'tip', 'lean', 'roll', 'head', 'look', 'curl', 'palm')
VECTORS = ('pelvis', 'butt', 'axis', 'rh', 'lh', 'fr', 'fl')
STAND = dict(pelvis=(0, -3, 33.6), butt=(13, 15, 0.4), axis=(-0.03, -0.09, 1), gr=45, gl=33, holdr=1, holdl=0, rh=(14, 10, 40), lh=(-7, 13, 36),
             fr=(5.5, -3.5, 0, 0, 14), fl=(-5.5, 4, 0, 0, -12), hip=-4, chest=4, tip=8, lean=34, roll=0, head=12, look=0, curl=0.7, palm=0)
GAZE = dict(STAND, pelvis=(1, -2, 33), butt=(14, 13, 0.4), axis=(-0.05, -0.05, 1), gr=42, lh=(-9, 28, 42), fr=(5.5, -2.5, 0, 0, 12), fl=(-5, 2, 0, 0, -8),
            chest=12, tip=10, lean=37, head=34, look=-6, curl=0.15)
KNEEL = dict(STAND, pelvis=(0, -9, 16.5), butt=(17, -26, 1.0), axis=(0.02, 1, 0.0), gr=40, holdr=0, rh=(2.0, 15, 23), lh=(-2.0, 15, 23.6),
             fr=(5.5, -22, 1.5, 62, 6), fl=(-5.5, -21, 1.5, 62, -6), hip=0, chest=0, tip=22, lean=46, head=38, look=0, curl=0.35)


def key(t, base=STAND, **k):
    k = dict(base, **k)
    row = {n: V(*k[n]) for n in VECTORS}
    row['axis'] = unit(row['axis'])
    row['s'] = V(*[k[n] for n in SCALARS])
    row['t'] = t
    return row


def pchip(xs, ys, x):
    x = min(max(x, xs[0]), xs[-1])
    i = min(max(int(np.searchsorted(xs, x, 'right')) - 1, 0), len(xs) - 2)
    h = np.diff(xs)
    m = np.diff(ys, axis=0) / h[:, None]

    def slope(j):
        if j == 0 or j == len(xs) - 1:
            return np.zeros(ys.shape[1])
        a, b, w1, w2 = m[j - 1], m[j], 2 * h[j] + h[j - 1], h[j] + 2 * h[j - 1]
        with np.errstate(divide='ignore', invalid='ignore'):
            s = (w1 + w2) / (w1 / a + w2 / b)
        return np.where(a * b > 0, s, 0.0)
    u = (x - xs[i]) / h[i]
    a, b = slope(i), slope(i + 1)
    return (2*u**3 - 3*u**2 + 1) * ys[i] + (u**3 - 2*u**2 + u) * h[i] * a + (3*u**2 - 2*u**3) * ys[i + 1] + (u**3 - u**2) * h[i] * b


# ---------- 피격: 뒤로 휘청이고 지팡이로 버틴다
HIT = [
    key(0.0),
    key(0.06, pelvis=(-1.5, -7, 32.6), lean=16, tip=-2, roll=-7, head=-8, look=-14, chest=-14, lh=(-13, 8, 42), butt=(13.5, 14, 1.5), axis=(-0.10, -0.20, 1), fr=(6, -8, 1, 0, 14)),
    key(0.14, pelvis=(-2, -8.5, 31.6), lean=20, tip=0, roll=-8, head=6, look=-10, chest=-12, lh=(-14, 6, 38), butt=(13.5, 14, 0.4), axis=(-0.12, -0.24, 1), fr=(6.5, -12, 0, 0, 16)),
    key(0.36),
]
# ---------- 죽음: 지팡이를 놓치며 무릎이 꺾이고, 앞으로 엎드린 뒤 초를 쥔 왼손을 앞으로 뻗은 채 멎는다
FLAT = dict(STAND, holdr=0, butt=(17, -18, 1.0), axis=(0.20, 1, 0), gr=40, curl=0.8)
DIE = [
    key(0.0),
    key(0.16, pelvis=(1, -5, 31), lean=24, head=-4, roll=5, chest=12, lh=(-3, 10, 41), curl=0.6, axis=(0.05, -0.06, 1), gr=42),
    key(0.40, pelvis=(1, -5, 23), lean=44, tip=16, head=30, roll=6, chest=8, lh=(-3, 15, 30), axis=(0.10, 0.10, 1), gr=33, holdr=0.95, rh=(15, 15, 28), fr=(6, -13, 0.5, 34, 12), fl=(-5.5, -6, 0, 14, -12)),
    key(0.60, pelvis=(0.5, -5, 16.2), lean=44, tip=20, head=30, roll=3, chest=6, lh=(-4, 17, 22), butt=(15, 11, 0.6), axis=(0.25, 0.50, 0.8), gr=30, holdr=0.25, rh=(14, 17, 16), fr=(6, -20, 1.5, 60, 8), fl=(-5.5, -18, 1.5, 60, -8)),
    key(0.80, FLAT, pelvis=(0, -1, 14.0), lean=64, tip=40, head=20, chest=2, lh=(-6, 30, 7), rh=(12, 25, 3.5), butt=(16, -13, 1.0), axis=(0.22, 0.95, 0.18), fr=(6, -20, 1.5, 66, 8), fl=(-5.5, -18, 1.5, 66, -8)),
    key(1.00, FLAT, pelvis=(0, 7, 8.0), lean=83, tip=74, head=-4, roll=2, chest=-6, look=14, lh=(-6, 52, 3), rh=(14, 34, 2.4), fr=(6.5, -36, 1.8, 130, 10), fl=(-5.5, -34, 1.8, 130, -10)),
    key(1.12, FLAT, pelvis=(0, 8.6, 6.8), lean=88, tip=83, head=-14, roll=3, chest=-8, look=20, lh=(-5, 58, 2.6), rh=(15, 34, 2.2), fr=(7, -40, 3.2, 158, 12), fl=(-6, -39, 3.2, 158, -12)),
    key(1.20, FLAT, pelvis=(0, 9, 6.6), lean=89, tip=84, head=-12, roll=3, chest=-8, look=22, lh=(-5, 59, 2.4), rh=(15, 34, 2.2), fr=(7, -40.5, 3.2, 160, 12), fl=(-6, -39.5, 3.2, 160, -12)),
]
# ---------- 알아챔: 손을 거두고 고개를 든 뒤, 제자리에서 발을 옮기며 지팡이를 들어 고쳐 짚는다. 몸의 방향은 게임이 돌린다(그림에는 돌림이 없다)
NOTICE = [
    key(0.0, GAZE),
    key(0.13, GAZE, lh=(-9, 25, 42.5), head=20, look=4),
    key(0.32, GAZE, lh=(-8, 14, 40), head=-8, look=4, lean=33, pelvis=(0.5, -3, 33.6), chest=2, curl=0.5),
    key(0.46, lh=(-8, 12, 38), head=-8, lean=30, pelvis=(-1.4, -3, 34), butt=(14, 14, 6), axis=(-0.05, -0.02, 1), gr=40, fr=(6, -2, 3.0, 8, 14), fl=(-5, 2, 0, 0, -10)),
    key(0.60, head=-2, lean=31, pelvis=(0.6, -3, 33.8), butt=(13.4, 16, 4.0), axis=(-0.05, -0.12, 1), gr=43, fr=(5.5, -3.5, 0, 0, 14), fl=(-5.2, 3, 2.6, 6, -12)),
    key(0.72, head=8, lean=35.5, pelvis=(0.2, -2.6, 33.0), butt=(13, 15, 0.4), gr=45),
    key(0.80),
]
# ---------- 빌다가 알아챔: 고개를 들고 지팡이를 집어 짚으며 일어선다
RISE = [
    key(0.0, KNEEL),
    key(0.16, KNEEL, head=2, lean=34, rh=(9, 14, 18), lh=(-4, 14, 24)),
    key(0.32, KNEEL, head=-8, lean=30, tip=16, pelvis=(0, -8, 17), rh=(17, 13, 7), holdr=0.6, butt=(17, -24, 2.0), axis=(0, 1, 0.10), gr=38, lh=(-7, 14, 22)),
    key(0.50, pelvis=(0, -7, 20), head=-6, lean=32, tip=16, butt=(15, 10, 0.4), axis=(0, 0.30, 1), gr=32, lh=(-7, 11, 22), fr=(5.5, -20, 1.0, 50, 8), fl=(-5.5, 4, 0, 0, -8)),
    key(0.70, pelvis=(0.5, -3, 28), head=-2, lean=42, tip=20, butt=(13.5, 15, 0.4), axis=(-0.02, -0.02, 1), gr=40, lh=(-7, 12, 28), fr=(5.5, -10, 1.5, 20, 12), fl=(-5.5, 4, 0, 0, -10)),
    key(0.84, pelvis=(0, -3, 33), head=6, lean=36),
    key(0.9333),
]
# ---------- 시전: 짚은 지팡이에 기댄 채 빈 왼손을 가슴 앞에 오므리고 숨을 불어넣듯 모은 뒤, 휘청 젖혔다가 앞으로 떨친다.
# 14번째 장(0.8667초)에 손이 다 뻗는다. 뻗은 손은 왼쪽으로 흘러 뒤에서도 보인다. 그 뒤 힘없이 떨어진다
RELEASE = 13
CAST = [
    key(0.0),
    key(0.17, lh=(-5, 17, 41), curl=0.75, palm=0.55, head=20, look=-6, lean=36, chest=5),
    key(0.36, lh=(-3, 21, 48.5), curl=0.72, palm=1, head=31, look=-9, lean=38, chest=7, pelvis=(0.8, -3.4, 32.8), roll=-1.5),
    key(0.62, lh=(-3, 20.5, 49.5), curl=0.86, palm=1, head=36, look=-9, lean=41, chest=8, pelvis=(1.0, -3.6, 32.2), roll=-2),
    key(0.76, lh=(-11, 12, 50), curl=0.80, palm=0.85, head=0, look=-4, lean=20, tip=0, chest=-9, hip=-7, pelvis=(1.6, -6.6, 33.2), roll=3, fl=(-5.5, 6, 2.2, 4, -10)),
    key(0.8667, lh=(-4.5, 29.6, 36), curl=0.12, palm=0, head=2, look=-2, lean=43, tip=15, chest=15, hip=2, pelvis=(0.4, 0.2, 31.6), roll=2, fl=(-5.8, 10.5, 0, 0, -10), fr=(5.5, -5, 0, 10, 14)),
    key(0.96, lh=(-9, 29.8, 35.4), curl=0.18, palm=0, head=4, look=-3, lean=45, tip=17, chest=17, hip=3, pelvis=(0.2, 0.8, 31.0), roll=4, fl=(-5.8, 10.5, 0, 0, -10), fr=(5.5, -5.5, 0, 14, 14)),
    key(1.12, lh=(-17, 26, 34), curl=0.35, palm=0, head=14, look=-4, lean=43, tip=15, chest=13, hip=2, pelvis=(0.8, 0.2, 31.2), roll=4, fl=(-5.8, 10.5, 0, 0, -10), fr=(5.5, -5.5, 0, 12, 14)),
    key(1.30, lh=(-13, 16, 28), curl=0.62, palm=0, head=24, look=0, lean=40, tip=11, chest=7, hip=-1, pelvis=(0.6, -1.4, 32.0), roll=1, fl=(-5.6, 8, 1.3, 0, -11), fr=(5.5, -4.5, 0, 4, 14)),
    key(1.46, lh=(-8.5, 13, 32.5), head=17, lean=36, tip=9, chest=4.5, pelvis=(0.2, -2.6, 33.1), fl=(-5.5, 4.4, 0, 0, -12)),
    key(1.60),
]


def held(t, hand, axis, gr, **k):
    """지팡이를 쥔 손의 자리로 적는 자세. 밑동은 거기서 정한다."""
    a = unit(V(*axis))
    return key(t, butt=tuple(V(*hand) - a * gr), axis=tuple(a), gr=gr, **k)


# ---------- 달려들어 휘두르기: 지팡이를 오른쪽 뒤로 당기며 몸이 앞으로 기운다. 발이 몸을 못 따라가 고꾸라지듯 네 걸음을 달려들고,
# 마지막 걸음에 허리 높이로 앞을 한 번 쓸고 지나간다(0.87~1.13초에 오른쪽 뒤에서 왼쪽까지). 제 힘에 끌려 휘청인 뒤 지팡이를 짚어 겨우 버티고, 숨을 고르고 선다.
# 앞으로 나아가는 것은 게임이 한다. LUNGE 는 그때까지 나아간 거리이고 발은 그만큼 뒤로 흐른다
LUNGE = np.array([(0, 0), (0.28, 0), (0.46, 11), (0.62, 33), (0.78, 59), (0.95, 86), (1.07, 99), (1.20, 106), (1.40, 110), (1.8667, 110), (2.1333, 110)], float)
# 발마다 (떼는 때, 딛는 때, 딛는 자리, 옆, 발끝 돌림). 첫 줄은 처음 선 자리
FALLS = dict(fr=[(0, 0, -3.5, 5.5, 14), (0.26, 0.45, 21, 6.0, 20), (0.59, 0.77, 69, 7.0, 24), (0.96, 1.18, 91, 6.6, 24), (1.80, 1.98, 106.5, 5.5, 14)],
             fl=[(0, 0, 4, -5.5, -12), (0.43, 0.61, 44, -4.5, -8), (0.75, 0.95, 110, -6.0, -8), (1.56, 1.74, 114, -5.5, -12)])
SWING = [
    key(0.0),
    held(0.18, (15.5, 8, 45), (0.20, -0.20, 1), 37, pelvis=(0.6, -5.4, 33.4), lean=22, tip=1, head=0, look=-8, chest=16, hip=4, roll=3, lh=(-10, 10, 36)),
    held(0.36, (18, 3, 45), (0.58, -0.58, 0.58), 24, pelvis=(1.4, -0.6, 32.4), lean=42, tip=15, head=-8, look=-18, chest=26, hip=9, roll=6, lh=(-15, 10, 36)),
    held(0.54, (17, 4, 38), (0.62, -0.76, 0.20), 18, pelvis=(-1.6, 4.2, 30.6), lean=59, tip=30, head=-10, look=-18, chest=24, hip=5, roll=-5, lh=(-19, 8, 34)),
    held(0.70, (19, 7, 36), (0.66, -0.74, 0.16), 17, pelvis=(2.0, 6.4, 29.4), lean=64, tip=36, head=-8, look=-24, chest=33, hip=12, roll=7, lh=(-18, 10, 34)),
    held(0.8667, (18.5, 5, 38), (0.70, -0.70, 0.22), 17, pelvis=(0.4, 5.0, 29.8), lean=54, tip=28, head=-10, look=-30, chest=44, hip=17, roll=8, lh=(-15, 16, 36)),
    held(0.9333, (24, 20, 32), (0.985, 0.10, 0.04), 17, pelvis=(0.4, 4.4, 28.2), lean=59, tip=31, head=-2, look=-14, chest=24, hip=9, roll=4, lh=(-18, 12, 34)),
    held(1.0, (12, 35, 26), (0.40, 0.91, -0.08), 17, pelvis=(-0.6, 4.6, 26.4), lean=64, tip=35, head=2, look=0, chest=-2, hip=0, roll=0, lh=(-20, 10, 34)),
    held(1.0667, (-4.5, 34, 23.5), (-0.62, 0.78, -0.07), 17, pelvis=(-1.8, 4.6, 25.4), lean=67, tip=37, head=8, look=8, chest=-24, hip=-8, roll=-6, lh=(-20, 8, 35)),
    held(1.1333, (-10, 29, 22), (-0.965, 0.24, -0.04), 17.5, pelvis=(-3.2, 4.0, 24.8), lean=68, tip=38, head=16, look=12, chest=-36, hip=-12, roll=-10, lh=(-20, 8, 34)),
    held(1.24, (-11, 27, 20.5), (-0.99, 0.02, -0.08), 19, pelvis=(-4.0, 2.6, 23.6), lean=69, tip=37, head=30, look=10, chest=-37, hip=-13, roll=-12, lh=(-19, 12, 27)),
    held(1.40, (3, 30, 25), (-0.50, 0.42, 0.76), 26, pelvis=(-2.0, 0.6, 24.0), lean=62, tip=31, head=34, look=4, chest=-14, hip=-7, roll=-5, lh=(-15, 15, 25)),
    held(1.56, (12, 26, 32), (-0.10, -0.12, 1), 32, pelvis=(0.4, -0.8, 25.8), lean=55, tip=24, head=36, look=0, chest=6, hip=-2, roll=2, lh=(-10, 17, 26)),
    held(1.74, (12, 23.5, 36), (-0.08, -0.14, 1), 36, pelvis=(0.6, -2.0, 29.0), lean=49, tip=17, head=31, look=0, chest=8, hip=-2, roll=2, lh=(-8, 16, 30)),
    held(1.96, (11.8, 14, 43), (-0.05, -0.11, 1), 43, pelvis=(0.2, -2.8, 32.6), lean=39, tip=10, head=18, chest=5, hip=-4, roll=0.5, lh=(-7, 13.5, 34.5)),
    key(2.1333),
]
TABLES = {}
for _n, _k in dict(hit=HIT, die=DIE, notice=NOTICE, rise=RISE, cast=CAST, swing=SWING).items():
    TABLES[_n] = (np.array([k['t'] for k in _k]), {c: np.array([k[c] for k in _k]) for c in VECTORS + ('s',)})

STANCE = 0.64


def step_foot(u, side, limp):
    """걸음 한 바퀴 u(0~1)에서 발 자리(앞뒤, 높이, 발끝 들림). 디딘 동안은 땅과 같은 빠르기로 물러난다."""
    T = STEP['walk'] * FRAMES['walk']
    hold = STANCE + limp
    reach = SPEED * T * hold / 2
    u %= 1.0
    if u < hold:
        k = u / hold
        heel = 26 * smooth(0.72, 1.0, k)
        return reach * (1 - 2 * k), 0.0, heel - 9 * (1 - smooth(0.0, 0.14, k))
    k = (u - hold) / (1 - hold)
    e = k * k * (3 - 2 * k)
    return reach * (2 * e - 1), (3.4 - 14 * limp) * math.sin(math.pi * k) ** 1.2, 26 * (1 - smooth(0, 0.55, k)) - 9 * smooth(0.6, 1, k)


def walk(t):
    T = STEP['walk'] * FRAMES['walk']
    u = (t / T) % 1.0
    w = 2 * math.pi * u
    ly, lz, lp = step_foot(u, -1, 0.0)
    ry, rz, rp = step_foot(u + 0.5, 1, 0.05)
    # 지팡이는 왼발과 함께 나가 땅에 박힌 동안 뒤로 흐른다
    c = (u + 0.06) % 1.0
    plant = 0.60
    reach = SPEED * T * plant / 2
    if c < plant:
        by, bz = 15 + reach * (1 - 2 * c / plant), 0.4
    else:
        k = (c - plant) / (1 - plant)
        e = k * k * (3 - 2 * k)
        by, bz = 15 + reach * (2 * e - 1), 0.4 + 5.0 * math.sin(math.pi * k)
    hand = V(13.5, 10 + 3.2 * math.cos(w - 0.5), 41.5 + 0.9 * math.sin(2 * w))
    butt = V(13.5 + 1.2 * math.sin(w), by, bz)
    s = dict(STAND, pelvis=(1.9 * math.sin(w - 0.35), -2.5 + 0.8 * math.cos(2 * w), 33.0 - 1.25 * math.cos(2 * w - 0.5) - 0.5 * math.cos(w)), butt=butt, axis=hand - butt,
             gr=float(np.linalg.norm(hand - butt)), lh=(-8 + 0.8 * math.sin(w), 12 - 3.0 * math.cos(w), 34.5 + 0.8 * math.cos(2 * w)),
             fl=(-5.0 - 0.5 * math.sin(w), ly, lz, lp, -10), fr=(5.0, ry, rz, rp, 16), hip=-7 * math.cos(w), chest=7 * math.cos(w - 0.3), tip=10,
             lean=37 + 2.0 * math.cos(2 * w - 0.9), roll=3.6 * math.sin(w - 0.6), head=13 + 3.0 * math.cos(2 * w - 1.8), look=-3 * math.sin(w))
    return key(0, s)


def lunge(t):
    """달려든 거리(땅 기준 px)."""
    return float(pchip(LUNGE[:, 0], LUNGE[:, 1:], t)[0])


def fall(side, t):
    """달려드는 동안의 발 하나. 딛고 있으면 땅에 붙어 몸 뒤로 흐르고, 떼면 다음 자리로 간다."""
    rows, x = FALLS[side], lunge(t)
    i = max(k for k, r in enumerate(rows) if t >= r[0])
    up, down, y, across, yaw = rows[i]
    if t < down:
        k = (t - up) / (down - up)
        e = k * k * (3 - 2 * k)
        _, _, y0, x0, yaw0 = rows[i - 1]
        heel = 34 * (1 - smooth(0, 0.6, k)) - 7 * smooth(0.55, 1, k)
        return V(x0 + (across - x0) * e, y0 + (y - y0) * e - x, (1.6 + 0.075 * (y - y0)) * math.sin(math.pi * k) ** 1.1, heel, yaw0 + (yaw - yaw0) * e)
    leave = rows[i + 1][0] if i + 1 < len(rows) else 9
    heel = 34 * smooth(leave - 0.12, leave, t) if leave < 9 else 0.0
    return V(across, y - x, 0, max(heel, 30 * smooth(9, 22, x - y)) - 7 * (1 - smooth(down, down + 0.05, t)) * (i > 0), yaw)


def pose(name, t):
    if name == 'walk':
        return walk(t)
    if name in TABLES:
        ts, tr = TABLES[name]
        p = {c: pchip(ts, a, t) for c, a in tr.items()}
        p['axis'] = unit(p['axis'])
        if name == 'swing':
            p['fr'], p['fl'] = fall('fr', t), fall('fl', t)
        if name == 'cast':     # 모으는 손의 떨림
            k = smooth(0.25, 0.42, t) * (1 - smooth(0.64, 0.74, t))
            p['lh'] = p['lh'] + V(0.45 * math.sin(t * 43), 0, 0.4 * math.sin(t * 57)) * k
        return p
    w = 2 * math.pi * t / (STEP[name] * FRAMES[name])
    b = math.sin(w)
    if name == 'idle':
        return key(0, STAND, pelvis=(0.5 * math.sin(w), -3, 33.6 - 0.3 * b), lean=34 - 1.5 * b, head=12 + 2.0 * math.sin(w - 0.7), roll=0.9 * math.sin(w), lh=(-7, 13, 36 + 0.7 * b), chest=4 + 1.0 * math.sin(w - 0.4))
    if name == 'gaze':   # 왼손으로 비석의 이끼를 쓸어낸다
        return key(0, GAZE, lean=37 - 1.3 * b, head=34 + 2.2 * math.sin(w - 0.6), lh=(-9 + 4.5 * math.sin(w), 28 + 0.5 * math.cos(2 * w), 42 + 3.0 * math.cos(w)), chest=12 + 2.4 * math.sin(w - 0.3), look=-6 + 3 * math.sin(w - 0.5))
    if name == 'pray':   # 무릎 꿇고 모은 손에 이마를 대었다 뗀다
        k = 0.5 - 0.5 * math.cos(w)
        return key(0, KNEEL, lean=46 + 8 * k, tip=22 + 3 * k, head=36 + 7 * k, rh=(2.0, 15 + 1.2 * k, 23 - 3.4 * k), lh=(-2.0, 15 + 1.2 * k, 23.6 - 3.4 * k), pelvis=(0, -9 - 0.6 * k, 16.5 - 0.5 * k))
    raise KeyError(name)


def bone2(a, b, l1, l2, pole):
    v = b - a
    L = float(np.linalg.norm(v))
    n = v / max(L, 1e-6)
    if L > l1 + l2 - 0.15:
        L = l1 + l2 - 0.15
        b = a + n * L
    L = max(L, abs(l1 - l2) + 0.5)
    c = (l1 * l1 - l2 * l2 + L * L) / (2 * L)
    h = math.sqrt(max(0.0, l1 * l1 - c * c))
    q = unit(pole - n * float(pole @ n))
    return a + n * c + q * h, b


def solve(p, load=0.0):
    """자세 값 → 관절 자리. load = 등에 진 짐 때문에 더 굽는 각."""
    s = dict(zip(SCALARS, p['s']))
    stand = smooth(24, 32, p['pelvis'][2])
    lean, roll = s['lean'] + load * stand, s['roll']
    P = p['pelvis']
    H = rot(s['hip'], s['tip'], roll * 0.35)
    M = rot((s['hip'] + s['chest']) / 2, s['tip'] * 0.45 + lean * 0.42, roll * 0.7)
    C = rot(s['chest'], lean, roll)
    N = rot((s['chest'] + s['look']) * 0.6, lean * 0.62 + s['head'] * 0.4 + 14, roll * 0.6)
    F = rot(s['look'] + s['chest'] * 0.3, s['head'], roll * 0.4)
    waist = P + H @ V(0, 0.2, 5)
    mid = waist + M @ V(0, 0, 9.5)
    top = mid + C @ V(0, 0, 12.5)
    skull = top + N @ V(0, 0.6, 7.2) + F @ V(0, 1.6, 1.8)
    q = dict(P=P, H=H, M=M, C=C, N=N, F=F, waist=waist, mid=mid, top=top, skull=skull, curl=s['curl'], palm=s['palm'])
    ax = unit(p['axis'])
    butt = p['butt']
    for tag, side, hold, free, grip in (('R', 1, s['holdr'], p['rh'], s['gr']), ('L', -1, s['holdl'], p['lh'], s['gl'])):
        g = clamp(hold)
        g = g * g * (3 - 2 * g)
        hand = free * (1 - g) + (butt + ax * grip) * g
        sh = top + C @ V(SHOULDER * side, 0.4, -2.6)
        up = clamp((hand[2] - sh[2]) / 18, -0.2, 1.0)
        sh = sh + C @ V(-1.6 * side * max(0, up), 0.8 * max(0, up), 3.2 * up)
        el, hand = bone2(sh, hand, UPPER, FORE, C @ V(0.75 * side, -0.55, -0.6))
        q['S' + tag], q['E' + tag], q['W' + tag] = sh, el, hand
        q['g' + tag] = g
    for tag, side, foot in (('R', 1, p['fr']), ('L', -1, p['fl'])):
        yaw = foot[4]
        T = rot(yaw, foot[3])
        flat = rot(yaw)
        piv = V(0, 7.0, 0) if foot[3] > 0 else V(0, -2.5, 0)
        put = lambda a, T=T, flat=flat, piv=piv, foot=foot: foot[:3] + flat @ piv + T @ (np.asarray(a, float) - piv)
        J = P + H @ V(4.4 * side, 0, -0.5)
        A = put((0, 0, 3.4))
        K, A2 = bone2(J, A, THIGH, SHIN, rot(s['hip'] * 0.5 + yaw * 0.7) @ V(0, 1, 0.05) + (V(0, 0, -1.2) if P[2] < 24 else V(0, 0, 0)))
        off = A2 - A
        q['J' + tag], q['K' + tag], q['A' + tag] = J, K, A2
        q['foot' + tag] = (T, put(V(0, 0, 0)) + off)
    q['butt'], q['axis'], q['grip'] = butt, ax, s['gr']
    return q


def hand_axes(q, t):
    """빈손의 축: 손가락이 뻗는 쪽, 손마디가 늘어선 쪽, 손바닥 쪽."""
    fd = unit(q['W' + t] - q['E' + t])
    up = 1 - q['curl']
    fr = unit(fd + V(0, 0.1, 0.95 * up))
    ac = unit(np.cross(fr, V(0, 0, 1.0) * (1 - up) + V(0, 1, 0) * up + V(0.02, 0.03, 0))) * 1.0
    ac = ac * (1 if float(ac @ q['C'][:, 0]) > 0 else -1)
    down = -np.cross(ac, fr)
    down = down * (1 if down[2] < 0 or abs(down[2]) < 0.2 else -1)
    if t == 'L' and q['palm'] > 0:     # 손목을 돌려 손바닥을 위로
        a = -math.pi * q['palm']
        n = np.cross(fr, ac)
        ac, down = ac * math.cos(a) + n * math.sin(a), down * math.cos(a) + np.cross(fr, down) * math.sin(a)
    return fr, ac, down


def capsules(q):
    """천이 파고들지 못하는 몸. (A, B, 굵기 A, 굵기 B)"""
    rows = [
        (q['JR'], q['KR'], 5.0, 3.8), (q['KR'], q['AR'], 3.6, 2.8), (q['JL'], q['KL'], 5.0, 3.8), (q['KL'], q['AL'], 3.6, 2.8),
        (q['P'], q['mid'], 7.0, 7.0), (q['mid'], q['top'] - q['C'] @ V(0, 0, 3), 7.0, 6.2), (q['SR'], q['SL'], 3.9, 3.9), (q['top'], q['skull'], 3.4, 5.4),
        (q['SR'], q['ER'], 3.5, 2.7), (q['ER'], q['WR'], 2.6, 1.9), (q['SL'], q['EL'], 3.5, 2.7), (q['EL'], q['WL'], 2.6, 1.9),
    ]
    return (np.array([r[0] for r in rows]), np.array([r[1] for r in rows]), np.array([r[2] for r in rows]), np.array([r[3] for r in rows]))
