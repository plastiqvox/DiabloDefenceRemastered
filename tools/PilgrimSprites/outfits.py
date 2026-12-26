"""세 차림의 완성된 모형: 옷과 짐(figure)에 돋은 것들(horror)을 붙인다.

staff   = 지팡이 노인. 등의 혹에서 돋은 팔들이 고개를 짓누르고, 손가락 끝에 불이 붙었다
bearer  = 짐꾼. 진 관에서 나온 팔들
lantern = 앞장. 머리 뒤에 부챗살처럼 선 손들, 베일 밑으로 흘러내린 촉수
왼팔은 셋 다 촉수다.
"""
import numpy as np

import figure
import rig
from figure import BOARD, fbm, load_frame, ss, tube_part
from horror import GREY, Arm, arms, back, back_arms, dying, face, flame, flicker, hump, level, phase, skull, tentacle, turned
from rig import V, unit


def robes(outfit):
    """figure 의 차림. 작게 줄인 그림에서도 읽히도록 천의 골과 들림을 키운다."""
    plain = figure.tattered

    def deep(*a, **k):
        return plain(*a, **dict(k, ripple=k.get('ripple', 0.3) * 1.9, flare=k.get('flare', 0.7) * 1.25))
    figure.tattered = deep
    try:
        parts = figure.build(outfit)
    finally:
        figure.tattered = plain
    drop = ('beard', 'palmL', 'fingerL', 'armL', 'last', 'sash') + (('lglass',) if outfit == 'lantern' else ())
    parts = [p for p in parts if not p.name.startswith(drop)]
    for p in parts:
        p.cls = material(p)
    return parts


def material(p):
    n = p.name
    if n in ('cape', 'hood', 'cloak', 'sack') or n.startswith('sleeve'):
        return 'rag'
    if n in ('skirt', 'trunk', 'veil', 'roll') or n.startswith('rag') or p.kind == 'wax':
        return 'linen'
    if n.startswith(('arm', 'leg', 'foot')):
        return 'band'
    return {'rope': 'rope', 'wood': 'wood', 'metal': 'metal', 'flame': 'flame', 'ember': 'flame'}.get(p.kind, 'skin')


def staff():
    parts = robes('staff')
    for p in parts:                                     # 등에는 혹이 뚫고 나온 구멍
        if p.name in ('cape', 'cloak'):
            x, y = p.uvw[:, 0], p.uvw[:, 1]
            oy, rx, ry = (11.0, 7.0, 6.0) if p.name == 'cape' else (11.5, 8.0, 6.5)
            d = np.hypot((x - x.max() * 0.5) / rx, (y - oy) / ry)
            p.edge = np.minimum(p.edge, ((d - 0.72 - 0.55 * fbm(x * 0.6, y * 0.6, 77, 3)) * ry).astype(np.float32))
    return parts + back_arms() + [hump()] + tentacle()


# ---------- 짐꾼
def on_load(*a):    # 널에 붙은 자리
    def f(q):
        o, A = load_frame(q)
        return o + A @ V(*a)
    return f


def bearer():
    parts = robes('bearer')
    for p in parts:
        if p.name == 'board':                           # 널을 깊이가 있는 관으로
            flat = p.place

            def coffin(ctx):
                o, A = load_frame(ctx['q'])
                l = (flat(ctx) - o) @ A
                l[:, 1] = np.where(l[:, 1] < 0, l[:, 1] * 7.5, l[:, 1])
                return o + l @ A.T
            p.place = coffin
    for i, (x, height, z) in enumerate(((-3.9, 2.0, BOARD - 25.2), (-1.7, 6.2, BOARD - 25.2), (0.9, 1.3, BOARD - 25.2), (2.7, 4.4, BOARD - 25.2), (4.5, 0.9, BOARD - 25.4))):
        def at(ctx, i=i, x=x, height=height, z=z):      # 관 위의 초마다 불꽃
            o, A = load_frame(ctx['q'])
            s = (0.95 + 0.15 * np.sin(flicker(ctx) * 3 + i * 2)) * max(1e-3, 1 - dying(ctx, 0.30 + 0.05 * i, 0.62 + 0.05 * i))
            up = V(0, 0, 1)
            side = unit(np.cross(up, V(0.3, 1, 0)))
            return o + A @ V(x, 0, z) + unit(A @ V(0.06 * (i - 2), 0, 1)) * (height + 0.9) + up * 1.4 * s, np.stack([side * 0.8, np.cross(up, side) * 0.8, up * 2.2 * s], 1)
        parts.append(flame(f'fl{i}', at, 400 + i))
    return parts + arms([
        # 고개를 앞으로 떠미는 손들
        Arm('hL', 411, 1.10, on_load(-6, -2, 16), on_load(-13.5, 3, 17), skull(-7.9, 0.6, 1.6), face(0.10, 1, 0.05), face(0.05, 0, 1), face(1, -0.1, 0),
            (1.75, 1.6, 1.65, 1.8, 0.6), sway=0.1),
        Arm('hR', 421, 1.10, on_load(6, -2, 12), on_load(14, 5, 10), skull(7.6, 1.4, -4.6), face(-0.18, 1, 0.18), face(0.2, 0, -1), face(-1, -0.1, 0.2),
            (1.5, 1.4, 1.55, 1.7, 0.6), sway=0.1),
        # 관에서 나온 손들
        Arm('b1', 431, 1.15, on_load(-2.5, -5, 18), on_load(-7, -13, 24), on_load(-3, -16, 36), level(0.1, 0.05, 1), level(1, -0.2, 0), level(0, 1, 0),
            (0.9, 0.5, 0.6, 1.0, 0.8), spread=1.4, sway=0.7, drop=(-1, 0.5)),
        Arm('b2', 441, 1.05, on_load(3, -5, 6), on_load(10, -15, 9), on_load(17, -18, 18), level(0.5, -0.2, 1), level(1, 0.3, -0.4), level(-0.3, 1, 0),
            (1.2, 0.8, 0.9, 1.4, 0.9), spread=1.3, sway=0.7, drop=(1, 0.35)),
        Arm('b3', 451, 1.00, on_load(-3, -5, 2), on_load(-11, -14, 3), on_load(-15, -17, -8), level(-0.3, -0.2, -1), level(0.7, -1, 0.1), level(1, 0.2, -0.3),
            (0.9, 0.6, 0.75, 1.1, 0.6), drop=(-1, -0.45)),
        Arm('b4', 461, 1.00, on_load(1, -5, -8), on_load(3, -15, -7), on_load(6, -20, -14), level(0.2, -0.7, -0.8), level(1, 0.1, 0.1), level(0, -0.2, -1),
            (1.1, 0.8, 0.9, 1.3, 0.8), spread=1.1, drop=(1, -0.5)),
    ]) + tentacle()


