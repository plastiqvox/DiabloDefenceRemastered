"""절벽 위 제사장. 판과 판 사이에 돌아오는 자리(story.md 5절).

blender -b --factory-startup --python-exit-code 1 -P tools/Room3D/island.py -- <CC0 자산 폴더>

낮은 뜰의 어둠 제단과 화로를 동심 계단이 감싼다. 북쪽 옹벽에는 큰 홍예 셋과 촛불 벽감, 다발 기둥이 늘어섰다. 서쪽에 묘지 철문, 북서쪽에 마른 성수반이 있다.
철문 안에는 납골당으로 내려가는 계단이 있다.
벽을 따라 나선 계단이 남서쪽에서 시계 방향으로 오르고 층참 넷에 챕터 1~4의 비석이 셋씩 서 있다. 그 바깥을 무너진 회랑이 두른다.
계단 끝 동쪽 둥근 탑에는 신부의 문이 있다. 남쪽은 끊긴 다리다. 건축은 컷신 원화 cliff_shrine.png 를 따른다. 석조 부품은 gothic.py 에 있다.
걷는 자리는 S.block 과 rim·stand 로만 정한다. 보이는 돌을 바꿔도 이 값은 그대로 둔다.
카메라는 남쪽 위에서 내려다본다. 절벽 아래의 숲과 호수는 HdrScene.fx의 ValleyDisplay가 그린다.
"""
import math
import os
import random
import sys

import bmesh
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gothic as carve
import hewn
import wild
from hewn import skip
from wild import Matrix, Vector, bpy, noise, smooth

SRC = sys.argv[sys.argv.index('--') + 1]
MODEL = os.path.join(SRC, 'model')
NAME = 'isle'
OUT = os.path.join(wild.OWN, 'r3d', NAME)
MOON = (0.38, -0.53, 0.757)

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
BUTTRESS = (-2.62, -1.40, -0.62)          # 탑을 받치는 버팀벽의 방위
# 북쪽 옹벽의 큰 홍예: 지나온 각도, 반폭, 곧은 높이, 홍예 높이, 깊이
ARCHES = {'west': (74.2, 0.75, 0.36, 1.06, 0.44), 'apse': (124.25, 1.35, 0.56, 1.82, 0.80), 'east': (174.3, 1.15, 1.20, 1.88, 0.58)}


def tex(name, model=None):
    return wild.tex(SRC, name, model)


def own(name):
    return f'own/r3d/tex/{name}/diff.png', f'own/r3d/tex/{name}/nor.png'


def shrine(name):
    """GPT 로 만든 제사장 돌의 질감(shrine_tex.py)."""
    return f'own/r3d/tex/shrine_{name}/diff.jpg', f'own/r3d/tex/shrine_{name}/nor.jpg'


def mat(name, pair, **kw):
    S.mat(name, diff=pair[0], nor=pair[1], **kw)


grass, soil = shrine('earth'), tex('forest_ground_04')
stone_, flags, lichen = shrine('stone'), shrine('flag'), shrine('moss')
smooth_rock = ('r3d/tex/rock_surface/diff.jpg', 'r3d/tex/rock_surface/nor.jpg')
S.mat('wild_ground', diff=grass[0] + '|' + soil[0], nor=grass[1] + '|' + soil[1], color=(0.58, 0.57, 0.56), sat=0.55, rough=0.82)
mat('wild_cliff', shrine('cliff'), color=(0.62, 0.64, 0.66), sat=0.60, rough=0.72)
mat('wild_slab', flags, color=(0.52, 0.53, 0.54), sat=0.48, rough=0.58)
mat('wild_slab_old', lichen, color=(0.58, 0.59, 0.59), sat=0.60, rough=0.64)
mat('wild_stone', stone_, color=(0.57, 0.58, 0.59), sat=0.52, rough=0.66)
mat('wild_black', stone_, color=(0.27, 0.27, 0.315), sat=0.10, rough=0.36)
S.mat('wild_void', color=(0.004, 0.004, 0.006), rough=0.95)
mat('wild_rock', tex('rock_moss_set_02', 'rock_moss_set_02'), color=(0.72, 0.73, 0.78), sat=0.35, rough=0.62)
mat('wild_root', tex('bark_willow_02'), color=(0.44, 0.42, 0.43), sat=0.4, rough=0.75)
mat('wild_wood', ('r3d/tex/dark_wooden_planks/diff.jpg', 'r3d/tex/dark_wooden_planks/nor.jpg'), color=(0.86, 0.82, 0.79), sat=0.40, rough=0.76)
mat('wild_door', ('r3d/tex/dark_wooden_planks/diff.jpg', 'r3d/tex/dark_wooden_planks/nor.jpg'), color=(1.16, 1.08, 1.02), sat=0.34, rough=0.72)
mat('wild_iron', ('r3d/tex/rusty_metal_04/diff.jpg', 'r3d/tex/rusty_metal_04/nor.jpg'), color=(0.62, 0.55, 0.52), sat=0.7, rough=0.40)
S.mat('wild_cloth', diff='r3d/tex/monastery_stone_floor/diff.jpg', nor='', color=(0.62, 0.52, 0.47), sat=0.5, rough=0.85)
S.mat('wild_scratch', color=(0.42, 0.355, 0.295), rough=0.85)
mat('wild_wax', own('candle_wax'), color=(0.60, 0.55, 0.47), sat=0.40, rough=0.55)
mat('wild_clay', smooth_rock, color=(0.40, 0.34, 0.30), sat=0.45, rough=0.68)
S.mat('glow_name', color=(2.7, 0.88, 0.15))          # 열린 비석의 글자 틈(납골당 호박빛)
S.mat('glow_altar', color=(0.20, 0.23, 0.44))        # 제단 틈
S.mat('glow_ember', color=(3.0, 0.58, 0.07))         # 화로의 숯
bark = tex('bark_willow_02')
mat('wild_trunk', bark, color=(0.50, 0.49, 0.50), sat=0.45, rough=0.72)
mat('wild_vault', stone_, color=(0.57, 0.58, 0.59), sat=0.52, rough=0.66)      # 튀어나온 돌과 벽감 위의 돌(높이 지도에서 빠진다)
mat('wild_vault_old', lichen, color=(0.60, 0.61, 0.60), sat=0.60, rough=0.68)
mat('wild_vault_dark', stone_, color=(0.40, 0.41, 0.42), sat=0.45, rough=0.66)
mat('wild_core', stone_, color=(0.27, 0.27, 0.30), sat=0.12, rough=0.70)       # 돌 틈 뒤의 속
mat('wild_mossy', lichen, color=(0.59, 0.61, 0.58), sat=0.60, rough=0.68)     # 물기가 고이는 자리의 이끼 낀 돌
mat('wild_altar', stone_, color=(0.50, 0.50, 0.53), sat=0.35, rough=0.52)
LEAF = 'own/r3d/tex/shrine_leaf/diff.png'
carve.leaf_picture(os.path.join(wild.OWN, 'r3d', 'tex', 'shrine_leaf', 'diff.png'))
S.mat('wild_ivy', diff=LEAF, nor='', color=(0.62, 0.62, 0.52), sat=0.40, rough=0.70)       # 덩굴. 높이 지도에서 빠진다
S.mat('wild_cypress', diff=LEAF, nor='', color=(0.46, 0.54, 0.54), sat=0.40, rough=0.78)
S.mat('wild_fern', diff=LEAF, nor='', color=(0.88, 0.78, 0.60), sat=0.30, rough=0.80)      # 풀. 바람에 눕고 발밑에서 갈라진다
S.mat('wild_moss', diff=lichen[0], nor=lichen[1], color=(0.30, 0.31, 0.22), sat=0.40, rough=0.90)
S.mat('wild_petal', color=(0.60, 0.62, 0.66), rough=0.70)
S.mat('glow_lantern', color=(1.55, 0.62, 0.17))      # 등롱의 유리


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


def brink(a):
    """보이는 가장자리. 서쪽은 걷지 못하는 묘지 마당만큼 rim 보다 넓다. 막힌 칸은 rim 만 본다."""
    d = math.degrees(a) % 360
    k = smooth(150, 163, d) * (1 - smooth(197, 213, d))
    return rim(a) + k * (5.5 + 0.45 * math.sin(7 * a) + 0.30 * math.sin(13 * a + 1))


def yard(x, y):
    """나선 계단 띠 바깥의 묘지 마당인가."""
    a, r = polar(x, y)
    return rim(a) - 0.1 < r < brink(a)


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


def brim(x, y):
    """보이는 가장자리까지 남은 거리."""
    a, r = polar(x, y)
    return brink(a) - r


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
    u, v = into(x, y)
    if abs(u) < 1.3 and HEAD < v < 4.3:       # 납골당 계단. 걷는 바닥은 0 까지만 내려간다
        return max(0.0, LOW - (v - HEAD) * RISER / RUN)
    return float(np.interp(r, (3.95, 6.05), (0.0, LOW)))


def height(x, y):
    """흙바닥의 높이. 돌은 이 위에 놓인다."""
    g = brim(x, y)
    n = noise.noise(Vector((x * 0.55, y * 0.55, 2.0)))
    f = noise.noise(Vector((x * 1.9, y * 1.9, 6.0)))
    z = LOW * smooth(R_COURT, 6.2, math.hypot(x, y)) - 0.055 + 0.018 * n + 0.012 * f
    lip = 1 - smooth(0.0, 0.95, g + 0.25 * f)
    return z - 0.20 * lip * lip - 0.05 * lip * (0.5 + f)


def in_alcove(s, r, side=0.30):
    """큰 홍예가 파고든 자리인가."""
    return any(abs(s - c) * math.pi / 180 * R_IN < hw + side and r < R_IN + deep + 0.35 for c, hw, _, _, deep in ARCHES.values())


def worn(ob, voxel=0.05, amp=0.016, freq=3.0, chips=0.16, tris=None, scale=hewn.SCALE):
    """돌을 닳게 한다: 고르게 다시 나눈 뒤 모서리를 이지러뜨린다."""
    m = ob.modifiers.new('r', 'REMESH')
    m.mode, m.voxel_size, m.use_smooth_shade = 'VOXEL', voxel * 0.55, True
    wild.apply(ob)
    me = ob.data
    s = np.array([R.uniform(-50, 50), R.uniform(-50, 50), R.uniform(-50, 50)])
    p, nor = (np.empty(len(me.vertices) * 3, dtype=np.float32) for _ in range(2))
    me.vertices.foreach_get('co', p)
    me.vertex_normals.foreach_get('vector', nor)
    p, nor = p.reshape(-1, 3), nor.reshape(-1, 3)
    d = amp * hewn.noise(p * freq + s) + amp * 0.55 * hewn.noise(p * freq * 2.9 + s) + 0.0045 * hewn.noise(p * 15 + s)
    d -= chips * np.maximum(0.0, hewn.noise(p * 1.55 - s) + 0.35 * hewn.noise(p * 5.2 - s) - 0.42)
    me.vertices.foreach_set('co', (p + nor * d[:, None]).astype(np.float32).ravel())
    me.update()
    if tris:
        wild.decimate(ob, int(tris * 2.6))
    ob.data.polygons.foreach_set('use_smooth', np.ones(len(ob.data.polygons), dtype=bool))
    # 넓은 면의 법선을 우선한다. 줄인 면에서 모서리의 둥근 음영이 톱니처럼 번지지 않게 한다
    m = ob.modifiers.new('w', 'WEIGHTED_NORMAL')
    m.mode, m.weight = 'FACE_AREA', 90
    wild.apply(ob)
    wild.box_uv(ob, scale, (R.uniform(0, 1), R.uniform(0, 1)))
    return hewn.solid(ob)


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
    """가운데 바닥이 원점인 다듬은 돌 하나. seg 가 2 이면 갓돌처럼 눈에 띄는 돌이라 모서리가 더 둥글다."""
    skip(R, 11)
    small = max(w, d, h) < 0.30
    return hewn.block(w, d, h, r=0.018 if seg > 1 else 0.014, cell=0.09 if seg > 1 else 0.125, chips=1 if small else 4 if seg > 1 else 3)


def masonry():
    return R.choice(('wild_stone', 'wild_stone', 'wild_slab_old', 'wild_slab'))


def damp(x, y, p=0.0):
    """물기가 고이는 자리(잡음이 높은 곳)에는 이끼 낀 돌을 섞는다. p 만큼 더 자주."""
    n = noise.noise(Vector((x * 0.42, y * 0.42, 11.0))) + 0.5 * noise.noise(Vector((x * 1.3, y * 1.3, 3.0)))
    return 'wild_mossy' if n + p > 0.36 + R.uniform(-0.12, 0.12) else masonry()


def facing():
    """벽감이 늘어선 북쪽 벽의 돌. 안으로 파인 자리에 빛이 들도록 높이 지도에서 뺀다."""
    return R.choice((carve.FLAT, carve.FLAT, 'wild_vault_old', 'wild_vault_dark'))


def hollow(s, r):
    """벽감이 파고든 북쪽 벽의 띠인가."""
    return 56.0 < s < 199.0 and r < R_IN + 1.25


def candle(x, y, z, h=None, r=None, lit=True, glow=1.0):
    """초 한 자루. glow = 둘레를 비추는 정도(0 이면 불꽃만)."""
    # 사람 키(1.9칸)에 견줘 굵은 초는 건물을 모형처럼 보이게 한다
    h, r = 0.74 * (h or R.uniform(0.10, 0.28)), 0.56 * (r or R.uniform(0.030, 0.048))
    t = wild.Tubes()
    k = R.uniform(0, 9)
    drip = lambda u, a, p: 1 + 0.22 * max(0, noise.noise(Vector((math.cos(a) * 1.6 + k, math.sin(a) * 1.6, p.z * 3)))) + 0.55 * (1 - u) ** 5
    # 녹아 우묵한 윗면에 심지가 섰다
    t.tube([(x, y, z + h * q) for q in (-0.04, 0.16, 0.45, 0.75, 0.92, 1.0, 0.97, 0.94)], [r * q for q in (1.06, 1.0, 0.98, 0.97, 1.04, 0.90, 0.70, 0.10)], 9, vscale=2, lobes=drip, cap=False)
    S.add('wild_wax', t.obj('candle'))
    w = wild.Tubes()
    w.tube([(x, y, z + h * 0.93), (x, y, z + h + 0.012), (x + r * 0.14, y, z + h + 0.026)], [r * 0.10, r * 0.09, r * 0.06], 5)
    S.add('wild_void', w.obj('wick'))
    if lit:
        S.candles.append((x, y, z + h + 0.015, glow))


def trio(x, y, z, n=4, spread=0.17, tall=0.34, glow=1.0):
    """초 몇 자루를 촛농 위에 모아 세운다. 가운데 하나만 둘레를 비추고 나머지는 불꽃만 있다(한 화면의 빛 수에 끝이 있다)."""
    spread *= 0.72
    v = [(x, y, z + 0.010)] + [(x + math.cos(math.tau * k / 14) * spread * R.uniform(1.0, 1.45), y + math.sin(math.tau * k / 14) * spread * R.uniform(0.9, 1.3), z + 0.002) for k in range(14)]
    o = wild.mesh_obj('pool', v, [(0, 1 + k, 1 + (k + 1) % 14) for k in range(14)])
    wild.box_uv(o, 1.0)
    S.add('wild_wax', o)
    candle(x, y, z, h=tall * R.uniform(0.85, 1.1), r=R.uniform(0.044, 0.052), glow=3.8 * glow)
    turn = R.uniform(0, 6)
    for k in range(n - 1):
        a = turn + math.tau * k / max(1, n - 1) + R.uniform(-0.4, 0.4)
        q = spread * R.uniform(0.75, 1.15)
        candle(x + math.cos(a) * q, y + math.sin(a) * q, z, h=tall * R.uniform(0.38, 0.72), r=R.uniform(0.036, 0.050), lit=R.random() < 0.86, glow=0.0)


def lay(part, w, d, h, x, y, z, turn, tilt=0.018, seg=1):
    place(part, cuboid(w, d, h, 0.014, seg), (x, y, z), (R.uniform(-tilt, tilt), R.uniform(-tilt, tilt), turn + R.uniform(-tilt, tilt)))


# ── 땅과 절벽 ───────────────────────────────────────────────────────

ANG = 540


def top():
    v, f, uv, luv = [], [], [], []
    rows = 74
    for j in range(rows + 1):
        for i in range(ANG):
            a = math.tau * i / ANG
            x, y = at(a, brink(a) * (j / rows) ** 0.8)
            v.append((x, y, height(x, y)))
            g = brim(x, y)
            bare = 0.40 + 0.85 * noise.noise(Vector((x * 0.42 + 3, y * 0.42, 1))) + 0.5 * noise.noise(Vector((x * 1.5, y * 1.5, 4)))
            bare += 0.55 * (1 - smooth(0.2, 1.3, g)) + 0.45 * (1 - smooth(6.5, 9.0, math.hypot(x, y)))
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


def footing(a):
    """탑의 버팀벽이 딛는 바위 턱. 그 방위에서 가장자리 밖으로 내미는 길이."""
    out = 0.0
    for b in BUTTRESS:
        x, y = TOWER[0] + math.cos(b) * (TR + 0.98), TOWER[1] + math.sin(b) * (TR + 0.98)
        m, r = polar(x, y)
        gap = abs((a - m + math.pi) % math.tau - math.pi) * r
        out = max(out, (r + 0.18 - brink(a)) * (1 - smooth(0.55, 1.25, gap)))
    return out


def lean(foot, t):
    """절벽의 기울기: 깊이에 따라 가장자리 밖으로 나가는 거리."""
    return (0.33 + foot) * smooth(0.0, 0.085, t) + 0.55 * t


