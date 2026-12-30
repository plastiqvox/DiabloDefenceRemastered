"""문지기 기사의 목에서 나오는 긴 팔을 빚는다(2026-12-29). 거리장으로 뼈·힘줄·살가죽을 이어 붙여 면을 뽑고, 여러 뼈에 나눠 매단다.

    python arm.py <knight_arm.mesh>

팔은 +x 로 곧게 뻗어 있고 손끝이 +x, 엄지가 +y, 손등이 +z 다. 단위는 기사 모형과 같다. 뼈의 차례는 Core/Art/KnightArm.cs 와 같아야 한다.
"""
import gzip, struct, sys
import numpy as np
from numba import njit, prange
from skimage.measure import marching_cubes

SEG, SEGS = 3.2, 6                       # 팔 마디의 길이와 수
WRIST = SEG * SEGS
GIRTH, SIZE = 1.22, 1.14                 # 손목의 굵기와 손의 크기(아래 치수에 곱한다)
BROAD, THICK = 1.17, 1.16                # 손가락은 두고 손바닥만 넓히고 두껍게 한다
rng = np.random.default_rng(11)

# 손가락: 손목에서 잰 뿌리, 벌어진 각(도), 마디 길이, 굵기
FINGERS = [
    # 엄지는 첫 마디가 손바닥 안에서 시작한다
    dict(root=(.34, .40, -.14), yaw=44, pitch=-20, len=(1.02, .86, .66), r=.212),
    dict(root=(1.68, .56, .04), yaw=11, pitch=0, len=(1.16, .78, .58), r=.186),
    dict(root=(1.78, .16, .09), yaw=1, pitch=0, len=(1.30, .90, .62), r=.192),
    dict(root=(1.68, -.24, .05), yaw=-9, pitch=0, len=(1.18, .82, .60), r=.183),
    dict(root=(1.48, -.58, -.03), yaw=-21, pitch=0, len=(.92, .62, .52), r=.163),
]
for f in FINGERS:
    f['root'] = (f['root'][0], f['root'][1] * BROAD, f['root'][2])
SEGMENT, ELBOW, PALM, FINGER, LINK = 0, 6, 12, 13, 28     # 팔 마디 여섯, 관절 다섯과 손목 하나, 손바닥, 손가락 열다섯, 사슬 여섯
LINKS = 6



def girth(x):
    """팔의 굵기. 목에서 나오는 밑동은 굵고 손목으로 갈수록 가늘다."""
    t = np.clip((x - 8.5) / (WRIST - .6 - 8.5), 0, 1)
    return np.float32(GIRTH * (1.36 - .36 * t ** 1.25))


# ── 거리장의 조각 ──────────────────────────────────────

@njit(parallel=True, fastmath=True, cache=True)
def cones(p, a, b, ra, rb, k, out):
    """둥근 뿔 여럿을 차례로 부드럽게 잇는다."""
    for i in prange(p.shape[0]):
        d = out[i]
        for j in range(a.shape[0]):
            bx, by, bz = b[j, 0] - a[j, 0], b[j, 1] - a[j, 1], b[j, 2] - a[j, 2]
            px, py, pz = p[i, 0] - a[j, 0], p[i, 1] - a[j, 1], p[i, 2] - a[j, 2]
            t = (px * bx + py * by + pz * bz) / (bx * bx + by * by + bz * bz + 1e-9)
            t = 0. if t < 0 else 1. if t > 1 else t
            x, y, z = px - bx * t, py - by * t, pz - bz * t
            e = (x * x + y * y + z * z) ** .5 - (ra[j] + (rb[j] - ra[j]) * t)
            if k[j] > 0:
                h = max(k[j] - abs(d - e), 0.) / k[j]
                d = min(d, e) - h * h * k[j] * .25
            else:
                d = min(d, e)
        out[i] = d


class Shape:
    def __init__(self):
        self.rows = []

    def cone(self, a, b, ra, rb, k):
        self.rows.append((a, b, ra, rb, k))
        return self

    def path(self, pts, r, k):
        for i in range(len(pts) - 1):
            ra, rb = (r[i], r[i + 1]) if np.ndim(r) else (r, r)
            self.cone(pts[i], pts[i + 1], ra, rb, k)
        return self

    def at(self, p, d=None):
        d = np.full(len(p), 9., np.float32) if d is None else d
        if self.rows:
            a, b, ra, rb, k = (np.array(x, np.float32) for x in zip(*self.rows))
            cones(p, a, b, ra, rb, k, d)
        return d


