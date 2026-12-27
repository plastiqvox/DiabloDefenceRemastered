"""절벽 위 제사장(island.py)의 고딕 석조와 덩굴 부품.

부품은 [(재질, 물체)] 를 돌려주거나 메시 하나를 돌려준다. 안의 좌표는 x = 벽을 따라, -y = 앞(뜰 쪽), z = 위.
벽보다 튀어나온 조각(몰딩, 선반, 머릿돌)은 높이 지도에서 빠지는 wild_vault 로 짓는다. 넣으면 그 아래 벽이 제 그림자에 묻힌다.
"""
import math
import random

import numpy as np

import hewn
import wild
from hewn import SCALE, block, build, skip
from wild import Matrix, Vector, bpy, noise

FLAT = 'wild_vault'     # 튀어나온 돌. 높이 지도에 들어가지 않는다


# ── 메시 ─────────────────────────────────────────────────────────

def turned(profile, sides=14, wobble=0.0, seed=0.0, scale=SCALE, relief=None, sharp=42, rough=0.0035):
    """(반지름, 높이) 윤곽을 돌려 깎는다. 크게 꺾이는 자리는 모서리가 선다. sides 가 8 이하면 모난 기둥이다.

    relief(t, z) = 둘레의 자리 t(0~1)와 높이 z 에서 더 솟는 길이. 잎을 새긴 기둥머리에 쓴다."""
    pts = [profile[0]]
    for a, b in zip(profile, profile[1:]):
        n = max(1, round(math.hypot(b[0] - a[0], b[1] - a[1]) / 0.16))
        pts += [(a[0] + (b[0] - a[0]) * k / n, a[1] + (b[1] - a[1]) * k / n) for k in range(1, n + 1)]
    r, z = np.array(pts, dtype=float).T
    wide = float(r.max())
    if sides <= 8:              # 면마다 몇 칸으로 나눠 닳은 굴곡이 앉게 한다
        a = math.tau * np.arange(sides + 1) / sides
        c = np.stack([np.cos(a), np.sin(a)], 1)
        k = np.linspace(0, 1, max(1, round(math.tau * wide / sides / 0.11)), endpoint=False)
        unit = (c[:-1, None] + (c[1:] - c[:-1])[:, None] * k[None, :, None]).reshape(-1, 2)
    else:
        a = math.tau * np.arange(sides) / sides + math.pi / 2       # 이음매는 뒤로
        unit = np.stack([np.cos(a), np.sin(a)], 1)
    m, rows = len(unit), len(r)
    j, i = np.tile(np.arange(m), rows), np.repeat(np.arange(rows), m)
    p = np.column_stack([unit[j] * r[i][:, None], z[i]])
    if wobble:
        p[:, :2] *= 1 + wobble * hewn.noise(np.column_stack([unit[j] * 1.3 + [seed, 0], z[i] * 2.1 + seed]))[:, None]
    grow = np.zeros(len(p))
    if rough and wide > 0.05:
        grow += rough * hewn.noise(p * 7 + [seed * 3.1, 5.0, seed])
    if relief is not None:
        grow += relief(j / m, z[i])
    p[:, :2] += unit[j] * grow[:, None]
    run = np.concatenate([[0], np.cumsum(np.hypot(np.diff(r), np.diff(z)))]) * scale + seed * 0.37
    reps = math.tau * wide * scale
    reps = max(1, round(reps)) if reps > 0.7 else reps
    a, b = (q.ravel() for q in np.meshgrid(np.arange(rows - 1), np.arange(m), indexing='ij'))
    k = (b + 1) % m
    faces = [np.stack([a * m + b, a * m + k, (a + 1) * m + k, (a + 1) * m + b], 1)]
    u0, u1 = b / m * reps, (b + 1) / m * reps
    uv = [np.stack([np.stack([u0, run[a]], 1), np.stack([u1, run[a]], 1), np.stack([u1, run[a + 1]], 1), np.stack([u0, run[a + 1]], 1)], 1).reshape(-1, 2)]
    if r[-1] > 1e-3:
        e = (rows - 1) * m
        p = np.concatenate([p, [[0, 0, p[e:, 2].mean()]]])
        k = np.arange(m)
        tip = np.stack([e + k, e + (k + 1) % m, np.full(m, len(p) - 1)], 1)
        faces.append(tip)
        uv.append(p[tip.ravel(), :2] * scale + seed * 0.21)
    ob = build('turned', p, faces, uv=np.concatenate(uv), sharp=sharp)
    return hewn.solid(ob) if scale == SCALE else ob


def arch_path(w, spring, rise, n=10):
    """뾰족 홍예의 안선을 오른쪽 기둥머리에서 꼭대기를 지나 왼쪽까지. (x, z, 바깥 법선 x, z). 높이는 폭의 절반 이상이어야 한다."""
    q = (rise * rise + (w / 2) ** 2) / w
    c = w / 2 - q
    end = math.asin(min(1.0, rise / q))
    right = [(c + q * math.cos(end * i / n), spring + q * math.sin(end * i / n), math.cos(end * i / n), math.sin(end * i / n)) for i in range(n)]
    return right + [(0.0, spring + rise, 0.0, 1 / max(0.35, math.sin(end)))] + [(-x, z, -a, b) for x, z, a, b in reversed(right)]