def under():
    """세로로 갈라진 바위 기둥이 이어지는 절벽. 카메라에 등을 돌린 북쪽은 만들지 않는다.

    달그림자는 위에서 본 높이 지도로 정해진다. 바위가 가장자리에 쌓은 돌 밑으로 들어가면 아래까지 그늘이 되므로 늘 그 밖으로 내민다."""
    v, f, luv = [], [], []
    rows, cols, a0, a1 = 150, 1260, math.radians(150), math.radians(392)
    deep = 15.0
    foot = [footing(a0 + (a1 - a0) * i / cols) for i in range(cols + 1)]
    for j in range(rows + 1):
        t = j / rows
        for i in range(cols + 1):
            a = a0 + (a1 - a0) * i / cols
            ca, sa = math.cos(a), math.sin(a)
            r = brink(a)
            z = -deep * t ** 1.12
            x, y = ca * r, sa * r
            k = 0.16 + 0.84 * smooth(0.02, 0.26, t)
            bend = 0.35 * noise.noise(Vector((x * 0.5, y * 0.5, z * 0.35)))
            dist, cell = noise.voronoi(Vector((x * 0.60 + bend, y * 0.60 + bend, z * 0.12)))
            pick = noise.cell(cell[0] * 9.7)
            crack = 1 - smooth(0.0, 0.13, dist[1] - dist[0])
            d = 0.50 * pick + 0.45 * (0.5 + noise.noise(Vector((x * 0.24, y * 0.24, z * 0.10)))) - 0.26 * crack
            fine, _ = noise.voronoi(Vector((x * 2.1, y * 2.1, z * 0.42)))
            d += 0.20 * (fine[1] - fine[0]) + 0.09 * noise.noise(Vector((x * 3.4, y * 3.4, z * 2.6)))
            # 잘게 쪼개진 켜와 세로 금
            chip, near = noise.voronoi(Vector((x * 3.6, y * 3.6, z * 0.9)))
            d += 0.040 * (noise.cell(near[0] * 5.3) - 0.5) + 0.050 * (chip[1] - chip[0]) + 0.022 * noise.noise(Vector((x * 8.5, y * 8.5, z * 5.0)))
            k = max(k, min(1.0, foot[i] * 1.4))
            d = lean(foot[i], t) + max(0.0, d) * k * smooth(0.0, 0.06, t)
            v.append((x + ca * d, y + sa * d, height(*at(a, r)) if j == 0 else LOW + z - 0.24))
    n = cols + 1
    # 탑 둘레와 바위 턱은 각도나 깊이에 견주어 겉이 길다. 질감은 겉을 따라 잰 길이로 입힌다
    run, along = np.zeros((rows + 1, n)), [0.0]
    for i in range(cols):
        p, q = (at(a, brink(a) + 0.33 + foot[k]) for k, a in ((i, a0 + (a1 - a0) * i / cols), (i + 1, a0 + (a1 - a0) * (i + 1) / cols)))
        along.append(along[-1] + math.dist(p, q) / 5.6)
    for i in range(n):
        for j in range(rows):
            run[j + 1, i] = run[j, i] - math.hypot(deep * (((j + 1) / rows) ** 1.12 - (j / rows) ** 1.12), lean(foot[i], (j + 1) / rows) - lean(foot[i], j / rows)) / 6.2
    for j in range(rows):
        for i in range(cols):
            f.append((j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i)[::-1])
            u0, u1 = along[i], along[i + 1]
            quad = [v[c] for c in (j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i)]
            lie = (Vector(quad[2]) - Vector(quad[0])).cross(Vector(quad[3]) - Vector(quad[1])).normalized().z
            if j > 1 and abs(lie) > 0.80:       # 누운 턱은 위에서 입힌다. 옆에서 입히면 질감이 늘어져 머리카락처럼 보인다
                luv += [(p[0] / 5.6, p[1] / 5.6) for p in quad][::-1]
                continue
            luv += [(u0, run[j, i]), (u1, run[j, i + 1]), (u1, run[j + 1, i + 1]), (u0, run[j + 1, i])][::-1]
    return wild.mesh_obj('under', v, f, luv)


S.add('wild_ground', top())
S.add('wild_cliff', under())


def edge_free(a):
    """그 방위의 앞 가장자리에 난간벽이 서는가. 다리와 탑, 계단 띠가 닿는 자리는 비운다."""
    x, y = at(a, rim(a) - 0.3)
    s = way(x, y)[0]
    return not (y < 0 and abs(x) < 2.95) and not in_tower(x, y, 0.35) and (s < -0.5 or s > LAST + 1)


# 가장자리를 두른 석축과 낮은 난간벽. 아래 줄일수록 빠진 돌이 많고 그 밑은 맨바위다
def rampart():
    for row in range(-4, 3):
        d = 147.0
        while d < 361:
            a = math.radians(d)
            w = R.uniform(0.50, 0.92)
            step = math.degrees(w / brink(a))
            m = a + math.radians(step / 2)
            d += step
            west = brink(m) - rim(m) > 0.8
            if not west and not edge_free(m):
                continue
            n = noise.noise(Vector((math.cos(m) * 5, math.sin(m) * 5, 2.0))) + 0.45 * noise.noise(Vector((math.cos(m) * 17, math.sin(m) * 17, 5.0)))
            r = brink(m) - (0.32 if row >= 0 else 0.20 - 0.05 * row) + R.uniform(-0.03, 0.03)
            x, y = at(m, r)
            z = height(x, y)
            if row < 0:
                if -row > 2.6 + 3.2 * n + (0.5 if west else 0):
                    continue
                lay(damp(x, y, 0.25), w - 0.02, 0.62, 0.36, x, y, LOW - 0.20 + row * 0.37, m + math.pi / 2, 0.03)
            elif row == 0:
                if n > -0.34:
                    lay(damp(x, y, 0.10), w - 0.02, 0.42, 0.33, x, y, z, m + math.pi / 2, 0.025)
            elif n > (0.02 if row == 1 else 0.30) and not west:
                lay(FLAT if row == 1 else masonry(), w - 0.012, 0.50 if row == 1 else 0.40, 0.15 if row == 1 else 0.30, x, y, z + (0.33 if row == 1 else 0.48), m + math.pi / 2, 0.02, 2)


FLAT = carve.FLAT
rampart()

# ── 포석 ─────────────────────────────────────────────────────────


def slab(pts, z, part, tilt=None):
    lift = [Vector((p[0], p[1])) for p in pts]
    c = sum(lift, Vector((0, 0))) / len(lift)
    if tilt is None:
        skip(R, 2)
        tilt = (R.uniform(-0.022, 0.022), R.uniform(-0.022, 0.022))
    place(part, hewn.flag([p - c for p in lift], lip=0.024), (c.x, c.y, z), (*tilt, 0))


def split(pts):
    """넓은 포석은 긴 변을 갈라 두 장으로 깐다. 한 장이 사람 걸음보다 크면 둘레가 작아 보인다."""
    p = pts if (pts[1] - pts[0]).length + (pts[2] - pts[3]).length > (pts[2] - pts[1]).length + (pts[3] - pts[0]).length else pts[1:] + pts[:1]
    if (p[1] - p[0]).length < 0.66 or hewn.G.random() < 0.22:
        return None
    t = float(hewn.G.uniform(0.36, 0.64))
    a, b = p[0].lerp(p[1], t), p[3].lerp(p[2], t + float(hewn.G.uniform(-0.05, 0.05)))
    w = (p[1] - p[0]).normalized() * 0.010
    return [p[0], a - w, b - w, p[3]], [a + w, p[1], p[2], b + w]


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
        # 금은 들쭉날쭉하다
        out = Vector((-(q - p).y, (q - p).x)).normalized()
        cut = [p.lerp(q, k / 6) + out * float(hewn.G.normal(0, 0.030)) for k in range(1, 6)]
        slab([pts[0], p - w] + [c - w for c in cut] + [q - w, pts[3]], z, part)
        slab([p + w, pts[1], pts[2], q + w] + [c + w for c in reversed(cut)], z - R.uniform(0, 0.015), part)
    elif len(pts) == 4 and (two := split(pts)):
        slab(two[0], z, part)
        slab(two[1], z + float(hewn.G.uniform(-0.012, 0.010)), part, hewn.G.uniform(-0.020, 0.020, 2).tolist())
    else:
        slab(pts, z, part)


def arc(r0, r1, a0, a1, pad=0.010, c=(0.0, 0.0), seg=1):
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

def ring_stones(r0, r1, z0, z1, n, part):
    for i in range(n):
        a0, a1 = math.tau * i / n + 0.004, math.tau * (i + 1) / n - 0.004
        arc = [a0 + (a1 - a0) * k / 4 for k in range(5)]
        pts = [(math.cos(a) * r1, math.sin(a) * r1) for a in arc] + [(math.cos(a) * r0, math.sin(a) * r0) for a in reversed(arc)]
        lift = R.uniform(-0.012, 0.012)
        skip(R, 5)
        place(part, hewn.flag(pts, z1 - z0 + lift, r=0.020, step=0.085, wobble=0.009, bites=4, deep=0.040, wave=0.008), (0, 0, z1 + lift))


for k, (r0, r1, z) in enumerate(COURT_STEPS):
    ring_stones(r0, r1 + 0.05, z - 0.36, z, 24 + 4 * k, R.choice(('wild_stone', 'wild_slab_old')))

# ── 끊긴 다리 ───────────────────────────────────────────────────────

END = -16.4


def bridge():
    for layer in range(6):
        z = LOW - 0.20 - 0.40 * (layer + 1)
        back = 0.35 * layer ** 1.6 * 0.42
        x = -1.98 + 0.05 * layer
        while x < 1.84:
            w = R.uniform(0.42, 0.72)
            # 부러진 끝은 층마다 들쭉날쭉하고, 아래층일수록 안쪽으로 물러난 홍예가 된다
            tip = END + back + R.uniform(-0.42, 0.34)
            for k in range(6):
                place(damp(x * 3, tip + k, 0.10), cuboid(w - 0.03, 0.62, 0.38), (x + w / 2, tip + 0.31 + 0.64 * k, z), (R.uniform(-0.06, 0.05), R.uniform(-0.05, 0.05), R.uniform(-0.06, 0.06)))
            x += w
        for side in (-1, 1):
            y = END + back + 2.0
            while y < -12.4:
                place('wild_stone', cuboid(0.5, 0.74, 0.38), (side * 1.66, y, z), (0, 0, R.uniform(-0.03, 0.03)))
                y += 0.77
    for side in (-1, 1):
        # 뾰족 홍예가 이어진 난간. 끝은 다리와 함께 떨어져 나갔다
        for y0, length, broken in ((-13.15, 1.42, 0), (-14.62, 0.95, side < 0)):
            for part, o in carve.balusters(R, length, 0, 0.66, 0.17, 0.36, broken):
                place(part, o, (side * 1.84, y0, LOW - 0.02), (0, 0, -math.pi / 2))
        y = -15.72
        for h, w in ((0.30, 0.50), (0.28, 0.46), (0.12, 0.60)):
            place('wild_stone', cuboid(w, w, h - 0.01, 0.02, 2), (side * 1.86, y, LOW - 0.04 + (0, 0.30, 0.58)[(0.30, 0.28, 0.12).index(h)]), (0, 0, R.uniform(-0.05, 0.05)))
        trio(side * 1.86, y, LOW + 0.66, 4, 0.13, 0.30, 0.9)
        for y in np.arange(-12.95, END + 0.45, -0.62):
            S.block(side * 1.84, float(y), 0.20)


bridge()


def stray_pier():
    """떨어져 나간 다리의 다음 교각. 건너갈 수 없는 틈 너머에 홀로 서 있다."""
    y0, y1, top_ = -21.9, -19.1, LOW - 0.30
    z = top_ - 0.36
    row = 0
    while z > -8.5:
        half = 2.05 + 0.10 * max(0, row - 3) ** 0.6
        for x0, x1 in carve.split(R, -half, half, 0.48, 0.92):
            if z < top_ - 0.9 and carve.arch_half(z - (top_ - 6.1), 1.9, 2.6, 1.9) > abs((x0 + x1) / 2) - 0.12:
                continue
            lay(damp(x0 * 2, z * 2, 0.16), x1 - x0 - 0.02, 0.6, 0.35, (x0 + x1) / 2, y0 + 0.30 - 0.03 * row + R.uniform(-0.03, 0.03), z, 0, 0.02)
        z -= 0.365
        row += 1
    group(carve.moulded_arch(R, 1.9, 2.6, 1.9, 1.0, 0.5, 0.05, 9, part='wild_stone'), (0, y0 + 0.02, top_ - 6.1), 0)
    o = wild.prism([(-1.2, 0.4), (1.2, 0.4), (1.2, 0.5), (-1.2, 0.5)], -6.2, -0.8)
    wild.box_uv(o, hewn.SCALE)
    place('wild_core', o, (0, y0, top_))
    y = y0
    while y < y1:       # 윗면의 포석
        d = R.uniform(0.52, 0.70)
        for x0, x1 in carve.split(R, -1.95, 1.95, 0.6, 1.1):
            if R.random() < 0.90:
                lay(damp(x0, y, 0.02), x1 - x0 - 0.02, d - 0.02, 0.30, (x0 + x1) / 2, y + d / 2 + R.uniform(-0.10, 0.10) * (y > y1 - 0.8), top_ - 0.30, 0, 0.03)
        y += d
    for side in (-1, 1):
        for part, o in carve.balusters(R, 1.9, 0, 0.66, 0.17, 0.36, side > 0):
            place(part, o, (side * 1.80, y1 - 0.4, top_), (0, 0, -math.pi / 2))


stray_pier()

# ── 어둠 제단 ───────────────────────────────────────────────────────


def scaled(k, build):
    """build 가 놓은 것들을 원점에서 k 배로 키운다."""
    count = {p: len(o) for p, o in S.parts.items()}
    lit, walls = len(S.candles), len(S.walk)
    build()
    m = Matrix.Scale(k, 4)
    for p, obs in S.parts.items():
        for o in obs[count.get(p, 0):]:
            o.matrix_world = m @ o.matrix_basis
    S.candles[lit:] = [(x * k, y * k, z * k, g) for x, y, z, g in S.candles[lit:]]
    S.walk[walls:] = [(x * k, y * k, r * k, b) for x, y, r, b in S.walk[walls:]]


def altar():
    ring_stones(1.18, 1.80, -0.12, 0.15, 11, 'wild_stone')
    ring_stones(0.20, 1.24, -0.12, 0.31, 7, 'wild_slab_old')
    base = worn(wild.prism([(-0.92, -0.52), (0.92, -0.52), (0.92, 0.52), (-0.92, 0.52)], 0.24, 0.45), 0.04, 0.010, 4, 0.14, 1600)
    place('wild_altar', base)
    # 가운데 틈에서 갈라진 두 덩이. 틈은 위로 갈수록 벌어지고 삐뚤빼뚤하다
    crack = [(-0.03, -0.46), (0.10, -0.26), (-0.07, -0.05), (0.06, 0.15), (-0.05, 0.46)]
    for side in (-1, 1):
        edge = [(x + side * 0.050, y) for x, y in crack]
        out = [(side * 0.74, 0.40), (side * 0.74, -0.36)]
        body = edge + out if side > 0 else edge + out
        b = worn(wild.prism(body if side < 0 else body[::-1], 0.42, 1.06), 0.036, 0.009, 4, 0.12, 2600)
        place('wild_altar', b, rot=(0, side * -0.012, 0))
        edge = [(x + side * 0.075, y * 1.20) for x, y in crack]
        out = [(side * 0.98, 0.56), (side * 0.98, -0.56)]
        t = worn(wild.prism((edge + out) if side < 0 else (edge + out)[::-1], 1.03, 1.22), 0.034, 0.010, 4, 0.16, 3000)
        place('wild_altar', t, (side * 0.012, 0, 0), (0, side * 0.030, 0))
        # 앞면의 막힌 홍예 셋과 모서리의 작은 기둥
        skip(R, 12)
        blind = hewn.panel(0.63, 0.565, lambda x, z: hewn.lancet((x + 0.315) % 0.21 - 0.105, z, 0.165, 0.33, 0.150, 0.045, 0.013), 0.055, 0.014, wear=0.08)
        place('wild_vault_dark', blind, (side * 0.383, -0.418, 0.468))
        for x in (0.066, 0.278, 0.488, 0.70):
            place('wild_vault_dark', carve.shaft(0.56, 0.021, 8, 9), (side * x, -0.435, 0.465))
        # 상판 앞면을 두른 덩굴 띠
        place('wild_altar', hewn.band('vine', 0.86, 0.125, 0.034, 0.012), (side * 0.512, -0.553, 1.062), (0, side * 0.030, 0))
        # 상판에서 흘러내린 촛농
        t = wild.Tubes()
        for k in range(9):          # 귀퉁이 초에서 번진 촛농이 모서리를 타고 서로 붙어 흐른다
            x = side * (0.67 + 0.030 * k + R.uniform(-0.007, 0.007))
            long, r = R.choice((0.0, 0.02, 0.04, 0.05, 0.09, 0.15)) * R.uniform(0.8, 1.3), R.uniform(0.016, 0.022)
            t.tube([(x, -0.50, 1.222), (x, -0.560, 1.212), (x, -0.578, 1.165), (x + R.uniform(-0.005, 0.005), -0.579, 1.150 - long)], [r * 1.3, r * 1.4, r * 1.1, r * 0.75], 7)
        pool = [(side * 0.79, -0.40, 1.232)] + [(side * 0.79 + 0.165 * math.cos(q) * R.uniform(0.85, 1.15), max(-0.555, -0.42 + 0.19 * math.sin(q) * R.uniform(0.85, 1.15)), 1.222) for q in (math.tau * i / 18 for i in range(18))]
        pool = wild.mesh_obj('pool', pool, [(0, 1 + i, 1 + (i + 1) % 18) for i in range(18)])
        wild.box_uv(pool, 1.0)
        S.add('wild_wax', pool)
        S.add('wild_wax', t.obj('drips'))
    # 틈 속: 까만 안벽과 바닥에서 올라오는 희미한 빛
    place('wild_void', wild.prism([(-0.30, -0.36), (0.30, -0.36), (0.30, 0.42), (-0.30, 0.42)], 0.40, 0.66))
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


def altar_all():
    altar()
    trio(-0.70, 0.18, 1.225, 5, 0.17, 0.34)
    trio(0.72, 0.16, 1.225, 5, 0.17, 0.36)
    candle(-0.80, -0.29, 1.215, 0.17, 0.052, glow=0)
    candle(0.80, -0.29, 1.215, 0.13, 0.055, glow=0)
    for a, r, z, n in ((207, 1.06, 0.31, 4), (226, 1.52, 0.15, 4), (333, 1.06, 0.31, 4), (314, 1.55, 0.15, 3)):
        a = math.radians(a)
        trio(math.cos(a) * r, math.sin(a) * r, z, n, 0.14, 0.32)


scaled(1.24, altar_all)


# 제단 앞의 화로. 불길은 타이틀의 손불과 같은 셰이더(VolumeFire.fx 의 Brazier)다. 제단이 막은 자리 안에 들어온다
BRAZIER = (0.0, -1.24)


