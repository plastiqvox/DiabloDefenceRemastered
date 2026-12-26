"""섬: 별무덤, 판과 판 사이에 돌아오는 자리(story.md 5절).

blender -b --factory-startup --python-exit-code 1 -P tools/Room3D/island.py -- <CC0 자산 폴더>

무너진 둥근 성소 하나가 은하수 위에 떠 있다. 가운데 낮은 뜰에 어둠 제단이 있고, 계단 셋을 올라선 본바닥에는 주민들이 머문다
(서쪽 모르그의 좌판, 북서쪽 화로, 북쪽 벽감의 작업대, 동쪽 넋의 돌의자, 남동쪽 쓰러진 기둥). 벽을 따라 나선 계단이 남서쪽에서 시계 방향으로 오르고,
층참 넷에 챕터 1~4의 비석이 셋씩 서 있다. 계단은 동쪽 둥근 탑 위에서 끝나고 거기 신부의 문이 있다. 남쪽은 끊긴 다리다.
카메라는 늘 남쪽 위에서 보므로 앞쪽 절벽과 남쪽을 보는 벽, 윗면만 공들인다.
은하수는 여기에 없다(stars.py 가 그림을, HdrScene.fx 의 StarDisplay 가 화면을 맡는다).
"""
import math
import os
import random
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import wild
from wild import Matrix, Vector, bpy, noise, smooth

SRC = sys.argv[sys.argv.index('--') + 1]
MODEL = os.path.join(SRC, 'model')
NAME = 'isle'
OUT = os.path.join(wild.OWN, 'r3d', NAME)
MOON = (-0.50, -0.42, 0.757)

S = wild.Scene(24, 77)
R = S.rng
_add = S.add


def parked(part, o):
    """다 만든 물체는 내보낼 때까지 장면에서 뺀다. 남겨 두면 돌 하나를 다듬을 때마다 장면 전체를 다시 훑어 몇 분이 걸린다."""
    if o.name in bpy.context.scene.collection.objects:
        bpy.context.scene.collection.objects.unlink(o)
    return _add(part, o)


S.add = parked

# 원점 = 제단. 반지름: 뜰 | 뜰 계단 | 본바닥 | 나선 계단 띠
LOW = 0.92           # 본바닥의 높이. 뜰 바닥이 0 이다(걷는 바닥은 0 아래로 내려가지 않는다)
R_COURT, R_IN, R_OUT = 4.3, 10.8, 15.0
COURT_STEPS = ((4.3, 5.0, 0.307), (5.0, 5.7, 0.613), (5.7, 6.42, LOW))
FIRST = 212.0        # 나선 계단이 시작하는 방위(도). 여기서 시계 방향으로 지나온 각도가 s 다
CLIMB = ((0, LOW), (10, 1.60), (47, 1.60), (60, 2.72), (95, 2.72), (108, 3.80), (143, 3.80), (156, 4.92), (191, 4.92), (203, 5.60), (214, 5.60))
TOP, LAST = CLIMB[-1][1], CLIMB[-1][0]
TOWER, TR = (13.9, -0.7), 3.1
# 안쪽 벽의 벽감: 지나온 각도, 반폭, 곧은 높이, 홍예 높이
ALCOVES = {'keeper': (122.0, 1.15, 1.25, 1.0), 'urns': (173.0, 1.05, 1.9, 1.1), 'shrine': (77.0, 0.72, 0.72, 0.58)}


def tex(name, model=None):
    return wild.tex(SRC, name, model)


def own(name):
    return f'own/r3d/tex/{name}/diff.png', f'own/r3d/tex/{name}/nor.png'


def mat(name, pair, **kw):
    S.mat(name, diff=pair[0], nor=pair[1], **kw)


grass, soil = tex('forrest_ground_01'), tex('forest_ground_04')
cliff, lichen = tex('rock_face_03'), tex('mossy_rock')
smooth_rock = ('r3d/tex/rock_surface/diff.jpg', 'r3d/tex/rock_surface/nor.jpg')
S.mat('wild_ground', diff=grass[0] + '|' + soil[0], nor=grass[1] + '|' + soil[1], color=(0.50, 0.50, 0.53), sat=0.30, rough=0.74)
mat('wild_cliff', cliff, color=(0.74, 0.76, 0.84), sat=0.20, rough=0.62)
for k in (1, 2):
    mat(f'wild_face{k}', tex(f'rock_face_0{k}', f'rock_face_0{k}'), color=(0.60, 0.61, 0.68), sat=0.24, rough=0.60)
mat('wild_slab', cliff, color=(0.46, 0.465, 0.50), sat=0.16, rough=0.52)
mat('wild_slab_old', lichen, color=(0.60, 0.60, 0.64), sat=0.26, rough=0.60)
mat('wild_stone', cliff, color=(0.60, 0.60, 0.63), sat=0.18, rough=0.58)
mat('wild_black', cliff, color=(0.27, 0.27, 0.315), sat=0.10, rough=0.36)
S.mat('wild_void', color=(0.004, 0.004, 0.006), rough=0.95)
mat('wild_rock', tex('rock_moss_set_02', 'rock_moss_set_02'), color=(0.72, 0.73, 0.78), sat=0.35, rough=0.62)
mat('wild_root', tex('bark_willow_02'), color=(0.44, 0.42, 0.43), sat=0.4, rough=0.75)
S.mat('wild_blade', diff=grass[0], nor='', color=(1.05, 0.98, 0.86), sat=0.35, rough=0.7)
mat('wild_wood', ('r3d/tex/dark_wooden_planks/diff.jpg', 'r3d/tex/dark_wooden_planks/nor.jpg'), color=(1.02, 0.94, 0.90), sat=0.62, rough=0.66)
mat('wild_door', ('r3d/tex/dark_wooden_planks/diff.jpg', 'r3d/tex/dark_wooden_planks/nor.jpg'), color=(1.75, 1.58, 1.48), sat=0.55, rough=0.60)
mat('wild_iron', ('r3d/tex/rusty_metal_04/diff.jpg', 'r3d/tex/rusty_metal_04/nor.jpg'), color=(0.62, 0.55, 0.52), sat=0.7, rough=0.40)
S.mat('wild_cloth', diff='r3d/tex/monastery_stone_floor/diff.jpg', nor='', color=(0.62, 0.52, 0.47), sat=0.5, rough=0.85)
S.mat('wild_scratch', color=(0.42, 0.355, 0.295), rough=0.85)
mat('wild_canvas', own('burial_shroud'), color=(0.36, 0.255, 0.225), sat=0.62, rough=0.85)
mat('wild_wax', own('candle_wax'), color=(0.92, 0.84, 0.72), sat=0.6, rough=0.5)
mat('wild_clay', smooth_rock, color=(0.62, 0.47, 0.39), sat=0.8, rough=0.55)
S.mat('wild_glass', color=(0.05, 0.065, 0.06), rough=0.16)
mat('wild_lantern', tex('wooden_lantern_01', 'wooden_lantern_01'), color=(0.80, 0.74, 0.70), sat=0.8, rough=0.5)
S.mat('glow_name', color=(2.7, 0.88, 0.15))          # 열린 비석의 글자 틈(납골당 호박빛)
S.mat('glow_altar', color=(0.20, 0.23, 0.44))        # 제단 틈
S.mat('glow_red', color=(0.95, 0.10, 0.06))          # 좌판의 물약
S.mat('glow_blue', color=(0.10, 0.26, 0.95))
S.mat('glow_ember', color=(3.0, 0.58, 0.07))         # 화로의 숯
bark = tex('bark_willow_02')
mat('wild_trunk', bark, color=(0.50, 0.49, 0.50), sat=0.45, rough=0.72)
mat('wild_bough', bark, color=(0.44, 0.43, 0.44), sat=0.45, rough=0.78)
mat('wild_vault', cliff, color=(0.54, 0.54, 0.57), sat=0.18, rough=0.58)      # 벽감의 천장이 되는 돌(높이 지도에서 빠진다)
mat('wild_core', cliff, color=(0.27, 0.27, 0.30), sat=0.12, rough=0.70)       # 돌 틈 뒤의 속


# ── 섬의 모양 ─────────────────────────────────────────────────────

def rim(a):
    """각도마다 섬 가장자리까지의 거리."""
    r = 13.1 + 0.42 * math.sin(2 * a + 0.6) + 0.36 * math.sin(3 * a + 2.0) + 0.26 * math.sin(5 * a + 1.1) + 0.18 * math.sin(9 * a + 0.3)
    r += 0.20 * noise.noise(Vector((math.cos(a) * 9, math.sin(a) * 9, 4)))
    down = (a + math.pi / 2 + math.pi) % math.tau - math.pi
    r += 0.35 * math.exp(-(down / 0.24) ** 2)
    s = (FIRST - math.degrees(a) + 40) % 360 - 40
    k = smooth(-14, -1, s) * (1 - smooth(LAST + 4, LAST + 20, s))
    r += (R_OUT + 0.42 + 0.14 * math.sin(11 * a) - r) * k
    # 탑이 얹힌 자리는 탑 바깥까지 나간다
    b = TOWER[0] * math.cos(a) + TOWER[1] * math.sin(a)
    q = (TR + 0.40 + 0.10 * math.sin(13 * a)) ** 2 - TOWER[0] ** 2 - TOWER[1] ** 2 + b * b
    return max(r, b + math.sqrt(q)) if q > 0 and b > 0 else r


def polar(x, y):
    return math.atan2(y, x), math.hypot(x, y)


def at(a, r):
    return math.cos(a) * r, math.sin(a) * r


def way(x, y):
    """(지나온 각도 s, 반지름)."""
    a, r = polar(x, y)
    return (FIRST - math.degrees(a) + 40) % 360 - 40, r


def on(s, r):
    return at(math.radians(FIRST - s), r)


def gap(x, y):
    """가장자리까지 남은 거리(밖이 음수)."""
    a, r = polar(x, y)
    return rim(a) - r


STEPS, KNOTS = [], []           # 계단 하나하나 (s0, s1, 윗면), 발 높이의 꺾이는 점
for (s0, z0), (s1, z1) in zip(CLIMB, CLIMB[1:]):
    if z1 == z0:
        continue
    k = round((z1 - z0) / 0.16)
    STEPS += [(s0 + (s1 - s0) * i / k, s0 + (s1 - s0) * (i + 1) / k, z0 + (z1 - z0) * (i + 1) / k) for i in range(k)]
    half = (s1 - s0) / k / 2
    KNOTS += [(s0 - half, z0), (s1 - half, z1)]
LANDINGS = [(a[0], b[0], a[1]) for a, b in zip(CLIMB, CLIMB[1:]) if a[1] == b[1]]


def tread(s):
    """띠 윗면의 높이(계단은 한 단씩)."""
    for a, b, z in STEPS:
        if a <= s < b:
            return z
    return next((z for a, b, z in LANDINGS if a <= s <= b), TOP if s > LAST else LOW)


def in_tower(x, y, grow=0.0):
    return math.hypot(x - TOWER[0], y - TOWER[1]) < TR + grow


def stand(x, y):
    """걷는 면의 높이. 계단은 단마다 한가운데가 맞는 비탈이다."""
    if in_tower(x, y):
        return TOP
    s, r = way(x, y)
    if 0 <= s <= LAST and R_IN <= r <= R_OUT + 0.3:
        return float(np.interp(s, [k[0] for k in KNOTS], [k[1] for k in KNOTS]))
    return float(np.interp(r, (3.95, 6.05), (0.0, LOW)))


def height(x, y):
    """흙바닥의 높이. 돌은 이 위에 놓인다."""
    g = gap(x, y)
    n = noise.noise(Vector((x * 0.55, y * 0.55, 2.0)))
    f = noise.noise(Vector((x * 1.9, y * 1.9, 6.0)))
    z = LOW * smooth(R_COURT, 6.2, math.hypot(x, y)) - 0.055 + 0.018 * n + 0.012 * f
    lip = 1 - smooth(0.0, 0.95, g + 0.25 * f)
    return z - 0.20 * lip * lip - 0.05 * lip * (0.5 + f)


def in_alcove(s, r, side=0.30):
    """벽감이 파고든 자리인가."""
    return any(abs(s - c) * math.pi / 180 * R_IN < hw + side and r < R_IN + 1.75 for c, hw, _, _ in ALCOVES.values())


def opening(s, z, grow=0.0):
    """벽의 그 점(z = 본바닥 위)이 벽감 입구에 드는가."""
    for c, hw, spring, rise in ALCOVES.values():
        x = abs(s - c) * math.pi / 180 * R_IN
        if x < hw + grow and z < spring + (rise + grow) * math.sqrt(max(0.0, 1 - x / (hw + grow))):
            return True
    return False


def worn(ob, voxel=0.05, amp=0.016, freq=3.0, chips=0.16, tris=None, scale=0.5):
    """돌을 닳게 한다: 고르게 다시 나눈 뒤 모서리를 이지러뜨린다."""
    m = ob.modifiers.new('r', 'REMESH')
    m.mode, m.voxel_size, m.use_smooth_shade = 'VOXEL', voxel, True
    wild.apply(ob)
    me = ob.data
    s = Vector((R.uniform(-50, 50), R.uniform(-50, 50), R.uniform(-50, 50)))
    co = [v.co.copy() for v in me.vertices]
    for v, p in zip(me.vertices, co):
        d = amp * noise.noise(p * freq + s) + amp * 0.55 * noise.noise(p * freq * 2.9 + s)
        bite = noise.noise(p * 1.55 - s) + 0.35 * noise.noise(p * 5.2 - s)
        d -= chips * max(0.0, bite - 0.42)
        v.co = p + v.normal * d
    me.update()
    if tris:
        wild.decimate(ob, tris)
    ob.data.polygons.foreach_set('use_smooth', np.ones(len(ob.data.polygons), dtype=bool))
    # 넓은 면의 법선을 우선한다. 줄인 면에서 모서리의 둥근 음영이 톱니처럼 번지지 않게 한다
    m = ob.modifiers.new('w', 'WEIGHTED_NORMAL')
    m.mode, m.weight = 'FACE_AREA', 90
    wild.apply(ob)
    wild.box_uv(ob, scale, (R.uniform(0, 1), R.uniform(0, 1)))
    return ob


