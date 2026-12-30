"""순례자 몸에 돋은 것들: 등의 팔, 팔이 돋은 살덩이, 왼소매의 촉수, 손끝의 불.

부품은 figure 와 같은 Part 이고, 칠할 재질을 cls 에 적는다(번호는 image.CLASS).
"""
from collections import namedtuple

import numpy as np

import rig
from figure import bez, fbm, frames_along, limb_path, lump, ring_tube, ss, tube_part, vn
from rig import V, smooth, unit

GREY = '#808080'
CYCLE = dict(idle=1.92, gaze=1.92, pray=1.92, walk=1.44, attack=1.6, cast=1.6, notice=0.8, rise=14 / 15, swing=32 / 15)


def phase(ctx):
    """흔들림의 위상. 반복 동작은 한 바퀴, 대기로 이어지는 동작은 끝에서 처음 위상으로 돌아온다."""
    m = ctx['motion']
    return 0.0 if m == 'hit' else 2 * np.pi * ctx['t'] / CYCLE.get(m, 1.92)


def flicker(ctx):
    """불꽃이 일렁이는 위상."""
    return 2 * np.pi * ctx['t'] / 1.92 if ctx['motion'] in ('hit', 'die') else phase(ctx)


def dying(ctx, a, b):
    """쓰러지는 동작에서 a~b 초 사이에 0 → 1. 다른 동작은 늘 0."""
    return float(ss(a, b, ctx['t'])) if ctx['motion'] == 'die' else 0.0


def turned(q):
    """가슴이 보는 쪽으로 돌린 곧은 축. 숙인 몸과 달리 위가 하늘이다."""
    c = q['C'][:, 1]
    return rig.rot(float(np.degrees(np.arctan2(c[0], c[1]))))


# ---------- 불꽃
def flame(name, at, seed):
    """물방울꼴 불꽃. at(ctx) → (가운데, 3×3 축)."""
    p = lump(name, 'flame', at, '#ffb050', seed, shape=lambda x, y, z: 0.74 + 1.15 * np.clip(z, 0, 1) ** 7, m=10, n=12)
    p.cls = 'flame'
    return p


# ---------- 팔과 손
def arm_tube(name, pts, radii, seed, n=40, m=22):
    path = limb_path(pts, radii, n)
    p = tube_part(name, 'skin', n, m, path, GREY, seed)
    a = np.arange(m)[None] / m * 2 * np.pi
    k = np.linspace(0, 1, n)[:, None]
    bones = 0.13 * np.cos(2 * a + 3.0 * k + seed) + 0.09 * np.cos(5 * a - 4 * k + seed * 2) + 0.10 * (vn(a * 1.4, k * 7, seed) - 0.5)      # 살가죽 밑의 뼈와 힘줄
    p.place = lambda ctx: ring_tube(*path(ctx), m, V(0, 1, 0.1), bones)
    p.cls = 'skin'
    return p


