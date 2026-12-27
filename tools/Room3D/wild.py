"""벽 없는 바깥 배경(숲·섬)의 공통 부품과 내보내기.

지을 때의 좌표: x = 화면 오른쪽, y = 화면 위쪽(카메라에서 멀어짐), z = 위. 단위 = 하위 칸, 원점 = 맵 한가운데.
내보낼 때 45° 돌려 게임 좌표(X = Tx, Y = -Ty)로 옮긴다. 화면에서 x 1 = 45.3px, y 1 = 22.6px, z 1 = 39.2px 이다.

재질 이름이 게임의 규칙을 정한다(RoomMesh.cs).
  wild_*  : 바깥용 셰이더. 재질 색의 w 는 채도, 거칠기는 그대로 쓴다. 접선 w 의 절댓값은 주변광 가림이다.
  wild_ground : 두 질감(낙엽|흙)을 정점 UV.x 로 섞는다. 질감 좌표는 칸 좌표에서 나온다.
  glow_*  : 빛을 곱한 뒤 더해 그리는 스스로 빛나는 면.
"""
import json
import math
import os
import random
import struct

import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector, noise

import roompack

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
OWN = os.path.join(ROOT, 'src', 'DiabloDefenceRemastered', 'OwnAssets')


class Mat:
    def __init__(self, diff='', nor='', color=(1, 1, 1), sat=1.0, rough=0.8):
        self.diff, self.nor, self.color, self.sat, self.rough = diff, nor, color, sat, rough


class Scene:
    """재질 이름마다 물체를 모은다."""

    def __init__(self, size, seed):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        self.n = size * 2
        self.c = (self.n - 1) / 2
        self.mats = {}
        self.parts = {}
        self.rng = random.Random(seed)
        self.walk = []      # 막는 원: (x, y, 반지름, 투사체도 막나)
        self.lamps = []
        self.fires = []     # 화로의 불길: {'at': (x, y, 숯 높이), 'size': 크기, 'haze': 아지랑이 배율(없으면 1)}
        self.candles = []   # 초의 심지: (x, y, z) 또는 (x, y, z, 빛 배율). 배율 0 이면 불꽃만 그린다
        self.normals = {}   # 재질마다 모서리 법선(collect 가 채운다)
        self.shades = {}    # 재질마다 따로 정한 가림(collect 가 채운다)
        self.trim = False   # 카메라가 볼 수 없는 돌의 면을 내보내지 않는다. solid 표시가 있는 물체만 본다. 판과 잎은 그대로 둔다
        self.grime = None   # (점, 점의 법선, 모서리→점) → 모서리마다 가림에 곱할 때의 짙기. 여러 물체에 걸친 넓은 얼룩을 만든다
        self.hidden = []    # 내보내지 않는 면. 가림을 구울 때만 빛을 막는다
        self.solids = {}    # 재질마다, 속이 찬 돌의 세모인가(collect 가 채운다)

    def mat(self, name, **kw):
        self.mats[name] = Mat(**kw)
        self.parts.setdefault(name, [])
        return name

    def add(self, part, obj):
        self.parts[part].append(obj)
        return obj

    def block(self, x, y, r, shots=False):
        self.walk.append((x, y, r, shots))

    def game(self, x, y, z=0.0):
        """지은 좌표 → 칸 좌표(Tx, Ty, z)."""
        s = math.sqrt(0.5)
        return self.c + (x - y) * s, self.c - (x + y) * s, z


def mesh_obj(name, verts, faces, uvs=None, smooth=True):
    """uvs = 면 모서리 차례의 (u, v) 목록."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    if uvs is not None:
        layer = me.uv_layers.new(name='uv')
        layer.data.foreach_set('uv', np.asarray(uvs, dtype=np.float32).ravel())
    if smooth:
        me.polygons.foreach_set('use_smooth', np.ones(len(me.polygons), dtype=bool))
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def box_uv(ob, scale=1.0, shift=(0.0, 0.0), grain=None):
    """면마다 가장 큰 법선 축으로 펼친다. grain = 결 방향(0 = x, 1 = y, 2 = z)이면 질감의 세로가 그 축을 따른다."""
    me = ob.data
    layer = me.uv_layers.get('uv') or me.uv_layers.new(name='uv')
    co = np.empty(len(me.vertices) * 3, dtype=np.float32)
    me.vertices.foreach_get('co', co)
    co = co.reshape(-1, 3)
    out = np.empty((len(me.loops), 2), dtype=np.float32)
    for p in me.polygons:
        n = p.normal
        a = max(range(3), key=lambda k: abs(n[k]))
        axes = [k for k in range(3) if k != a]
        if grain is not None and grain in axes:
            axes = [k for k in axes if k != grain] + [grain]
        for li in p.loop_indices:
            v = co[me.loops[li].vertex_index]
            out[li] = (v[axes[0]] * scale + shift[0] + a * 0.37, v[axes[1]] * scale + shift[1])
    layer.data.foreach_set('uv', out.ravel())


def move(ob, loc=(0, 0, 0), rot=(0, 0, 0), scale=1.0):
    s = scale if isinstance(scale, (tuple, list)) else (scale, scale, scale)
    ob.matrix_world = Matrix.LocRotScale(Vector(loc), Euler(rot, 'XYZ'), Vector(s))
    return ob


def instance(ob, loc=(0, 0, 0), rot=(0, 0, 0), scale=1.0):
    new = bpy.data.objects.new(ob.name, ob.data)
    bpy.context.scene.collection.objects.link(new)
    return move(new, loc, rot, scale)


def bevel(ob, width, segments=2, angle=40):
    m = ob.modifiers.new('b', 'BEVEL')
    m.width, m.segments, m.limit_method, m.angle_limit = width, segments, 'ANGLE', math.radians(angle)
    m.harden_normals = False
    return ob


def apply(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    ob.modifiers.clear()
    ob.data = me
    return ob


def decimate(ob, tris):
    bpy.context.view_layer.update()
    n = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if n > tris:
        m = ob.modifiers.new('d', 'DECIMATE')
        m.ratio = tris / n
        apply(ob)
    return ob


def scan(folder, name, tris):
    """내려받은 CC0 스캔 모형(gltf)을 읽어 물체마다 원점을 바닥 가운데로 옮기고 면을 줄인다."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(folder, name, name + '.gltf'))
    out = []
    for o in [o for o in bpy.data.objects if o not in before]:
        if o.type != 'MESH':
            continue
        bpy.context.view_layer.update()
        mw = o.matrix_world.copy()
        o.parent = None
        o.data.transform(mw)
        o.matrix_world = Matrix.Identity(4)
        if o.data.uv_layers:
            o.data.uv_layers[0].name = 'uv'
        co = np.empty(len(o.data.vertices) * 3, dtype=np.float32)
        o.data.vertices.foreach_get('co', co)
        co = co.reshape(-1, 3)
        lo, hi = co.min(0), co.max(0)
        o.data.transform(Matrix.Translation((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2])))
        o.data.materials.clear()
        o['size'] = [float(v) for v in hi - lo]
        decimate(o, tris)
        out.append(o)
    out.sort(key=lambda o: o.name)
    for o in out:
        bpy.context.scene.collection.objects.unlink(o)   # 원형은 내보내지 않는다. instance 로만 쓴다
    return out


