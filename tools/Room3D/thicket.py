"""숲의 덤불과 풀. 숲길(forest.py)과 길목을 막는 울타리(brier.py)가 같은 모양을 쓴다."""
import math
import random

import wild
from wild import Vector, smooth

GREEN, STRAW = ((0.19, 0.62), (0.20, 0.55), (0.75, 0.50), (0.86, 0.69)), ((0.92, 0.94), (0.60, 0.26), (0.78, 0.36), (0.14, 0.28))


def bramble(seed):
    """낮은 가시덤불."""
    rng = random.Random(seed)
    t = wild.Tubes()
    for k in range(10):
        a = math.tau * k / 10 + rng.uniform(-0.3, 0.3)
        reach, up = rng.uniform(0.45, 0.95), rng.uniform(0.45, 0.95)
        c, s = math.cos(a), math.sin(a)
        path = []
        for i in range(7):
            u = i / 6
            r = 0.08 + reach * u
            path.append(Vector((c * r, s * r, -0.05 + up * math.sin(min(1, u * 1.25) * math.pi * 0.62)))
                        + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * 0.055 * (u > 0))
        t.tube(path, [0.024 * (1 - 0.72 * i / 6) + 0.003 for i in range(7)], 3, ureps=1, cap=False)
        i = rng.randint(2, 4)
        q = wild.wander(rng, path[i], (c + rng.uniform(-1, 1), s + rng.uniform(-1, 1), 0.7), rng.uniform(0.25, 0.5), 3, 0.3)
        t.tube(q, [0.012, 0.010, 0.008, 0.004], 3, ureps=1, cap=False)
    return t.obj('bramble')


def lift_normals(o, out):
    """얇은 잎이 새까만 가시로 보이지 않게, 법선을 포기의 바깥 위쪽으로 고른다."""
    o.data.normals_split_custom_set_from_vertices([Vector((p.co.x * out, p.co.y * out, 0.55 + p.co.z * 0.3)).normalized() for p in o.data.vertices])
    return o


def fern(seed, tone):
    """늘어진 잎줄기 예닐곱."""
    rng = random.Random(seed)
    v, f, uv = [], [], []
    for k in range(7):
        a = math.tau * k / 7 + rng.uniform(-0.35, 0.35)
        length, up = rng.uniform(0.50, 0.85), rng.uniform(0.32, 0.55)
        c, s = math.cos(a), math.sin(a)
        at = lambda u: Vector((c * length * u, s * length * u, up * math.sin(min(1.0, u * 1.15) * math.pi * 0.78)))
        base = rng.choice(tone)
        for i in range(8):
            u = 0.16 + 0.80 * i / 8
            p, q = at(u), at(u + 0.085)
            wide = 0.21 * (1 - u) ** 0.65 * smooth(0.0, 0.35, u) + 0.025
            for side in (-1, 1):
                tip = q + Vector((-s * side, c * side, -0.35 * wide)) * wide + Vector((c, s, 0)) * 0.05
                m = len(v)
                v += [tuple(p), tuple(q), tuple(tip)]
                f.append((m, m + 1, m + 2) if side > 0 else (m + 1, m, m + 2))
                w = base[0] + rng.uniform(-0.02, 0.02), base[1] + rng.uniform(-0.02, 0.02)
                uv += [w, (w[0] + 0.012, w[1]), (w[0], w[1] + 0.03)]
    return lift_normals(wild.mesh_obj('fern', v, f, uv), 0.7)


def tuft(seed, tone):
    """마른 풀 한 포기."""
    rng = random.Random(seed)
    v, f, uv = [], [], []
    for k in range(13):
        a = rng.uniform(0, math.tau)
        c, s = math.cos(a), math.sin(a)
        length, out = rng.uniform(0.24, 0.52), rng.uniform(0.15, 0.75)
        r0, w = rng.uniform(0, 0.10), rng.uniform(0.010, 0.017)
        m = len(v)
        b = rng.choice(tone)
        t = b[0] + rng.uniform(-0.02, 0.02), b[1] + rng.uniform(-0.02, 0.02)
        for u, k_ in ((0.0, 1.0), (0.55, 0.8)):
            p = Vector((c * (r0 + out * length * u * u), s * (r0 + out * length * u * u), length * u - 0.02))
            v += [(p.x - s * w * k_, p.y + c * w * k_, p.z), (p.x + s * w * k_, p.y - c * w * k_, p.z)]
        v.append((c * (r0 + out * length), s * (r0 + out * length), length * (1 - 0.35 * out)))
        for tri in ((0, 1, 3), (0, 3, 2), (2, 3, 4)):
            f.append(tuple(m + i for i in tri))
            uv += [(t[0] + 0.01 * (i % 2), t[1] + 0.012 * (i // 2)) for i in tri]
    return lift_normals(wild.mesh_obj('tuft', v, f, uv), 0.5)