def smin(a, b, k):
    h = np.maximum(k - np.abs(a - b), 0) / k
    return np.minimum(a, b) - h * h * k * .25


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def noise(p, s=0):
    """부드러운 값 잡음 (0..1)."""
    c = np.floor(p).astype(np.int64)
    f = (p - c).astype(np.float32)
    f = f * f * (3 - 2 * f)
    o = 0
    for i in range(8):
        q = [(i >> j) & 1 for j in range(3)]
        h = (c[:, 0] + q[0]) * 73856093 ^ (c[:, 1] + q[1]) * 19349663 ^ (c[:, 2] + q[2]) * 83492791 ^ s * 2654435761
        h = (h ^ (h >> 13)) * 1274126177 & 0xffffffff
        w = 1
        for j in range(3):
            w = w * (f[:, j] if q[j] else 1 - f[:, j])
        o = o + w * ((h ^ (h >> 16)) & 0xffff) / 65535.
    return o.astype(np.float32)


# ── 팔 ─────────────────────────────────────────────────

# 관절의 뼈가 번갈아 +y, −y 로 나온다. 굽을 때 그쪽이 바깥이다.
# 게임에서 크게 꺾이는 곳은 늘 가운데의 두 관절 가운데 하나다(KnightArm.Elbowed). 나머지 관절까지 혹이 지면 팔꿈치가 여럿 달린 팔로 보이므로, 그 둘만 뼈를 세우고 다른 관절은 살 밑에 묻는다.
KNEE = {3: 1., 4: .8}


def out(k):
    return 1. if k % 2 else -1.


def build_arm():
    bone, soft = Shape(), Shape()
    for s in range(SEGS):
        x0, x1 = s * SEG, (s + 1) * SEG
        o0, o1 = out(s), out(s + 1)
        slim = 1 - .045 * s                                    # 손목 쪽으로 갈수록 마른다
        wide = 1.0 if s < SEGS - 1 else .92
        X = lambda u: x0 + SEG * u
        # 뼈 두 줄기: 하나는 앞 관절의 바깥에서 뒤 관절의 안으로 비스듬히 간다
        bone.path([(X(-.02), .13 * o0, .05), (X(.25), .13 * o0, .12), (X(.6), -.02 * o0, .16), (X(1.), -.11 * o0, .06)], np.array([.265, .245, .235, .26]) * slim, .20)
        bone.path([(X(.0), -.12 * o0, -.05), (X(.3), -.12 * o0, -.11), (X(.7), .05 * o0, -.13), (X(1.), .13 * o0 * wide, -.04)], np.array([.26, .245, .225, .26]) * slim, .20)
        # 마른 살
        soft.path([(X(.02), -.04 * o0, -.02), (X(.30), -.11 * o0, -.10), (X(.56), -.07 * o0, -.07), (X(.98), .02, 0)], np.array([.32, .375, .345, .31]) * slim, .22)
        soft.path([(X(.04), .10 * o0, .05), (X(.34), .13 * o0, .14), (X(.72), .04 * o0, .08)], np.array([.27, .295, .24]) * slim, .20)
        # 팔꿈치: 뾰족한 뼈 하나와 양옆의 혹
        if (j := KNEE.get(s + 1)):
            bone.cone((X(.93), .24 * o1, 0), (X(1.04), (.30 + .18 * j) * o1, .02), .26, .165, .20)
            bone.cone((X(1.), -.05 * o1, .16 + .08 * j), (X(1.03), -.03 * o1, .18 + .09 * j), .24, .22, .24)
            bone.cone((X(1.), -.05 * o1, -.16 - .08 * j), (X(.98), -.03 * o1, -.18 - .09 * j), .24, .22, .24)
    # 손목의 튀어나온 뼈
    bone.cone((WRIST - .20, -.24, .16), (WRIST - .05, -.24, .17), .19, .17, .14)
    bone.cone((WRIST - .22, .24, .0), (WRIST + .02, .25, .0), .19, .18, .16)
    cords = Shape()
    # 힘줄: 관절에서 나와 마디를 따라 가늘게 선다
    for s in range(SEGS):
        x0 = s * SEG
        for j in range(4):
            w = rng.uniform(0, 6.28)
            turn = rng.uniform(-.9, .9)
            pts = []
            for u in np.linspace(rng.uniform(.02, .2), rng.uniform(.8, 1.0), 9):
                a = w + turn * u
                pts.append((x0 + SEG * u, np.cos(a), np.sin(a)))
            cords.rows.append(pts)
    return bone, soft, cords.rows