def upright(ob):
    """바닥에 눕혀 지은 판(x, y → 두께 z)을 세운다. 두께의 위쪽(z1)이 화면 앞(-y)을 본다."""
    ob.data.transform(Matrix.Rotation(math.pi / 2, 4, 'X'))
    return ob


def place(part, ob, loc=(0, 0, 0), rot=(0, 0, 0), scale=1.0):
    return S.add(part, wild.move(ob, loc, rot, scale))


def group(items, loc, turn, scale=1.0):
    """[(재질, 물체)] 를 한 덩어리로 옮긴다."""
    m = Matrix.LocRotScale(Vector(loc), wild.Euler((0, 0, turn), 'XYZ'), Vector((scale,) * 3))
    for part, o in items:
        o.matrix_world = m @ o.matrix_basis
        S.add(part, o)

def cuboid(w, d, h, jitter=0.02, seg=1):
    """가운데 바닥이 원점인 다듬은 돌 하나."""
    j = lambda: R.uniform(-jitter, jitter)
    lo = [(-w / 2 + j(), -d / 2 + j()), (w / 2 + j(), -d / 2 + j()), (w / 2 + j(), d / 2 + j()), (-w / 2 + j(), d / 2 + j())]
    o = wild.apply(wild.bevel(wild.prism(lo, 0, h + j() * 0.5), min(w, d, h) * 0.12, seg, 30))
    wild.box_uv(o, 0.5, (R.uniform(0, 1), R.uniform(0, 1)))
    o.data.polygons.foreach_set('use_smooth', np.zeros(len(o.data.polygons), dtype=bool))
    return o


def masonry():
    return R.choice(('wild_stone', 'wild_stone', 'wild_slab_old', 'wild_slab'))


def lay(part, w, d, h, x, y, z, turn, tilt=0.018, seg=1):
    place(part, cuboid(w, d, h, 0.014, seg), (x, y, z), (R.uniform(-tilt, tilt), R.uniform(-tilt, tilt), turn + R.uniform(-tilt, tilt)))


# ── 땅과 절벽 ─────────────────────────────────────────────────────

ANG = 520


def top():
    v, f, uv, luv = [], [], [], []
    rows = 80
    for j in range(rows + 1):
        for i in range(ANG):
            a = math.tau * i / ANG
            x, y = at(a, rim(a) * (j / rows) ** 0.8)
            v.append((x, y, height(x, y)))
            g = gap(x, y)
            bare = 0.46 + 0.85 * noise.noise(Vector((x * 0.42 + 3, y * 0.42, 1))) + 0.5 * noise.noise(Vector((x * 1.5, y * 1.5, 4)))
            bare += 0.7 * (1 - smooth(0.2, 1.3, g)) + 0.45 * (1 - smooth(6.5, 9.0, math.hypot(x, y)))
            uv.append((min(1, max(0, bare)), 0.35))
    for j in range(rows):
        for i in range(ANG):
            k = (i + 1) % ANG
            q = (j * ANG + i, j * ANG + k, (j + 1) * ANG + k, (j + 1) * ANG + i)
            s, r = way(v[q[0]][0], v[q[0]][1])
            if 2 < s < LAST - 2 and R_IN + 0.5 < r < R_OUT - 0.9 and not in_alcove(s, r, 0.6):
                continue        # 계단 띠에 덮여 보이지 않는다
            f.append(tuple(reversed(q)))
            luv += [uv[c] for c in reversed(q)]
    return wild.mesh_obj('top', v, f, luv)


def under():
    """가장자리에서 아래로 좁아지는 바위 뿌리. 층진 결이 옆으로 흐른다."""
    v, f, luv = [], [], []
    rows = 84
    for j in range(rows + 1):
        t = j / rows
        for i in range(ANG):
            a = math.tau * i / ANG
            ca, sa = math.cos(a), math.sin(a)
            deep = 13.5 + 2.6 * noise.noise(Vector((ca * 1.6, sa * 1.6, 9))) + 1.8 * noise.noise(Vector((ca * 4, sa * 4, 3)))
            r = rim(a)
            z = -deep * t
            # 위쪽은 곧거나 조금 불룩하다. 처음부터 좁아지면 앞면이 모두 아래를 보아 달빛이 닿지 않는다
            body = 1 + 0.040 * math.sin(math.pi * min(1, t / 0.36)) - 0.84 * max(0.0, (t - 0.20) / 0.80) ** 1.35
            p = Vector((ca * r * body, sa * r * body, z))
            k = smooth(0.0, 0.08, t)
            rock = 0.95 * noise.noise(Vector((p.x * 0.36, p.y * 0.36, z * 0.50))) + 0.46 * noise.noise(Vector((p.x * 1.0, p.y * 1.0, z * 2.0)))
            ledge = abs(noise.noise(Vector((p.x * 0.5 + 7, p.y * 0.5, z * 1.9 + 0.3 * p.x)))) * 0.75
            rock += 0.14 * noise.noise(Vector((p.x * 3.1, p.y * 3.1, z * 4.4)))
            d = (rock + ledge - 0.12) * k
            v.append((p.x + ca * d, p.y + sa * d, height(*at(a, r)) if j == 0 else LOW + z - 0.24))
    for j in range(rows):
        for i in range(ANG):
            k = (i + 1) % ANG
            f.append((j * ANG + i, j * ANG + k, (j + 1) * ANG + k, (j + 1) * ANG + i)[::-1])
            u0, u1 = i / ANG * 23, (i + 1) / ANG * 23
            luv += [(u0, -j * 0.042), (u1, -j * 0.042), (u1, -(j + 1) * 0.042), (u0, -(j + 1) * 0.042)][::-1]
    return wild.mesh_obj('under', v, f, luv)


S.add('wild_ground', top())
S.add('wild_cliff', under())

# 앞에서 보이는 가장자리에는 실제 절벽 스캔을 덧댄다
faces = [wild.scan(MODEL, n, 4600)[0] for n in ('rock_face_01', 'rock_face_02')]
for row, (n, z, back, lo, hi) in enumerate(((21, 0.0, 0.0, -192, 10), (16, -2.9, 0.9, -184, 4), (11, -5.8, 2.6, -168, -12))):
    for i in range(n):
        a = math.radians(lo + (hi - lo) * (i + 0.5) / n + R.uniform(-2, 2))
        k = R.randrange(2)
        o = faces[k]
        s = R.uniform(0.96, 1.22) * (1.0 if k == 0 else 1.45) * (1 - 0.05 * row)
        x, y = at(a, rim(a) - 0.72 * s - back * 0.6)
        S.add(f'wild_face{k + 1}', wild.instance(o, (x, y, LOW + z - o['size'][2] * s - R.uniform(0.02, 0.22)),
                                                (R.uniform(-0.06, 0.10), R.uniform(-0.10, 0.10), a + math.pi / 2), s))

# ── 포석 ─────────────────────────────────────────────────────────


def slab(pts, z, part):
    lift = [Vector((p[0], p[1])) for p in pts]
    c = sum(lift, Vector((0, 0))) / len(lift)
    o = wild.apply(wild.bevel(wild.prism([p - c for p in lift], -0.16, 0.0), 0.022, 1, 30))
    wild.box_uv(o, 0.42 if part != 'wild_slab_old' else 0.30, (R.uniform(0, 1), R.uniform(0, 1)))
    o.data.polygons.foreach_set('use_smooth', np.zeros(len(o.data.polygons), dtype=bool))
    place(part, o, (c.x, c.y, z), (R.uniform(-0.022, 0.022), R.uniform(-0.022, 0.022), 0))


def pave(pts, keep, base=0.0, part=None):
    """남아 있을 몫(keep)으로 포석 하나를 깐다. 성한 것·금 간 것·가라앉은 것이 섞인다."""
    if R.random() > keep:
        return
    pts = [Vector((x + R.uniform(-0.022, 0.022), y + R.uniform(-0.022, 0.022))) for x, y in pts]
    z = base + R.uniform(0.0, 0.018) - (0.045 * R.random() if R.random() > keep else 0)
    part = part or ('wild_slab_old' if R.random() < 0.30 else 'wild_slab')
    if len(pts) == 4 and R.random() < 0.20:
        # 금: 마주 보는 두 변 위의 점을 잇는다
        t, u = R.uniform(0.3, 0.7), R.uniform(0.3, 0.7)
        p, q = pts[0].lerp(pts[1], t), pts[3].lerp(pts[2], u)
        w = (pts[1] - pts[0]).normalized() * 0.012
        slab([pts[0], p - w, q - w, pts[3]], z, part)
        slab([p + w, pts[1], pts[2], q + w], z - R.uniform(0, 0.015), part)
    else:
        slab(pts, z, part)


def arc(r0, r1, a0, a1, pad=0.018, c=(0.0, 0.0), seg=1):
    """고리의 한 조각(시계 반대 방향). seg = 둥근 변을 나누는 수."""
    g0, g1 = pad / max(0.3, r0), pad / r1
    u = [k / seg for k in range(seg + 1)]
    way_ = [(r0 + pad, a1 - g0 + (a0 - a1 + 2 * g0) * k) for k in u] + [(r1 - pad, a0 + g1 + (a1 - a0 - 2 * g1) * k) for k in u]
    return [(c[0] + math.cos(b) * q, c[1] + math.sin(b) * q) for q, b in way_]


def rings(r, end, keep, base, length=(0.86, 1.06), skip=None):
    """동심원으로 까는 포석. keep(x, y) = 남아 있을 몫, 0 이면 비운다."""
    while r < end - 0.25:
        w = R.uniform(0.58, 0.78)
        if end - r - w < 0.4:
            w = end - r
        n = int(math.tau * (r + w / 2) / R.uniform(*length))
        shift = R.uniform(0, 1)
        for i in range(n):
            a0, a1 = math.tau * (i + shift) / n, math.tau * (i + 1 + shift) / n
            x, y = at((a0 + a1) / 2, r + w / 2)
            if not (skip and skip(x, y)):
                pave(arc(r, r + w, a0, a1), keep(x, y), base)
        r += w


# 사람이 모이는 자리의 바닥은 성하고, 그 사이는 흙과 마른 풀이 덮었다
CAMPS = ((-7.4, -0.8, 2.4), (-5.4, 7.0, 2.9), (0.4, 9.4, 2.6), (9.0, 0.6, 2.6), (5.8, -7.4, 1.8), (-9.6, -7.4, 2.6), (7.6, 6.4, 2.4))


def floor_left(x, y):
    d = math.hypot(x, y)
    camp = max(1 - smooth(r * 0.5, r * 1.25, math.hypot(x - cx, y - cy)) for cx, cy, r in CAMPS)
    old = 0.60 + 0.62 * noise.noise(Vector((x * 0.38, y * 0.38, 7))) - 0.45 * smooth(8.0, 12.5, d) * (1 if way(x, y)[0] < 0 or way(x, y)[0] > LAST else 0.35)
    return max(0.0, min(0.97, max(old, 0.94 * camp, 0.92 * (1 - smooth(6.4, 7.6, d)))))


rings(2.24, R_COURT + 0.02, lambda x, y: 0.99, 0.0)
rings(6.42, 12.3, floor_left, LOW, skip=lambda x, y: (y < 0 and abs(x) < 1.45) or gap(x, y) < 0.75 or (0 <= way(x, y)[0] <= LAST and math.hypot(x, y) > R_IN - 0.25) or in_tower(x, y, 0.3))
y = -16.2
while y < -6.4:
    d = R.uniform(0.52, 0.72)
    w = 1.62 if y < -12.2 else 1.36
    cuts = sorted([-w, w, R.uniform(-0.55, -0.15) * w, R.uniform(0.25, 0.60) * w])
    for x0, x1 in zip(cuts, cuts[1:]):
        pave([(x0 + 0.018, y + 0.018), (x1 - 0.018, y + 0.018), (x1 - 0.018, y + d - 0.018), (x0 + 0.018, y + d - 0.018)], 0.96 if y > -14.6 else 0.88, LOW)
    y += d

def ring_stones(r0, r1, z0, z1, n, part, tris=520):
    for i in range(n):
        a0, a1 = math.tau * i / n + 0.012, math.tau * (i + 1) / n - 0.012
        arc = [a0 + (a1 - a0) * k / 3 for k in range(4)]
        pts = [(math.cos(a) * r1, math.sin(a) * r1) for a in arc] + [(math.cos(a) * r0, math.sin(a) * r0) for a in reversed(arc)]
        o = worn(wild.prism(pts, z0, z1 + R.uniform(-0.012, 0.012)), 0.05, 0.010, 3, 0.10, tris)
        place(part, o)


for k, (r0, r1, z) in enumerate(COURT_STEPS):
    ring_stones(r0, r1 + 0.05, z - 0.36, z, 24 + 4 * k, R.choice(('wild_stone', 'wild_slab_old')), 420)

# ── 끊긴 다리 ─────────────────────────────────────────────────────

END = -16.4


