"""모형을 굽는다: blender -b -P bake.py -- <차림> <작업 폴더> <동작:장,…+동작:장-장> <방향,…> [--zoom 12] [--part k/n] [--grey]

칸마다 <작업>/<차림>/<동작><장>_<방향> 뒤에 붙는 세 파일을 쓴다.
_b.exr  회색 모형의 명암
_d.exr  자료 층: id(재질·부품·가장자리), flow(결), nor(법선), mul(얼룩), k0…(열쇠 장에서의 몸 자리)
.json   몸이 든 자리와 카메라. 마지막에 쓰므로 이것이 있으면 다 구운 칸이다
--grey 는 명암만 굽는다(자세 확인용). --part 는 일을 나눠 맡은 번호이고, 열쇠 장과 이미 칠한 칸은 건너뛴다.
"""
import glob
import json
import math
import os
import re
import sys
import time

import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import image
import keyframes
import outfits

A = sys.argv[sys.argv.index('--') + 1:]
option = lambda n, other: A[A.index(n) + 1] if n in A else other
OUTFIT, WORK, JOB, FACES = A[0], A[1], A[2], [int(x) for x in A[3].split(',')]
ZOOM, GREY_ONLY = int(option('--zoom', 12)), '--grey' in A
PITCH, YAW = math.radians(float(option('--pitch', 60))), math.radians(float(option('--yaw', 0)))
OUT = os.path.join(WORK, OUTFIT)
WIDE, HIGH = keyframes.CELL[0] * ZOOM, keyframes.CELL[1] * ZOOM
WAITING = 200                           # 칠하는 쪽이 밀리면 이만큼만 쌓고 기다린다(칸마다 수십 MB)
image.background()


# ---------- 장면
bpy.ops.wm.read_factory_settings(use_empty=True)
S = bpy.context.scene
S.render.engine = 'CYCLES'
S.render.resolution_x, S.render.resolution_y = WIDE, HIGH
S.render.film_transparent = True
S.view_settings.view_transform = 'Raw'
S.render.threads_mode, S.render.threads = 'FIXED', 4
S.render.use_persistent_data = True
S.render.use_border = S.render.use_crop_to_border = True
pref = bpy.context.preferences.addons['cycles'].preferences
for kind in ('OPTIX', 'CUDA'):
    try:
        pref.compute_device_type = kind
        pref.get_devices()
        break
    except TypeError:
        continue
for d in pref.devices:
    d.use = d.type != 'CPU'
S.cycles.device = 'GPU'
S.cycles.use_adaptive_sampling = False
S.cycles.denoiser = 'OPTIX'
S.cycles.max_bounces, S.cycles.diffuse_bounces, S.cycles.transparent_max_bounces = 3, 1, 12
S.cycles.seed = 7

# 카메라와 빛을 한 축에 달고 돌린다. 몸은 그대로 있다
rig_ = bpy.data.objects.new('rig', None)
S.collection.objects.link(rig_)
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
S.collection.objects.link(cam)
S.camera = cam
cam.parent = rig_
cam.data.type = 'ORTHO'
cam.data.ortho_scale = max(keyframes.CELL)
cam.data.clip_end = 4000
cam.rotation_euler = (PITCH, 0, 0)
up = Vector((0, math.cos(PITCH), math.sin(PITCH)))
cam.location = Vector((0, -1500 * math.sin(PITCH), 1500 * math.cos(PITCH))) + (keyframes.FOOT - keyframes.CELL[1] / 2) * up


def sun(toward, power, angle):
    o = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN'))
    o.data.energy, o.data.angle = power, math.radians(angle)
    o.rotation_euler = Vector(toward).to_track_quat('Z', 'Y').to_euler()
    S.collection.objects.link(o)
    o.parent = rig_


sun((-0.60, -0.62, 1.10), 3.4, 7)
sun((0.95, 0.75, 0.65), 1.6, 8)
sun((-0.9, 0.9, 0.4), 0.6, 20)
S.world = bpy.data.worlds.new('world')
S.world.use_nodes = True
sky = S.world.node_tree.nodes['Background']
sky.inputs[0].default_value = (1, 1, 1, 1)