def on_skin(f, pts, sink):
    """가운데 축에서 바깥으로 쏘아 살갗에 붙인 길."""
    pts = np.array(pts, np.float32)
    o = []
    for x, y, z in pts:
        r = np.linspace(.05, 1.0, 96, dtype=np.float32)
        q = np.stack([np.full_like(r, x), r * y, r * z], 1)
        d = f(q)
        k = np.argmax(d > 0)
        o.append((x, (r[k] - sink) * y, (r[k] - sink) * z))
    return o


def arm_field():
    bone, soft, cords = build_arm()
    base = lambda p: smin(bone.at(p), soft.at(p), .16)
    lines, veins = Shape(), Shape()
    for c in cords:
        lines.path(on_skin(base, c, .035), .062, .10)
    # 핏줄: 살갗 위를 구불구불 간다
    for j in range(9):
        x, a, pts = rng.uniform(0, WRIST - 4), rng.uniform(0, 6.28), []
        for _ in range(int(rng.uniform(14, 30))):
            pts.append((min(x, WRIST), np.cos(a), np.sin(a)))
            x += .16
            a += rng.normal(0, .17)
        veins.path(on_skin(base, pts, .006), .034, .045)

    def field(p):
        d = base(p)
        near = d < .5
        q = p[near]
        e = lines.at(q, d[near].copy())
        e = veins.at(q, e)
        # 관절을 가로지르는 주름
        u = (q[:, 0] / SEG + .5) % 1 - .5
        k = np.round(q[:, 0] / SEG)
        side = np.where(k % 2 == 1, 1, -1) * q[:, 1]
        fold = np.exp(-(u * SEG / .42) ** 2) * smooth(-.1, .3, side) * ((k > 0) & (k < SEGS))
        e = e + .007 * fold * np.sin(q[:, 0] * 41 + 3 * noise(q * 3, 1) + q[:, 2] * 3)
        e = e + .030 * (noise(q * np.float32([1.6, 5, 5]), 2) - .5) + .012 * (noise(q * 11, 3) - .5)
        d[near] = e
        return d
    return field


# ── 손 ─────────────────────────────────────────────────

def frame(yaw, pitch):
    a, b = np.radians(yaw), np.radians(pitch)
    x = np.array([np.cos(a) * np.cos(b), np.sin(a) * np.cos(b), np.sin(b)])
    y = np.array([-np.sin(a), np.cos(a), 0])
    return x, y, np.cross(x, y)


def fingers():
    """손가락마다 관절 네 자리와 틀. 조금 굽혀 둔 채로 빚어 마디의 앞뒤가 드러나게 한다."""
    o = []
    for n, f in enumerate(FINGERS):
        x, y, z = frame(f['yaw'], f['pitch'])
        if n == 0:
            # 엄지는 손바닥을 비스듬히 마주 본다
            c, s = np.cos(.95), np.sin(.95)
            y, z = y * c + z * s, z * c - y * s
        p, pts, axes, bend = np.array(f['root'], float), [], [], (0, 7, 6) if n else (0, 10, 8)
        for j in range(3):
            b = np.radians(bend[j])
            x, z = x * np.cos(b) - z * np.sin(b), z * np.cos(b) + x * np.sin(b)
            pts.append(p.copy())
            axes.append((x.copy(), y.copy(), z.copy()))
            p = p + x * f['len'][j]
        pts.append(p)
        o.append((np.array(pts), axes, f['r']))
    return o


HAND = fingers()