def bridge():
    for layer in range(5):
        z = LOW - 0.20 - 0.40 * (layer + 1)
        back = 0.35 * layer ** 1.6 * 0.42
        x = -1.92 + 0.06 * layer
        while x < 1.80:
            w = R.uniform(0.42, 0.72)
            # 부러진 끝은 층마다 들쭉날쭉하고, 아래층일수록 안쪽으로 물러난 홍예가 된다
            tip = END + back + R.uniform(-0.28, 0.30)
            for k in range(6):
                place(R.choice(('wild_stone', 'wild_stone', 'wild_slab_old')), cuboid(w - 0.03, 0.62, 0.38), (x + w / 2, tip + 0.31 + 0.64 * k, z), (R.uniform(-0.05, 0.05), R.uniform(-0.04, 0.04), R.uniform(-0.05, 0.05)))
            x += w
        for side in (-1, 1):
            y = END + back + 2.0
            while y < -12.4:
                place('wild_stone', cuboid(0.5, 0.74, 0.38), (side * 1.62, y, z), (0, 0, R.uniform(-0.03, 0.03)))
                y += 0.77
    # 난간
    for side in (-1, 1):
        y = -12.7
        while y > END + 0.5:
            d = R.uniform(0.52, 0.80)
            if R.random() < 0.80:
                h = R.uniform(0.30, 0.42) if R.random() < 0.75 else R.uniform(0.14, 0.24)
                place(R.choice(('wild_stone', 'wild_slab_old')), cuboid(0.30, d - 0.03, h), (side * 1.76, y - d / 2, LOW - 0.05), (R.uniform(-0.03, 0.03), R.uniform(-0.04, 0.04), R.uniform(-0.05, 0.05)))
            S.block(side * 1.84, y - d / 2, 0.20)
            y -= d
    # 끝에서 떨어져 나가 떠 있는 디딤돌
    for x, y, z, s in ((0.30, -19.1, 0.55, 1.15), (-0.55, -20.9, 0.05, 0.95), (0.65, -22.6, -0.35, 0.8), (-0.2, -24.5, -1.0, 0.62), (1.9, -19.6, -0.7, 0.5), (-2.1, -18.6, -0.2, 0.55)):
        for _ in range(4 if s > 0.7 else 1):
            w = R.uniform(0.5, 0.8) * s
            place(R.choice(('wild_stone', 'wild_slab_old')), cuboid(w, w * R.uniform(0.7, 1.0), 0.34 * s), (x + R.uniform(-0.42, 0.42) * s, y + R.uniform(-0.40, 0.40) * s, z + R.uniform(-0.10, 0.04)), (R.uniform(-0.16, 0.16), R.uniform(-0.16, 0.16), R.uniform(-0.5, 0.5)))


bridge()


# ── 어둠 제단 ─────────────────────────────────────────────────────


def scaled(k, build):
    """build 가 놓은 것들을 원점에서 k 배로 키운다."""
    count = {p: len(o) for p, o in S.parts.items()}
    lit, walls = len(S.candles), len(S.walk)
    build()
    m = Matrix.Scale(k, 4)
    for p, obs in S.parts.items():
        for o in obs[count.get(p, 0):]:
            o.matrix_world = m @ o.matrix_basis
    S.candles[lit:] = [(x * k, y * k, z * k) for x, y, z in S.candles[lit:]]
    S.walk[walls:] = [(x * k, y * k, r * k, b) for x, y, r, b in S.walk[walls:]]


def altar():
    ring_stones(1.18, 1.80, -0.12, 0.15, 11, 'wild_stone')
    ring_stones(0.20, 1.24, -0.12, 0.31, 7, 'wild_stone')
    base = worn(wild.prism([(-0.92, -0.52), (0.92, -0.52), (0.92, 0.52), (-0.92, 0.52)], 0.24, 0.47), 0.04, 0.010, 4, 0.14, 1600)
    place('wild_black', base)
    # 가운데 틈에서 갈라진 두 덩이. 틈은 위로 갈수록 벌어지고 삐뚤빼뚤하다
    crack = [(-0.03, -0.46), (0.10, -0.26), (-0.07, -0.05), (0.06, 0.15), (-0.05, 0.46)]
    for side in (-1, 1):
        edge = [(x + side * 0.050, y) for x, y in crack]
        out = [(side * 0.74, 0.40), (side * 0.74, -0.40)]
        body = edge + out if side > 0 else edge + out
        b = worn(wild.prism(body if side < 0 else body[::-1], 0.42, 1.06), 0.036, 0.009, 4, 0.12, 2600)
        place('wild_black', b, rot=(0, side * -0.012, 0))
        edge = [(x + side * 0.075, y * 1.20) for x, y in crack]
        out = [(side * 0.98, 0.56), (side * 0.98, -0.56)]
        t = worn(wild.prism((edge + out) if side < 0 else (edge + out)[::-1], 1.03, 1.22), 0.034, 0.010, 4, 0.16, 3000)
        place('wild_black', t, (side * 0.012, 0, 0), (0, side * 0.030, 0))
    # 틈 속: 까만 안벽과 바닥에서 올라오는 희미한 빛
    place('wild_void', wild.prism([(-0.30, -0.40), (0.30, -0.40), (0.30, 0.42), (-0.30, 0.42)], 0.40, 0.66))
    v, f, uv = [], [], []
    for i in range(len(crack) - 1):
        (x0, y0), (x1, y1) = crack[i], crack[i + 1]
        n = len(v)
        v += [(x0 - 0.05, y0, 1.00), (x0 + 0.05, y0, 1.00), (x1 + 0.05, y1, 1.00), (x1 - 0.05, y1, 1.00)]
        f.append((n, n + 1, n + 2, n + 3))
        k0, k1 = (0.25 if i == 0 else 1.0), (0.25 if i == len(crack) - 2 else 1.0)
        uv += [(k0, 0), (k0, 0), (k1, 0), (k1, 0)]
    S.add('glow_altar', wild.mesh_obj('seam', v, f, uv, smooth=False))
    S.block(0, 0, 1.62)


def candle(x, y, z, h=None, r=None, lit=True):
    h, r = h or R.uniform(0.10, 0.28), r or R.uniform(0.030, 0.048)
    t = wild.Tubes()
    k = R.uniform(0, 9)
    drip = lambda u, a, p: 1 + 0.22 * max(0, noise.noise(Vector((math.cos(a) * 1.6 + k, math.sin(a) * 1.6, p.z * 3)))) + 0.55 * (1 - u) ** 5
    t.tube([(x, y, z - 0.01), (x, y, z + h * 0.35), (x, y, z + h * 0.7), (x, y, z + h * 0.93), (x, y, z + h)], [r, r, r * 0.96, r, r * 0.74], 9, vscale=2, lobes=drip)
    S.add('wild_wax', t.obj('candle'))
    if lit:
        S.candles.append((x, y, z + h + 0.015))


def cluster(x, y, z, n, spread, lit=0.7):
    """바닥이나 턱에 모아 세운 초."""
    for _ in range(n):
        a, r = R.uniform(0, math.tau), spread * math.sqrt(R.random())
        candle(x + math.cos(a) * r, y + math.sin(a) * r, z, h=R.uniform(0.06, 0.26), lit=R.random() < lit)


def altar_all():
    altar()
    for x, y, z in ((-0.78, 0.30, 1.22), (-0.62, 0.40, 1.22), (-0.86, 0.12, 1.21), (0.80, 0.34, 1.22), (0.66, 0.24, 1.22), (0.88, -0.28, 1.21), (-0.84, -0.36, 1.21)):
        candle(x, y, z)
    for a, r, z in ((205, 1.02, 0.31), (214, 1.10, 0.31), (221, 1.50, 0.15), (230, 1.60, 0.15), (237, 1.42, 0.15), (318, 1.05, 0.31), (327, 1.50, 0.15), (334, 1.12, 0.31), (341, 1.58, 0.15), (152, 1.52, 0.15), (30, 1.50, 0.15), (38, 1.60, 0.15)):
        a = math.radians(a)
        candle(math.cos(a) * r, math.sin(a) * r, z, h=R.uniform(0.07, 0.24), lit=R.random() < 0.80)


scaled(1.24, altar_all)
S.lamps.append({'at': (0, -0.7, 1.75), 'radius': 400, 'color': [255, 178, 104], 'power': 1.0, 'flicker': 0.18})
for a in (52, 128, 218, 322):
    x, y = at(math.radians(a), 4.62)
    cluster(x, y, 0.307, 4, 0.30, 0.8)

# ── 비석 ─────────────────────────────────────────────────────────


def gothic(w, spring, rise, n=9):
    """뾰족한 홍예 윤곽(아래 왼쪽부터 시계 반대)."""
    right = []
    # 반지름 q 인 두 호가 가운데 꼭대기에서 만난다
    q = (rise * rise + (w / 2) ** 2) / w
    c = w / 2 - q
    end = math.asin(min(1, rise / q))
    for i in range(n + 1):
        t = end * i / n
        right.append((c + q * math.cos(t), spring + q * math.sin(t)))
    return [(-w / 2, 0), (w / 2, 0)] + right + [(-x, y) for x, y in reversed(right[:-1])]


def shrink(pts, d):
    """볼록한 윤곽을 안쪽으로 d 만큼 줄인다."""
    cx, cy = sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts)
    out = []
    n = len(pts)
    for i, p in enumerate(pts):
        a, b = Vector(pts[i - 1]), Vector(pts[(i + 1) % n])
        t = (b - a).normalized()
        nrm = Vector((t.y, -t.x))
        if nrm.dot(Vector((p[0] - cx, p[1] - cy))) < 0:
            nrm = -nrm
        out.append((p[0] - nrm.x * d, p[1] - nrm.y * d))
    return out


def frame(outer, inner, z0, z1):
    """두 윤곽 사이의 테."""
    n = len(outer)
    v = [(*p, z0) for p in outer] + [(*p, z0) for p in inner] + [(*p, z1) for p in outer] + [(*p, z1) for p in inner]
    f = []
    for i in range(n):
        k = (i + 1) % n
        f += [(i, k, n + k, n + i)[::-1], (2 * n + i, 2 * n + k, 3 * n + k, 3 * n + i), (i, k, 2 * n + k, 2 * n + i), (n + i, n + k, 3 * n + k, 3 * n + i)[::-1]]
    return wild.mesh_obj('frame', v, f, smooth=False)


def script(width, top_z, rows, front):
    """돌에 새긴 줄글. 세로획이 늘어선 낡은 서체 느낌으로, 닳은 자리는 옅다."""
    v, f, uv = [], [], []

    def stroke(x0, z0, x1, z1, w, k):
        d = Vector((x1 - x0, z1 - z0)).normalized()
        s = Vector((-d.y, d.x)) * w
        n = len(v)
        v.extend([(x0 - s.x, front, z0 - s.y), (x0 + s.x, front, z0 + s.y), (x1 + s.x, front, z1 + s.y), (x1 - s.x, front, z1 - s.y)])
        f.append((n, n + 1, n + 2, n + 3))
        uv.extend([(k * R.uniform(0.7, 1), 0)] * 2 + [(k * R.uniform(0.7, 1), 0)] * 2)

    z = top_z
    for r in range(rows):
        x, end = -width / 2 + R.uniform(0, 0.03), width / 2 - (R.uniform(0.0, 0.05) if r < rows - 1 else width * 0.35)
        h = 0.105
        while x < end:
            for _ in range(R.randint(2, 5)):       # 한 낱말
                kind = R.random()
                k = 0.45 + 0.55 * max(0.0, min(1.0, 0.75 + noise.noise(Vector((x * 4, z * 4, 3)))))
                w = 0.0085
                lo, hi = z - h, z
                if kind < 0.16:
                    hi += 0.050
                elif kind < 0.28:
                    lo -= 0.045
                stroke(x, lo, x + 0.004, hi, w, k)
                stroke(x - 0.010, lo + 0.002, x + 0.017, lo + 0.012, w * 0.7, k)
                if kind > 0.35:
                    stroke(x + 0.003, z - 0.008, x + 0.034, z - 0.024, w * 0.75, k)
                    stroke(x + 0.034, z - 0.020, x + 0.034, z - h * R.uniform(0.75, 1.0), w, k)
                    if kind > 0.74:
                        stroke(x + 0.004, z - h * 0.55, x + 0.033, z - h * 0.48, w * 0.6, k)
                    x += 0.060
                else:
                    x += 0.030
                if x > end:
                    break
            x += 0.036
        z -= 0.215
    return wild.mesh_obj('script', v, f, uv, smooth=False)