def line_path(pts, closed=False):
    """점들을 잇는 길. 나아가는 쪽의 오른편이 바깥이다."""
    out, n = [], len(pts)
    for i, p in enumerate(pts):
        dirs = []
        for a, b in ((i - 1, i), (i, i + 1)):
            if closed or (a >= 0 and b < n):
                d = Vector((pts[b % n][0] - pts[a % n][0], pts[b % n][1] - pts[a % n][1])).normalized()
                dirs.append(Vector((d.y, -d.x)))
        m = sum(dirs, Vector((0, 0))).normalized()
        k = 1 / max(0.5, m.dot(dirs[0]))
        out.append((p[0], p[1], m.x * k, m.y * k))
    return out + out[:1] if closed else out


def sweep(path, profile, shift=(0.0, 0.0), scale=SCALE, caps=True, sharp=36, ease=0.0, rough=0.0):
    """단면 [(바깥으로, y)] 을 길을 따라 민다. 단면은 안쪽 뒤에서 앞을 돌아 바깥 뒤로 간다.

    ease = 두 끝의 닳은 모서리(홍예석 사이의 이음매가 읽힌다). rough = 겉의 굴곡."""
    way, form = np.array(path, dtype=float), np.array(profile, dtype=float)
    dist = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(way[:, :2], axis=0).T))])
    if ease and dist[-1] > ease * 4:
        at = np.concatenate([[0, ease], dist[(dist > ease * 1.4) & (dist < dist[-1] - ease * 1.4)], [dist[-1] - ease, dist[-1]]])
        way = np.stack([np.interp(at, dist, way[:, k]) for k in range(4)], 1)
        dist = at
    n, m = len(way), len(form)
    ring = np.repeat(form[None], n, 0)
    if ease:
        mid = form.mean(0)
        small = 1 - min(0.3, ease * 0.9 / max(1e-6, np.ptp(form, axis=0).min()))
        ring[0] = ring[-1] = mid + (form - mid) * small
    v = np.stack([way[:, None, 0] + way[:, None, 2] * ring[..., 0], ring[..., 1], way[:, None, 1] + way[:, None, 3] * ring[..., 0]], 2).reshape(-1, 3)
    if rough:
        q = v * 6 + hewn.G.uniform(-40, 40, 3)
        v = v + rough * np.stack([hewn.noise(q), hewn.noise(q + 17), hewn.noise(q + 31)], 1)
    run = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(form, axis=0).T))]) * scale + shift[1]
    along = dist * scale + shift[0]
    i, k = (q.ravel() for q in np.meshgrid(np.arange(n - 1), np.arange(m - 1), indexing='ij'))
    faces = [np.stack([i * m + k, i * m + k + 1, (i + 1) * m + k + 1, (i + 1) * m + k], 1)]
    uv = [np.stack([np.stack([along[i], run[k]], 1), np.stack([along[i], run[k + 1]], 1), np.stack([along[i + 1], run[k + 1]], 1), np.stack([along[i + 1], run[k]], 1)], 1).reshape(-1, 2)]
    if caps:
        e = np.arange(m)
        faces.append(np.stack([e[::-1], (n - 1) * m + e]))
        flat = form * scale + np.asarray(shift)
        uv.append(np.concatenate([flat[::-1], flat]))
    return build('sweep', v, faces, uv=np.concatenate(uv), sharp=sharp)


def scallop(path, count, depth, y0, y1):
    """길 안쪽으로 내민 잎 무늬 판. 뾰족 홍예에 count = 3 이면 세 잎 홍예, 둥근 테에 4 면 네 잎 창이 된다."""
    way = np.array(path, dtype=float)
    dist = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(way[:, :2], axis=0).T))])
    n = count * 10
    at = np.linspace(0, dist[-1], n + 1)
    q = np.stack([np.interp(at, dist, way[:, k]) for k in range(4)], 1)
    cusp = 1 - np.sqrt(np.clip(1 - (2 * (np.linspace(0, count, n + 1) % 1) - 1) ** 2, 0, 1))
    row = [(0.004, y0 + 0.010, 0), (-0.004, y0 + 0.004, 0.75), (-0.008, y0 + 0.010, 1.0), (-0.008, y1, 1.0), (0.004, y1, 0)]
    v = np.stack([np.column_stack([q[:, 0] + q[:, 2] * (o - depth * cusp * w), np.full(n + 1, y), q[:, 1] + q[:, 3] * (o - depth * cusp * w)]) for o, y, w in row], 1).reshape(-1, 3)
    m = len(row)
    i, k = (a.ravel() for a in np.meshgrid(np.arange(n), np.arange(m - 1), indexing='ij'))
    return build('scallop', v, np.stack([i * m + k, (i + 1) * m + k, (i + 1) * m + k + 1, i * m + k + 1], 1), sharp=40)


def circle(x, z, r, n=28):
    """둥근 길. 바깥 법선이 밖을 본다."""
    return line_path([(x + math.cos(math.tau * i / n) * r, z + math.sin(math.tau * i / n) * r) for i in range(n)], True)