def brazier(x, y, z):
    items = [('wild_iron', carve.turned([(0.33, 0), (0.33, 0.05), (0.26, 0.08), (0.14, 0.14), (0.105, 0.20), (0.155, 0.24), (0.155, 0.27), (0.115, 0.31), (0.26, 0.37), (0.395, 0.45), (0.440, 0.53), (0.460, 0.70), (0.505, 0.715), (0.505, 0.765), (0.460, 0.765), (0.43, 0.70), (0.05, 0.66)], 56, scale=0.55,
                                          relief=lambda t, z: np.where((z > 0.33) & (z < 0.53), 0.018 * np.abs(np.sin(t * math.pi * 28)), 0.0) + np.where((z > 0.02) & (z < 0.14), 0.016 * np.abs(np.sin(t * math.pi * 12)), 0.0)))]
    v, f, uv = [], [], []
    for k in range(14):         # 그릇 옆구리의 뚫린 무늬로 숯불이 샌다
        a = math.tau * (k + 0.5) / 14
        for da, z0, z1, r0, r1 in ((0.095, 0.545, 0.690, 0.449, 0.466), (0.06, 0.445, 0.515, 0.405, 0.440)):
            n = len(v)
            mid, rm = (z0 + z1) / 2, (r0 + r1) / 2
            v += [(math.cos(a) * r0, math.sin(a) * r0, z0), (math.cos(a + da) * rm, math.sin(a + da) * rm, mid), (math.cos(a) * r1, math.sin(a) * r1, z1), (math.cos(a - da) * rm, math.sin(a - da) * rm, mid)]
            f.append((n, n + 1, n + 2, n + 3))
            uv += [(0.50, 0), (0.30, 0), (0.18, 0), (0.30, 0)]
    c, heat = len(v), []         # 숯바닥: 틈은 달아오르고 덩어리 위는 재에 덮였다
    for j in range(7):
        for k in range(30):
            a, r = math.tau * k / 30, 0.44 * j / 6
            q = Vector((math.cos(a) * r, math.sin(a) * r, 0))
            n = noise.noise(q * 9) + 0.5 * noise.noise(q * 23)
            v.append((q.x, q.y, 0.725 - 0.10 * (r / 0.44) ** 2 + 0.035 * n))
            heat.append(max(0.015, 0.34 - 0.75 * n) * (1 - 0.65 * (r / 0.44) ** 2))
    for j in range(6):
        for k in range(30):
            q = [j * 30 + k, (j + 1) * 30 + k, (j + 1) * 30 + (k + 1) % 30, j * 30 + (k + 1) % 30]
            f.append(tuple(c + i for i in q))
            uv += [(heat[i], 0) for i in q]
    items.append(('glow_ember', wild.mesh_obj('ember', v, f, uv)))
    for k in range(22):
        a, r, w = R.uniform(0, math.tau), 0.40 * math.sqrt(R.random()), R.uniform(0.05, 0.10)
        items.append(('wild_core', carve.put(cuboid(w, w * 0.8, w * 0.7, 0.012), math.cos(a) * r, math.sin(a) * r, 0.70 - 0.08 * (r / 0.44) ** 2, R.uniform(0, 3), R.uniform(-0.4, 0.4))))
    t = wild.Tubes()
    for k in range(5):
        a = k * 1.27 + 0.3
        t.tube([(math.cos(a) * 0.40, math.sin(a) * 0.40, 0.745), (math.cos(a) * 0.09, math.sin(a) * 0.09, 0.78 + 0.03 * k), (-math.cos(a) * 0.26, -math.sin(a) * 0.26, 0.76 + 0.02 * k)], [0.040, 0.038, 0.030], 7, rough=0.4, seed=k)
    items.append(('wild_core', t.obj('logs')))
    group(items, (x, y, z), 0)
    S.fires.append({'at': (x, y, z + 0.74), 'size': 1.28, 'haze': 0.35})
    S.lamps.append({'at': (x, y - 0.50, z + 1.50), 'radius': 330, 'color': [255, 167, 102], 'power': 1.10, 'flicker': 0.22})


brazier(*BRAZIER, 0.384)
for a in (48, 132, 222, 318):
    x, y = at(math.radians(a), 4.66)
    trio(x, y, 0.307, 4, 0.18, 0.34)
for a in (76, 104, 164, 16):
    x, y = at(math.radians(a), 6.02)
    trio(x, y, LOW, 3, 0.15, 0.28)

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


def crypt_field(x, z):
    """납골당 비석의 앞면: 테, 글을 새길 판, 머리의 네 잎 무늬."""
    d = np.maximum(hewn.arch(x, z, 0.74, 1.60, 0.62), 0.20 - z)
    head = np.hypot(x, z - 1.965) - 0.155
    eye = hewn.foils(x, z - 1.965, 0.150, 4, math.pi / 4)
    crown = -1 + 0.62 * hewn.ramp(1.795, 1.812, z) - 0.62 * hewn.ramp(0, 0.014, -eye) + 0.55 * hewn.bead(head, 0.022) + 0.75 * hewn.bead(z - 1.80, 0.020)
    for side in (-1, 1):        # 어깨의 작은 세 잎
        crown -= 0.55 * hewn.ramp(0, 0.012, -hewn.foils(x - side * 0.235, z - 1.872, 0.068, 3, math.pi / 2)) * (z > 1.82)
    return np.where(d < 0, np.maximum(-1, crown), 0) + 0.45 * hewn.bead(d, 0.024) - 0.30 * hewn.bead(np.maximum(hewn.arch(x, z, 0.87, 1.61, 0.70), 0.11 - z), 0.012)


def spire_field(h):
    """첨탑 비석의 앞면: 아래의 네 잎 무늬, 빈 글판, 위의 창 무늬."""
    def field(x, z):
        k = 1 - 0.20 * z / h
        u = x / k
        foot = hewn.roundel(u, z - 0.36, 0.165)
        plate = np.maximum(np.abs(u) - 0.225, np.abs(z - 1.13) - 0.50)
        top = hewn.window(u, z, 0.45, h - 0.60, 0.34, 1.76, 0.017)
        out = foot * (z < 0.58) + np.where(z > 1.70, top, 0) - 0.55 * hewn.ramp(0, 0.014, -plate) + 0.5 * hewn.bead(plate, 0.018)
        for q in (0.585, 1.695):
            out = np.maximum(out, 0.8 * hewn.bead(z - q, 0.030))
        return out
    return field


def abyss_field(seed):
    """심연의 판: 가는 테 한 줄과 판을 가른 금."""
    g = np.random.default_rng(seed)
    p = [np.array([g.uniform(-0.3, 0.3), 2.4])]
    while p[-1][1] > 0.4:
        p.append(p[-1] + [g.normal(0, 0.11), -g.uniform(0.10, 0.24)])
    lines = [p, [p[4], p[4] + [0.16, -0.10], p[4] + [0.24, -0.30], p[4] + [0.42, -0.36]], [p[7 % len(p)], p[7 % len(p)] + [-0.14, -0.12], p[7 % len(p)] + [-0.34, -0.16]]]

    def field(x, z):
        far = np.full(len(x), 9.0)
        for path in lines:
            for a, b in zip(path, path[1:]):
                d = b - a
                t = np.clip(((x - a[0]) * d[0] + (z - a[1]) * d[1]) / (d @ d), 0, 1)
                far = np.minimum(far, np.hypot(x - a[0] - d[0] * t, z - a[1] - d[1] * t))
        side = x - np.interp(z, [q[1] for q in reversed(p)], [q[0] for q in reversed(p)])
        border = np.maximum(np.abs(x) - 0.40, np.abs(z - 0.95) - 0.76)
        return -0.9 * np.clip(1 - far / 0.020, 0, 1) - 0.22 * (side > 0) - 0.35 * hewn.bead(border, 0.014) - 0.35 * hewn.bead(border + 0.05, 0.010)
    return field


def stone(chapter, part):
    """비석 하나. 챕터마다 생김이 다르고 안 열린 판은 비어 있다."""
    items = []
    if chapter == 0:        # 납골당: 테를 두른 뾰족 홍예
        skip(R, 10)
        items.append(('wild_stone', hewn.tablet(hewn.ogive(0.98, 1.62, 0.78), lambda t: np.full_like(t, 2.4), crypt_field, -0.17, 0.12, 0.018, 0.065, 0.026, wear=0.0, chips=4, patch=0.0)))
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
            t.tube(path, [0.055 * (1 - 0.85 * i / 8) + 0.006 for i in range(9)], 9, rough=0.4, seed=k + part)
            for q in (3, 5):            # 갈라진 잔뿌리
                a = path[q]
                t.tube([a, a + Vector((side * 0.10, -0.01, 0.10)), a + Vector((side * 0.16, 0.00, 0.26)), a + Vector((side * 0.13, 0.02, 0.40))], [0.018, 0.014, 0.009, 0.003], 6, rough=0.4, seed=k + q)
        items.append(('wild_root', t.obj('roots')))
        face, w, tz = -0.24, 0.5, 1.5
    elif chapter == 2:      # 첨탑: 좁고 높으며 끝이 부러졌다
        h = R.uniform(2.35, 2.80)
        lean_ = R.uniform(-0.20, 0.20)
        skip(R, 15)
        ragged = lambda t: h + 0.10 + 0.16 * np.interp(t, (-1, -0.45, -0.1, 0.25, 0.6, 1), (0.1 + lean_, 0.9, 0.2, 1.3 + lean_, 0.7, -0.4)) + 0.03 * np.sin(t * 17 + part)
        items.append(('wild_stone', hewn.tablet(lambda v: 0.42 - 0.10 * v, ragged, spire_field(h), -0.16, 0.13, 0.018, 0.050, 0.024, chips=4, bite=0.12)))
        for x in (-0.37, 0.37):
            o = carve.shaft(h * 0.93, 0.056, 12, 0.7, part + x)
            o.data.transform(Matrix(((1, 0, -x * 0.23 / h, x), (0, 1, 0, -0.165), (0, 0, 1, 0.12), (0, 0, 0, 1))))
            items.append(('wild_stone', o))
        face, w, tz = -0.135, 0.42, 1.9
    else:                   # 심연: 빛을 먹는 검은 판
        h = R.uniform(1.75, 2.25)
        tops = [R.uniform(-0.25, 0.1), R.uniform(-0.1, 0.18), R.uniform(-0.2, 0.1), R.uniform(-0.1, 0.2)]
        skip(R, 5)
        items.append(('wild_black', hewn.tablet(lambda v: 0.52 - 0.02 * v, lambda t: h + np.interp(t, (-1, -0.31, 0.35, 1), tops[::-1]), abyss_field(part), -0.14, 0.12, 0.024, 0.045, 0.012, wear=0.0, chips=9, bite=0.17, patch=0.0)))
        face, w, tz = -0.125, 0.56, 1.5
    skip(R, 5)
    foot = 'wild_slab_old' if chapter == 1 else 'wild_stone'
    items.append((foot, carve.put(hewn.block(1.40, 0.70, 0.20, r=0.035, cell=0.09, chips=4), 0, -0.02, -0.14)))
    items.append((foot, carve.put(hewn.block(1.22, 0.56, 0.12, r=0.045, cell=0.09, chips=3), 0, -0.02, 0.055)))
    return items, face, w, tz

# ── 나선 계단 ─────────────────────────────────────────────────────


# 바깥 회랑
RUIN = R_OUT - 0.07
# 기둥: 지나온 각도, 발밑에서의 높이.
STUMPS = ((47.5, 1.5), (59.5, 2.3), (71.5, 3.6), (83.5, 3.6), (95.5, 3.7), (107.5, 4.0), (119.5, 3.9), (131.5, 4.0), (143.5, 3.4), (155.5, 1.9), (167.5, 3.9), (179.5, 2.9), (191.5, 1.5))


def core():
    """돌 틈 뒤를 채우는 속: 띠의 윗면·단의 앞면과 안팎의 벽."""
    parts = {'wild_core': ([], []), 'wild_vault_dark': ([], [])}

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
            m = (s0 + s1) / 2
            for r0, r1 in zip(radii, radii[1:]):
                quad('wild_vault_dark' if hollow(m, (r0 + r1) / 2) else 'wild_core', (*on(s1, r0), z), (*on(s0, r0), z), (*on(s0, r1), z), (*on(s1, r1), z))
            if not in_alcove(m, R_IN, 0.10):
                r = R_IN + 0.36
                quad('wild_vault_dark' if hollow(m, r) else 'wild_core', (*on(s1, r), LOW - 0.2), (*on(s0, r), LOW - 0.2), (*on(s0, r), z), (*on(s1, r), z))
            r = R_OUT - 0.16
            quad('wild_core', (*on(s0, r), LOW - 0.9), (*on(s1, r), LOW - 0.9), (*on(s1, r), z), (*on(s0, r), z))
            if STUMPS[0][0] < m < STUMPS[-1][0]:        # 회랑 밑동의 돌 틈으로 하늘이 비치지 않게 한다
                r = RUIN
                quad('wild_core', (*on(s1, r), z), (*on(s0, r), z), (*on(s0, r), z + 0.34), (*on(s1, r), z + 0.34))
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
        wild.box_uv(o, hewn.SCALE)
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
            m = (s0 + s1) / 2
            if in_tower(*on(m, r + w / 2), -0.35):
                continue
            pave(arc(r, r + w, math.radians(FIRST - s1), math.radians(FIRST - s0)), 1.0, z, facing() if hollow(m, r) else None)
        r += w

# 계단: 한 단이 돌 너덧 개다. 발이 닿는 가운데가 닳았다
for a, b, z in STEPS:
    cuts = [R_IN + 0.02]
    while cuts[-1] < R_OUT - 1.3:
        cuts.append(cuts[-1] + R.uniform(0.72, 1.05))
    cuts.append(R_OUT - 0.28)
    for r0, r1 in zip(cuts, cuts[1:]):
        pts = arc(r0, r1, math.radians(FIRST - b - 0.35), math.radians(FIRST - a), 0.010)
        lift = R.uniform(-0.016, 0.010)
        skip(R, 5)
        o = hewn.flag(pts, 0.34 + lift, r=0.019, step=0.085, wobble=0.008, bites=4, deep=0.038, wave=0.007, dip=lambda x, y: 0.030 * np.exp(-((np.hypot(x, y) - 12.7) / 0.85) ** 2))
        x, y = on((a + b) / 2, (r0 + r1) / 2)
        place(facing() if hollow((a + b) / 2, r0) else damp(x, y), o, (0, 0, z + lift))

# ── 안쪽 옹벽 ─────────────────────────────────────────────────────

COURSE = 0.345
UNIT = math.radians(1) * R_IN        # 벽을 따라 1도의 길이
# 기둥 사이의 작은 벽감: 지나온 각도, 폭, 시렁, 곧은 높이, 홍예 높이, 지붕 끝
NICHES = ((66.0, 0.46, 0.48, 0.84, 0.35, 1.36), (82.4, 0.46, 0.48, 0.84, 0.35, 1.36), (95.6, 0.50, 0.54, 0.96, 0.38, 1.50), (109.1, 0.62, 0.70, 1.24, 0.50, 2.14),
          (139.4, 0.62, 0.70, 1.24, 0.50, 2.14), (152.85, 0.80, 0.78, 1.52, 0.66, 2.70), (163.95, 0.62, 0.76, 1.46, 0.54, 2.44), (184.65, 0.62, 0.76, 1.46, 0.54, 2.44), (195.75, 0.62, 0.76, 1.46, 0.54, 2.44))
# 다발 기둥. 큰 홍예의 한가운데는 비운다
PIERS = [17.0 + 14.3 * k for k in (0, 1, 2, 3, 5, 6, 9, 10, 12, 13)]


def holes(z0, z1):
    """벽의 한 줄(본바닥 위 z0~z1)에서 홍예와 벽감이 차지하는 구간."""
    out = []
    for s, hw, spring, rise, _ in ARCHES.values():
        h = carve.arch_half(z0 + 0.04, 2 * hw, spring, rise)
        if h > 0:
            out.append((s * UNIT - h - 0.12, s * UNIT + h + 0.12))
    for s, w, sill, spring, rise, _ in NICHES:
        h = carve.arch_half(max(z0 + 0.04, 0), w, spring, rise) if z1 > sill else 0
        if h > 0:
            out.append((s * UNIT - h - 0.06, s * UNIT + h + 0.06))
    return out


for row in range(16):
    z = LOW - 0.08 + row * COURSE
    for a, b in carve.spans(0.0, LAST * UNIT, holes(z - LOW, z - LOW + COURSE)):
        for x0, x1 in carve.split(R, a, b):
            m = (x0 + x1) / 2 / UNIT
            h = min(COURSE, min(tread(x0 / UNIT), tread(m)) - 0.17 - z)
            if h < 0.12 or in_tower(*on(m, R_IN + 0.13), -0.3):
                continue
            x, y = on(m, R_IN + 0.13 + R.uniform(-0.022, 0.022))
            lay(facing() if hollow(m, R_IN) else damp(x, y, 0.12), x1 - x0 - 0.016, 0.38, h - 0.012, x, y, z, math.radians(FIRST - m - 90))
# 갓돌
for a, b, z in LANDINGS + STEPS:
    n = max(1, round(math.radians(b - a) * R_IN / 0.82))
    for i in range(n):
        m = a + (b - a) * (i + 0.5) / n
        x, y = on(m, R_IN + 0.12)
        if not in_tower(x, y, -0.2):
            # 벽보다 튀어나온 돌은 높이 지도에서 뺀다. 넣으면 그 아래 벽 전체가 제 그림자에 묻힌다
            lay(FLAT, math.radians(b - a) * R_IN / n - 0.014, 0.56, 0.19, x, y, z - 0.17, math.radians(FIRST - m - 90), 0.010, 2)


def bay(s):
    """안쪽 벽의 그 자리로 옮기는 셈. → (자리, 도는 각, 자리 바꾸기)"""
    x, y = on(s, R_IN)
    turn = math.radians(FIRST - s - 90)
    out = lambda u, v, z: (x + math.cos(turn) * u - math.sin(turn) * v, y + math.sin(turn) * u + math.cos(turn) * v, LOW + z)
    return (x, y, LOW), turn, out


def backing(w, foot, spring, rise, wide=0.5, y=0.07):
    """홍예와 네모난 돌 사이의 틈을 막는 속."""
    path = [(w / 2, foot, 1, 0)] + carve.arch_path(w, spring, rise, 9) + [(-w / 2, foot, -1, 0)]
    return 'wild_vault_dark', carve.sweep(path, [(0.02, y), (wide, y)], caps=False)