def finger_shape(n):
    pts, axes, r = HAND[n]
    s = Shape()
    for j in range(3):
        x, y, z = axes[j]
        a, b = pts[j], pts[j + 1]
        L = np.linalg.norm(b - a)
        ends = {0: (1.18, 1.10), 1: (1.10, .96), 2: (.96, .74)}[j]
        thin = {0: .76, 1: .70, 2: .80}[j]
        if n == 0 and j == 0:
            ends, thin = (1.35, 1.18), 1.10
        s.path([a, a + x * L * .28, a + x * L * .62, b if j < 2 else b - x * r * .7], np.array([ends[0], thin * 1.04, thin, ends[1]]) * r, .07)
        # 관절 양옆의 마디뼈와, 손끝 바닥의 살
        if j < 2 and not (n == 0 and j == 0):
            s.cone(b + y * r * .42 + z * r * .16, b - y * r * .42 + z * r * .16, r * .90, r * .90, .05)
        if j < 2:
            s.cone(a + x * L * .34 - z * r * .30, a + x * L * .66 - z * r * .30, r * .74, r * .66, .08)
        else:
            s.cone(a + x * L * .45 - z * r * .20, a + x * L * .74 - z * r * .16, r * .80, r * .70, .08)
    return s


def nail(n):
    pts, axes, r = HAND[n]
    x, y, z = axes[2]
    L = np.linalg.norm(pts[3] - pts[2])
    return pts[2] + x * L * .74 + z * r * .50, x, y, z, r


def palm_shape():
    s = Shape()
    w = np.array([0., 0, 0])
    s.cone((-.45, .20, .02), (.10, .22, .02), .27, .27, .20).cone((-.45, -.20, .03), (.10, -.19, .02), .26, .26, .20)
    for n in range(1, 5):
        root = HAND[n][0][0]
        a = np.array([.12, (.21, .07, -.08, -.21)[n - 1], .03])
        m = a * .45 + root * .55 + np.array([0, 0, .05])
        s.path([a, m, root - np.array([.02, 0, .0])], np.array([.23, .185 * THICK, .20 * 1.08]), .17)
        # 손가락 뿌리의 튀어나온 마디
        s.cone(root + np.array([-.06, 0, .07]), root + np.array([.05, 0, .06]), .165, .155, .08)
    # 엄지 두덩과 새끼 쪽 두덩, 손가락 뿌리 밑의 살, 엄지와 검지 사이의 살가죽
    wide = lambda pts: [(x, y * BROAD, z * 1.12) for x, y, z in pts]
    s.path(wide([(.22, .30, -.12), (.70, .55, -.24), (1.02, .78, -.30)]), np.array([.25, .31 * THICK, .21 * THICK]), .22)
    s.path(wide([(.25, -.26, -.10), (.70, -.40, -.17), (1.15, -.50, -.13)]), np.array([.24, .25 * THICK, .20 * THICK]), .20)
    s.path(wide([(1.38, .46, -.13), (1.30, -.44, -.14)]), np.array([.17, .16]) * THICK, .20)
    s.path(wide([(.75, .66, -.12), (1.05, .74, -.08), (1.42, .58, -.02)]), np.array([.13, .085, .12]) * 1.05, .26)
    return s