def stone(chapter, part):
    """비석 하나. 챕터마다 생김이 다르고 안 열린 판은 비어 있다."""
    items = []
    if chapter == 0:        # 납골당: 테를 두른 뾰족 홍예
        out = gothic(0.98, 1.62, 0.78)
        body = worn(upright(wild.prism(out, -0.13, 0.10)), 0.042, 0.009, 3, 0.15, 3600)
        rim_ = worn(upright(frame(out, shrink(out, 0.13), 0.06, 0.17)), 0.032, 0.008, 4, 0.13, 3600)
        items += [('wild_stone', body), ('wild_stone', rim_)]
        face, w, tz = -0.105, 0.58, 1.72
    elif chapter == 1:      # 땅굴: 다듬지 않은 선돌, 뿌리가 감는다
        n = 13
        out = []
        for i in range(n):
            a = -math.pi / 2 + math.tau * i / n
            out.append((math.cos(a) * 0.56 * (1 + R.uniform(-0.12, 0.12)), 1.08 + math.sin(a) * 1.12 * (1 + R.uniform(-0.07, 0.07))))
        body = worn(upright(wild.prism(out, -0.24, 0.20)), 0.05, 0.05, 1.6, 0.22, 3600)
        items.append(('wild_slab_old', body))
        t = wild.Tubes()
        for k in range(4):
            side = R.choice((-1, 1))
            path = [Vector((side * R.uniform(0.35, 0.62), -0.24, -0.1))]
            for i in range(1, 9):
                u = i / 8
                path.append(Vector((side * (0.55 - 0.75 * u * R.uniform(0.6, 1.1)) + 0.07 * math.sin(i * 1.4 + k), -0.25 - 0.05 * math.sin(u * 3.1) + 0.05 * u, 0.1 + u * R.uniform(0.9, 1.7))))
            t.tube(path, [0.055 * (1 - 0.85 * i / 8) + 0.006 for i in range(9)], 6, rough=0.4, seed=k + part)
        items.append(('wild_root', t.obj('roots')))
        face, w, tz = -0.24, 0.5, 1.5
    elif chapter == 2:      # 첨탑: 좁고 높으며 끝이 부러졌다
        h = R.uniform(2.35, 2.80)
        cut = R.uniform(-0.20, 0.20)
        out = [(-0.42, 0), (0.42, 0), (0.33, h), (0.12, h + 0.30 + cut), (-0.05, h + 0.10 - cut * 0.5), (-0.33, h + 0.05 + cut)]
        body = worn(upright(wild.prism(out, -0.15, 0.13)), 0.042, 0.008, 3, 0.16, 3400)
        items.append(('wild_stone', body))
        for x in (-0.29, 0.29):
            rib = worn(upright(wild.prism([(x - 0.045, 0.05), (x + 0.045, 0.05), (x * 0.86 + 0.035, h - 0.12), (x * 0.86 - 0.035, h - 0.12)], 0.10, 0.20)), 0.03, 0.006, 4, 0.10, 700)
            items.append(('wild_stone', rib))
        face, w, tz = -0.135, 0.42, 1.9
    else:                   # 심연: 빛을 먹는 검은 판
        h = R.uniform(1.75, 2.25)
        out = [(-0.52, 0), (0.52, 0), (0.50, h + R.uniform(-0.25, 0.1)), (0.18, h + R.uniform(-0.1, 0.18)), (-0.16, h + R.uniform(-0.2, 0.1)), (-0.50, h + R.uniform(-0.1, 0.2))]
        body = worn(upright(wild.prism(out, -0.14, 0.12)), 0.050, 0.010, 3, 0.20)   # 넓고 반들거리는 면이라 줄이지 않는다(가림 값이 긴 세모로 번진다)
        items.append(('wild_black', body))
        face, w, tz = -0.125, 0.56, 1.5
    plinth = worn(wild.prism([(-0.68, -0.34), (0.68, -0.34), (0.68, 0.30), (-0.68, 0.30)], -0.14, 0.16), 0.045, 0.012, 3, 0.16, 1100)
    items.append(('wild_slab_old' if chapter == 1 else 'wild_stone', plinth))
    return items, face, w, tz


# ── 나선 계단 ─────────────────────────────────────────────────────


def core():
    """돌 틈 뒤를 채우는 속: 띠의 윗면·단의 앞면과 안팎의 벽."""
    parts = {'wild_core': ([], []), 'wild_vault': ([], [])}

    def quad(part, *pts):
        v, f = parts[part]
        f.append(tuple(range(len(v), len(v) + 4)))
        v.extend(pts)

    flat = sorted([(a, b, z) for a, b, z in STEPS] + [(a, b, z) for a, b, z in LANDINGS])
    radii = (R_IN + 0.12, R_IN + 1.0, R_IN + 1.75, R_OUT - 0.9, R_OUT - 0.1)
    for k, (a, b, z) in enumerate(flat):
        n = max(1, round((b - a) / 1.6))
        z -= 0.075
        for i in range(n):
            s0, s1 = a + (b - a) * i / n, a + (b - a) * (i + 1) / n
            for r0, r1 in zip(radii, radii[1:]):
                part = 'wild_vault' if in_alcove((s0 + s1) / 2, (r0 + r1) / 2, 0.45) else 'wild_core'
                quad(part, (*on(s1, r0), z), (*on(s0, r0), z), (*on(s0, r1), z), (*on(s1, r1), z))
            if not in_alcove((s0 + s1) / 2, R_IN, 0.45):
                r = R_IN + 0.24
                quad('wild_core', (*on(s1, r), LOW - 0.2), (*on(s0, r), LOW - 0.2), (*on(s0, r), z), (*on(s1, r), z))
            r = R_OUT - 0.16
            quad('wild_core', (*on(s0, r), LOW - 0.9), (*on(s1, r), LOW - 0.9), (*on(s1, r), z), (*on(s0, r), z))
        below = flat[k - 1][2] - 0.075 if k else LOW - 0.2
        if z > below:
            quad('wild_core', (*on(a, R_IN + 0.12), below), (*on(a, R_OUT - 0.1), below), (*on(a, R_OUT - 0.1), z), (*on(a, R_IN + 0.12), z))
    # 탑의 속
    n = 72
    for i in range(n):
        p, q = math.tau * i / n, math.tau * (i + 1) / n
        ring = lambda b, r, z: (TOWER[0] + math.cos(b) * r, TOWER[1] + math.sin(b) * r, z)
        quad('wild_core', ring(p, TR - 0.24, LOW - 1.6), ring(q, TR - 0.24, LOW - 1.6), ring(q, TR - 0.24, TOP - 0.08), ring(p, TR - 0.24, TOP - 0.08))
        quad('wild_core', ring(p, 0.01, TOP - 0.075), ring(p, TR - 0.24, TOP - 0.075), ring(q, TR - 0.24, TOP - 0.075), ring(q, 0.01, TOP - 0.075))
    for part, (v, f) in parts.items():
        o = wild.mesh_obj('core', v, f, smooth=False)
        wild.box_uv(o, 0.5)
        S.add(part, o)


core()

# 층참의 포석
for a, b, z in LANDINGS:
    if a >= LAST - 11:
        b = LAST
    r = R_IN + 0.38
    while r < R_OUT - 0.5:
        w = min(R.uniform(0.62, 0.86), R_OUT - 0.32 - r)
        if R_OUT - 0.32 - r - w < 0.35:
            w = R_OUT - 0.32 - r
        n = max(1, round(math.radians(b - a) * (r + w / 2) / R.uniform(0.90, 1.10)))
        cuts = [a] + [a + (b - a) * (i + R.uniform(-0.12, 0.12)) / n for i in range(1, n)] + [b]
        for s0, s1 in zip(cuts, cuts[1:]):
            m = on((s0 + s1) / 2, r + w / 2)
            if in_tower(*m, -0.35):
                continue
            pave(arc(r, r + w, math.radians(FIRST - s1), math.radians(FIRST - s0)), 1.0, z, 'wild_vault' if in_alcove((s0 + s1) / 2, r + w / 2, 0.45) else None)
        r += w

# 계단: 한 단이 돌 너덧 개다. 발이 닿는 가운데가 닳았다
for a, b, z in STEPS:
    cuts = [R_IN + 0.02]
    while cuts[-1] < R_OUT - 1.3:
        cuts.append(cuts[-1] + R.uniform(0.72, 1.05))
    cuts.append(R_OUT - 0.28)
    for r0, r1 in zip(cuts, cuts[1:]):
        pts = arc(r0, r1, math.radians(FIRST - b - 0.35), math.radians(FIRST - a), 0.010)
        o = worn(wild.prism(pts, z - 0.34, z + R.uniform(-0.016, 0.010)), 0.055, 0.012, 3, 0.13, 420)
        place('wild_vault' if in_alcove((a + b) / 2, r0, 0.45) else masonry(), o)

# 안쪽 옹벽
COURSE = 0.345
for row in range(16):
    z = LOW - 0.08 + row * COURSE
    s = R.uniform(-1.5, 0) if row % 2 else 0.0
    while s < LAST:
        w = R.uniform(0.46, 0.82)
        ds = math.degrees(w / R_IN)
        m = s + ds / 2
        s += ds
        h = min(COURSE, min(tread(max(0, m - ds / 2)), tread(m)) - 0.17 - z)
        if h < 0.12 or m < 0 or opening(m, z + h / 2 - LOW, 0.30) or in_tower(*on(m, R_IN + 0.13), -0.3):
            continue
        x, y = on(m, R_IN + 0.13 + R.uniform(-0.022, 0.022))
        lay('wild_vault' if in_alcove(m, R_IN, 0.45) else masonry(), w - 0.016, 0.38, h - 0.012, x, y, z, math.radians(FIRST - m - 90))
# 갓돌
for a, b, z in LANDINGS + STEPS:
    n = max(1, round(math.radians(b - a) * R_IN / 0.82))
    for i in range(n):
        m = a + (b - a) * (i + 0.5) / n
        x, y = on(m, R_IN + 0.12)
        if not in_tower(x, y, -0.2):
            # 벽보다 튀어나온 돌은 높이 지도에서 뺀다. 넣으면 그 아래 벽 전체가 제 그림자에 묻힌다
            lay('wild_vault', math.radians(b - a) * R_IN / n - 0.014, 0.56, 0.19, x, y, z - 0.17, math.radians(FIRST - m - 90), 0.010, 2)

# 버팀기둥: 옹벽을 받치는 세 토막. 위가 비스듬히 깎였다
PIERS = [s for s in np.arange(17.0, 208.0, 14.3) if not any(abs(s - c) * math.pi / 180 * R_IN < hw + 0.85 for c, hw, _, _ in ALCOVES.values())]
for s in PIERS:
    top_ = min(tread(s - 1.6), tread(s + 1.6)) - 0.42
    items = []
    z = LOW - 0.12
    for w, d, h in ((0.80, 0.74, 0.46), (0.60, 0.58, (top_ - LOW - 0.34) / 2), (0.58, 0.54, (top_ - LOW - 0.34) / 2)):
        o = worn(wild.prism([(-w / 2, -d), (w / 2, -d), (w / 2, 0.1), (-w / 2, 0.1)], 0, h - 0.012), 0.05, 0.010, 3, 0.15, 520)
        wild.move(o, (0, 0, z))
        items.append((R.choice(('wild_stone', 'wild_slab_old')), o))
        z += h
    cap = wild.mesh_obj('cap', [(-0.34, -0.60, 0), (0.34, -0.60, 0), (0.34, 0.1, 0), (-0.34, 0.1, 0), (-0.34, -0.60, 0.07), (0.34, -0.60, 0.07), (0.34, 0.0, 0.38), (-0.34, 0.0, 0.38)],
                        [(3, 2, 1, 0), (0, 1, 5, 4), (4, 5, 6, 7), (1, 2, 6, 5), (3, 0, 4, 7), (2, 3, 7, 6)], smooth=False)
    items.append(('wild_stone', wild.move(worn(cap, 0.045, 0.008, 3, 0.12, 420), (0, 0, z))))
    x, y = on(s, R_IN)
    group(items, (x, y, 0), math.radians(FIRST - s - 90))
    S.block(*on(s, R_IN - 0.35), 0.36)

# 안쪽 난간: 군데군데 떨어져 나간 짧은 기둥과 그 위를 잇는 돌
posts = [s for s in np.arange(1.2, 201.0, 3.35)]
have = {s: noise.noise(Vector((s * 0.09, 3.0, 1.0))) > -0.18 for s in posts}
for s, nxt in zip(posts, posts[1:] + [None]):
    z = tread(s) + 0.01
    if s < 11:
        have[s] = True
    if not have[s]:
        continue
    x, y = on(s, R_IN + 0.15)
    turn = math.radians(FIRST - s - 90)
    rail = 'wild_vault' if in_alcove(s, R_IN, 0.45) else 'wild_stone'
    lay(rail, 0.25, 0.25, 0.50, x, y, z, turn, 0.03, 2)
    lay('wild_vault', 0.33, 0.33, 0.09, x, y, z, turn, 0.02)
    if nxt and have.get(nxt) and abs(tread(nxt) - tread(s)) < 0.01 and R.random() < 0.80:
        m = (s + nxt) / 2
        x, y = on(m, R_IN + 0.15)
        lay(rail, math.radians(nxt - s) * R_IN - 0.02, 0.32, 0.15, x, y, z + 0.50, math.radians(FIRST - m - 90), 0.012, 2)
for s in np.arange(0.5, 11.0, 1.4):
    S.block(*on(float(s), R_IN + 0.12), 0.34)

# 바깥 난간벽: 낮게 허물어져 은하수가 보인다
for row in range(4):
    s = 0.0
    while s < LAST - 10:
        w = R.uniform(0.48, 0.80)
        ds = math.degrees(w / R_OUT)
        m = s + ds / 2
        s += ds
        tall = 0.42 + 0.95 * noise.noise(Vector((m * 0.11, 9.0, 2.0))) + 0.4 * noise.noise(Vector((m * 0.4, 1.0, 5.0)))
        x, y = on(m, R_OUT - 0.22 + R.uniform(-0.02, 0.02))
        if (row and row * 0.33 > tall) or in_tower(x, y, 0.1):
            continue
        lay(masonry(), w - 0.016, 0.42, 0.32, x, y, tread(m) - 0.06 + row * 0.33, math.radians(FIRST - m - 90))
for s in np.arange(0.0, LAST, 1.7):
    S.block(*on(float(s), R_OUT - 0.10), 0.42)
# 앞에서 보이는 바깥벽(남서쪽 계단 밑)
for row in range(9):
    z = LOW - 1.6 + row * COURSE
    s = R.uniform(0, 1)
    while s < 38:
        w = R.uniform(0.50, 0.84)
        ds = math.degrees(w / R_OUT)
        m = s + ds / 2
        s += ds
        h = min(COURSE, tread(max(0, m - 1)) - 0.07 - z)
        if h > 0.12:
            lay(masonry(), w - 0.016, 0.40, h - 0.012, *on(m, R_OUT - 0.20 + R.uniform(-0.02, 0.02)), z, math.radians(FIRST - m - 90))


