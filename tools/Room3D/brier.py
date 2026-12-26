"""숲길의 길목을 막는 울타리(BrierGate.cs): 길가 나무에서 기어 나온 뿌리와 마른 가지, 가시덤불.

blender -b --factory-startup --python-exit-code 1 -P tools/Room3D/brier.py -- <CC0 자산 폴더>

배경(forest.py)과 같은 부품과 재질, 같은 주변광 가림을 써서 숲의 일부로 보이게 한다. 재질의 색과 질감은 방 메시의 것을 이름으로 찾아 쓰므로 파일에는 이름만 적는다.
울타리는 조각(뿌리 하나, 덤불 하나)으로 나뉘고, 게임은 조각마다 땅에서 들려 솟게 움직인다. 지은 모습이 다 자란 모습이다.
지도 forest_road.json 의 앵커 bar_n → bar_n_to 를 읽는다. 앵커를 옮기면 다시 굽는다.
"""
import json
import math
import os
import random
import re
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import wild
from thicket import GREEN, STRAW, bramble, fern, tuft
from wild import Matrix, Vector, bpy, noise, smooth

SRC = sys.argv[sys.argv.index('--') + 1]
OUT = os.path.join(wild.OWN, 'r3d', 'forest_road', 'brier.bin')
MAP = os.path.join(wild.ROOT, 'src', 'DiabloDefenceRemastered', 'Data', 'maps', 'forest_road.json')
UP = Vector((0, 0, 1))
ROOT, BOUGH, STICK, MOSS, FERN, LEAF = 'wild_trunk', 'wild_bough', 'wild_stick', 'wild_face1', 'wild_fern', 'wild_leaf'

S = wild.Scene(36, 41)
R = random.Random(1)
sticks = wild.scan(os.path.join(SRC, 'model'), 'dry_branches_medium_01', 90)


def hide(obs):
    for o in obs:
        bpy.context.scene.collection.objects.unlink(o)
    return obs


BRAMBLES = hide([bramble(700 + k) for k in range(5)])
FERNS = hide([fern(800 + k, GREEN if k % 2 else STRAW) for k in range(6)])
TUFTS = hide([tuft(820 + k, GREEN[:2] + STRAW if k % 3 else STRAW) for k in range(8)])


class Gate:
    """막는 선 하나. s = 선을 따라, n = 선에서 옆으로(음수가 카메라 쪽), z = 높이."""

    def __init__(self, a, b, seed):
        self.a, self.b = Vector(a), Vector(b)
        self.length = (self.b - self.a).length
        self.along = (self.b - self.a) / self.length
        self.across = Vector((-self.along.y, self.along.x))
        if self.across.y < 0:
            self.across = -self.across
        self.seed = seed
        self.pieces = []        # (받침점, 기울 축, 시작, 걸리는 시간, 묻힌 깊이, 기운 각, 뿌리인가)
        self.heaves = []        # 흙이 들썩이는 자리 (받침점, 때)

    def at(self, s, n, z=0.0):
        p = self.a + self.along * s + self.across * n
        return Vector((p.x, p.y, z))

    def way(self, s, n, z):
        d = self.along * s + self.across * n
        return Vector((d.x, d.y, z))

    def piece(self, foot, toward, start, grow, sink, lean, root=False):
        """toward 쪽으로 뻗은 조각. 땅속에서는 그쪽 끝이 lean 만큼 숙어 있다가 들려 올라온다."""
        d = Vector((toward.x, toward.y, 0))
        axis = UP.cross(d.normalized()) if d.length > 1e-4 else Vector((1, 0, 0))
        self.pieces.append((foot, axis, start, grow, sink, lean, root))
        return len(self.pieces) - 1

    def add(self, k, part, ob):
        key = f'{part}#{self.seed}.{k}'
        S.parts.setdefault(key, []).append(ob)


def moss(path, radii, seed, low=1.0):
    """뿌리 등에 앉은 이끼. 가장자리가 껍질 밑으로 잠겨 들쭉날쭉하게 끝난다."""
    n, sides = len(path), 7
    cu, cv = GREEN[int(seed * 7) % len(GREEN)]
    v, f, uv = [], [], []
    dist = 0.0
    for i, p in enumerate(path):
        t = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
        side = t.cross(UP)
        side = side.normalized() if side.length > 1e-3 else Vector((1, 0, 0))
        top = side.cross(t)
        dist += (p - path[i - 1]).length if i else 0
        for j in range(sides):
            a = math.pi * (j / (sides - 1) - 0.5) * 1.25
            patch = noise.noise(Vector((dist * 1.7 + seed, a * 0.9, 3))) + 0.55 * noise.noise(Vector((dist * 5.5 + seed, a * 2.1, 8)))
            deep = 0.30 + 0.50 * math.cos(a) + 0.95 * patch - 0.36 * p.z / low - 0.9 * smooth(0.55, 1.0, i / (n - 1))
            r = radii[i] * 1.02 + 0.022 * max(-1.6, min(1.0, deep * 1.8)) + 0.006 * noise.noise(Vector((dist * 21, a * 6, seed)))
            v.append(p + (side * math.sin(a) + top * math.cos(a)) * r)
    for i in range(n - 1):
        for j in range(sides - 1):
            q = (i * sides + j, i * sides + j + 1, (i + 1) * sides + j + 1, (i + 1) * sides + j)
            f.append(q)
            uv += [(cu + (v[k].x + v[k].z) * 0.13 % 0.06, cv + (v[k].y - v[k].z) * 0.13 % 0.06) for k in q]
    return wild.mesh_obj('moss', v, f, uv)