def hand_field():
    palm = palm_shape()
    digits = [finger_shape(n) for n in range(5)]
    cords = Shape()
    for n in range(1, 5):
        root = HAND[n][0][0]
        a = np.array([-.42, (.10, .03, -.04, -.12)[n - 1], .19])
        pts = [a * (1 - u) + (root + np.array([0, 0, .235])) * u + np.array([0, 0, .085 * np.sin(np.pi * u) ** .7 - .01]) for u in np.linspace(0, 1, 9)]
        cords.path(pts, np.linspace(.040, .056, 9), .12)
    # 손목 안쪽의 힘줄
    for y in (.06, -.05, .15):
        cords.path([(-.55, y * 1.2, -.235), (-.1, y, -.255), (.32, y * .8, -.235)], [.055, .06, .05], .09)
    nails = [nail(n) for n in range(5)]

    def field(p, plates=True):
        d = palm.at(p)
        each = [s.at(p) for s in digits]
        for n, e in enumerate(each):
            d = smin(d, e, .16 if n == 0 else .11)
        near = d < .4
        q = p[near]
        e = cords.at(q, d[near].copy())
        e = e + .020 * (noise(q * 5, 5) - .5) + .012 * (noise(q * 13, 6) - .5)
        # 마디 주름: 손등 쪽은 여러 줄, 바닥 쪽은 깊은 한두 줄
        for pts, axes, r in HAND:
            for j in (1, 2):
                x, y, z = axes[j]
                v = q - pts[j]
                u, h, side = v @ x, v @ z, v @ y
                here = np.exp(-(side / (r * 1.4)) ** 4) * (np.abs(h) < r * 1.7)
                e = e + here * smooth(0, r * .5, h) * np.exp(-(u / (r * .85)) ** 2) * .007 * np.sin(u * 62 + noise(q * 7, 7) * 2.5)
                e = e + here * smooth(0, r * .5, -h) * .030 * np.exp(-((u + r * .1) / .022) ** 2)
        # 손금
        for a, b, c in [((.35, .16), (.95, .30), (1.42, .72)), ((.98, .60), (1.05, .10), (.80, -.62)), ((1.30, .42), (1.22, -.10), (1.12, -.66))]:
            t = np.linspace(0, 1, 90)[:, None]
            c2 = (1 - t) ** 2 * np.array(a) + 2 * t * (1 - t) * np.array(b) + t * t * np.array(c)
            g = np.min(np.linalg.norm(q[:, None, :2] - c2[None], axis=2), axis=1)
            e = e + .024 * np.exp(-(g / .036) ** 2) * (q[:, 2] < -.02)
        if plates:
            for c, x, y, z, r in nails:
                v = q - c.astype(np.float32)
                u, w, h = v @ x, v @ y, v @ z
                bend = h + w * w * (.55 / r)
                m = (np.abs(u / (r * 1.08)) ** 4 + np.abs(w / (r * .74)) ** 4) ** .25
                # 손톱 둘레가 파이고 그 안에 얇은 판이 앉는다
                e = e + .034 * np.exp(-((m - 1.10) / .10) ** 2) * (h > -r * .2)
                plate = np.maximum((m - 1) * r * .7, np.abs(bend - r * .30) - .040)
                e = np.minimum(e, plate)
        d[near] = e
        return d
    return field, nails


# ── 면 ─────────────────────────────────────────────────

def surface(f, low, high, h):
    n = [int(np.ceil((b - a) / h)) + 1 for a, b in zip(low, high)]
    ax = [np.float32(a + h * np.arange(k)) for a, k in zip(low, n)]
    d = np.empty(n, np.float32)
    yz = np.stack(np.meshgrid(ax[1], ax[2], indexing='ij'), -1).reshape(-1, 2)
    for i in range(0, n[0], 32):
        xs = ax[0][i:i + 32]
        p = np.concatenate([np.repeat(xs, len(yz))[:, None], np.tile(yz, (len(xs), 1))], 1).astype(np.float32)
        d[i:i + 32] = f(p).reshape(len(xs), n[1], n[2])
    v, t, _, _ = marching_cubes(d, 0., spacing=(h, h, h))
    v = (v + np.array(low)).astype(np.float32)
    e = .012
    g = np.stack([f(v + np.float32(e * np.eye(3)[k])) - f(v - np.float32(e * np.eye(3)[k])) for k in range(3)], 1)
    g /= np.linalg.norm(g, axis=1)[:, None] + 1e-9
    # 뒤집힌 면은 바로 감는다
    c = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
    if (c * g[t[:, 0]]).sum(1).mean() < 0:
        t = t[:, ::-1]
    return v, g.astype(np.float32), t


def shade(f, v, n):
    """틈의 그늘: 면에서 떨어진 자리의 거리가 모자란 만큼."""
    o = np.zeros(len(v), np.float32)
    for h, w in ((.05, .30), (.12, .30), (.26, .25), (.50, .15)):
        o += w * np.clip(1 - f(v + n * np.float32(h)) / h, 0, 1)
    return np.clip(1 - o * .85, .12, 1)


def dent(f, v, n):
    """살갗이 패인 정도(양수)와 솟은 정도(음수)."""
    a = np.abs(n[:, :1]) < .8
    t = np.cross(n, np.where(a, [[1., 0, 0]], [[0, 1., 0]]))
    t /= np.linalg.norm(t, axis=1)[:, None]
    b = np.cross(n, t)
    h = np.float32(.045)
    return -sum(f((v + s * h).astype(np.float32)) for s in (t, -t, b, -b)) / (4 * .045)