def column(x, y, z, h, r=0.36, seed=0, base=True):
    """홈이 파인 기둥의 남은 토막. 끝은 비스듬히 부러졌다."""
    t = wild.Tubes()
    n = max(4, int(h / 0.45))
    lean = R.uniform(0, math.tau)
    path = [(0, 0, h * i / n) for i in range(n + 1)]
    t.tube(path, [r * (1 - 0.10 * i / n) for i in range(n + 1)], 48, ureps=2, vscale=0.5, lobes=lambda u, a, p: 1 - 0.055 * abs(math.sin(a * 6)) ** 0.6)
    o = t.obj('column')
    for q in o.data.vertices:
        if q.co.z > h * (n - 0.5) / n:
            q.co.z += 0.42 * r / 0.36 * (math.cos(math.atan2(q.co.y, q.co.x) - lean) * math.hypot(q.co.x, q.co.y) / r) + 0.10 * noise.noise(Vector((q.co.x * 7, q.co.y * 7, seed)))
    items = [('wild_stone', worn(o, 0.045, 0.010, 3, 0.16, 1500))]
    if base:
        items.append(('wild_stone', worn(wild.prism([(-r * 1.4, -r * 1.4), (r * 1.4, -r * 1.4), (r * 1.4, r * 1.4), (-r * 1.4, r * 1.4)], -0.1, 0.20), 0.05, 0.010, 3, 0.14, 420)))
        o = lathe([(r * 1.32, 0.20), (r * 1.36, 0.27), (r * 1.22, 0.34), (r * 1.12, 0.36), (r * 1.18, 0.42), (r * 1.02, 0.47)], 32)
        items.append(('wild_stone', o))
    group(items, (x, y, z), R.uniform(0, 6))


def lathe(profile, sides=14):
    t = wild.Tubes()
    t.tube([(0, 0, z) for _, z in profile], [r for r, _ in profile], sides, ureps=1, vscale=0.6)
    return t.obj('lathe')



for k, (s, h) in enumerate(((53.5, 3.0), (149.5, 1.7), (197.0, 3.6), (28.0, 1.25))):
    x, y = on(s, R_OUT - 0.62)
    column(x, y, tread(s) - 0.05, h, seed=k)
    S.block(x, y, 0.44)

# ── 층참의 비석 열둘 ──────────────────────────────────────────────