# ── 나무 ─────────────────────────────────────────────────────────

class Tubes:
    """여러 줄기를 한 메시로 모은다."""

    def __init__(self):
        self.v, self.f, self.uv = [], [], []

    def tube(self, pts, radii, sides, ureps=2, vscale=0.5, lobes=None, rough=0.0, seed=0.0, cap=True):
        base = len(self.v)
        pts = [Vector(p) for p in pts]
        t = (pts[1] - pts[0]).normalized()
        side = t.cross(Vector((0.31, 0.9, 0.2))).normalized()
        dist = 0.0
        rows = []
        for i, p in enumerate(pts):
            if i:
                dist += (p - pts[i - 1]).length
                nt = (pts[min(i + 1, len(pts) - 1)] - pts[i - 1]).normalized()
                axis = t.cross(nt)
                if axis.length > 1e-6:
                    side = Matrix.Rotation(t.angle(nt), 3, axis.normalized()) @ side
                t = nt
            up = t.cross(side).normalized()
            for j in range(sides):
                a = math.tau * j / sides
                r = radii[i]
                if lobes is not None:
                    r *= lobes(i / (len(pts) - 1), a, p)
                if rough > 0:
                    r *= 1 + rough * noise.noise(Vector((math.cos(a) * 1.7 + seed, math.sin(a) * 1.7, dist * 1.4)))
                self.v.append(p + side * (math.cos(a) * r) + up * (math.sin(a) * r))
            rows.append(dist * vscale)
        for i in range(len(pts) - 1):
            for j in range(sides):
                k = (j + 1) % sides
                a, b = base + i * sides, base + (i + 1) * sides
                self.f.append((a + j, a + k, b + k, b + j))
                u0, u1 = j / sides * ureps, (j + 1) / sides * ureps
                self.uv += [(u0, rows[i]), (u1, rows[i]), (u1, rows[i + 1]), (u0, rows[i + 1])]
        if cap:
            tip = len(self.v)
            self.v.append(pts[-1] + t * radii[-1] * 0.6)
            b = base + (len(pts) - 1) * sides
            for j in range(sides):
                self.f.append((b + j, b + (j + 1) % sides, tip))
                self.uv += [(j / sides * ureps, rows[-1]), ((j + 1) / sides * ureps, rows[-1]), ((j + 0.5) / sides * ureps, rows[-1] + 0.05)]

    def obj(self, name):
        return mesh_obj(name, self.v, self.f, self.uv)


def wander(rng, start, direction, length, steps, bend, pull=(0, 0, 0)):
    """조금씩 꺾이며 뻗는 길."""
    p, d = Vector(start), Vector(direction).normalized()
    pts = [p.copy()]
    step = length / steps
    drift = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * bend * 0.5
    for _ in range(steps):
        drift = drift * 0.62 + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.7, 0.7))) * bend
        d = (d + drift + Vector(pull) / steps).normalized()
        p = p + d * step
        pts.append(p.copy())
    return pts


