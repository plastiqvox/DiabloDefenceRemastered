"""성문 앞 포석과 문턱의 돌(2026-12-27 사용자 "바닥이랑 계단부터"). forest.py 가 부른다.

전에는 절벽 바위 질감을 반듯한 판에 입혀 푸른 널빤지처럼 보였다. 이제 돌 한 장마다 석판 질감 속 석판 하나를 골라
가장자리끼리 맞춰 입힌다(gate_flag, flag_tex.py). 닳은 모서리와 이 빠진 자리가 그림과 모양에서 함께 나온다.

걷는 자리는 높이 0.03 안쪽이어야 바닥으로 읽히므로(forest.py 의 PRESS) 돌의 굴곡은 눌러 담고 명암은 누르기 전 모양의 법선으로 낸다.
바깥으로 갈수록 돌이 흙 밑으로 가라앉는다(sink). 돌을 빼서 성기게 하지 않으므로 끝에 외딴 판이 남지 않는다.
난수는 모두 여기 것만 쓴다. forest.py 의 R·Q 를 쓰면 뒤따르는 숲의 배치가 바뀐다.
"""
import math
import random

import numpy as np
from mathutils.geometry import delaunay_2d_cdt

import wild
from wild import Vector, noise, smooth

STONE = 'wild_pave'
SIDE = 1254.0
# 질감 속 석판의 네모(왼쪽, 위, 오른쪽, 아래 px). 줄눈 한가운데에서 잰다
FLAGS = ((104, 7, 498, 258), (497, 3, 718, 258), (717, 5, 1116, 317), (96, 261, 601, 529), (784, 320, 1118, 593), (227, 531, 598, 823),
         (797, 583, 1248, 801), (232, 825, 721, 1057), (941, 803, 1250, 1188), (446, 1060, 944, 1251), (2, 532, 228, 1049), (133, 1061, 445, 1251))
GATE = (1.5, 36.9)
TOP, LOW = GATE[1] - 1.75, 25.2        # 포석이 놓이는 세로 범위
FLAT = 0.012                           # 누르기 전 높이에서 흙이 덮는 선
BURY = 0.4                             # sink 를 돌 높이에 맞춘 값. 돌이 땅과 거의 나란해 조금만 가라앉아도 덮인다

# 돌 위에 얇게 고인 빗물: 가운데, 기울기, 긴 반지름, 짧은 반지름, 깊이. 석상 사이로 보이고 문 앞의 초와 문짝이 비치는 자리에 둔다
POOLS = [(1.05, 34.15, 0.08, 1.15, 0.42, 0.028), (1.85, 30.40, 0.30, 0.85, 0.34, 0.020)]

CELL = 0.03
X0, Y0, NX, NY = GATE[0] - 6.0, LOW - 0.8, 400, 372


def wave(x, y, f, key):
    return noise.noise(Vector((x * f, y * f, key)))


def sink(x, y):
    """돌이 흙에 묻힌 깊이. 0.1 이면 돌등까지 덮인다."""
    half = 2.1 + 2.1 * smooth(26.5, 33.2, y)
    side = abs(x - GATE[0]) / half + 0.20 * wave(x, y, 0.55, 3) + 0.10 * wave(x, y, 1.9, 5)
    far = y + 1.1 * wave(x, y, 0.45, 9) + 0.35 * wave(x, y, 1.7, 11)
    pit = 0.075 * smooth(0.22, 0.55, wave(x + 30, y, 0.62, 13)) * (1 - 0.7 * smooth(32.5, 34.5, y))
    return 0.17 * smooth(0.74, 1.16, side) + 0.17 * (1 - smooth(25.9, 30.2, far)) + pit


def inner(poly, pts):
    """다각형 변까지의 거리(안이 양수)."""
    a, b = poly, np.roll(poly, -1, 0)
    ab = b - a
    ap = pts[:, None] - a[None]
    t = np.clip((ap * ab).sum(2) / np.maximum(1e-9, (ab * ab).sum(1)), 0, 1)
    d = np.sqrt(((ap - ab[None] * t[..., None]) ** 2).sum(2)).min(1)
    up = (a[None, :, 1] > pts[:, None, 1]) != (b[None, :, 1] > pts[:, None, 1])
    dy = np.where(np.abs(ab[:, 1]) < 1e-9, 1e-9, ab[:, 1])
    cross = pts[:, None, 0] < a[None, :, 0] + (pts[:, None, 1] - a[None, :, 1]) * ab[:, 0] / dy
    return np.where((up & cross).sum(1) % 2 == 1, d, -d)