STONES = []
for i, s in enumerate((16.0, 28.5, 41.0, 65.5, 77.5, 89.5, 113.5, 125.5, 137.5, 161.5, 173.5, 185.5)):
    a = math.radians(FIRST - s)
    x, y = at(a, 14.18)
    # 가운데를 바라보되 글이 화면에서 읽히게 절반쯤 앞을 본다
    face_to = Vector((-x, -y)).normalized() * 0.55 + Vector((0, -1)) * 0.75
    turn = math.atan2(face_to.y, face_to.x) + math.pi / 2
    items, front, w, tz = stone(i // 3, i)
    if i == 0:
        items.append(('glow_name', script(w, tz, 6, front - 0.012)))
    m = Matrix.LocRotScale(Vector((x, y, tread(s))), wild.Euler((R.uniform(-0.035, 0.035), R.uniform(-0.03, 0.03), turn), 'XYZ'), Vector((1.08,) * 3))
    for part, o in items:
        o.matrix_world = m @ o.matrix_basis
        S.add(part, o)
    c, d = math.cos(turn), math.sin(turn)
    for t in (-0.42, 0, 0.42):
        S.block(x + c * t, y + d * t, 0.34)
    STONES.append((x, y, turn, tread(s)))
x, y, t, z = STONES[0]
S.lamps.append({'at': (x + math.sin(t) * 0.75, y - math.cos(t) * 0.75, z + 1.25), 'radius': 200, 'color': [255, 150, 60], 'power': 0.8, 'flicker': 0.10})
for i, (x, y, t, z) in enumerate(STONES):
    if i < 3 or R.random() < 0.35:
        cluster(x + math.sin(t) * 0.55 - math.cos(t) * 0.62, y - math.cos(t) * 0.55 - math.sin(t) * 0.62, z, 5 if i < 3 else 2, 0.20, 0.8 if i < 3 else 0.5)

# ── 동쪽 탑 ───────────────────────────────────────────────────────


def ring_at(b, r):
    return TOWER[0] + math.cos(b) * r, TOWER[1] + math.sin(b) * r


def outside(b):
    """탑 둘레의 그 방위가 계단 띠와 이어지지 않고 트였나."""
    s, r = way(*ring_at(b, TR + 0.30))
    return not (0 <= s <= LAST and R_IN - 0.1 < r < R_OUT)


for row in range(19):
    z = LOW - 1.7 + row * COURSE
    r = TR - 0.16 + 0.14 * max(0.0, 1 - row / 18)
    b = R.uniform(0, 0.2)
    while b < math.tau + 0.05:
        w = R.uniform(0.48, 0.84)
        db = w / r
        m = b + db / 2
        b += db
        h = min(COURSE, TOP - 0.18 - z)
        if h < 0.1 or not outside(m) or math.sin(m) > 0.55:
            continue
        # 남쪽 벽의 좁은 창
        if abs((m + 1.92 + math.pi) % math.tau - math.pi) * r < 0.34 and 3.0 < z + h / 2 < 4.1:
            continue
        lay(masonry(), w - 0.016, 0.42, h - 0.012, *ring_at(m, r + R.uniform(-0.022, 0.022)), z, m + math.pi / 2)
n = 26
for k in range(n):
    b = math.tau * (k + 0.5) / n
    if not outside(b):
        continue
    x, y = ring_at(b, TR + 0.03)
    lay('wild_vault', math.tau * TR / n - 0.014, 0.62, 0.19, x, y, TOP - 0.17, b + math.pi / 2, 0.010, 2)
    if math.sin(b) < 0.4:
        lay('wild_vault', 0.24, 0.40, 0.26, *ring_at(b, TR + 0.10), TOP - 0.44, b + math.pi / 2, 0.012, 2)
    if R.random() < 0.72:
        tall = R.choice((0.30, 0.34, 0.62))
        lay(masonry(), math.tau * TR / n * R.uniform(0.6, 0.96), 0.36, tall, *ring_at(b, TR - 0.10), TOP + 0.01, b + math.pi / 2, 0.03, 2)
    S.block(*ring_at(b, TR - 0.08), 0.36)
for r0, r1, m in ((0.02, 0.92, 5), (0.92, 1.70, 11), (1.70, TR - 0.26, 17)):
    for k in range(m):
        q = arc(max(r0, 0.02), r1, math.tau * k / m, math.tau * (k + 1) / m, 0.016, TOWER, 3)
        pave(q, 1.0, TOP)
for b in (-2.62, -1.40, -0.62):          # 탑을 받치는 버팀벽
    items = []
    for w, d, z0, z1 in ((0.86, 0.86, LOW - 1.8, LOW + 1.1), (0.72, 0.66, LOW + 1.1, LOW + 2.6), (0.60, 0.46, LOW + 2.6, LOW + 3.7)):
        o = worn(wild.prism([(-w / 2, -d), (w / 2, -d), (w / 2, 0.2), (-w / 2, 0.2)], z0, z1 - 0.012), 0.06, 0.012, 3, 0.16, 800)
        items.append((R.choice(('wild_stone', 'wild_slab_old')), o))
    group(items, (*ring_at(b, TR), 0), b + math.pi / 2)
    S.block(*ring_at(b, TR + 0.35), 0.42)
x, y = ring_at(-1.92, TR - 0.10)
for k in (-0.07, 0.08):
    candle(x + k, y, 3.0, h=0.2 + k)
S.lamps.append({'at': (*ring_at(-1.92, TR + 0.35), 3.5), 'radius': 120, 'color': [255, 160, 80], 'power': 0.6, 'flicker': 0.2})

# ── 신부의 문(탑 위) ──────────────────────────────────────────────


def bride_door(x, y, base, turn):
    items = []
    inner = gothic(1.56, 1.75, 1.15, 12)
    outer = gothic(2.20, 1.75, 1.56, 12)
    # 문짝: 널빤지 여덟 장과 쇠 띠
    for k in range(8):
        x0, x1 = -0.77 + 1.54 * k / 8, -0.77 + 1.54 * (k + 1) / 8
        d = 0.012 if k in (3, 4) else 0.004
        pts = wild.clip_poly(inner, x0 + d, x1 - 0.004 if k != 3 else x1 - 0.014)
        o = upright(wild.apply(wild.bevel(wild.prism(pts, -0.05, 0.02 + R.uniform(-0.006, 0.006)), 0.010, 1, 30)))
        wild.box_uv(o, 0.55, (R.uniform(0, 1), R.uniform(0, 1)), 2)
        items.append(('wild_door', o))
    for z in (0.42, 1.30, 2.05):
        for side in (-1, 1):
            w = 0.70 if z < 2 else 0.52
            pts = [(side * 0.04, z - 0.045), (side * w, z - 0.030), (side * (w + 0.03), z), (side * w, z + 0.030), (side * 0.04, z + 0.045)]
            o = upright(wild.apply(wild.bevel(wild.prism(pts if side > 0 else pts[::-1], 0.015, 0.045), 0.008, 1, 30)))
            wild.box_uv(o, 0.6)
            items.append(('wild_iron', o))
            for k in range(4):
                items.append(('wild_iron', wild.stud((side * (0.12 + k * 0.17) * w / 0.7, -0.046, z), (0, -1, 0), 0.026)))
    for side in (-1, 1):
        t = wild.Tubes()
        t.tube([(side * 0.15 + 0.085 * math.sin(math.tau * k / 14), -0.075 - 0.02 * (1 - math.cos(math.tau * k / 14)) / 2, 1.02 + 0.085 * math.cos(math.tau * k / 14)) for k in range(15)], [0.014] * 15, 6, cap=False)
        items.append(('wild_iron', t.obj('pull')))
    # 기둥 돌과 홍예석
    for side in (-1, 1):
        z = -0.1
        while z < 1.72:
            h = min(R.uniform(0.30, 0.44), 1.80 - z)
            o = worn(wild.prism([(-0.19, -0.30), (0.19, -0.30), (0.19, 0.26), (-0.19, 0.26)], 0, h - 0.012), 0.04, 0.008, 4, 0.14, 700)
            wild.move(o, (side * 0.95 + R.uniform(-0.012, 0.012), R.uniform(-0.015, 0.015), z), (0, 0, R.uniform(-0.03, 0.03)))
            items.append(('wild_stone', o))
            z += h
    n = len(inner)
    arch = list(range(2, n))
    for a, b in zip(arch, arch[1:]):
        if a % 2:
            continue
        b2 = min(b + 1, n - 1)
        pts = [inner[a], inner[b], inner[b2], outer[b2], outer[b], outer[a]]
        o = worn(upright(wild.prism(pts[::-1], -0.26, 0.30)), 0.04, 0.008, 4, 0.14, 800)
        items.append(('wild_vault', o))   # 홍예가 높이 지도에 들어가면 문짝이 통째로 그늘에 묻힌다
    # 문턱
    for k, (w, d, zt) in enumerate(((2.7, 1.25, 0.05), (2.3, 0.75, 0.14))):
        items.append(('wild_slab', worn(wild.prism([(-w / 2, -d), (w / 2, -d), (w / 2, 0.35), (-w / 2, 0.35)], -0.2, zt), 0.05, 0.010, 3, 0.14, 1500)))
    group(items, (x, y, base), turn)
    for t in np.arange(-1.15, 1.16, 0.38):
        S.block(x + math.cos(turn) * float(t), y + math.sin(turn) * float(t), 0.40)


DOOR = (15.15, 0.95)
bride_door(*DOOR, TOP + 0.02, -0.52)
for u, v, n in ((-1.35, -0.75, 5), (1.30, -0.80, 4), (-1.05, -1.25, 2)):
    cluster(DOOR[0] + math.cos(-0.52) * u - math.sin(-0.52) * v, DOOR[1] + math.sin(-0.52) * u + math.cos(-0.52) * v, TOP + 0.01, n, 0.20, 0.75)
# 탑 너머로 떠올라 간 계단 조각
for x, y, z, s in ((18.2, 1.0, 5.75, 0.95), (19.5, 1.9, 6.25, 0.78), (20.6, 3.0, 6.8, 0.6), (21.4, 4.3, 7.4, 0.42)):
    for _ in range(4 if s > 0.7 else 2):
        w = R.uniform(0.6, 0.9) * s
        place(masonry(), cuboid(w, w * R.uniform(0.7, 1.0), 0.30 * s, seg=2), (x + R.uniform(-0.40, 0.40) * s, y + R.uniform(-0.40, 0.40) * s, z + R.uniform(-0.08, 0.04)), (R.uniform(-0.12, 0.12), R.uniform(-0.12, 0.12), R.uniform(-0.5, 0.5)))

# ── 옹벽의 벽감 ───────────────────────────────────────────────────


def planks(x0, x1, y0, y1, z0, z1, grain, part='wild_wood'):
    return part, wild.board([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], z0, z1, R, grain=grain)


def alcove(key, inside):
    """벽감 하나. 안의 좌표는 x = 벽을 따라, -y = 뜰 쪽, z = 본바닥 위. inside(items, 자리 바꾸기) 가 안을 채운다."""
    s, hw, spring, rise = ALCOVES[key]
    items = []
    inner, outer = gothic(2 * hw, spring, rise, 10), gothic(2 * hw + 0.62, spring, rise + 0.36, 10)
    n = len(inner)
    for a, b in zip(range(2, n), range(3, n)):
        if a % 2:
            continue
        b2 = min(b + 1, n - 1)
        o = worn(upright(wild.prism([inner[a], inner[b], inner[b2], outer[b2], outer[b], outer[a]][::-1], -0.30, 0.13)), 0.045, 0.008, 4, 0.14, 700)
        items.append(('wild_vault', o))
    for side in (-1, 1):
        z = -0.1
        while z < spring - 0.02:
            h = min(R.uniform(0.30, 0.44), spring + 0.02 - z)
            o = worn(wild.prism([(-0.17, -0.13), (0.17, -0.13), (0.17, 0.34), (-0.17, 0.34)], 0, h - 0.012), 0.045, 0.008, 4, 0.14, 600)
            items.append(('wild_stone', wild.move(o, (side * (hw + 0.16), 0, z), (0, 0, R.uniform(-0.03, 0.03)))))
            z += h
        for row in range(int((spring + 0.5) / 0.34)):      # 옆벽
            for k in range(2):
                items.append(('wild_core', wild.move(cuboid(0.60, 0.3, 0.32), (side * (hw + 0.20), 0.62 + 0.62 * k, row * 0.34 - 0.05), (0, 0, math.pi / 2))))
    for row in range(int((spring + rise * 0.7) / 0.34) + 1):      # 뒷벽
        x = -hw - 0.2 + (0.3 if row % 2 else 0)
        while x < hw + 0.2:
            w = R.uniform(0.44, 0.74)
            items.append((R.choice(('wild_slab', 'wild_slab', 'wild_stone')), wild.move(cuboid(w - 0.016, 0.3, 0.33), (x + w / 2, 1.46 + R.uniform(-0.02, 0.02), row * 0.34 - 0.05))))
            x += w
    y = -0.12
    while y < 1.3:
        d = R.uniform(0.44, 0.60)
        cut = R.uniform(-0.3, 0.3) * hw
        for x0, x1 in ((-hw - 0.02, cut), (cut, hw + 0.02)):
            o = wild.apply(wild.bevel(wild.prism([(x0 + 0.014, y + 0.014), (x1 - 0.014, y + 0.014), (x1 - 0.014, y + d - 0.014), (x0 + 0.014, y + d - 0.014)], -0.16, 0.015 + R.uniform(-0.01, 0.01)), 0.02, 1, 30))
            wild.box_uv(o, 0.42, (R.random(), R.random()))
            items.append(('wild_slab', o))
        y += d
    x, y = on(s, R_IN)
    turn = math.radians(FIRST - s - 90)
    out = lambda u, v, z: (x + math.cos(turn) * u - math.sin(turn) * v, y + math.sin(turn) * u + math.cos(turn) * v, LOW + z)
    inside(items, out)
    group(items, (x, y, LOW), turn)
    return out


def lantern(items, at_, turn=0.4, size=0.62):
    for o in wild.scan(MODEL, 'wooden_lantern_01', 2600):
        items.append(('wild_lantern', wild.instance(o, at_, (0, 0, turn), size)))


def urn(items, x, y, z, s, tilt=0.05):
    o = lathe([(0.10, 0), (0.17, 0.06), (0.215, 0.20), (0.19, 0.33), (0.11, 0.41), (0.10, 0.45), (0.13, 0.48), (0.10, 0.475), (0.05, 0.40)], 16)
    items.append(('wild_clay', wild.move(o, (x, y, z), (R.uniform(-tilt, tilt), R.uniform(-tilt, tilt), 0), s)))


def keeper(items, out):
    """무덤지기의 작업대: 비석을 새기는 연장과 기대 둔 관 널."""
    for k in range(3):
        items.append(planks(-0.92 + R.uniform(-0.02, 0.02), 0.50, 0.66 + 0.19 * k, 0.66 + 0.19 * (k + 1) - 0.008, 0.80, 0.86 + R.uniform(-0.005, 0.005), 0))
    for ux in (-0.82, 0.40):
        for uy in (0.72, 1.16):
            items.append(planks(ux - 0.05, ux + 0.05, uy - 0.05, uy + 0.05, -0.02, 0.80, 2))
    # 새기다 만 작은 돌판과 망치, 정
    o = worn(wild.prism([(-0.24, -0.17), (0.24, -0.17), (0.24, 0.17), (-0.24, 0.17)], 0, 0.09), 0.03, 0.006, 4, 0.12, 420)
    items.append(('wild_slab_old', wild.move(o, (-0.42, 0.92, 0.86), (0, 0, 0.18))))
    t = wild.Tubes()
    t.tube([(0.02, 0.80, 0.885), (0.20, 0.94, 0.885), (0.30, 1.02, 0.885)], [0.016, 0.015, 0.014], 6)
    t.tube([(-0.12, 0.74, 0.875), (-0.02, 0.98, 0.875)], [0.012, 0.007], 6)
    # 벽에 세운 삽 자루와 긴 막대
    t.tube([(0.74, 0.62, 0.42), (0.80, 0.98, 1.10), (0.84, 1.26, 1.72)], [0.026, 0.024, 0.024], 7)
    items.append(('wild_root', t.obj('handles')))
    o = wild.apply(wild.bevel(wild.prism([(-0.14, -0.34), (0.0, -0.42), (0.14, -0.34), (0.15, 0.06), (-0.15, 0.06)], 0, 0.02), 0.006, 1, 30))
    wild.box_uv(o, 0.6)
    items.append(('wild_iron', wild.move(o, (0.735, 0.585, 0.38), (1.08, 0, 0.12))))
    items.append(('wild_iron', wild.move(cuboid(0.15, 0.07, 0.07, 0.004), (0.32, 1.03, 0.862), (0, 0, 0.65))))
    for k in range(3):
        items.append(('wild_wood', wild.move(planks(-0.13, 0.13, -0.9, 0.9, 0, 0.045, 1)[1], (-0.98 + 0.05 * k, 1.20 - 0.10 * k, 0.88), (math.pi / 2 - 0.16 - 0.03 * k, 0, 0.10 + 0.07 * k))))
    lantern(items, (0.34, 0.78, 0.86), 0.7, 0.55)
    S.candles.append(out(0.34, 0.78, 0.985))
    for ux, uy in ((-0.80, 1.10), (-0.72, 1.16), (-0.02, 1.14)):
        candle(*out(ux, uy, 0.855), h=R.uniform(0.09, 0.2))
    S.lamps.append({'at': out(0.10, 0.10, 1.30), 'radius': 230, 'color': [255, 172, 98], 'power': 1.0, 'flicker': 0.15})
    for ux in (-0.9, -0.45, 0, 0.45, 0.9):
        S.block(*out(ux, 0.95, 0)[:2], 0.40)


def urns(items, out):
    """이름 없는 이들의 유골함을 얹은 돌 시렁."""
    for z in (0.62, 1.32):
        items.append(('wild_stone', wild.move(worn(wild.prism([(-1.02, 0), (1.02, 0), (1.02, 0.46), (-1.02, 0.46)], 0, 0.11), 0.045, 0.009, 4, 0.14, 700), (0, 0.86, z))))
        for side in (-0.80, 0.80):
            items.append(('wild_stone', wild.move(cuboid(0.18, 0.34, 0.24, seg=2), (side, 1.12, z - 0.24))))
        x = -0.84
        while x < 0.86:
            s = R.uniform(0.62, 0.95)
            if R.random() < 0.82:
                urn(items, x, 1.10 + R.uniform(-0.04, 0.05), z + 0.105, s)
            else:
                candle(*out(x, 1.02, z + 0.105), h=0.16)
            x += 0.24 * s + 0.16
    for ux, s in ((-0.72, 1.15), (-0.28, 0.9), (0.74, 1.25)):
        urn(items, ux, 0.95, 0.0, s)
    for ux in (-0.93, 0.02, 0.92):
        candle(*out(ux, 0.92, 1.425), h=0.18)
        candle(*out(ux + 0.06, 0.91, 0.725), h=0.12)
    S.lamps.append({'at': out(0.0, 0.05, 1.45), 'radius': 215, 'color': [255, 166, 92], 'power': 0.85, 'flicker': 0.16})
    for ux in (-0.8, -0.4, 0, 0.4, 0.8):
        S.block(*out(ux, 1.0, 0)[:2], 0.40)


def shrine(items, out):
    """계단 밑의 작은 촛불 자리."""
    items.append(('wild_black', wild.move(worn(wild.prism([(-0.42, -0.24), (0.42, -0.24), (0.42, 0.24), (-0.42, 0.24)], 0, 0.40), 0.04, 0.009, 4, 0.14, 700), (0, 0.95, 0))))
    for _ in range(9):
        candle(*out(R.uniform(-0.36, 0.36), 0.95 + R.uniform(-0.18, 0.18), 0.39), h=R.uniform(0.07, 0.30), lit=R.random() < 0.7)
    for _ in range(6):
        candle(*out(R.uniform(-0.5, 0.5), R.uniform(0.30, 0.62), 0.015), h=R.uniform(0.06, 0.16), lit=R.random() < 0.6)
    S.lamps.append({'at': out(0.0, 0.10, 0.95), 'radius': 150, 'color': [255, 160, 84], 'power': 0.85, 'flicker': 0.2})
    for ux in (-0.4, 0, 0.4):
        S.block(*out(ux, 0.75, 0)[:2], 0.45)


KEEPER = alcove('keeper', keeper)
alcove('urns', urns)
alcove('shrine', shrine)

# ── 관(남서쪽) ────────────────────────────────────────────────────

HERO = (-4.7, -8.9)
START = (-2.6, -7.5)
T = 0.10
for o, part in zip(wild.coffin_box(random.Random(100)), ('wild_wood', 'wild_iron', 'wild_cloth')):
    place(part, o, (*HERO, height(*HERO) - 0.02), (0, 0, T))
for o, part in zip(wild.coffin_lid(random.Random(200)), ('wild_wood', 'wild_iron', 'wild_scratch')):
    place(part, o, (HERO[0] - 0.98, HERO[1] - 0.10, height(HERO[0] - 1, HERO[1]) + 0.06), (math.pi + 0.02, 0.03, T + 0.16))
for t in (-0.62, 0, 0.62):
    S.block(HERO[0] - math.sin(T) * t, HERO[1] + math.cos(T) * t, 0.38)

# ── 앉을 자리 ─────────────────────────────────────────────────────


def chair():
    items = []
    for k in range(3):
        items.append(planks(-0.24, 0.24, -0.23 + 0.155 * k, -0.23 + 0.155 * (k + 1) - 0.006, 0.44, 0.475, 0))
    for sx in (-0.21, 0.21):
        items.append(planks(sx - 0.028, sx + 0.028, -0.22, -0.165, 0, 0.44, 2))
        items.append(('wild_wood', wild.move(planks(-0.028, 0.028, -0.028, 0.028, 0, 1.08, 2)[1], (sx, 0.20, 0), (-0.07, 0, 0))))
        items.append(planks(sx - 0.018, sx + 0.018, -0.19, 0.19, 0.16, 0.20, 1))
    for z in (0.66, 0.88):
        items.append(('wild_wood', wild.move(planks(-0.22, 0.22, -0.014, 0.014, 0, 0.13, 0)[1], (0, 0.205 + 0.07 * z, z))))
    return items


def bench(length=1.7):
    """돌 두 덩이에 관 널을 얹은 긴 의자."""
    items = []
    for sx in (-1, 1):
        items.append((R.choice(('wild_stone', 'wild_slab_old')), wild.move(worn(wild.prism([(-0.17, -0.20), (0.17, -0.20), (0.17, 0.20), (-0.17, 0.20)], -0.06, 0.41), 0.045, 0.012, 3, 0.18, 500), (sx * (length / 2 - 0.26), 0, 0), (0, 0, R.uniform(-0.1, 0.1)))))
    for k in range(2):
        items.append(planks(-length / 2 + R.uniform(-0.04, 0.04), length / 2 + R.uniform(-0.04, 0.04), -0.215 + 0.217 * k, -0.215 + 0.217 * (k + 1) - 0.008, 0.41, 0.465 + R.uniform(-0.004, 0.004), 0))
    return items


def sit(items, x, y, turn, wide):
    group(items, (x, y, height(x, y) + 0.055), turn)
    c, s = math.cos(turn), math.sin(turn)
    for t in np.arange(-wide, wide + 0.01, 0.4):
        S.block(x + c * float(t), y + s * float(t), 0.34)


def drape(w, d, seed, drop=0.0, z=0.0):
    """늘어뜨리거나 깔아 둔 천."""
    v, f, luv = [], [], []
    nx, ny = 20, 16
    for j in range(ny + 1):
        for i in range(nx + 1):
            u, t = i / nx - 0.5, j / ny - 0.5
            wrinkle = 0.030 * noise.noise(Vector((u * 5 + seed, t * 5, 0))) + 0.016 * noise.noise(Vector((u * 13, t * 9 + seed, 2)))
            over = max(0.0, abs(t) * d - 0.24) if drop else 0.0
            v.append((u * w * (1 + 0.06 * noise.noise(Vector((t * 4, seed, 1)))), t * d - math.copysign(over * 0.92, t), z + 0.030 + wrinkle - over * drop))
    for j in range(ny):
        for i in range(nx):
            q = (j * (nx + 1) + i, j * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i)
            f.append(q)
            luv += [(v[k][0] * 0.7, v[k][1] * 0.7) for k in q]
    return wild.mesh_obj('drape', v, f, luv)


# 화로와 둘러앉는 긴 의자(북서쪽)
HEARTH = (-5.35, 6.75)


def hearth(x, y):
    items = []
    o = lathe([(0.10, 0.34), (0.30, 0.38), (0.47, 0.50), (0.545, 0.66), (0.575, 0.68), (0.565, 0.70), (0.52, 0.69), (0.44, 0.60), (0.05, 0.58)], 28)
    items.append(('wild_iron', o))
    t = wild.Tubes()
    for k in range(4):
        a = math.tau * k / 4 + 0.5
        t.tube([(math.cos(a) * 0.52, math.sin(a) * 0.52, -0.02), (math.cos(a) * 0.40, math.sin(a) * 0.40, 0.22), (math.cos(a) * 0.46, math.sin(a) * 0.46, 0.50), (math.cos(a) * 0.60, math.sin(a) * 0.60, 0.74)], [0.040, 0.030, 0.028, 0.018], 7)
    t.tube([(math.cos(math.tau * k / 20) * 0.44, math.sin(math.tau * k / 20) * 0.44, 0.20) for k in range(21)], [0.020] * 21, 6, cap=False)
    items.append(('wild_iron', t.obj('legs')))
    # 숯과 타다 남은 장작
    v, f, uv = [(0, 0, 0.665)], [], []
    n = 18
    for k in range(n):
        a = math.tau * k / n
        v.append((math.cos(a) * 0.46, math.sin(a) * 0.46, 0.63 + 0.03 * noise.noise(Vector((k, 0, 1)))))
    for k in range(n):
        f.append((0, 1 + k, 1 + (k + 1) % n))
        uv += [(0.55, 0), (0.10 + 0.25 * R.random(), 0), (0.10, 0)]
    items.append(('glow_ember', wild.mesh_obj('ember', v, f, uv)))
    t = wild.Tubes()
    for k in range(6):
        a = k * 1.13 + 0.3
        t.tube([(math.cos(a) * 0.44, math.sin(a) * 0.44, 0.72), (math.cos(a) * 0.1, math.sin(a) * 0.1, 0.74 + 0.05 * k), (-math.cos(a) * 0.30, -math.sin(a) * 0.30, 0.74 + 0.03 * k)], [0.055, 0.052, 0.045], 8, rough=0.4, seed=k)
    items.append(('wild_core', t.obj('logs')))
    ring = [(wild.move(cuboid(0.46, 0.34, 0.20, seg=2), (math.cos(a) * 0.98, math.sin(a) * 0.98, -0.10), (0, 0, a + math.pi / 2))) for a in np.arange(0.2, math.tau, math.tau / 13)]
    items += [(masonry(), o) for o in ring]
    group(items, (x, y, LOW), 0)
    S.fires.append({'at': (x, y, LOW + 0.70), 'size': 1.18})
    S.lamps.append({'at': (x, y - 0.25, LOW + 1.55), 'radius': 330, 'color': [255, 146, 66], 'power': 1.25, 'flicker': 0.28})
    S.block(x, y, 0.98)


hearth(*HEARTH)
sit(bench(1.9), -7.35, 5.75, 1.18, 0.78)
sit(bench(1.8), -3.35, 8.15, -0.62, 0.72)
sit([('wild_stone', worn(wild.prism([(-0.34, -0.30), (0.30, -0.34), (0.36, 0.28), (-0.28, 0.33)], -0.1, 0.42), 0.05, 0.02, 3, 0.2, 700))], -5.75, 8.75, 0.3, 0.0)
sit([('wild_slab_old', worn(wild.prism([(-0.40, -0.28), (0.36, -0.30), (0.34, 0.30), (-0.36, 0.26)], -0.1, 0.40), 0.05, 0.02, 3, 0.2, 700))], -4.55, 4.95, -0.2, 0.0)
S.add('wild_canvas', wild.move(drape(0.62, 0.95, 3.0, 1.0, 0.465), (-7.18, 6.18, LOW), (0, 0, 1.18)))
# 작업대 앞의 의자
x, y, _ = KEEPER(-0.35, -0.72, 0)
sit(chair(), x, y, 2.75, 0.0)

# ── 모르그의 좌판(서쪽) ───────────────────────────────────────────


def stall(x, y, turn):
    items = []
    # 관 널로 짠 긴 상
    for k in range(4):
        o = wild.board([(-1.02 + R.uniform(-0.03, 0.03), -0.37 + 0.185 * k + 0.004), (1.02 + R.uniform(-0.03, 0.03), -0.37 + 0.185 * k + 0.004), (1.02, -0.37 + 0.185 * (k + 1) - 0.004), (-1.02, -0.37 + 0.185 * (k + 1) - 0.004)], 0.80, 0.85 + R.uniform(-0.006, 0.006), R, grain=0)
        items.append(('wild_wood', o))
    for sx in (-0.88, 0.88):
        for sy in (-0.28, 0.28):
            items.append(('wild_wood', wild.board([(sx - 0.05, sy - 0.05), (sx + 0.05, sy - 0.05), (sx + 0.05, sy + 0.05), (sx - 0.05, sy + 0.05)], -0.08, 0.80, R, grain=2)))
        items.append(('wild_wood', wild.board([(sx - 0.035, -0.28), (sx + 0.035, -0.28), (sx + 0.035, 0.28), (sx - 0.035, 0.28)], 0.62, 0.72, R)))
    # 앞으로 늘어진 천
    v, f, uv, luv = [], [], [], []
    nx, nz = 26, 9
    for j in range(nz + 1):
        for i in range(nx + 1):
            u, t = i / nx, j / nz
            fold = 0.022 * math.sin(u * 34 + 1.3 * math.sin(u * 7)) * t
            v.append((-0.82 + 1.5 * u, -0.385 - 0.012 - fold - 0.03 * t, 0.862 - 0.50 * t * (1 + 0.22 * noise.noise(Vector((u * 7, 0, 3))))))
            uv.append((u * 1.6, t * 0.6))
    for j in range(nz):
        for i in range(nx):
            q = (j * (nx + 1) + i, (j + 1) * (nx + 1) + i, (j + 1) * (nx + 1) + i + 1, j * (nx + 1) + i + 1)
            f.append(q)
            luv += [uv[k] for k in q]
    items.append(('wild_canvas', wild.mesh_obj('drape', v, f, luv)))
    # 뒤에 세운 장대 둘과 앞으로 기운 찢어진 차양
    poles = ((-1.18, 0.52, 2.35), (1.16, 0.55, 2.28), (-1.22, -0.62, 1.86), (1.20, -0.60, 1.78))
    t = wild.Tubes()
    for px, py, h in poles:
        t.tube([(px, py, -0.1), (px + 0.02, py, h * 0.5), (px, py + 0.01, h + 0.08)], [0.040, 0.036, 0.030], 7, vscale=0.8, rough=0.2, seed=px)
    items.append(('wild_root', t.obj('poles')))
    v, f, uv, luv = [], [], [], []
    n = 22
    for j in range(n + 1):
        for i in range(n + 1):
            u, w = i / n, j / n
            back, front = poles[0][2] * (1 - u) + poles[1][2] * u, poles[2][2] * (1 - u) + poles[3][2] * u
            z = back * (1 - w) + front * w - 0.20 * math.sin(math.pi * u) * (0.5 + 0.5 * w) - 0.07 * math.sin(math.pi * w)
            z += 0.022 * noise.noise(Vector((u * 6, w * 6, 1)))
            hang = max(0, w - 0.90) * 10
            z -= hang * (0.12 + 0.10 * abs(math.sin(u * 19)))
            v.append((-1.24 + 2.46 * u, 0.56 - 1.20 * min(w, 0.94), z))
            uv.append((u * 1.6, w * 0.9))
    for j in range(n):
        for i in range(n):
            q = (j * (n + 1) + i, (j + 1) * (n + 1) + i, (j + 1) * (n + 1) + i + 1, j * (n + 1) + i + 1)
            if noise.noise(Vector((i * 0.31, j * 0.31, 8))) > 0.46:
                continue        # 해진 구멍
            f.append(q)
            luv += [uv[k] for k in q]
    items.append(('wild_canvas', wild.mesh_obj('awning', v, f, luv)))
    # 물약
    for k in range(9):
        bx, by = -0.80 + 0.19 * k + R.uniform(-0.04, 0.04), R.uniform(-0.20, 0.12)
        s = R.uniform(0.85, 1.25)
        round_ = k % 3 != 1
        prof = [(0.055, 0), (0.078, 0.03), (0.080, 0.08), (0.055, 0.125), (0.024, 0.15), (0.022, 0.20), (0.030, 0.205), (0.028, 0.22)] if round_ else [(0.050, 0), (0.054, 0.02), (0.054, 0.15), (0.030, 0.18), (0.020, 0.20), (0.020, 0.25), (0.027, 0.26)]
        o = lathe(prof, 12)
        wild.move(o, (bx, by, 0.855), (0, 0, 0), s)
        items.append(('wild_glass', o))
        fill = prof[1:4] if round_ else prof[1:3]
        g = lathe([(r * 1.02, z) for r, z in fill], 12)
        g.data.uv_layers['uv'].data.foreach_set('uv', np.repeat(np.array([[R.uniform(0.05, 0.12), 0]], dtype=np.float32), len(g.data.loops), 0).ravel())
        wild.move(g, (bx, by, 0.855), (0, 0, 0), s)
        items.append(('glow_red' if k % 4 != 2 else 'glow_blue', g))
    # 부장품을 담은 항아리와 궤짝
    for ux, uy, s in ((-1.50, -0.15, 1.0), (-1.62, 0.42, 1.25), (1.52, 0.30, 1.1), (0.35, 0.62, 1.15)):
        o = lathe([(0.10, 0), (0.17, 0.06), (0.215, 0.20), (0.19, 0.33), (0.11, 0.41), (0.10, 0.45), (0.13, 0.48), (0.10, 0.475), (0.05, 0.40)], 16)
        wild.move(o, (ux, uy, -0.06), (R.uniform(-0.06, 0.06), R.uniform(-0.06, 0.06), 0), s)
        items.append(('wild_clay', o))
    for ux, uy, w, d, h in ((1.60, -0.28, 0.55, 0.42, 0.36), (-0.55, 0.72, 0.70, 0.46, 0.42)):
        for k in range(3):
            items.append(('wild_wood', wild.board([(ux - w / 2, uy - d / 2), (ux + w / 2, uy - d / 2), (ux + w / 2, uy + d / 2), (ux - w / 2, uy + d / 2)], -0.05 + h * k / 3 + 0.004, -0.05 + h * (k + 1) / 3 - 0.004, R, grain=0)))
    for o in wild.scan(MODEL, 'wooden_lantern_01', 2600):
        items.append(('wild_lantern', wild.instance(o, (0.86, -0.02, 0.855), (0, 0, 0.4), 0.62)))
    group(items, (x, y, height(x, y)), turn)
    c, s = math.cos(turn), math.sin(turn)
    put = lambda ux, uy: (x + c * ux - s * uy, y + s * ux + c * uy)
    S.candles.append((*put(0.86, -0.02), LOW + 0.855 + 0.14))
    S.lamps.append({'at': (*put(0.70, -0.30), LOW + 1.05), 'radius': 200, 'color': [255, 172, 96], 'power': 0.95, 'flicker': 0.16})
    for ux in (-1.5, -1.05, -0.6, -0.2, 0.2, 0.6, 1.05, 1.5):
        for uy in (-0.15, 0.35):
            S.block(*put(ux, uy), 0.36)


STALL = (-7.75, -1.0)
stall(*STALL, 0.24)
sit(chair(), -9.55, -2.35, 0.9, 0.0)

# ── 넋의 빈자리 넷(동쪽) ──────────────────────────────────────────


def seat():
    items = [('wild_stone', worn(wild.prism([(-0.42, -0.36), (0.42, -0.36), (0.42, 0.36), (-0.42, 0.36)], -0.1, 0.44), 0.045, 0.012, 3, 0.18, 1100))]
    back = gothic(0.86, 0.95, 0.46, 6)
    b = worn(upright(wild.prism(back, -0.11, 0.09)), 0.042, 0.010, 3, 0.18, 1800)
    wild.move(b, (0, 0.34, 0.0))
    items.append(('wild_stone', b))
    for side in (-1, 1):
        a = worn(wild.prism([(side * 0.42 - 0.07, -0.34), (side * 0.42 + 0.07, -0.34), (side * 0.42 + 0.07, 0.30), (side * 0.42 - 0.07, 0.30)], 0.36, 0.68), 0.04, 0.010, 4, 0.18, 500)
        items.append(('wild_stone', a))
    return items


SOULS = []
for k, deg in enumerate((27, 12, -3, -18)):
    a = math.radians(deg)
    x, y = at(a, 9.25)
    f = Vector((-x, -y)).normalized() * 0.55 + Vector((-0.05, -0.85))
    turn = math.atan2(f.y, f.x) + math.pi / 2
    group(seat(), (x, y, height(x, y) + 0.03), turn)
    S.block(x, y, 0.55)
    SOULS.append((x, y))
    if k % 2:
        cluster(x - 0.72, y - 0.35, LOW, 3, 0.14, 0.7)

# ── 쓰러진 기둥의 쉼터(남동쪽) ────────────────────────────────────

REST = (6.1, -7.5)


def drum(length, r=0.42):
    """눕힌 기둥 토막."""
    t = wild.Tubes()
    n = 5
    t.tube([(-length / 2 - 0.02, 0, 0), (-length / 2, 0, 0)] + [(-length / 2 + length * i / n, 0, 0) for i in range(1, n + 1)], [r * 0.2] + [r] * (n + 1), 44, ureps=2, vscale=0.5, lobes=lambda u, a, p: 1 - 0.055 * abs(math.sin(a * 6)) ** 0.6)
    return worn(t.obj('drum'), 0.05, 0.012, 3, 0.20, 1500)


for dx, dy, turn, length in ((-0.55, 0.55, 0.30, 1.55), (1.05, 0.98, 0.42, 1.15), (2.15, 1.75, 0.95, 0.8)):
    x, y = REST[0] + dx, REST[1] + dy
    place('wild_stone', drum(length), (x, y, LOW + 0.30), (R.uniform(0, 6), 0, turn))
    for t in np.arange(-length / 2 + 0.2, length / 2, 0.35):
        S.block(x + math.cos(turn) * float(t), y + math.sin(turn) * float(t), 0.42)
column(REST[0] - 2.0, REST[1] + 1.55, LOW - 0.02, 1.9, seed=9)
S.block(REST[0] - 2.0, REST[1] + 1.55, 0.48)
S.add('wild_canvas', wild.move(drape(1.7, 0.85, 7.0), (REST[0] - 0.35, REST[1] - 0.55, LOW), (0, 0, 0.22)))
S.add('wild_canvas', wild.move(lathe([(0.02, 0), (0.15, 0.03), (0.17, 0.4), (0.155, 0.75), (0.02, 0.78)], 14), (REST[0] + 0.72, REST[1] - 0.52, LOW + 0.16), (math.pi / 2, 0.0, 0.35)))
_items = []
lantern(_items, (REST[0] + 0.55, REST[1] + 0.02, LOW), 1.1, 0.62)
for part, o in _items:
    S.add(part, o)
S.candles.append((REST[0] + 0.55, REST[1] + 0.02, LOW + 0.14))
S.lamps.append({'at': (REST[0] + 0.45, REST[1] - 0.30, LOW + 0.85), 'radius': 190, 'color': [255, 170, 94], 'power': 0.9, 'flicker': 0.16})
cluster(REST[0] - 1.35, REST[1] - 0.05, LOW, 4, 0.18, 0.7)

# ── 다리 머리의 문기둥 ────────────────────────────────────────────

for side, tall in ((-1, 2.2), (1, 1.5)):
    z = LOW - 0.1
    while z < LOW + tall:
        h = R.uniform(0.34, 0.50)
        o = worn(wild.prism([(-0.42, -0.42), (0.42, -0.42), (0.42, 0.42), (-0.42, 0.42)], 0, h - 0.014), 0.055, 0.011, 3, 0.18, 700)
        place(R.choice(('wild_stone', 'wild_slab_old')), o, (side * 2.35 + R.uniform(-0.02, 0.02), -12.75 + R.uniform(-0.02, 0.02), z), (0, 0, R.uniform(-0.03, 0.03)))
        z += h
    S.block(side * 2.35, -12.75, 0.58)
    cluster(side * 2.35 - side * 0.2, -13.42, LOW, 4, 0.22, 0.6)

# ── 층참의 마른 나무와 벽을 타는 뿌리 ─────────────────────────────

x, y = on(101.5, 14.45)
trunk, bough = wild.tree(41, 7.2, 0.44, (-0.22, -0.10), 'oak', 7, 1.0, True)
S.add('wild_trunk', wild.move(trunk, (x, y, 3.05), (0, 0, 1.1)))
S.add('wild_bough', wild.move(bough, (x, y, 3.05), (0, 0, 1.1)))
S.block(x, y, 0.62)
t = wild.Tubes()
for k in range(7):
    s, r = 101.5 + R.uniform(-1.5, 1.5), 14.0
    goal = 101.5 + (k - 3) * 3.4 + R.uniform(-1, 1)
    path, m = [], 16
    for i in range(m + 1):
        u = i / m
        ss = s + (goal - s) * u + 0.8 * math.sin(u * 9 + k)
        if u < 0.42:            # 띠를 가로질러
            rr = r + (R_IN - 0.12 - r) * u / 0.42
            z = tread(ss) + 0.02
        else:                   # 옹벽을 타고 내려와 바닥에서 흩어진다
            down = (u - 0.42) / 0.58
            z = max(LOW + 0.01, tread(ss) - (tread(ss) - LOW) * min(1, down * 1.35) + 0.03 * math.sin(i * 1.7 + k))
            rr = R_IN - 0.13 - 0.05 * math.sin(i * 1.1 + k) - max(0.0, down - 0.72) * R.uniform(2.6, 4.2)
        path.append((*on(ss, rr), z))
    r0 = R.uniform(0.050, 0.105)
    t.tube(path, [r0 * (1 - 0.80 * i / m) + 0.006 for i in range(m + 1)], 7, rough=0.5, seed=k * 3.1)
S.add('wild_root', t.obj('wallroots'))

# ── 바위·뿌리·풀 ─────────────────────────────────────────────────

rocks = wild.scan(MODEL, 'rock_moss_set_02', 700)


def rock(x, y, z, size, rot=None):
    o = R.choice(rocks)
    k = size / max(o['size'][0], o['size'][1])
    S.add('wild_rock', wild.instance(o, (x, y, z), rot or (R.uniform(-0.3, 0.3), R.uniform(-0.3, 0.3), R.uniform(0, 6.28)), k))


def bare_ground(x, y):
    """흙과 풀이 드러난 본바닥인가(계단 띠·뜰·탑이 아닌 곳)."""
    s, r = way(x, y)
    return r > 6.6 and not (0 <= s <= LAST and r > R_IN - 0.15) and not in_tower(x, y, 0.2)


for _ in range(900):
    x, y = R.uniform(-15, 17), R.uniform(-14, 14)
    if not bare_ground(x, y):
        continue
    g = gap(x, y)
    near = min(math.hypot(x - c[0], y - c[1]) - c[2] for c in S.walk)
    if g < 0.12 or (abs(x) < 1.6 and y < 0) or near < 0.05:
        continue
    if g < 0.75 and R.random() < 0.55:
        size = R.uniform(0.20, 0.62)
        rock(x, y, height(x, y) - size * 0.14, size)
    elif g > 0.75 and R.random() < 0.10:
        rock(x, y, height(x, y) - 0.02, R.uniform(0.07, 0.17))
# 옹벽에서 떨어진 돌
for s in (8, 34, 58, 112, 152, 190):
    for _ in range(R.randint(3, 6)):
        x, y = on(s + R.uniform(-3, 3), R_IN - R.uniform(0.3, 0.95))
        w = R.uniform(0.18, 0.40)
        place(masonry(), cuboid(w, w * R.uniform(0.6, 1), w * R.uniform(0.5, 0.8), seg=2), (x, y, LOW - 0.03), (R.uniform(-0.4, 0.4), R.uniform(-0.4, 0.4), R.uniform(0, 6)))


def chunk(seed, size, flat=0.35):
    """떠 있는 바윗덩이."""
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=5, radius=1)
    o = bpy.context.object
    for v in o.data.vertices:
        p = v.co.copy()
        q = p * 1.3 + Vector((seed * 7.1, 0, 0))
        d = 1 + 0.42 * noise.noise(q) + 0.20 * noise.noise(q * 2.4) + 0.10 * abs(noise.noise(q * 5.0))
        p = p * d
        if p.z > flat:
            p.z = flat + (p.z - flat) * 0.18
        p.z *= 1.15 if p.z < 0 else 0.8
        v.co = p * size
    wild.decimate(o, 2600)
    o.data.polygons.foreach_set('use_smooth', np.ones(len(o.data.polygons), dtype=bool))
    o.data.uv_layers[0].name = 'uv'
    wild.box_uv(o, 0.35, (seed * 0.37, seed * 0.11))
    return o