def recess(key, k, stones):
    """옹벽의 큰 홍예. 겹겹의 쇠시리와 두 쌍의 가는 기둥, 돌을 쌓은 안벽."""
    s, hw, spring, rise, deep = ARCHES[key]
    w, front = 2 * hw, 0.07 + hw * hw / 21
    items = carve.moulded_arch(R, w, spring, rise, k, deep, front, stones)
    items.append(backing(w, 0, spring, rise))
    for path in ([(hw, 0), (hw, spring)], [(-hw, spring), (-hw, 0)]):
        items.append((FLAT, carve.sweep(carve.line_path(path), carve.moulding(k, deep, front), (R.random(), R.random()))))
    for side in (-1, 1):
        items.append((FLAT, carve.put(carve.shaft(spring + 0.03, 0.062 * k, 10, 0.7, R.random()), side * (hw + 0.10 * k), -front - 0.06, 0)))
        items.append((FLAT, carve.put(carve.shaft(spring + 0.03, 0.050 * k, 10, 0.7, R.random()), side * (hw + 0.26 * k), -front - 0.10, 0)))
        items.append((FLAT, carve.slab_box(R, 0.42 * k, 0.34, 0.14, side * (hw + 0.17 * k), 0.10 - front, 0)))
    z = 0.0
    while z < spring + rise * 0.72:
        for x0, x1 in carve.split(R, -hw - 0.12, hw + 0.12, 0.42, 0.74):
            items.append((R.choice(('wild_vault_dark', 'wild_vault_dark', 'wild_vault_old')), carve.put(cuboid(x1 - x0 - 0.014, 0.3, 0.33), (x0 + x1) / 2, deep + 0.15 + R.uniform(-0.015, 0.015), z - 0.05)))
        z += 0.34
    for x0, x1 in carve.split(R, -hw, hw, 0.5, 0.8):
        items.append(('wild_vault_dark', carve.put(cuboid(x1 - x0 - 0.02, deep + 0.10, 0.17), (x0 + x1) / 2, deep / 2 - 0.05, -0.155)))
    return items


def niche(s, w, sill, spring, rise, peak, glow=1.0):
    loc, turn, out = bay(s)
    k = 0.8 + 0.5 * (w - 0.46) / 0.34
    items = carve.shrine(R, w, sill, spring, rise, peak, 0.27, True, k, 'wild_vault_dark')
    items = [(p, carve.put(o, 0, -0.05)) for p, o in items] + [backing(w, sill, spring, rise, 0.26, 0.03)]
    group(items, loc, turn)
    trio(*out(R.uniform(-0.04, 0.04), -0.10, sill), n=R.choice((3, 4, 5)), spread=0.11 + 0.08 * (w - 0.46), tall=0.27, glow=glow)


for spot in NICHES:
    niche(*spot)


def apse():
    """북쪽 한가운데의 큰 홍예. 가운데 기둥에서 갈빗대가 갈라지고 두 칸에 벽감이 하나씩 있다."""
    s, hw, spring, rise, deep = ARCHES['apse']
    loc, turn, out = bay(s)
    items = recess('apse', 1.25, 13)
    back = deep - 0.05
    items.append((FLAT, carve.put(carve.shaft(spring + 0.16, 0.075, 12, 0.6), 0, back - 0.07, 0)))
    items.append((FLAT, carve.slab_box(R, 0.34, 0.32, 0.12, 0, deep, 0)))
    items.append((FLAT, carve.scallop(carve.arch_path(2 * hw, spring, rise, 30), 9, 0.130, 0.0, 0.06)))      # 큰 홍예 안선의 잔 잎
    top_ = spring + 0.14
    for side in (-1, 1):
        for part, o in carve.moulded_arch(R, hw - 0.10, spring + 0.12, 0.80, 0.55, 0.06, 0.0, 7):
            items.append((part, carve.put(o, side * hw / 2, back, 0)))
        for reach, lift in ((0.34, 1.02), (0.72, 0.86), (1.10, 0.52)):        # 부챗살로 번지는 갈빗대
            pts = [(side * reach * (1 - math.cos(q * math.pi / 2 / 14)) + side * 0.012, top_ + lift * math.sin(q * math.pi / 2 / 14)) for q in range(15)]
            items.append((FLAT, carve.bar(carve.line_path(pts if side < 0 else pts[::-1]), 0.55, (R.random(), R.random()), back - 0.05)))
        for part, o in carve.shrine(R, 0.44, 0.52, 0.92, 0.36, 1.46, 0.05, True, 0.75, 'wild_vault_dark'):
            items.append((part, carve.put(o, side * hw / 2, back - 0.02, 0)))
        trio(*out(side * hw / 2, back - 0.12, 0.52), n=4, spread=0.12, tall=0.27)
    group(items, loc, turn)
    S.lamps.append({'at': out(0.0, -0.10, 1.15), 'radius': 250, 'color': [255, 168, 104], 'power': 0.95, 'flicker': 0.15})
    # 벽감 속은 막지 않는다. 같은 칸 위로 층참이 지나가므로 막으면 나선 계단이 끊긴다. 뜰 쪽은 옹벽의 턱이 막는다
    return bay(122.0)[2]


def lathe(profile, sides=14):
    t = wild.Tubes()
    t.tube([(0, 0, z) for _, z in profile], [r for r, _ in profile], sides * 2, ureps=1, vscale=0.6)
    return t.obj('lathe')


def urn(items, x, y, z, s, tilt=0.05):
    o = lathe([(0.10, 0), (0.17, 0.06), (0.215, 0.20), (0.19, 0.33), (0.11, 0.41), (0.10, 0.45), (0.13, 0.48), (0.10, 0.475), (0.05, 0.40)], 16)
    items.append(('wild_clay', wild.move(o, (x, y, z), (R.uniform(-tilt, tilt), R.uniform(-tilt, tilt), 0), s)))


def urns():
    """이름 없는 이들의 유골함을 얹은 돌 시렁. 두 갈래 창살 아래에 있다."""
    s, hw, spring, rise, deep = ARCHES['east']
    loc, turn, out = bay(s)
    items = recess('east', 1.1, 13)
    items += [(p, carve.put(o, 0, deep - 0.06, 0)) for p, o in carve.tracery(R, 2 * hw - 0.06, spring + 0.1, rise, None, 0.95, 0.0, 1.0)]
    items.append((FLAT, carve.slab_box(R, 2 * hw - 0.02, 0.50, 0.12, 0, deep, 0.84)))
    items.append((FLAT, carve.put(hewn.band('quatrefoil', 2 * hw - 0.10, 0.17, 0.040, 0.013), 0, deep - 0.475, 0.665)))
    for x in (-hw + 0.22, 0, hw - 0.22):
        items.append((FLAT, carve.slab_box(R, 0.20, 0.40, 0.84, x, deep, 0)))
    for x, k in ((-0.92, 0.78), (-0.62, 0.62), (0.40, 0.70), (0.72, 0.85)):
        urn(items, x, deep - 0.24, 0.955, k)
    group(items, loc, turn)
    trio(*out(-0.10, deep - 0.26, 0.96), n=5, spread=0.15, tall=0.32)
    S.lamps.append({'at': out(0.0, -0.10, 1.45), 'radius': 215, 'color': [255, 168, 104], 'power': 0.85, 'flicker': 0.16})


def crypt():
    """서쪽 층참 밑의 낮은 홍예. 작은 제단에 초가 녹아 있다."""
    s, hw, spring, rise, deep = ARCHES['west']
    loc, turn, out = bay(s)
    items = recess('west', 0.85, 9)
    items.append(('wild_altar', carve.slab_box(R, 0.92, 0.42, 0.36, 0, deep, 0)))
    items.append(('wild_altar', carve.slab_box(R, 1.04, 0.48, 0.08, 0, deep, 0.36)))
    group(items, loc, turn)
    trio(*out(-0.24, deep - 0.24, 0.44), n=5, spread=0.13, tall=0.32)
    trio(*out(0.28, deep - 0.22, 0.44), n=4, spread=0.12, tall=0.24, glow=0.6)
    S.lamps.append({'at': out(0.0, -0.10, 0.95), 'radius': 160, 'color': [255, 167, 102], 'power': 0.85, 'flicker': 0.2})


KEEPER = apse()
urns()
crypt()


def pinnacle(k, h=0.62):
    """네모뿔 첨탑. 밑에 작은 박공이 면마다 있고 모서리에 이파리 장식이 돋는다."""
    items = [(FLAT, carve.put(carve.turned([(0.25 * k, 0), (0.25 * k, 0.05 * k), (0.19 * k, 0.09 * k), (0.03 * k, h * k)], 4), turn=math.pi / 4))]
    skip(R, 8)
    for q in range(4):
        a = math.pi / 2 * q
        for i in range(4):
            t = 0.16 + 0.19 * i
            r = (0.19 * (1 - t) + 0.03 * t) * k + 0.010
            c = math.pi / 4 + a
            items.append((FLAT, carve.put(carve.crocket(0.030 * k * (1 - 0.10 * i), i + q), math.cos(c) * r, math.sin(c) * r, (0.09 + (h - 0.09) * t) * k, c)))
        front = [(-0.125 * k, 0.03 * k), (0.0, 0.225 * k), (0.125 * k, 0.03 * k)][::-1]
        items.append((FLAT, carve.put(carve.bar(carve.line_path(front), 0.42 * k, (0.1 * q, 0.3), -0.168 * k), turn=a)))
    items += [(FLAT, carve.put(o, 0, 0, (h - 0.03) * k)) for o in carve.finial(0.95 * k, 1.0)]
    return items


def ledge(w, d, h, y, z, grow=0.05):
    """기둥을 두른 돌림띠: 물러난 돌, 둥근 쇠시리, 내민 윗돌의 세 겹."""
    top = [(w - grow, d - grow, 0.30, 0.0, 0.010), (w - grow * 0.2, d - grow * 0.2, 0.42, 0.26, 0.045), (w + grow, d + grow, 0.36, 0.64, 0.016)]
    return [(FLAT, carve.put(hewn.block(a, b, h * t, r=r, cell=0.10, chips=1, deep=0.06), 0, y, z + h * at_)) for a, b, t, at_, r in top]


def pier(s, crown):
    """벽에 붙은 다발 기둥. 무늬를 새긴 대좌에서 솟아 난간 위까지 오르고 첨탑이나 부러진 토막으로 끝난다."""
    loc, turn, out = bay(s)
    high = min(tread(s - 1.6), tread(s + 1.6)) - LOW
    items = [(facing(), carve.put(cuboid(0.86, 0.74, 0.20, 0.012, 2), 0, -0.33, -0.05)), (facing(), carve.put(cuboid(0.74, 0.64, 0.14, 0.012, 2), 0, -0.29, 0.14))]
    z = 0.27
    while z < high - 0.12:
        h = min(R.uniform(0.40, 0.58), high - 0.10 - z)
        if high - 0.10 - z - h < 0.16:
            h = high - 0.10 - z
        items.append((facing(), carve.put(cuboid(0.50, 0.50, h - 0.010, 0.010), R.uniform(-0.008, 0.008), -0.20, z)))
        z += h
    if high > 1.0:
        base = 0.27
        if high > 1.6:                  # 대좌: 앞면에 창 무늬를 새기고 돌림띠를 둘렀다
            base = 0.27 + min(0.66, 0.30 * high)
            tall = base - 0.27
            items.append((FLAT, carve.put(hewn.block(0.66, 0.56, tall, r=0.020, cell=0.12, chips=2), 0, -0.27, 0.27)))
            items.append((FLAT, carve.put(hewn.panel(0.56, tall - 0.05, lambda x, z: hewn.window(x, z, 0.46, tall * 0.42, tall * 0.42, 0.055, 0.016), 0.050, 0.015), 0, -0.556, 0.285)))
            items += ledge(0.70, 0.62, 0.115, -0.275, base)
            base += 0.115
        for x, y, r in ((0, -0.47, 0.125), (-0.255, -0.34, 0.085), (0.255, -0.34, 0.085)):
            items.append((FLAT, carve.put(carve.shaft(high - 0.09 - base, r, 14, 0.75, s + x), x, y, base)))
        for x in (-0.150, 0.150):        # 사이의 가는 기둥
            items.append((FLAT, carve.put(carve.shaft(high - 0.09 - base, 0.042, 12, 0.75, s + x), x, -0.445, base)))
        if high > 2.6:                  # 허리의 돌림띠
            items += ledge(0.68, 0.58, 0.10, -0.30, base + (high - base) * 0.52, 0.03)
    skip(R, 22)
    items += ledge(0.80, 0.72, 0.20, -0.24, high - 0.10)
    z = high + 0.10
    tall = R.uniform(0.62, 0.74)
    skip(R, 11)
    items.append((FLAT, carve.put(hewn.block(0.46, 0.46, tall, r=0.018, cell=0.12, chips=1), 0, -0.14, z)))
    items.append((FLAT, carve.put(hewn.panel(0.36, tall - 0.04, lambda x, q: hewn.window(x, q, 0.34, tall * 0.52, tall * 0.30, 0.07, 0.014), 0.050, 0.014), 0, -0.378, z + 0.015)))
    for side in (-1, 1):                # 옆면의 막힌 창
        items.append((FLAT, carve.put(hewn.panel(0.34, tall - 0.04, lambda x, q: hewn.lancet(x, q, 0.24, tall * 0.55, tall * 0.26, 0.07, 0.014), 0.045, 0.018), side * 0.236, -0.14, z + 0.015, side * math.pi / 2)))
    for x in (-0.205, 0.205):
        items.append((FLAT, carve.put(carve.shaft(tall, 0.046, 14, 9, s + x), x, -0.375, z)))
    z += tall
    skip(R, 11)
    items += ledge(0.56, 0.58, 0.12, -0.15, z - 0.02)
    z += 0.10
    if crown == 'spire':
        items += [(p, carve.put(o, 0, -0.15, z)) for p, o in pinnacle(1.05)]
    group(items, loc, turn)
    if crown == 'candle':
        trio(*out(0, -0.15, z), n=4, spread=0.13, tall=0.30, glow=0.9)
    S.block(*on(s, R_IN - 0.35), 0.36)


for s, crown in zip(PIERS, ('candle', 'candle', 'candle', 'spire', 'spire', 'candle', 'candle', 'spire', 'candle', '')):
    pier(s, crown)

# 안쪽 난간: 뾰족 홍예가 이어지고 군데군데 허물어졌다
posts = sorted([0.9] + [PIERS[0] + 14.3 * k / 2 for k in range(-2, 27)] + [k[0] for k in KNOTS if k[0] > 2])
posts = [s for i, s in enumerate(posts) if i == 0 or s - posts[i - 1] > 1.2]
for s0, s1 in zip(posts, posts[1:]):
    (x0, y0), (x1, y1) = on(s0, R_IN + 0.13), on(s1, R_IN + 0.13)
    if in_tower(x1, y1, -0.1) or s1 > 204:
        continue
    z0, z1 = stand(*on(s0, 12.0)), stand(*on(s1, 12.0))
    gone = s0 > 12 and noise.noise(Vector((s0 * 0.31, 3.0, 1.0))) > 0.30
    length = math.hypot(x1 - x0, y1 - y0) - 0.01
    part = FLAT if hollow((s0 + s1) / 2, R_IN) else 'wild_stone'
    group(carve.balusters(R, length, z1 - z0, 0.70, 0.16, 0.36, gone, part), (x0, y0, max(z0, tread(s0) - 0.10) + 0.015), math.atan2(y1 - y0, x1 - x0))
for s in (0.9,):        # 계단이 시작하는 기둥
    x, y = on(s, R_IN + 0.13)
    turn = math.radians(FIRST - s - 90)
    lay('wild_stone', 0.46, 0.46, 0.98, x, y, LOW - 0.04, turn, 0.02, 2)
    lay(FLAT, 0.60, 0.60, 0.13, x, y, LOW + 0.94, turn, 0.01, 2)
    trio(x, y, LOW + 1.07, 4, 0.14, 0.32)
for s in np.arange(0.5, 11.0, 1.4):
    S.block(*on(float(s), R_IN + 0.12), 0.34)

# 앞에서 보이는 바깥벽(남서쪽 계단 밑)
for row in range(9):
    z = LOW - 1.6 + row * COURSE
    if z < LOW - 0.5:
        continue
    for x0, x1 in carve.split(R, 0.0, 60 * math.radians(1) * R_OUT, 0.50, 0.84):
        m = math.degrees((x0 + x1) / 2 / R_OUT)
        h = min(COURSE, tread(max(0, m - 1)) - 0.07 - z)
        if h > 0.12:
            x, y = on(m, R_OUT - 0.20 + R.uniform(-0.02, 0.02))
            lay(damp(x, y, 0.2), x1 - x0 - 0.016, 0.40, h - 0.012, x, y, z, math.radians(FIRST - m - 90))
for s in np.arange(0.0, LAST, 1.7):
    S.block(*on(float(s), R_OUT - 0.10), 0.42)
# 남서쪽 띠의 바깥 난간
edge = sorted([0.6, 47.0] + [7.2 * k for k in range(1, 7)] + [k[0] for k in KNOTS if 2 < k[0] < 46])
for s0, s1 in zip(edge, edge[1:]):
    (x0, y0), (x1, y1) = on(s0, R_OUT - 0.20), on(s1, R_OUT - 0.20)
    z0, z1 = stand(*on(s0, 12.0)), stand(*on(s1, 12.0))
    group(carve.balusters(R, math.hypot(x1 - x0, y1 - y0) - 0.01, z1 - z0, 0.72, 0.18, 0.40, noise.noise(Vector((s0 * 0.37, 8.0, 1.0))) > 0.34), (x0, y0, z0 + 0.02), math.atan2(y1 - y0, x1 - x0))
for s in (0.6, 28.8, 47.0):
    x, y = on(s, R_OUT - 0.20)
    turn, z = math.radians(FIRST - s - 90), stand(*on(s, 12.0))
    lay('wild_stone', 0.46, 0.46, 0.92, x, y, z - 0.04, turn, 0.02, 2)
    lay(FLAT, 0.60, 0.60, 0.13, x, y, z + 0.88, turn, 0.01, 2)
    if s != 28.8:
        trio(x, y, z + 1.01, 4, 0.14, 0.30)

# ── 바깥을 두른 무너진 회랑 ───────────────────────────────────────

# 칸: 한가운데의 남은 높이
CROWNS = (0.9, 1.5, 3.7, 2.6, 3.8, 3.1, 3.85, 3.6, 1.5, 2.2, 3.7, 1.2)
OPEN = (2.22, 1.44, 1.70)       # 칸의 홍예: 폭, 곧은 높이, 홍예 높이


def arcade_stone():
    return R.choice((FLAT, FLAT, 'wild_vault_old', 'wild_vault_dark'))