def rag(rng, pts, amp=0.012, step=0.085):
    """변을 잘게 나눠 들쭉날쭉하게 하고 모서리를 둥글린다."""
    key, out = rng.uniform(0, 90), []
    for i, p in enumerate(pts):
        q = pts[(i + 1) % len(pts)]
        dx, dy = q[0] - p[0], q[1] - p[1]
        L = math.hypot(dx, dy)
        n = max(1, round(L / step))
        for k in range(n):
            t = k / n
            x, y = p[0] + dx * t, p[1] + dy * t
            off = amp * (wave(x, y, 3.1, key) + 0.8 * wave(x, y, 9.0, key + 4)) - amp * 3.4 * max(0.0, wave(x, y, 2.3, key + 8) - 0.34)
            out.append((x - dy / L * off * -1, y + dx / L * off * -1))
    a = np.array(out)
    return 0.25 * np.roll(a, 1, 0) + 0.5 * a + 0.25 * np.roll(a, -1, 0)


def nick(rng, quad, chance, size):
    """모서리 몇을 깨뜨린다."""
    out = []
    for i, p in enumerate(quad):
        if rng.random() >= chance:
            out.append(p)
            continue
        a, b = quad[i - 1], quad[(i + 1) % len(quad)]
        for q, s in ((a, rng.uniform(*size)), (b, rng.uniform(*size))):
            L = math.dist(p, q)
            k = min(0.45, s / L)
            out.append((p[0] + (q[0] - p[0]) * k, p[1] + (q[1] - p[1]) * k))
    return out


def split(rng, q):
    """네모 돌을 깨진 금 따라 둘로 나눈다. q = 왼아래, 오른아래, 오른위, 왼위."""
    s, t = rng.uniform(0.25, 0.75), rng.uniform(0.25, 0.75)
    at = lambda a, b, k: (a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k)
    lo, hi = at(q[0], q[1], s), at(q[3], q[2], t)
    mid = [at(lo, hi, k) for k in (0.3, 0.62)]
    line = [lo] + [(x + rng.uniform(-0.07, 0.07), y) for x, y in mid] + [hi]
    g = rng.uniform(0.010, 0.018)
    return [[q[0]] + [(x - g, y) for x, y in line] + [q[3]], [(x + g, y) for x, y in line[:1]] + [q[1], q[2]] + [(x + g, y) for x, y in line[:0:-1]]]


class Slab:
    """돌 한 장. box = 질감의 석판에 맞출 네모(가운데 x, y, 너비, 깊이)."""

    def __init__(self, rng, outline, box, flag, turn, lean=0.007):
        self.line, self.box, self.flag, self.turn = outline, box, flag, turn
        self.key = rng.uniform(0, 90)
        self.tilt = rng.gauss(0, lean), rng.gauss(0, lean)
        self.lift = rng.uniform(-0.004, 0.004)
        self.tone = rng.uniform(0.80, 1.0)

    def uv(self, p):
        x, y, w, d = self.box
        s, t = (p[:, 0] - x) / w + 0.5, (p[:, 1] - y) / d + 0.5
        if self.turn == 1:
            s, t = 1 - s, 1 - t
        elif self.turn == 2:
            s, t = t, 1 - s
        elif self.turn == 3:
            s, t = 1 - t, s
        x0, y0, x1, y1 = self.flag
        return np.stack([(x0 + s * (x1 - x0)) / SIDE, 1 - (y1 - t * (y1 - y0)) / SIDE], 1)

    def rise(self, p, d):
        """누르기 전 돌등의 높이. d = 가장자리까지의 거리."""
        # 발에 닳아 땅과 나란하다. 솟아 보이면 안 된다(사용자 "너무 튀어 나왔는데"). 모서리의 굴곡은 질감의 법선이 맡는다
        k = np.clip(d / 0.034, 0, 1)
        z = 0.030 * (1 - (1 - k) ** 2.0) + self.lift + (p[:, 0] - self.box[0]) * self.tilt[0] + (p[:, 1] - self.box[1]) * self.tilt[1]
        return z + np.array([0.007 * wave(x, y, 1.7, self.key) + 0.004 * wave(x, y, 5.5, self.key + 6) for x, y in p])

    def net(self, rings, gap, rng):
        """윤곽과 안쪽 고리, 가운데 점을 이은 삼각형. (점, 변까지의 거리, 삼각형)"""
        line = self.line
        n = len(line)
        side = np.roll(line, -1, 0) - np.roll(line, 1, 0)
        into = np.stack([-side[:, 1], side[:, 0]], 1) / np.maximum(1e-9, np.linalg.norm(side, axis=1))[:, None]
        pts = [line]
        for k in rings:
            q = line + into * k
            pts.append(q[inner(line, q) > k * 0.86])
        lo, hi = line.min(0), line.max(0)
        grid = np.array([(x + rng.uniform(-0.03, 0.03), y + rng.uniform(-0.03, 0.03)) for x in np.arange(lo[0], hi[0], gap) for y in np.arange(lo[1], hi[1], gap)])
        pts.append(grid[inner(line, grid) > rings[-1] + gap * 0.45])
        pts = np.concatenate(pts)
        got = delaunay_2d_cdt([Vector(p) for p in pts.tolist()], [(i, (i + 1) % n) for i in range(n)], [], 1, 1e-5)
        p = np.array([tuple(v) for v in got[0]])
        d = np.maximum(0, inner(line, p))
        d[[i for i, src in enumerate(got[3]) if src and min(src) < n]] = 0
        return p, d, got[2]