def hand(name, frame, seed, size=1.0, burn=False):
    """다섯 손가락 손. frame(ctx) → (손목, 손가락 쪽, 손마디가 늘어선 쪽, 손바닥 쪽, 오므림 다섯, 벌림). burn = 손끝마다 불."""
    out = []
    pk = np.linspace(0, 1, 16)
    pa = np.arange(28) / 28 * 2 * np.pi
    ridge = 0.09 * np.cos(4 * (pa - np.pi / 2) * 2)[None] * (np.sin(pa) > -0.2)[None] * ss(0.15, 0.8, pk)[:, None]      # 손등의 뼈

    def palm(ctx):
        w, fd, ac, pn, _, _ = frame(ctx)
        P = w + fd * ((pk * 5.3 - 1.2) * size)[:, None] + pn * (0.35 * np.sin(pk * np.pi) * size)[:, None]
        K = (0, 0.2, 0.45, 0.75, 0.92, 1)
        return P, np.interp(pk, K, (0.95, 1.0, 1.55, 2.05, 1.95, 0.6)) * size, np.interp(pk, K, (0.85, 0.80, 0.92, 0.80, 0.66, 0.25)) * size
    p = tube_part(name + 'p', 'skin', 16, 28, palm, GREY, seed)
    p.place = lambda ctx: ring_tube(*palm(ctx), 28, frame(ctx)[2], ridge)
    out.append(p)

    n = 22
    k = np.linspace(0, 1, n)[:, None]
    bend = 0.55 * k + 0.45 * (ss(0.28, 0.40, k) * 0.55 + ss(0.62, 0.74, k) * 0.45)      # 마디에서 더 꺾인다
    girth = np.interp(k[:, 0], (0, 0.12, 0.30, 0.36, 0.44, 0.60, 0.68, 0.76, 0.90, 0.97, 1), (0.66, 0.60, 0.54, 0.70, 0.50, 0.47, 0.61, 0.43, 0.40, 0.24, 0.05)) * size

    def finger(f):
        def path(ctx):
            w, fd, ac, pn, curl, spread = frame(ctx)
            if f < 4:
                o = f - 1.5
                length = (5.6, 6.6, 6.2, 4.8)[f] * size
                root = w + fd * 3.1 * size + ac * o * 1.02 * size
                d = unit(fd + ac * o * 0.20 * spread)
            else:
                length = 4.6 * size
                root = w + fd * 1.0 * size - ac * 1.9 * size
                d = unit(fd * 0.55 - ac * 0.75 * spread + pn * 0.35)
            th = max(0.03, curl[f]) * bend
            step = np.gradient(k[:, 0])[:, None] * length
            P = root + np.cumsum((d * np.cos(th) + pn * np.sin(th)) * step, 0) - d * step[0]
            return P, girth, girth
        return path
    paths = [finger(f) for f in range(5)]
    out += [tube_part(f'{name}f{f}', 'skin', n, 10, path, GREY, seed + f + 1, tone=0.25) for f, path in enumerate(paths)]
    for p in out:
        p.cls = 'skin'
    if burn:
        for f, path in enumerate(paths):
            def at(ctx, f=f, path=path):
                w = flicker(ctx)
                s = (0.9 + 0.16 * np.sin(w * 3 + f * 2.1 + seed)) * max(1e-3, 1 - dying(ctx, 0.18 + 0.05 * f, 0.50 + 0.06 * f))
                up = unit(V(0.22 * np.sin(w * 2 + f * 1.7), 0.16 * np.cos(w * 2 + f), 1))
                x = unit(np.cross(up, V(0.3, 1, 0)))
                wide = 0.62 * min(1, s * 1.4)
                return path(ctx)[0][-1] + up * 1.25 * s, np.stack([x * wide, np.cross(up, x) * wide, up * 1.75 * s], 1)
            out.append(flame(f'{name}fl{f}', at, seed + 30 + f))
    return out


# root·elbow·wrist = q → 자리, fingers·knuckles·palm = q → 향, curl = 손가락 다섯의 오므림, sway = 흔들림 폭,
# drop = 쓰러질 때 늘어지는 쪽(옆, 앞). 머리를 쥔 손은 놓지 않으므로 None
Arm = namedtuple('Arm', 'name seed size root elbow wrist fingers knuckles palm curl burn spread sway drop', defaults=(False, 1.0, 0.6, None))
GIRTH = (2.0, 1.62, 1.20, 1.10, 1.55, 1.05, 1.30, 1.05, 0.88, 0.80)


def slump(ctx, drop, a, e, h):
    """쓰러지면 등의 팔은 힘이 빠져 몸 옆 땅으로 늘어진다. → (팔꿈치, 손목, 늘어진 정도, 손끝 쪽)"""
    side, front = drop
    k = dying(ctx, 0.50 + 0.10 * abs(front), 0.98)
    d = unit(turned(ctx['q']) @ V(side, front, 0))
    e1, h1 = a + d * 10.5, a + d * 20
    e1[2], h1[2] = max(4.0, a[2] * 0.72), 2.3
    return e * (1 - k) + e1 * k, h * (1 - k) + h1 * k, k, d