def stump(s, h):
    """회랑의 기둥. 네 면에 가는 기둥이 붙고 끝은 허물어졌다."""
    x, y = on(s, RUIN)
    items = [(arcade_stone(), carve.put(cuboid(0.82, 0.80, 0.24, 0.012, 2), 0, 0, -0.06)), (FLAT, carve.put(cuboid(0.70, 0.68, 0.13, 0.012, 2), 0, 0, 0.17))]
    z = 0.29
    while z < h - 0.1:
        d = min(R.uniform(0.34, 0.50), h - z)
        shrunk = R.uniform(0.62, 0.95) if h - z - d < 0.2 else 1.0         # 맨 위 돌은 이지러졌다
        items.append((arcade_stone(), carve.put(cuboid(0.52 * shrunk, 0.52, d - 0.010, 0.012, 1), R.uniform(-0.012, 0.012), R.uniform(-0.01, 0.01), z)))
        z += d
    for k, (dx, dy) in enumerate(((0, -0.29), (-0.27, -0.10), (0.27, -0.10), (-0.20, -0.25), (0.20, -0.25))):
        tall = min(OPEN[1] + 0.03, h - 0.4) if k in (1, 2) else h - R.uniform(0.15, 0.7)
        if tall > 0.6:
            items.append((FLAT, carve.put(carve.shaft(tall - 0.29, (0.10, 0.075, 0.075, 0.055, 0.055)[k], 12 if k < 1 else 9, 0.8, s + k, cap=k in (1, 2) or R.random() < 0.6), dx, dy, 0.29)))
    group(items, (x, y, tread(s)), math.radians(FIRST - s - 90))


def span_of(i):
    """회랑의 한 칸. 남은 윗선이 기둥 높이 둘과 가운데 높이를 잇고, 그 위의 돌은 떨어져 나갔다."""
    (s0, h0), (s1, h1), mid = STUMPS[i], STUMPS[i + 1], CROWNS[i]
    s = (s0 + s1) / 2
    z0, z1 = tread(s0), tread(s1)
    base = max(z0, z1)
    h0, h1 = h0 + z0 - base, h1 + z1 - base
    x, y = on(s, RUIN * math.cos(math.radians((s1 - s0) / 2)) + 0.05)
    half = RUIN * math.sin(math.radians((s1 - s0) / 2))
    flush = i == 6           # 창살 회랑을 얹는 칸은 윗선이 고르게 기운다

    def crown(u):
        t = abs(u) / half
        v = mid * (1 - t) + (h0 if u < 0 else h1) * t
        if flush:
            return mid + 0.20 * u / half
        return v + 0.42 * noise.noise(Vector((u * 1.7 + i * 5, 2.0, 7.0))) + 0.22 * noise.noise(Vector((u * 5.1 + i * 3, 4.0, 1.0)))

    w, spring, rise = OPEN
    items = []
    z, row = min(z0, z1) - base, 0
    while z < 6.2:
        hole = carve.arch_half(max(z + 0.05, 0), w, spring, rise) if z > 0.62 else 0
        for a, b in carve.spans(-half + 0.24, half - 0.24, [(-hole - 0.10, hole + 0.10)] if hole > 0 else []):
            for x0, x1 in carve.split(R, a, b, 0.42, 0.78):
                m = (x0 + x1) / 2
                if z + 0.30 > (crown(m) if z > 0.30 else 9):
                    continue
                if z < 0.40 and z + base < tread(s + math.degrees(m / RUIN)) - 0.3:
                    continue
                items.append((arcade_stone(), carve.put(cuboid(x1 - x0 - 0.014, 0.40, 0.33, 0.012), m, R.uniform(-0.02, 0.02), z, R.uniform(-0.02, 0.02))))
        z += 0.34
        row += 1
    left = lambda a, b: b < crown(a) + 0.10 or (b < spring + rise * 0.42 and b < (h0 if a < 0 else h1) + 0.2)
    items += carve.moulded_arch(R, w, spring, rise, 0.95, 0.21, 0.20, 11, left)
    if crown(0) > spring + rise:
        items.append(backing(w, spring - 0.1, spring, rise, 0.40, -0.16))
    if i in (4, 5, 7, 10):              # 남은 창살
        g = random.Random(i)
        cut, lean = g.uniform(0.9, 1.5), g.choice((-1, 1))
        items += carve.tracery(R, w - 0.04, spring, rise, lambda a, b: b < spring + rise * 0.98 and left(a, b) and not (b < spring + 0.1 and lean * a > -0.2 and b > cut), 1.15, 0.0, 0.62)
    if flush:                           # 기울어진 창살 회랑
        a, b = -half + 0.05, half - 0.05
        rail = carve.balusters(R, b - a, 0.40, 1.16, 0.26, 0.62, 0, FLAT)
        items += [(p, carve.put(o, a, 0, crown(a) - 0.02)) for p, o in rail]
        o = upright(wild.prism([(a, crown(a) - 0.6), (b, crown(b) - 0.6), (b, crown(b) + 0.02), (a, crown(a) + 0.02)], -0.17, 0.17))
        wild.box_uv(o, hewn.SCALE)
        items.append((FLAT, o))
    group(items, (x, y, base), math.radians(FIRST - s - 90))
    return crown


for s, h in STUMPS:
    stump(s, h)
CROWN = [span_of(i) for i in range(len(CROWNS))]
# 탑으로 이어지는 낮은 벽
for row in range(3):
    for x0, x1 in carve.split(R, 191.5 * math.radians(1) * R_OUT + 0.3, 203.5 * math.radians(1) * R_OUT, 0.5, 0.8):
        m = math.degrees((x0 + x1) / 2 / R_OUT)
        x, y = on(m, R_OUT - 0.20)
        if in_tower(x, y, 0.1) or (row and row * 0.33 > 0.7 + 0.8 * noise.noise(Vector((m * 0.4, 9.0, 2.0)))):
            continue
        lay(damp(x, y), x1 - x0 - 0.016, 0.42, 0.32, x, y, tread(m) - 0.06 + row * 0.33, math.radians(FIRST - m - 90))
for s, r in ((194.5, 14.10), (203.5, 14.30)):       # 띠 안쪽으로 나온 기둥 밑동과 탑 어귀의 돌
    S.block(*on(s, r), 0.20)


def column(x, y, z, h, r=0.36, seed=0, base=True, show=True):
    """홈이 파인 기둥의 남은 토막. 끝은 비스듬히 부러졌다. show 가 거짓이면 짓지 않는다(배치용 난수만 뽑는다)."""
    t = wild.Tubes()
    # 밑을 막지 않으면 worn 이 메시를 다시 나눌 때 기둥이 통째로 사라진다
    n = max(4, int(h / 0.45))
    lean = R.uniform(0, math.tau)
    path = [(0, 0, h * i / n) for i in range(n + 1)]
    t.tube([(0, 0, -0.03)] + path, [0.01] + [r * (1 - 0.10 * i / n) for i in range(n + 1)], 96, ureps=2, vscale=0.5, lobes=lambda u, a, p: 0.93 + 0.07 * abs(math.sin(a * 6)) ** 0.5)
    o = t.obj('column')
    for q in o.data.vertices:
        if q.co.z > h * (n - 0.5) / n:
            q.co.z += 0.42 * r / 0.36 * (math.cos(math.atan2(q.co.y, q.co.x) - lean) * math.hypot(q.co.x, q.co.y) / r) + 0.10 * noise.noise(Vector((q.co.x * 7, q.co.y * 7, seed)))
    items = [('wild_stone', worn(o, 0.040, 0.006, 3, 0.16, 2600))]
    if base:
        items.append(('wild_stone', worn(wild.prism([(-r * 1.4, -r * 1.4), (r * 1.4, -r * 1.4), (r * 1.4, r * 1.4), (-r * 1.4, r * 1.4)], -0.1, 0.20), 0.05, 0.010, 3, 0.14, 420)))
        o = carve.turned([(r * 1.30, 0.19)] + carve.torus(r * 1.24, 0.20, 0.32, r * 0.16) + [(r * 1.12, 0.345), (r * 1.10, 0.37)] + carve.torus(r * 1.08, 0.38, 0.46, r * 0.12) + [(r * 1.02, 0.48)], 48)
        items.append(('wild_stone', o))
    turn = R.uniform(0, 6)
    if show:
        group(items, (x, y, z), turn)


for k, (s, h) in enumerate(((53.5, 1.9), (149.5, 1.5), (197.0, 2.6), (28.0, 1.1))):
    x, y = on(s, R_OUT - 0.62)
    column(x, y, tread(s) - 0.05, h, seed=k, show=k < 3)       # 마지막 하나는 비석과 겹치는 자리라 막힌 칸만 남긴다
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
S.lamps.append({'at': (x + math.sin(t) * 0.75, y - math.cos(t) * 0.75, z + 1.25), 'radius': 200, 'color': [255, 165, 96], 'power': 0.8, 'flicker': 0.10})
for i, (x, y, t, z) in enumerate(STONES):
    side = 1 if i % 3 == 2 else -1
    trio(x + math.sin(t) * 0.48 + math.cos(t) * 0.66 * side, y - math.cos(t) * 0.48 + math.sin(t) * 0.66 * side, z, 4 if i < 3 else 3, 0.13, 0.28, 1.0 if i < 3 else 0.8)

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
        w = R.uniform(0.40, 0.66)
        db = w / r
        m = b + db / 2
        b += db
        h = min(COURSE, TOP - 0.18 - z)
        if h < 0.1 or not outside(m) or math.sin(m) > 0.55:
            continue
        # 남쪽 벽의 좁은 창
        if abs((m + 1.92 + math.pi) % math.tau - math.pi) * r < 0.34 and 3.0 < z + h / 2 < 4.1:
            continue
        x, y = ring_at(m, r + R.uniform(-0.030, 0.030))
        lay(damp(x, y + z, 0.10), w - 0.016, 0.42, h - 0.012, x, y, z, m + math.pi / 2)
n = 26
for k in range(n):
    b = math.tau * (k + 0.5) / n
    if not outside(b):
        continue
    wide = math.tau * TR / n
    lay(FLAT, wide - 0.014, 0.66, 0.19, *ring_at(b, TR + 0.05), TOP - 0.17, b + math.pi / 2, 0.010, 2)
    # 두 겹으로 내민 까치발
    lay(FLAT, 0.24, 0.46, 0.17, *ring_at(b, TR + 0.12), TOP - 0.34, b + math.pi / 2, 0.012, 2)
    lay('wild_vault_old', 0.22, 0.30, 0.16, *ring_at(b, TR + 0.08), TOP - 0.50, b + math.pi / 2, 0.012, 2)
    # 허물어져 높낮이가 다른 총안
    x, y = ring_at(b, TR - 0.06)
    lay(damp(x, y, 0.15), wide - 0.012, 0.36, 0.34, x, y, TOP + 0.01, b + math.pi / 2, 0.02, 2)
    if k % 2 == 0 and R.random() < 0.86:
        h = R.uniform(0.30, 0.40) if R.random() < 0.75 else R.uniform(0.14, 0.22)
        lay(damp(x, y, 0.15), wide * R.uniform(0.80, 0.98), 0.35, h, x, y, TOP + 0.35, b + math.pi / 2, 0.03, 2)
        if h > 0.28:
            lay(FLAT, wide * 1.02, 0.46, 0.09, x, y, TOP + 0.35 + h, b + math.pi / 2, 0.02, 2)
    S.block(*ring_at(b, TR - 0.08), 0.36)
for r0, r1, m in ((0.02, 0.92, 5), (0.92, 1.70, 11), (1.70, TR - 0.26, 17)):
    for k in range(m):
        q = arc(max(r0, 0.02), r1, math.tau * k / m, math.tau * (k + 1) / m, 0.016, TOWER, 3)
        pave(q, 1.0, TOP)
for k in range(n):          # 층참과 맞닿는 가장자리. 층참 포석이 끝난 자리의 틈을 메운다
    b = math.tau * (k + 0.5) / n
    if not outside(b):
        place('wild_slab_old' if k % 3 else 'wild_slab', hewn.flag(arc(TR - 0.27, TR + 0.42, math.tau * k / n, math.tau * (k + 1) / n, 0.010, TOWER, 2)), (0, 0, TOP - 0.022))
for b in BUTTRESS:
    items = []
    for w, d, z0, z1 in ((0.86, 0.86, LOW - 1.8, LOW + 1.1), (0.72, 0.66, LOW + 1.1, LOW + 2.6), (0.60, 0.46, LOW + 2.6, LOW + 3.7)):
        z = z0
        while z < z1 - 0.05:
            h = min(R.uniform(0.34, 0.46), z1 - z)
            items.append((R.choice(('wild_stone', 'wild_slab_old', 'wild_mossy')), carve.put(cuboid(w * R.uniform(0.97, 1.02), d + 0.2, h - 0.012, 0.014, 2), 0, 0.1 - d / 2, z)))
            z += h
        items.append((FLAT, carve.put(cuboid(w + 0.10, 0.20, 0.10, 0.01, 2), 0, -d + 0.02, z1 - 0.08)))
    group(items, (*ring_at(b, TR), 0), b + math.pi / 2)
    S.block(*ring_at(b, TR + 0.35), 0.42)
x, y = ring_at(-1.92, TR - 0.12)
group([(p, carve.put(o, 0, -0.06)) for p, o in carve.moulded_arch(R, 0.46, 0.66, 0.42, 0.55, 0.30, 0.02, 7)] + [(FLAT, carve.slab_box(R, 0.86, 0.34, 0.10, 0, 0.12, -0.10)), ('wild_void', carve.slab_box(R, 0.7, 0.05, 1.1, 0, 0.42, 0))], (*ring_at(-1.92, TR + 0.02), 3.02), -1.92 + math.pi / 2)
trio(*ring_at(-1.92, TR - 0.02), 3.02, 3, 0.10, 0.26, 0.8)
S.lamps.append({'at': (*ring_at(-1.92, TR + 0.35), 3.5), 'radius': 120, 'color': [255, 168, 102], 'power': 0.6, 'flicker': 0.2})


def portal(items, w, spring, rise, k, deep, front=0.0, stones=13):
    """홀로 선 문의 돌: 쌓은 기둥, 쇠시리를 두른 홍예, 그 위의 뾰족지붕 테."""
    hw, wide = w / 2, 0.52 * k
    for side in (-1, 1):
        z = -0.1
        while z < spring - 0.05:
            h = min(R.uniform(0.32, 0.46), spring - z)
            items.append((damp(side * 3, z * 2, 0.1), carve.put(cuboid(wide - 0.03, deep + 0.24, h - 0.012, 0.014, 2), side * (hw + wide / 2 + 0.03), deep / 2 - 0.07, z)))
            z += h
        items.append((FLAT, carve.put(cuboid(wide + 0.16, deep + 0.46, 0.20, 0.012, 2), side * (hw + wide / 2 + 0.03), deep / 2 - 0.10, -0.04)))
        items.append((FLAT, carve.put(cuboid(wide + 0.12, deep + 0.40, 0.12, 0.012, 2), side * (hw + wide / 2 + 0.03), deep / 2 - 0.10, spring - 0.06)))
        for x, r in ((hw + 0.10 * k, 0.062 * k), (hw + 0.30 * k, 0.072 * k)):
            items.append((FLAT, carve.put(carve.shaft(spring - 0.18, r, 12, 0.8, x * side), side * x, -front - 0.24, 0.12)))
    items += carve.moulded_arch(R, w, spring, rise, k, deep, front + 0.12, stones)
    # 홍예 바깥을 두른 막돌. 이어지지 않게 크기를 섞는다
    path = carve.arch_path(w, spring, rise, 12)
    n = stones + 3
    for i in range(n):
        cut = carve.resample(path, i / n + 0.004, (i + 1) / n - 0.004, 3)
        out = (0.345 * k + R.uniform(0.16, 0.26))
        items.append((R.choice((FLAT, 'wild_vault_old')), carve.sweep(cut, [(0.10 * k, deep), (0.10 * k, -0.02), (0.30 * k, -0.06), (out, -0.04 + R.uniform(-0.03, 0.03)), (out, deep + 0.05)], (R.random(), R.random()))))



def gable(items, w, spring, rise, k, foot, peak, reach, deep):
    """홍예와 뾰족지붕 테 사이를 채운 돌벽."""
    path = carve.arch_path(w, spring, rise, 12)
    n = len(path) - 1
    v, f = [], []
    for i, (x, z, nx, nz) in enumerate(path):
        t = 1 - 2 * i / n
        roof = (reach * t, foot + (peak - foot) * (1 - abs(t)))
        near = (x + nx * 0.30 * k, min(z + nz * 0.30 * k, roof[1] + 0.02) if abs(t) > 0.7 else z + nz * 0.30 * k)
        v += [(*near, 0), (*roof, 0)]
    m = len(v)
    v = [(x, -0.03, z) for x, z, _ in v] + [(x, deep, z) for x, z, _ in v]
    for i in range(n):
        a = 2 * i
        f += [(a + 3, a + 2, a, a + 1), (m + a + 2, m + a + 3, m + a + 1, m + a), (m + a + 1, m + a + 3, a + 3, a + 1)]
    o = wild.mesh_obj('gable', v, f, smooth=False)
    wild.box_uv(o, hewn.SCALE, (R.random(), R.random()))
    items.append((FLAT, o))
    # 박공 가운데의 네 잎 둥근 창과 양옆의 작은 세 잎
    r = 0.20 * k
    z = spring + rise + 0.30 * k + r * 0.95
    items.append((FLAT, carve.bar(carve.circle(0, z, r), 0.85 * k, (0.2, 0.7), -0.045)))
    items.append((FLAT, carve.scallop(carve.circle(0, z, r - 0.03 * k), 4, r * 0.42, -0.075, -0.030)))
    items.append(('wild_vault_dark', carve.put(hewn.panel(2 * r, 2 * r, lambda x, q: np.where(np.hypot(x, q - r) < r, -1.0, 0.0), 0.020, 0.05), 0, -0.052, z - r)))


# ── 신부의 문(탑 위) ──────────────────────────────────────────────


