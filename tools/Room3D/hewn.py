"""손으로 다듬은 돌: 이가 빠진 벽돌, 닳은 포석, 부조. 제사장(island.py)과 gothic.py 가 쓴다.

모서리와 굴곡을 진짜 면으로 짓는다. 돌이 수천 개라 블렌더의 수정자 대신 numpy 로 한 번에 셈한다.
생김새에는 이 파일의 난수(G)만 쓴다. 자리를 정하는 S.rng 를 여기서 쓰면 섬 전체의 배치가 바뀐다.
단위는 칸이고 FHD 화면에서 한 칸이 75px 안팎이다. 0.02 보다 작은 굴곡은 질감에 맡긴다.
"""
import math
import os

import numpy as np

from mathutils import Vector, geometry

from wild import bpy

G = np.random.default_rng(1227)
SCALE = 0.30            # 질감 한 장이 덮는 길이의 역수. 촘촘하면 밉맵에 뭉개져 민무늬가 된다


# ── 잡음 ─────────────────────────────────────────────────────────

_CORNER = np.array([[c & 1, c >> 1 & 1, c >> 2] for c in range(8)], dtype=np.int64)
_PRIME = np.array([73856093, 19349663, 83492791], dtype=np.int64)


def noise(p, seed=0):
    """-1~1 의 부드러운 잡음. p = (N, 3)."""
    p = np.asarray(p, dtype=np.float64)
    i = np.floor(p).astype(np.int64)
    f = p - i
    u = f * f * f * (f * (f * 6 - 15) + 10)
    k = (i[:, None] + _CORNER[None]) * _PRIME
    h = (k[..., 0] ^ k[..., 1] ^ k[..., 2] ^ (int(seed) * 1013904223)) & 0x7fffffff
    h = ((h ^ (h >> 13)) * 1274126177) & 0x7fffffff
    h = ((h ^ (h >> 16)) * 668265263) & 0x7fffffff
    w = np.where(_CORNER[None] == 1, u[:, None], 1 - u[:, None]).prod(2)
    return ((((h >> 7) & 0xffff) / 32767.5 - 1) * w).sum(1)


def skip(R, n):
    """자리를 정하는 난수를 n 번 헛뽑는다. 생김새만 바꾸고 섬의 배치는 그대로 둘 때 쓴다."""
    for _ in range(n):
        R.random()


def ramp(a, b, v):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# ── 메시 ─────────────────────────────────────────────────────────

def build(name, v, faces, uv=None, scale=SCALE, shift=None, turn=None, sharp=None, smooth=True, shade=None, front=0):
    """점과 면 배열(네모·세모 배열의 목록) → 물체. uv 가 없으면 면마다 가장 큰 법선 축으로 펼친다. sharp = 이보다 크게 꺾인 모서리(도)는 세운다.

    shade = 점마다 구운 가림에 곱하는 값(wild.py 의 pack). 새긴 홈의 바닥을 어둡게 한다. front = 앞에서부터 몇 묶음의 면을 앞(-y)에서 곧장 투영하나."""
    v = np.asarray(v, dtype=np.float32)
    faces = [np.asarray(f, dtype=np.int32) for f in (faces if isinstance(faces, (list, tuple)) else [faces]) if len(f)]
    me = bpy.data.meshes.new(name)
    me.vertices.add(len(v))
    me.vertices.foreach_set('co', v.ravel())
    size = np.concatenate([np.full(len(f), f.shape[1], dtype=np.int32) for f in faces])
    me.loops.add(int(size.sum()))
    me.loops.foreach_set('vertex_index', np.concatenate([f.ravel() for f in faces]))
    me.polygons.add(len(size))
    me.polygons.foreach_set('loop_start', np.concatenate([[0], np.cumsum(size)[:-1]]).astype(np.int32))
    me.polygons.foreach_set('use_smooth', np.full(len(size), smooth, dtype=bool))
    if uv is None:
        shift = G.uniform(0, 1, 2) if shift is None else shift
        turn = G.random() < 0.5 if turn is None else turn
        uv = np.concatenate([spread(v, f, scale, shift, turn, 1 if i < front else None) for i, f in enumerate(faces)])
    me.uv_layers.new(name='uv').data.foreach_set('uv', np.asarray(uv, dtype=np.float32).ravel())
    if shade is not None:
        me.attributes.new('shade', 'FLOAT', 'POINT').data.foreach_set('value', np.asarray(shade, dtype=np.float32))
    me.update(calc_edges=True)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return crease(ob, sharp) if sharp else ob