def choose(rng, w, d, last):
    """돌의 비례에 가까운 질감 석판과 놓는 방향."""
    best = []
    for k, (x0, y0, x1, y1) in enumerate(FLAGS):
        a = (x1 - x0) / (y1 - y0)
        for turn, r in ((0, a), (1, a), (2, 1 / a), (3, 1 / a)):
            best.append((abs(math.log(w / d / r)) + (0.6 if k in last else 0) + rng.uniform(0, 0.28), k, turn))
    _, k, turn = min(best)
    last.append(k)
    del last[:-5]
    return FLAGS[k], turn


def lay():
    """포석을 줄 맞춰 깐다. 줄마다 깊이가 다르고 세로 줄눈은 윗줄과 어긋난다."""
    rng, out, last, before = random.Random(1227), [], [], []
    y, row = TOP, 0
    sway = lambda x, r: 0.075 * wave(x, r * 7.3, 0.7, 21)
    while y > LOW:
        d = rng.uniform(0.78, 1.22)
        x, joints = GATE[0] - 5.4 + rng.uniform(0, 0.9), []
        cut = (x, x)
        while x < GATE[0] + 5.4:
            w = rng.uniform(0.85, 1.85)
            if any(abs(x + w - j) < 0.17 for j in before):
                w += 0.27
            x += w
            joints.append(x)
            end = x + rng.uniform(-0.045, 0.045), x + rng.uniform(-0.045, 0.045)       # (위, 아래)
            g = rng.uniform(0.005, 0.013)
            quad = [(cut[1] + g, y - d + sway(cut[1], row + 1) + g), (end[1] - g, y - d + sway(end[1], row + 1) + g),
                    (end[0] - g, y + sway(end[0], row) - g), (cut[0] + g, y + sway(cut[0], row) - g)]
            cut = end
            box = (x - w / 2, y - d / 2, w, d)
            flag, turn = choose(rng, w, d, last)
            whole = [quad]
            roll = rng.random()
            if roll < 0.20:
                whole = split(rng, quad)
            elif roll < 0.36 and d > 0.98 and w < 1.35:       # 큰 돌 자리에 작은 돌 둘
                k = rng.uniform(0.42, 0.58)
                a, b = ((quad[i][0] + (quad[j][0] - quad[i][0]) * k, quad[i][1] + (quad[j][1] - quad[i][1]) * k) for i, j in ((0, 3), (1, 2)))
                whole = [[quad[0], quad[1], (b[0], b[1] - g), (a[0], a[1] - g)], [(a[0], a[1] + g), (b[0], b[1] + g), quad[2], quad[3]]]
            for piece in whole:
                line = rag(rng, nick(rng, piece, 0.26, (0.07, 0.24)))
                if min(sink(*p) for p in line) > 0.10:
                    continue
                out.append(Slab(rng, line, box, flag, turn))
        before = joints
        y -= d
        row += 1
    return out