def bride_door(x, y, base, turn):
    items = []
    w, spring, rise = 1.56, 1.62, 1.18
    inner = gothic(w, spring, rise, 12)
    # 문짝: 널빤지 여덟 장과 쇠 띠
    for k in range(8):
        x0, x1 = -0.77 + 1.54 * k / 8, -0.77 + 1.54 * (k + 1) / 8
        d = 0.012 if k in (3, 4) else 0.004
        pts = wild.clip_poly(inner, x0 + d, x1 - 0.004 if k != 3 else x1 - 0.014)
        o = upright(wild.apply(wild.bevel(wild.prism(pts, -0.05, 0.02 + R.uniform(-0.006, 0.006)), 0.010, 1, 30)))
        wild.box_uv(o, 0.55, (R.uniform(0, 1), R.uniform(0, 1)), 2)
        items.append(('wild_door', o))
    for z in (0.42, 1.24, 1.95):
        for side in (-1, 1):
            q = 0.70 if z < 1.9 else 0.52
            pts = [(side * 0.04, z - 0.045), (side * q, z - 0.030), (side * (q + 0.03), z), (side * q, z + 0.030), (side * 0.04, z + 0.045)]
            o = upright(wild.apply(wild.bevel(wild.prism(pts if side > 0 else pts[::-1], 0.015, 0.045), 0.008, 1, 30)))
            wild.box_uv(o, 0.6)
            items.append(('wild_iron', o))
            for k in range(4):
                items.append(('wild_iron', wild.stud((side * (0.12 + k * 0.17) * q / 0.7, -0.046, z), (0, -1, 0), 0.026)))
    for side in (-1, 1):
        t = wild.Tubes()
        t.tube([(side * 0.15 + 0.085 * math.sin(math.tau * k / 14), -0.075 - 0.02 * (1 - math.cos(math.tau * k / 14)) / 2, 1.02 + 0.085 * math.cos(math.tau * k / 14)) for k in range(15)], [0.014] * 15, 6, cap=False)
        items.append(('wild_iron', t.obj('pull')))
    portal(items, w, spring, rise, 1.0, 0.34)
    items += carve.gablet(R, w + 0.75, spring, rise + 0.5, spring + rise + 0.95, k=1.7)
    gable(items, w, spring, rise, 1.0, spring + 0.45, spring + rise + 0.95, w / 2 + 0.50, 0.30)
    # 문턱
    for k, (q, d, zt) in enumerate(((2.9, 1.25, 0.05), (2.4, 0.80, 0.14))):
        skip(R, 5)
        items.append(('wild_slab', carve.put(hewn.flag([(-q / 2, -d), (q / 2, -d), (q / 2, 0.35), (-q / 2, 0.35)], 0.2 + zt, r=0.040, bites=5, deep=0.07), 0, 0, zt)))
    group(items, (x, y, base), turn)
    for t in np.arange(-1.15, 1.16, 0.38):
        S.block(x + math.cos(turn) * float(t), y + math.sin(turn) * float(t), 0.40)


DOOR, DOOR_TURN = (15.15, 0.95), -0.52
bride_door(*DOOR, TOP + 0.02, DOOR_TURN)
for u, v, n in ((-1.45, -0.72, 5), (1.40, -0.76, 4)):
    trio(DOOR[0] + math.cos(DOOR_TURN) * u - math.sin(DOOR_TURN) * v, DOOR[1] + math.sin(DOOR_TURN) * u + math.cos(DOOR_TURN) * v, TOP + 0.01, n, 0.17, 0.34)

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


def bench(length=1.7):
    """돌 두 덩이에 돌판을 얹은 긴 의자."""
    items = []
    for sx in (-1, 1):
        items.append((damp(sx, length), carve.put(cuboid(0.34, 0.38, 0.38, 0.02, 2), sx * (length / 2 - 0.28), 0, -0.05, R.uniform(-0.08, 0.08))))
        items.append((FLAT, carve.put(cuboid(0.42, 0.44, 0.07, 0.014, 2), sx * (length / 2 - 0.28), 0, 0.30, R.uniform(-0.04, 0.04))))
    items.append(('wild_slab_old', worn(wild.prism([(-length / 2, -0.24), (length / 2, -0.24), (length / 2, 0.24), (-length / 2, 0.24)], 0.36, 0.47), 0.04, 0.012, 3, 0.16, 900)))
    return items


def stool(seed):
    """쓰러진 기둥머리를 뒤집어 놓은 걸상."""
    o = carve.turned([(0.24, 0), (0.24, 0.05), (0.19, 0.09), (0.21, 0.20), (0.30, 0.31), (0.33, 0.33), (0.33, 0.41), (0.30, 0.43)], 8, 0.05, seed)
    return [('wild_stone', o)]


def sit(items, x, y, turn, wide):
    group(items, (x, y, height(x, y) + 0.055), turn)
    c, s = math.cos(turn), math.sin(turn)
    for t in np.arange(-wide, wide + 0.01, 0.4):
        S.block(x + c * float(t), y + s * float(t), 0.34)


# 마른 성수반과 그 둘레의 돌 의자(북서쪽)
HEARTH = (-5.35, 6.75)


def basin(x, y):
    """여덟모 성수반. 물은 마르고 바닥에 촛농이 고였다."""
    eight = lambda r: r / math.cos(math.pi / 8)
    items = [('wild_stone', carve.put(carve.turned([(eight(0.92), -0.1), (eight(0.92), 0.10), (eight(0.88), 0.13)], 8), turn=math.pi / 8)),
             ('wild_slab_old', carve.put(carve.turned([(eight(0.70), 0.12), (eight(0.70), 0.27), (eight(0.66), 0.30)], 8), turn=math.pi / 8)),
             ('wild_stone', carve.put(carve.turned([(eight(0.40), 0.28), (eight(0.34), 0.36), (eight(0.27), 0.42), (eight(0.27), 0.62), (eight(0.36), 0.70), (eight(0.56), 0.80), (eight(0.60), 0.84), (eight(0.60), 1.06), (eight(0.64), 1.09), (eight(0.64), 1.16), (eight(0.52), 1.16), (eight(0.46), 0.98), (0.02, 0.94)], 8), turn=math.pi / 8))]
    for k in range(8):                   # 옆면마다 막힌 홍예
        a = math.tau * k / 8
        skip(R, 4)
        items.append((FLAT, carve.put(hewn.panel(0.44, 0.205, lambda x, z: hewn.roundel((x + 0.22) % 0.22 - 0.11, z - 0.1025, 0.088), 0.034, 0.012), math.cos(a) * 0.606, math.sin(a) * 0.606, 0.848, a + math.pi / 2)))
        items.append((FLAT, carve.put(hewn.panel(0.50, 0.135, lambda x, z: -hewn.ramp(0, 0.010, -hewn.foils((x + 0.25) % 0.125 - 0.0625, z - 0.0675, 0.054, 4, math.pi / 4)), 0.028, 0.012), math.cos(a) * 0.704, math.sin(a) * 0.704, 0.128, a + math.pi / 2)))
        items.append((FLAT, carve.put(carve.shaft(0.42, 0.035, 8, 9), math.cos(a + math.pi / 8) * 0.32, math.sin(a + math.pi / 8) * 0.32, 0.29)))
    group(items, (x, y, LOW), 0.2)
    trio(x + 0.02, y - 0.06, LOW + 0.955, 5, 0.20, 0.40, 1.2)
    for a in (3.6, 5.1, 0.4):
        trio(x + math.cos(a) * 0.80, y + math.sin(a) * 0.80, LOW + 0.13, 3, 0.11, 0.24, 0.8)
    S.lamps.append({'at': (x, y - 0.35, LOW + 1.95), 'radius': 300, 'color': [255, 167, 102], 'power': 0.95, 'flicker': 0.18})
    S.block(x, y, 0.98)


basin(*HEARTH)
sit(bench(1.9), -7.35, 5.75, 1.18, 0.78)
sit(bench(1.8), -3.35, 8.15, -0.62, 0.72)
sit(stool(1.0), -5.75, 8.75, 0.3, 0.0)
sit(stool(4.0), -4.55, 4.95, -0.2, 0.0)
# 무덤지기의 자리: 걸상과, 큰 홍예 안에 기대 둔 이름 없는 비석
x, y, _ = KEEPER(-0.35, -0.72, 0)
sit(stool(7.0), x, y, 2.75, 0.0)
loc, turn, out = bay(ARCHES['apse'][0])
o = worn(upright(wild.prism(gothic(0.50, 0.62, 0.26), -0.06, 0.06)), 0.035, 0.008, 3, 0.12, 900)
place('wild_slab_old', o, out(0.0, 0.44, 0.0), (-0.16, 0.0, turn))

# ── 서쪽 묘지 입구 ───────────────────────────────────────────────


def lantern(items, x, y, z, k=1.0):
    """벽에서 내민 까치발에 매단 쇠 등롱. (x, y, z) 는 유리의 한가운데다."""
    t = wild.Tubes()
    t.tube([(x, y + 0.34, z + 0.16), (x, y + 0.20, z + 0.40), (x, y + 0.04, z + 0.43), (x, y, z + 0.34)], [0.022, 0.020, 0.016, 0.010], 6)
    t.tube([(x, y + 0.34, z + 0.42), (x, y + 0.10, z + 0.44)], [0.014, 0.012], 6)
    r = 0.105 * k
    for q in range(6):
        a = math.tau * q / 6
        c, s = math.cos(a), math.sin(a)
        t.tube([(x + c * r * 0.72, y + s * r * 0.72, z - 0.13 * k), (x + c * r, y + s * r, z + 0.13 * k)], [0.009, 0.009], 5)
    items.append(('wild_iron', t.obj('bracket')))
    items.append(('wild_iron', carve.put(carve.turned([(0.0001, -0.22 * k), (0.025 * k, -0.19 * k), (0.03 * k, -0.16 * k), (0.088 * k, -0.145 * k), (0.088 * k, -0.120 * k), (0.02, -0.119 * k)], 6), x, y, z)))
    items.append(('wild_iron', carve.put(carve.turned([(0.02, 0.119 * k), (0.135 * k, 0.120 * k), (0.135 * k, 0.145 * k), (0.055 * k, 0.225 * k), (0.050 * k, 0.25 * k), (0.018 * k, 0.29 * k), (0.02 * k, 0.33 * k), (0.0001, 0.36 * k)], 6), x, y, z)))
    glass = carve.turned([(0.070 * k, -0.119 * k), (0.096 * k, 0.119 * k)], 6)
    glass.data.uv_layers.active.data.foreach_set('uv', np.tile(np.array([1.0, 0.0], dtype=np.float32), len(glass.data.loops)))
    items.append(('glow_lantern', carve.put(glass, x, y, z)))


def headstone(h, w=0.53, kind=0):
    """묘비. 0 뾰족 홍예, 1 둥근 머리, 2 십자가."""
    if kind == 2:
        items = [('wild_slab_old', worn(upright(wild.prism([(-0.08, 0), (0.08, 0), (0.07, h * 0.62), (0.26, h * 0.62), (0.26, h * 0.62 + 0.13), (0.07, h * 0.62 + 0.13), (0.06, h + 0.16), (-0.06, h + 0.16), (-0.07, h * 0.62 + 0.13), (-0.26, h * 0.62 + 0.13), (-0.26, h * 0.62), (-0.07, h * 0.62)], -0.07, 0.07)), 0.03, 0.006, 4, 0.10, 700))]
        z = h * 0.62 + 0.065               # 네 팔을 잇는 고리
        items.append(('wild_slab_old', carve.sweep(carve.circle(0, z, 0.150, 24), [(-0.020, 0.030), (-0.024, -0.030), (0, -0.046), (0.024, -0.030), (0.020, 0.030), (-0.020, 0.030)], caps=False)))
    else:
        skip(R, 9)
        if kind == 0:
            width, top_ = hewn.ogive(w, h, 0.30), h + 0.30
            field = lambda x, z: hewn.window(x, z, w * 0.72, h * 0.86, 0.26, 0.20, 0.018)
        else:
            top_ = h + w * 0.42
            width = lambda v: np.maximum(0.012, np.where(v * top_ < h, w / 2, w / 2 * np.sqrt(np.clip(1 - ((v * top_ - h) / (w * 0.42)) ** 2, 0, 1))))
            r = w * 0.27
            plate = lambda x, z: np.maximum(np.abs(x) - w * 0.33, np.abs(z - h * 0.47) - h * 0.24)
            field = lambda x, z: hewn.roundel(x, z - h * 0.98, r) - 0.6 * hewn.ramp(0, 0.014, -plate(x, z)) + 0.5 * hewn.bead(plate(x, z), 0.016)
        items = [('wild_slab_old', hewn.tablet(width, lambda t: np.full_like(t, top_), field, -0.10, 0.09, 0.018, 0.046, 0.020))]
    items.append(('wild_stone', cuboid(w + 0.14, 0.34, 0.16, 0.02, 2)))
    return items


def cemetery(x, y, turn):
    items = []
    portal(items, 1.56, 1.95, 1.36, 1.15, 0.36, stones=13)
    items += carve.gablet(R, 1.56 + 0.86, 1.95, 1.36 + 0.55, 1.95 + 1.36 + 1.06, k=1.9)
    gable(items, 1.56, 1.95, 1.36, 1.15, 1.95 + 0.5, 1.95 + 1.36 + 1.06, 0.78 + 0.55, 0.32)
    c, s = math.cos(turn), math.sin(turn)
    point = lambda u, v: (x + c * u - s * v, y + s * u + c * v)
    for side in (-1, 1):
        # 양쪽 철문이 묘지 안쪽으로 열려 있다. 중앙 통로는 비워 둔다.
        bar = wild.Tubes()
        edge = lambda t, z: (side * (0.78 - 0.24 * t), 0.12 + 0.70 * t, z)
        for k in range(8):
            t = k / 7
            h = 1.70 + 0.62 * t ** 1.5
            bar.tube([edge(t, z) for z in (0.04, h, h + 0.05, h + 0.09, h + 0.23)], [0.018, 0.018, 0.044, 0.050, 0.002], 6)
            if k < 7:                    # 아래쪽의 촘촘한 살
                bar.tube([edge(t + 0.5 / 7, z) for z in (0.20, 0.66, 0.70, 0.80)], [0.011, 0.011, 0.028, 0.002], 5)
        for z in (0.20, 0.50, 1.42):
            bar.tube([edge(0, z), edge(1, z)], [0.026, 0.026], 6)
        bar.tube([edge(t / 8, 1.70 + 0.62 * (t / 8) ** 1.5 - 0.05) for t in range(9)], [0.024] * 9, 6)
        for k in range(3):               # 소용돌이 장식
            t0 = (k + 0.5) / 3
            bar.tube([edge(t0 + 0.13 * (1 - q / 14) * math.cos(q * 0.75), 1.13 + 0.17 * (1 - q / 14) * math.sin(q * 0.75)) for q in range(13)], [0.011] * 13, 5)
        items.append(('wild_iron', bar.obj('gate')))
        # 문기둥 바깥 면을 막아 열린 철문 사이로 바닥 두 칸을 잇는다.
        S.block(*point(side * 1.14, 0), 0.34)
        lantern(items, side * 1.10, -0.52, 1.52, 1.35)
        lamp = (*point(side * 1.10, -0.52), LOW + 1.47)
        S.candles.append((*lamp[:2], lamp[2], 1.3))
        S.lamps.append({'at': lamp, 'radius': 150, 'color': [255, 171, 105], 'power': 0.80, 'flicker': 0.12})
    group(items, (x, y, LOW), turn)
    for k, (u, v, h, lean) in enumerate(((-1.31, 1.12, 0.77, -0.16), (1.36, 1.15, 0.95, 0.10), (-1.42, 2.08, 0.68, -0.08), (1.64, 2.24, 0.83, 0.16))):
        gx, gy = point(u, v)
        m = Matrix.LocRotScale(Vector((gx, gy, LOW - 0.08)), wild.Euler((0, lean, turn + lean), 'XYZ'), Vector((1, 1, 1)))
        for part, o in headstone(h, 0.53, (0, 1, 1, 0)[k]):
            o.matrix_world = m @ o.matrix_basis
            if u > 0:                    # 왼쪽 둘은 납골당 계단을 가려 세우지 않는다. 다른 돌의 자리가 밀리지 않게 짓기만 한다
                S.add(part, o)
        S.block(gx, gy, 0.28)


# 문 중앙이 지도 (19, 29.5)에 오도록 두 줄의 경계와 맞춘다.
CEMETERY = (-10.5 * math.sqrt(0.5), -1.5 * math.sqrt(0.5))
cemetery(*CEMETERY, math.pi / 4)


def graveyard():
    """계단 띠 바깥, 걸어 들어갈 수 없는 절벽 끝의 옛 묘지."""
    spots = []
    for d, out, h, kind in ((157, 1.2, 0.9, 0), (163, 2.6, 0.8, 1), (166, 0.9, 1.1, 2), (169.5, 3.6, 0.9, 0), (172, 1.7, 0.75, 1), (175, 4.3, 1.0, 2), (177.5, 2.9, 0.85, 0), (180, 1.1, 0.95, 1),
                            (183, 3.7, 0.8, 0), (186, 2.0, 1.05, 2), (188.5, 4.4, 0.8, 1), (191, 0.9, 0.8, 0), (193.5, 3.0, 0.95, 0), (197, 1.7, 0.7, 1), (200, 3.0, 0.9, 2), (204, 1.3, 0.8, 0)):
        a = math.radians(d)
        if rim(a) + out > brink(a) - 0.6:
            continue
        x, y = at(a, rim(a) + out)
        spots.append((x, y))
        turn = 0.55 + R.uniform(-0.30, 0.30)
        m = Matrix.LocRotScale(Vector((x, y, height(x, y) - 0.05)), wild.Euler((R.uniform(-0.10, 0.10), R.uniform(-0.16, 0.16), turn), 'XYZ'), Vector((1.12,) * 3))
        for part, o in headstone(h, R.uniform(0.50, 0.62), kind):
            o.matrix_world = m @ o.matrix_basis
            S.add(part, o)
    for k, (d, out, h, r) in enumerate(((153.5, 1.3, 5.2, 0.44), (157, 2.9, 6.6, 0.52), (161, 4.4, 5.6, 0.46), (165, 5.0, 7.0, 0.54), (169, 5.0, 4.6, 0.40), (174, 5.1, 6.0, 0.48))):
        a = math.radians(d)
        x, y = at(a, min(rim(a) + out, brink(a) - 0.5))
        z = height(x, y)
        t = wild.Tubes()
        t.tube([(x, y, z - 0.1), (x, y, z + h * 0.35), (x, y, z + h * 0.75)], [0.13, 0.09, 0.03], 8, rough=0.3, seed=k)
        S.add('wild_trunk', t.obj('trunk'))
        o = carve.sprigs(100 + k, h, r, int(1500 * h * r), 0.012)
        place('wild_cypress', o, (x, y, z + 0.12))
    return spots


GRAVES = graveyard()
x, y = at(math.radians(178), rim(math.radians(178)) + 2.0)
trio(x, y, height(x, y) + 0.02, 4, 0.16, 0.30)
S.lamps.append({'at': (x, y - 0.2, LOW + 0.9), 'radius': 190, 'color': [255, 170, 106], 'power': 0.55, 'flicker': 0.18})

# ── 넋의 빈자리 넷(동쪽) ──────────────────────────────────────────