def solid(ob):
    """속이 찬 돌이라는 표시. 카메라를 등진 면을 내보낼 때 뺀다(wild.py 의 collect)."""
    ob['solid'] = True
    return ob


def spread(v, f, scale, shift, turn, axis=None):
    """면마다 가장 큰 법선 축으로 펼친 UV. turn 이 참이면 가로세로를 바꾼다(윗면에만 쓴다. 옆면은 빗물 자국이 세로로 흘러야 한다)."""
    c = v[f]
    n = np.cross(c[:, 2] - c[:, 0], c[:, -1] - c[:, 1])
    a = np.abs(n).argmax(1) if axis is None else np.full(len(f), axis)
    axes = np.array([[1, 2], [0, 2], [1, 0] if turn else [0, 1]])[a]
    uv = np.take_along_axis(c, axes[:, None, :].repeat(f.shape[1], 1), 2) * scale + np.asarray(shift)
    uv[..., 0] += a[:, None] * 0.37
    return uv.reshape(-1, 2)


def crease(ob, angle):
    """angle 도보다 크게 꺾인 모서리에서 음영을 끊는다."""
    me = ob.data
    n = len(me.polygons)
    nor = np.empty(n * 3, dtype=np.float32)
    me.polygons.foreach_get('normal', nor)
    nor = nor.reshape(-1, 3)
    edge = np.empty(len(me.loops), dtype=np.int32)
    me.loops.foreach_get('edge_index', edge)
    size = np.empty(n, dtype=np.int32)
    me.polygons.foreach_get('loop_total', size)
    face = np.repeat(np.arange(n), size)
    order = np.argsort(edge, kind='stable')
    e, q = edge[order], face[order]
    pair = np.flatnonzero(e[1:] == e[:-1])
    hard = np.zeros(len(me.edges), dtype=bool)
    hard[e[pair]] = (nor[q[pair]] * nor[q[pair + 1]]).sum(1) < math.cos(math.radians(angle))
    layer = me.attributes.get('sharp_edge') or me.attributes.new('sharp_edge', 'BOOLEAN', 'EDGE')
    layer.data.foreach_set('value', hard)
    me.polygons.foreach_set('use_smooth', np.ones(n, dtype=bool))
    me.update()
    return ob


# ── 벽돌 ─────────────────────────────────────────────────────────

def _marks(length, r, cell):
    """모서리 둘레는 촘촘하고 가운데는 성긴 눈금."""
    r = min(r, length * 0.3)
    mid = np.linspace(r, length - r, max(1, round((length - 2 * r) / cell)) + 1)
    return np.concatenate([[0, r * 0.38], mid, [length - r * 0.38, length]])


def chip(p, span, count, deep):
    """모서리와 귀퉁이를 비스듬한 면으로 떼어 낸다. 앞(-y)과 위(+z)에 몰린다. span = (절반 폭, 절반 깊이, 높이)."""
    w, d, h = span
    for _ in range(count):
        s = np.array([G.choice((-1, 1)), -1 if G.random() < 0.82 else 1, 1 if G.random() < 0.72 else -1], dtype=float)
        c = np.array([s[0] * w, s[1] * d, h if s[2] > 0 else 0.0])
        t = deep * G.uniform(0.45, 1.25)
        if G.random() < 0.55:           # 귀퉁이
            m = s * G.uniform(0.45, 1.0, 3)
        else:                           # 모서리의 한 토막: 떨어질수록 얕아진다
            k = int(G.integers(0, 3))
            m = s * G.uniform(0.6, 1.0, 3)
            m[k] = 0
            low, high = ((-w, w), (-d, d), (0, h))[k]
            c[k] = G.uniform(low, high)
            t = t * np.clip(1 - ((p[:, k] - c[k]) / G.uniform(0.08, 0.22)) ** 2, 0, 1)
        m = m / np.linalg.norm(m)
        over = (p - c) @ m + t * (1 + 0.45 * noise(p * 9, int(G.integers(1 << 20))))
        p = p - m * np.maximum(0, over)[:, None]
    return p