SLABS = lay()


def field():
    """포석 자리의 높이 그림(누르기 전, 흙이 덮는 선이 0)과 덮인 정도."""
    top, cover = np.full((NY, NX), -0.05), np.zeros((NY, NX))
    for s in SLABS:
        lo, hi = s.line.min(0), s.line.max(0)
        i0, i1 = max(0, int((lo[0] - X0) / CELL)), min(NX, int((hi[0] - X0) / CELL) + 2)
        j0, j1 = max(0, int((lo[1] - Y0) / CELL)), min(NY, int((hi[1] - Y0) / CELL) + 2)
        xs, ys = np.meshgrid(X0 + (np.arange(i0, i1) + 0.5) * CELL, Y0 + (np.arange(j0, j1) + 0.5) * CELL)
        p = np.stack([xs.ravel(), ys.ravel()], 1)
        d = inner(s.line, p)
        z = np.where(d > 0, s.rise(p, np.maximum(d, 0)) - BURY * np.array([sink(*q) for q in p]) - FLAT, -0.05).reshape(xs.shape)
        top[j0:j1, i0:i1] = np.maximum(top[j0:j1, i0:i1], z)
        cover[j0:j1, i0:i1] = np.maximum(cover[j0:j1, i0:i1], (d.reshape(xs.shape) > 0) & (z > 0.004))
    return top, wild.gauss(cover.astype(np.float32), 2.0)


HIGH, COVER = field()


def look(grid, x, y):
    i, j = int((x - X0) / CELL), int((y - Y0) / CELL)
    return float(grid[j, i]) if 0 <= i < NX and 0 <= j < NY else float(grid.min())


def depth(p, x, y):
    """돌 위에 고인 물의 깊이(forest.py 의 depth 와 같은 뜻). 줄눈이 깊고 돌등은 얕아 물가가 돌의 윤곽을 따라 끊긴다."""
    dx, dy = x - p[0], y - p[1]
    if math.hypot(dx, dy) > 2.4 or y > TOP - 0.05:
        return -0.06
    c, s = math.cos(p[2]), math.sin(p[2])
    far = math.hypot((dx * c + dy * s) / p[3], (dy * c - dx * s) / p[4]) + 0.30 * wave(x, y, 1.2, 61) + 0.14 * wave(x, y, 3.3, 62)
    if far > 1.7:
        return -0.06
    return max(-0.06, p[5] * (1 - far * far) - 0.42 * (max(-0.022, look(HIGH, x, y)) - 0.014))


def press(z):
    return 0.026 * np.tanh(z / 0.030)


def raise_mesh(name, p, tris, full, flat, uv, shade=None):
    """누르기 전 높이(full)에서 법선을 얻은 뒤 flat 으로 내려앉힌다. shade 는 wild.py 의 pack 이 읽는다."""
    o = wild.mesh_obj(name, np.column_stack([p, full]).tolist(), tris, uv[[i for t in tris for i in t]])
    me = o.data
    if flat is not full:
        nor = np.empty(len(p) * 3, dtype=np.float32)
        me.vertices.foreach_get('normal', nor)
        me.vertices.foreach_set('co', np.column_stack([p, flat]).astype(np.float32).ravel())
        me.update()
        me.normals_split_custom_set_from_vertices(nor.reshape(-1, 3).tolist())
    if shade is not None:
        me.attributes.new('shade', 'FLOAT', 'POINT').data.foreach_set('value', shade.astype(np.float32))
    return o