def limp(f, c, p, k, d):
    """늘어진 손: 손끝은 바깥쪽, 손바닥은 땅을 본다."""
    if k <= 0:
        return f, c, p
    f1 = d + V(0, 0, -0.12)
    c1 = np.cross(f1, V(0, 0, 1))
    c1 = c1 * (1 if float(c1 @ c) > 0 else -1)
    return f * (1 - k) + f1 * k, c * (1 - k) + c1 * k, p * (1 - k) + V(0, 0, -1) * k


def arm(r):
    def joints(ctx):
        q = ctx['q']
        w = phase(ctx)
        s = V(np.sin(w + r.seed), 0.6 * np.cos(w + r.seed * 1.7), 0.35 * np.sin(w + r.seed * 0.6)) * r.sway
        a, e, h = r.root(q), r.elbow(q) + s * 0.45, r.wrist(q) + s
        e, h, k, d = slump(ctx, r.drop, a, e, h) if r.drop else (e, h, 0.0, V(0, 1, 0))
        e[2], h[2] = max(e[2], 2.2), max(h[2], 1.9)
        return a, e, h, k, d

    def pts(ctx):
        a, e, h, _, _ = joints(ctx)
        return [a, a * 0.5 + e * 0.5, e, e * 0.5 + h * 0.5, h]

    def frame(ctx):
        q = ctx['q']
        _, _, h, k, d = joints(ctx)
        f, c, p = limp(r.fingers(q), r.knuckles(q), r.palm(q), k, d)
        f = unit(f)
        c = unit(c - f * float(c @ f))
        n = np.cross(f, c)
        w = phase(ctx)
        return h, f, c, n if float(n @ p) > 0 else -n, [x + 0.10 * np.sin(w + i * 1.3 + r.seed) for i, x in enumerate(r.curl)], r.spread
    return [arm_tube(r.name, pts, [x * r.size for x in GIRTH], r.seed)] + hand(r.name, frame, r.seed + 50, r.size, r.burn)


def arms(rows):
    return [p for r in rows for p in arm(r)]


def back(*a):       # 굽은 등에 붙은 자리
    return lambda q: q['top'] + q['C'] @ V(*a)


def above(*a):      # 어깨 가운데에서 하늘 쪽으로 잰 자리
    return lambda q: q['top'] + turned(q) @ V(*a)


def skull(*a):
    return lambda q: q['skull'] + q['F'] @ V(*a)


def face(*a):
    return lambda q: q['F'] @ V(*a)


def level(*a):
    return lambda q: turned(q) @ V(*a)


def back_arms():
    """지팡이 노인의 등에 돋은 팔 일곱."""
    return arms([
        # 고개를 짓누르고 얼굴을 움켜쥔 손들
        Arm('hTop', 301, 1.12, back(3.0, -9, -3), back(3.5, -7.0, 13.5), skull(1.6, -5.0, 9.6), face(-0.10, 1, -0.28), face(1, 0.1, 0.0), face(0, -0.28, -1),
            (0.75, 0.62, 0.66, 0.85, 0.5), spread=1.25, sway=0.10),
        Arm('hL', 311, 1.06, back(-4.2, -8.5, -4), back(-11.5, -4.0, 5.0), skull(-7.9, 0.6, 1.6), face(0.10, 1, 0.05), face(0.05, 0, 1), face(1, -0.1, 0),
            (1.75, 1.6, 1.65, 1.8, 0.6), sway=0.10),
        Arm('hR', 317, 1.00, back(4.6, -7.5, -4), back(11.0, -1.0, -2.5), skull(7.4, 1.0, -5.4), face(-0.18, 1, 0.18), face(0.2, 0, -1), face(-1, -0.1, 0.2),
            (1.5, 1.4, 1.55, 1.7, 0.6), sway=0.10),
        # 손가락 끝에 불이 붙은 손들
        Arm('b1', 321, 1.18, back(-3.0, -10, -6), back(-11.0, -14.5, 5.5), above(-7.0, -14.5, 21.5), level(0.10, 0.12, 1), level(1, -0.35, -0.10), level(0.3, 1, 0),
            (0.55, 0.16, 0.10, 0.40, 0.7), burn=True, spread=1.45, drop=(-1, 0.35)),
        Arm('b2', 331, 1.02, back(2.6, -10.5, -6), back(9.5, -17, 6.0), above(7.5, -21, 17.0), level(-0.30, -0.10, 1), level(1, 0.55, 0.3), level(-0.3, 1, 0),
            (0.95, 0.35, 0.22, 0.75, 0.9), burn=True, spread=1.35, drop=(1, 0.55)),
        # 허공을 더듬는 손, 등에 늘어진 손
        Arm('b3', 341, 1.00, back(-0.5, -11, -8), back(-2.5, -19, 3.0), above(-4.0, -27.5, 3.0), level(-0.15, -1, 0.05), level(1, -0.15, 0.2), level(0, -0.1, -1),
            (1.25, 0.9, 1.05, 1.5, 0.8), spread=1.2, drop=(-1, -0.55)),
        Arm('b4', 351, 1.00, back(3.8, -10.5, -9), back(11.0, -13.5, -5), above(17.0, -16, -13), level(0.35, -0.15, -1), level(0.6, 1, 0.1), level(-1, 0.2, -0.3),
            (0.9, 0.6, 0.75, 1.1, 0.6), drop=(1, -0.30)),
    ])