def seat():
    """성가대석처럼 등판이 높은 돌 의자."""
    skip(R, 5)
    items = [('wild_stone', carve.put(hewn.block(0.86, 0.74, 0.46, r=0.022, cell=0.11, chips=4), 0, 0, -0.1)), ('wild_stone', carve.put(hewn.block(0.94, 0.80, 0.095, r=0.040, cell=0.09, chips=4), 0, -0.01, 0.355))]
    items.append((FLAT, carve.put(hewn.panel(0.78, 0.33, lambda x, z: hewn.roundel((x + 0.39) % 0.26 - 0.13, z - 0.17, 0.105), 0.040, 0.014), 0, -0.378, 0.02)))
    skip(R, 25)
    b = hewn.tablet(hewn.ogive(0.88, 1.08, 0.60), lambda t: np.full_like(t, 1.68), lambda x, z: hewn.window(x, z, 0.62, 1.02, 0.42, 0.52, 0.022), -0.12, 0.10, 0.018, 0.055, 0.024)
    items.append(('wild_stone', carve.put(b, 0, 0.34, 0)))
    items += [(FLAT, carve.put(o, 0, 0.34, 1.62)) for o in carve.finial(1.1, 2.0)]
    skip(R, 10)
    for side in (-1, 1):                # 팔걸이: 끝이 둥글게 말렸다
        items.append(('wild_stone', carve.put(hewn.block(0.13, 0.62, 0.22, r=0.024, cell=0.10, chips=2), side * 0.42, -0.02, 0.43)))
        items.append(('wild_stone', carve.put(hewn.block(0.17, 0.70, 0.075, r=0.034, cell=0.08, chips=2), side * 0.42, -0.03, 0.635)))
        roll = carve.turned([(0.052, 0), (0.070, 0.012), (0.074, 0.075), (0.074, 0.105), (0.070, 0.168), (0.052, 0.18)], 18)
        roll.data.transform(Matrix.Rotation(math.pi / 2, 4, 'Y'))
        items.append(('wild_stone', carve.put(roll, side * 0.42 - 0.09, -0.375, 0.655)))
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
    trio(x - 0.66, y - 0.30, LOW, 3, 0.12, 0.26, 0.9)

# ── 쓰러진 기둥의 쉼터(남동쪽) ────────────────────────────────────

REST = (6.1, -7.5)


def drum(length, r=0.42):
    """눕힌 기둥 토막."""
    t = wild.Tubes()
    n = 5
    t.tube([(-length / 2 - 0.02, 0, 0), (-length / 2, 0, 0)] + [(-length / 2 + length * i / n, 0, 0) for i in range(1, n + 1)], [0.01] + [r] * (n + 1), 88, ureps=2, vscale=0.5, lobes=lambda u, a, p: 0.93 + 0.07 * abs(math.sin(a * 6)) ** 0.5)
    return worn(t.obj('drum'), 0.042, 0.008, 3, 0.20, 2400)


for dx, dy, turn, length in ((-0.55, 0.55, 0.30, 1.55), (1.05, 0.98, 0.42, 1.15), (2.15, 1.75, 0.95, 0.8)):
    x, y = REST[0] + dx, REST[1] + dy
    place('wild_stone', drum(length), (x, y, LOW + 0.30), (R.uniform(0, 6), 0, turn))
    for t in np.arange(-length / 2 + 0.2, length / 2, 0.35):
        S.block(x + math.cos(turn) * float(t), y + math.sin(turn) * float(t), 0.42)
column(REST[0] - 2.0, REST[1] + 1.55, LOW - 0.02, 1.9, seed=9)
S.block(REST[0] - 2.0, REST[1] + 1.55, 0.48)
trio(REST[0] + 0.40, REST[1] + 0.98, LOW, 4, 0.16, 0.32)
trio(REST[0] - 1.42, REST[1] + 0.72, LOW, 4, 0.15, 0.28)
S.lamps.append({'at': (REST[0] + 0.45, REST[1] - 0.30, LOW + 0.85), 'radius': 190, 'color': [255, 170, 105], 'power': 0.75, 'flicker': 0.16})

# ── 다리 머리의 문기둥 ────────────────────────────────────────────

for side, tall in ((-1, 1.55), (1, 1.55)):
    z = LOW - 0.1
    while z < LOW + tall - 0.1:
        h = min(R.uniform(0.34, 0.46), LOW + tall - z)
        place(damp(side * 3, z, 0.15), cuboid(0.82, 0.82, h - 0.014, 0.014, 2), (side * 2.35 + R.uniform(-0.015, 0.015), -12.75 + R.uniform(-0.015, 0.015), z), (0, 0, R.uniform(-0.03, 0.03)))
        z += h
    lay(FLAT, 1.00, 1.00, 0.14, side * 2.35, -12.75, z, 0, 0.012, 2)
    lay(FLAT, 0.84, 0.84, 0.10, side * 2.35, -12.75, z + 0.13, 0, 0.012, 2)
    trio(side * 2.35, -12.75, z + 0.23, 5, 0.20, 0.38, 1.1)
    S.block(side * 2.35, -12.75, 0.58)

# ── 층참에 무너져 내린 회랑의 돌 ──────────────────────────────────

x, y = on(101.5, 14.45)
S.block(x, y, 0.62)
base_ = tread(101.5)
for k in range(15):
    a, r = R.uniform(0, math.tau), 0.62 * math.sqrt(R.random())
    w = R.uniform(0.24, 0.46)
    place(R.choice(('wild_stone', 'wild_mossy', 'wild_slab_old')), cuboid(w, w * R.uniform(0.6, 0.9), w * R.uniform(0.5, 0.8), seg=2), (x + math.cos(a) * r * 0.8, y + math.sin(a) * r * 0.8, base_ - 0.02 + 0.34 * (0.62 - r) * R.uniform(0.6, 1.6)), (R.uniform(-0.4, 0.4), R.uniform(-0.4, 0.4), R.uniform(0, 6)))
place('wild_stone', drum(0.62, 0.27), (x - 0.05, y - 0.16, base_ + 0.42), (0.4, 0.30, 0.7))

# ── 바위·뿌리·덩굴·풀 ─────────────────────────────────────────────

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
    if g < 0.75 and R.random() < 0.30:
        size = R.uniform(0.20, 0.50)
        rock(x, y, height(x, y) - size * 0.14, size)
    elif g > 0.75 and R.random() < 0.08:
        rock(x, y, height(x, y) - 0.02, R.uniform(0.07, 0.17))
# 옹벽에서 떨어진 돌
for s in (8, 34, 52, 112, 136, 156, 190):
    for _ in range(R.randint(3, 6)):
        x, y = on(s + R.uniform(-3, 3), R_IN - R.uniform(0.3, 0.8))
        w = R.uniform(0.18, 0.38)
        place(damp(x, y, 0.3), cuboid(w, w * R.uniform(0.6, 1), w * R.uniform(0.5, 0.8), seg=2), (x, y, LOW - 0.03), (R.uniform(-0.4, 0.4), R.uniform(-0.4, 0.4), R.uniform(0, 6)))

# 벽 밑과 포석 틈에 흩어진 잔돌. 배치에 쓰는 난수를 건드리지 않는다
grit = np.random.default_rng(66)
for _ in range(1700):
    if grit.random() < 0.55:
        x, y = on(float(grit.uniform(3, 200)), R_IN - 0.16 - abs(float(grit.normal(0, 0.24))))
    else:
        x, y = float(grit.uniform(-13, 14)), float(grit.uniform(-12, 12))
    if not bare_ground(x, y) or gap(x, y) < 0.25 or (abs(x) < 1.5 and y < 0) or math.hypot(x, y) < 6.7:
        continue
    # 벽 밑에는 굵은 조각도 쌓였다
    w = 0.028 + 0.10 * float(grit.random()) ** 2.2 + (0.16 * float(grit.random()) ** 3 if math.hypot(x, y) > R_IN - 0.42 else 0)
    place('wild_mossy' if grit.random() < 0.3 else 'wild_stone', hewn.block(w, w * float(grit.uniform(0.6, 1.0)), w * float(grit.uniform(0.45, 0.8)), r=w * 0.05, cell=1.0, rough=w * 0.05, chips=4, deep=w * 0.6),
          (x, y, height(x, y) + 0.030), tuple(float(v) for v in grit.uniform(-0.5, 0.5, 2)) + (float(grit.uniform(0, 6)),))

# 가장자리에서 늘어진 뿌리
t = wild.Tubes()
for k in range(56):
    a = math.radians(R.uniform(-205, 0))
    x, y = at(a, brink(a) - 0.05)
    length = R.uniform(0.9, 3.6)
    path = wild.wander(R, (x, y, LOW - 0.25), (math.cos(a) * 0.5, math.sin(a) * 0.5, -0.3), length, 9, 0.18, (0, 0, -4.5))
    r0 = R.uniform(0.014, 0.040)
    t.tube(path, [r0 * (1 - 0.88 * i / 9) + 0.003 for i in range(10)], 5, rough=0.35, seed=k)
S.add('wild_root', t.obj('hang'))

ivy = carve.Leaves(1227)


def inward(s):
    a = math.radians(FIRST - s)
    return np.array([-math.cos(a), -math.sin(a), 0.0])


def along(s):
    a = math.radians(FIRST - s)
    return np.array([math.sin(a), -math.cos(a), 0.0])


# 안쪽 난간을 넘어 옹벽으로 흘러내린 덩굴
for s, wide, count, length in ((20, 1.6, 7, 0.9), (37, 1.8, 8, 1.0), (52, 1.5, 7, 1.2), (61, 1.0, 7, 1.7), (69.5, 0.8, 5, 1.0), (87, 1.4, 9, 2.2), (101.5, 1.4, 10, 2.6), (112.5, 0.9, 6, 2.0), (133.5, 1.1, 9, 2.4), (145, 1.2, 9, 2.9), (157.5, 1.2, 10, 3.3), (168.4, 0.7, 5, 2.2), (190, 1.5, 12, 3.7), (200, 1.0, 8, 3.2)):
    x, y = on(s, R_IN - 0.16)
    z = stand(*on(s, 12.0))
    ivy.curtain((x, y, z + 0.62), inward(s), along(s), wide, count, length, reach=0.10)
    ivy.heap((*on(s, R_IN + 0.10), z + 0.66), (0.42, 0.30, 0.14), 150)
# 무너진 회랑
for i, u, count, length in ((0, 0.8, 5, 0.9), (1, 1.0, 7, 1.5), (2, -1.1, 9, 2.6), (2, 0.6, 4, 1.0), (3, -1.2, 7, 2.2), (4, 1.2, 8, 2.6), (5, -0.9, 7, 1.8), (6, 1.2, 9, 3.0), (6, -1.3, 7, 2.4), (7, -1.0, 9, 2.8), (8, 1.1, 6, 1.4), (9, 0.9, 8, 2.0), (10, -1.0, 9, 2.6), (10, 1.0, 6, 1.8), (11, -0.9, 7, 1.7)):
    s0, s1 = STUMPS[i][0], STUMPS[i + 1][0]
    s = (s0 + s1) / 2 + math.degrees(u / RUIN)
    z = max(tread(s0), tread(s1)) + max(0.6, CROWN[i](u))
    x, y = on(s, RUIN - 0.24)
    ivy.curtain((x, y, z - 0.02), inward(s), along(s), 1.0, count, length, size=0.115, reach=0.14)
    ivy.heap((*on(s, RUIN), z + 0.02), (0.50, 0.34, 0.20), 220, 0.115)
# 기둥을 감고 오르는 줄기
for s in (59.5, 83.5, 107.5, 143.5, 167.5, 191.5):
    x, y = on(s, RUIN - 0.38)
    for _ in range(3):
        ivy.strand(np.array([x, y, tread(s)]) + along(s) * ivy.rng.uniform(-0.3, 0.3), inward(s), ivy.rng.uniform(1.2, 2.6), down=(0, 0, 1), spread=0.09)
# 탑
for b, count, length in ((-2.75, 9, 3.6), (-2.25, 6, 2.0), (-1.55, 7, 2.8), (-1.05, 12, 4.6), (-0.72, 9, 3.4), (-0.25, 8, 3.0)):
    x, y = ring_at(b, TR + 0.30)
    out_ = np.array([math.cos(b), math.sin(b), 0.0])
    ivy.curtain((x, y, TOP + 0.10), out_, (-math.sin(b), math.cos(b), 0.0), 1.1, count, length, size=0.115, reach=0.10)
    ivy.heap((*ring_at(b, TR + 0.02), TOP + 0.36), (0.36, 0.36, 0.22), 200, 0.115)
# 신부의 문과 묘지 문
for (gx, gy), base_, turn, top_, half, side in ((DOOR, TOP, DOOR_TURN, 2.9, 1.30, 1), (CEMETERY, LOW, math.pi / 4, 3.35, 1.42, -1)):
    c, d = math.cos(turn), math.sin(turn)
    spot = lambda u, v, z: (gx + c * u - d * v, gy + d * u + c * v, base_ + z)
    front_, side_ = np.array([d, -c, 0.0]), np.array([c, d, 0.0])
    for k in range(9):
        t = k / 8
        u, z = side * half * math.sin(t * math.pi / 2), top_ - (top_ - 1.7) * t ** 1.8 + 0.10
        ivy.heap(spot(u, 0.12, z), (0.26, 0.28, 0.20), 130, 0.11)
        ivy.curtain(spot(u, -0.20, z), front_, side_, 0.45, 3, 0.6 + 1.1 * t, size=0.105, reach=0.10)
    ivy.curtain(spot(side * (half - 0.05), -0.24, 1.9), front_, side_, 0.5, 6, 1.8, size=0.105)
    ivy.heap(spot(-side * half * 0.75, 0.10, top_ - 0.75), (0.24, 0.24, 0.14), 90, 0.11)
    ivy.curtain(spot(-side * half * 0.8, -0.2, top_ - 0.85), front_, side_, 0.5, 4, 0.9, size=0.10)
# 절벽: 난간벽에서 바위로 쏟아진 덩굴
for d in np.arange(148.0, 363.0, 1.9):
    a = math.radians(float(d))
    x, y = at(a, brink(a))
    if y < 0 and abs(x) < 2.3:
        continue
    n = noise.noise(Vector((math.cos(a) * 7, math.sin(a) * 7, 21.0))) + 0.5 * noise.noise(Vector((math.cos(a) * 21, math.sin(a) * 21, 3.0)))
    if n < -0.10:
        continue
    out_ = np.array([math.cos(a), math.sin(a), 0.0])
    ivy.curtain((x + out_[0] * 0.18, y + out_[1] * 0.18, LOW + R.uniform(-0.15, 0.20)), out_, (-out_[1], out_[0], 0.0), 0.9, 3 + int(7 * max(0, n)), 1.2 + 5.0 * max(0.0, n), size=0.135, reach=0.55, dense=21)
    if n > 0.12:
        ivy.heap((x - out_[0] * 0.15, y - out_[1] * 0.15, LOW + 0.10), (0.42, 0.42, 0.20), 130, 0.125)
# 다리 난간과 문기둥
for side in (-1, 1):
    out_ = (side, 0.0, 0.0)
    for y, count, length in ((-13.3, 5, 1.6), (-14.5, 3, 1.1), (-15.7, 6, 2.2)):
        ivy.curtain((side * 1.98, y, LOW + 0.50), out_, (0.0, 1.0, 0.0), 1.0, count, length, reach=0.14)
    ivy.curtain((side * 2.35, -13.20, LOW + 1.45), (0.0, -1.0, 0.0), (1.0, 0.0, 0.0), 0.8, 6, 1.2, reach=0.08)
    ivy.curtain((side * 1.86, -21.95, LOW - 0.35), (0.0, -1.0, 0.0), (1.0, 0.0, 0.0), 0.9, 6, 2.2, reach=0.2)
    ivy.curtain((side * 2.10, -20.4, LOW + 0.10), out_, (0.0, 1.0, 0.0), 1.8, 9, 2.6, reach=0.2)
# 층참의 돌무더기와 쉼터
ivy.heap((*on(101.5, 14.5), tread(101.5) + 0.42), (0.50, 0.42, 0.26), 330, 0.115)
ivy.heap((REST[0] + 1.1, REST[1] + 1.1, LOW + 0.60), (0.52, 0.32, 0.16), 200, 0.11)
S.add('wild_ivy', ivy.mesh())
S.add('wild_root', ivy.stems.obj('stems'))


def cushion(x, y, z, r):
    """이끼 방석."""
    v, f, uv = [(x, y, z + r * R.uniform(0.30, 0.48))], [], [(x * 0.9, y * 0.9)]
    turn = R.uniform(0, 6)
    for ring_, (q, lift) in enumerate(((0.62, 0.24), (1.0, -0.05))):
        for k in range(9):
            a = turn + math.tau * k / 9
            w = r * q * (1 + 0.75 * noise.noise(Vector((math.cos(a) + x * 3, math.sin(a) + y * 3, 1))))
            v.append((x + math.cos(a) * w, y + math.sin(a) * w, z + lift * r))
            uv.append((v[-1][0] * 0.9, v[-1][1] * 0.9))
    for k in range(9):
        n = (k + 1) % 9
        f += [(0, 1 + k, 1 + n), (1 + k, 10 + k, 10 + n, 1 + n)]
    return v, f, [uv[c] for q in f for c in q]


def moss():
    v, f, uv = [], [], []

    def add(x, y, z, r):
        for k in range(R.randint(3, 6)):      # 크고 작은 방석이 다닥다닥 붙는다
            d = 0.0 if k == 0 else r * R.uniform(0.6, 1.3)
            a, b, c = cushion(x + math.cos(k * 2.4 + x * 9) * d, y + math.sin(k * 2.4 + x * 9) * d, z, r * (0.62 if k == 0 else R.uniform(0.20, 0.46)))
            f.extend(tuple(i + len(v) for i in q) for q in b)
            v.extend(a)
            uv.extend(c)

    for _ in range(520):                  # 본바닥의 돌 틈
        x, y = R.uniform(-14, 15), R.uniform(-13, 13)
        if bare_ground(x, y) and gap(x, y) > 0.2 and not (abs(x) < 1.3 and y < 0) and noise.noise(Vector((x * 0.42, y * 0.42, 11.0))) > -0.08:
            add(x, y, height(x, y) + 0.045, R.uniform(0.07, 0.24))
    for _ in range(420):                  # 옹벽 밑과 뜰 계단의 안쪽
        s = R.uniform(2, 200)
        if noise.noise(Vector((s * 0.13, 2.0, 5.0))) > -0.12:
            x, y = on(s, R_IN - 0.10 - abs(R.gauss(0, 0.16)))
            add(x, y, height(x, y) + 0.04, R.uniform(0.06, 0.20))
    for k, (r0, _, z) in enumerate(COURT_STEPS):
        below = COURT_STEPS[k - 1][2] if k else 0.0
        for _ in range(70):
            a = R.uniform(0, math.tau)
            if noise.noise(Vector((math.cos(a) * 2.2, math.sin(a) * 2.2, k * 3.0))) > 0.0:
                add(*at(a, r0 - R.uniform(0.0, 0.09)), below + 0.01, R.uniform(0.04, 0.12))
    for a, b, z in STEPS:                 # 단의 구석
        for r in (R_IN + 0.42, R_OUT - 0.50):
            if R.random() < 0.7:
                x, y = on(a + 0.15, r + R.uniform(-0.12, 0.12))
                add(x, y, z + 0.005, R.uniform(0.07, 0.16))
    for side in (-1, 1):
        for _ in range(34):
            add(side * (1.62 - abs(R.gauss(0, 0.14))), R.uniform(-15.8, -11.5), LOW + 0.01, R.uniform(0.06, 0.17))
    return wild.mesh_obj('moss', v, f, uv)