def skin(v, n, ao, pit, hand):
    """창백한 잿빛 살. 틈과 마디에 때가 끼고 손끝이 검다."""
    pale, ash, dirt = (np.array(c) for c in ((.62, .56, .485), (.45, .415, .375), (.17, .12, .095)))
    m = .5 * noise(v * 1.3, 21) + .3 * noise(v * 3.1, 22) + .2 * noise(v * 8, 23)
    c = ash + (pale - ash) * smooth(.30, .68, m)[:, None]
    streak = smooth(.52, .80, noise(v * np.float32([.8, 4.5, 4.5]), 24))[:, None]
    c = c * (1 - .22 * streak)
    # 솟은 뼈 위는 얇아 희고, 패인 곳은 어둡다
    c = c * (1 + .28 * np.clip(-pit * 2.2, 0, 1) - .32 * np.clip(pit * 2.4, 0, 1))[:, None]
    grime = np.clip((1 - ao) * .55 + .40 * smooth(.58, .88, noise(v * 2.2, 25)) - .12, 0, .7)
    if hand:
        tip = np.zeros(len(v))
        for pts, axes, r in HAND:
            for j, w in ((1, .30), (2, .34), (3, .75)):
                tip = np.maximum(tip, w * np.exp(-(np.linalg.norm(v - pts[j], axis=1) / (r * (1.5 if j < 3 else 2.2))) ** 2))
        grime = np.maximum(grime, tip * (.55 + .7 * noise(v * 6, 26)))
    return c + (dirt - c) * np.clip(grime, 0, .85)[:, None]


# ── 뼈에 매달기 ────────────────────────────────────────

def pin(rows, count):
    """점마다 (뼈, 몫) 넷까지."""
    w = np.stack(rows, 1)
    ids = np.argsort(-w, 1)[:, :4]
    top = np.take_along_axis(w, ids, 1)
    top /= top.sum(1)[:, None]
    q = np.round(top * 255).astype(int)
    q[:, 0] += 255 - q.sum(1)
    return ids.astype(np.uint8), q.astype(np.uint8)


def arm_weights(v):
    w = np.zeros((len(v), PALM + 1), np.float32)
    x = v[:, 0]
    s = np.clip(np.floor(x / SEG).astype(int), 0, SEGS - 1)
    w[np.arange(len(v)), s] = 1
    for k in range(1, SEGS + 1):
        u = (x - k * SEG) / .62
        m = np.abs(u) < 1
        w[m] = 0
        a = smooth(0, 1, np.abs(u[m]))
        w[m, ELBOW + k - 1] = 1 - a
        far = np.where(u[m] < 0, k - 1, PALM if k == SEGS else k)
        w[np.where(m)[0], far] = a
    w[x >= WRIST + .62] = 0
    w[x >= WRIST + .62, PALM] = 1
    return w


def hand_weights(v):
    w = np.zeros((len(v), LINK + LINKS), np.float32)
    w[:, :PALM + 1] = arm_weights(v + np.float32([WRIST, 0, 0]))
    d = np.stack([finger_shape(n).at(v) for n in range(5)], 1)
    own = d.argmin(1)
    for n, (pts, axes, r) in enumerate(HAND):
        m = own == n
        q = v[m]
        u = (q - pts[0]) @ axes[0][0]
        soft = .20 if n else .42
        enter = smooth(-soft, soft, u - (.02 if n else .25)) * smooth(.30, .04, d[m, n])
        part = np.zeros((m.sum(), 3))
        a = smooth(-.13, .13, (q - pts[1]) @ (axes[0][0] + axes[1][0]) / 2)
        b = smooth(-.11, .11, (q - pts[2]) @ (axes[1][0] + axes[2][0]) / 2)
        part[:, 0], part[:, 1], part[:, 2] = 1 - a, a * (1 - b), a * b
        i = np.where(m)[0]
        w[i] *= (1 - enter)[:, None]
        for j in range(3):
            w[i, FINGER + n * 3 + j] += enter * part[:, j]
    return w


# ── 쇠고랑과 사슬 ──────────────────────────────────────