def hump():
    """팔이 돋은 살덩이."""
    def at(ctx):
        q = ctx['q']
        return q['top'] + q['C'] @ V(0, -8.4, -5.5), q['C'] @ np.diag([8.0, 5.6, 8.4])
    p = lump('hump', 'skin', at, GREY, 361, shape=lambda x, y, z: 1 + 0.20 * (fbm(x * 2.3 + 3, z * 2.3 + y * 2, 5, 3) - 0.5) * 2 + 0.10 * np.sin(x * 7 + z * 3), m=60, n=44)
    p.cls = 'boil'
    return p


# ---------- 왼소매에서 나온 촉수
RINGS, ROUND = 110, 30
ALONG = np.linspace(0, 1, RINGS)
THICK = np.interp(ALONG, (0, 0.12, 0.30, 0.6, 0.85, 0.95, 1), (2.0, 2.5, 2.75, 2.2, 1.35, 0.95, 0.55))
BENT = V(0.2, 0.3, 1)


def bump(t, a, b, c, d):
    """a~b 초에 올라 c~d 초에 내려온다."""
    return float(smooth(a, b, t) * (1 - smooth(c, d, t)))


def tentacle_path(ctx):
    """소매 속 어깨에서 끝까지의 길. 대기 자세에 동작의 자세를 정도만큼 섞는다."""
    q, t, m = ctx['q'], ctx['t'], ctx['motion']
    w = phase(ctx)
    s, e, h = q['SL'], q['EL'], q['WL']
    T = turned(q)
    o = V(q['P'][0], q['P'][1], 0)                      # 골반 아래 땅
    to = lambda p, *x: p + T @ V(*x)
    rest = [s, s * 0.4 + e * 0.6, to(e, -0.5, 0, -1), to(e, -1.6, 3.0, -9), to(o, -13, 9, 15), to(o, -15.5 + 0.8 * np.sin(w), 12, 6.0), to(o, -12, 18, 2.2),
            to(o, -5 + 0.9 * np.sin(w + 0.8), 23.5, 1.7), to(o, 3.5, 23.5 + 0.8 * np.cos(w), 1.9), to(o, 8.5, 19.5, 3.0 + 0.6 * np.sin(w + 2)), to(o, 8.0, 16.0, 5.6 + 0.8 * np.sin(w + 2.4))]
    if m == 'walk':                                     # 걸을 때는 발에 밟히지 않게 앞쪽 왼편으로 끌고 간다
        drag = lambda i: 1.5 * np.sin(2 * w - i * 1.1)
        rest[4:] = [to(o, -15, 9, 15), to(o, -19 + drag(0), 14, 6.0), to(o, -18 + drag(1), 23, 2.3), to(o, -10, 28.5 + drag(2), 1.8), to(o, -1, 29 + drag(3), 1.9),
                    to(o, 5.5, 25.5 + drag(4), 2.8), to(o, 6.5, 21.5 + drag(5) * 0.6, 5.0)]
    if m == 'swing':                                    # 달려들 때는 왼쪽 뒤로 처져 질질 끌려간다
        k = bump(t, 0.20, 0.52, 1.36, 1.84)
        drag = lambda i: 2.4 * np.sin(14 * t - i * 1.2) * k
        late = [to(o, -18, 2, 15), to(o, -22, -5, 6.5), to(o, -23 + drag(0), -14, 2.6), to(o, -19 + drag(1), -23, 2.0), to(o, -13 + drag(2), -30, 1.9), to(o, -9 + drag(3), -37, 2.2),
                to(o, -11 + drag(4), -43, 3.0)]
        rest[4:] = [p + (z - p) * k + V(0, 0, 7 * k * (1 - k) * (i > 1)) for i, (p, z) in enumerate(zip(rest[4:], late))]
    low = 1 - float(ss(9, 24, q['P'][2]))               # 몸이 낮아지면 땅에 붙는다
    for i in range(3, len(rest)):
        x, y, z = rest[i]
        rest[i] = V(x, y, z * (1 - low) + min(z, 2.4) * low)

    arm_ = [s, s * 0.4 + e * 0.6, e, h]
    poses = []                                          # (정도, 손목 다음의 점 일곱)
    if m == 'attack':                                   # 앞으로 후려 뻗는다
        poses.append((bump(t, 0.70, 0.8667, 1.02, 1.52), [(-2.0, 10, 2.5), (3.0, 20, 5.5), (4.5, 31, 4.0), (-0.5, 42, -1.0), (-5.5, 52, -5.5), (-4, 61, -8), (2, 67, -7)]))
    if m == 'cast':                                     # 뱀처럼 치켜세워 볼트를 모았다가 튕겨 쏜다
        poses.append((bump(t, 0.04, 0.34, 0.74, 0.8667), [(-3.5, 4, -10), (-4.5, 10, -19), (-1.5, 17, -22), (2.0, 22.5, -15), (2.6 + 0.5 * np.sin(t * 9), 23, -5), (1.4, 20.5, 4), (0.6, 20.0, 11)]))
        poses.append((bump(t, 0.74, 0.8667, 1.06, 1.52), [(-2.0, 6, -3), (-3.5, 12, -7), (-1.5, 19, -7), (1.5, 25, -2.5), (1.5, 31, 2.0), (0.5, 37, 3.4), (0, 43, 3.6)]))
    if m in ('gaze', 'notice'):                         # 비석 위를 더듬는다
        poses.append((1.0 if m == 'gaze' else 1 - float(smooth(0.04, 0.46, t)),
                      [(-1.5, 1.5, 4.5), (0.5 + 0.8 * np.sin(w), 1.8, 9.5), (5.5, 1.8, 12 + 0.8 * np.cos(w)), (10, 1.6, 9.5), (11 + 0.7 * np.cos(w), 1.4, 4.0), (7.5, 1.4, 0.5), (4.8, 1.8, 3.8 + 0.8 * np.sin(w))]))
    left = 1 - sum(k for k, _ in poses)
    if m == 'die':                                      # 힘이 풀려 땅에 길게 늘어진다
        k = float(smooth(0.55, 1.02, t))
        flat = [to(h, x, y, 0) for x, y in ((0, 0), (-3, 8), (-1, 16), (4, 24), (3, 33), (-4, 40), (-9, 46), (-7, 52))]
        line = [a * (1 - k) + b * k for a, b in zip(rest, arm_[:3] + [V(p[0], p[1], 2.4) for p in flat])]
    else:
        line = [p * left for p in rest]
        for k, tail in poses:
            line = [p + b * k for p, b in zip(line, arm_ + [to(h, *x) for x in tail])]
    P = bez(line, RINGS)
    P[:, 2] = np.maximum(P[:, 2], THICK * 0.86)
    return P