def tree(seed, height=9.0, r0=0.48, lean=(0, 0), kind='oak', roots=6, spread=1.0, near=True):
    """마른 나무 한 그루 → (줄기·뿌리 물체, 가지 물체). 높이 지도에는 줄기만 들어간다. near = 가까이 보는 나무(잔가지와 껍질 굴곡이 더 많다)."""
    rng = random.Random(seed)
    trunk, bough = Tubes(), Tubes()
    phase = rng.uniform(0, math.tau)
    lob = rng.choice((3, 4, 5))
    snapped = kind == 'snag'
    steps = 26 if near else 15
    pts = wander(rng, (0, 0, -0.25), (lean[0], lean[1], 1), height, steps, 0.05 if kind == 'pine' else 0.092, (0, 0, 0.9))

    def radius(t):
        body = (1 - t) ** (0.55 if snapped else 0.8) * (0.86 if snapped else 0.92) + (0.42 if snapped else 0.07)
        return r0 * body

    def flare(t, a, p):
        z = max(0.0, p.z)
        k = math.exp(-z / 0.42)
        ridge = 0.5 + 0.5 * math.cos(lob * a + phase + z * 0.55)
        return 1 + 0.72 * k + (0.50 * k + 0.10) * (ridge ** 1.6 - 0.35)

    radii = [radius(i / steps) for i in range(steps + 1)]
    trunk.tube(pts, radii, 18 if near else 10, ureps=3, vscale=0.42, lobes=flare, rough=0.24, seed=seed * 1.7)
    if snapped:
        # 부러진 끝의 결. 안쪽보다 한쪽이 길게 찢어진다
        top, r = pts[-1], radii[-1]
        for k in range(17):
            a = math.tau * k / 17 + rng.uniform(-0.12, 0.12)
            s = top + Vector((math.cos(a) * r * 0.74, math.sin(a) * r * 0.74, -0.35))
            h = 0.35 + (0.5 + 0.5 * math.cos(a - phase)) ** 3 * rng.uniform(0.35, 0.6) + rng.uniform(0.0, 0.12)
            trunk.tube([s, s + Vector((math.cos(a) * 0.02, math.sin(a) * 0.02, h * 0.75)), s + Vector((math.cos(a) * 0.03, math.sin(a) * 0.03, h))],
                       [r * 0.30, r * 0.25, r * 0.07], 5, ureps=1, vscale=0.5)

    # 뿌리: 밑동에서 땅으로 파고든다
    for k in range(roots):
        a = math.tau * (k + rng.uniform(-0.28, 0.28)) / roots + phase / lob
        length = rng.uniform(0.9, 2.0) * (0.75 + r0)
        n = 13 if near else 6
        p = Vector((math.cos(a) * r0 * 0.70, math.sin(a) * r0 * 0.70, rng.uniform(0.16, 0.30)))
        path, d = [p], a
        for i in range(1, n + 1):
            d += rng.uniform(-0.34, 0.34)
            t = i / n
            # 등만 땅 위로 드러나 군데군데 흙에 묻힌다
            z = p.z * (1 - t) ** 3.2 - r0 * 0.16 - 0.07 * t + 0.045 * math.sin(i * 1.3 + k * 2.1) * (0.35 + t)
            q = path[-1] + Vector((math.cos(d), math.sin(d), 0)) * (length / n)
            path.append(Vector((q.x, q.y, z)))
        trunk.tube(path, [r0 * (0.44 * (1 - i / n) ** 1.7 + 0.05 * (1 - i / n) + 0.02) for i in range(n + 1)], 9 if near else 5, ureps=2, vscale=0.6, rough=0.55, seed=k + seed)

    def grow(start, direction, length, r, level, target):
        steps = (9, 6, 4, 3)[level]
        path = wander(rng, start, direction, length, steps, (0.20, 0.27, 0.32, 0.36)[level], (0, 0, 0.35 if level < 2 else 0.1))
        rr = [r * (1 - i / steps) ** 0.8 + 0.010 for i in range(steps + 1)]
        target.tube(path, rr, (8, 5, 3, 3)[level], ureps=1 if level else 2, vscale=0.6, rough=0.18, seed=start[0] * 3 + level, cap=level < 2)
        if level == (3 if near else 2):
            return
        for _ in range((4, 4, 2)[level] if near else 3):
            i = rng.randint(max(1, steps // 3), steps - 1)
            t = (path[i + 1] - path[i]).normalized()
            out = (t + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.35, 0.8))) * 1.0).normalized()
            grow(path[i], out, length * rng.uniform(0.38, 0.62), rr[i] * rng.uniform(0.45, 0.66), level + 1, bough)

    count = {'oak': 7, 'pine': 9, 'snag': 0}[kind]
    first = {'oak': 0.30, 'pine': 0.26, 'snag': 0.45}[kind]
    for k in range(count):
        i = int((first + (0.95 - first) * (k + rng.uniform(0, 0.8)) / count) * steps)
        a = k * 2.4 + phase + rng.uniform(-0.5, 0.5)
        up = rng.uniform(0.25, 0.75) if kind != 'pine' else rng.uniform(-0.25, 0.2)
        length = (height * rng.uniform(0.26, 0.42) if kind == 'oak' else rng.uniform(0.7, 2.0)) * spread
        grow(pts[i], (math.cos(a), math.sin(a), up), length, radii[i] * rng.uniform(0.38, 0.58), 1 if kind == 'pine' else 0, bough)
    return trunk.obj('trunk'), bough.obj('bough')


# ── 관 ───────────────────────────────────────────────────────────

COFFIN = 2.02   # 길이. 숲의 관은 모두 크기가 같다
CLIFF = 0.62    # 걸어서 넘지 못하는 턱의 높이


def coffin_outline(grow=0.0):
    """발치가 -y, 머리가 +y 인 여섯모."""
    half = COFFIN / 2
    pts = [(-0.21, -half), (0.21, -half), (0.385, half * 0.42), (0.26, half), (-0.26, half), (-0.385, half * 0.42)]
    c = [Vector(p) for p in pts]
    out = []
    for i, p in enumerate(c):
        a, b = c[i - 1], c[(i + 1) % 6]
        n1 = Vector(((p - a).y, -(p - a).x)).normalized()
        n2 = Vector(((b - p).y, -(b - p).x)).normalized()
        m = (n1 + n2).normalized()
        out.append(p + m * (grow / max(0.3, m.dot(n1))))
    return out


def prism(pts, z0, z1, name='board'):
    n = len(pts)
    v = [(p[0], p[1], z0) for p in pts] + [(p[0], p[1], z1) for p in pts]
    f = [tuple(reversed(range(n))), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)]
    return mesh_obj(name, v, f, smooth=False)


def clip_poly(pts, x0, x1):
    """여섯모를 x 띠로 자른다(뚜껑 널빤지)."""
    def cut(poly, keep, x):
        out = []
        for i, p in enumerate(poly):
            q = poly[(i + 1) % len(poly)]
            if keep(p[0]):
                out.append(p)
            if keep(p[0]) != keep(q[0]):
                t = (x - p[0]) / (q[0] - p[0])
                out.append((x, p[1] + (q[1] - p[1]) * t))
        return out
    pts = [tuple(p) for p in pts]
    return cut(cut(pts, lambda v: v >= x0, x0), lambda v: v <= x1, x1)


def join(obs):
    """같은 재질의 조각들을 한 메시로(변환을 굽고 합침)."""
    v, f, uv, off = [], [], [], 0
    for o in obs:
        me = o.data
        mw = o.matrix_basis
        v += [mw @ x.co for x in me.vertices]
        f += [tuple(i + off for i in p.vertices) for p in me.polygons]
        layer = me.uv_layers.get('uv')
        uv += [tuple(d.uv) for d in layer.data] if layer else [(0, 0)] * len(me.loops)
        off += len(me.vertices)
        bpy.data.objects.remove(o)
    return mesh_obj('joined', v, f, uv, smooth=False)


def board(pts, z0, z1, rng, width=0.012, grain=1, scale=0.55):
    ob = prism(pts, z0, z1)
    if width:
        ob = apply(bevel(ob, width, 1, 30))
    box_uv(ob, scale, (rng.uniform(0, 1), rng.uniform(0, 1)), grain)
    return ob