def block(w, d, h, r=0.015, cell=0.115, rough=0.0075, chips=3, deep=0.055, bulge=0.0, scale=SCALE, taper=0.0):
    """가운데 바닥이 원점인, 정으로 다듬은 돌. r = 닳은 모서리, deep = 이 빠진 깊이, bulge = 앞면이 불룩한 정도, taper = 위로 갈수록 좁아지는 몫."""
    r = min(r, min(w, d, h) * 0.24)
    lines = [_marks(q, r, cell) for q in (w, d, h)]
    nx, ny, nz = (len(q) for q in lines)
    face = []

    def side(fixed, a, b, na, nb, flip):
        """한 면의 네모들. fixed = 붙박이 축의 자리 셈."""
        i, j = (q.ravel() for q in np.meshgrid(np.arange(na - 1), np.arange(nb - 1), indexing='ij'))
        q = np.stack([fixed + a * i + b * j, fixed + a * (i + 1) + b * j, fixed + a * (i + 1) + b * (j + 1), fixed + a * i + b * (j + 1)], 1)
        face.append(q[:, ::-1] if flip else q)

    X, Y, Z = 1, nx, nx * ny
    side(0, X, Y, nx, ny, True)
    side(Z * (nz - 1), X, Y, nx, ny, False)
    side(0, X, Z, nx, nz, False)
    side(Y * (ny - 1), X, Z, nx, nz, True)
    side(0, Y, Z, ny, nz, True)
    side(X * (nx - 1), Y, Z, ny, nz, False)
    f = np.concatenate(face)
    used, f = np.unique(f, return_inverse=True)
    f = f.reshape(-1, 4)
    p = np.stack([lines[0][used % nx] - w / 2, lines[1][used // nx % ny] - d / 2, lines[2][used // Z]], 1)
    half = np.array([w / 2, d / 2])
    core = np.stack([np.clip(p[:, 0], r - half[0], half[0] - r), np.clip(p[:, 1], r - half[1], half[1] - r), np.clip(p[:, 2], r, h - r)], 1)
    n = p - core
    n /= np.maximum(1e-9, np.linalg.norm(n, axis=1, keepdims=True))
    p = core + n * r
    if bulge:
        u = (1 - (p[:, 0] / half[0]) ** 2) * (1 - (2 * p[:, 2] / h - 1) ** 2)
        p[:, 1] -= bulge * np.clip(u, 0, 1) ** 0.6 * (n[:, 1] < -0.3)
    s = G.uniform(-40, 40, 3)
    p = p + n * (rough * noise(p * 4.2 + s) + rough * 0.6 * noise(p * 11 + s))[:, None]
    p = chip(p, (w / 2, d / 2, h), chips, deep * min(1.0, min(w, h) / 0.34))
    if taper:
        p[:, :2] *= 1 - taper * p[:, 2:3] / h
    return solid(build('block', p, f, scale=scale))


# ── 포석과 디딤돌 ─────────────────────────────────────────────────

def broken(p, tries, size):
    """윤곽 p 의 귀퉁이 몇 개를 비스듬히 떨어져 나가게 한다."""
    for _ in range(tries):
        i = int(G.integers(len(p)))
        a, b = p[i - 1] - p[i], p[(i + 1) % len(p)] - p[i]
        la, lb = np.linalg.norm(a), np.linalg.norm(b)
        far = size * G.uniform(0.6, 2.6, 2)
        if G.random() < 0.45 or a @ b < -0.8 * la * lb or min(la, lb) < 0.2:
            continue
        a, b = a / la * min(far[0], la * 0.32), b / lb * min(far[1], lb * 0.32)
        p = np.concatenate([p[:i], [p[i] + a, p[i] + (a + b) * G.uniform(0.36, 0.56), p[i] + b], p[i + 1:]])
    return p


def outline(pts, step, wobble, bites, deep, corner=0.018):
    """윤곽을 고르게 다시 나누고 귀퉁이를 깨고 닳게 한다. bites = 귀퉁이를 깨 보는 횟수, deep = 깨진 크기. → (점, 안쪽 법선)"""
    p = np.asarray([(q[0], q[1]) for q in pts], dtype=float)
    nxt = np.roll(p, -1, 0)
    if ((p[:, 0] * nxt[:, 1] - nxt[:, 0] * p[:, 1]).sum()) < 0:
        p = p[::-1]
        nxt = np.roll(p, -1, 0)
    p = broken(p, bites, deep)
    nxt = np.roll(p, -1, 0)
    # 귀퉁이를 corner 만큼 둥글린다. 안으로 물린 윤곽이 서로 겹치지 않으려면 물리는 길이보다 커야 한다
    ed = np.linalg.norm(nxt - p, axis=1)
    cut = np.minimum(corner, ed * 0.26)
    out = []
    for i in range(len(p)):
        a = p[i] + (nxt[i] - p[i]) / ed[i] * cut[i]
        b = nxt[i] - (nxt[i] - p[i]) / ed[i] * cut[i]
        c = nxt[i] + (nxt[(i + 1) % len(p)] - nxt[i]) / ed[(i + 1) % len(p)] * cut[(i + 1) % len(p)]
        n = max(1, round((ed[i] - 2 * cut[i]) / step))
        out.append(a + (b - a) * np.linspace(0, 1, n + 1)[:, None])
        out.append((0.25 * b + 0.5 * nxt[i] + 0.25 * c)[None])
    p = np.concatenate(out)

    def inward(p):
        t = np.roll(p, -1, 0) - np.roll(p, 1, 0)
        t /= np.maximum(1e-9, np.linalg.norm(t, axis=1, keepdims=True))
        return np.stack([-t[:, 1], t[:, 0]], 1)

    n = inward(p)
    s = G.uniform(-40, 40, 3)
    q = np.column_stack([p, np.zeros(len(p))]) + s
    d = wobble * (0.55 + 0.75 * noise(q * 3.1) + 0.45 * noise(q * 5.5))
    p = p + n * np.maximum(0, d)[:, None]
    return p, inward(p)


def flag(pts, depth=0.16, r=0.013, step=0.095, wobble=0.008, bites=3, deep=0.030, wave=0.006, dip=None, scale=SCALE, lip=0.0):
    """위에서 본 윤곽 pts 의 돌 한 장. 윗면이 z = 0 이다. dip(x, y) = 더 닳아 내려앉은 깊이. lip = 돌 틈을 메운 흙이 바깥으로 나온 폭."""
    p, n = outline(pts, step, wobble, bites, deep, max(0.018, r * 1.45))
    m = len(p)
    mid = p.mean(0)
    size = np.linalg.norm(p - mid, axis=1).min()
    r = min(r, size * 0.25, depth * 0.45)
    ring, z, edge = [p, p, p + n * r * 0.14, p + n * r * 0.52], [-depth, -r * 1.25, -r * 0.46, -r * 0.13], [0, 0, 0, 0.3]
    side = 1
    if depth > 0.24:            # 두꺼운 돌은 옆면도 울퉁불퉁하다
        q = np.column_stack([p, np.zeros(m)]) * 2.7 + G.uniform(-40, 40, 3)
        ring.insert(1, p + n * (0.010 + 0.016 * noise(q))[:, None])
        z.insert(1, -depth * 0.52)
        edge.insert(1, 0)
        side = 2
    if lip:
        k = float(G.uniform(0, 0.010))
        ring[1:1] = [p - n * lip, p - n * lip * 0.5]
        z[1:1] = [-0.050 - k, -0.034 - k]
        edge[1:1] = [0, 0]
        side += 2
    ring.append(p + n * r * 1.15)
    z.append(0.0)
    edge.append(1.0)
    # 윗면의 속은 고른 눈금으로 채운다. 가운데 한 점으로 모으면 가림 값이 별 모양으로 번진다
    base = (len(ring) - 1) * m
    inside, top = fill(ring[-1])
    v = np.concatenate([np.column_stack([q, np.full(m, h)]) for q, h in zip(ring, z)] + [np.column_stack([inside, np.zeros(len(inside))])])
    w = np.concatenate([np.repeat(edge, m), np.ones(len(inside))])
    s = G.uniform(-40, 40, 3)
    flat = np.column_stack([v[:, :2], np.zeros(len(v))]) + s
    v[:, 2] += w * wave * (noise(flat * 2.3) + 0.45 * noise(flat * 6.5))
    chipz = np.concatenate([np.zeros(side * m), np.ones(3 * m), np.zeros(len(v) - (3 + side) * m)])
    v[:, 2] -= chipz * 0.020 * np.clip(noise(flat * 5.1 + 7) - 0.05, 0, 1)
    if dip is not None:
        v[side * m:, 2] -= dip(v[side * m:, 0], v[side * m:, 1])
    k = np.arange(m)
    j = (k + 1) % m
    f = np.concatenate([np.stack([a * m + k, a * m + j, (a + 1) * m + j, (a + 1) * m + k], 1) for a in range(len(ring) - 1)])
    return solid(build('flag', v, [f, base + top], scale=scale))


def inner(p, q, far):
    """윤곽 p 안에 있고 윤곽에서 far 보다 먼 점만 남긴다."""
    a, b = p[None], np.roll(p, -1, 0)[None]
    d = b - a
    t = np.clip(((q[:, None] - a) * d).sum(2) / np.maximum(1e-12, (d * d).sum(2)), 0, 1)
    off = np.linalg.norm(q[:, None] - a - d * t[..., None], axis=2).min(1)
    cross = ((a[..., 1] > q[:, None, 1]) != (b[..., 1] > q[:, None, 1])) & (q[:, None, 0] < a[..., 0] + d[..., 0] * (q[:, None, 1] - a[..., 1]) / np.where(np.abs(d[..., 1]) < 1e-12, 1e-12, d[..., 1]))
    return q[(cross.sum(1) % 2 == 1) & (off > far)]


def fill(p, gap=0.17):
    """윤곽 p(시계 반대) 안쪽을 세모로 채운다. → (속의 점들, 세모의 번호: 윤곽 다음에 속의 점)"""
    m = len(p)
    lo, hi = p.min(0), p.max(0)
    nx, ny = (max(1, math.ceil(q / gap)) for q in hi - lo)
    x, y = np.meshgrid((np.arange(nx) + 0.5) / nx, (np.arange(ny) + 0.5) / ny, indexing='ij')
    q = lo + (np.column_stack([x.ravel(), y.ravel()])) * (hi - lo) + G.uniform(-0.03, 0.03, (nx * ny, 2))
    # 윤곽을 따라 안쪽에 한 줄을 더 둔다. 없으면 가장자리의 어두운 가림이 긴 세모를 타고 윗면까지 번진다
    way = np.roll(p, -1, 0) - np.roll(p, 1, 0)
    way /= np.maximum(1e-9, np.linalg.norm(way, axis=1, keepdims=True))
    q = np.concatenate([inner(p, q, gap * 0.52), inner(p, p + np.column_stack([-way[:, 1], way[:, 0]]) * 0.036, 0.031)])
    every = np.concatenate([p, q])
    out = geometry.delaunay_2d_cdt([Vector(c) for c in every], [(i, (i + 1) % m) for i in range(m)], [list(range(m))], 1, 1e-7)
    # 윤곽이 제 몸과 겹친 돌은 만난 자리에 점이 더 생긴다
    at = np.array([o[0] if o else -1 for o in out[3]])
    new = np.flatnonzero(at < 0)
    at[new] = len(every) + np.arange(len(new))
    q = np.concatenate([q, np.array([out[0][i][:] for i in new]).reshape(-1, 2)])
    return q, at[np.array(out[2], dtype=np.int32).reshape(-1, 3)].astype(np.int32)


# ── 부조 ─────────────────────────────────────────────────────────

def arch(x, z, w, spring, rise):
    """뾰족 홍예의 안이 음수인 거리. 아래로는 트였다."""
    q = (rise * rise + (w / 2) ** 2) / w
    x = np.abs(x)
    return np.where(z > spring, np.hypot(x - (w / 2 - q), z - spring) - q, x - w / 2)


def foils(x, z, r, n, turn=0.0):
    """잎이 n 장인 무늬(세 잎, 네 잎)의 거리. r = 바깥까지의 크기."""
    c = r * 0.50
    a = turn + np.arange(n) * math.tau / n
    d = np.min([np.hypot(x - math.cos(q) * c, z - math.sin(q) * c) for q in a], axis=0) - r * (0.50 if n < 4 else 0.44)
    return d


def bead(d, w):
    """거리 0 을 따라 솟은 둥근 띠."""
    return np.sqrt(np.clip(1 - (d / w) ** 2, 0, 1))


def lancet(x, z, w, spring, rise, sill=0.0, line=0.020):
    """막힌 창 하나: 테와 그 안의 세 잎 홍예. 0 이 벽면, 음수가 파인 깊이(-1 까지), 양수가 솟은 테."""
    d = np.maximum(arch(x, z, w, spring, rise), sill - z)
    q = w - 3 * line
    # 세 잎 홍예의 속: 곧은 몸, 어깨의 잎 둘, 꼭대기의 잎
    s, k = spring + rise * 0.02, q * 0.29
    body = np.maximum(np.abs(x) - q * 0.36, np.maximum(sill + 2 * line - z, z - s - k * 0.4))
    side = np.hypot(np.abs(x) - q * 0.23, z - s - k * 0.45) - k * 0.95
    top = np.maximum(arch(x, z, q * 0.62, s + rise * 0.30, rise * 0.52), s + rise * 0.18 - z)
    foil = np.minimum(np.minimum(body, side), top)
    h = -0.42 * ramp(0, 0.014, -d) - 0.58 * ramp(0, 0.014, -np.maximum(foil, d + line))
    return h + 0.55 * bead(d, line)


def window(x, z, w, spring, rise, sill=0.0, line=0.020):
    """두 갈래 홍예와 네 잎 무늬가 든 큰 창 무늬."""
    d = np.maximum(arch(x, z, w, spring, rise), sill - z)
    sub, up = (w - line) / 2, (w - line) * 0.42
    u = np.abs(x) - w / 4
    low = arch(u, z, sub, spring - up * 0.15, up)
    r = min(w * 0.20, rise * 0.34)
    c = spring + up * 0.85 + r * 0.72
    ring = np.hypot(x, z - c) - r
    eye = foils(x, z - c, r * 0.92, 4, math.pi / 4)
    s = spring - up * 0.10
    cusp = np.minimum(np.abs(u) - sub * 0.30, np.hypot(np.abs(u) - sub * 0.20, z - s) - sub * 0.21)       # 갈래마다의 세 잎
    cusp = np.minimum(np.where(z < s, np.abs(u) - sub * 0.30, cusp), np.hypot(u, z - s - up * 0.42) - sub * 0.19)
    lines = np.maximum(bead(low, line * 1.25) * (z > sill), bead(ring, line * 1.25))
    thin = np.maximum(bead(np.maximum(cusp, low), line * 0.8) * (low < 0), bead(np.maximum(eye, ring), line * 0.8) * (ring < 0))
    return -ramp(0, 0.014, -d) * (1 - 0.95 * lines) * (1 - 0.55 * thin) + 0.6 * bead(d, line * 1.2)


def roundel(x, z, r, n=4, turn=math.pi / 4, line=0.018):
    """테를 두른 둥근 무늬. 안에 잎이 n 장 파였다."""
    d = np.hypot(x, z) - r
    eye = foils(x, z, r * 0.92, n, turn)
    return -0.35 * ramp(0, 0.012, -d) - 0.65 * ramp(0, 0.014, -np.maximum(eye, d + line)) + 0.6 * bead(d, line)


def ogive(w, spring, rise):
    """tablet 에 넘길 뾰족 홍예의 반폭 셈."""
    q, top = (rise * rise + (w / 2) ** 2) / w, spring + rise

    def width(v):
        z = v * top
        return np.maximum(0.012, np.where(z < spring, w / 2, w / 2 - q + np.sqrt(np.maximum(0, q * q - (z - spring) ** 2))))
    return width


def hollow(k, floor):
    """새긴 높이(-1~1)에서 홈의 바닥이 받는 빛의 몫."""
    return np.clip(1 + (1 - floor) * np.minimum(0, k), floor, 1)


def panel(w, h, field, deep=0.055, cell=0.018, scale=SCALE, wear=0.12, ground=0.0, patch=0.75):
    """앞(-y)을 보는 네모 부조. field(x, z) 가 1 이면 deep 만큼 솟고 -1 이면 그만큼 파인다. x 는 -w/2~w/2, z 는 0~h. ground = 빛을 다 받는 높이."""
    nx, nz = max(2, round(w / cell)), max(2, round(h / cell))
    x, z = np.meshgrid(np.linspace(-w / 2, w / 2, nx + 1), np.linspace(0, h, nz + 1), indexing='ij')
    x, z = x.ravel(), z.ravel()
    k = worn_field(x, z, field, wear, patch)
    v = np.column_stack([x, -deep * k, z])
    i, j = (q.ravel() for q in np.meshgrid(np.arange(nx), np.arange(nz), indexing='ij'))
    a = i * (nz + 1) + j
    return build('panel', v, np.stack([a, a + nz + 1, a + nz + 2, a + 1], 1), scale=scale, turn=False, shade=hollow(k - ground, 0.42), front=1)


def worn_field(x, z, field, wear, patch=0.75):
    """새긴 무늬를 닳게 한다: 군데군데 뭉개지고 이가 빠졌다. patch = 뭉개진 자리의 깊이(글을 새길 판은 0)."""
    s = G.uniform(-40, 40, 3)
    p = np.column_stack([x, np.zeros(len(x)), z]) + s
    rub = 1 - wear * (1 + noise(p * 2.6)) - patch * np.clip(noise(p * 3.7 + 11) - 0.42, 0, 1)
    return field(x, z) * np.clip(rub, 0, 1) + 0.05 * noise(p * 5.0)


def tablet(width, height, field, y0, y1, cell=0.024, deep=0.050, r=0.022, wear=0.14, chips=3, bite=0.09, scale=SCALE, patch=0.75):
    """앞에 무늬를 새긴 선 돌. width(v) = 바닥에서 v(0~1) 자리의 반폭, height(t) = 가로 t(-1~1) 자리의 높이. 앞면이 y0, 뒷면이 y1.

    height 가 가운데에서 솟고 width 가 끝에서 0 이면 뾰족한 묘비가 된다."""
    top = float(np.max(height(np.linspace(-1, 1, 41))))
    nx, nz = max(4, round(2 * float(width(np.array([0.3]))[0]) / cell)), max(4, round(top / cell))
    # 옆과 위의 닳은 모서리 두 줄과 뒤로 물러나는 두 줄
    t = np.linspace(-1, 1, nx + 1)
    u = np.linspace(0, 1, nz + 1)
    T, U = (q.ravel() for q in np.meshgrid(t, u, indexing='ij'))
    x, z = T * width(U), U * height(T)
    k = worn_field(x, z, field, wear, patch)
    v = np.column_stack([x, y0 - deep * k, z])
    i, j = (q.ravel() for q in np.meshgrid(np.arange(nx), np.arange(nz), indexing='ij'))
    a = i * (nz + 1) + j
    f = [np.stack([a, a + nz + 1, a + nz + 2, a + 1], 1)]
    # 가장자리를 따라 도는 띠: 오른쪽 아래 → 위 → 왼쪽 아래
    rim = np.concatenate([nx * (nz + 1) + np.arange(nz + 1), (np.arange(nx - 1, -1, -1)) * (nz + 1) + nz, np.arange(nz - 1, -1, -1)])
    edge = v[rim]
    way = np.gradient(edge[:, [0, 2]], axis=0)
    out = np.column_stack([way[:, 1], -way[:, 0]])
    out /= np.maximum(1e-9, np.linalg.norm(out, axis=1, keepdims=True))
    last, m = rim, len(rim)
    for grow, y in ((r * 0.62, y0 + r * 0.38), (r, y0 + r), (r, (y0 + y1) / 2), (r, y1 - r), (0.0, y1)):
        n = len(v)
        v = np.concatenate([v, np.column_stack([edge[:, 0] + out[:, 0] * grow, np.full(m, y), np.maximum(0, edge[:, 2] + out[:, 1] * grow)])])
        new = np.arange(n, n + m)
        f.append(np.stack([last[:-1], new[:-1], new[1:], last[1:]], 1))
        last = new
    s = G.uniform(-40, 40, 3)
    skin = np.arange(len(v)) >= (nx + 1) * (nz + 1)
    v[:, 0] += skin * 0.008 * noise(v * 6 + s)
    w = float(width(np.array([0.5]))[0])
    lift = v - [0, (y0 + y1) / 2, 0]
    v = chip(lift, (w, (y1 - y0) / 2, top), chips, bite) + [0, (y0 + y1) / 2, 0]
    dim = np.concatenate([hollow(k, 0.40), np.ones(len(v) - len(k))])
    return solid(build('tablet', v, f, scale=scale, turn=False, sharp=62, shade=dim, front=1))


# ── 띠 장식 ─────────────────────────────────────────────────────────

_ART = np.load(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'shrine_frieze.npz'))


def carved(name, u, v):
    """띠 장식의 높이(0~1). u = 무늬를 센 수, v = 아래 0 ~ 위 1. name = vine, leaf, quatrefoil, rope."""
    a = _ART[name].astype(np.float32) / 255
    h, w = a.shape
    x = (u / float(_ART[name + '_n']) % 1.0) * w
    y = np.clip((1 - v) * (h - 1), 0, h - 1.001)
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = x - i, y - j
    i, k = i % w, (i + 1) % w
    return (a[j, i] * (1 - fx) + a[j, k] * fx) * (1 - fy) + (a[j + 1, i] * (1 - fx) + a[j + 1, k] * fx) * fy


def band(name, length, height, deep=0.075, cell=0.015, scale=0.12):
    """앞(-y)을 보는 곧은 띠 장식. x 는 -length/2 ~ length/2."""
    one = height * _ART[name].shape[1] / _ART[name].shape[0] / float(_ART[name + '_n'])
    count = max(1, round(length / one))
    return panel(length, height, lambda x, z: carved(name, (x / length + 0.5) * count, z / height), deep, cell, scale, 0.05, 0.75)


def drum(name, radius, height, count, deep=0.065, sides=64, rows=12, arc=math.tau, scale=0.12):
    """둥근 몸을 두른 띠 장식. radius(v) = 아래 0 ~ 위 1 자리의 반지름, count = 무늬를 되풀이하는 수."""
    t, v = (q.ravel() for q in np.meshgrid(np.linspace(0, 1, sides + 1), np.linspace(0, 1, rows + 1), indexing='ij'))
    leaf = carved(name, t * count, v)
    r = radius(v) + deep * leaf * np.clip((1 - v) * 9, 0, 1)
    a = t * arc
    p = np.column_stack([np.cos(a) * r, np.sin(a) * r, v * height])
    i, j = (q.ravel() for q in np.meshgrid(np.arange(sides), np.arange(rows), indexing='ij'))
    k = i * (rows + 1) + j
    f = np.stack([k, k + rows + 1, k + rows + 2, k + 1], 1)
    wide = float(radius(np.array([0.5]))[0]) * arc
    uv = np.column_stack([t * wide * scale, v * height * scale]) + G.uniform(0, 1, 2)
    return build('drum', p, f, uv=uv[f.ravel()], shade=hollow(leaf - 0.7, 0.40))