def tentacle_girth(ctx):
    """비석을 더듬을 때는 가늘게 뽑힌다."""
    m = ctx['motion']
    k = 1.0 if m == 'gaze' else 1 - float(smooth(0.04, 0.46, ctx['t'])) if m == 'notice' else 0.0
    return THICK * (1 - 0.26 * k * np.clip((ALONG - 0.25) / 0.25, 0, 1))


def bolt_point(ctx):
    """갈라진 끝 사이의 자리. 게임이 여기에 볼트를 그린다."""
    P = tentacle_path(ctx)
    return P[-6] + unit(P[-1] - P[-8]) * 6.2


def tentacle(strands):
    """힘줄 여러 가닥이 꼬인 촉수. 끝에서 세 가닥이 갈라져 뾰족하게 휜다. strands = 가닥 수(적으면 굵고 미끈하다)."""
    a = np.arange(ROUND)[None] / ROUND * 2 * np.pi
    k = ALONG[:, None]
    cords = 0.07 * np.cos(5 * a - k * 37) + 0.05 * (vn(a * 3, k * 40, 9) - 0.5)
    TIP, SPLIT = 3, RINGS - 14                          # 갈라지는 가닥 수와 갈라지는 자리

    def core(ctx):
        r = tentacle_girth(ctx) * 0.72
        return ring_tube(tentacle_path(ctx), r, r, ROUND, BENT, cords)
    out = [tube_part('tent', 'skin', RINGS, ROUND, lambda ctx: (tentacle_path(ctx), THICK, THICK), GREY, 371, hint=BENT)]
    out[0].place = core
    thin = {3: 0.66, 5: 0.52, 6: 0.46}[strands]         # 촉수 굵기에 대한 가닥 굵기
    twist = 10 if strands == 3 else 13
    for i in range(strands):
        own = 0.62 + 0.80 * vn(ALONG * 3.5 + i * 5.1, i + 0.5, 33)
        wander = 2.2 * (vn(ALONG * 4, i * 3 + 0.5, 35) - 0.5)
        end = np.interp(ALONG, (0, 0.80, 0.90, 1), (1, 1, 0.75, 0.05))

        def path(ctx, i=i, own=own, wander=wander, end=end):
            P = tentacle_path(ctx)
            _, N, B = frames_along(P, BENT)
            r = tentacle_girth(ctx)
            g = i * 2 * np.pi / strands + ALONG * twist + wander
            rr = r * thin * own * end
            d = r * 1.10 - rr * 0.86
            Q = P + N * (np.cos(g) * d)[:, None] + B * (np.sin(g) * d)[:, None]
            Q[:, 2] = np.maximum(Q[:, 2], rr * 0.9)
            return Q, rr, rr
        out.append(tube_part(f'tent{i}', 'skin', RINGS, 16, path, GREY, 391 + i, rough=0.10, freq=(0.9, 0.12), tone=0.25))
    for i in range(TIP):                                # 끝에서 갈라진 발톱 같은 가닥
        u = np.linspace(0, 1, 30)[:, None]
        r = np.interp(u[:, 0], (0, 0.35, 0.75, 1), (0.98, 0.86, 0.42, 0.05))

        def path(ctx, i=i, u=u, r=r):
            P = tentacle_path(ctx)
            T, N, B = frames_along(P, BENT)
            g = i * 2 * np.pi / TIP + 0.5
            side = N[SPLIT] * np.cos(g) + B[SPLIT] * np.sin(g)
            open_ = bump(ctx['t'], 0.10, 0.34, 0.80, 0.8667) if ctx['motion'] == 'cast' else 0.0      # 볼트를 모을 때는 꽃받침처럼 벌린다
            x = P[SPLIT] + (P[-1] - P[SPLIT]) * np.minimum(u * 1.7, 1)
            Q = x + T[-6] * (6.6, 5.4, 7.2)[i] * np.maximum(u - 0.45, 0) + side * ((3.0 + 1.9 * open_) * np.sin(u * (2.5 - 0.5 * open_)) * 1.1 + 0.35) + B[-6] * 0.6 * np.sin(u * 5 + phase(ctx) + i)
            Q[:, 2] = np.maximum(Q[:, 2], 0.8)
            return Q, r, r
        out.append(tube_part(f'tf{i}', 'skin', 30, 12, path, GREY, 381 + i, tone=0.2))
    for p in out:
        p.cls = 'flesh'
    return out