FLOAT = ((-17.2, -6.2, -1.4, 0.95), (-18.4, 1.0, -0.4, 0.65), (-17.0, 7.5, 0.3, 0.48), (17.4, -8.0, -1.8, 1.05), (19.2, -3.4, 0.6, 0.6), (17.6, 9.0, 1.0, 0.45), (-16.2, 12.4, 1.2, 0.55),
         (-10.8, -14.6, -2.8, 0.9), (10.6, -14.9, -2.4, 1.15), (-6.4, -17.6, -4.0, 0.6), (19.6, -12.6, -4.2, 0.8), (-20.2, -11.0, -4.6, 0.9), (6.2, -18.4, -3.6, 0.46), (-20.4, -3.4, -3.0, 0.42), (14.2, 14.6, 0.8, 0.5))
for k, (x, y, z, s) in enumerate(FLOAT):
    o = chunk(k + 1, s)
    place('wild_cliff', o, (x, y, z), (R.uniform(-0.2, 0.2), R.uniform(-0.2, 0.2), R.uniform(0, 6)))
    for _ in range(5):
        rock(x + R.uniform(-1.9, 1.9) * s, y + R.uniform(-1.6, 1.6) * s, z + R.uniform(-1.6, 0.9) * s, R.uniform(0.08, 0.30) * (0.6 + s))