def resample(path, a, b, n):
    """길의 한 토막(길이의 비율 a~b)을 n 칸으로 다시 나눈다. 꼭대기의 꺾임은 남긴다."""
    dist = [0.0]
    for p, q in zip(path, path[1:]):
        dist.append(dist[-1] + math.hypot(q[0] - p[0], q[1] - p[1]))
    total = dist[-1]
    at = sorted({round(total * (a + (b - a) * i / n), 5) for i in range(n + 1)} | {round(d, 5) for i, d in enumerate(dist) if i == len(path) // 2 and total * a + 0.02 < d < total * b - 0.02})
    cols = np.array(path)
    return [tuple(float(np.interp(d, dist, cols[:, k])) for k in range(4)) for d in at]


def _roll(c, y, r, a, b, n, keel=0.0):
    """앞으로 불룩한 둥근 쇠시리. a~b 는 각도(270 이 앞). keel 이면 가운데에 납작한 띠가 솟는다."""
    out = []
    for i in range(n + 1):
        t = a + (b - a) * i / n
        lift = keel * r if abs(t - 270) < 13 else 0.0
        out.append((c + math.cos(math.radians(t)) * r, y + math.sin(math.radians(t)) * r - lift))
    return out


def moulding(k, back, front=0.0):
    """굵은 홍예의 단면: 둥근 쇠시리 둘과 그 사이의 홈. 작은 홍예(k 가 작을 때)는 점을 줄인다."""
    n = 14 if k > 0.7 else 8 if k > 0.36 else 5
    pts = [(0, -0.014), (0.006, -0.020), (0.044, -0.020), (0.054, -0.032)] + _roll(0.105, -0.056, 0.042, 172, 368, max(4, n - 4))
    pts += [(0.150, -0.032), (0.158, -0.022), (0.176, -0.022), (0.185, -0.034)] + _roll(0.256, -0.084, 0.066, 160, 380, n, 0.13 if n == 14 else 0.0) + [(0.327, -0.040), (0.338, -0.028)]
    return [(0, back)] + [(o * k, y * k - front) for o, y in pts] + [(0.345 * k, 0.06)]


BAR = ((-0.050, 0.050), (-0.050, -0.004), (-0.040, -0.014), (-0.024, -0.018), (-0.019, -0.040), (-0.009, -0.056), (0.009, -0.056), (0.019, -0.040), (0.024, -0.018), (0.040, -0.014), (0.050, -0.004), (0.050, 0.050), (-0.050, 0.050))


def bar(path, k=1.0, shift=(0.0, 0.0), y=0.0):
    """창살 하나."""
    return sweep(path, [(o * k, d * k + y) for o, d in BAR], shift, caps=True)


def moulded_arch(R, w, spring, rise, k=1.0, back=0.3, front=0.0, stones=9, keep=None, part=FLAT, jitter=0.008):
    """홍예석을 하나씩 얹은 홍예. keep(x, z) 가 거짓인 돌은 떨어져 나갔다."""
    path = arch_path(w, spring, rise, 24)
    items = []
    for i in range(stones):
        a, b = i / stones + 0.002, (i + 1) / stones - 0.002
        cut = resample(path, a, b, max(4, round(30 / stones)))
        mid = cut[len(cut) // 2]
        if keep and not keep(mid[0] + mid[2] * 0.17 * k, mid[1] + mid[3] * 0.17 * k):
            continue
        d = R.uniform(-jitter, jitter)
        o = sweep([(x + nx * d, z + nz * d, nx, nz) for x, z, nx, nz in cut], moulding(k, back, front + R.uniform(-jitter, jitter)), (R.random(), R.random()), ease=0.016 if stones > 1 and k > 0.4 else 0.0, rough=0.006 * min(1.0, k))
        items.append((part, o))
    return items


def torus(r, z0, z1, bulge, n=6):
    """기둥 밑동과 머리를 두르는 둥근 테. r = 안쪽 반지름."""
    mid, half = (z0 + z1) / 2, (z1 - z0) / 2
    return [(r + bulge * math.cos(math.pi * (i / n - 0.5)), mid + half * math.sin(math.pi * (i / n - 0.5))) for i in range(n + 1)]


def shaft(h, r, sides=12, joints=0.8, seed=0.0, base=True, cap=True, wobble=0.0):
    """밑동과 머리에 쇠시리를 두른 가는 기둥. joints 마다 돌 이음매가 있다. 굵은 기둥의 머리에는 잎을 새긴다."""
    b = r * 0.95
    fine = r >= 0.055
    sides = 36 if fine else max(sides, 14)
    n = 6 if fine else 4
    p = [(1.78 * r, 0), (1.78 * r, 0.26 * b), (1.60 * r, 0.32 * b)] + torus(1.56 * r, 0.34 * b, 0.78 * b, 0.20 * r, n) + [(1.38 * r, 0.86 * b), (1.32 * r, 0.96 * b)] + torus(1.25 * r, 1.02 * b, 1.34 * b, 0.14 * r, n) + [(1.10 * r, 1.42 * b), (r, 1.62 * b)] if base else [(r, 0)]
    top = h - 2.6 * b if cap else h
    z = p[-1][1] + joints * 0.6
    while z < top - 0.12:
        p += [(r, z - 0.014), (r * 0.91, z - 0.005), (r * 0.91, z + 0.005), (r, z + 0.014)]
        z += joints * (0.8 + 0.4 * abs(noise.noise(Vector((z * 3.1, seed, 0.5)))))
    relief = None
    if cap:
        low, high = top + 0.42 * b, top + 1.86 * b
        rows = 9 if fine else 4
        p += [(r, top)] + torus(1.02 * r, top + 0.04 * b, top + 0.36 * b, 0.18 * r, n)
        p += [((1.02 + 0.50 * (i / rows) ** 2.0) * r, low + (high - low) * i / rows) for i in range(rows + 1)]
        p += [(1.64 * r, high + 0.05 * b), (1.82 * r, top + 2.04 * b), (1.82 * r, top + 2.36 * b), (1.68 * r, h)]
        if fine:
            relief = lambda t, z: np.where((z > low) & (z < high), 0.46 * r * hewn.carved('leaf', t * 6, (z - low) / (high - low)) * np.clip((high - z) / (0.25 * b), 0, 1), 0.0)
    else:
        p.append((r * 0.97, h))
    return turned(p, sides, wobble, seed, relief=relief)


def crocket(r, seed=0.0):
    """지붕 테의 등줄기에 돋은 이파리 장식. 원점에서 +x 로 나와 위로 말린다."""
    t = wild.Tubes()
    path = [Vector((x * r, 0, z * r)) for x, z in ((-0.35, -0.2), (0.25, 0.15), (0.85, 0.65), (1.20, 1.35), (1.05, 2.00), (0.55, 2.15), (0.30, 1.85))]
    t.tube(path, [r * q for q in (0.55, 0.50, 0.58, 0.72, 0.66, 0.46, 0.12)], 9, lobes=lambda u, a, p: 1 + 0.26 * math.cos(3 * a + seed), seed=seed)
    return t.obj('crocket')


def finial(k, seed=0.0):
    """지붕 끝의 꽃봉오리: 줄기, 네 갈래로 벌어진 잎, 봉오리."""
    items = [turned([(0.026 * k, 0), (0.022 * k, 0.07 * k)] + [(q * k, (0.10 + z) * k) for q, z in torus(0.022, -0.012, 0.012, 0.018, 4)] + [(0.020 * k, 0.13 * k), (0.018 * k, 0.21 * k), (0.040 * k, 0.245 * k), (0.046 * k, 0.275 * k), (0.030 * k, 0.32 * k), (0.0001, 0.37 * k)], 10, seed=seed)]
    for q in range(4):
        items.append(put(crocket(0.026 * k, seed + q), math.cos(q * math.pi / 2) * 0.014 * k, math.sin(q * math.pi / 2) * 0.014 * k, 0.135 * k, q * math.pi / 2))
    return items


def put(ob, x=0.0, y=0.0, z=0.0, turn=0.0, tilt=0.0, scale=1.0):
    """물체의 메시에 옮김을 바로 새긴다. 뒤에 group 이 다시 옮길 수 있게 한다."""
    k = scale if isinstance(scale, tuple) else (scale,) * 3
    ob.data.transform(Matrix.LocRotScale(Vector((x, y, z)), wild.Euler((0, tilt, turn), 'XYZ'), Vector(k)))
    return ob


# ── 벽 ───────────────────────────────────────────────────────────

def arch_half(z, w, spring, rise):
    """그 높이에서 홍예 안의 반폭. 꼭대기 위는 0."""
    if z <= spring:
        return w / 2
    if z >= spring + rise:
        return 0.0
    q = (rise * rise + (w / 2) ** 2) / w
    return max(0.0, w / 2 - q + math.sqrt(max(0.0, q * q - (z - spring) ** 2)))


def spans(x0, x1, holes):
    """[x0, x1] 에서 구멍들을 뺀 나머지."""
    out = [(x0, x1)]
    for a, b in holes:
        out = [q for p in out for q in ((p[0], min(p[1], a)), (max(p[0], b), p[1])) if q[1] - q[0] > 0.02]
    return out


def split(R, a, b, lo=0.46, hi=0.84):
    """돌 하나의 폭이 lo~hi 가 되도록 나눈다."""
    n = max(1, round((b - a) / R.uniform(lo, hi)))
    cut = [a] + sorted(a + (b - a) * (i + R.uniform(-0.18, 0.18)) / n for i in range(1, n)) + [b]
    return list(zip(cut, cut[1:]))


def gablet(R, w, spring, rise, peak, part=FLAT, k=1.0):
    """벽감 위의 뾰족지붕 테. 안으로 휘어 오르고, 등줄기에 이파리 장식이 돋고 끝에 꽃봉오리가 선다."""
    items = []
    foot, out = spring + rise * 0.28, w / 2 + 0.085 * k
    edge = lambda t: (out * (1 - t) ** 1.28, foot + (peak - foot) * t)
    count = 4 if k < 1.2 else 6
    for side in (-1, 1):
        ends = [(side * x, z) for x, z in (edge(i / 12) for i in range(13))]
        if side < 0:
            ends = ends[::-1]
        items.append((part, bar(line_path(ends), 0.62 * k, (R.random(), R.random()), -0.055)))
        skip(R, 3)
        for i in range(count):
            x, z = edge(0.10 + 0.76 * (i + 0.35) / count)
            items.append((part, put(crocket(0.036 * k * (1 - 0.06 * i), float(hewn.G.uniform(0, 6))), side * (x + 0.016 * k), -0.060, z + 0.018 * k, math.pi if side < 0 else 0.0)))
        items.append((part, put(block(0.13 * k, 0.12 * k, 0.075 * k, r=0.012, chips=0), side * (out + 0.012 * k), -0.055, foot - 0.070 * k)))      # 테를 받는 돌
    items += [(part, put(o, 0, -0.055, peak - 0.03 * k)) for o in finial(1.15 * k, float(hewn.G.uniform(0, 6)))]
    return items


def shrine(R, w=0.56, sill=0.62, spring=1.05, rise=0.44, peak=2.02, back=0.26, table=True, k=1.0, dark='wild_core'):
    """초를 얹는 벽감. 가는 기둥, 세 잎 홍예, 이파리 돋은 지붕, 아래에 돌 시렁이 있다. → 부품들"""
    items = []
    out = [(w / 2, sill)] + [(x, z) for x, z, _, _ in arch_path(w, spring, rise, 7)] + [(-w / 2, sill)]
    v = [(x, back, z) for x, z in out]
    o = wild.mesh_obj('niche', v, [tuple(range(len(v)))], smooth=False)
    if o.data.polygons[0].normal.y > 0:
        o.data.flip_normals()
    wild.box_uv(o, SCALE, (R.random(), R.random()))
    items.append((dark, o))
    jamb = line_path([(w / 2, sill), (w / 2, spring)])
    left = line_path([(-w / 2, spring), (-w / 2, sill)])
    arch = arch_path(w, spring, rise, 14)
    items.append((FLAT, sweep(jamb[:1] + arch + left[-1:], moulding(0.42 * k, back), (R.random(), R.random()))))
    items.append((FLAT, scallop(arch, 3, w * 0.21, 0.0, 0.050)))
    for side in (-1, 1):
        items.append((FLAT, put(shaft(spring - sill + 0.05, 0.034 * k, 8, 9, R.random()), side * (w / 2 + 0.10 * k), -0.055, sill)))
    items += gablet(R, w + 0.15, spring, rise, peak, k=k)
    if table:
        wide = w + 0.42
        for z, h, d, grow in ((sill - 0.10, 0.10, 0.34, 0.0), (sill - 0.16, 0.06, 0.28, -0.05)):
            items.append((FLAT, slab_box(R, wide + grow * 2, d, h, 0, 0.05, z)))
        for side in (-1, 1):
            items.append((FLAT, slab_box(R, 0.15, 0.22, sill - 0.16, side * (wide / 2 - 0.12), 0.05, 0)))
        items.append((FLAT, slab_box(R, wide - 0.30, 0.10, sill - 0.16, 0, 0.05, 0)))
        # 시렁 아래의 막힌 홍예 셋
        a, b = wide - 0.32, sill - 0.17
        cell = a / 3
        items.append((FLAT, put(hewn.panel(a, b, lambda x, z: hewn.lancet((x + a / 2) % cell - cell / 2, z, cell * 0.82, b * 0.50, cell * 0.62, 0.05, 0.013), 0.045, 0.016), 0, -0.058, 0)))
    return items


def slab_box(R, w, d, h, x, y, z, jitter=0.006):
    """앞면이 y - d 인 네모 돌. 뒤는 벽(y)에 붙는다."""
    skip(R, 6)
    return put(block(w, d, h, r=0.022, chips=1, deep=0.06), x, y - d / 2, z)


def tracery(R, w, spring, rise, keep=None, k=1.0, y=0.0, foot=0.0, part=FLAT):
    """창 하나의 돌 창살: 두 갈래 세 잎 홍예와 그 위의 네 잎 둥근 창. keep(x, z) 가 거짓인 자리는 부러졌다."""
    items = []
    s2 = spring + rise * 0.02
    r2 = w * 0.30
    ring = min(w * 0.17, rise * 0.24)
    eye = s2 + r2 + ring * 0.92
    light = lambda side, n: [(x + side * w / 4, z, a, b) for x, z, a, b in arch_path(w / 2 - 0.02, s2, r2, n)]

    def runs(path):
        run = []
        for p in path + [None]:
            if p is not None and (keep is None or keep(p[0], p[1])):
                run.append(p)
                continue
            if len(run) > 1:
                yield run
            run = []

    for i, path in enumerate([line_path([(0, foot + (s2 + r2 * 0.35 - foot) * q / 10) for q in range(11)]), light(-1, 14), light(1, 14), circle(0, eye, ring)]):
        for run in runs(path):
            items.append((part, bar(run, (0.95 if i < 3 else 0.80) * k, (float(hewn.G.random()), float(hewn.G.random())), y)))
    for path, count, depth in ((light(-1, 14), 3, w * 0.125), (light(1, 14), 3, w * 0.125), (circle(0, eye, ring - 0.022 * k), 4, ring * 0.50)):
        if keep is None or all(keep(p[0], p[1]) for p in path):
            items.append((part, scallop([(a - c * 0.02 * k, b - d * 0.02 * k, c, d) for a, b, c, d in path] if count == 3 else path, count, depth, y - 0.020 * k, y + 0.030 * k)))
    # 배치용 난수는 예전 창살이 끊긴 수만큼 뽑는다
    old = [line_path([(0, foot), (0, s2 + r2 * 0.35)]), light(-1, 7), light(1, 7), circle(0, eye, ring, 16)]
    for q in range(4):
        a = math.tau * (q + 0.5) / 4
        c = (math.cos(a) * ring * 0.86, eye + math.sin(a) * ring * 0.86)
        old.append(line_path([(c[0] - math.cos(a) * ring * 0.45 + math.cos(a + t) * ring * 0.10, c[1] - math.sin(a) * ring * 0.45 + math.sin(a + t) * ring * 0.10) for t in (-1.2, 0, 1.2)]))
    skip(R, 2 * sum(len(list(runs(path))) for path in old))
    return items


def balusters(R, length, rise, height=0.70, deep=0.15, cell=0.37, broken=0.0, part='wild_stone', rail=True):
    """세 잎 홍예가 이어지는 난간 한 칸. x 0~length, 끝으로 가며 rise 만큼 오른다. broken 이면 갓돌이 떨어지고 키가 제각각인 문설주와 홍예 토막만 남는다."""
    n = max(1, round(length / cell))
    c = length / n
    foot, top, h, w = 0.11, height - 0.12, deep / 2, c - 0.075
    items = [(part, put(block(length - 0.006, deep + 0.09, 0.055, r=0.012, chips=1), length / 2)), (part, put(block(length - 0.006, deep + 0.045, foot - 0.045, r=0.014, chips=1), length / 2, 0, 0.050))]
    stubs = [R.uniform(0.15, 0.75) for _ in range(n + 1)] if broken else []
    skip(R, 2)
    spring = foot + (top - foot) * 0.48
    arch = arch_path(w, spring, max(top - 0.045 - spring, w / 2 + 0.001), 7)
    form = [(0.0375, h * 0.78), (0.022, h * 0.78), (0.016, h * 0.62), (0.010, h * 0.60), (0, h * 0.42), (0, -h * 0.42), (0.010, -h * 0.60), (0.016, -h * 0.62), (0.022, -h * 0.78), (0.0375, -h * 0.78)]
    g = hewn.G
    for i in range(n):
        mid = c * (i + 0.5)
        shift = (float(g.random()), float(g.random()))
        if not broken:
            items.append((part, put(sweep([(w / 2, foot, 1, 0)] + arch + [(-w / 2, foot, -1, 0)], form, shift, caps=False), mid)))
            items.append((part, put(scallop([(x - a * 0.004, z - b * 0.004, a, b) for x, z, a, b in arch], 3, w * 0.21, -h * 0.32, h * 0.30), mid)))
            edge = np.array([(x + a * 0.036, min(top, z + b * 0.036)) for x, z, a, b in arch])      # 홍예 어깨를 채우는 판
            m = len(edge)
            v = np.concatenate([np.column_stack([edge[:, 0], np.full(m, y), q]) for y in (-h * 0.62, h * 0.62) for q in (edge[:, 1], np.full(m, top))])
            a = np.arange(m - 1)
            items.append((part, put(build('spandrel', v, [np.concatenate([np.stack([a + 1, a, m + a, m + a + 1], 1), np.stack([2 * m + a, 2 * m + a + 1, 3 * m + a + 1, 3 * m + a], 1)])], smooth=False), mid)))
            continue
        for side in (-1, 1):            # 부러진 문설주에서 갈라져 나온 홍예의 밑동
            s = stubs[i + (side > 0)]
            if s < 0.36:
                continue
            far = 0 if s < 0.50 else int(1 + (s - 0.50) / 0.25 * 7)
            half = arch[:1 + far] if side > 0 else arch[len(arch) - 1 - far:]
            if s < 0.50:
                stop = foot + (spring - foot) * (0.45 + (s - 0.36) * 3.5)
                path = [(side * w / 2, foot, side, 0), (side * w / 2, stop, side, 0)]
            else:
                path = [(w / 2, foot, 1, 0)] + half if side > 0 else (half + [(-w / 2, foot, -1, 0)])[::-1]
            items.append((part, put(sweep(path if side > 0 else path[::-1], form, shift, rough=0.012), mid)))
    if broken:
        for i, s in enumerate(stubs):
            x = min(max(c * i, 0.05), length - 0.05)
            if s < 0.36:
                items.append((part, put(block(0.085, deep * 0.72, 0.05 + s * 0.22, r=0.018, chips=3, deep=0.05), x, 0, foot - 0.01)))
            if g.random() < 0.30:       # 떨어진 갓돌 토막
                items.append((FLAT, put(block(g.uniform(0.18, 0.34), 0.17, 0.11, chips=4), x, g.uniform(-0.03, 0.05), foot - 0.01, g.uniform(-0.5, 0.5), g.uniform(-0.2, 0.2))))
    if rail and not broken:
        cut = 0.0
        while cut < length - 0.05:          # 갓돌
            end = min(length, cut + R.uniform(0.55, 0.85))
            if length - end < 0.25:
                end = length
            j = R.uniform(-0.008, 0.008)
            skip(R, 2)
            items.append((FLAT, put(block(end - cut - 0.012, deep + 0.045, 0.040, r=0.010, chips=0), (cut + end) / 2, 0, top - 0.006)))
            items.append((FLAT, put(block(end - cut - 0.010, deep + 0.125, 0.098 + j, r=0.034, chips=2, deep=0.07), (cut + end) / 2, 0, top + 0.028)))
            cut = end
    tilt = Matrix.Identity(4)
    tilt[2][0] = rise / length
    for _, o in items:
        o.data.transform(tilt)
    return items


# ── 잎 ───────────────────────────────────────────────────────────

class Leaves:
    """잎을 수만 장 모아 한 메시로 만든다. tone 은 잎 그림의 가로 자리다."""

    def __init__(self, seed):
        self.rng = np.random.default_rng(seed)
        self.pos, self.tip, self.nor, self.size, self.tone = [], [], [], [], []
        self.stems = wild.Tubes()

    def add(self, pos, tip, nor, size, tone):
        self.pos.append(np.atleast_2d(pos))
        self.tip.append(np.atleast_2d(tip))
        self.nor.append(np.atleast_2d(nor))
        self.size.append(np.atleast_1d(size))
        self.tone.append(np.atleast_1d(tone))

    def strand(self, start, out, length, dense=26.0, size=0.105, spread=0.11, hug=0.05, sway=0.10, reach=0.0, down=(0, 0, -1), taper=True):
        """벽에 붙어 늘어지거나(down 이 아래) 기어오르는 덩굴 한 줄기. out = 벽이 보는 쪽, reach = 벽에서 떨어져 늘어지는 정도."""
        g = self.rng
        start, out, down = (np.asarray(p, dtype=float) for p in (start, out, down))
        out = out / np.linalg.norm(out)
        side = np.cross(out, down)
        side /= max(1e-6, np.linalg.norm(side))
        steps = max(3, int(length / 0.22))
        path, p, drift = [start + out * hug], start + out * hug, g.uniform(-1, 1) * sway
        for i in range(steps):
            drift = drift * 0.7 + g.uniform(-1, 1) * sway
            p = p + down * (length / steps) + side * drift * 0.55 + out * (reach * length / steps * math.exp(-2.2 * i / steps) + g.uniform(-0.010, 0.010))
            path.append(p)
        self.stems.tube([Vector(q) for q in path], [0.014 * (1 - 0.8 * i / steps) + 0.003 for i in range(steps + 1)], 4, seed=float(g.uniform(0, 9)))
        n = int(length * dense)
        t = np.sort(g.uniform(0, 1, n)) ** (1.25 if taper else 1.0)
        path = np.array(path)
        at = t * steps
        i = np.minimum(at.astype(int), steps - 1)
        base = path[i] + (path[i + 1] - path[i]) * (at - i)[:, None]
        thin = (1 - 0.72 * t if taper else np.ones(n))[:, None]
        base = base + side * g.normal(0, spread, (n, 1)) * thin + out * g.uniform(-0.01, 0.075, (n, 1)) * (0.4 + thin)
        tip = down * g.uniform(0.5, 1.2, (n, 1)) + side * g.normal(0, 0.75, (n, 1)) + out * g.uniform(0.05, 0.55, (n, 1))
        nor = out * g.uniform(0.6, 1.1, (n, 1)) - down * g.uniform(0.10, 0.75, (n, 1)) + side * g.normal(0, 0.35, (n, 1))
        self.add(base, tip, nor, size * g.uniform(0.62, 1.25, n) * (1 - 0.30 * t), np.clip(g.normal(0.42, 0.20, n) + 0.22 * t, 0.02, 0.98))

    def curtain(self, start, out, side, width, count, length, **kw):
        """여러 줄기가 나란히 늘어진 장막. 가운데가 길다."""
        g = self.rng
        side = np.asarray(side, dtype=float)
        for _ in range(count):
            u = g.uniform(-1, 1)
            self.strand(np.asarray(start) + side * (u * width / 2), out, length * (1 - 0.55 * u * u) * g.uniform(0.55, 1.1), **kw)

    def heap(self, center, axes, n, size=0.105, up=(0, 0, 1)):
        """덩굴이 뭉친 덩어리: 타원체 겉에 잎을 붙인다."""
        g = self.rng
        d = g.normal(0, 1, (n, 3))
        d /= np.linalg.norm(d, axis=1, keepdims=True)
        d[:, 2] = np.abs(d[:, 2]) * 0.9 + 0.05
        pos = np.asarray(center) + d * np.asarray(axes) * g.uniform(0.72, 1.06, (n, 1))
        tip = np.cross(d, g.normal(0, 1, (n, 3))) + np.array([0, 0, -0.6])
        self.add(pos, tip, d + np.asarray(up) * 0.35 + g.normal(0, 0.25, (n, 3)), size * g.uniform(0.65, 1.25, n), np.clip(g.normal(0.45, 0.20, n), 0.02, 0.98))

    def mesh(self, name='ivy'):
        """세 갈래로 갈라진 잎. 가운데가 솟아 빛을 두 쪽으로 받는다."""
        pos, tip, nor = (np.concatenate(a) for a in (self.pos, self.tip, self.nor))
        size, tone = np.concatenate(self.size)[:, None], np.concatenate(self.tone)
        nor = nor / np.linalg.norm(nor, axis=1, keepdims=True)
        tip = tip - nor * (tip * nor).sum(1, keepdims=True)
        tip /= np.maximum(1e-6, np.linalg.norm(tip, axis=1, keepdims=True))
        side = np.cross(nor, tip)
        shape = ((0.0, 0.0, 0.0), (0.50, 0.16, -0.10), (0.34, 0.52, -0.04), (0.0, 1.0, -0.12), (-0.34, 0.52, -0.04), (-0.50, 0.16, -0.10), (0.0, 0.40, 0.09))
        v = np.stack([pos + (side * a + tip * b + nor * c) * size for a, b, c in shape], 1).reshape(-1, 3)
        n = len(pos)
        fan = np.array([(k, (k + 1) % 6, 6) for k in range(6)])
        f = (fan[None] + np.arange(n)[:, None, None] * 7).reshape(-1, 3)
        shade = np.array([0.15, 0.45, 0.55, 0.85, 0.55, 0.45, 0.35])
        uv = np.stack([np.repeat(tone, 18), shade[np.tile(fan.ravel(), n)] * 0.55 + np.repeat(self.rng.uniform(0, 0.4, n), 18)], 1)
        return fast_mesh(name, v, f, uv)


def fast_mesh(name, v, f, uv):
    """삼각형 배열을 바로 메시로 만든다."""
    me = bpy.data.meshes.new(name)
    me.vertices.add(len(v))
    me.vertices.foreach_set('co', np.asarray(v, dtype=np.float32).ravel())
    me.loops.add(len(f) * 3)
    me.loops.foreach_set('vertex_index', np.asarray(f, dtype=np.int32).ravel())
    me.polygons.add(len(f))
    me.polygons.foreach_set('loop_start', np.arange(0, len(f) * 3, 3, dtype=np.int32))
    me.polygons.foreach_set('use_smooth', np.ones(len(f), dtype=bool))
    me.uv_layers.new(name='uv').data.foreach_set('uv', np.asarray(uv, dtype=np.float32).ravel())
    me.update(calc_edges=True)
    me.validate()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def sprigs(seed, height, radius, count, lean=0.0):
    """사이프러스의 잔가지: 불꽃 모양으로 곧게 선 비늘잎 다발."""
    g = np.random.default_rng(seed)
    t = g.uniform(0, 1, count) ** 0.85
    a = g.uniform(0, math.tau, count)
    lump = np.array([noise.noise(Vector((math.cos(q) * 1.4 + seed, math.sin(q) * 1.4, u * height * 0.9))) for q, u in zip(a, t)])
    r = radius * np.sin(np.pi * np.clip(t * 0.93 + 0.07, 0, 1) ** 0.62) ** 0.80 * (1 + 0.42 * lump) * g.uniform(0.72, 1.05, count)
    pos = np.stack([np.cos(a) * r + lean * t * height, np.sin(a) * r, t * height], 1)
    out = np.stack([np.cos(a), np.sin(a), np.zeros(count)], 1)
    tip = np.stack([np.zeros(count), np.zeros(count), np.ones(count)], 1) + out * g.uniform(0.05, 0.45, (count, 1)) + g.normal(0, 0.12, (count, 3))
    tip /= np.linalg.norm(tip, axis=1, keepdims=True)
    side = np.cross(out, tip)
    side /= np.linalg.norm(side, axis=1, keepdims=True)
    size = (g.uniform(0.26, 0.50, count) * (0.75 + 0.35 * (1 - t)))[:, None]
    nor = np.cross(side, tip)
    v = np.stack([pos - side * size * 0.13, pos + side * size * 0.13, pos + tip * size + nor * 0.02, pos + tip * size * 0.35 - nor * size * 0.12], 1).reshape(-1, 3)
    k = np.arange(count)[:, None, None] * 4
    f = (np.array([(0, 1, 3), (1, 2, 3), (2, 0, 3)])[None] + k).reshape(-1, 3)
    tone = np.clip(g.normal(0.30, 0.16, count) + 0.25 * lump, 0.02, 0.98)
    uv = np.stack([np.repeat(tone, 9), np.tile([0.1, 0.1, 0.4, 0.1, 0.8, 0.4, 0.8, 0.1, 0.4], count)], 1)
    return fast_mesh('sprigs', v, f, uv)


def petals(R, spots):
    """작은 흰 꽃. spots = [(x, y, z)]"""
    v, f = [], []
    for x, y, z in spots:
        n = 5
        face = Vector((R.uniform(-0.5, 0.5), R.uniform(-0.9, 0.1), 1.0)).normalized()
        a = face.cross(Vector((1, 0.1, 0))).normalized()
        b = face.cross(a)
        r, spin = R.uniform(0.030, 0.050), R.uniform(0, 6)
        c = Vector((x, y, z))
        for k in range(n):
            t = spin + math.tau * k / n
            d, s = a * math.cos(t) + b * math.sin(t), b * math.cos(t) - a * math.sin(t)
            i = len(v)
            v += [c, c + d * r * 0.6 + s * r * 0.30, c + d * r * 1.15 + face * 0.006, c + d * r * 0.6 - s * r * 0.30]
            f.append((i, i + 1, i + 2, i + 3))
    return wild.mesh_obj('petals', v, f, [(0.5, 0.5)] * (4 * len(f)), smooth=False)


def leaf_picture(path, size=128):
    """잎 그림: 가로는 색조(짙은 청록 → 풀빛 → 누렇게 뜬 잎), 세로는 밝기."""
    stops = np.array([(0.050, 0.095, 0.072), (0.085, 0.150, 0.085), (0.140, 0.205, 0.095), (0.215, 0.250, 0.110), (0.330, 0.285, 0.130)]) * 1.9
    u = np.linspace(0, len(stops) - 1, size)
    i = np.minimum(u.astype(int), len(stops) - 2)
    row = stops[i] + (stops[i + 1] - stops[i]) * (u - i)[:, None]
    light = (0.55 + 0.75 * np.linspace(1, 0, size))[:, None, None]
    wild.save_image(np.clip(row[None] * light, 0, 1).astype(np.float32), path)