def fine(path, k):
    """꺾은 길을 부드럽게 잇는다."""
    p = [path[0] * 2 - path[1]] + path + [path[-1] * 2 - path[-2]]
    out = []
    for i in range(1, len(p) - 2):
        a, b, c, d = p[i - 1:i + 3]
        for j in range(k):
            t = j / k
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out + [p[-2]]


def leaf(p, out, size):
    """뿌리나 가지에 걸린 마른 잎 한 장."""
    out = (out + UP * 0.6).normalized()
    a = out.cross(Vector((R.uniform(-1, 1), R.uniform(-1, 1), R.uniform(-0.4, 0.4)))).normalized() * size
    b = out.cross(a).normalized() * size
    c = out * size * R.uniform(0.15, 0.5)
    v = [p - a, p + b * 0.6 + c, p + a * 1.1 + c * 0.2, p - b * 0.6 + c]
    us, vs = R.random(), R.random()
    return wild.mesh_obj('leaf', v, [(0, 1, 2), (0, 2, 3)], [(us + 0.012 * (k % 2), vs + 0.012 * (k // 2)) for k in (0, 1, 2, 0, 2, 3)], smooth=False)


def root(g, path, r0, start, grow, forks, sink, lean, leaves=0, mossy=True):
    """배경 나무의 뿌리와 같은 살붙임: 밑동에서 굵고 빠르게 가늘어지며, 갈라진 잔뿌리가 땅으로 파고든다."""
    path = fine(path, 3)
    n = len(path) - 1
    rr = [r0 * (0.72 * (1 - i / n) ** 1.35 + 0.22 * (1 - i / n) + 0.045) for i in range(n + 1)]
    lob, ph = R.choice((3, 4)), R.uniform(0, 9)

    def ridge(t, a, p):
        return 1 + 0.20 * (0.5 + 0.5 * math.cos(lob * a + ph + t * 4)) ** 1.6 * (1 - t) + 0.10 * math.sin(t * 23 + ph)

    t = wild.Tubes()
    t.tube(path, rr, 10, ureps=2, vscale=0.6, lobes=ridge, rough=0.42, seed=ph, cap=False)
    k = g.piece(path[0], path[n // 2] - path[0], start, grow, sink, lean, True)
    if mossy:
        g.add(k, MOSS, moss(path, rr, ph))
    for q in range(forks):
        i = R.randint(n // 5, n * 4 // 5)
        d = (path[i + 1] - path[i]).normalized()
        out = d + Vector((R.uniform(-1, 1), R.uniform(-1, 1), R.uniform(-0.5, 0.5))) * 0.9
        length = R.uniform(0.35, 0.95)
        b = fine(wild.wander(R, path[i], out, length, 6, 0.24, (0, 0, -1.1)), 2)
        m = len(b) - 1
        r = min(rr[i] * 0.62, 0.055)
        t.tube(b, [r * (1 - j / m) ** 0.9 + 0.006 for j in range(m + 1)], 6, ureps=1, vscale=0.6, rough=0.35, seed=ph + q, cap=False)
    g.add(k, ROOT, t.obj('root'))
    for _ in range(leaves):
        i = R.randint(1, n - 2)
        if path[i].z > 0.06:
            g.add(k, LEAF, leaf(path[i] + UP * rr[i] * 0.95, Vector((R.uniform(-1, 1), R.uniform(-1, 1), 0.4)) * 0.5, R.uniform(0.045, 0.085)))
    return k


def limb(g, foot, way, length, r, start, bend=0.17):
    """땅에서 솟은 마른 가지. 배경 나무의 가지처럼 갈라질수록 가늘고 끝이 뾰족하다."""
    t = wild.Tubes()

    def grow(p, d, length, r, level):
        n = (8, 5, 4)[level]
        path = wild.wander(R, p, d, length, n, (bend, 0.25, 0.32)[level], (0, 0, (0.1, 0.1, -0.2)[level]))
        rr = [r * (1 - i / n) ** 0.85 + 0.007 for i in range(n + 1)]
        t.tube(path, rr, (7, 4, 3)[level], ureps=1, vscale=0.6, rough=0.22 if level == 0 else 0.0, seed=p.x * 3 + level, cap=False)
        if level == 2:
            return
        for _ in range((5, 2)[level]):
            i = R.randint(max(1, n // 4), n - 1)
            u = (path[i + 1] - path[i]).normalized()
            grow(path[i], (u + Vector((R.uniform(-1, 1), R.uniform(-1, 1), R.uniform(-0.35, 0.8)))).normalized(), length * R.uniform(0.34, 0.58), rr[i] * R.uniform(0.45, 0.66), level + 1)

    grow(foot, way, length, r, 0)
    k = g.piece(foot, way, start, 0.62, 0.55, R.uniform(0.35, 0.7))
    g.add(k, BOUGH, t.obj('limb'))
    return k


def plant(g, part, proto, foot, size, start, tall=1.0):
    k = g.piece(foot, Vector((R.uniform(-1, 1), R.uniform(-1, 1), 0)), start, 0.55, 0.15, R.uniform(-0.3, 0.3))
    g.add(k, part, wild.instance(proto, foot, (R.uniform(-0.18, 0.18), R.uniform(-0.18, 0.18), R.uniform(0, math.tau)), (size, size, size * tall)))
    return k


def weave(g):
    L = g.length
    # 양쪽 나무에서 길을 가로질러 기어 온 굵은 뿌리. 등이 솟았다 묻히기를 거듭하며 서로 넘나든다
    for k in range(6):
        left = k % 2 == 0
        reach = L * R.uniform(0.75, 1.05) + 0.9
        n0, high, ph = (-0.42, 0.30, 0.02, -0.16, 0.40, -0.52)[k] + R.uniform(-0.06, 0.06), (0.30, 0.62, 0.95, 0.70, 0.40, 0.16)[k], R.uniform(0, 9)
        path = []
        m = 11
        for i in range(m + 1):
            u = i / m
            s = -0.95 + reach * u
            hump = (0.55 + 0.45 * math.sin(u * 7.5 + ph)) * math.sin(math.pi * min(1, 0.10 + u * 0.95)) ** 0.7
            z = high * hump + 0.07 - 0.34 * smooth(0.82, 1.0, u) - 0.12 * (1 - smooth(0, 0.12, u))
            path.append(g.at(s if left else L - s, n0 + 0.20 * math.sin(u * 5.3 + ph * 2) + R.uniform(-0.05, 0.05), z))
        root(g, path, R.uniform(0.145, 0.200), 0.05 * k, 0.85, 5, 0.60, 0.16, 7)
        for u in (0.12, 0.35, 0.6, 0.85):
            p = path[round(u * m)]
            g.heaves.append((p, 0.05 * k + 0.30 * u))
    # 길바닥을 뚫고 휘어 오른 뿌리. 끝은 가늘어져 허공에서 꺾이거나 다시 땅을 짚는다
    for k in range(8):
        s, n, side = (k + R.uniform(0.2, 0.8)) / 8 * L, (-1 if k % 2 else 1) * R.uniform(0.05, 0.36), R.choice((-1, 1))
        top, span = R.uniform(0.75, 1.45), R.uniform(0.7, 1.35) * side
        lands = R.random() < 0.55
        path = []
        for i in range(9):
            u = i / 8
            z = -0.25 + (top + 0.25) * math.sin(math.pi * (u * 0.98 if lands else u * 0.70)) ** 0.85
            path.append(g.at(s + span * u ** 1.25, n + 0.10 * math.sin(u * 6 + k) + R.uniform(-0.05, 0.05), z) + Vector((0, 0, R.uniform(-0.04, 0.04) * (0 < i < 8))))
        start = 0.12 + 0.07 * k
        root(g, path, R.uniform(0.095, 0.150), start, 0.80, 4, 0.75, 0.75, 4)
        g.heaves.append((path[0], start))
    # 뿌리 사이로 솟은 마른 가지. 높이와 기울기가 저마다 다르다
    for k in range(7):
        s, n = (k + R.uniform(0.1, 0.9)) / 7 * L, R.uniform(0.0, 0.42)
        foot = g.at(s, n, -0.12)
        limb(g, foot, g.way(R.uniform(-0.75, 0.75), R.uniform(-0.30, 0.35), 1), R.uniform(0.95, 1.75), R.uniform(0.032, 0.058), 0.25 + 0.06 * k)
        g.heaves.append((foot, 0.25 + 0.06 * k))
    # 사이를 메우는 가시덤불. 배경의 덤불보다 빽빽하게 겹쳐 틈이 없다
    for k in range(14):
        s, n = -0.35 + (k + R.uniform(0, 1)) / 14 * (L + 0.7), R.uniform(-0.12, 0.46)
        size = R.uniform(0.85, 1.35) * (1 - 0.22 * smooth(0.0, -0.4, n) if n < 0 else 1)
        plant(g, BOUGH, R.choice(BRAMBLES), g.at(s, n, -0.03 + max(0, R.uniform(-0.3, 0.3))), size, R.uniform(0.35, 0.90), R.uniform(0.85, 1.2))
    # 발치: 부러진 가지, 고사리, 마른 풀이 앞뒤로 성겨지며 길바닥으로 이어진다
    for k in range(12):
        side = -1 if k % 3 else 1
        foot = g.at(R.uniform(-0.3, L + 0.3), side * R.uniform(0.25, 0.75), 0.0)
        plant(g, STICK, R.choice(sticks), foot, R.uniform(0.6, 1.15), R.uniform(0.4, 0.9))
    for k in range(13):
        edge = R.choice((R.uniform(-0.6, 0.6), L + R.uniform(-0.6, 0.6), R.uniform(0, L)))
        plant(g, FERN, FERNS[R.randrange(6)], g.at(edge, R.choice((-1, -1, 1)) * R.uniform(0.18, 0.50), -0.03), R.uniform(0.50, 0.92), R.uniform(0.55, 1.05))
    for k in range(16):
        plant(g, FERN, R.choice(TUFTS), g.at(R.uniform(-0.4, L + 0.4), R.choice((-1, 1)) * R.uniform(0.10, 0.62), 0.0), R.uniform(0.7, 1.25), R.uniform(0.55, 1.05))


def build_at(tx, ty):
    s = math.sqrt(0.5)
    u, v = tx - S.c, ty - S.c
    return (u - v) * s, -(u + v) * s


with open(MAP, encoding='utf-8') as f:
    text = re.sub(r'^\s*//.*$', '', f.read(), flags=re.M)
anchors = {m[0]: (float(m[1]), float(m[2])) for m in re.findall(r'"(bar_\d+(?:_to)?)":\s*\[\s*([\d.]+)\s*,\s*([\d.]+)\s*\]', text)}
names = sorted(n for n in anchors if not n.endswith('_to'))
gates = []
for i, name in enumerate(names):
    R.seed(170 + i)
    g = Gate(build_at(*anchors[name]), build_at(*anchors[name + '_to']), i)
    weave(g)
    gates.append(g)

# 땅은 그늘을 구울 때만 놓는다
S.parts['wild_floor'] = [wild.mesh_obj('floor', [(-40, -40, 0), (40, -40, 0), (40, 40, 0), (-40, 40, 0)], [(0, 1, 2, 3)], [(0, 0)] * 4)]
bpy.context.view_layer.update()
obs = [(p, wild.collect(S, p)) for p in S.parts if S.parts[p]]
wild.bake_shade(obs, 0.5, 48)
packed = {}
for key, ob in obs:
    if key != 'wild_floor':
        packed[key] = wild.pack(S, key, ob)


def game(p):
    x, y, z = S.game(p.x, p.y, p.z)
    return x, -y, z


def turned(d):
    s = math.sqrt(0.5)
    return (d.x - d.y) * s, (d.x + d.y) * s, d.z


out = bytearray(b'BRI1' + struct.pack('<i', len(gates)))
word = lambda t: struct.pack('<i', len(t.encode())) + t.encode()
for g, name in zip(gates, names):
    out += word(name) + struct.pack('<i', len(g.pieces))
    for foot, axis, start, grow, sink, lean, is_root in g.pieces:
        out += struct.pack('<11f', *game(foot), *turned(axis), start, grow, sink, lean, float(is_root))
    out += struct.pack('<i', len(g.heaves))
    for p, start in g.heaves:
        out += struct.pack('<3f', *game(p)[:2], start)
    kinds = [m for m in (ROOT, MOSS, BOUGH, STICK, FERN, LEAF) if any(k.startswith(f'{m}#{g.seed}.') for k in packed)]
    out += struct.pack('<i', len(kinds))
    tris = 0
    for m in kinds:
        runs = [(k, packed[f'{m}#{g.seed}.{k}']) for k in range(len(g.pieces)) if f'{m}#{g.seed}.{k}' in packed]
        out += word(m) + struct.pack('<i', len(runs))
        for k, (verts, idx) in runs:
            out += struct.pack('<iii', k, len(verts), len(idx)) + verts.tobytes() + idx.tobytes()
            tris += len(idx) // 3
    print(f'GATE {name} length={g.length:.2f} pieces={len(g.pieces)} tris={tris}')
with open(OUT, 'wb') as f:
    f.write(out)
print(f'EXPORT {OUT} bytes={len(out)}')