def cuff_field():
    """손목에 헐겁게 걸린 녹슨 고리. 이음매와 못이 있다."""
    def field(p):
        y, z = p[:, 1] / 1.06, p[:, 2] + .06
        r = np.hypot(y, z)
        a = np.arctan2(z, y)
        x = p[:, 0] + .82 + .10 * np.sin(a)
        band = np.maximum(np.abs(r - .565) - .050, np.abs(x) - .235)
        rim = np.minimum(np.hypot(r - .60, x - .215), np.hypot(r - .60, x + .215)) - .058
        d = smin(band, rim, .04)
        for t in (-1.35, -1.95, 1.2, 1.8):
            c = np.stack([.0 - .10 * np.sin(t) * 0 + x * 0, .625 * np.cos(t) + x * 0, .625 * np.sin(t) + x * 0], 1)
            d = smin(d, np.sqrt(x ** 2 + (y - c[:, 1]) ** 2 + (z - c[:, 2]) ** 2) - .075, .02)
        # 이음매의 두 귀
        q = np.stack([x, y - .66, z], 1)
        d = smin(d, np.max(np.abs(q) - np.float32([.17, .10, .11]), axis=1) - .02, .03)
        d = smin(d, np.hypot(np.hypot(p[:, 1] + .02, p[:, 2] + .78) - .115, x) - .046, .02)     # 사슬이 걸리는 고리
        return (d + .018 * (noise(p * 9, 31) - .5) + .012 * (noise(p * 21, 32) - .5)).astype(np.float32)
    return field


LINK_LENGTH = .46


def link_field(broken):
    """길쭉한 고리 하나. 가운데가 원점이고 길이가 +x 다. 마지막 고리는 끊겨 있다."""
    def field(p):
        x = np.maximum(np.abs(p[:, 0]) - .17, 0)
        d = np.hypot(np.hypot(x, p[:, 1]) - .125, p[:, 2]) - .050
        if broken:
            d = np.maximum(d, -(np.hypot(p[:, 0] - .26, p[:, 1] - .10) - .15))
        return (d + .014 * (noise(p * 17, 33) - .5)).astype(np.float32)
    return field


def rust(v, ao, pit):
    m = .6 * noise(v * 4, 41) + .4 * noise(v * 11, 42)
    c = np.array([.25, .20, .165]) + (np.array([.34, .19, .11]) - np.array([.25, .20, .165])) * smooth(.40, .62, m)[:, None]
    c = c * (1 + .9 * np.clip(-pit * 2.0, 0, 1) - .5 * np.clip(pit * 2, 0, 1))[:, None]
    return c * (.45 + .55 * ao)[:, None], np.clip(.75 - .6 * smooth(.40, .62, m), .1, 1)