# ---------- 재질
def blank(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    t = m.node_tree
    t.nodes.clear()
    return m, t.nodes, t.links


def attribute(N, name):
    a = N.new('ShaderNodeAttribute')
    a.attribute_name = name
    return a


def noise(N, L, scale, detail=3):
    n = N.new('ShaderNodeTexNoise')
    n.inputs['Scale'].default_value = scale
    n.inputs['Detail'].default_value = detail
    L.new(attribute(N, 'uvw').outputs['Vector'], n.inputs['Vector'])
    return n


def cutout(N, L, shader):
    """해진 자리를 뚫는다. → (가장자리까지의 거리, 뚫렸으면 1)"""
    n = noise(N, L, 1.9)
    n.inputs['Roughness'].default_value = 0.7
    fray = N.new('ShaderNodeMath')
    fray.operation = 'MULTIPLY_ADD'
    fray.inputs[1].default_value, fray.inputs[2].default_value = 1.5, -0.75
    L.new(n.outputs[0], fray.inputs[0])
    edge = N.new('ShaderNodeMath')
    L.new(attribute(N, 'edge').outputs['Fac'], edge.inputs[0])
    L.new(fray.outputs[0], edge.inputs[1])
    cut = N.new('ShaderNodeMath')
    cut.operation = 'LESS_THAN'
    cut.inputs[1].default_value = 0
    L.new(edge.outputs[0], cut.inputs[0])
    mix = N.new('ShaderNodeMixShader')
    L.new(cut.outputs[0], mix.inputs[0])
    L.new(shader, mix.inputs[1])
    L.new(N.new('ShaderNodeBsdfTransparent').outputs[0], mix.inputs[2])
    L.new(mix.outputs[0], N.new('ShaderNodeOutputMaterial').inputs[0])
    return edge.outputs[0], cut.outputs[0]


def grey(name, rough, shine, bumpy, scale):
    m, N, L = blank('grey ' + name)
    b = N.new('ShaderNodeBsdfPrincipled')
    b.inputs['Base Color'].default_value = (0.45, 0.45, 0.45, 1)
    b.inputs['Roughness'].default_value = rough
    b.inputs['Specular IOR Level'].default_value = shine
    bump = N.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = bumpy
    bump.inputs['Distance'].default_value = 0.5
    L.new(noise(N, L, scale).outputs[0], bump.inputs['Height'])
    L.new(bump.outputs[0], b.inputs['Normal'])
    cutout(N, L, b.outputs[0])
    return m


def data():
    """자료 층을 한 번에 내는 재질. 뚫린 자리는 0을 더해 뒤의 값이 남는다."""
    m, N, L = blank('data')
    edge, cut = cutout(N, L, N.new('ShaderNodeEmission').outputs[0])
    solid = N.new('ShaderNodeMath')
    solid.operation = 'SUBTRACT'
    solid.inputs[0].default_value = 1
    L.new(cut, solid.inputs[1])

    def layer(name, src):
        q = N.new('ShaderNodeVectorMath')
        q.operation = 'SCALE'
        L.new(src, q.inputs[0])
        L.new(solid.outputs[0], q.inputs['Scale'])
        o = N.new('ShaderNodeOutputAOV')
        o.aov_name = name
        L.new(q.outputs[0], o.inputs[0])

    def to_camera(src, space):
        v = N.new('ShaderNodeVectorTransform')
        v.vector_type = 'VECTOR'
        v.convert_from, v.convert_to = space, 'CAMERA'
        L.new(src, v.inputs[0])
        return v.outputs[0]
    s = N.new('ShaderNodeSeparateXYZ')
    L.new(attribute(N, 'ident').outputs['Vector'], s.inputs[0])
    c = N.new('ShaderNodeCombineXYZ')
    L.new(s.outputs[0], c.inputs[0])
    L.new(s.outputs[1], c.inputs[1])
    L.new(edge, c.inputs[2])
    layer('id', c.outputs[0])
    layer('flow', to_camera(attribute(N, 'flow').outputs['Vector'], 'OBJECT'))
    layer('nor', to_camera(N.new('ShaderNodeNewGeometry').outputs['Normal'], 'WORLD'))
    layer('mul', attribute(N, 'mul').outputs['Vector'])
    for i in range(keyframes.MOST):
        layer(f'k{i}', attribute(N, f'k{i}').outputs['Vector'])
    return m


cloth = grey('cloth', 0.95, 0.1, 0.55, 0.9)
skin = grey('skin', 0.5, 0.45, 0.4, 1.1)
MATERIAL = dict(rag=cloth, linen=cloth, band=cloth, wood=cloth, rope=cloth, hair=cloth, dark=cloth, flame=cloth, glass=cloth, skin=skin, wax=skin, metal=skin, bronze=skin,
                flesh=grey('flesh', 0.28, 0.8, 0.5, 1.3), boil=grey('boil', 0.25, 0.9, 0.5, 1.3))
light = S.view_layers[0]
facts = S.view_layers.new('data')
facts.material_override = data()
for n in ['id', 'flow', 'nor', 'mul'] + [f'k{i}' for i in range(keyframes.MOST)]:
    a = facts.aovs.add()
    a.name, a.type = n, 'COLOR'


# ---------- 몸
def whole(name):
    """먹선을 긋지 않을 한 덩어리의 이름. 손과 손가락, 촉수와 갈라진 끝은 하나로 본다."""
    m = re.match(r'(hTop|hL|hR|b\d)', name)
    if m:
        return m.group(1)
    if name.startswith(('palm', 'finger')):
        return 'staffhand'
    return 'tent' if name.startswith('tf') else name


GROUPS, NUMBER = {}, {}                 # 재질 → 부품들, 덩어리 → 번호
for p in outfits.build(OUTFIT):
    p.idx = NUMBER.setdefault(whole(p.name), len(NUMBER) + 1)
    GROUPS.setdefault(p.cls, []).append(p)


def shape(ctx, flow=True):
    """→ {재질: (점, 점마다의 결)}"""
    out = {}
    for cls, parts in GROUPS.items():
        P = [np.asarray(p.place(ctx), np.float64) for p in parts]
        grain = []
        for p, x in zip(parts, P) if flow else ():
            f = p.faces
            d = (x[f[:, 3]] - x[f[:, 0]]) + (x[f[:, 2]] - x[f[:, 1]])
            a = np.stack([np.bincount(f.ravel(), np.repeat(d[:, j], 4), len(x)) for j in range(3)], 1)
            grain.append(a / (np.linalg.norm(a, axis=1, keepdims=True) + 1e-9))
        out[cls] = np.concatenate(P), np.concatenate(grain) if flow else None
    return out


def put(me, name, a, kind='FLOAT_VECTOR', field='vector'):
    x = me.attributes.get(name) or me.attributes.new(name, kind, 'POINT')
    x.data.foreach_set(field, np.asarray(a, np.float32).ravel())


def stains(p):
    """점 색에서 바탕색을 뺀 얼룩만 남긴다."""
    l = p.col / np.median(p.col @ np.array([0.3, 0.59, 0.11]))
    return np.clip(l / np.median(l, 0), 0, 2) * 0.5


def mesh(cls, parts, P):
    ends = np.cumsum([0] + [len(p.col) for p in parts])
    F = np.concatenate([p.faces + o for p, o in zip(parts, ends)])
    me = bpy.data.meshes.new(cls)
    me.vertices.add(ends[-1])
    me.loops.add(F.size)
    me.polygons.add(len(F))
    me.loops.foreach_set('vertex_index', F.ravel())
    me.polygons.foreach_set('loop_start', np.arange(0, F.size, 4, dtype=np.int32))
    me.polygons.foreach_set('use_smooth', np.ones(len(F), bool))
    me.vertices.foreach_set('co', P.astype(np.float32).ravel())
    put(me, 'uvw', np.concatenate([p.uvw for p in parts]))
    put(me, 'edge', np.concatenate([p.edge for p in parts]), 'FLOAT', 'value')
    put(me, 'mul', np.concatenate([stains(p) for p in parts]))
    put(me, 'ident', np.concatenate([np.tile([image.CLASS[p.cls], p.idx, 0], (len(p.col), 1)) for p in parts]))
    put(me, 'flow', np.zeros((ends[-1], 3)))
    for i in range(keyframes.MOST):
        put(me, f'k{i}', np.zeros((ends[-1], 3)))
    me.materials.append(MATERIAL[cls])
    me.update(calc_edges=True)
    S.collection.objects.link(bpy.data.objects.new(cls, me))
    return me


def turn(d):
    return math.radians(180 + 45 * d) + YAW


def view(d):
    """몸 자리 → 화면 픽셀(가로, 세로, 깊이): P @ R + t"""
    lens = np.array(cam.rotation_euler.to_matrix())
    flip = np.diag([ZOOM, -ZOOM, -1.0])
    R = np.array(Matrix.Rotation(turn(d), 3, 'Z')) @ lens @ flip
    return R, -(np.array(cam.location) @ lens) @ flip + np.array([WIDE / 2, HIGH / 2, 0])


def jobs(text):
    out = []
    for part in text.split('+'):
        name, spans = part.split(':')
        for s in spans.split(','):
            a, _, b = s.partition('-')
            out += [(name, f) for f in range(int(a), int(b or a) + 1)]
    return out


# ---------- 굽기
def render(path, data_):
    """명암 또는 자료 층 하나를 굽는다. 쓰는 도중의 파일을 칠하는 쪽이 읽지 않게 다 쓴 뒤 이름을 바꾼다."""
    sky.inputs[1].default_value = 0 if data_ else 0.55
    S.cycles.samples = 1 if data_ else 32
    S.cycles.use_denoising = not data_
    S.cycles.filter_width = 0.01 if data_ else 1.0
    light.use, facts.use = not data_, data_
    I = S.render.image_settings
    I.media_type = 'MULTI_LAYER_IMAGE' if data_ else 'IMAGE'
    I.file_format = 'OPEN_EXR_MULTILAYER' if data_ else 'OPEN_EXR'
    I.color_mode = 'RGBA'
    I.color_depth = '32' if data_ else '16'
    I.exr_codec = 'ZIPS' if data_ else 'NONE'
    S.render.filepath = path + '.tmp.exr'
    bpy.ops.render.render(write_still=True)
    os.replace(path + '.tmp.exr', path)


def frame_box(q, margin=10, grid=24):
    """몸이 든 자리(위, 아래, 왼쪽, 오른쪽)를 격자에 맞춰."""
    lo, hi = q.min(0), q.max(0)
    x0, y0 = (max(0, int(v) - margin) // grid * grid for v in lo[:2])
    x1, y1 = (min(m, -(-(int(v) + margin) // grid) * grid) for v, m in zip(hi[:2], (WIDE, HIGH)))
    return y0, y1, x0, x1


os.makedirs(OUT, exist_ok=True)
frames = jobs(JOB)
FULL = '--part' not in A
if not FULL:
    k, n = map(int, option('--part', '').split('/'))
    frames = [f for f in frames if f not in keyframes.KEYS][k::n]
    left = lambda name, f: [d for d in FACES if not os.path.exists(f'{OUT}/s/{name}{f:02d}_{d}.json')]
    frames = [f for f in frames if left(*f)]
    if not frames:
        sys.exit()
context = lambda f: keyframes.context(WORK, OUTFIT, *f)
first = shape(context(frames[0]))
meshes = {cls: mesh(cls, parts, first[cls][0]) for cls, parts in GROUPS.items()}
key_shapes = [] if GREY_ONLY else [shape(context(f), False) for f in keyframes.KEYS]
views = {d: view(d) for d in FACES}
last = None
for name, f in frames:
    while len(glob.glob(OUT + '/*_d.exr')) > WAITING:
        time.sleep(0.4)
    start = time.time()
    now = shape(context((name, f)))
    use = [] if GREY_ONLY else keyframes.USE[name]
    for cls, me in meshes.items():
        P, flow = now[cls]
        me.vertices.foreach_set('co', P.astype(np.float32).ravel())
        put(me, 'flow', flow)
        if use and use != last:
            for i, k in enumerate(use):
                put(me, f'k{i}', key_shapes[k][cls][0])
        me.update()
    last = use
    points = np.concatenate([P for P, _ in now.values()])
    for d in FACES if FULL else left(name, f):
        rig_.rotation_euler = (0, 0, turn(d))
        R, t = views[d]
        y0, y1, x0, x1 = box = frame_box(points @ R + t)
        S.render.border_min_x, S.render.border_max_x = (x0 + 0.01) / WIDE, (x1 + 0.01) / WIDE
        S.render.border_min_y, S.render.border_max_y = (HIGH - y1 + 0.01) / HIGH, (HIGH - y0 + 0.01) / HIGH
        path = f'{OUT}/{name}{f:02d}_{d}'
        render(path + '_b.exr', False)
        if not GREY_ONLY:
            render(path + '_d.exr', True)
        with open(path + '.tmp', 'w') as o:
            json.dump(dict(box=box, R=R.tolist(), t=t.tolist(), keys=use), o)
        os.replace(path + '.tmp', path + '.json')
    print(name, f, f'{time.time() - start:.1f}s', flush=True)