def pave(S, ground):
    """포석과 그 밑의 흙."""
    rng, count = random.Random(4), 0
    for s in SLABS:
        p, d, tris = s.net((0.016, 0.038, 0.075), 0.11, rng)
        full = s.rise(p, d) - BURY * np.array([sink(*q) for q in p]) - FLAT
        # 줄눈에 닿는 모서리와 흙이 덮어 가는 자리는 어둡다. 흙에 묻힌 점은 구운 가림이 0 이라 음수로 넘겨 그 값을 쓰지 않게 한다
        dim = s.tone * (0.50 + 0.50 * np.clip(d / 0.045, 0, 1)) * (0.66 + 0.34 * np.clip((full + 0.006) / 0.020, 0, 1))
        S.add(STONE, raise_mesh('flag', p, tris, full, press(full), s.uv(p), np.where(press(full) < 0.008, -dim, dim)))
        count += len(tris)
    # 줄눈의 흙: 땅과 같은 재질을 돌 둘레에 한 겹 더 깐다. 가장자리는 땅 밑으로 잠긴다
    gap, v, uv, dim, at, f = 0.075, [], [], [], {}, []
    nx, ny = int(11.0 / gap), int((TOP + 0.3 - LOW) / gap)
    for j in range(ny + 1):
        for i in range(nx + 1):
            x, y = GATE[0] - 5.5 + i * gap, LOW + j * gap
            deep = sink(x, y)
            if deep > 0.19:
                continue
            m = 1 - smooth(0.095, 0.165, deep)
            z, soil, wet, _ = ground(x, y)
            at[i, j] = len(v)
            v.append((x, y, z + 0.006 * m - 0.012 * (1 - m) + 0.0025 * wave(x, y, 4.0, 33)))
            bare = m * (1 - smooth(0.03, 0.13, deep + 0.05 * wave(x, y, 2.4, 35)))      # 낙엽 땅으로 서서히 넘어간다
            uv.append((soil + (0.98 - soil) * bare, wet + (0.60 - wet) * m))
            dim.append(-(1 - 0.78 * look(COVER, x, y) * m))
    for (i, j) in at:
        q = [at.get(k) for k in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))]
        if None not in q:
            f.append(tuple(q))
    bed = wild.mesh_obj('bed', v, f, np.array(uv)[[i for t in f for i in t]])
    bed.data.attributes.new('shade', 'FLOAT', 'POINT').data.foreach_set('value', np.array(dim, dtype=np.float32))
    S.add('wild_ground', bed)
    print(f'PAVE slabs={len(SLABS)} tris={count} bed={len(f) * 2}')


# 문턱: 너비, 앞, 뒤, 윗면 높이. 자리와 높이는 초와 순례자가 놓인 예전 그대로다
STEPS = ((6.0, -1.72, -1.10, 0.085), (4.9, -1.12, -0.56, 0.175), (4.9, -0.58, 0.05, 0.180))


def steps():
    """문턱의 돌들(성문 자리가 원점). 앞 모서리가 닳고, 드나든 가운데가 패였다."""
    rng, last, out = random.Random(36), [], []
    for w, y0, y1, z1 in STEPS:
        x, cut = -w / 2 + rng.uniform(-0.12, 0.05), None
        while x < w / 2 - 0.25:
            b = min(rng.uniform(0.80, 1.45), w / 2 - x + 0.10)
            if w / 2 - x - b < 0.45:
                b = w / 2 - x + rng.uniform(0.0, 0.12)
            g, slip = 0.010, rng.uniform(-0.022, 0.022)
            quad = [(x + g, y0 + slip), (x + b - g, y0 + slip + rng.uniform(-0.015, 0.015)), (x + b - g, y1), (x + g, y1)]
            box = (x + b / 2, (y0 + y1) / 2 + slip, b, y1 - y0)
            flag, turn = choose(rng, b, y1 - y0, last)
            pieces = split(rng, quad) if b > 0.95 and rng.random() < 0.34 else [quad]
            drop = [0.0] if len(pieces) == 1 else [0.0, rng.uniform(0.004, 0.014)]
            for piece, low in zip(pieces, drop):
                s = Slab(rng, rag(rng, nick(rng, piece, 0.30, (0.05, 0.15)), 0.010), box, flag, turn, 0.010)
                p, d, tris = s.net((0.006, 0.018, 0.040, 0.08), 0.11, rng)
                edge = np.interp(d, (0, 0.005, 0.018, 0.040, 0.08), (-0.30, -0.020, -0.004, 0.0, 0.0))
                worn = -0.016 * np.exp(-(p[:, 0] / 1.15) ** 2) * np.clip(1.2 - (p[:, 1] - y0) / 0.6, 0.25, 1)
                bump = np.array([0.0040 * wave(a, c, 1.9, s.key) + 0.0025 * wave(a, c, 6.5, s.key + 5) for a, c in p])
                z = z1 + edge - low + worn + bump + (p[:, 0] - box[0]) * s.tilt[0]
                dim = s.tone * (0.62 + 0.38 * np.clip(d / 0.045, 0, 1))
                out.append((STONE, raise_mesh('step', p, tris, z, z, s.uv(p), dim)))
            x += b
    return out