def coffin_box(rng, rotten=0.0, plain=False):
    """관 몸통 → (나무, 못과 띠, 안감). plain = 수백 개를 쌓을 때 쓰는, 못과 모서리 다듬기를 뺀 것."""
    outer, inner = coffin_outline(0.0), coffin_outline(-0.052)
    wood, iron = [], []
    h = 0.52
    rows = 3
    for i in range(6):
        a, b, ai, bi = outer[i], outer[(i + 1) % 6], inner[i], inner[(i + 1) % 6]
        for r in range(rows):
            if rotten and r == rows - 1 and rng.random() < rotten:
                continue
            z0, z1 = h * r / rows + 0.006, h * (r + 1) / rows - 0.006
            dz = rng.uniform(-0.007, 0.007)
            o = prism([a, b, bi, ai], z0, z1 + dz)
            if not plain:
                o = apply(bevel(o, 0.011, 1, 30))
            d = (b - a).normalized()
            layer = o.data.uv_layers.new(name='uv')
            su, sv = rng.uniform(0, 1), rng.uniform(0, 1)
            for p in o.data.polygons:
                for li in p.loop_indices:
                    c = o.data.vertices[o.data.loops[li].vertex_index].co
                    layer.data[li].uv = (c.z * 0.55 + (0.1 if abs(p.normal.z) > 0.7 else 0) + su, (c.x * d.x + c.y * d.y) * 0.55 + sv)
            wood.append(o)
        # 모서리 못
        for r in range(0 if plain else rows):
            z = h * (r + 0.5) / rows
            for t in (0.05, 0.95):
                p = a.lerp(b, t)
                n = Vector(((b - a).y, -(b - a).x)).normalized()
                iron.append(stud((p.x + n.x * 0.002, p.y + n.y * 0.002, z), (n.x, n.y, 0), 0.016))
    for k in range(3):
        x0, x1 = -0.385 + 0.77 * k / 3 + 0.004, -0.385 + 0.77 * (k + 1) / 3 - 0.004
        wood.append(board(clip_poly(inner, x0, x1), 0.02, 0.055, rng, 0 if plain else 0.012))
    # 누웠던 자리의 천: 가운데가 눌려 있다
    v, f, uv = [], [], []
    fold = rng.uniform(0, 50)
    nx, ny = (4, 9) if plain else (10, 22)
    lim = coffin_outline(-0.06)
    for j in range(ny + 1):
        y = -COFFIN / 2 + 0.07 + (COFFIN - 0.14) * j / ny
        xs = [p for p in clip_poly([(q.y, q.x) for q in lim], y - 1e-4, y + 1e-4)]
        w = max(abs(p[1]) for p in xs) if xs else 0.2
        for i in range(nx + 1):
            u = i / nx * 2 - 1
            body = math.exp(-(u * 1.5) ** 2) * (0.6 + 0.4 * math.exp(-((y - 0.72) / 0.18) ** 2) + 0.35 * math.exp(-((y - 0.25) / 0.4) ** 2))
            z = 0.13 + 0.09 * abs(u) ** 3 - 0.062 * body + 0.030 * noise.noise(Vector((u * 2.2, y * 3.1, fold))) + 0.012 * math.sin(y * 17 + u * 5)
            v.append((u * w, y, z))
            uv.append((u * w * 0.9, y * 0.9))
    luv = []
    for j in range(ny):
        for i in range(nx):
            q = (j * (nx + 1) + i, j * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i)
            f.append(q)
            luv += [uv[k] for k in q]
    return join(wood), None if plain else join(iron), mesh_obj('lining', v, f, luv)


def stud(at, normal, r):
    """둥근 못머리."""
    n = Vector(normal).normalized()
    s = n.cross(Vector((0.2, 0.3, 0.93))).normalized()
    u = n.cross(s)
    at = Vector(at)
    v = [at + n * r * 0.75]
    k = 6
    for ring, (rr, dz) in enumerate(((0.65, 0.55), (1.0, 0.0))):
        for j in range(k):
            a = math.tau * j / k
            v.append(at + (s * math.cos(a) + u * math.sin(a)) * r * rr + n * r * dz)
    f = [(0, 1 + j, 1 + (j + 1) % k) for j in range(k)]
    f += [(1 + j, 1 + k + j, 1 + k + (j + 1) % k, 1 + (j + 1) % k) for j in range(k)]
    return mesh_obj('stud', v, f, [(0.3, 0.3)] * sum(len(x) for x in f))


def coffin_lid(rng, scratched=True, plain=False, rotten=0.0):
    """뚜껑 → (나무, 못과 띠, 손톱자국). 안쪽 면이 -z 다."""
    out = coffin_outline(0.035)
    wood, iron, marks = [], [], []
    for k in range(4):
        x0, x1 = -0.43 + 0.86 * k / 4 + 0.004, -0.43 + 0.86 * (k + 1) / 4 - 0.004
        dz = rng.uniform(-0.006, 0.006)
        pts = clip_poly(out, x0, x1)
        if rotten and rng.random() < rotten:
            # 삭아 부러진 널: 한쪽 끝만 남는다
            cut = rng.uniform(-0.35, 0.45)
            pts = [(b, a) for a, b in clip_poly([(q[1], q[0]) for q in pts], *((-9, cut) if rng.random() < 0.5 else (cut, 9)))][::-1]
        wood.append(board(pts, dz, 0.05 + dz, rng, 0 if plain else 0.012))
    for y in (-0.62, 0.62):
        w = 0.24 if y < 0 else 0.28
        wood.append(board([(-w, y - 0.05), (w, y - 0.05), (w, y + 0.05), (-w, y + 0.05)], -0.035, 0.0, rng, 0 if plain else 0.012, grain=0))
    for y in () if plain else (-0.62, 0.62):
        for x in (-0.19, 0.0, 0.19):
            iron.append(stud((x, y, 0.052), (0, 0, 1), 0.019))
    if scratched:
        # 안쪽의 손톱자국 셋: 결을 가로질러 비스듬히 긁힌 홈의 밝은 속살
        for k in range(3):
            x, y = -0.13 + k * 0.11, 0.36 + rng.uniform(-0.03, 0.03)
            n = 7
            v, f = [], []
            for i in range(n + 1):
                t = i / n
                w = 0.009 * math.sin(math.pi * min(1, t * 1.15 + 0.06)) * (0.7 + 0.5 * math.sin(t * 13 + k * 2)) + 0.002
                cx, cy = x + 0.09 * t + 0.012 * math.sin(t * 9 + k), y - 0.46 * t
                v += [(cx - w, cy, -0.013), (cx + w, cy, -0.013)]
            for i in range(n):
                f.append((2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1))
            marks.append(mesh_obj('scratch', v, f, [(0.2, 0.2)] * 4 * n))
    return join(wood), join(iron) if iron else None, join(marks) if marks else None


# ── 내보내기 ─────────────────────────────────────────────────────