S.add('wild_moss', moss())


def blades(count):
    """돌 틈과 가장자리에 난 풀 포기. 색은 잎 그림에서 고른다."""
    v, f, uv = [], [], []
    n = 0
    while n < count:
        x, y = R.uniform(-21, 17), R.uniform(-14, 13)
        g = gap(x, y)
        west = yard(x, y) and brim(x, y) > 0.3
        if not west and (g < 0.10 or not bare_ground(x, y)):
            continue
        d = math.hypot(x, y)
        want = 0.10 + 0.70 * smooth(6.6, 8.5, d) * (0.45 + noise.noise(Vector((x * 0.8, y * 0.8, 5)))) + 0.35 * (1 - smooth(0.2, 1.0, g))
        if west:
            want = 0.75
        if abs(x) < 1.5 and y < 0:
            want *= 0.08
        if R.random() > want:
            continue
        z = height(x, y)
        tall = R.uniform(0.10, 0.24) * (0.6 + 0.6 * smooth(6.6, 10, d))
        tone = min(0.98, max(0.05, R.gauss(0.55, 0.18)))
        for _ in range(R.randint(7, 14)):
            a = R.uniform(0, math.tau)
            px, py = x + math.cos(a) * R.uniform(0, 0.09), y + math.sin(a) * R.uniform(0, 0.09)
            h = tall * R.uniform(0.6, 1.15)
            bx, by = math.cos(a) * h * R.uniform(0.2, 0.8), math.sin(a) * h * R.uniform(0.2, 0.8)
            w = R.uniform(0.007, 0.012)
            o = len(v)
            v += [(px - w, py, z - 0.01), (px + w, py, z - 0.01), (px + bx * 0.4 + w * 0.7, py + by * 0.4, z + h * 0.62), (px + bx * 0.4 - w * 0.7, py + by * 0.4, z + h * 0.62), (px + bx, py + by, z + h)]
            f += [(o, o + 1, o + 2, o + 3), (o + 3, o + 2, o + 4)]
            uv += [(tone, 0.08), (tone, 0.08), (tone, 0.5), (tone, 0.5), (tone, 0.5), (tone, 0.5), (tone, 0.85)]
        n += 1
    return wild.mesh_obj('blades', v, f, uv)


S.add('wild_fern', blades(2300))

# 흰 들꽃: 다리 양옆과 묘지, 가장자리
spots = []
for cx, cy, cz, r, n in [(side * 1.55, y, LOW + 0.02, 0.22, 16) for side in (-1, 1) for y in (-12.1, -13.6, -15.0)] + [(x + 0.4, y - 0.3, None, 0.5, 10) for x, y in GRAVES[::2]] + [(-7.6, -9.6, None, 0.7, 26), (7.9, -8.9, None, 0.6, 22), (3.6, -11.6, None, 0.5, 20), (-4.2, -11.2, None, 0.5, 18), (-9.2, 1.2, None, 0.4, 12), (9.8, 3.6, None, 0.4, 12)]:
    for _ in range(n):
        x, y = R.gauss(cx, r), R.gauss(cy, r)
        spots.append((x, y, (height(x, y) if cz is None else cz) + R.uniform(0.07, 0.20)))
spots = spots[::4]
S.add('wild_petal', carve.petals(R, spots))
t = wild.Tubes()
for x, y, z in spots:
    t.tube([(x + R.uniform(-0.03, 0.03), y, z - 0.20), (x, y, z)], [0.004, 0.003], 3, cap=False)
S.add('wild_fern', t.obj('stalks'))

# ── 납골당으로 내려가는 계단(묘지 철문 안) ─────────────────────────────

HEAD, RUN, RISER = 1.05, 0.29, 0.165       # 철문에서 첫 단까지, 한 단의 깊이와 높이
MOUTH, WELL = 2.95, 0.80                   # 지붕을 인 문의 자리, 계단의 반폭


def into(x, y):
    """묘지 철문에서 본 자리: (가로, 문 안쪽으로 들어간 거리)."""
    x, y = (x - CEMETERY[0]) * math.sqrt(0.5), (y - CEMETERY[1]) * math.sqrt(0.5)
    return x + y, y - x


def out_of(u, v):
    """into 를 거꾸로."""
    return CEMETERY[0] + (u - v) * math.sqrt(0.5), CEMETERY[1] + (u + v) * math.sqrt(0.5)


def foot_of(v):
    """그 자리의 단 윗면(본바닥에서)."""
    return -RISER * (int((v - HEAD) / RUN) + 1) if v > HEAD else 0.0


def dig():
    """계단이 들어갈 자리의 흙과 포석, 풀을 걷어 낸다."""
    well = lambda x, y, side=0.92, near=1.0: abs(into(x, y)[0]) < side and near < into(x, y)[1] < 3.62
    for part in ('wild_rock', 'wild_slab', 'wild_slab_old', 'wild_stone', 'wild_mossy'):
        def buried(o):
            box = [o.matrix_basis @ Vector(c) for c in o.bound_box]
            return any(well(p.x, p.y) for a in box for b in box for p in (a.lerp(b, 0.5), a)) and max(p.z for p in box) < LOW + 0.4
        S.parts[part] = [o for o in S.parts[part] if not buried(o)]
    for part, side in (('wild_ground', 0.92), ('wild_moss', 1.12), ('wild_fern', 1.12), ('wild_petal', 1.12)):
        for o in S.parts[part]:
            bm = bmesh.new()
            bm.from_mesh(o.data)
            gone = [f for f in bm.faces if well(*f.calc_center_median()[:2], side)]
            if gone:
                bmesh.ops.delete(bm, geom=gone, context='FACES')
                bm.to_mesh(o.data)
            bm.free()


def descent():
    """흙 밑으로 내려가는 돌계단과, 그 끝을 덮은 낮은 돌지붕의 뾰족한 문. 문 안에서 납골당의 호박빛이 샌다."""
    items = []
    turn = math.pi / 4
    wall = lambda u: math.sqrt(R_IN ** 2 - (u - 6.0) ** 2) - 4.5          # 나선 계단 옹벽까지의 거리
    v = HEAD
    while v < 3.6:                         # 단. 발이 닿는 가운데가 닳았다
        c = R.uniform(-0.30, 0.30)
        for x0, x1 in ((-WELL - 0.03, c - 0.006), (c + 0.006, WELL + 0.03)):
            pts = [(x0, v - 0.025), (x1, v - 0.025), (x1, v + RUN + 0.03), (x0, v + RUN + 0.03)]
            o = hewn.flag(pts, 0.30, r=0.019, step=0.085, wobble=0.008, bites=3, deep=0.036, wave=0.007, dip=lambda x, y: 0.034 * np.exp(-(x / 0.34) ** 2))
            items.append((R.choice(('wild_slab_old', 'wild_slab_old', 'wild_mossy')), carve.put(o, 0, 0, foot_of(v + 0.01) + R.uniform(-0.010, 0.006))))
        v += RUN
    for side in (-1, 1):                   # 양옆의 흙막이 돌
        z = -2.05
        while z < 0.28:
            for a, b in carve.split(R, HEAD - 0.05, 3.66, 0.40, 0.66):
                if z > -0.05 and a < MOUTH + 0.25 or z + 0.31 < foot_of(b) - 0.05:
                    continue
                h = min(0.31, -0.03 - z) if z < -0.05 and a < MOUTH + 0.25 else 0.31
                if h > 0.08:
                    part = 'wild_vault_dark' if a > MOUTH - 0.1 else R.choice((FLAT, 'wild_vault_old', 'wild_vault_dark'))
                    items.append((part, carve.put(cuboid(b - a - 0.012, 0.26, h - 0.010), side * (WELL + 0.13 + R.uniform(-0.012, 0.012)), (a + b) / 2, z, math.pi / 2)))
            z += 0.31
        tall = 0.07 if side < 0 else 0.34       # 왼쪽은 낮아야 계단이 보인다
        for a, b in carve.split(R, HEAD - 0.06, MOUTH - 0.10, 0.44, 0.74):
            items.append((R.choice(('wild_slab', 'wild_slab_old', 'wild_stone', 'wild_mossy')), carve.put(cuboid(b - a - 0.014, 0.33, tall + 0.14, seg=2), side * (WELL + 0.155), (a + b) / 2, -0.14, math.pi / 2)))
    for x0, x1 in ((-1.10, -0.16), (-0.15, 1.10)):
        items.append(('wild_slab', carve.put(hewn.flag([(x0, HEAD - 0.27), (x1, HEAD - 0.27), (x1, HEAD + 0.01), (x0, HEAD + 0.01)], 0.22, r=0.022, bites=4, deep=0.05, dip=lambda x, y: 0.022 * np.exp(-(x / 0.40) ** 2)), 0, 0, 0.030)))

    # 문: 철문과 같은 결의 작은 뾰족 홍예
    w, spring, rise, sill = 1.30, 1.05, 0.85, foot_of(MOUTH + 0.01)
    peak = spring + rise + 0.78
    arch = []
    portal(arch, w, spring, rise, 0.80, 0.30, stones=11)
    arch += carve.gablet(R, w + 0.62, spring, rise + 0.40, peak, k=1.4)
    gable(arch, w, spring, rise, 0.80, spring + 0.36, peak, w / 2 + 0.42, 0.30)
    items += [(part, carve.put(o, 0, MOUTH, sill)) for part, o in arch]
    # 돌지붕: 문에서 옹벽까지 덮는다
    reach, low, high = w / 2 + 0.46, sill + spring + 0.34, sill + peak - 0.20
    slope = math.atan2(high - low, reach)
    span = math.hypot(high - low, reach)
    for side in (-1, 1):
        for a, b in carve.split(R, MOUTH + 0.30, wall(side * 0.95) - 0.05, 0.40, 0.62):
            items.append((damp(*out_of(side, a), 0.2), carve.put(cuboid(b - a - 0.012, 0.32, low + 0.10, 0.02, 2), side * (reach - 0.17), (a + b) / 2, -0.10, math.pi / 2)))
        for k in range(4):
            t = (k + 0.5) / 4
            x, z = side * reach * (1 - t), low + (high - low) * t
            for a, b in carve.split(R, MOUTH + 0.24, wall(x) - 0.14, 0.34, 0.52):
                lift = R.uniform(-0.012, 0.012) + 0.012 * (k % 2)
                items.append((R.choice(('wild_slab_old', 'wild_slab', 'wild_mossy')), carve.put(cuboid(span / 4 + 0.05, b - a - 0.010, 0.085, 0.02, 2), x, (a + b) / 2, z + lift, 0, side * slope)))
    for a, b in carve.split(R, MOUTH + 0.26, wall(0) - 0.12, 0.34, 0.50):
        items.append(('wild_slab_old', carve.put(cuboid(0.20, b - a - 0.012, 0.15, 0.02, 2), 0, (a + b) / 2, high - 0.03)))
    # 문 안의 어둠
    v, f = [], []
    under_roof = lambda x: low + (high - low) * (1 - abs(x) / reach) - 0.08
    for face in ([(x, 3.62, z) for x, z in ((-0.84, -2.3), (0.84, -2.3), (0.84, under_roof(0.84)), (0, under_roof(0)), (-0.84, under_roof(0.84)))],
                 *([(x, y, z) for y, z in ((MOUTH + 0.28, 0.20), (3.62, 0.20), (3.62, under_roof(x)), (MOUTH + 0.28, under_roof(x)))] for x in (-0.84, 0.84))):
        n = len(face)
        f += [tuple(range(len(v), len(v) + n)), tuple(range(len(v) + n - 1, len(v) - 1, -1))]
        v += face
    items.append(('wild_void', wild.mesh_obj('dark', v, f, smooth=False)))
    z = -2.05                              # 계단이 꺾이는 자리의 안벽
    while z < under_roof(0):
        for x0, x1 in carve.split(R, -0.84, 0.84, 0.36, 0.60):
            if z + 0.24 < under_roof(max(abs(x0), abs(x1))):
                items.append((R.choice(('wild_vault_dark', 'wild_vault_dark', 'wild_vault_old')), carve.put(cuboid(x1 - x0 - 0.014, 0.20, 0.27), (x0 + x1) / 2, 3.67 + R.uniform(-0.014, 0.014), z)))
        z += 0.285
    group(items, (*CEMETERY, LOW), turn)

    for u, v, z, n, glow in ((-0.97, HEAD + 0.12, 0.07, 4, 0.5), (0.95, HEAD + 0.55, 0.34, 3, 0.4), (-0.56, MOUTH - 0.42, None, 3, 0.4), (0.50, MOUTH + 0.22, None, 4, 0.9)):
        trio(*out_of(u, v), LOW + (foot_of(v) if z is None else z), n, 0.12, 0.28, glow)
    S.lamps.append({'at': (*out_of(0.0, MOUTH + 0.16), LOW + sill + 0.62), 'radius': 210, 'color': [255, 146, 62], 'power': 2.0, 'flicker': 0.12})


dig()
descent()

# ── 거미줄 ───────────────────────────────────────────────────────

WEBS = []


def cobweb(out, hw, spring, rise, low, high, size):
    """홍예 안쪽 선에 거미줄의 윗실을 맨다. low, high 는 곧은 기둥 위로 올라간 왼쪽과 오른쪽 매듭의 높이. 실은 게임(OssuaryDetails.cs)이 엮는다."""
    r = (hw * hw + rise * rise) / (2 * hw)
    side = lambda z: math.sqrt(r * r - z * z) - r + hw
    WEBS.append({'a': out(-side(low), 0.0, spring + low), 'b': out(side(high), 0.0, spring + high), 'size': size})


def cobwebs():
    """옹벽의 큰 홍예 셋과 묘지 문, 바깥 회랑의 빈 칸 둘."""
    for key, low, high, size in (('west', 0.50, 0.72, 0.36), ('apse', 1.20, 1.62, 0.55), ('east', 0.86, 1.22, 0.60)):
        s, hw, spring, rise, _ = ARCHES[key]
        cobweb(bay(s)[2], hw, spring, rise, low, high, size)
    turn = math.radians(45)
    cobweb(lambda u, v, z: (CEMETERY[0] + math.cos(turn) * u - math.sin(turn) * v, CEMETERY[1] + math.sin(turn) * u + math.cos(turn) * v, LOW + z), 0.78, 1.95, 1.36, 0.70, 1.04, 0.36)
    for s in (89.5, 125.5):
        x, y = on(s, RUIN * math.cos(math.radians(6)) + 0.05)
        turn = math.radians(FIRST - s - 90)
        cobweb(lambda u, v, z: (x + math.cos(turn) * u - math.sin(turn) * v, y + math.sin(turn) * u + math.cos(turn) * v, tread(s) + z), OPEN[0] / 2, OPEN[1], OPEN[2], 0.72, 1.10, 0.90)


cobwebs()

# ── 쓰기 ─────────────────────────────────────────────────────────

g = S.game
moon = (g(*MOON[:2])[0] - S.c, g(*MOON[:2])[1] - S.c, MOON[2])
sky = {'moon': [round(v, 4) for v in moon], 'moon_color': [3.75, 4.05, 4.65], 'fill': [0.335, 0.385, 0.480], 'under': [0.53, 0.65, 0.90],
       'mask': f'own/r3d/{NAME}/moon.png', 'span': 23.5, 'air': 0, 'sink': 0.08, 'valley': f'own/r3d/{NAME}/moon_valley.png', 'top': 10.2, 'candle': 0.62, 'shafts': 0.6,
       'wet': 0.9, 'webs': [dict(w, a=[round(v, 3) for v in g(*w['a'])], b=[round(v, 3) for v in g(*w['b'])]) for w in WEBS]}
for part in S.parts.values():
    for o in part:
        bpy.context.scene.collection.objects.link(o)
S.trim = True


def grime(p, n, vi):
    """돌 하나하나의 색보다 넓게 번진 때. 여러 돌을 한 덩어리로 묶고 벽에는 빗물이 흘러내린 검은 자국을 남긴다."""
    broad = hewn.noise(p * 0.42 + 5) + 0.55 * hewn.noise(p * 1.15 - 9) + 0.30 * hewn.noise(p * 3.1 + 3)
    run = hewn.noise(p * (2.6, 2.6, 0.30) + 17) + 0.6 * hewn.noise(p * (6.5, 6.5, 0.55) - 4)
    wall = np.clip(1 - np.abs(n[:, 2]) * 1.8, 0, 1)
    return (1 - 0.30 * hewn.ramp(-0.05, 0.95, broad))[vi] * (1 - 0.36 * wall * hewn.ramp(0.0, 0.8, run)[vi])


S.grime = grime
obs = wild.export(S, OUT, sky, ao_samples=int(os.environ.get('AO', '48')))
wild.shadow_mask(S, obs, (), (), moon, os.path.join(OUT, 'moon.png'), 23.5, 32)
wild.write_walk(S, OUT, stand)
climb = [on(float(s), 12.55) for s in np.arange(-6.0, 204.0, 10.0)]
walk = [(-1.2, -3.4), (-6.6, -5.2), (-10.0, -8.1)] + climb + [(13.6, -0.55)]
seats = [('hearth_1', (-6.75, 5.95)), ('hearth_2', (-3.6, 7.6)), ('keeper', KEEPER(-0.35, -1.25, 0)[:2]), ('rest', (REST[0] - 0.4, REST[1] - 0.6))] + [(f'soul_{k + 1}', p) for k, p in enumerate(SOULS)]
anchors = [(f'walk_{k + 1}', p) for k, p in enumerate(walk)] + [('cemetery', CEMETERY), ('crypt', out_of(-1.0, 2.5)), ('crypt_to', out_of(1.0, 2.5))] + [('seat_' + k, p) for k, p in seats]
anchors += [('altar', (0.0, -2.6)), ('door', (14.4, -0.35)), ('bridge', (0.0, -13.6))] + [(f'stone_{k + 1}', (x + math.sin(t) * 1.0, y - math.cos(t) * 1.0)) for k, (x, y, t, z) in enumerate(STONES)]


def inside(x, y):
    return gap(x, y) > 0.55 or in_tower(x, y, -0.45) or (abs(x) < 1.55 and END + 0.5 < y < -10)


wild.write_map(S, NAME, '절벽 위 제사장(story.md 5절)', inside, START, 'north', anchors, f'own/r3d/{NAME}', stand)