def dress(S, greens, crumbs):
    """돌 틈의 이끼와 돌 위에 앉은 낙엽. greens = 이끼 질감 자리들."""
    rng = random.Random(58)
    moss = lambda: rng.choice(greens)
    spots = []
    for _ in range(9000):
        if len(spots) >= 95:
            break
        x, y = rng.uniform(GATE[0] - 4.6, GATE[0] + 4.6), rng.uniform(27.0, TOP - 0.03)
        # 줄눈 위이면서 사람이 덜 밟는 바깥쪽과 문턱 밑
        if look(HIGH, x, y) > -0.008 or not 0.25 < look(COVER, x, y) < 0.86 or sink(x, y) > 0.10:
            continue
        out = max(smooth(0.9, 3.2, abs(x - GATE[0])), smooth(TOP - 0.45, TOP - 0.05, y))
        if rng.random() < 0.10 + 0.90 * out and wave(x, y, 0.8, 71) > -0.12 and all(math.dist((x, y), q) > 0.085 for q in spots):
            spots.append((x, y))
    v, f, uv = [], [], []
    for x, y in spots:
        r, (cu, cv), n, o = rng.uniform(0.030, 0.075), moss(), 9, len(v)
        v.append((x, y, 0.0275))
        key = rng.uniform(0, 90)
        for ring, z in ((0.55, 0.0235), (1.0, 0.004)):
            for i in range(n):
                a = math.tau * i / n
                q = r * ring * (1 + 0.55 * noise.noise(Vector((math.cos(a) * 1.4 + key, math.sin(a) * 1.4, 0))))
                v.append((x + math.cos(a) * q * 1.25, y + math.sin(a) * q, z))
        new = [(o, o + 1 + i, o + 1 + (i + 1) % n) for i in range(n)] + [(o + 1 + i, o + 1 + n + i, o + 1 + n + (i + 1) % n, o + 1 + (i + 1) % n) for i in range(n)]
        f += new
        uv += [(cu + (v[q][0] - x) * 0.16, cv + (v[q][1] - y) * 0.16) for face in new for q in face]
    S.add('wild_face1', wild.mesh_obj('seam', v, f, uv))

    v, f, uv, n = [], [], [], 0
    while n < crumbs:
        x, y = rng.uniform(GATE[0] - 4.4, GATE[0] + 4.4), rng.uniform(26.8, GATE[1] - 0.62)
        step = next((z for w, y0, y1, z in STEPS[1::-1] if y0 + 0.05 < y - GATE[1] < y1 + 0.03 and abs(x - GATE[0]) < w / 2 - 0.1), None)
        if step is None:
            if y > TOP - 0.02 or look(HIGH, x, y) < -0.01 and rng.random() < 0.4:
                continue
            # 줄눈과 문턱 밑에 모인다
            want = 0.16 + 0.65 * (1 - min(1, look(COVER, x, y))) + 0.6 * smooth(TOP - 0.55, TOP - 0.1, y)
            base, roof = max(0.004, press(look(HIGH, x, y))) + 0.003, 0.0292
        else:
            want, base, roof = 0.30 + 0.5 * smooth(0.8, 2.6, abs(x - GATE[0])), step + 0.006, 9.0
        if rng.random() > want * (0.7 + 0.8 * wave(x, y, 0.9, 77)):
            continue
        size, a, curl, o = rng.uniform(0.045, 0.088), rng.uniform(0, math.tau), rng.uniform(0.15, 0.5), len(v)
        c, s = math.cos(a) * size, math.sin(a) * size
        us, vs = rng.random(), rng.random()
        for lx, ly, up in ((0, -1, 0), (0.60, -0.05, 1), (0, 1.1, 0.2), (-0.60, -0.05, 1)):
            v.append((x + lx * c - ly * s, y + lx * s + ly * c, min(roof, base + up * curl * size)))
        f += [(o, o + 1, o + 2), (o, o + 2, o + 3)]
        uv += [(us + 0.012 * (k % 2), vs + 0.012 * (k // 2)) for t in ((0, 1, 2), (0, 2, 3)) for k in t]
        n += 1
    S.add('wild_leaf', wild.mesh_obj('fallen', v, f, uv, smooth=False))