def main(path):
    parts = []

    def add(v, n, t, color, ao, metal, w):
        parts.append((v, n, t, color, ao, metal, w))

    thin = arm_field()

    def f(p):
        g = girth(p[:, 0])
        return thin(np.stack([p[:, 0], p[:, 1] / g, p[:, 2] / g], 1)) * (1 + g) * .5
    print('팔')
    join = -.30                                                 # 손과 팔의 면이 겹치는 자리
    small, nails = hand_field()
    hand = lambda p: small(p / np.float32(SIZE)) * SIZE

    def whole(p):
        d = f(p)
        m = p[:, 0] > WRIST - 1.2
        if m.any():
            q = p[m] - np.float32([WRIST, 0, 0])
            k = smooth(-.75, -.15, q[:, 0])
            d[m] = d[m] * (1 - k) + hand(q) * k
        return d
    cut = WRIST - .50
    half = lambda p: np.maximum(whole(p), p[:, 0] - cut)
    v, n, t = surface(half, (-.6, -1.55, -1.40), (cut + .02, 1.55, 1.40), .050)
    keep = v[:, 0] < cut - 1e-3
    t = t[keep[t].all(1)]
    ao, pit = shade(whole, v, n), dent(whole, v, n)
    add(v, n, t, skin(v, n, ao, pit, False), ao, np.zeros(len(v)), np.pad(arm_weights(v), ((0, 0), (0, LINK + LINKS - PALM - 1))))
    print(len(v), len(t))

    print('손')
    move = np.float32([WRIST, 0, 0])
    tail = lambda p: np.maximum(whole(p + move), cut - .02 - WRIST - p[:, 0])
    v, n, t = surface(tail, (-.60, -2.5, -1.75), (5.35, 3.4, .90), .035)
    keep = v[:, 0] > cut - .02 - WRIST + 1e-3
    t = t[keep[t].all(1)]
    g = lambda p: whole(p + move)
    ao, pit = shade(g, v, n), dent(g, v, n)
    c = skin(v + move, n, ao, pit, False)
    c = skin(v / np.float32(SIZE), n, ao, pit, True) * smooth(-.4, .3, v[:, :1]) + c * (1 - smooth(-.4, .3, v[:, :1]))
    horn = np.zeros(len(v))
    for a, x, y, z, r in nails:
        q = v / SIZE - a
        m = (np.abs(q @ x / (r * 1.08)) ** 4 + np.abs(q @ y / (r * .74)) ** 4) ** .25
        h = q @ z + (q @ y) ** 2 * (.55 / r)
        on = (m < 1.02) & (h > r * .30 + .012)
        horn[on] = 1
        edge = smooth(.55, 1.0, np.maximum(m, (q @ x) / (r * 1.08) + .1))
        yellow = np.array([.50, .41, .29]) * (.75 + .5 * noise(v * np.float32([9, 9, 9]), 27))[:, None]
        c[on] = (yellow + (np.array([.10, .07, .055]) - yellow) * (.85 * edge)[:, None])[on]
    add(v + move, n, t, c, ao, horn * .12, hand_weights(v / np.float32(SIZE)))
    print(len(v), len(t))

    print('쇠')
    ring = cuff_field()
    cf = lambda p: ring(p / np.float32(GIRTH)) * GIRTH
    v, n, t = surface(cf, (-1.6, -1.15, -1.3), (-.36, 1.15, .92), .042)
    ao, pit = shade(cf, v, n), dent(cf, v, n)
    c, metal = rust(v, ao, pit)
    w = np.zeros((len(v), LINK + LINKS), np.float32)
    w[:, SEGMENT + SEGS - 1] = 1
    add(v + move, n, t, c, ao, .3 + .7 * metal, w)
    for k in range(LINKS):
        lf = link_field(k == LINKS - 1)
        v, n, t = surface(lf, (-.40, -.24, -.10), (.40, .24, .10), .030)
        ao, pit = shade(lf, v, n), dent(lf, v, n)
        c, metal = rust(v + k * 3, ao, pit)
        w = np.zeros((len(v), LINK + LINKS), np.float32)
        w[:, LINK + k] = 1
        add(v + np.float32([100 + k, 0, 0]), n, t, c, ao, .3 + .7 * metal, w)

    V = np.concatenate([p[0] for p in parts]).astype('<f4')
    N = np.concatenate([p[1] for p in parts])
    at, T = 0, []
    for p in parts:
        T.append(p[2] + at)
        at += len(p[0])
    T = np.concatenate(T)
    used = np.zeros(len(V), bool)
    used[T] = True
    turn = np.cumsum(used) - 1
    T = turn[T].astype('<u4')
    C = np.concatenate([np.concatenate([p[3], p[4][:, None]], 1) for p in parts])
    M = np.concatenate([p[5] for p in parts])
    ids, w = pin([*np.concatenate([p[6] for p in parts]).T], LINK + LINKS)
    row = np.zeros(int(used.sum()), np.dtype([('at', '<3f4'), ('n', 'u1', 4), ('c', 'u1', 4), ('b', 'u1', 4), ('w', 'u1', 4)]))
    row['at'] = V[used]
    row['n'][:, :3] = np.round((N[used] * .5 + .5) * 255)
    row['n'][:, 3] = np.round(np.clip(M[used], 0, 1) * 255)
    row['c'] = np.round(np.clip(C[used], 0, 1) * 255)
    row['b'], row['w'] = ids[used], w[used]
    joints = [np.array(p[0] * SIZE, '<f4') for p in HAND]
    axes = [np.array(p[1], '<f4') for p in HAND]
    with gzip.open(path, 'wb', 9) as o:
        o.write(struct.pack('<3i', 0x4D52414B, len(row), T.size))
        for j, a in zip(joints, axes):
            o.write(j.tobytes() + a.tobytes())
        o.write(row.tobytes() + T.tobytes())
    print('점', len(row), '면', len(T))


if __name__ == '__main__':
    main(sys.argv[1])