# ---------- 앞장
def halo():
    """머리 뒤에 부챗살처럼 편 다섯 손. 손끝마다 불이 붙었다."""
    rows = []
    behind = lambda x, y, z: lambda q: q['skull'] + turned(q) @ V(0, -5.5, 1) + turned(q) @ V(x, y, z)
    for i, (angle, length, curl, drop) in enumerate((
            (-84, 23, (0.18, 0.10, 0.12, 0.22, 0.5), (-1, -0.45)),
            (-41, 28, (0.4, 0.14, 0.1, 0.5, 0.6), (-1, 0.15)),
            (-6, 31, (0.12, 0.08, 0.10, 0.16, 0.5), (-1, 0.75)),
            (41, 27.5, (0.3, 0.2, 0.12, 0.35, 0.6), (1, 0.45)),
            (76, 23.5, (0.5, 0.25, 0.3, 0.6, 0.7), (1, -0.3)))):
        s, c = np.sin(np.radians(angle)), np.cos(np.radians(angle))
        rows.append(Arm(f'b{i + 1}', 471 + i * 10, 1.10, back(0, -7, -2), behind(s * 13.5 + c * 2.5, -3.5, c * 13.0 - s * 2.5), behind(s * length, -2.5, c * length),
                        level(s, 0.12, c), level(c, 0, -s), level(0, 1, 0), curl, burn=True, spread=1.2, sway=0.35, drop=drop))
    return arms(rows)


def feelers():
    """베일 밑에서 흘러내린 가는 촉수 여섯."""
    out = []
    n = 46
    u = np.linspace(0, 1, n)
    r = np.interp(u, (0, 0.2, 0.7, 1), (1.0, 1.15, 0.75, 0.12))
    for i, length in enumerate((17, 24, 21, 27, 19, 15)):
        a = (i - 2.5) / 2.5

        def path(ctx, i=i, a=a, length=length):
            q = ctx['q']
            w = phase(ctx)
            T = turned(q)
            o = q['skull'] + q['F'] @ V(2.9 * a, 3.6 - 0.8 * abs(a), -3.5)
            curl = 3.2 * u ** 4 if i % 2 else 0
            P = o + np.stack([1.8 * a * u + 1.5 * np.sin(u * 5 + w + i * 1.7) * u, 1.5 * np.sin(u * 3.2 + i) + 2.5 * u, -length * u + curl], 1) @ T.T
            sink = np.maximum(0, r * 0.9 - P[:, 2])[:, None]                                          # 땅에 닿으면 앞으로 흘러 눕는다
            return P + sink * (V(0, 0, 1) + T @ V(0.5 * a, 0.8, 0)), r, r
        p = tube_part(f'v{i}', 'skin', n, 12, path, GREY, 521 + i, rough=0.12, freq=(0.9, 0.4))
        p.cls = 'flesh'
        out.append(p)
    return out


def lantern():
    return robes('lantern') + halo() + feelers() + tentacle()


def build(outfit):
    return {'staff': staff, 'bearer': bearer, 'lantern': lantern}[outfit]()