# 가장자리에서 늘어진 뿌리
t = wild.Tubes()
for k in range(84):
    a = math.radians(R.uniform(-200, 14))
    x, y = at(a, rim(a) - 0.10)
    length = R.uniform(0.7, 3.4)
    path = wild.wander(R, (x, y, height(x, y) - 0.03), (math.cos(a) * 0.9, math.sin(a) * 0.9, 0.15), length, 9, 0.24, (0, 0, -3.6))
    r0 = R.uniform(0.016, 0.052)
    t.tube(path, [r0 * (1 - 0.88 * i / 9) + 0.003 for i in range(10)], 5, rough=0.35, seed=k)
S.add('wild_root', t.obj('hang'))


def blades(count):
    """돌 틈과 가장자리에 남은 마른 풀 포기."""
    v, f, uv = [], [], []
    n = 0
    while n < count:
        x, y = R.uniform(-15, 17), R.uniform(-14, 13)
        g = gap(x, y)
        if g < 0.10 or not bare_ground(x, y):
            continue
        d = math.hypot(x, y)
        want = 0.10 + 0.75 * smooth(6.6, 8.5, d) * (0.5 + noise.noise(Vector((x * 0.8, y * 0.8, 5)))) + 0.25 * (1 - smooth(0.2, 1.0, g))
        if abs(x) < 1.5 and y < 0:
            want *= 0.10
        if R.random() > want:
            continue
        z = height(x, y)
        tall = R.uniform(0.10, 0.26) * (0.6 + 0.6 * smooth(6.6, 10, d))
        su, sv = R.random(), R.random()
        for _ in range(R.randint(7, 15)):
            a = R.uniform(0, math.tau)
            px, py = x + math.cos(a) * R.uniform(0, 0.09), y + math.sin(a) * R.uniform(0, 0.09)
            h = tall * R.uniform(0.6, 1.15)
            bx, by = math.cos(a) * h * R.uniform(0.2, 0.8), math.sin(a) * h * R.uniform(0.2, 0.8)
            w = R.uniform(0.006, 0.011)
            o = len(v)
            v += [(px - w, py, z - 0.01), (px + w, py, z - 0.01), (px + bx * 0.4 + w * 0.7, py + by * 0.4, z + h * 0.62), (px + bx * 0.4 - w * 0.7, py + by * 0.4, z + h * 0.62), (px + bx, py + by, z + h)]
            f += [(o, o + 1, o + 2, o + 3), (o + 3, o + 2, o + 4)]
            uv += [(su, sv), (su + 0.01, sv), (su + 0.01, sv + 0.03), (su, sv + 0.03), (su, sv + 0.03), (su + 0.01, sv + 0.03), (su, sv + 0.05)]
        n += 1
    return wild.mesh_obj('blades', v, f, uv)


S.add('wild_blade', blades(2300))

# ── 쓰기 ─────────────────────────────────────────────────────────

g = S.game
moon = (g(*MOON[:2])[0] - S.c, g(*MOON[:2])[1] - S.c, MOON[2])
sky = {'moon': [round(v, 4) for v in moon], 'moon_color': [1.78, 2.00, 2.46], 'fill': [0.158, 0.188, 0.262], 'under': [0.34, 0.44, 0.72],
       'mask': f'own/r3d/{NAME}/moon.png', 'span': 23.5, 'air': 0, 'sink': 0.08, 'stars': True, 'top': 10.2}
for part in S.parts.values():
    for o in part:
        bpy.context.scene.collection.objects.link(o)
obs = wild.export(S, OUT, sky, ao_samples=int(os.environ.get('AO', '48')))
wild.shadow_mask(S, obs, (), (), moon, os.path.join(OUT, 'moon.png'), 23.5, 32)
wild.write_walk(S, OUT, stand)
climb = [on(float(s), 12.55) for s in np.arange(-6.0, 204.0, 10.0)]
walk = [(-1.2, -3.4), (-6.6, -5.2), (-10.0, -8.1)] + climb + [(13.6, -0.55)]
seats = [('hearth_1', (-6.75, 5.95)), ('hearth_2', (-3.6, 7.6)), ('keeper', KEEPER(-0.35, -1.25, 0)[:2]), ('rest', (REST[0] - 0.4, REST[1] - 0.6))] + [(f'soul_{k + 1}', p) for k, p in enumerate(SOULS)]
anchors = [(f'walk_{k + 1}', p) for k, p in enumerate(walk)] + [('npc_peddler', (-5.95, -1.55)), ('npc_peddler_to', (-3.0, -4.6))] + [('seat_' + k, p) for k, p in seats]
anchors += [('altar', (0.0, -2.6)), ('door', (14.4, -0.35))] + [(f'stone_{k + 1}', (x + math.sin(t) * 1.0, y - math.cos(t) * 1.0)) for k, (x, y, t, z) in enumerate(STONES)]


def inside(x, y):
    return gap(x, y) > 0.55 or in_tower(x, y, -0.45) or (abs(x) < 1.55 and END + 0.5 < y < -10)


wild.write_map(S, NAME, '섬: 별무덤(story.md 5절)', inside, START, 'north', anchors, f'own/r3d/{NAME}', stand)