VIEW = np.array([math.sqrt(0.375), -math.sqrt(0.375), 0.5])        # 면에서 카메라로 가는 쪽(합친 메시의 좌표)


def collect(scene, part):
    """한 재질의 물체를 하나로 합친 메시(칸 좌표). 삼각형과 UV 만 남긴다."""
    dg = bpy.context.evaluated_depsgraph_get()
    cos, tris, uvs, smooth, nors, dims, full = [], [], [], [], [], [], []
    off = 0
    for ob in scene.parts[part]:
        ev = ob.evaluated_get(dg)
        me = ev.to_mesh()
        me.calc_loop_triangles()
        nv, nt = len(me.vertices), len(me.loop_triangles)
        co = np.empty(nv * 3, dtype=np.float32)
        me.vertices.foreach_get('co', co)
        m = np.array(ob.matrix_world, dtype=np.float64)
        co = co.reshape(-1, 3) @ m[:3, :3].T + m[:3, 3]
        vi = np.empty(nt * 3, dtype=np.int32)
        me.loop_triangles.foreach_get('vertices', vi)
        vi = vi.reshape(-1, 3)
        if np.linalg.det(m[:3, :3]) < 0:
            flip = True
        else:
            flip = False
        li = np.empty(nt * 3, dtype=np.int32)
        me.loop_triangles.foreach_get('loops', li)
        layer = me.uv_layers.get('uv') or (me.uv_layers[0] if me.uv_layers else None)
        if layer is not None:
            uv = np.empty(len(me.loops) * 2, dtype=np.float32)
            layer.data.foreach_get('uv', uv)
            uv = uv.reshape(-1, 2)[li].reshape(-1, 3, 2)
        else:
            uv = np.zeros((nt, 3, 2), dtype=np.float32)
        cn = np.empty(len(me.loops) * 3, dtype=np.float32)
        me.corner_normals.foreach_get('vector', cn)
        nr = (cn.reshape(-1, 3)[li] @ np.linalg.inv(m[:3, :3])).reshape(-1, 3, 3)
        sm = np.empty(nt, dtype=bool)
        me.loop_triangles.foreach_get('use_smooth', sm)
        dim = np.ones(nv, dtype=np.float32)
        if 'shade' in me.attributes:
            me.attributes['shade'].data.foreach_get('value', dim)
        if flip:
            vi, uv, nr = vi[:, ::-1], uv[:, ::-1], nr[:, ::-1]
        dims.append(dim[vi])
        full.append(np.full(nt, bool(ob.get('solid'))))
        cos.append(co)
        tris.append(vi + off)
        uvs.append(uv)
        smooth.append(sm)
        nors.append(nr)
        off += nv
        ev.to_mesh_clear()
    if not cos:
        return None
    co, tri, uv, sm = np.concatenate(cos), np.concatenate(tris), np.concatenate(uvs), np.concatenate(smooth)
    s = math.sqrt(0.5)
    game = np.stack([scene.c + (co[:, 0] - co[:, 1]) * s, -scene.c + (co[:, 0] + co[:, 1]) * s, co[:, 2]], 1)
    nr, dim, body = np.concatenate(nors), np.concatenate(dims), np.concatenate(full)
    if scene.trim and body.any():
        c = game[tri]
        n = np.cross(c[:, 1] - c[:, 0], c[:, 2] - c[:, 0])
        size = np.linalg.norm(n, axis=1)
        n /= np.maximum(1e-12, size)[:, None]
        keep = ~body | (size > 1e-9) & ((n @ VIEW > -0.02) | (n[:, 2] > 0.15))
        scene.hidden.append((game, tri[~keep & (size > 1e-9)]))
        tri, uv, sm, nr, dim, body = tri[keep], uv[keep], sm[keep], nr[keep], dim[keep], body[keep]
    scene.solids[part] = body
    me = bpy.data.meshes.new(part)
    me.vertices.add(len(game))
    me.vertices.foreach_set('co', game.astype(np.float32).ravel())
    me.loops.add(len(tri) * 3)
    me.loops.foreach_set('vertex_index', tri.astype(np.int32).ravel())
    me.polygons.add(len(tri))
    me.polygons.foreach_set('loop_start', np.arange(0, len(tri) * 3, 3, dtype=np.int32))
    me.polygons.foreach_set('use_smooth', sm)
    me.uv_layers.new(name='uv').data.foreach_set('uv', uv.astype(np.float32).ravel())
    me.update(calc_edges=True)
    me.validate()
    # 다듬은 법선(worn 의 넓은 면 우선)을 그대로 내보낸다. 합친 메시에서 다시 계산하면 잃는다
    nr = nr.reshape(-1, 3)
    nr = np.stack([(nr[:, 0] - nr[:, 1]) * s, (nr[:, 0] + nr[:, 1]) * s, nr[:, 2]], 1)
    scene.normals[part] = nr / np.maximum(1e-9, np.linalg.norm(nr, axis=1, keepdims=True))
    # 점 속성 shade: 구운 가림에 곱하는 값. 음수면 구운 값을 버리고 그 크기를 쓴다(흙에 살짝 묻힌 점은 구운 값이 0 이 된다)
    scene.shades[part] = dim.ravel()
    if len(me.loops) != len(nr):
        print(f'WARN {part}: 겹친 면 {len(nr) // 3 - len(me.polygons)}개가 빠져 다듬은 법선을 쓰지 못한다')
    ob = bpy.data.objects.new('out_' + part, me)
    return ob


def write_walk(scene, folder, stand, res=4):
    """걷는 면의 높이(RoomWalk.cs): 칸 수, 칸마다 점 수, 칸 좌표 ((i + 0.5) / res - 0.5) 에서의 높이."""
    side = scene.n * res
    s = math.sqrt(0.5)
    z = np.zeros((side, side), dtype=np.float32)
    for j in range(side):
        b = (j + 0.5) / res - 0.5 - scene.c
        for i in range(side):
            a = (i + 0.5) / res - 0.5 - scene.c
            z[j, i] = stand((a - b) * s, -(a + b) * s)
    os.makedirs(folder, exist_ok=True)
    with open(os.path.join(folder, 'walk.bin'), 'wb') as f:
        f.write(struct.pack('<ii', scene.n, res) + z.tobytes())


def bake_shade(obs, ao_dist, ao_samples, hidden=()):
    """모은 메시들만 장면에 놓고 주변광 가림을 정점에 굽는다. hidden = 빛만 막는 면들. 환경 변수 AO_GPU 가 있으면 OptiX 로 굽는다."""
    for o in list(bpy.context.scene.collection.objects):
        bpy.context.scene.collection.objects.unlink(o)
    sc = bpy.context.scene
    mat = bpy.data.materials.new('bake')
    mat.use_nodes = True
    for p, o in obs:
        sc.collection.objects.link(o)
        o.data.materials.append(mat)
        o.data.color_attributes.new('ao', 'FLOAT_COLOR', 'CORNER')
        o.data.color_attributes.active_color_index = 0
    if sc.world is None:
        sc.world = bpy.data.worlds.new('w')
    sc.world.light_settings.distance = ao_dist
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    if os.environ.get('AO_GPU'):
        rig = bpy.context.preferences.addons['cycles'].preferences
        rig.compute_device_type = 'OPTIX'
        rig.get_devices()
        for d in rig.devices:
            d.use = d.type == 'OPTIX'
        sc.cycles.device = 'GPU'
    sc.cycles.samples = ao_samples
    for co, tri in hidden:
        used, tri = np.unique(tri, return_inverse=True)
        me = bpy.data.meshes.new('hidden')
        me.vertices.add(len(used))
        me.vertices.foreach_set('co', co[used].astype(np.float32).ravel())
        me.loops.add(tri.size)
        me.loops.foreach_set('vertex_index', tri.astype(np.int32).ravel())
        me.polygons.add(tri.size // 3)
        me.polygons.foreach_set('loop_start', np.arange(0, tri.size, 3, dtype=np.int32))
        me.update(calc_edges=True)
        sc.collection.objects.link(bpy.data.objects.new('hidden', me))
    bake = [o for p, o in obs if p.startswith('wild_')]
    bpy.ops.object.select_all(action='DESELECT')
    for o in bake:
        o.select_set(True)
    bpy.context.view_layer.objects.active = bake[0]
    bpy.ops.object.bake(type='AO', target='VERTEX_COLORS')


def pack(scene, p, o):
    """구운 메시 하나 → (정점 float 12개씩, 차례). RoomVertex 의 짜임이다."""
    me = o.data
    me.calc_tangents(uvmap='uv')
    n = len(me.loops)
    vi = np.empty(n, dtype=np.int32)
    me.loops.foreach_get('vertex_index', vi)
    co = np.empty(len(me.vertices) * 3, dtype=np.float32)
    me.vertices.foreach_get('co', co)
    nor, tan, sign, uv, ao = (np.empty(n * k, dtype=np.float32) for k in (3, 3, 1, 2, 4))
    me.loops.foreach_get('normal', nor)
    if len(scene.normals[p]) == n:
        nor = scene.normals[p].astype(np.float32).ravel()
    me.loops.foreach_get('tangent', tan)
    me.loops.foreach_get('bitangent_sign', sign)
    me.uv_layers['uv'].data.foreach_get('uv', uv)
    me.color_attributes['ao'].data.foreach_get('color', ao)
    shade = ao.reshape(-1, 4)[:, 0] if p.startswith('wild_') and p not in ('wild_scratch', 'wild_gate_scratch') else np.ones(n, dtype=np.float32)
    if p in ('wild_ivy', 'wild_cypress'):       # 잎은 서로 가려 새까매진다. 얇은 잎 사이로 드는 빛만큼 올린다
        shade = 0.38 + 0.62 * shade
    if len(scene.shades[p]) == n and (scene.shades[p] != 1).any():
        shade = np.where(scene.shades[p] < 0, -scene.shades[p], shade * scene.shades[p])
    if scene.grime and p.startswith('wild_') and p not in ('wild_wax', 'wild_scratch', 'wild_petal'):
        shade = shade * scene.grime(co.reshape(-1, 3), nor.reshape(-1, 3), vi)
    if me.polygons[0].use_smooth:
        # 매끈한 면은 점마다 하나의 값으로 고른다. 모서리마다 다르면 점이 네 배로 갈라진다
        shade = (np.bincount(vi, shade, len(me.vertices)) / np.maximum(1, np.bincount(vi, minlength=len(me.vertices))))[vi]
    w = np.where(sign < 0, -1, 1) * np.clip(np.round(shade * 48) / 48, 0.03, 1)
    if scene.trim:      # 끝자리를 잘라 더 잘 줄어들게 한다. 화면에서 1/50px 보다 작다
        co, uv = np.round(co * 2048) / 2048, np.round(uv * 4096) / 4096
    rows = np.concatenate([co.reshape(-1, 3)[vi], np.round(nor.reshape(-1, 3) * 96) / 96, np.round(tan.reshape(-1, 3) * 24) / 24,
                           w[:, None], uv.reshape(-1, 2)], 1).astype(np.float32) + 0.0
    if scene.trim and len(scene.solids[p]) * 3 == n:
        # 돌과 돌 사이에 파묻혀 빛이 전혀 닿지 않는 면도 뺀다
        lit = ~scene.solids[p] | (ao.reshape(-1, 4)[:, 0].reshape(-1, 3).max(1) > 0)
        rows = rows[np.repeat(lit, 3)]
    uniq, idx = np.unique(rows.view(np.dtype((np.void, rows.shape[1] * 4))), return_inverse=True)
    verts = uniq.view(np.float32).reshape(-1, 12)
    if scene.trim:      # 세모에 처음 나오는 차례로 점을 놓는다. 모양은 같고 파일이 16% 작아진다(room.r3d 는 50MB 를 넘지 않는다)
        idx = idx.ravel()
        _, at = np.unique(idx, return_index=True)
        order = np.argsort(at)
        rank = np.empty(len(order), dtype=np.int32)
        rank[order] = np.arange(len(order))
        verts, idx = verts[order], rank[idx]
    return verts, idx.astype(np.int32)


def export(scene, folder, sky, ao_dist=1.6, ao_samples=48):
    """room.r3d · sky.json · torches.json 을 쓴다. 주변광 가림은 Cycles 로 정점에 굽는다."""
    os.makedirs(folder, exist_ok=True)
    bpy.context.view_layer.update()
    obs = [(p, collect(scene, p)) for p in scene.parts if scene.parts[p]]
    bake_shade(obs, ao_dist, ao_samples, scene.hidden)

    out = bytearray(b'R3D2' + struct.pack('<i', 0) + struct.pack('<i', len(obs)))

    def text(s):
        b = s.encode('utf-8')
        out.extend(struct.pack('<i', len(b)) + b)

    total = 0
    for p, o in obs:
        verts, idx = pack(scene, p, o)
        m = scene.mats[p]
        text(p)
        text(m.diff)
        text(m.nor)
        out.extend(struct.pack('<5f', *m.color, m.sat, m.rough))
        out.extend(struct.pack('<ii', len(verts), len(idx)))
        out.extend(verts.tobytes())
        out.extend(idx.tobytes())
        total += len(idx) // 3
        print(f'PART {p} tris={len(idx) // 3} verts={len(verts)}')
    size = roompack.save(os.path.join(folder, 'room.r3d'), out)
    with open(os.path.join(folder, 'torches.json'), 'w', encoding='utf-8') as f:
        json.dump({'torches': [], 'candles': [[round(v, 3) for v in (*scene.game(*c[:3]), *c[3:])] for c in scene.candles]}, f)
    sky = dict(sky)
    sky['lamps'] = [dict(l, at=[round(v, 3) for v in scene.game(*l['at'])]) for l in scene.lamps]
    if scene.fires:
        sky['fires'] = [dict(l, at=[round(v, 3) for v in scene.game(*l['at'])]) for l in scene.fires]
    with open(os.path.join(folder, 'sky.json'), 'w', encoding='utf-8') as f:
        json.dump(sky, f, indent=1)
    print(f'EXPORT {folder} tris={total} bytes={size}')
    return obs


def shadow_mask(scene, obs, boughs, trunks, moon, path, span, size=1024, open_fn=None):
    """달빛 그림. R = 가지 사이로 새는 달빛, G = 하늘빛(open_fn), B = 줄기 그림자(1 = 빛).

    물체를 달빛 방향으로 눌러 바닥에 찍고 높을수록 흐리게 번지게 한다. span = 맵 가운데에서 덮는 반폭(칸).
    """
    c = scene.c
    ii = (np.arange(size) + 0.5) / size * 2 * span - span
    tx, ty = np.meshgrid(ii, ii)
    s = math.sqrt(0.5)
    x, y = (tx - ty) * s, -(tx + ty) * s      # 지은 좌표
    sky = open_fn(x, y) if open_fn else np.ones((size, size), dtype=np.float32)
    direct = open_fn(x, y, True) if open_fn else np.ones((size, size), dtype=np.float32)
    leaf = project(obs, boughs, moon, c, span, size, ((0.25, 3.5, 1.2, 1.1), (3.5, 6.5, 2.6, 1.0), (6.5, 99.0, 5.0, 0.9)))
    stem = project(obs, trunks, moon, c, span, size, ((0.25, 1.6, 0.9, 1.3), (1.6, 4.0, 1.8, 1.25), (4.0, 99.0, 3.8, 1.2)))
    save_image(np.stack([leaf * direct, sky, stem], 2), path)


def project(obs, parts, moon, c, span, size, bands):
    """parts 를 바닥에 눌러 찍은 빛(1 = 막힘 없음). bands = (높이 아래, 위, 번짐, 진하기)."""
    acc = np.ones((size, size), dtype=np.float32)
    slope = (moon[0] / moon[2], moon[1] / moon[2])
    for lo, hi, sigma, dark in bands:
        img = np.zeros((size, size), dtype=np.float32)
        for name, o in obs:
            if name not in parts:
                continue
            me = o.data
            co = np.empty(len(me.vertices) * 3, dtype=np.float32)
            me.vertices.foreach_get('co', co)
            co = co.reshape(-1, 3)
            vi = np.empty(len(me.loops), dtype=np.int32)
            me.loops.foreach_get('vertex_index', vi)
            tri = co[vi.reshape(-1, 3)]
            mid = tri[:, :, 2].mean(1)
            tri = tri[(mid >= lo) & (mid < hi)]
            if not len(tri):
                continue
            # 칸 좌표(Tx, Ty)로: Ty = -Y
            px = tri[:, :, 0] - slope[0] * tri[:, :, 2]
            py = -tri[:, :, 1] - slope[1] * tri[:, :, 2]
            gx = (px - c + span) / (2 * span) * size
            gy = (py - c + span) / (2 * span) * size
            # 삼각형 안에 고르게 점을 찍는다(작은 가지가 대부분이라 점으로 충분하다)
            area = np.abs((gx[:, 1] - gx[:, 0]) * (gy[:, 2] - gy[:, 0]) - (gx[:, 2] - gx[:, 0]) * (gy[:, 1] - gy[:, 0])) / 2
            reps = np.clip((area * 2.2 + 3).astype(int), 3, 900)
            idx = np.repeat(np.arange(len(tri)), reps)
            r = np.random.default_rng(7).random((len(idx), 2))
            swap = r.sum(1) > 1
            r[swap] = 1 - r[swap]
            x = gx[idx, 0] + (gx[idx, 1] - gx[idx, 0]) * r[:, 0] + (gx[idx, 2] - gx[idx, 0]) * r[:, 1]
            y = gy[idx, 0] + (gy[idx, 1] - gy[idx, 0]) * r[:, 0] + (gy[idx, 2] - gy[idx, 0]) * r[:, 1]
            xi, yi = x.astype(int), y.astype(int)
            ok = (xi >= 0) & (yi >= 0) & (xi < size) & (yi < size)
            img[yi[ok], xi[ok]] = 1
        acc *= 1 - np.clip(gauss(img, sigma) * dark, 0, 1)
    return acc


def gauss(a, sigma):
    r = max(1, int(sigma * 3))
    k = np.exp(-(np.arange(-r, r + 1) / sigma) ** 2 / 2)
    k = (k / k.sum()).astype(np.float32)
    for ax in (0, 1):
        pad = [(0, 0), (0, 0)]
        pad[ax] = (r, r)
        b = np.pad(a, pad, mode='edge')
        a = sum(k[i] * np.take(b, range(i, i + a.shape[ax]), axis=ax) for i in range(2 * r + 1))
    return a


def save_image(rgb, path, quality=92):
    """0..1 RGB(위가 0행) → png/jpg."""
    h, w = rgb.shape[:2]
    img = bpy.data.images.new('save', w, h, alpha=False, float_buffer=False)
    img.colorspace_settings.name = 'Non-Color'
    px = np.ones((h, w, 4), dtype=np.float32)
    px[:, :, :3] = np.clip(rgb, 0, 1)[::-1]
    img.pixels.foreach_set(px.ravel())
    sc = bpy.context.scene
    fmt = sc.render.image_settings
    fmt.file_format = 'JPEG' if path.lower().endswith('.jpg') else 'PNG'
    fmt.color_mode = 'RGB'
    fmt.quality = quality
    fmt.compression = 90
    sc.view_settings.view_transform = 'Raw' if 'Raw' in [v.name for v in sc.view_settings.bl_rna.properties['view_transform'].enum_items] else 'Standard'
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.file_format = fmt.file_format
    img.filepath_raw = path
    img.save()
    bpy.data.images.remove(img)


def texture(src, dst):
    """CC0 질감을 게임 폴더로 옮긴다(이미 있으면 그대로)."""
    if not os.path.exists(dst):
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        with open(src, 'rb') as a, open(dst, 'wb') as b:
            b.write(a.read())


def tex(src, name, model=None):
    """CC0 폴더(src)의 색·법선 질감을 게임 폴더로 옮기고 게임 경로 둘을 돌려준다. model = 스캔 모형에 딸린 질감이면 그 모형 이름."""
    if model:
        d = os.path.join(src, 'model', model, 'textures')
        files = os.path.join(d, name + '_diff_1k.jpg'), os.path.join(d, name + '_nor_gl_1k.jpg')
    else:
        files = os.path.join(src, 'tex', name, 'diff.jpg'), os.path.join(src, 'tex', name, 'nor.jpg')
    for f, kind in zip(files, ('diff', 'nor')):
        texture(f, os.path.join(OWN, 'r3d', 'wild', f'{name}_{kind}.jpg'))
    return f'own/r3d/wild/{name}_diff.jpg', f'own/r3d/wild/{name}_nor.jpg'


def smooth(a, b, v):
    t = min(1, max(0, (v - a) / (b - a)))
    return t * t * (3 - 2 * t)


def grid_rows(scene, inside, start, stand=None):
    """막는 원들과 걸을 수 있는 영역에서 맵 grid 줄을 만든다. 조각 이름의 숫자 = 막힌 하위 칸 넷의 비트, w = 걷기만, t = 투사체도 막음.

    몸이 지나지 못하는 한 칸 틈과 시작 자리(start)에서 닿지 않는 칸은 메운다(게임의 맵 검사가 요구한다).
    stand = 걷는 면의 높이. 반 칸 둘레에서 CLIFF 보다 크게 어긋나는 칸은 턱이라 막는다(계단은 지나간다).
    """
    n = scene.n
    s = math.sqrt(0.5)
    solid = np.zeros((n, n), dtype=np.uint8)
    for ty in range(n):
        for tx in range(n):
            a, b = tx - scene.c, ty - scene.c
            x, y = (a - b) * s, -(a + b) * s
            v = 0 if inside(x, y) else 1
            if v == 0 and stand:
                around = [stand(x + 0.5 * math.cos(k * math.pi / 4), y + 0.5 * math.sin(k * math.pi / 4)) for k in range(8)]
                v = 1 if max(around) - min(around) > CLIFF else 0
            for cx, cy, r, shots in scene.walk:
                if (x - cx) ** 2 + (y - cy) ** 2 < (r + 0.18) ** 2:
                    v = max(v, 2 if shots else 1)
            solid[ty, tx] = v
    while True:
        wall = np.pad(solid > 0, 1, constant_values=True)
        gap = ~wall[1:-1, 1:-1] & ((wall[1:-1, :-2] & wall[1:-1, 2:]) | (wall[:-2, 1:-1] & wall[2:, 1:-1]))
        if not gap.any():
            break
        solid[gap] = 1
    sx, sy = (int(round(v)) for v in scene.game(*start)[:2])
    seen, todo = np.zeros((n, n), dtype=bool), [(sx, sy)]
    seen[sy, sx] = True
    while todo:
        x, y = todo.pop()
        for a, b in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if 0 <= a < n and 0 <= b < n and not solid[b, a] and not seen[b, a]:
                seen[b, a] = True
                todo.append((a, b))
    solid[(solid == 0) & ~seen] = 1
    print(f'WALK cells={int(seen.sum())}')
    for ty in range(n):
        print('  ' + ''.join('@' if (tx, ty) == (sx, sy) else '.#T'[solid[ty, tx]] for tx in range(n)))
    rows = []
    for my in range(1, n // 2 - 1):
        row = []
        for mx in range(1, n // 2 - 1):
            q = [solid[2 * my + j, 2 * mx + i] for j in (0, 1) for i in (0, 1)]
            mask = sum(1 << k for k, v in enumerate(q) if v)
            row.append('.' if mask == 0 else ('t' if max(q) == 2 else 'w') + str(mask))
        rows.append(' '.join(row))
    return rows


def write_map(scene, name, title, inside, start, facing, anchors, art, stand=None):
    """맵 정의를 쓴다. 막힌 칸은 배경을 지은 값에서 바로 나오므로 손으로 고치지 않는다."""
    rows = grid_rows(scene, inside, start, stand)
    tile = lambda p: '[%.2f, %.2f]' % scene.game(*p)[:2]
    lines = ',\n'.join('              "%s"' % r for r in rows)
    marks = ',\n'.join('                   "%s": %s' % (k, tile(v)) for k, v in anchors)
    text = f'''// {title}
// tools/Room3D 가 배경과 함께 쓰는 파일이다. 막힌 칸(grid)과 자리는 배경 모형에서 나온다. 손으로 고치지 말고 도구를 고쳐 다시 굽는다.
{{
  "maps": [
    {{
      "id": "{name}", "tileset": "wild", "palette": "l1_1", "size": {scene.n // 2},
      "layout": {{
        "border": "edge",
        "place": [
          {{ "id": "ground", "origin": [1, 1], "grid": [
{lines} ] }} ] }},
      "hero_start": {{ "tile": {tile(start)}, "facing": "{facing}" }},
      "anchors": {{
{marks} }},
      "art": "{art}"
    }}
  ]
}}
'''
    path = os.path.join(ROOT, 'src', 'DiabloDefenceRemastered', 'Data', 'maps', name + '.json')
    with open(path, 'w', encoding='utf-8', newline='\r\n') as f:
        f.write(text)
