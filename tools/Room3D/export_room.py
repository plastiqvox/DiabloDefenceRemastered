# 실시간 3D 배경 방 짓기(2026-11-22 시험판 → 2026-11-23 성당 방 전부): 실제 크기 방을 규칙 배치로 짓고(고딕 대성당 — CC0 질감), 게임 방 메시(room.r3d)로 내보낸다.
# 배치 = 게임 맵 데이터(Data/maps/<id>.json 의 layout.place) + 막힌 칸(그 맵 그림 폴더 arena.json 의 cells). 원작 그림은 쓰지 않는다.
# 실행: blender -b -P export_room.py -- <arena.json> <map.json> <질감 폴더> <출력 폴더> [--mirror]
#   질감 폴더 = <이름>/diff.jpg·nor.jpg(Poly Haven CC0 — README). 출력 = <출력 폴더>/room.r3d(질감 경로는 자원 뿌리 기준 r3d/tex/<이름>/…).
import bpy, bmesh, json, math, os, random, re, sys
import numpy as np
from mathutils import Euler, Vector
from mathutils.noise import noise
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index('--') + 1:]
SRC, MAPJ, TEX, OUT = (os.path.abspath(a) for a in argv[:4])
MIRROR = '--mirror' in argv[4:]   # 거울판(<art>@m): arena.json 은 이미 거울판 것, 배치만 뒤집는다
SAMPLES = 8
os.makedirs(os.path.join(OUT, '_col'), exist_ok=True)

arena = json.load(open(SRC, encoding='utf-8'))
mtxt = re.sub(r'//[^\n]*', '', open(MAPJ, encoding='utf-8').read())
mdef = json.loads(mtxt)['maps'][0]
W, HB = arena['box']; N = W // 64; H = HB - 32 * N; COL_H = H + 32
blocked = {(c[0], c[1]) for c in arena['cells'] if c[2] == 0}
K = 64 / math.sqrt(2)
rnd = random.Random(1234)

def cell_center(tx, ty): return (32 * N + 32 * (tx - ty), H + 16 * (tx + ty) + 16)
def ledge(tx, ty): return tx >= N - 2 or ty >= N - 2

# ── 장면 ──
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = SAMPLES; sc.cycles.use_denoising = True
sc.render.film_transparent = True
sc.render.resolution_x, sc.render.resolution_y = W, HB; sc.render.resolution_percentage = 100
sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_mode = 'RGBA'
sc.view_settings.view_transform = 'Standard'; sc.render.use_persistent_data = True
world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
world.node_tree.nodes['Background'].inputs[0].default_value = (0.72, 0.71, 0.7, 1)   # 고른 하늘빛만 — 방향 빛은 게임 법선 빛이(2026-11-22)

# ── 재질(CC0 질감) ──
def img(path, nc=False):
    # 게임에 배포되는 질감 폴더에는 Blender 미리보기용 AO와 거칠기가 없다.
    name = os.path.basename(path)
    if name in ('ao.jpg', 'rough.jpg') and not os.path.isfile(path):
        i = bpy.data.images.new(name, 1, 1)
        i.generated_color = (1,1,1,1) if name == 'ao.jpg' else (.8,.8,.8,1)
    else:
        i = bpy.data.images.load(path)
    if nc: i.colorspace_settings.name = 'Non-Color'
    return i

def weather(n, l, color_out, color_in, wall):
    """낡음(2026-11-22 사용자 "너무 깔끔해 새 건물 느낌"): 큰 얼룩 + 아래쪽 때 띠·이끼(벽) / 금·벽 밑 먼지(바닥) — 색에 곱한다."""
    geo = n.new('ShaderNodeNewGeometry'); sep = n.new('ShaderNodeSeparateXYZ'); l.new(geo.outputs['Position'], sep.inputs['Vector'])
    blot = n.new('ShaderNodeTexNoise'); blot.inputs['Scale'].default_value = 0.55 if wall else 0.35; blot.inputs['Detail'].default_value = 6; blot.inputs['Roughness'].default_value = 0.65
    l.new(geo.outputs['Position'], blot.inputs['Vector'])
    br = n.new('ShaderNodeValToRGB'); br.color_ramp.elements[0].position = 0.35; br.color_ramp.elements[0].color = (0.45, 0.43, 0.4, 1)
    br.color_ramp.elements[1].position = 0.68; br.color_ramp.elements[1].color = (1, 1, 1, 1); l.new(blot.outputs['Fac'], br.inputs['Fac'])
    acc = n.new('ShaderNodeMix'); acc.data_type = 'RGBA'; acc.blend_type = 'MULTIPLY'; acc.inputs['Factor'].default_value = 1
    l.new(color_out, acc.inputs['A']); l.new(br.outputs['Color'], acc.inputs['B']); out = acc.outputs['Result']
    if wall:
        mr = n.new('ShaderNodeMapRange'); mr.inputs['From Min'].default_value = 0.0; mr.inputs['From Max'].default_value = 0.95
        mr.inputs['To Min'].default_value = 0.42; mr.inputs['To Max'].default_value = 1.0; l.new(sep.outputs['Z'], mr.inputs['Value'])
        cv = n.new('ShaderNodeCombineColor')
        for ch in ('Red', 'Green', 'Blue'): l.new(mr.outputs['Result'], cv.inputs[ch])
        g2 = n.new('ShaderNodeMix'); g2.data_type = 'RGBA'; g2.blend_type = 'MULTIPLY'; g2.inputs['Factor'].default_value = 1
        l.new(out, g2.inputs['A']); l.new(cv.outputs['Color'], g2.inputs['B']); out = g2.outputs['Result']
        moss_n = n.new('ShaderNodeTexNoise'); moss_n.inputs['Scale'].default_value = 1.6; moss_n.inputs['Detail'].default_value = 8; l.new(geo.outputs['Position'], moss_n.inputs['Vector'])
        low = n.new('ShaderNodeMapRange'); low.inputs['From Min'].default_value = 0.0; low.inputs['From Max'].default_value = 0.7
        low.inputs['To Min'].default_value = 1.0; low.inputs['To Max'].default_value = 0.0; l.new(sep.outputs['Z'], low.inputs['Value'])
        mm = n.new('ShaderNodeMath'); mm.operation = 'MULTIPLY'; l.new(moss_n.outputs['Fac'], mm.inputs[0]); l.new(low.outputs['Result'], mm.inputs[1])
        mramp = n.new('ShaderNodeValToRGB'); mramp.color_ramp.elements[0].position = 0.44; mramp.color_ramp.elements[1].position = 0.52; l.new(mm.outputs['Value'], mramp.inputs['Fac'])
        mix = n.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.inputs['B'].default_value = (0.07, 0.075, 0.05, 1)
        l.new(mramp.outputs['Color'], mix.inputs['Factor']); l.new(out, mix.inputs['A']); out = mix.outputs['Result']
        # 세로 물때: 위아래로 길게 늘인 잡음 → 어두운 줄
        mpst = n.new('ShaderNodeMapping'); mpst.inputs['Scale'].default_value = (2.2, 2.2, 0.3); l.new(geo.outputs['Position'], mpst.inputs['Vector'])
        st = n.new('ShaderNodeTexNoise'); st.inputs['Scale'].default_value = 1.0; st.inputs['Detail'].default_value = 3; l.new(mpst.outputs['Vector'], st.inputs['Vector'])
        str_ = n.new('ShaderNodeValToRGB'); str_.color_ramp.elements[0].position = 0.5; str_.color_ramp.elements[0].color = (1, 1, 1, 1)
        str_.color_ramp.elements[1].position = 0.8; str_.color_ramp.elements[1].color = (0.82, 0.8, 0.77, 1); l.new(st.outputs['Fac'], str_.inputs['Fac'])
        g4 = n.new('ShaderNodeMix'); g4.data_type = 'RGBA'; g4.blend_type = 'MULTIPLY'; g4.inputs['Factor'].default_value = 1
        l.new(out, g4.inputs['A']); l.new(str_.outputs['Color'], g4.inputs['B']); out = g4.outputs['Result']
        # 돌마다 색: 큰 보로노이 칸 색 → 0.75..1.1
        vc = n.new('ShaderNodeTexVoronoi'); vc.inputs['Scale'].default_value = 2.2; l.new(geo.outputs['Position'], vc.inputs['Vector'])
        vcs = n.new('ShaderNodeSeparateColor'); l.new(vc.outputs['Color'], vcs.inputs['Color'])
        vcr = n.new('ShaderNodeMapRange'); vcr.inputs['To Min'].default_value = 0.75; vcr.inputs['To Max'].default_value = 1.1; l.new(vcs.outputs['Red'], vcr.inputs['Value'])
        vcc = n.new('ShaderNodeCombineColor')
        for ch in ('Red', 'Green', 'Blue'): l.new(vcr.outputs['Result'], vcc.inputs[ch])
        g5 = n.new('ShaderNodeMix'); g5.data_type = 'RGBA'; g5.blend_type = 'MULTIPLY'; g5.inputs['Factor'].default_value = 1
        l.new(out, g5.inputs['A']); l.new(vcc.outputs['Color'], g5.inputs['B']); out = g5.outputs['Result']
        # 모서리 마모: 볼록(Pointiness 큼) 밝게·오목 어둡게
        pr = n.new('ShaderNodeMapRange'); pr.inputs['From Min'].default_value = 0.45; pr.inputs['From Max'].default_value = 0.58
        pr.inputs['To Min'].default_value = 0.82; pr.inputs['To Max'].default_value = 1.18; l.new(geo.outputs['Pointiness'], pr.inputs['Value'])
        pc = n.new('ShaderNodeCombineColor')
        for ch in ('Red', 'Green', 'Blue'): l.new(pr.outputs['Result'], pc.inputs[ch])
        g6 = n.new('ShaderNodeMix'); g6.data_type = 'RGBA'; g6.blend_type = 'MULTIPLY'; g6.inputs['Factor'].default_value = 1
        l.new(out, g6.inputs['A']); l.new(pc.outputs['Color'], g6.inputs['B']); out = g6.outputs['Result']
    else:
        vor = n.new('ShaderNodeTexVoronoi'); vor.feature = 'DISTANCE_TO_EDGE'; vor.inputs['Scale'].default_value = 0.45; l.new(geo.outputs['Position'], vor.inputs['Vector'])
        cr = n.new('ShaderNodeValToRGB'); cr.color_ramp.elements[0].position = 0.0; cr.color_ramp.elements[0].color = (0.25, 0.24, 0.23, 1)
        cr.color_ramp.elements[1].position = 0.018; l.new(vor.outputs['Distance'], cr.inputs['Fac'])
        cm = n.new('ShaderNodeTexNoise'); cm.inputs['Scale'].default_value = 0.8; l.new(geo.outputs['Position'], cm.inputs['Vector'])
        cmr = n.new('ShaderNodeValToRGB'); cmr.color_ramp.elements[0].position = 0.5; cmr.color_ramp.elements[1].position = 0.56; l.new(cm.outputs['Fac'], cmr.inputs['Fac'])
        cmix = n.new('ShaderNodeMix'); cmix.data_type = 'RGBA'; l.new(cmr.outputs['Color'], cmix.inputs['Factor']); cmix.inputs['A'].default_value = (1, 1, 1, 1)
        l.new(cr.outputs['Color'], cmix.inputs['B'])
        g3 = n.new('ShaderNodeMix'); g3.data_type = 'RGBA'; g3.blend_type = 'MULTIPLY'; g3.inputs['Factor'].default_value = 1
        l.new(out, g3.inputs['A']); l.new(cmix.outputs['Result'], g3.inputs['B']); out = g3.outputs['Result']
        dx = n.new('ShaderNodeMapRange'); dx.inputs['From Min'].default_value = 0.3; dx.inputs['From Max'].default_value = 3.0; l.new(sep.outputs['X'], dx.inputs['Value'])
        ny = n.new('ShaderNodeMath'); ny.operation = 'MULTIPLY'; ny.inputs[1].default_value = -1.0; l.new(sep.outputs['Y'], ny.inputs[0])
        dy = n.new('ShaderNodeMapRange'); dy.inputs['From Min'].default_value = 0.3; dy.inputs['From Max'].default_value = 3.0; l.new(ny.outputs['Value'], dy.inputs['Value'])
        mn = n.new('ShaderNodeMath'); mn.operation = 'MINIMUM'; l.new(dx.outputs['Result'], mn.inputs[0]); l.new(dy.outputs['Result'], mn.inputs[1])
        dmix = n.new('ShaderNodeMix'); dmix.data_type = 'RGBA'; dmix.inputs['A'].default_value = (0.32, 0.27, 0.21, 1)
        l.new(mn.outputs['Value'], dmix.inputs['Factor']); l.new(out, dmix.inputs['B']); out = dmix.outputs['Result']
    l.new(out, color_in)

def pbr(name, folder, tint=(1, 1, 1, 1), aged=True):
    m = bpy.data.materials.new(name); m.use_nodes = True
    n = m.node_tree.nodes; l = m.node_tree.links; b = n['Principled BSDF']
    uv = n.new('ShaderNodeTexCoord')
    def tex(f, nc=False):
        t = n.new('ShaderNodeTexImage'); t.image = img(os.path.join(TEX, folder, f), nc); l.new(uv.outputs['UV'], t.inputs['Vector']); return t
    diff = tex('diff.png' if os.path.exists(os.path.join(TEX, folder, 'diff.png')) else 'diff.jpg')
    ao = tex('ao.jpg', True)
    m1 = n.new('ShaderNodeMix'); m1.data_type = 'RGBA'; m1.blend_type = 'MULTIPLY'; m1.inputs['Factor'].default_value = 1
    l.new(diff.outputs['Color'], m1.inputs['A']); l.new(ao.outputs['Color'], m1.inputs['B'])
    m2 = n.new('ShaderNodeMix'); m2.data_type = 'RGBA'; m2.blend_type = 'MULTIPLY'; m2.inputs['Factor'].default_value = 1; m2.inputs['B'].default_value = tint
    l.new(m1.outputs['Result'], m2.inputs['A']); l.new(m2.outputs['Result'], b.inputs['Base Color'])
    r = tex('rough.jpg', True); l.new(r.outputs['Color'], b.inputs['Roughness'])
    nt = tex('nor.jpg', True); nm = n.new('ShaderNodeNormalMap'); nm.inputs['Strength'].default_value = 1.2
    l.new(nt.outputs['Color'], nm.inputs['Color']); l.new(nm.outputs['Normal'], b.inputs['Normal'])
    if aged: weather(n, l, m2.outputs['Result'], b.inputs['Base Color'], wall=True)
    return m

def flat(name, color, rough=0.6, metal=0.0, emit=None, k=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True; b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = color; b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
    if emit: b.inputs['Emission Color'].default_value = emit; b.inputs['Emission Strength'].default_value = k
    return m

def floor_mat(folder, tint):
    """반복 깨기(2026-11-22 사용자 "타일이 너무 패턴이 보임"): 같은 질감을 두 번(회전 37°·축척 1.17·이동) 뽑아 큰 잡음 마스크로 섞고, 몇 칸 크기의 밝기·때 얼룩을 곱한다."""
    m = bpy.data.materials.new('floor'); m.use_nodes = True
    n = m.node_tree.nodes; l = m.node_tree.links; b = n['Principled BSDF']
    uv = n.new('ShaderNodeTexCoord')
    mp2 = n.new('ShaderNodeMapping'); mp2.inputs['Location'].default_value = (0.37, 0.61, 0); mp2.inputs['Rotation'].default_value = (0, 0, math.radians(37)); mp2.inputs['Scale'].default_value = (1.17, 1.17, 1)
    l.new(uv.outputs['UV'], mp2.inputs['Vector'])
    geo = n.new('ShaderNodeNewGeometry')
    mask_n = n.new('ShaderNodeTexNoise'); mask_n.inputs['Scale'].default_value = 0.09; mask_n.inputs['Detail'].default_value = 3
    l.new(geo.outputs['Position'], mask_n.inputs['Vector'])
    mask = n.new('ShaderNodeValToRGB'); mask.color_ramp.elements[0].position = 0.42; mask.color_ramp.elements[1].position = 0.58
    l.new(mask_n.outputs['Fac'], mask.inputs['Fac'])
    def pair(f, nc=False):
        outs = []
        for vec in (uv.outputs['UV'], mp2.outputs['Vector']):
            t = n.new('ShaderNodeTexImage'); t.image = img(os.path.join(TEX, folder, f), nc); l.new(vec, t.inputs['Vector']); outs.append(t)
        mx = n.new('ShaderNodeMix'); mx.data_type = 'RGBA'
        l.new(mask.outputs['Color'], mx.inputs['Factor']); l.new(outs[0].outputs['Color'], mx.inputs['A']); l.new(outs[1].outputs['Color'], mx.inputs['B'])
        return mx.outputs['Result']
    diff = pair('diff.png' if os.path.exists(os.path.join(TEX, folder, 'diff.png')) else 'diff.jpg')
    ao = pair('ao.jpg', True); rough = pair('rough.jpg', True); nor = pair('nor.jpg', True)
    m1 = n.new('ShaderNodeMix'); m1.data_type = 'RGBA'; m1.blend_type = 'MULTIPLY'; m1.inputs['Factor'].default_value = 1
    l.new(diff, m1.inputs['A']); l.new(ao, m1.inputs['B'])
    # 큰 얼룩: 몇 칸 크기 밝기(0.62~1.08) — 때·습기
    big = n.new('ShaderNodeTexNoise'); big.inputs['Scale'].default_value = 0.22; big.inputs['Detail'].default_value = 4; big.inputs['Roughness'].default_value = 0.6
    l.new(geo.outputs['Position'], big.inputs['Vector'])
    br = n.new('ShaderNodeValToRGB'); br.color_ramp.elements[0].position = 0.3; br.color_ramp.elements[0].color = (0.62, 0.6, 0.57, 1)
    br.color_ramp.elements[1].position = 0.7; br.color_ramp.elements[1].color = (1.08, 1.06, 1.03, 1)
    l.new(big.outputs['Fac'], br.inputs['Fac'])
    m2 = n.new('ShaderNodeMix'); m2.data_type = 'RGBA'; m2.blend_type = 'MULTIPLY'; m2.inputs['Factor'].default_value = 1
    l.new(m1.outputs['Result'], m2.inputs['A']); l.new(br.outputs['Color'], m2.inputs['B'])
    m3 = n.new('ShaderNodeMix'); m3.data_type = 'RGBA'; m3.blend_type = 'MULTIPLY'; m3.inputs['Factor'].default_value = 1; m3.inputs['B'].default_value = tint
    l.new(m2.outputs['Result'], m3.inputs['A']); weather(n, l, m3.outputs['Result'], b.inputs['Base Color'], wall=False)
    l.new(rough, b.inputs['Roughness'])
    nm = n.new('ShaderNodeNormalMap'); nm.inputs['Strength'].default_value = 1.4; l.new(nor, nm.inputs['Color']); l.new(nm.outputs['Normal'], b.inputs['Normal'])
    return m

FLOOR = floor_mat('monastery_stone_floor', (0.9, 0.84, 0.76, 1))
# 돌 하나하나로 짓는 것(벽 돌·기둥·석관·부스러기)은 줄눈 없는 돌 질감(2026-11-24 "구조물 디테일이 아직도 이상함"): 줄눈 있는 벽 질감을 돌마다 붙이면
# 돌 안에 또 줄눈이 지나가 얇은 판을 쌓은 상자 더미처럼 보였다. 게임 색은 GAME_COL
WALL = pbr('wall', 'rock_surface', (0.66, 0.62, 0.58, 1))
TRIM = pbr('trim', 'rock_surface', (0.56, 0.53, 0.5, 1))
RUBBLE = pbr('rubble', 'rock_surface', (0.56, 0.53, 0.5, 1))
# 앞 두 변 벽(2026-11-29): 벽 돌과 같은 질감이지만 재질 이름이 따로 — 게임이 법선에 앞벽 표시를 붙여 감싸는 빛으로 비춘다(카메라 쪽 면이 방 안 빛을 등져 보통 법선 빛으로는 새까맸다. RoomMeshRenderer)
FRONT = pbr('front', 'rock_surface', (0.66, 0.62, 0.58, 1))
# 쇠·나무(2026-11-24 "창살이 새것·문이 골판지 같음"): 단색 대신 녹슨 쇠·낡은 널빤지 질감. 게임 색은 GAME_COL
IRON = pbr('iron', 'rusty_metal_04', (0.42, 0.36, 0.32, 1), aged=False)
WOOD = pbr('wood', 'dark_wooden_planks', (1.0, 0.95, 0.9, 1), aged=False)
BONE = flat('bone', (0.46, 0.42, 0.33, 1), 0.7)
VOID = flat('void', (0.0, 0.0, 0.0, 1), 1.0)
MORTAR = flat('mortar', (0.03, 0.028, 0.025, 1), 0.95)

def blood_mat():
    m = bpy.data.materials.new('blood'); m.use_nodes = True
    n = m.node_tree.nodes; l = m.node_tree.links; b = n['Principled BSDF']
    b.inputs['Base Color'].default_value = (0.11, 0.005, 0.005, 1); b.inputs['Roughness'].default_value = 0.2
    tc = n.new('ShaderNodeTexCoord'); grad = n.new('ShaderNodeTexGradient'); grad.gradient_type = 'SPHERICAL'
    noise = n.new('ShaderNodeTexNoise'); noise.inputs['Scale'].default_value = 2.5; noise.inputs['Detail'].default_value = 8
    l.new(tc.outputs['Object'], grad.inputs['Vector']); l.new(tc.outputs['Object'], noise.inputs['Vector'])
    mm = n.new('ShaderNodeMath'); mm.operation = 'MULTIPLY'; mm.inputs[1].default_value = 0.6; l.new(noise.outputs['Fac'], mm.inputs[0])
    ad = n.new('ShaderNodeMath'); ad.operation = 'ADD'; l.new(grad.outputs['Fac'], ad.inputs[0]); l.new(mm.outputs['Value'], ad.inputs[1])
    rp = n.new('ShaderNodeValToRGB'); rp.color_ramp.elements[0].position = 0.55; rp.color_ramp.elements[1].position = 0.6
    l.new(ad.outputs['Value'], rp.inputs['Fac']); l.new(rp.outputs['Color'], b.inputs['Alpha'])
    return m
BLOOD = blood_mat()

def uv_box(o, size):
    me = o.data; bm = bmesh.new(); bm.from_mesh(me); uvl = bm.loops.layers.uv.verify(); mw = o.matrix_world
    for f in bm.faces:
        nrm = mw.to_3x3() @ f.normal; ax = max(range(3), key=lambda i: abs(nrm[i]))
        for lp in f.loops:
            p = mw @ lp.vert.co; u, v = {0: (p.y, p.z), 1: (p.x, p.z), 2: (p.x, p.y)}[ax]; lp[uvl].uv = (u / size, v / size)
    bm.to_mesh(me); bm.free()

STRUCT = []   # 칸으로 잘라 기둥이 될 것
def box(name, lo, hi, mat, uv=2.4, struct=True):
    bpy.ops.mesh.primitive_cube_add(size=1); o = bpy.context.active_object; o.name = name
    o.scale = [hi[i] - lo[i] for i in range(3)]; o.location = [(hi[i] + lo[i]) / 2 for i in range(3)]
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    o.data.materials.append(mat); uv_box(o, uv)
    if struct: STRUCT.append(o)
    return o

def arch_prism(name, w, spring, depth):
    pts = [(-w / 2, 0), (w / 2, 0), (w / 2, spring)]
    for i in range(1, 11):
        a = math.radians(60) * i / 10; pts.append((-w / 2 + w * math.cos(a), spring + w * math.sin(a)))
    for i in range(1, 10):
        a = math.radians(120) + math.radians(60) * i / 10; pts.append((w / 2 + w * math.cos(a), spring + w * math.sin(a)))
    pts.append((-w / 2, spring))
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    f = bm.faces.new([bm.verts.new((x, 0, y)) for x, y in pts])
    ext = bmesh.ops.extrude_face_region(bm, geom=[f])
    for v in [g for g in ext['geom'] if isinstance(g, bmesh.types.BMVert)]: v.co.y += depth
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o); return o

def cut(target, cutter):
    md = target.modifiers.new('cut', 'BOOLEAN'); md.object = cutter; md.operation = 'DIFFERENCE'; md.solver = 'EXACT'
    bpy.context.view_layer.objects.active = target; bpy.ops.object.modifier_apply(modifier=md.name)
    bpy.data.objects.remove(cutter, do_unlink=True)

WH = 3.05
# 앞 두 변 벽 두께(안쪽 면 = 마지막 걷는 칸 가장자리 바로 바깥). 바닥은 벽 바깥 면까지 — 그 밖은 뒤 벽 너머처럼 어둠(앞 문 자리도 — 바닥을 이으면 어둠 속으로 튀어나온 판처럼 보였다)
FRONT_IN, FRONT_OUT = N - 2.45, N - 1.85
# 방 전체에 끊김 없이 이어지는 낡은 돌바닥. 묘판·상감 아래의 보행면은 Z=0이다.
floor = box('floor', (-0.5, -FRONT_OUT, -0.2), (FRONT_OUT, 0.5, 0.0), FLOOR, uv=3.4, struct=False)

# ── 뒤 두 벽(칸 안 얇게): 왼쪽 위 = tx 0 칸(X −0.5..0.1), 오른쪽 위 = ty 0 칸(Y −0.1..0.5) ──
gates = {g['side'] for g in mdef['layout'].get('gates', [])}
ROYAL = mdef['id'] == 'cathedral_arena'
theme = 'royal' if ROYAL else mdef['id'].split('_')[-1]
carvings = []

def carving(name, pos, size=(1,1,1), rot=(0,0,0)):
    """공유 조각은 방마다 원형을 복제하지 않고 배치만 저장한다. 회전 순서는 Blender XYZ."""
    carvings.append((name, *pos, *size, *rot))

GATE_AT = (N-1)/2   # 작은 방은 15·16, 왕의 묘실은 19·20
GATE = (GATE_AT-1, GATE_AT+2)
# ── 돌 쌓기(2026-11-22): 줄마다 높이가 다른 돌덩이를 엇갈려 쌓는다 — 모서리 깎음·꼭짓점 흔들기·돌마다 질감 자리, 가끔 빠지거나 튀어나온 돌, 윗줄은 군데군데 무너짐. 뒤에 어두운 줄눈 판 ──
def stone_bm(bm, uvl, lo, hi, chip=0.035, bevel=0.03, dent=0.3):
    """돌 하나(lo..hi 축 정렬 상자)를 bm 에 더한다: 모서리 깎고 꼭짓점 흔들기, 질감 자리는 돌마다 무작위. dent = 꼭짓점 하나가 이 빠질 확률."""
    r = bmesh.ops.create_cube(bm, size=1.0)
    vs = r['verts']; sx, sy, sz = (hi[i] - lo[i] for i in range(3)); c = [(hi[i] + lo[i]) / 2 for i in range(3)]
    for v in vs: v.co = Vector((c[0] + v.co.x * sx, c[1] + v.co.y * sy, c[2] + v.co.z * sz))
    edges = list({e for v in vs for e in v.link_edges})
    b = min(bevel, sx * 0.3, sy * 0.3, sz * 0.3)
    res = bmesh.ops.bevel(bm, geom=edges + vs, offset=b, segments=1, affect='EDGES', profile=0.5)
    newv = set(vs) | {g for g in res.get('verts', [])}
    for v in newv:
        if v.is_valid: v.co += Vector((rnd.uniform(-chip, chip) * 0.5, rnd.uniform(-chip, chip) * 0.5, rnd.uniform(-chip, chip) * 0.5))
    if rnd.random() < dent:   # 이 빠짐: 꼭짓점 하나 쪽을 안으로
        v = rnd.choice([v for v in newv if v.is_valid])
        depth = rnd.uniform(0.15, 0.35)
        # 큰 벽돌은 모서리의 세 점을 각 변을 따라 물리고, 안으로 파인 파단면을 만든다.
        # 별도 난수를 소비하지 않아 뒤에 배치할 횃불과 소품의 위치가 바뀌지 않는다.
        corner = next((f for f in v.link_faces if len(f.verts) == 3), None)
        if corner is not None and min(sx, sy, sz) > 0.20 and bevel >= 0.02:
            ring = list(corner.verts)
            for i, point in enumerate(ring):
                far = max((e.other_vert(point) for e in point.link_edges), key=lambda w: (w.co-point.co).length_squared)
                edge = far.co - point.co
                point.co += edge.normalized() * min(edge.length * 0.22, depth * (0.22 + i*0.11))
            mid = corner.calc_center_median()
            core = bm.verts.new(mid + (Vector(c)-mid).normalized()*0.034)
            newv.add(core)
            bm.faces.remove(corner)
            for i in range(3): bm.faces.new((ring[i-1], ring[i], core))
        else:
            v.co += (Vector(c) - v.co) * depth
    off = (rnd.random(), rnd.random())
    faces = {f for v in newv if v.is_valid for f in v.link_faces}
    for f in faces:
        ax = max(range(3), key=lambda i: abs(f.normal[i]))
        for lp in f.loops:
            p = lp.vert.co; u, w = {0: (p.y, p.z), 1: (p.x, p.z), 2: (p.x, p.y)}[ax]
            lp[uvl].uv = (u / 2.4 + off[0], w / 2.4 + off[1])
    # 모서리 가공 중 BMesh가 빈 정점 번호를 재사용하므로 마지막 N개가 이 돌의 정점이라는 보장이 없다.
    return newv

def worn_brick(bm, uvl, lo, hi, along, chip=.035, bevel=.03, dent=.3, loose=False):
    """벽돌과 낙석. 높이에 따라 달라지는 파단선을 양쪽 조각이 공유한다."""
    across = 1 - along
    length, width, height = (hi[i] - lo[i] for i in (along, across, 2))
    # 기존 stone_bm의 24개 꼭짓점 변위와 파손 판정만큼 방 난수를 쓴다.
    # 세분화와 균열에 쓰는 난수는 따로 두어 횃불과 소품 위치를 보존한다.
    seed = bytes(int(rnd.random()*256) for _ in range(24*3))
    rng = random.Random(seed)
    broken = rnd.random() < dent
    if broken:
        corner = rnd.randrange(24) % 4
        depth = rnd.uniform(.15, .35)
    off = (rnd.random(), rnd.random())
    size = min(length, height)
    def end(side):
        x = length * side
        edge = [(x, 0), (x, height)]
        if broken and corner // 2 == side:
            dx = (1-2*side)*size*depth
            dz = size*rng.uniform(.16, .36)
            if corner % 2:
                edge[1:] = [(x, height-dz), (x+dx, height)]
            else:
                edge[:1] = [(x+dx, 0), (x, dz)]
        return edge

    left, right = end(0), end(1)
    profiles = [left + right[::-1]]
    if length > .27 and length > 1.15*height and rng.random() < (.34 if loose else .16):
        center = length*rng.uniform(.38, .62)
        lean = size*rng.uniform(-.43, .43)
        gap = min(.018, size*.048)
        seam = [(center + lean*(t-.5) + size*rng.uniform(-.115, .115), t*height)
                for t in (0, .28, .52, .77, 1)]
        profiles = [left + [(x-gap, z) for x,z in reversed(seam)],
                    [(x+gap, z) for x,z in seam] + right[::-1]]

    work = bmesh.new()
    shear = rng.uniform(-.12, .12)*min(size, width)
    for profile in profiles:
        rings = []
        for d in (0, width):
            ring = []
            for x,z in profile:
                p = Vector(lo)
                # 윗면에서도 갈라진 틈이 벽에 수직인 직선으로만 보이지 않게 한다.
                p[along] += x + shear*(d/width-.5)*math.sin(math.pi*x/length)
                p[across] += d
                p.z += z
                ring.append(work.verts.new(p))
            work.faces.new(ring)
            rings.append(ring)
        a,b = rings
        for i in range(len(a)):
            work.faces.new((a[i-1], a[i], b[i], b[i-1]))
    bmesh.ops.recalc_face_normals(work, faces=work.faces[:])
    radius = min(bevel*rng.uniform(1.1, 1.65), size*.16, width*.18)
    bmesh.ops.bevel(work, geom=work.edges[:] + work.verts[:], offset=radius,
                    segments=3 if length > .32 else 2, profile=.5, affect='EDGES', clamp_overlap=True)
    # 인접한 점을 함께 움직여 곡면에 뾰족한 삼각형이 생기지 않게 한다.
    phase = Vector((off[0]*37, off[1]*31, 9))
    freq = 1.1/max(.12, size)
    points = {}
    for v in work.verts:
        p = v.co*freq + phase
        delta = Vector((noise(p), noise(p.yzx), noise(p.zxy)))
        points[v] = bm.verts.new(v.co + delta*chip*.68)
    for f in work.faces:
        face = bm.faces.new([points[v] for v in f.verts])
        face.smooth = True
        face.normal_update()
        axis = max(range(3), key=lambda i: abs(face.normal[i]))
        a,b = [i for i in range(3) if i != axis]
        for loop in face.loops:
            p = loop.vert.co
            loop[uvl].uv = (p[a]/2.4 + off[0], p[b]/2.4 + off[1])
    work.free()
    return points.values()

def face_uv(bm, faces, uvl, scale, off=(0.0, 0.0), long_axis=None):
    """면마다 법선 축을 뺀 두 축으로 UV. long_axis 가 남은 축이면 그 축을 U 로(결 방향)."""
    bm.normal_update()
    for f in faces:
        ax = max(range(3), key=lambda i: abs(f.normal[i]))
        a, b = [i for i in range(3) if i != ax]
        if long_axis == b: a, b = b, a
        for lp in f.loops:
            p = lp.vert.co; lp[uvl].uv = (p[a] / scale + off[0], p[b] / scale + off[1])

def plank_bm(bm, uvl, lo, hi, long_axis, wide_axis, chip=0.008):
    """널빤지 하나: 모서리 깎은 상자, 결(질감 U)은 long_axis 로. 질감(dark_wooden_planks)의 널 한 줄(V 약 0.11)에 맞춰 이음이 두 번 보이지 않게."""
    r = bmesh.ops.create_cube(bm, size=1.0); vs = r['verts']
    c = [(hi[i] + lo[i]) / 2 for i in range(3)]; s = [hi[i] - lo[i] for i in range(3)]
    for v in vs: v.co = Vector(tuple(c[i] + v.co[i] * s[i] for i in range(3)))
    edges = list({e for v in vs for e in v.link_edges})
    res = bmesh.ops.bevel(bm, geom=edges + vs, offset=min(0.012, min(s) * 0.3), segments=1, affect='EDGES', profile=0.5)
    newv = [v for v in set(vs) | set(res.get('verts', [])) if v.is_valid]
    for v in newv: v.co += Vector(tuple(rnd.uniform(-chip, chip) for _ in range(3)))
    bm.normal_update()
    band = 0.062 + 0.111 * rnd.randrange(9); u0 = rnd.random()
    for f in {f for v in newv for f in v.link_faces}:
        ax = max(range(3), key=lambda i: abs(f.normal[i]))
        rest = [i for i in range(3) if i != ax]
        ua = long_axis if long_axis in rest else rest[0]; va = rest[1] if rest[0] == ua else rest[0]
        for lp in f.loops:
            p = lp.vert.co; t = min(1.0, max(0.0, (p[va] - lo[va]) / max(1e-6, s[va])))
            lp[uvl].uv = (p[ua] / 2.4 + u0, band + 0.1 * t)

def lathe_bm(bm, uvl, cx, cy, prof, seg=14, wobble=0.0):
    """돌림 모양(단지 등): prof = [(반지름, 높이), …] 아래에서 위로. 반지름 0 인 끝점은 한 점으로 모은다. UV 는 둘레·높이."""
    rows = []
    for j, (r, z) in enumerate(prof):
        if r <= 0: rows.append([bm.verts.new((cx, cy, z))] * (seg + 1)); continue
        row = []
        for i in range(seg):
            a = 2 * math.pi * i / seg; rr = r * (1 + rnd.uniform(-wobble, wobble))
            row.append(bm.verts.new((cx + rr * math.cos(a), cy + rr * math.sin(a), z)))
        rows.append(row + [row[0]])
    vlen = [0.0]
    for j in range(1, len(prof)): vlen.append(vlen[-1] + math.hypot(prof[j][0] - prof[j - 1][0], prof[j][1] - prof[j - 1][1]))
    for j in range(len(rows) - 1):
        for i in range(seg):
            q = [rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]]
            uq = [(i / seg, vlen[j]), ((i + 1) / seg, vlen[j]), ((i + 1) / seg, vlen[j + 1]), (i / seg, vlen[j + 1])]
            keep = [k for k in range(4) if q[k] not in q[:k]]
            if len(keep) < 3: continue
            f = bm.faces.new([q[k] for k in keep]); f.smooth = True
            for lp, k in zip(f.loops, keep): lp[uvl].uv = (uq[k][0] * 1.5, uq[k][1] / 1.2)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])

def ring_bm(bm, c, wa, na, R=0.07, r=0.013, seg=12, tube=5):
    """고리(문 손잡이): wa 축·위(z) 평면에 매달린 원환, 굵기 방향은 na 축 포함."""
    rows = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        radial = [0.0, 0.0, 0.0]; radial[wa] = math.cos(a); radial[2] = math.sin(a)
        row = []
        for k in range(tube):
            b = 2 * math.pi * k / tube
            p = [c[m] + radial[m] * (R + r * math.cos(b)) for m in range(3)]; p[na] += r * math.sin(b)
            row.append(bm.verts.new(p))
        rows.append(row)
    for i in range(seg):
        for k in range(tube):
            bm.faces.new([rows[i][k], rows[(i + 1) % seg][k], rows[(i + 1) % seg][(k + 1) % tube], rows[i][(k + 1) % tube]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])

def mesh_obj(name, bm, mat, loc=None, rot=None):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o); me.materials.append(mat); STRUCT.append(o)
    if loc: o.location = loc
    if rot: o.rotation_euler = rot
    return o

def masonry(name, base, u, n, s0, s1, d0, d1, height, mat, courses=None, top_loss=0.28, holes=0.04, mortar=True, mortar_top=None, mortar_inset=0.0, gap=0.022, inner_loss=None, openings=(), through=0.0, leaks=None):
    """벽 하나: base + u·s + n·d + z. s0..s1 을 따라, d0(뒤)..d1(앞) 두께, 높이 height. 돌 = mat, 뒤 줄눈 판 = MORTAR(mortar 거짓이면 없음).
    줄눈 판은 높이 mortar_top(없으면 height − 0.5)까지, 양 끝을 mortar_inset 만큼 들여 돌 끝면 밖으로 검게 드러나지 않게.
    gap = 돌 사이 틈, inner_loss = 윗줄 바로 아래 줄의 빠짐 확률(없으면 top_loss × 0.35).
    openings = 창 자리 [(s 시작, s 끝, z 아래, z 위)] — 그 높이 안의 줄은 돌을 창 폭만큼 자르고 줄눈 판도 비운다.
    through = 맨 아래·위 두 줄을 뺀 줄에서 짧은 돌 하나가 통째로 빠질 확률 — 줄눈 판도 비워 벽 너머(방 안 빛)가 보인다. 둘 다 없으면 예전과 같은 난수·줄눈 판 하나.
    leaks = 목록을 주면 빠진 돌 자리 (s 시작, s 끝, z 아래, z 위)를 더한다(게임이 새는 빛을 그릴 자리)."""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    if courses is None:
        courses = []; z = 0.0
        while z < height - 0.15:
            h = rnd.uniform(0.3, 0.46); h = min(h, height - z); courses.append((z, z + h)); z += h
    g = gap
    if inner_loss is None: inner_loss = top_loss * 0.35
    cut = {ci: [] for ci in range(len(courses))}   # 줄마다 줄눈 판도 비울 s 구간(빠진 돌·창)
    for ci, (z0, z1) in enumerate(courses):
        for (oa, ob, oz0, oz1) in openings:
            if z0 >= oz0 - 1e-6 and z1 <= oz1 + 1e-6: cut[ci].append((oa, ob))
        top = ci == len(courses) - 1; second = ci == len(courses) - 2
        sa = s0 - rnd.uniform(0, 0.5) if ci % 2 else s0
        while sa < s1:
            sb = min(s1, sa + rnd.uniform(0.45, 0.95))
            if (top and rnd.random() < top_loss) or (second and rnd.random() < inner_loss):
                sa = sb; continue
            if through > 0 and 0 < ci < len(courses) - 2 and sb - sa < 0.75 and sa > s0 + 0.3 and sb < s1 - 0.3 and rnd.random() < through:
                cut[ci].append((sa, sb))   # 통째로 빠진 돌(벽 너머가 보이는 틈)
                if leaks is not None: leaks.append((sa, sb, z0, z1))
                sa = sb; continue
            out = rnd.uniform(-0.02, 0.03)
            if rnd.random() < holes: out = -0.2      # 빠진 돌(움푹)
            if rnd.random() < 0.05: out = 0.07       # 튀어나온 돌
            a_ = max(sa, s0) + g / 2; b_ = sb - g / 2
            pieces = [(a_, b_)]
            for (oa, ob, oz0, oz1) in openings:   # 창 높이 안의 줄: 창 폭만큼 돌을 잘라 낸다
                if z0 >= oz0 - 1e-6 and z1 <= oz1 + 1e-6:
                    pieces = [q for (pa, pb) in pieces for q in ((pa, min(pb, oa - g / 2)), (max(pa, ob + g / 2), pb))]
            for (pa, pb) in pieces:
                if pb - pa > 0.08:
                    p0 = Vector(base) + u * pa + n * d0; p1 = Vector(base) + u * pb + n * (d1 + out)
                    lo = (min(p0.x, p1.x), min(p0.y, p1.y), z0 + g / 2); hi = (max(p0.x, p1.x), max(p0.y, p1.y), z1 - g / 2 + rnd.uniform(-0.015, 0.015))
                    worn_brick(bm, uvl, lo, hi, 0 if u.x else 1)
            sa = sb
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o); me.materials.append(mat); STRUCT.append(o)
    if not mortar: return o, courses
    # 뒤 줄눈 판(앞면이 돌 앞면보다 0.05 뒤)
    mt = height - 0.5 if mortar_top is None else mortar_top
    if not any(cut.values()):
        p0 = Vector(base) + u * (s0 + mortar_inset) + n * d0; p1 = Vector(base) + u * (s1 - mortar_inset) + n * (d1 - 0.05)
        box(name + '_mortar', (min(p0.x, p1.x), min(p0.y, p1.y), 0), (max(p0.x, p1.x), max(p0.y, p1.y), mt), MORTAR)
        return o, courses
    # 빠진 돌·창이 있으면 줄마다 그 구간을 비운 판
    for ci, (z0, z1) in enumerate(courses):
        if z0 >= mt: break
        segs = [(s0 + mortar_inset, s1 - mortar_inset)]
        for (ca, cb) in cut[ci]:
            segs = [q for (pa, pb) in segs for q in ((pa, min(pb, ca)), (max(pa, cb), pb))]
        for k, (pa, pb) in enumerate(segs):
            if pb - pa < 0.01: continue
            p0 = Vector(base) + u * pa + n * d0; p1 = Vector(base) + u * pb + n * (d1 - 0.05)
            box(f'{name}_mortar{ci}_{k}', (min(p0.x, p1.x), min(p0.y, p1.y), z0), (max(p0.x, p1.x), max(p0.y, p1.y), min(z1, mt)), MORTAR)
    return o, courses

WALL_LEN = N - 2.5
wa, courses_a = masonry('wall_a', (0, 0, 0), Vector((0, -1, 0)), Vector((1, 0, 0)), -0.5, WALL_LEN, -0.5, 0.1, WH, WALL)
wb, courses_b = masonry('wall_b', (0, 0, 0), Vector((1, 0, 0)), Vector((0, -1, 0)), -0.5, WALL_LEN, -0.5, 0.1, WH, WALL)
def niche_cut(target, cutter):
    md = target.modifiers.new('cut', 'BOOLEAN'); md.object = cutter; md.operation = 'DIFFERENCE'; md.solver = 'FLOAT' if hasattr(md, 'solver') and 'FLOAT' in [i.identifier for i in md.bl_rna.properties['solver'].enum_items] else 'FAST'
    bpy.context.view_layer.objects.active = target; bpy.ops.object.modifier_apply(modifier=md.name)
def niche_a(ty, w=1.3, spring=1.2, depth=0.35, through=False):
    c = arch_prism(f'na{ty}', w, spring, 2.0 if through else depth); c.rotation_euler = (0, 0, math.radians(-90))
    c.location = (-1.0 if through else 0.1 - depth, -ty, 0.0); bpy.context.view_layer.update()
    for t in [o for o in sc.objects if o.name.startswith('wall_a')]: niche_cut(t, c)
    bpy.data.objects.remove(c, do_unlink=True)
def niche_b(tx, w=1.3, spring=1.2, depth=0.35, through=False):
    c = arch_prism(f'nb{tx}', w, spring, 2.0 if through else depth); c.rotation_euler = (0, 0, math.radians(180))
    c.location = (tx, 1.0 if through else -0.1 + depth, 0.0); bpy.context.view_layer.update()
    for t in [o for o in sc.objects if o.name.startswith('wall_b')]: niche_cut(t, c)
    bpy.data.objects.remove(c, do_unlink=True)
spots = [t for t in range(3, N - 3, 3) if not (GATE[0] - 1.5 <= t <= GATE[1] + 1.5)]
for t in spots:
    niche_a(t); niche_b(t)
if 'nw' in gates: niche_a(GATE_AT, w=1.8, spring=1.5, through=True)
if 'ne' in gates: niche_b(GATE_AT, w=1.8, spring=1.5, through=True)
# 줄눈 판(<벽>_mortar)은 불리언 뚫기(FAST)가 판을 뚫지 않고 자르개 면까지 붙여 아치를 통째로 막고 있었다(2026-11-24 "문이 검은색" — 광선으로 확인).
# 문 폭만큼 빼고 둘로 다시 만든다. 두께 축은 masonry 값(앞면이 돌 앞면 0.1 보다 0.05 뒤) — 꼭짓점 범위는 자르개 면 때문에 믿지 않는다
def split_mortar(name, along_y, at, half=0.9):
    o = bpy.data.objects.get(name)
    if o is None: return
    vs = [o.matrix_world @ v.co for v in o.data.vertices]
    lo = [min(v[i] for v in vs) for i in range(3)]; hi = [max(v[i] for v in vs) for i in range(3)]
    if o in STRUCT: STRUCT.remove(o)
    bpy.data.objects.remove(o, do_unlink=True)
    a = 1 if along_y else 0; c = -at if along_y else at
    if along_y: lo[0], hi[0] = -0.5, 0.05
    else: lo[1], hi[1] = -0.05, 0.5
    for k, (s0, s1) in enumerate(((lo[a], c - half), (c + half, hi[a]))):
        if s1 - s0 < 0.01: continue
        l, h = list(lo), list(hi); l[a], h[a] = s0, s1
        box(f'{name}{k}', tuple(l), tuple(h), MORTAR)
if 'nw' in gates: split_mortar('wall_a_mortar', True, GATE_AT)
if 'ne' in gates: split_mortar('wall_b_mortar', False, GATE_AT)
print('masonry walls', len(wa.data.polygons), len(wb.data.polygons), flush=True)
# 문 통로 안쪽은 어둠(통로 뒤 막음판 — 검게)
if 'nw' in gates: box('void_a', (-0.5, -GATE_AT-1.1, 0), (-0.45, -GATE_AT+1.1, 2.9), VOID, struct=True)
if 'ne' in gates: box('void_b', (GATE_AT-1.1, 0.45, 0), (GATE_AT+1.1, 0.5, 2.9), VOID, struct=True)
# 아치 안 닫힌 나무 문(2026-11-24 "경계벽에 있는 문이 검은색으로 보임" — 막음판만 있어 검은 구멍이었다): 벽 두께 안쪽으로 조금 들인 세로 널빤지,
# 널 윗끝은 뾰족 아치(반지름 w 두 호)를 따라 자르고, 쇠 띠 둘·징·고리 손잡이. 성당 문은 포탈 문이라 열리지 않는다(적은 문 앞에서 나온다).
def arch_door(name, along_y, at, w=1.8, spring=1.5):
    wa, na = (1, 0) if along_y else (0, 1)
    c = -at if along_y else at
    n0, n1 = (-0.3, -0.17) if along_y else (0.17, 0.3)
    face, out = (n1, 1.0) if along_y else (n0, -1.0)   # 방 쪽 면과 그 바깥 방향(왼쪽 위 벽은 +X, 오른쪽 위 벽은 −Y 가 방)
    def top(u): return spring + math.sqrt(max(0.0, w * w - (abs(u) + w / 2) ** 2))
    def span(w0, w1, a0, a1, z0, z1):
        lo = [0.0, 0.0, z0]; hi = [0.0, 0.0, z1]; lo[wa], hi[wa] = w0, w1; lo[na], hi[na] = a0, a1; return tuple(lo), tuple(hi)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    hw = w / 2 + 0.06   # 아치 옆면보다 조금 넓게(돌 자른 면과의 틈이 검게 보였다)
    t = c - hw
    while t < c + hw - 0.02:
        pw = min(rnd.uniform(0.2, 0.28), c + hw - t)
        if c + hw - (t + pw) < 0.1: pw = c + hw - t
        d = rnd.uniform(-0.01, 0.01)
        lo, hi = span(t + 0.005, t + pw - 0.005, n0 + d, n1 + d, 0.0, top(t + pw / 2 - c) - 0.02)
        plank_bm(bm, uvl, lo, hi, 2, wa)
        t += pw
    mesh_obj(name, bm, WOOD)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    for z in (0.45, 1.85):
        half = min(w / 2, math.sqrt(max(0.0, w * w - (z + 0.09 - spring) ** 2)) - w / 2) if z + 0.09 > spring else w / 2
        a0, a1 = sorted((face - 0.005 * out, face + 0.025 * out))
        lo, hi = span(c - half + 0.03, c + half - 0.03, a0, a1, z, z + 0.09)
        stone_bm(bm, uvl, lo, hi, chip=0.004, bevel=0.01, dent=0.0)
        s0 = c - half + 0.12
        while s0 < c + half - 0.08:
            r = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.024)
            p = [0.0, 0.0, z + 0.045]; p[wa] = s0; p[na] = face + 0.03 * out
            for v in r['verts']: v.co += Vector(p)
            s0 += 0.2
    hp = [0.0, 0.0, 1.12]; hp[wa] = c + 0.32; hp[na] = face + 0.035 * out
    ring_bm(bm, hp, wa, na)
    face_uv(bm, bm.faces, uvl, 0.8, (rnd.random(), rnd.random()))
    mesh_obj(name + 'band', bm, IRON)
if 'nw' in gates: arch_door('gdoor_a', True, GATE_AT)
if 'ne' in gates and not ROYAL: arch_door('gdoor_b', False, GATE_AT)
# 벽기둥·처마돌·횃불(칸 안 — tx 0 칸은 X ≤ 0.45, ty 0 칸은 Y ≥ −0.45)
pil = [t + 1.5 for t in spots] + [GATE[0] - 0.5, GATE[1] + 0.5]
if ROYAL:
    # 왕좌 옆 장막과 겹치지 않게 양쪽 벽기둥을 문 중심에서 같은 거리로 맞춘다.
    pil = [t for t in pil if abs(t-GATE_AT) > 3] + [GATE_AT+d for d in (-3.2,-1.48,1.48,3.2)]
# 벽 횃불(2026-11-24 "등불이 LED 전구처럼 보임 — 횃불이면"): 벽기둥 앞면 쇠 판 + 내민 팔·받침 고리 + 바깥으로 기운 나무 자루 + 헝겊 머리.
# 불꽃은 메시로 두면 멈춰 있어 이글거리지 않는다("불이 매쉬로 고정") — 머리 끝 자리만 torches.json 으로 내보내 게임이 불 그림(움직임)·일렁이는 빛을 그린다
TORCH = {k: bmesh.new() for k in ('wood', 'iron')}
TORCH_TIPS = []
def _cone(bm, base, d, r1, r2, h, seg=8):
    r = bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r1, radius2=r2, depth=h)
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    for v in r['verts']: v.co = q @ (v.co + Vector((0, 0, h / 2))) + base
def torch(x, y, out, lift=0.0):
    """벽 횃불 하나: (x, y) = 벽 면 자리, out = 벽에서 나오는 쪽, lift = 기본 높이(벽 판 1.45~1.78)에서 올리고 내림."""
    P = Vector((x, y, lift)); up = Vector((0, 0, 1)); side = Vector((-out.y, out.x, 0))
    bm = TORCH['iron']; uvl = bm.loops.layers.uv.verify()
    a = P + out * 0.02 + up * 1.6
    lo = [min(a[i] - out[i] * 0.025 - side[i] * 0.06, a[i] + out[i] * 0.025 + side[i] * 0.06) for i in range(2)]
    hi = [max(a[i] - out[i] * 0.025 - side[i] * 0.06, a[i] + out[i] * 0.025 + side[i] * 0.06) for i in range(2)]
    stone_bm(bm, uvl, (lo[0], lo[1], 1.45 + lift), (hi[0], hi[1], 1.78 + lift), chip=0.004, bevel=0.008, dent=0.0)   # 벽 판
    C = P + out * 0.2
    _cone(bm, P + out * 0.02 + up * 1.56, out, 0.014, 0.014, 0.19, 6)                                   # 내민 팔
    _cone(bm, P + out * 0.02 + up * 1.46, (out + up * 0.75), 0.011, 0.011, 0.24, 6)                       # 버팀대
    _cone(bm, C + up * 1.56, up, 0.042, 0.055, 0.07, 10)                                                  # 받침 고리
    d = (up + out * 0.3).normalized(); base = C + up * 1.45
    _cone(TORCH['wood'], base, d, 0.026, 0.032, 0.5, 8)                                                # 자루(위가 조금 굵음)
    _cone(TORCH['wood'], base + d * 0.44, d, 0.04, 0.036, 0.08, 8)                                    # 감은 헝겊 머리
    tip = base + d * 0.52
    TORCH_TIPS.append((round(tip.x, 3), round(-tip.y, 3), round(tip.z, 3)))   # 게임 좌표(Tx, Ty, 높이)
for i, t in enumerate(sorted(set(pil))):
    if t > N - 3: continue
    masonry(f'pa{t}', (0, 0, 0), Vector((0, -1, 0)), Vector((1, 0, 0)), t - 0.28, t + 0.28, 0.1, 0.42, WH, TRIM, courses=courses_a, top_loss=0.15, holes=0.0)
    masonry(f'pb{t}', (0, 0, 0), Vector((1, 0, 0)), Vector((0, -1, 0)), t - 0.28, t + 0.28, 0.1, 0.42, WH, TRIM, courses=courses_b, top_loss=0.15, holes=0.0)
    # 문 양옆은 기존 벽돌 대신 붙임기둥. 쌓기 난수를 유지해 횃불과 앞벽의 틈을 움직이지 않는다.
    if abs(t-GATE_AT) <= 2.5 or theme in ('f', 'g', 'court') and i % 2 == 1:
        for prefix in ('pa', 'pb'):
            for suffix in ('', '_mortar'):
                sc.objects[f'{prefix}{t}{suffix}'].hide_render = True
        # 12칸 벽감의 옆 기둥은 문설주와 반 칸 차이라 한 개로 합친다.
        if ROYAL or t != GATE_AT-2:
            s = GATE_AT+1.5 if not ROYAL and t == GATE_AT+2.5 else t
            carving('pier', (.213,-s,0), (.67,.72,1.13))
            carving('pier', (s,-.213,0), (.72,.67,1.13))
    lit = i % 2 == 0
    if ROYAL and abs(t-GATE_AT) < 4: lit = abs(t-GATE_AT) > 3
    if lit:
        torch(0.42, -t, Vector((1, 0, 0))); torch(t, -0.42, Vector((0, -1, 0)))
    elif theme in ('c','d','g','h','court') and 5 < abs(t-GATE_AT) < 11:
        carving('censer', (.39,-t,0), rot=(0,0,math.pi/2))
        carving('censer', (t,-.39,0))
for k, m in (('wood', WOOD), ('iron', IRON)):
    b = TORCH[k]
    if k == 'wood': uvl = b.loops.layers.uv.verify(); face_uv(b, b.faces, uvl, 0.6, long_axis=2)
    if b.verts: mesh_obj(f'torch_{k}', b, m)
    else: b.free()
# 처마돌은 무너진 윗줄과 어울리지 않아 뺐다(2026-11-22 돌 쌓기)
# 십자가 하나(오른쪽 위 벽 첫 벽감 너머 두 번째)
if len(spots) > 1:
    x = spots[1]; box('cv', (x - 0.06, -0.12, 0.9), (x + 0.06, -0.06, 1.95), IRON); box('ch', (x - 0.32, -0.12, 1.5), (x + 0.32, -0.06, 1.62), IRON)

# ── 앞 두 변 벽(2026-11-29 사용자 "7시·4시 방향 끝을 벽으로 감싸는 게 나을 것 같다", 2026-12-03 "이중 벽 — 벽돌 하나로 막게, 위쪽 벽처럼 돌 사이사이 음영"):
# 예전엔 2칸 폭 낮은 돌 턱(줄눈 질감 판) 위 방 쪽 가장자리에 높이가 들쭉날쭉한 무너진 토막을 따로 쌓아 두 겹으로 보였다.
# 이제 턱 없이 벽 하나가 같은 줄 높이로 이어지고, 뒤 벽처럼 줄눈 판(검정)을 뒤에 두어 돌 틈이 어둡다.
# 줄눈 판은 맨 윗줄 바닥보다 조금 아래까지·끝을 들여(윗줄이 빠지거나 벽이 끝나는 자리에서 검은 상자로 드러나지 않게). 낮은 벽은 돌이 작게 보여 틈을 뒤 벽보다 넓게(gap),
# 빠진 돌·아랫줄 빠짐은 없앰(낮은 벽에서는 줄눈 판이 검은 네모 구멍으로 보였다). 앞 문 자리(se·sw)도 벽으로 막는다(성당 문은 포탈).
# 보이는 면은 바깥(카메라 쪽)이라 masonry 의 앞(d1)이 바깥이다. 막힘·걷기는 그대로(턱 칸은 원래 못 감).
# 2026-12-03 사용자 "벽돌이 빠져 빛이 새게(벽 자체가 뚫리지는 말고), 횃불은 벽 반대쪽, 벽을 좀 더 높게, 구멍 듬성듬성·창살": 허리 높이(0.85)에서 FRONT_H 로 올리고,
# 가운데 줄 돌이 드문드문 하나씩 통째로 빠지며(through — 줄눈 판도 비워 방 안 횃불 빛이 보인다), 횃불 사이마다 두 줄 높이 작은 창에 쇠막대.
# 횃불은 방 쪽 면 위쪽에 달아(벽 판이 벽 꼭대기 바로 밑) 받침은 벽에 가리고 불꽃만 벽 위로 솟는다 — 빛은 방을 비추고 틈·창으로 새어 나온다
FRONT_H = 1.3    # 주인공 그림(64px ≈ 1.6)의 어깨쯤 — 벽 뒤 주인공은 가림 걷기·윤곽선으로 보인다
OLD_FRONT_H = 0.85   # 예전 앞벽 높이(_old_front_rng 가 같은 난수를 쓰려면 그대로)
FRONT_TORCH_LIFT = FRONT_H - 1.8   # 앞벽 횃불: 벽 판 꼭대기(1.78 + lift)가 벽 꼭대기 바로 밑, 불꽃 끝은 벽 위 0.15 남짓
FRONT_THROUGH = 0.07   # 가운데 줄 짧은 돌이 빠질 확률(듬성듬성)
WINDOW_W = 0.72        # 창살 창 폭(하위 칸)

def _old_front_rng(along_y, gate):
    """예전 무너진 토막 앞벽(2026-11-29)이 쓰던 만큼 공용 난수를 흘려보낸다 — 뒤에 짓는 조각·부스러기가 예전 방과 같은 자리·모양이 되게(지은 돌은 바로 버림)."""
    u, n = (Vector((0, -1, 0)), Vector((1, 0, 0))) if along_y else (Vector((1, 0, 0)), Vector((0, -1, 0)))
    s_end = FRONT_OUT if along_y else FRONT_IN
    for ri, (r0, r1) in enumerate([(-0.5, 14.5), (16.5, s_end)] if gate else [(-0.5, s_end)]):
        s = r0
        while s < r1 - 0.05:
            e = min(r1, s + rnd.uniform(1.4, 3.2))
            if r1 - e < 0.8: e = r1
            h = OLD_FRONT_H * rnd.uniform(0.75, 1.25)
            if rnd.random() < 0.15: h = OLD_FRONT_H * rnd.uniform(0.65, 0.75)
            if gate and ((ri == 0 and e >= r1) or (ri == 1 and s <= r0)): h = OLD_FRONT_H * rnd.uniform(1.35, 1.5)
            o, _ = masonry('_old_front', (0, 0, 0), u, n, s, e, FRONT_IN, FRONT_OUT, h, FRONT, top_loss=0.3, holes=0.03, mortar=False)
            STRUCT.remove(o); me = o.data; bpy.data.objects.remove(o, do_unlink=True); bpy.data.meshes.remove(me)
            s = e
_old_front_rng(True, 'se' in gates)
_old_front_rng(False, 'sw' in gates)

def front_wall(tag, along_y):
    u, n = (Vector((0, -1, 0)), Vector((1, 0, 0))) if along_y else (Vector((1, 0, 0)), Vector((0, -1, 0)))
    s_end = FRONT_OUT if along_y else FRONT_IN   # 앞 모서리: 오른쪽 아래 벽이 바깥 끝까지, 왼쪽 아래 벽은 그 안쪽 면에서 멈춤
    courses = []; z = 0.0   # 벽 전체가 같은 줄 높이(조각마다 줄이 어긋나면 다시 토막으로 보인다)
    while z < FRONT_H - 0.15:
        h = min(rnd.uniform(0.26, 0.34), FRONT_H - z); courses.append((z, z + h)); z += h
    # 앞 문 자리(se·sw)도 막는다(2026-12-03 사용자 "벽이 없는 부분은 벽 채워줘 — 아래 벽들은 막혀 있어야") — 성당 문은 포탈이라 벽 틈은 필요 없다
    runs = [(-0.5, s_end)]
    # 횃불은 뒤 벽 간격(6칸)으로, 창은 그 사이 가운데 — 앞 모서리 2칸은 피함
    torches = [t for t in (4.5 + 6.0 * i for i in range(int(N))) if t <= s_end - 2.0]
    wins = [t + 3.0 for t in torches if t + 3.0 <= s_end - 1.5]
    wz0, wz1 = courses[1][0], courses[min(2, len(courses) - 2)][1]   # 둘째·셋째 줄
    holes = []
    for k, (r0, r1) in enumerate(runs):
        ops = [(w - WINDOW_W / 2, w + WINDOW_W / 2, wz0, wz1) for w in wins if r0 < w < r1]
        masonry(f'front_{tag}{k}', (0, 0, 0), u, n, r0, r1, FRONT_IN, FRONT_OUT, FRONT_H, FRONT, courses=courses, top_loss=0.12, holes=0.0,
                mortar_top=courses[-1][0] - 0.04, mortar_inset=0.04, gap=0.04, inner_loss=0.0, openings=ops, through=FRONT_THROUGH, leaks=holes)
    # 새는 빛 자리(torches.json 의 leaks — 게임이 빛 곱한 뒤 따뜻한 빛을 더하고 방 깊이로 가림): [Tx, Ty, 높이, 폭, 높이 폭, 벽 방향(0 = Ty 따라, 1 = Tx 따라), 종류(0 틈·1 창)].
    # 낮은 틈은 위에서 내려다보면 벽 너머가 안 보여(두께 0.6 이 시선으로 0.35 내려감) 바깥 면 바로 안쪽에, 창은 쇠막대 뒤(안쪽 면)에 둔다
    for (a, b, z0, z1, kind) in [h + (0,) for h in holes] + [(w - WINDOW_W / 2, w + WINDOW_W / 2, wz0, wz1, 1) for w in wins]:
        d = FRONT_IN + 0.05 if kind else FRONT_OUT - 0.08
        p = u * ((a + b) / 2) + n * d
        LEAKS.append((round(p.x, 3), round(-p.y, 3), round((z0 + z1) / 2, 3), round(b - a, 3), round(z1 - z0, 3), 0 if along_y else 1, kind))
    for t in torches:   # 방 쪽(벽 안쪽 면 FRONT_IN)에서 방으로 나오게
        face = u * t + n * FRONT_IN
        if not ROYAL or abs(t-GATE_AT) > 3: torch(face.x, face.y, -n, lift=FRONT_TORCH_LIFT)
    bars = bmesh.new()
    for w in wins:   # 창살: 두께 가운데 쇠막대 셋(위아래 돌에 박힘)
        for j in (-1, 0, 1):
            c = u * (w + j * WINDOW_W / 4) + n * ((FRONT_IN + FRONT_OUT) / 2)
            r = bmesh.ops.create_cone(bars, cap_ends=True, segments=6, radius1=0.028, radius2=0.028, depth=wz1 - wz0 + 0.06)
            for v in r['verts']: v.co += Vector((c.x + rnd.uniform(-0.01, 0.01), c.y + rnd.uniform(-0.01, 0.01), (wz0 + wz1) / 2))
    if bars.verts:
        uvl = bars.loops.layers.uv.verify(); face_uv(bars, bars.faces, uvl, 0.8, (rnd.random(), rnd.random()), long_axis=2)
        mesh_obj(f'front_{tag}bars', bars, IRON)
    else: bars.free()

LEAKS = []
_main_rnd, rnd = rnd, random.Random(f"front:{mdef['id']}:{MIRROR}")   # 앞벽은 따로 정한 난수(방마다 다름) — 앞벽을 고쳐도 다른 조각 배치가 바뀌지 않게
TORCH = {k: bmesh.new() for k in ('wood', 'iron')}   # 뒤 벽 횃불 메시는 이미 만들어 비웠다 — 앞벽 횃불은 새로
front_wall('r', True)
front_wall('l', False)
for k, m in (('wood', WOOD), ('iron', IRON)):
    b = TORCH[k]
    if k == 'wood': uvl = b.loops.layers.uv.verify(); face_uv(b, b.faces, uvl, 0.6, long_axis=2)
    if b.verts: mesh_obj(f'torch_front_{k}', b, m)
    else: b.free()
rnd = _main_rnd

# ── 놓인 조각(맵 데이터 layout.place — at·line(양 끝 포함)·grid(원점 + 행)) ──
# 기둥·석관은 모양을 짓고, 벽·창살·문 조각은 그 조각 칸(하위 칸 2×2) 안의 막힌 하위 칸(arena.json cells)만 덮는다 — 보이는 벽 = 못 가는 칸.
# 어느 조각에도 안 걸린 막힌 칸(바깥 벽 줄·앞 턱 밖)은 돌덩이로 채운다. 거울판(--mirror)은 좌표 tx↔ty 와 조각 방향 _h↔_v 를 바꾼다(게임 MapMirror 와 같은 규칙).
def flip_piece(n):
    if n == 'door_closed': return 'door_closed_v'
    if n == 'door_closed_v': return 'door_closed'
    if n.endswith('_h'): return n[:-2] + '_v'
    if n.endswith('_v'): return n[:-2] + '_h'
    return n

def expand_places(layout):
    out = []
    for p in layout.get('place', []):
        if 'grid' in p:
            ox, oy = p['origin']
            for r, row in enumerate(p['grid']):
                for c, tok in enumerate(row.split()):
                    if tok != '.': out.append((tok, ox + c, oy + r))
            continue
        pts = [tuple(q) for q in p.get('at', [])]
        if 'line' in p:
            (x0, y0), (x1, y1) = p['line'][0], p['line'][-1]
            n = max(abs(x1 - x0), abs(y1 - y0), 1)
            pts += [(x0 + (x1 - x0) * i // n, y0 + (y1 - y0) * i // n) for i in range(n + 1)]
        out += [(p['piece'], mx, my) for (mx, my) in pts]
    if MIRROR: out = [(flip_piece(n), my, mx) for (n, mx, my) in out]
    return out

_blk = [0]
def chunk_bm(bm, uvl, x, y, s, flat=0.6, sink=0.3):
    """떨어진 돌 하나(x, y 는 Blender 좌표): 모서리 깎고 이 빠진 납작한 돌을 기울여 바닥에 조금 묻는다. 20면체 부스러기는 검은 보석처럼 보였다(2026-11-24)."""
    sx, sy, sz = s * rnd.uniform(0.75, 1.3), s * rnd.uniform(0.6, 1.05), s * rnd.uniform(0.35, flat)
    verts = worn_brick(bm, uvl, (-sx / 2, -sy / 2, -sz / 2), (sx / 2, sy / 2, sz / 2), 0, chip=s * 0.22, bevel=s * 0.12, dent=0.8, loose=True)
    rot = Euler((rnd.uniform(-0.3, 0.3), rnd.uniform(-0.3, 0.3), rnd.uniform(0, 6.28))).to_matrix()
    for v in verts:
        if v.is_valid: v.co = rot @ v.co + Vector((x, y, sz * (0.5 - sink)))

def brick_bm(bm, uvl, x, y, z, ang, tilt=0.25, k=1.0):
    """벽돌 하나(벽 돌과 같은 모양·질감, 조금 작게): z = 밑면 높이, ang = 바닥 방향 회전, tilt = 기울기 한도(라디안)."""
    sx, sy, sz = rnd.uniform(0.3, 0.5) * k, rnd.uniform(0.17, 0.26) * k, rnd.uniform(0.12, 0.2) * k
    verts = worn_brick(bm, uvl, (-sx / 2, -sy / 2, -sz / 2), (sx / 2, sy / 2, sz / 2), 0, chip=0.025, bevel=0.02, dent=0.35, loose=True)
    rot = Euler((rnd.uniform(-tilt, tilt), rnd.uniform(-tilt, tilt), ang)).to_matrix()
    for v in verts:
        if v.is_valid: v.co = rot @ v.co + Vector((x, y, z + sz * 0.4))

def brick_pile(bm, uvl, cx, cy, n, rx, ry, h):
    """벽돌 더미(2026-11-24 "부서진 벽·벽돌 더미"): (cx, cy) 둘레 타원(rx, ry)에 무덤처럼 쌓는다 — 가운데일수록 높고(h), 바깥은 흩어져 눕는다."""
    for _ in range(n):
        a = rnd.uniform(0, 6.283); r = math.sqrt(rnd.random())
        x, y = cx + math.cos(a) * rx * r, cy + math.sin(a) * ry * r
        top = h * (1 - r * r)
        brick_bm(bm, uvl, x, y, max(0.0, top * rnd.uniform(0.55, 1.0) - 0.06), rnd.uniform(0, 6.283), tilt=0.15 + 0.5 * (1 - r))
    for _ in range(max(1, n // 6)):   # 덩어리째 떨어진 큰 돌 몇
        a = rnd.uniform(0, 6.283); r = math.sqrt(rnd.random()) * 0.8
        chunk_bm(bm, uvl, cx + math.cos(a) * rx * r, cy + math.sin(a) * ry * r, rnd.uniform(0.3, 0.45), flat=0.7, sink=0.2)

# ── 안쪽 벽 마감: 깨진 윗면·모서리돌·돌림띠·문 아치 ──
# 카메라는 고정이라 +tx·+ty 쪽 면만 보인다. 돌림띠와 문 아치는 그 면에만 둔다.
def apart(key, build):
    """마감은 따로 정한 난수로 짓는다. 방 난수의 차례가 그대로라 횃불·잔해·소품 자리가 움직이지 않는다."""
    global rnd
    main, rnd = rnd, random.Random(f"{key}:{mdef['id']}:{MIRROR}")
    try: build()
    finally: rnd = main

def rough_stone(bm, uvl, x, y, z, s):
    """겉돌 사이를 채운 잡석 하나. 아무 쪽으로나 눕는다."""
    half = [s*rnd.uniform(.38,.62), s*rnd.uniform(.32,.5), s*rnd.uniform(.24,.38)]
    verts = stone_bm(bm, uvl, [-h for h in half], half, chip=s*.2, bevel=s*.16, dent=.4)
    rot = Euler((rnd.uniform(-.5,.5), rnd.uniform(-.5,.5), rnd.uniform(0,6.28))).to_matrix()
    for v in verts:
        if v.is_valid: v.co = rot @ v.co + Vector((x,y,z))

def broken_top(bm, uvl, fill, fill_uv, blocks):
    """맨 윗줄 통돌을 양쪽 겉돌과 속을 채운 잡석으로 바꾼다. 겉돌은 높이가 다르고 가끔 빠져 윗선이 고르지 않다."""
    for lo, hi, along in blocks:
        across = 1-along
        gone = rnd.choice((0,1)) if rnd.random() < .26 else None
        for side in (0,1):
            if side == gone: continue
            a, b = list(lo), list(hi)
            deep = rnd.uniform(.23,.33)
            if side: a[across] = hi[across]-deep
            else: b[across] = lo[across]+deep
            b[2] -= rnd.uniform(0,.12)
            worn_brick(bm, uvl, a, b, along, chip=.03, bevel=.03, dent=.4)
        core_top(fill, fill_uv, lo, hi, along, gone)
        for _ in range(max(2, round((hi[along]-lo[along])*9))):
            p = [0,0]
            p[along] = rnd.uniform(lo[along]+.06, hi[along]-.06)
            p[across] = rnd.uniform(lo[across]+.26, hi[across]-.26)
            s = rnd.uniform(.17,.34)
            rough_stone(fill, fill_uv, *p, core_height(p[0],p[1],hi[2])+s*.05, s)

def core_height(x, y, top):
    """석회로 굳은 속의 윗면. 방 좌표의 잡음이라 이웃한 돌 자리와 이어진다."""
    return top-.075 + .075*noise((x*2.3,y*2.3,top)) + .03*noise((x*7,y*7,4))

def core_top(bm, uvl, lo, hi, along, gone):
    """겉돌 사이를 메운 석회 속. 겉돌이 빠진 쪽은 비스듬히 깎여 내려간다."""
    across = 1-along
    nu, nv = max(3, round((hi[along]-lo[along])/.085)), 11
    rows = []
    for i in range(nu+1):
        row = []
        for j in range(nv+1):
            p = [0,0,0]
            p[along] = lo[along]+(hi[along]-lo[along])*i/nu
            t = j/nv
            p[across] = lo[across]+.05+(hi[across]-lo[across]-.1)*t
            z = core_height(p[0],p[1],hi[2])
            if gone is not None:
                out = max(0, 1-(t if gone == 0 else 1-t)/.36)
                z -= out*(.16+.1*noise((p[0]*4,p[1]*4,8)))
            p[2] = max(lo[2]+.02, z)
            row.append(bm.verts.new(p))
        rows.append(row)
    faces = [bm.faces.new((rows[i][j],rows[i+1][j],rows[i+1][j+1],rows[i][j+1])) for i in range(nu) for j in range(nv)]
    edge = [r[0] for r in rows] + rows[-1][1:] + [r[-1] for r in rows[-2::-1]] + rows[0][-2:0:-1]
    foot = [bm.verts.new((v.co.x,v.co.y,lo[2])) for v in edge]
    faces += [bm.faces.new((edge[i-1],edge[i],foot[i],foot[i-1])) for i in range(len(edge))]
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    bm.normal_update()
    if faces[0].normal.z < 0: bmesh.ops.reverse_faces(bm, faces=faces)
    for f in faces[:nu*nv]: f.smooth = True
    face_uv(bm, faces, uvl, 1.5)

def quoins(bm, uvl, c, d, top, whole, shut):
    """벽 끝 모서리돌: 긴 돌과 짧은 돌을 번갈아 쌓고, 성한 기둥에는 머리돌을 얹는다. c = 끝 칸, d = 벽이 끝나는 쪽, shut = 문에 닿은 끝."""
    along = 0 if d[0] else 1
    way = d[0] if along == 0 else -d[1]
    at = c[0] if along == 0 else -c[1]
    mid = -c[1] if along == 0 else c[0]
    end = at + way*(.5 if shut else .555)
    def block(length, wide, z0, z1, chip=.02, dent=.2, past=0):
        lo, hi = [0,0,z0], [0,0,z1]
        lo[along], hi[along] = sorted((end+way*past, end-way*length))
        lo[1-along], hi[1-along] = mid-wide, mid+wide
        worn_brick(bm, uvl, lo, hi, 1-along, chip=chip, bevel=.024, dent=dent)
    z = 0
    i = rnd.randrange(2)
    while z < top-.05:
        h = min(rnd.uniform(.27,.36), top-z)
        if top-z-h < .16: h = top-z
        block(.46 if i%2 else .29, .565, z+.008, z+h-.008)
        z += h; i += 1
    if not whole: return
    over = 0 if shut else .05
    block(.52, .625, top, top+.09, chip=.012, dent=.1, past=over)
    # 물이 흘러내리게 네 쪽을 깎은 머리돌
    r = bmesh.ops.create_cone(bm, cap_ends=True, segments=4, radius1=.70, radius2=.30, depth=.2)
    mid_along = end-way*.24
    for v in r['verts']:
        q = Euler((0,0,math.pi/4)).to_matrix() @ v.co
        p = [0,0,top+.18+q.z]
        p[along] = mid_along+q.x*.52; p[1-along] = mid+q.y*1.16
        v.co = Vector(p)
    faces = list({f for v in r['verts'] for f in v.link_faces})
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    face_uv(bm, faces, uvl, 2.4, (rnd.random(), rnd.random()))
    bmesh.ops.bevel(bm, geom=list({e for f in faces for e in f.edges}), offset=.022, segments=2, affect='EDGES', profile=.5)

def ledge_course(bm, uvl, cells, taken, z0, z1, out):
    """보이는 두 면을 따라 도는 돌림띠. 군데군데 떨어져 나갔다."""
    for dx, dy in ((1,0),(0,1)):
        along = 1 if dx else 0
        side = [c for c in cells if (c[0]+dx,c[1]+dy) not in taken]
        for c in side:
            s = -c[1] if along else c[0]
            cut = rnd.uniform(-.12,.12)
            for a, b in ((s-.5, s+cut), (s+cut, s+.5)):
                if rnd.random() < .13: continue
                lo, hi = [0,0,z0], [0,0,z1-rnd.uniform(0,.012)]
                lo[along], hi[along] = a+.006, b-.006
                face = c[0]+.5 if dx else -c[1]-.5
                push = out+rnd.uniform(-.01,.008)
                lo[1-along], hi[1-along] = (face-.08, face+push) if dx else (face-push, face+.08)
                worn_brick(bm, uvl, lo, hi, along, chip=.014, bevel=.02, dent=.22)

def finish_wall(bm, uvl, name, comp, keep, courses, blocks):
    cs = set(comp)
    fill = bmesh.new(); fill_uv = fill.loops.layers.uv.verify()
    broken_top(bm, uvl, fill, fill_uv, blocks)
    mesh_obj(name+'_fill', fill, RUBBLE)
    trim = bmesh.new(); trim_uv = trim.loops.layers.uv.verify()
    ledge_course(trim, trim_uv, comp, cs, 0, .2, .075)
    ledge_course(trim, trim_uv, [c for c in comp if courses[keep[c]-1][1] > 2.1], cs, 1.74, 1.85, .06)
    for c in comp:
        near = [(dx,dy) for dx,dy in ((1,0),(-1,0),(0,1),(0,-1)) if (c[0]+dx,c[1]+dy) in cs]
        if len(near) != 1: continue
        d = (-near[0][0], -near[0][1])
        beyond = (c[0]+d[0], c[1]+d[1])
        if min(beyond) < 1 or ledge(*beyond): continue
        whole = keep[c] >= len(courses)-1
        quoins(trim, trim_uv, c, d, courses[-1][1] if whole else courses[keep[c]-1][1]-.04, whole, beyond in blocked)
    mesh_obj(name+'_trim', trim, TRIM)

def cut_block(bm, uvl, pts, place, chip=.008):
    """(가로, 높이) 다각형을 두께만큼 밀어낸 돌 하나."""
    work = bmesh.new()
    rings = [[work.verts.new(place(u,z,k)) for u,z in pts] for k in (0,1)]
    for ring in rings: work.faces.new(ring)
    a, b = rings
    for i in range(len(pts)): work.faces.new((a[i-1],a[i],b[i],b[i-1]))
    bmesh.ops.recalc_face_normals(work, faces=work.faces[:])
    bmesh.ops.bevel(work, geom=work.edges[:], offset=.014, segments=2, profile=.5, affect='EDGES', clamp_overlap=True)
    phase = Vector((rnd.uniform(0,40), rnd.uniform(0,40), 3))
    points = {v: bm.verts.new(v.co + Vector((noise(v.co*5+phase), noise(v.co.yzx*5+phase), noise(v.co.zxy*5+phase)))*chip) for v in work.verts}
    faces = []
    for f in work.faces:
        g = bm.faces.new([points[v] for v in f.verts]); g.smooth = True; g.normal_update(); faces.append(g)
    work.free()
    off = (rnd.random(), rnd.random())
    for f in faces:
        ax = max(range(3), key=lambda i: abs(f.normal[i]))
        p, q = [i for i in range(3) if i != ax]
        for lp in f.loops: lp[uvl].uv = (lp.vert.co[p]/2.4+off[0], lp.vert.co[q]/2.4+off[1])

def door_arch(a0, a1, mid, along_y, th):
    """나무문 앞면을 감싼 뾰족 아치. 상인방 아래에 들어가 문의 전체 높이는 그대로다."""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    c, half = (a0+a1)/2, (a1-a0)/2
    way = 1 if along_y else -1
    foot, head, band = 1.22, 2.2, .17
    hw = half-.15
    rise = head-foot
    R = (hw*hw+rise*rise)/(2*hw)
    end = math.asin(rise/R)
    def place(near, far):
        def at(u, z, k):
            n = mid+way*(far if k else near)
            return Vector((n,c+u,z)) if along_y else Vector((c+u,n,z))
        return at
    ring, wall = place(th+.005, th+.2), place(th+.005, th+.145)
    def arc(r, a): return hw-R+r*math.cos(a), foot+r*math.sin(a)
    n = 5 if hw > .5 else 4
    for side in (-1,1):
        z = 0; i = rnd.randrange(2)
        while z < foot-.01:
            h = min(rnd.uniform(.26,.36), foot-z)
            if foot-z-h < .14: h = foot-z
            inner = hw-(.05 if i%2 else 0)
            cut_block(bm, uvl, [(side*inner,z+.005),(side*half,z+.005),(side*half,z+h-.005),(side*inner,z+h-.005)], ring)
            z += h; i += 1
        for i in range(n):
            t0, t1 = end*i/n+.006, end*(i+1)/n-.006
            inside = [arc(R,t0), arc(R,(t0+t1)/2), arc(R,t1)]
            outside = [arc(R+band,t1), arc(R+band,(t0+t1)/2), arc(R+band,t0)]
            pts = [(max(0,min(half,u)), min(2.36,z)) for u,z in inside+outside]
            cut_block(bm, uvl, [(side*u,z) for u,z in pts], ring)
        # 아치와 상인방 사이를 메운 돌. 바깥 호를 따라 아랫변을 깎는다.
        def under(u):
            reach = R+band
            x = u-(hw-R)
            return foot+math.sqrt(max(0,reach*reach-x*x)) if x < reach else foot
        slices = 3 if hw > .5 else 2
        for i in range(slices):
            u0, u1 = half*i/slices+.005, half*(i+1)/slices-.005
            low = [under(u0), under((u0+u1)/2), under(u1)]
            if 2.36-min(low) < .06: continue
            pts = [(u0,min(2.34,low[0]-.01)),((u0+u1)/2,min(2.34,low[1]-.01)),(u1,min(2.34,low[2]-.01)),(u1,2.37),(u0,2.37)]
            cut_block(bm, uvl, [(side*u,z) for u,z in pts], wall)
    key = place(th+.005, th+.235)
    cut_block(bm, uvl, [(-.075,head-.09),(.075,head-.09),(.12,2.4),(-.12,2.4)], key)
    mesh_obj(f'doorarch{round(a0)}_{round(mid)}', bm, TRIM)

wall_heights = {}
def build_walls(cells):
    """안쪽 벽(2026-11-24 "구조물 디테일이 아직도 이상함" — 칸마다 따로 쌓은 판이 상자 더미처럼 보임): 이어진 막힌 칸 덩어리를 벽 하나로 짓는다."""
    cells = set(cells); seen = set()
    for start in sorted(cells):
        if start in seen: continue
        comp = []; stack = [start]; seen.add(start)
        while stack:
            c = stack.pop(); comp.append(c)
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nb = (c[0] + dx, c[1] + dy)
                if nb in cells and nb not in seen: seen.add(nb); stack.append(nb)
        wall_block(comp)

def wall_block(comp):
    """벽 덩어리 하나: 줄(높이)은 덩어리가 같이 쓰고, 돌은 긴 쪽 축을 따라 칸 경계를 넘어 엇갈려 이어진다(줄마다 이음 자리가 다름).
    돌 앞면은 거의 고르게(가끔 빠지거나 튀어나온 돌), 돌 사이 틈으로 어두운 속(MORTAR)이 보여 줄눈이 된다.
    무너짐은 긴 축을 따라 걷는 값(0~3 줄)이라 윗선이 계단처럼 이어져 내려간다. 밑에는 떨어진 돌."""
    _blk[0] += 1; name = f'blk{_blk[0]}'
    xs = [c[0] for c in comp]; ys = [c[1] for c in comp]
    main_x = (max(xs) - min(xs)) >= (max(ys) - min(ys))
    cs = set(comp)
    def nb_x(c): return (c[0] - 1, c[1]) in cs or (c[0] + 1, c[1]) in cs
    def nb_y(c): return (c[0], c[1] - 1) in cs or (c[0], c[1] + 1) in cs
    # 칸마다 줄을 이을 축: 그 축 이웃이 있는 쪽(둘 다면 덩어리의 긴 축) — L 자 모서리의 짧은 팔도 제 방향으로 돌이 이어진다
    xcells = [c for c in comp if (nb_x(c) and (main_x or not nb_y(c))) or not (nb_x(c) or nb_y(c))]
    ycells = [c for c in comp if c not in set(xcells)]
    courses = []; z = 0.0
    while z < 2.7 - 0.05:
        h = min(rnd.uniform(0.3, 0.42), 2.7 - z)
        if 2.7 - (z + h) < 0.2: h = 2.7 - z
        courses.append((z, z + h)); z += h
    nc = len(courses)
    def mal(c): return c[0] if main_x else c[1]
    drop = {}; d = rnd.choice((0, 0, 1))
    for a in range(min(map(mal, comp)), max(map(mal, comp)) + 1):
        d = max(0, min(3, d + rnd.choice((-1, 0, 0, 0, 1)))); drop[a] = d
    keep = {c: max(2, nc - drop[mal(c)]) for c in comp}
    # 무너진 자리(2026-11-24 "부서진 벽도 있으면"): 긴 축 3칸 이상 덩어리의 절반쯤에 1~2칸을 한 줄만 남기고, 양옆은 반 높이로 V 자처럼 — 막힘은 그대로(낮아도 못 지나감)
    al_all = sorted(set(map(mal, comp))); breach = []
    if len(al_all) >= 3 and rnd.random() < 0.55:
        i = rnd.randrange(1, len(al_all) - 1); br = al_all[i:i + rnd.choice((1, 1, 2))]
        for c in comp:
            dist = min(abs(mal(c) - b) for b in br)
            if dist == 0: keep[c] = 1; breach.append(c)
            elif dist == 1: keep[c] = min(keep[c], max(2, nc // 2 + rnd.randint(-1, 0)))
    g = 0.02
    crest = []   # 맨 윗줄 돌(마감에서 겉돌과 잡석으로 바꾼다)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    for along_x, group in ((True, xcells), (False, ycells)):
        def al(c): return c[0] if along_x else c[1]
        def cr(c): return c[1] if along_x else c[0]
        def put(a0, a1, k, z0, z1, out0, out1, top_cut, last):
            # a0..a1 잇는 축(하위 칸 좌표), k = 다른 축 칸, z0..z1 높이 → Blender 상자
            c0, c1 = k - 0.5 + g / 2 - out0, k + 0.5 - g / 2 + out1
            if along_x: lo, hi = (a0, -c1, z0), (a1, -c0, z1 - top_cut)
            else: lo, hi = (c0, -a1, z0), (c1, -a0, z1 - top_cut)
            verts = worn_brick(bm, uvl, lo, hi, 0 if along_x else 1, chip=.024, bevel=.026, dent=.12)
            if last:
                bmesh.ops.delete(bm, geom=list(verts), context='VERTS')
                crest.append((lo, hi, 0 if along_x else 1))
        rows = {}
        for c in group: rows.setdefault(cr(c), []).append(c)
        for k, row in rows.items():
            byal = {al(c): c for c in row}
            for ci, (z0, z1) in enumerate(courses):
                alive = sorted(a for a, c in byal.items() if keep[c] > ci)
                runs = []
                for a in alive:
                    if runs and a == runs[-1][1] + 1: runs[-1][1] = a
                    else: runs.append([a, a])
                for (r0, r1) in runs:
                    s0, s1 = r0 - 0.5, r1 + 0.5
                    sa = s0 + (rnd.uniform(0.2, 0.4) if ci % 2 else 0.0)
                    if sa > s0: put(s0 + g / 2, sa - g / 2, k, z0 + g / 2, z1 - g / 2, rnd.uniform(-0.01, 0.015), rnd.uniform(-0.01, 0.015), 0.0, keep[byal[r0]] == ci + 1)
                    while sa < s1 - 0.01:
                        sb = min(s1, sa + rnd.uniform(0.45, 0.85))
                        if s1 - sb < 0.22: sb = s1
                        out0 = rnd.uniform(-0.012, 0.016); out1 = rnd.uniform(-0.012, 0.016)
                        q = rnd.random()
                        if q < 0.03: out0 = out1 = -0.05            # 빠진 돌(앞면이 움푹)
                        elif q < 0.07: out0 = out1 = 0.04           # 튀어나온 돌
                        last = any(keep[byal[a]] == ci + 1 for a in range(math.floor(sa + 0.5 + 1e-6), math.ceil(sb - 0.5 - 1e-6) + 1) if a in byal)
                        put(sa + g / 2, sb - g / 2, k, z0 + g / 2, z1 - g / 2, out0, out1, rnd.uniform(0.0, 0.06) if last else 0.0, last)
                        sa = sb
    apart(name, lambda: finish_wall(bm, uvl, name, comp, keep, courses, crest))
    mesh_obj(name, bm, WALL)
    # 속(줄눈으로 보이는 어두운 덩어리): 칸마다 돌 윗면 조금 아래까지
    bm = bmesh.new()
    for c in comp:
        top = courses[keep[c] - 1][1] - 0.1   # 무너진 윗줄 돌은 0.06 까지 낮춘다 — 그보다 아래
        wall_heights[c] = top
        deep = max(0.04, top - 0.27)   # 석회 속(core_top)의 가장 낮은 곳보다 아래
        r = bmesh.ops.create_cube(bm, size=1.0)
        for v in r['verts']: v.co = Vector((c[0] + v.co.x * 0.78, -c[1] + v.co.y * 0.78, deep / 2 + v.co.z * deep))   # 빠진 돌(앞면 0.05 들어감)보다 안쪽
    mesh_obj(name + '_core', bm, MORTAR)
    # 벽 밑 떨어진 돌: 막히지 않은 옆 칸 쪽으로, 무너진 칸일수록 많이
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    for (tx, ty) in comp:
        if rnd.random() > 0.25 + 0.2 * (nc - keep[(tx, ty)]): continue
        nb = [(tx + dx, ty + dy) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)) if (tx + dx, ty + dy) not in blocked and not ledge(tx + dx, ty + dy)]
        if not nb: continue
        ox, oy = rnd.choice(nb)
        for _ in range(rnd.randint(2, 5)):
            px = tx + (ox - tx) * rnd.uniform(0.55, 0.85) + rnd.uniform(-0.4, 0.4); py = ty + (oy - ty) * rnd.uniform(0.55, 0.85) + rnd.uniform(-0.4, 0.4)
            chunk_bm(bm, uvl, px, -py, rnd.uniform(0.08, 0.22) if rnd.random() < 0.8 else rnd.uniform(0.28, 0.4))
    # 무너진 자리 앞뒤로 쏟아진 벽돌 더미(막히지 않은 옆 칸 쪽)
    for (tx, ty) in breach:
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nx, ny = tx + dx, ty + dy
            if (nx, ny) in blocked or ledge(nx, ny) or nx < 1 or ny < 1: continue
            brick_pile(bm, uvl, tx + dx * 0.75, -(ty + dy * 0.75), rnd.randint(14, 22), 0.55 if dx else 0.45, 0.45 if dx else 0.55, 0.42)
    if bm.verts: mesh_obj(name + '_fall', bm, RUBBLE)
    else: bm.free()

def grate(cells, along_y):
    """쇠창살(녹슨 쇠): 0.22 간격 쇠막대(위 반쪽이 조금씩 기울고 가끔 부러져 없음) + 위·가운데·아래 가로대, 밑 돌 문턱·위 돌 상인방."""
    if not cells: return
    xs = [c[0] for c in cells]; ys = [-c[1] for c in cells]
    a0, a1 = (min(ys) - 0.5, max(ys) + 0.5) if along_y else (min(xs) - 0.5, max(xs) + 0.5)
    cx, cy = sum(xs) / len(xs), sum(ys) / len(ys)
    def at(t, z, dx=0.0, dy=0.0): return Vector((cx + dx if along_y else t + dx, t + dy if along_y else cy + dy, z))
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    t = a0 + 0.11
    while t < a1 - 0.05:
        r = bmesh.ops.create_cone(bm, cap_ends=True, segments=6, radius1=0.035, radius2=0.035, depth=1.1)
        for v in r['verts']: v.co += at(t, 0.65)
        if rnd.random() > 0.07:
            lx, ly = rnd.uniform(-0.03, 0.03), rnd.uniform(-0.03, 0.03)
            r = bmesh.ops.create_cone(bm, cap_ends=True, segments=6, radius1=0.035, radius2=0.033, depth=1.12)
            for v in r['verts']:
                k = (v.co.z + 0.56) / 1.12
                v.co = at(t, 1.76 + v.co.z, lx * k, ly * k) + Vector((v.co.x, v.co.y, 0))
        t += 0.22
    for z in (0.16, 1.2, 2.24):
        lo = at(a0, z - 0.04, -0.05, -0.05) if along_y else at(a0, z - 0.04, 0, -0.05)
        hi = at(a1, z + 0.04, 0.05, 0.05) if along_y else at(a1, z + 0.04, 0, 0.05)
        stone_bm(bm, uvl, (min(lo.x, hi.x), min(lo.y, hi.y), lo.z), (max(lo.x, hi.x), max(lo.y, hi.y), hi.z), chip=0.004, bevel=0.01, dent=0.0)
    face_uv(bm, bm.faces, uvl, 0.8, (rnd.random(), rnd.random()), long_axis=2)
    mesh_obj(f'grate{int(cx)}_{int(cy)}', bm, IRON)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    for (z0, z1) in ((0.0, 0.1), (2.3, 2.62)):
        lo = at(a0, z0, -0.16, -0.16) if along_y else at(a0, z0, 0, -0.16)
        hi = at(a1, z1, 0.16, 0.16) if along_y else at(a1, z1, 0, 0.16)
        stone_bm(bm, uvl, (min(lo.x, hi.x), min(lo.y, hi.y), z0), (max(lo.x, hi.x), max(lo.y, hi.y), z1), chip=0.04, bevel=0.03)
    mesh_obj(f'gratestone{int(cx)}_{int(cy)}', bm, TRIM)

def door(cells, along_y):
    """닫힌 나무문(2026-11-24 "골판지 같음"): 세로 널빤지(폭·높이·앞뒤가 조금씩 다름, 결은 세로) + 쇠 띠 둘·징·고리 손잡이(양면), 위 돌 상인방."""
    if not cells: return
    xs = [c[0] for c in cells]; ys = [-c[1] for c in cells]
    wa, na = (1, 0) if along_y else (0, 1)          # 문 폭 축 · 두께 축(Blender 축 번호)
    a0 = (min(ys) if along_y else min(xs)) - 0.5; a1 = (max(ys) if along_y else max(xs)) + 0.5
    mid = sum(xs) / len(xs) if along_y else sum(ys) / len(ys)
    th = 0.12
    def span(w0, w1, n0, n1, z0, z1):
        lo = [0.0, 0.0, z0]; hi = [0.0, 0.0, z1]; lo[wa], hi[wa] = w0, w1; lo[na], hi[na] = n0, n1; return tuple(lo), tuple(hi)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    t = a0
    while t < a1 - 0.05:
        w = min(rnd.uniform(0.22, 0.32), a1 - t)
        if a1 - (t + w) < 0.12: w = a1 - t
        d = rnd.uniform(-0.012, 0.012)
        lo, hi = span(t + 0.006, t + w - 0.006, mid - th + d, mid + th + d, 0.0, 2.36 - rnd.uniform(0, 0.07))
        plank_bm(bm, uvl, lo, hi, 2, wa)
        t += w
    mesh_obj(f'door{min(xs)}_{min(ys)}', bm, WOOD)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    for z in (0.42, 1.82):
        lo, hi = span(a0 + 0.04, a1 - 0.04, mid - th - 0.03, mid + th + 0.03, z, z + 0.09)
        stone_bm(bm, uvl, lo, hi, chip=0.004, bevel=0.01, dent=0.0)
        s = a0 + 0.12
        while s < a1 - 0.08:
            for sd in (-1, 1):
                r = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.026)
                c = [0.0, 0.0, z + 0.045]; c[wa] = s; c[na] = mid + sd * (th + 0.032)
                for v in r['verts']: v.co += Vector(c)
            s += 0.2
    for sd in (-1, 1):
        c = [0.0, 0.0, 1.12]; c[wa] = a1 - 0.32; c[na] = mid + sd * (th + 0.03)
        ring_bm(bm, c, wa, na)
    face_uv(bm, bm.faces, uvl, 0.8, (rnd.random(), rnd.random()))
    mesh_obj(f'doorband{min(xs)}_{min(ys)}', bm, IRON)
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    lo, hi = span(a0, a1, mid - th - 0.14, mid + th + 0.14, 2.36, 2.68)
    stone_bm(bm, uvl, lo, hi, chip=0.04, bevel=0.03)
    mesh_obj(f'doorlintel{min(xs)}_{min(ys)}', bm, TRIM)
    apart(f'arch{min(xs)}_{min(ys)}', lambda: door_arch(a0, a1, mid, along_y, th))

def open_spot(x, y, offs):
    """(x, y) 둘레 후보 중 막히지 않은 바닥 칸 자리."""
    out = []
    for dx, dy in offs:
        px, py = x + dx, y + dy; c = (round(px), round(-py))
        if c not in blocked and not ledge(*c) and c[0] > 0 and c[1] > 0: out.append((px, py))
    return out

def broken_pillar(tx, ty):
    """조각 원형에 방마다 기울기와 높이를 다르게 준다. 이전 돌 배치와 같은 만큼만 방 난수를 소비한다."""
    x, y = tx, -ty
    def old_slab():
        # 받침과 머리돌의 모따기 정점 24개, 파손 판정, UV 시작점.
        for _ in range(24*3): rnd.random()
        if rnd.random() < .3:
            rnd.randrange(24)
            rnd.random()
        rnd.random()
        rnd.random()

    def old_drum(last, dent):
        # 옛 8각 돌의 양쪽 테두리와 맨 위 파단면의 중앙점.
        for _ in range(2*16 + (2+9+2 if last else 0)): rnd.random()
        if rnd.random() < dent:
            rnd.randrange(16)
            rnd.random()

    top = rnd.uniform(1.3,1.8)
    old_slab()
    old_slab()
    z = .3
    while z < top-.03:
        z += rnd.uniform(.28,.42)
        if top-z < .15: z = top
        rnd.random()
        rnd.random()
        angle = rnd.uniform(0,.8)
        old_drum(z == top, .5)
    carving('stump', (x,y,0), (1,1,top/1.55), rot=(0,0,angle-.7))
    spots = open_spot(x, y, [(1.15, -0.2), (0.3, -1.15), (-1.1, -0.35), (1.0, 0.75), (-0.4, 1.1), (1.2, -1.1), (-1.1, -1.0)])
    for i,(px,py) in enumerate(spots[:2]):
        ang, length = rnd.uniform(0,math.pi), rnd.uniform(.32,.42)
        radius = rnd.uniform(.94,1)
        old_drum(False,.7)
        roll = rnd.random()*math.tau
        rnd.random()
        carving('splinter', (px,py,.285), (radius,radius,length/.41), (math.pi/2,roll,ang+(i+.5)*math.pi))
    if len(spots) > 2:
        px, py = spots[2]
        old_slab()
        old_slab()
        carving('fallen_cap', (px,py,.105), rot=(rnd.uniform(.25,.4),rnd.uniform(-.15,.15),rnd.uniform(0,6.28)))
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    for (px, py) in spots[:3]:
        for k in range(5):
            chunk_bm(bm, uvl, px + rnd.uniform(-0.6, 0.6), py + rnd.uniform(-0.6, 0.6), rnd.uniform(0.1, 0.3))
    if bm.verts: mesh_obj(f'blkp{tx}{ty}', bm, RUBBLE)
    else: bm.free()

def sarcophagus(tx, ty):
    """석관(2026-11-24 "그냥 상자"): 받침 + 몸통 + 위아래 몰딩 + 옆면 세로 띠, 조금 밀려 비뚤어진 박공 뚜껑(틈 속은 검게),
    바닥에 떨어진 뚜껑 조각, 아래 칸에 돌 단지(돌림 모양). 막힌 세 칸(tx,ty)(tx+1,ty)(tx,ty+1) 안."""
    x0, x1, y0, y1 = tx - 0.42, tx + 1.42, -ty - 0.4, -ty + 0.4
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    stone_bm(bm, uvl, (x0 - 0.03, y0 - 0.03, 0.0), (x1 + 0.03, y1 + 0.03, 0.1), chip=0.03, bevel=0.025)
    stone_bm(bm, uvl, (x0 + 0.02, y0 + 0.02, 0.1), (x1 - 0.02, y1 - 0.02, 0.17), chip=0.015, bevel=0.02, dent=0.5)
    stone_bm(bm, uvl, (x0 + 0.06, y0 + 0.06, 0.17), (x1 - 0.06, y1 - 0.06, 0.49), chip=0.015, bevel=0.015, dent=0.0)
    stone_bm(bm, uvl, (x0 + 0.01, y0 + 0.01, 0.49), (x1 - 0.01, y1 - 0.01, 0.57), chip=0.015, bevel=0.02, dent=0.6)
    for i in range(6):
        px = x0 + 0.1 + (x1 - x0 - 0.2) * i / 5
        for (ya, yb) in ((y0 + 0.03, y0 + 0.07), (y1 - 0.07, y1 - 0.03)):
            stone_bm(bm, uvl, (px - 0.035, ya, 0.17), (px + 0.035, yb, 0.49), chip=0.006, bevel=0.01, dent=0.0)
    for xa, xb in ((x0 + 0.03, x0 + 0.07), (x1 - 0.07, x1 - 0.03)):
        for py in (y0 + 0.2, y1 - 0.2):
            stone_bm(bm, uvl, (xa, py - 0.035, 0.17), (xb, py + 0.035, 0.49), chip=0.006, bevel=0.01, dent=0.0)
    mesh_obj(f'sarc{tx}', bm, TRIM)
    box(f'sarcvoid{tx}', (x0 + 0.12, y0 + 0.12, 0.57), (x1 - 0.12, y1 - 0.12, 0.575), VOID, struct=False)
    # 뚜껑: 판 + 박공(가운데 마루) — 자기 원점 기준으로 짓고 밀고 돌린다
    L, Wd = (x1 - x0) / 2 + 0.03, (y1 - y0) / 2 + 0.03
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    stone_bm(bm, uvl, (-L, -Wd, 0.0), (L, Wd, 0.08), chip=0.02, bevel=0.02, dent=0.8)
    prof = [(-Wd + 0.04, 0.08), (Wd - 0.04, 0.08), (0.0, 0.2)]
    e = L - 0.05
    va = [bm.verts.new((-e, py, pz)) for py, pz in prof]; vb = [bm.verts.new((e, py, pz)) for py, pz in prof]
    bm.faces.new(va[::-1]); bm.faces.new(vb)
    for i in range(3): bm.faces.new([va[i], va[(i + 1) % 3], vb[(i + 1) % 3], vb[i]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    face_uv(bm, bm.faces, uvl, 1.6, (rnd.random(), rnd.random()))
    sx = rnd.choice((-1, 1))
    lid = mesh_obj(f'lid{tx}', bm, WALL, loc=((x0 + x1) / 2 + sx * 0.16, (y0 + y1) / 2 + rnd.uniform(-0.04, 0.04), 0.575), rot=(0.0, sx * 0.03, rnd.uniform(-0.1, 0.1)))
    carving('tomb', lid.location, rot=lid.rotation_euler)
    # 떨어진 뚜껑 조각(뚜껑이 밀린 반대쪽 바닥 — 막히지 않은 칸이면)
    end = x0 - 0.35 if sx > 0 else x1 + 0.35
    if open_spot(end, (y0 + y1) / 2, [(0, 0)]):
        bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
        stone_bm(bm, uvl, (-0.17, -0.13, 0.0), (0.17, 0.13, 0.14), chip=0.05, bevel=0.02, dent=1.0)
        mesh_obj(f'lidbit{tx}', bm, WALL, loc=(end, (y0 + y1) / 2 + rnd.uniform(-0.2, 0.2), 0.0), rot=(rnd.uniform(-0.2, 0.2), rnd.uniform(-0.2, 0.2), rnd.uniform(0, 6.28)))
    # 돌 단지
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    # 석관(0.57)보다 낮게 — 0.72 높이 단지는 석관보다 커 보였다(2026-11-24)
    k = 0.62
    lathe_bm(bm, uvl, tx, -ty - 1, [(r * k, z * k) for r, z in [(0.0, 0.0), (0.16, 0.0), (0.23, 0.06), (0.29, 0.24), (0.27, 0.44), (0.17, 0.57), (0.14, 0.63), (0.19, 0.67), (0.18, 0.72), (0.12, 0.72), (0.11, 0.66), (0.0, 0.66)]], wobble=0.03)
    mesh_obj(f'urn{tx}', bm, TRIM)

def sub_cells(mx, my): return [(2 * mx + dx, 2 * my + dy) for dx in (0, 1) for dy in (0, 1)]

# 2×2 로 선 무리의 앞기둥. 뒤 기둥과 화면 세로줄이 같아 온전히 세우면 무리 가운데에 선 주인공과 적을 가린다.
# 자리는 그대로 막고 높이만 낮춘다(메가 칸, 거울판도 같은 두 칸).
LOW_PILLARS = {'cathedral_room_f': {(13, 4), (4, 13)}}.get(mdef['id'], set())

places = expand_places(mdef['layout'])
covered = set(); first_pillar = True; wall_cells = []; memorials = []; stubs = []
for (piece, mx, my) in places:
    tx, ty = 2 * mx, 2 * my
    if piece == 'pillar':
        covered |= set(sub_cells(mx, my))
        if first_pillar and not ROYAL: first_pillar = False; broken_pillar(tx, ty); continue
        if (mx, my) in LOW_PILLARS:
            apart(f'low_pillar{tx}:{ty}', lambda: broken_pillar(tx, ty))
            stubs.append((tx, ty))
        memorials.append((tx, ty))
        continue
    if piece == 'sarcophagus':
        covered |= set(sub_cells(mx, my)) | {(tx, ty + 1), (tx + 1, ty + 1)}
        sarcophagus(tx, ty)
        continue
    cells = [c for c in sub_cells(mx, my) if c in blocked]
    covered |= set(cells)
    if piece.startswith('grate'): grate(cells, piece.endswith('_v'))
    elif piece.startswith('door'): door(cells, piece.endswith('_v'))
    else: wall_cells += cells
leftover = sorted(c for c in blocked if c not in covered and not ledge(*c) and c[0] > 0 and c[1] > 0)
build_walls(wall_cells + leftover)
print('places', len(places), 'leftover', len(leftover), flush=True)

# ── 바닥 흩뿌리기(바닥 패스): 부스러기(벽가 많이)·뼈·핏자국 ──
open_cells = [(x, y) for x in range(1, N - 2) for y in range(1, N - 2) if (x, y) not in blocked]
# 부스러기는 깎인 납작한 돌(chunk_bm)을 한 메시에 — 20면체는 검은 보석처럼 보였다(2026-11-24)
sbm = bmesh.new(); suv = sbm.loops.layers.uv.verify()
for i in range(140):
    if i % 3: x, y = (rnd.uniform(0.5, 2.5), rnd.uniform(1, N - 3)) if i % 2 else (rnd.uniform(1, N - 3), rnd.uniform(0.5, 2.5))
    else: x, y = rnd.uniform(1, N - 3), rnd.uniform(1, N - 3)
    chunk_bm(sbm, suv, x, -y, rnd.uniform(0.06, 0.2))
def rubble(cx, cy, n, spread):
    for k in range(n):
        chunk_bm(sbm, suv, cx + rnd.gauss(0, spread), cy + rnd.gauss(0, spread), rnd.uniform(0.1, 0.36))
    for k in range(max(1, n // 8)):
        chunk_bm(sbm, suv, cx + rnd.gauss(0, spread), cy + rnd.gauss(0, spread), rnd.uniform(0.45, 0.7), flat=0.7, sink=0.25)
for k in range(9):
    t = rnd.uniform(2, N - 5)
    if GATE[0] - 1 <= t <= GATE[1] + 1: continue
    if k % 2: rubble(rnd.uniform(0.8, 1.4), -t, rnd.randint(10, 22), 0.35)
    else: rubble(t, -rnd.uniform(0.8, 1.4), rnd.randint(10, 22), 0.35)
rubble(1.0, -1.0, 26, 0.45)
# 벽돌 더미(2026-11-24): 막힌 칸 옆 빈 칸 몇 군데 — 낮아서 걷기·보기를 막지 않는다
near_wall = [c for c in open_cells if any((c[0] + dx, c[1] + dy) in blocked for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))) and 2 <= c[0] <= N - 4 and 2 <= c[1] <= N - 4]
for c in rnd.sample(near_wall, min(4, len(near_wall))):
    brick_pile(sbm, suv, c[0] + rnd.uniform(-0.2, 0.2), -c[1] + rnd.uniform(-0.2, 0.2), rnd.randint(9, 15), 0.45, 0.45, 0.3)
mesh_obj('blkscatter', sbm, RUBBLE)
# 뼈: 가는 대 + 양 끝 마디 둘(흰 막대 하나는 분필처럼 보였다 — 2026-11-24), 색도 누렇게 어둡게
bbm = bmesh.new()
for i in range(18):
    x, y = rnd.choice(open_cells); x += rnd.uniform(-.4, .4); y = -y + rnd.uniform(-.4, .4)
    ln = rnd.uniform(0.28, 0.46); bbm.verts.ensure_lookup_table(); n0 = len(bbm.verts)
    bmesh.ops.create_cone(bbm, cap_ends=True, segments=6, radius1=0.02, radius2=0.017, depth=ln)
    for e in (-1, 1):
        for sd in (-1, 1):
            r = bmesh.ops.create_icosphere(bbm, subdivisions=1, radius=rnd.uniform(0.026, 0.032))
            for v in r['verts']: v.co += Vector((sd * 0.02, 0, e * ln / 2))
    bbm.verts.ensure_lookup_table()
    rot = Euler((math.radians(90), 0, rnd.uniform(0, 6.28))).to_matrix()
    for v in bbm.verts[n0:]: v.co = rot @ v.co + Vector((x, y, 0.028))
for f in bbm.faces: f.smooth = True
mesh_obj('bones', bbm, BONE)
# 핏자국(Blender 미리보기만 — 내보내기에서 빼고 게임이 따로 그림): 게임 BloodPools 처럼 둘레 8칸이 다 열린 칸에만, 크기도 그 안(2026-11-24 "피웅덩이가 벽에")
pool_cells = [(x, y) for (x, y) in open_cells if all((x + dx, y + dy) not in blocked for dx in (-1, 0, 1) for dy in (-1, 0, 1))] or open_cells
for i in range(4):
    x, y = rnd.choice(pool_cells)
    bpy.ops.mesh.primitive_plane_add(size=rnd.uniform(1.2, 1.8), location=(x, -y, 0.004)); bpy.context.active_object.data.materials.append(BLOOD)

# ── 납골당 소품(2026-12-04 사용자 "던전이 대성당인데 막상 납골당 느낌" → 액트 1 이름 납골당, "오브젝트를 더 만드는건?") ──
# 직접 만든 질감 네 쌍(OwnAssets/r3d/tex — ossuary-texture-requests.md)을 쓴다. 게임이 own PNG 를 먼저 읽어 원본 jpg 는 없다(Blender 쪽은 단색 재질 — 굽지 않음).
#  ① 뒤 두 벽 아치 벽감 아래쪽에 쌓은 뼈(해골·긴 뼈 끝 면 — bone_stack), ② 뒤 벽가 바닥 뼈 무더기(bone_pile), ③ 수의에 싸여 누운 시신(burial_shroud),
#  ④ 녹아내린 촛불 무리(candle_wax) — 뼈 더미 밑동 앞 바닥(못 가는 벽 칸 가장자리). 가장 큰 초 끝은 torches.json 의 candles(게임이 작은 불·빛).
# 따로 정한 난수(방마다 다름)라 앞 조각 배치는 그대로. 바닥 소품은 낮게(0.3 아래) — 벽돌 더미처럼 걷기 칸을 막지 않는다.
BONE_STACK = flat('bone_stack', (0.8, 0.78, 0.72, 1), 0.8)
BONE_PILE = flat('bone_pile', (0.78, 0.76, 0.7, 1), 0.85)
SHROUD = flat('shroud', (0.74, 0.72, 0.66, 1), 0.9)
WAX = flat('wax', (0.85, 0.82, 0.74, 1), 0.6)
CANDLES = []
_main_rnd, rnd = rnd, random.Random(f"ossuary:{mdef['id']}:{MIRROR}")

def rounded_prop(name, bm, mat):
    """원래 배치용 망에서 곡면을 만든다. 세분화가 방의 배치 난수나 불꽃 위치를 바꾸지 않는다."""
    for f in bm.faces: f.smooth = True
    obj = mesh_obj(name, bm, mat)
    mod = obj.modifiers.new('folds', 'SUBSURF')
    mod.levels = mod.render_levels = 2
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)
    return obj

def simplify_prop(obj, ratio):
    """형태를 만든 뒤 평평한 부분부터 정리한다. 원본 표면은 뼈를 얹는 높이 계산까지 유지한다."""
    mod = obj.modifiers.new('reduce', 'DECIMATE')
    mod.ratio = ratio

def lump_dome(bm, uvl, cx, cy, rx, ry, h, rough=0.15, uvs=1.6, base=0.0):
    """촛농과 유골 더미. 바닥을 따라 가장자리가 얇아지며 윗면 전체가 하나의 질감으로 이어진다."""
    r = bmesh.ops.create_uvsphere(bm, u_segments=14, v_segments=7, radius=1.0)
    a0 = rnd.uniform(0, 6.28)
    for v in r['verts']:
        x, y, z = v.co
        a = math.atan2(y, x)
        k = 1 + rough * (math.sin(3*a + a0) + 0.6*math.cos(5*a - a0) + rnd.uniform(-0.45, 0.45))
        peak = max(0, z)
        rise = peak ** 1.7 * (0.86 + 0.28*rnd.random() + 0.22*x*math.cos(a0) + 0.24*y*math.sin(a0))
        v.co = Vector((cx + x*rx*k, cy + y*ry*k, base + rise*h - min(h*0.22, 0.016)))
    s, t = rnd.random(), rnd.random()
    for f in {f for v in r['verts'] for f in v.link_faces}:
        f.smooth = True
        for loop in f.loops:
            p = loop.vert.co
            loop[uvl].uv = (s + (p.x-cx)/uvs, t + (p.y-cy)/uvs)

NICHE_FOOT, NICHE_TOP = 0.3, 0.06   # 뼈 더미 앞면이 벽 면(0.1)에서 방 쪽으로 나온 거리 — 밑동·꼭대기(벽감 밖으로 비스듬히 쏟아짐)

def bone_niche(along_y, t, h):
    """뒤 벽감 바닥의 잔뼈 층. 예전 더미의 배치 난수와 높이 h를 유지하고 큰 뼈는 관 배치 후에 쌓는다."""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    r = bmesh.ops.create_cube(bm, size=1.0)
    if along_y: c, s = (-0.11, -t, h / 2), (0.3, 1.28, h)       # 왼쪽 위 벽(벽 면 x 0.1 — 방은 +X)
    else: c, s = (t, 0.11, h / 2), (1.28, 0.3, h)               # 오른쪽 위 벽(벽 면 y −0.1 — 방은 −Y)
    for v in r['verts']: v.co = Vector(tuple(c[i] + v.co[i] * s[i] for i in range(3)))
    bmesh.ops.subdivide_edges(bm, edges=[e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-4], cuts=5, use_grid_fill=True)
    bmesh.ops.subdivide_edges(bm, edges=[e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) > 1e-4], cuts=3)
    for v in bm.verts:
        k = v.co.z / h                                           # 0 밑동 … 1 꼭대기
        out = NICHE_FOOT + (-NICHE_TOP - NICHE_FOOT) * k + rnd.uniform(-0.02, 0.03)
        if along_y and v.co.x > 0.03: v.co.x = 0.1 + out
        if not along_y and v.co.y < -0.03: v.co.y = -0.1 - out
        if v.co.z > h - 1e-3: v.co.z += rnd.uniform(-0.06, 0.05)    # 윗줄 해골·뼈가 고르지 않게
        v.co.z *= .53
        if along_y: v.co.x = min(.15, v.co.x)
        else: v.co.y = max(-.15, v.co.y)
    face_uv(bm, bm.faces, uvl, 1.8, (rnd.random(), rnd.random()))
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        if e.is_manifold and e.calc_face_angle() > 0.9: e.smooth = False
    obj = mesh_obj(f'bones_{"a" if along_y else "b"}{t}', bm, BONE_PILE)
    obj['fill_height'] = h

def shrouded(cx, cy, ang):
    """수의에 싸여 누운 시신: 길쭉한 몸(발 쪽이 좁고 낮음) + 머리 둥근 끝 + 천 주름 흔들기. (cx, cy) = 가운데, ang = 머리 쪽 방향."""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    L = rnd.uniform(0.62, 0.72)
    r = bmesh.ops.create_uvsphere(bm, u_segments=18, v_segments=8, radius=1.0)
    for v in r['verts']:
        x, y, z = v.co
        taper = 1 - 0.38 * max(0.0, -x)                           # 발 쪽(−x)으로 좁아짐
        v.co = Vector((x * L, y * 0.2 * taper, max(z, -0.2) * 0.11 * (0.75 + 0.25 * taper) + 0.1))
    r = bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=6, radius=1.0)
    for v in r['verts']:
        x, y, z = v.co
        v.co = Vector((L + 0.06 + x * 0.12, y * 0.11, max(z, -0.4) * 0.1 + 0.1))
    for v in bm.verts:
        x, y, z = v.co
        bottom = z < 0.08
        z += rnd.uniform(-0.008, 0.012) if z > 0.08 else 0.0
        v.co = Vector((x, y, -0.015 if bottom else z - 0.02))
    off = rnd.random(), rnd.random()
    for f in bm.faces:
        for lp in f.loops:
            p = lp.vert.co
            lp[uvl].uv = (off[0]+p.x/0.9, off[1]+p.y/0.9)
    body = rounded_prop(f'shroud{len([o for o in sc.objects if o.name.startswith("shroud")])}', bm, SHROUD)
    for v in body.data.vertices:
        x,y,z = v.co
        # 어깨와 가슴을 높이고 종아리 쪽으로 천을 좁힌다. 비스듬히 묶은 자국 옆으로 천이 접힌다.
        wrap = sum(math.exp(-((x/L + 0.32*y - b)/0.065)**2) for b in (-0.69,-0.1,0.74))
        width = 0.89 + 0.25*math.exp(-((x/L-0.48)/0.24)**2) - 0.19*wrap
        fold = 0.011*math.sin(35*x+10*y) + 0.006*math.cos(51*x-6*y)
        v.co = (x, y*width, z*(width+0.12) + fold*max(0,z/0.18))
    body.location = (cx,cy,0)
    body.rotation_euler.z = ang
    simplify_prop(body, 0.16)

def candle_cluster(bm, uvl, cx, cy, z, n, lit):
    """녹아내린 촛불 무리: 울퉁불퉁한 촛농 웅덩이 + 높이 제각각인 초 n 개. lit 개(가장 큰 것부터)의 심지 끝을 CANDLES(게임 Tx, Ty, 높이)에."""
    pr = rnd.uniform(0.13, 0.2)
    lump_dome(bm, uvl, cx, cy, pr, pr * rnd.uniform(0.75, 1.0), 0.035, rough=0.25, uvs=0.5, base=z)
    tops = []
    for _ in range(n):
        a = rnd.uniform(0, 6.28); d = math.sqrt(rnd.random()) * pr * 0.65
        x, y = cx + math.cos(a) * d, cy + math.sin(a) * d
        rad = rnd.uniform(0.02, 0.038); hh = rnd.uniform(0.05, 0.24)
        res = bmesh.ops.create_cone(bm, cap_ends=True, segments=8, radius1=rad * 1.15, radius2=rad, depth=hh)
        for v in res['verts']:
            v.co = Vector((x + v.co.x + rnd.uniform(-0.003, 0.003), y + v.co.y + rnd.uniform(-0.003, 0.003), z + v.co.z + hh / 2 + (rnd.uniform(-0.012, 0.004) if v.co.z > 0 else 0.0)))
        faces = {f for v in res['verts'] for f in v.link_faces}
        face_uv(bm, faces, uvl, 0.5, (rnd.random(), rnd.random()))
        for f in faces: f.smooth = len(f.verts) == 4
        tops.append((hh, x, y))
    for hh, x, y in sorted(tops, reverse=True)[:lit]:
        CANDLES.append((round(x, 3), round(-y, 3), round(z + hh + 0.01, 3)))

wbm = bmesh.new(); wuv = wbm.loops.layers.uv.verify()
for t in spots:
    for along_y in (True, False):
        if rnd.random() < 0.25: continue                          # 몇 벽감은 비워 둔다(어두운 아치)
        cross = (not along_y) and len(spots) > 1 and t == spots[1]   # 십자가 앞 벽감은 낮게(쇠 십자가 0.9~1.95 가 가리지 않게)
        h = rnd.uniform(0.6, 0.8) if cross else rnd.uniform(0.75, 1.12)
        bone_niche(along_y, t, h)
        # 뼈 더미 밑동 바로 앞 바닥(벽 칸 끝 — 못 가는 자리 가장자리). 뼈 더미 위(벽감 안)는 벽 기둥 그림자 속이라 두지 않는다
        if rnd.random() < 0.6:
            d = 0.1 + NICHE_FOOT + 0.06
            px, py = (d, -t + rnd.uniform(-0.4, 0.4)) if along_y else (t + rnd.uniform(-0.4, 0.4), -d)
            candle_cluster(wbm, wuv, px, py, 0.0, rnd.randint(4, 7), rnd.randint(1, 2))
if wbm.verts: mesh_obj('wax', wbm, WAX)
else: wbm.free()

# ── 관 벽감(2026-12-06 사용자 "벽에 무덤관이 수납되어 있는 묘사도"): 뒤 두 벽 아치 벽감 몇 곳에 돌 선반을 2~3단 걸고 관을 벽과 나란히 눕혀 넣는다(카타콤 벽감).
# 관 옆면(널 결이 길게)이 보여야 관으로 읽혀 길게 눕혔다 — 처음엔 벽기둥 옆 좁은 벽(폭 0.57)에 네모 칸을 파 관 머리만 내밀었는데 작은 상자처럼 보였다.
# 뼈 더미가 있던 벽감의 약 40% 는 뼈를 걷고 관으로, 빈 벽감은 약 70% 를 관으로. 관 앞면은 벽 면(0.1)보다 0.04~0.12 앞 — 벽 면 안쪽은 게임 빛 셰이더가
# 높이 지도의 벽 기둥 속으로 보고 늘 그림자로 칠한다(뼈 더미와 같은 까닭). 선반 돌판도 벽 면 밖으로 0.1 나온 턱.
# 따로 정한 난수(loculi:<맵 id>:<거울>)라 뼈 더미·바닥 소품 배치는 예전과 같다. 돌판 이름은 'lid' 로 시작 — 모양 낡음(복셀 다시 짓기)에서 빠지게.
_oss_rnd, rnd = rnd, random.Random(f"loculi:{mdef['id']}:{MIRROR}")
NICHE_BACK = -0.35                                  # 아치 벽감 안쪽 면(벽 면 0.1 에서 깊이 0.35 — 벽 기준 o)
TIERS = [(0.0, 0.33), (0.42, 0.75), (0.84, 1.17)]   # 관 칸(바닥·선반 위), 그 사이 선반 돌판(두께 0.06 + 틈)
def loc_box(along_y, a0, a1, o0, o1, z0, z1):
    """벽 기준(벽 따라 a·방 쪽으로 나옴 o — 벽 면 0·높이 z) 상자를 월드 lo/hi 로. 왼쪽 위 벽 = X 가 o(면 0.1), Y = −a / 오른쪽 위 벽 = X 가 a, Y = −0.1 − o."""
    if along_y: return (0.1 + o0, -a1, z0), (0.1 + o1, -a0, z1)
    return (a0, -0.1 - o1, z0), (a1, -0.1 - o0, z1)
def shelf(along_y, t, z, k):
    """벽감을 가로지르는 선반 돌판(양끝이 벽감 옆벽에 박힘, 앞은 벽 면 밖 턱)."""
    sbm = bmesh.new(); suv = sbm.loops.layers.uv.verify()
    lo, hi = loc_box(along_y, t - 0.66, t + 0.66, NICHE_BACK + 0.01, 0.1, z, z + 0.06)
    stone_bm(sbm, suv, lo, hi, chip=0.01, bevel=0.012, dent=0.4)
    mesh_obj(f'lid_shelf{k}', sbm, TRIM)
def loc_pt(along_y, a, o, z):
    """벽 기준 점(벽 따라 a·방 쪽 o·높이 z) → 월드."""
    return Vector((0.1 + o, -a, z)) if along_y else Vector((a, -0.1 - o, z))
def coffin_prism(bm, uvl, along_y, outline, z0, z1, la):
    """벽 기준 평면 다각형 outline [(a, o), …](반시계 아니어도 됨)을 z0..z1 로 세운 기둥. UV 결은 la 축(관 길이)."""
    bot = [bm.verts.new(loc_pt(along_y, a, o, z0)) for a, o in outline]
    top = [bm.verts.new(loc_pt(along_y, a, o, z1)) for a, o in outline]
    n = len(outline); faces = [bm.faces.new(bot[::-1]), bm.faces.new(top)]
    for i in range(n): faces.append(bm.faces.new([bot[i], bot[(i + 1) % n], top[(i + 1) % n], top[i]]))
    for v in bot + top: v.co += Vector(tuple(rnd.uniform(-0.004, 0.004) for _ in range(3)))
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    face_uv(bm, faces, uvl, 2.4, (rnd.random(), rnd.random()), long_axis=la)
    return top
def coffin(cbm, ibm, along_y, t, z0, z1):
    """벽과 나란히 누운 나무 관. 위에서 본 모양이 관(머리 쪽 ⅓ 어깨가 가장 넓고 양끝으로 좁아짐) — 뒤(벽감 안) 면은 곧고 방 쪽 면이 어깨에서 꺾여,
    처음의 네모 상자(서랍처럼 보였다)보다 관으로 읽힌다. 몸통 + 같은 모양으로 조금 큰 뚜껑(가끔 길이 방향으로 비껴 열리거나 한쪽 끝이 들림), 가끔 옆면 쇠 고리 둘."""
    cuv = cbm.loops.layers.uv.verify()
    L = rnd.uniform(0.92, 1.12); c = t + rnd.uniform(-0.06, 0.06)
    head = rnd.choice((-1, 1))                                           # 머리 쪽(벽 따라 −/+)
    front = rnd.uniform(0.05, 0.13); back = NICHE_BACK + 0.02
    h = (z1 - z0) - rnd.uniform(0.02, 0.05); zb = z0 + 0.005
    la, oa = (1, 0) if along_y else (0, 1)          # 결(관 길이) 축 = 벽 따라, 두께 축 = 방 쪽
    D = front - back
    def outline(grow, shift):
        af, ah = c - head * L / 2 + shift, c + head * L / 2 + shift      # 발 끝·머리 끝
        ash = af + (ah - af) * 0.7                                       # 어깨(발에서 70%)
        b = back - grow
        pts = [(af - head * grow, b), (ah + head * grow, b), (ah + head * grow, b + (D * 0.78 + grow)),
               (ash, b + D + 2 * grow), (af - head * grow, b + (D * 0.62 + grow))]
        return pts if head > 0 else pts[::-1]
    coffin_prism(cbm, cuv, along_y, outline(0.0, 0.0), zb, zb + h - 0.05, la)              # 몸통
    sh = rnd.uniform(0.04, 0.12) * rnd.choice((-1, 1)) if rnd.random() < 0.3 else 0.0   # 열린 뚜껑: 길이 방향으로 비껴 나감
    top = coffin_prism(cbm, cuv, along_y, outline(0.014, sh), zb + h - 0.05, zb + h, la)  # 뚜껑
    if rnd.random() < 0.25:                                              # 한쪽 끝이 들린 뚜껑
        lift = rnd.uniform(0.015, 0.04); end = rnd.choice((-1, 1))
        lid = set(top)                                                   # 윗면만 들어 쐐기처럼(한쪽 끝이 벌어진 틈)
        mids = [v.co[la] for v in top]; mid = (max(mids) + min(mids)) / 2; half = max(1e-3, (max(mids) - min(mids)) / 2)
        for v in lid:
            v.co.z += lift * max(0.0, (v.co[la] - mid) * end / half)
    if rnd.random() < 0.5:                                               # 옆면 쇠 고리 손잡이 둘(방 쪽 면 — 어깨 양쪽)
        for k in (0.3, 0.75):
            a = c - head * L / 2 + head * L * k
            o = back + D * (0.62 + 0.38 * k / 0.7) if k <= 0.7 else back + D * (1 - 0.22 * (k - 0.7) / 0.3)
            p = loc_pt(along_y, a, o + 0.006, zb + h * 0.5)
            ring_bm(ibm, p, la, oa, R=0.03, r=0.006, seg=10, tube=4)
cbm = bmesh.new(); ibm = bmesh.new()
loc_niches = 0
for t in spots:
    for along_y in (True, False):
        name = f'bones_{"a" if along_y else "b"}{t}'
        bones = bpy.data.objects.get(name)
        if (not along_y) and len(spots) > 1 and t == spots[1]: continue  # 십자가 앞 벽감은 뼈 그대로(쇠 십자가 0.9~1.95 가 관을 가림)
        if rnd.random() >= (0.4 if bones else 0.7): continue
        if bones: STRUCT.remove(bones); bpy.data.objects.remove(bones, do_unlink=True)
        loc_niches += 1
        tiers = TIERS if rnd.random() < 0.6 else TIERS[:2]
        for i, (z0, z1) in enumerate(tiers):
            if i > 0: shelf(along_y, t, z0 - 0.08, loc_niches * 10 + i)
            if i == 0 or rnd.random() < 0.85: coffin(cbm, ibm, along_y, t, z0 + (0.0 if i == 0 else -0.02), z1)
if cbm.verts: mesh_obj('coffins', cbm, WOOD)
else: cbm.free()
if ibm.verts: mesh_obj('coffin_rings', ibm, IRON)
else: ibm.free()
print('coffin niches', loc_niches, flush=True)
rnd = _oss_rnd
# 벽과 바닥에서 같은 얼굴을 사용한다. 더미 표면을 단순화하기 전에 위치와 방향만 먼저 정한다.
pile_heads = []
FACE_CENTERS = ((.052,.093),(.162,.101),(.266,.090),(.384,.082),(.496,.095))

def pile_details(obj, piles):
    """완성된 더미 표면을 따라 해골과 긴 뼈를 얹는다. 방 배치와 독립된 난수로 각도와 크기를 섞는다."""
    rand = random.Random(f"relics:{mdef['id']}:{MIRROR}")
    surface = BVHTree.FromPolygons([v.co for v in obj.data.vertices], [p.vertices[:] for p in obj.data.polygons])
    rods = bmesh.new()

    def ground(x, y):
        hit = surface.ray_cast((x,y,1), (0,0,-1))[0]
        return Vector((x, y, max(0, hit.z) if hit else 0))

    def cranium(p, radius):
        center = rand.choice(FACE_CENTERS)
        rot = Euler((rand.uniform(.66,1.28), rand.uniform(-.42,.42), rand.uniform(-.25,1.38))).to_matrix()
        pile_heads.append((p, radius, center, *rot.col))

    def long_bone(a, b):
        # 바닥에 놓인 뼈 양끝은 굵고 가운데는 살짝 휜다.
        axis = (b-a).normalized()
        side = axis.cross(Vector((0,0,1))).normalized()
        up = axis.cross(side)
        prev = []
        thick = rand.uniform(0.011,0.022)
        for k,r in ((0,0.6),(.04,1.55),(.11,1.25),(.24,.76),(.65,.65),(.89,1.05),(.96,1.55),(1,.75)):
            mid = a.lerp(b, k)
            mid.z = max(mid.z, ground(mid.x, mid.y).z) + thick*(0.5+0.62*math.sin(k*math.pi))
            row = []
            for i in range(7):
                angle = i*math.tau/7
                row.append(rods.verts.new(mid + (side*math.cos(angle)+up*math.sin(angle))*thick*r))
            if prev:
                for i in range(7): rods.faces.new((prev[i-1],prev[i],row[i],row[i-1])).smooth = True
            else: rods.faces.new(row[::-1])
            prev = row
        rods.faces.new(prev)

    for cx,cy,rx,ry in piles:
        angle = rand.uniform(0,math.tau)
        for i in range(rand.randint(4,6)):
            a = angle + i*2.4
            d = 0.12 + 0.16*i
            cranium(ground(cx+rx*d*math.cos(a),cy+ry*d*math.sin(a)), rand.uniform(.092,.129))
        for i in range(rand.randint(24,36)):
            a = angle + i*2.4
            d = rand.uniform(0.12,1.06)
            x, y = cx + rx*d*math.cos(a), cy + ry*d*math.sin(a)
            theta = a + rand.uniform(0,math.pi)
            half = rand.uniform(.09,.22)
            dx, dy = half*math.cos(theta), half*math.sin(theta)
            long_bone(ground(x-dx,y-dy),ground(x+dx,y+dy))
    simplify_prop(mesh_obj('pile_bones', rods, BONE), 0.40)

# 뒤 벽가 바닥(벽에서 1~3칸, 문 자리·조각에 막힌 칸 빼고): 뼈 무더기·누운 시신
back_cells = [c for c in open_cells if (c[0] <= 3 or c[1] <= 3) and not ledge(*c) and 1 <= c[0] and 1 <= c[1]
              and not (GATE[0] - 1 <= (c[1] if c[0] <= 3 else c[0]) <= GATE[1] + 1)
              and all((c[0] + dx, c[1] + dy) not in blocked for dx, dy in ((1, 0), (0, 1), (1, 1)))]
rnd.shuffle(back_cells)
pbm = bmesh.new(); puv = pbm.loops.layers.uv.verify()
used = []
piles = []
def far(c, d): return all(abs(c[0] - u[0]) + abs(c[1] - u[1]) >= d for u in used)
for c in back_cells:
    if len([u for u in used if u[2] == 'pile']) >= 3: break
    if not far(c, 4): continue
    pile = (c[0] + rnd.uniform(-0.2, 0.2), -c[1] + rnd.uniform(-0.2, 0.2), rnd.uniform(0.45, 0.8), rnd.uniform(0.4, 0.7))
    piles.append(pile)
    lump_dome(pbm, puv, *pile, rnd.uniform(0.16, 0.3))
    used.append((c[0], c[1], 'pile'))
if pbm.verts:
    heap = rounded_prop('bonepile', pbm, BONE_PILE)
    for vertex in heap.data.vertices:
        x, y, z = vertex.co
        if z > 0:
            # 더미가 한 덩어리로 보이지 않게 뼈 마디 크기의 굴곡을 주고 바닥에 가까울수록 줄인다.
            vertex.co.z += min(1,z/0.07)*(0.029*math.sin(18*x+5*y)*math.sin(17*y) + 0.014*math.cos(29*y-13*x))
    pile_details(heap, piles)
    simplify_prop(heap, 0.23)
else: pbm.free()
for c in back_cells:
    if len([u for u in used if u[2] == 'body']) >= 2: break
    if not far(c, 3): continue
    along_y = c[0] <= 3                                           # 왼쪽 위 벽 가까이면 벽과 나란히 y 로 눕는다(몸 길이 1.5칸 남짓 — 양옆 칸도 비어야)
    ends = [(c[0], c[1] - 1), (c[0], c[1] + 1)] if along_y else [(c[0] - 1, c[1]), (c[0] + 1, c[1])]
    if any(e in blocked or ledge(*e) or e[0] < 1 or e[1] < 1 for e in ends): continue
    ang = (math.pi / 2 if along_y else 0.0) + rnd.choice((0.0, math.pi)) + rnd.uniform(-0.2, 0.2)
    shrouded(c[0] + rnd.uniform(-0.1, 0.1), -c[1] + rnd.uniform(-0.1, 0.1), ang)
    used.append((c[0], c[1], 'body'))
print('ossuary niches', len([o for o in sc.objects if o.name.startswith('bones_')]), 'candles', len(CANDLES), 'props', len(used), flush=True)
rnd = _main_rnd

# ── 납골당 회랑: 입구 양옆 묘판과 공동묘, 앞벽 납골함, 기둥 부조, 뒤 벽감의 아치 ──
# 평평한 묘판·격자는 RoomHeightMap.FloorZ(0.03) 아래. 캐릭터 발과 투사체를 가리지 않는다.
SLAB = flat('grave_slab', (0.82, 0.81, 0.77, 1))
FRONT_BONES = flat('front_bones', (0.82, 0.78, 0.69, 1))
rnd = random.Random(f"crypt:{mdef['id']}:{MIRROR}")
panels = {}
def panel_face(mat, pts, uv):
    if mat not in panels:
        bm = bmesh.new()
        panels[mat] = bm, bm.loops.layers.uv.verify()
    bm, uvl = panels[mat]
    face = bm.faces.new([bm.verts.new(p) for p in pts])
    for lp, st in zip(face.loops, uv): lp[uvl].uv = st

def panel(mat, c, u, v, w, h, uv=(0, 0, 1, 1)):
    """정면에서 본 가로·세로 축 u, v. u × v 가 표면 바깥쪽이다."""
    a, b = u * (w / 2), v * (h / 2)
    s, t, e, f = uv
    panel_face(mat, (c-a-b, c+a-b, c+a+b, c-a+b), ((s,t), (e,t), (e,f), (s,f)))

def grave_rail(mat, c, u, v, width, length, height):
    """철살과 돌틀 윗면 양쪽에 폭이 좁은 사면을 둔다. 질감은 부재의 실제 길이로 잇는다."""
    n = u.cross(v)
    half = width*0.5
    cut = width*0.19
    end = v*(length/2)
    sections = ((-half,0.006), (cut-half,height), (half-cut,height), (half,0.006))
    for (x,z), (xx,zz) in zip(sections,sections[1:]):
        a, b = c + u*x + n*z, c + u*xx + n*zz
        panel_face(mat, (a-end,b-end,b+end,a+end),
                   [(p.dot(u)/1.4,p.dot(v)/1.4) for p in (a-end,b-end,b+end,a+end)])

def grave(c, u, v, width, length, opened):
    n = u.cross(v)
    panel(MORTAR, c, u, v, width + 0.08, length + 0.08)
    if not opened:
        # 두 묘판이 한 장. 밉맵·패럴랙스에서 이웃 무늬가 새지 않게 가장자리를 조금 들인다.
        s = rnd.choice((0, 0.5))
        panel(SLAB, c + n * 0.012, u, v, width, length, (s+0.018, 0.024, s+0.482, 0.976))
        return
    panel(BONE_PILE, c + n * 0.005, u, v, width, length, (0, 0, 0.56, 1))
    for side in (-1, 1):
        grave_rail(TRIM, c + u*side*(width/2-0.07), u, v, 0.14, length, 0.024)
        grave_rail(TRIM, c + v*side*(length/2-0.07), v, -u, 0.14, width-0.28, 0.024)
        grave_rail(IRON, c + u*side*0.24, u, v, 0.065, length-0.28, 0.013)
    for j in range(-3, 4):
        grave_rail(IRON, c + v*j*0.29, v, -u, 0.085, width-0.28, 0.019)

up = Vector((0, 0, 1))
center = Vector(((N-1)/2, -(N-1)/2, 0))
wax = bmesh.new(); wax_uv = wax.loops.layers.uv.verify()
# 중앙 공동묘를 둘러싼 납골 띠. 뼈 사이를 쇠살이 가로지르고 바깥은 방사형 쐐기돌.
# 통로가 좁은 방은 가장 가까운 장애물 모서리까지 줄인다.
clearance = min(math.hypot(max(abs(x-center.x)-0.5, 0), max(abs(y+center.y)-0.5, 0)) for x,y in blocked)
scale = min(1, (clearance-0.12)/3.72)
def vault_band(mat, r0, r1, z, count, gap, repeats):
    r0 *= scale; r1 *= scale
    for j in range(count):
        a, b = math.tau * j/count + gap, math.tau * (j+1)/count - gap
        def pt(r, angle): return center + Vector((r*math.cos(angle), r*math.sin(angle), z))
        s, t = j * repeats/count, (j+1) * repeats/count
        h = (r1-r0) / 2.5
        panel_face(mat, (pt(r1,a), pt(r1,b), pt(r0,b), pt(r0,a)), ((s,0), (t,0), (t,h), (s,h)))

def common_vault():
    vault_band(MORTAR, 2.05, 3.72, 0.004, 64, 0, 1)
    vault_band(BONE_PILE, 2.36, 3.15, 0.008, 64, 0, 6)
    vault_band(IRON, 2.32, 3.19, 0.014, 48, 0.048, 8)
    vault_band(IRON, 2.71, 2.79, 0.017, 64, 0, 8)
    vault_band(TRIM, 2.09, 2.38, 0.021, 32, 0.006, 6)
    vault_band(WALL, 3.13, 3.67, 0.021, 32, 0.006, 9)
    for i in range(4):
        a = math.pi * (0.25 + i*0.5)
        v = Vector((math.cos(a), math.sin(a), 0)); u = v.cross(up)
        p = center + v*(2.84*scale)
        panel(MORTAR, p + up*0.023, u, v, 0.98*scale, 1.25*scale)
        panel(SLAB, p + up*0.026, u, v, 0.92*scale, 1.19*scale, (0.516,0.36,0.984,0.98))
        if scale > 0.8:
            c = p + u*(0.67*scale) + v*(0.47*scale)
            candle_cluster(wax, wax_uv, c.x, c.y, 0.021, rnd.randint(3,6), 1)

def royal_runner(u, v, length):
    # 촛불이 놓인 바깥단만 불규칙하게 뜯어지도록 한다. 남은 금실의 폭은 UV로 유지한다.
    rng = random.Random(f'hem:{v.x}:{v.y}')
    cuts = [(rng.choice((-1,1)),rng.uniform(1.6,length),rng.uniform(.08,.33),rng.uniform(.09,.36))
            for _ in range(21)]
    def row(t):
        pts = []
        for side in (-1,1):
            loss = .014 + rng.uniform(0,.041)
            for edge,loc,width,depth in cuts:
                if side == edge:
                    loss += depth*max(0,1-abs(t-loc)/width)
            loss = min(.43,loss)
            for x in (1.56-loss,.97):
                lift = .006
                if x > 1 and t > 1.5:
                    lift += .014*math.sin(t*5+side)**6 + .012*loss
                pts.append((center+v*(2.6+t)+u*(x*side)+up*lift, (.5+side*x/3.12,t/6.24)))
        return [pts[i] for i in (0,1,3,2)]

    prev = row(0)
    steps = math.ceil(length*12)
    for i in range(1,steps+1):
        curr = row(length*i/steps)
        for j in range(3):
            pts,uv = zip(prev[j],prev[j+1],curr[j+1],curr[j])
            panel_face(VELVET, pts, uv)
        prev = curr

def royal_floor():
    # 어느 문으로 들어와도 묘실 중심이 보인다. 융단 끝은 원형 석재 테두리 밑으로 들어간다.
    for v in (Vector((1,0,0)), Vector((0,1,0)), Vector((-1,0,0)), Vector((0,-1,0))):
        u = v.cross(up)
        end = FRONT_IN-GATE_AT if v.x > 0 or v.y < 0 else GATE_AT-0.1
        length = end-2.6
        royal_runner(u,v,length)
        for d in (5.8, 11.8, 15.4):
            for side in (-1, 1):
                p = center + v*d + u*(side*1.73)
                if (round(p.x),round(-p.y)) in open_set:
                    candle_cluster(wax, wax_uv, p.x, p.y, 0, rnd.randint(4,7), 1)
    vault_band(MORTAR, 3.0, 3.97, 0.009, 64, 0, 1)
    vault_band(TRIM, 3.18, 3.93, 0.012, 32, 0.004, 10)
    # 황동 띠의 들뜬 조각 사이로 받침돌이 드러난다.
    rng = random.Random('inlay')
    for j in range(144):
        if j in (12,13,41,69,92,93,94,117,134): continue
        def edge(t):
            a = math.tau*t/144
            direction = Vector((math.cos(a),math.sin(a),0))
            inset = .042*rng.random() if rng.random() < .34 else 0
            return [center + direction*r*scale + up*.016 for r in (3.76+inset,3.83)]
        a,b = edge(j),edge(j+1)
        panel_face(GOLD,(a[1],b[1],b[0],a[0]),((0,0),(.16,0),(.16,.06),(0,.06)))
    # 문장이 화면 위쪽을 바라보도록 등각 축으로 45도 돌린다.
    crest(center + up*0.02, Vector((1,1,0)).normalized(), Vector((-1,1,0)).normalized(), 3.26)
    for i in range(8):
        a = math.tau*(i+0.5)/8
        p = center + Vector((3.58*math.cos(a), 3.58*math.sin(a), 0))
        candle_cluster(wax, wax_uv, p.x, p.y, 0.012, 5, 1)

def crest(c, u, v, radius, front=False):
    # 원판을 부채꼴로 나눠 문장 밖 네 귀퉁이는 그리지 않는다.
    for i in range(64):
        a, b = math.tau*i/64, math.tau*(i+1)/64
        xy = ((0,0), (math.cos(a),math.sin(a)), (math.cos(b),math.sin(b)))
        panel_face(FRONT_SEAL if front else SEAL, [c + (u*x+v*y)*radius for x,y in xy], [(0.5+x*0.5,0.5+y*0.5) for x,y in xy])

open_set = set(open_cells)
if ROYAL:
    SEAL = flat('royal_seal', (0.87,0.85,0.8,1))
    VELVET = flat('royal_velvet', (1.12,1.06,1.03,1))
    FRONT_SEAL = flat('front_seal', (1.1,1.07,1,1))
    FRONT_VELVET = flat('front_velvet', (1.3,1.15,1.08,1))
    GOLD = flat('gilt', (1.4,1.06,0.58,1))
    royal_floor()
else:
    common_vault()
    carving('rose_'+theme, center, (scale,scale,1))


# 네 통로 양쪽에 매장 열을 낸다. 벽, 석관, 기둥 아래로 덮개가 잘리는 자리는 건너뛴다.
for dx, dy in ((1, 0), (0, 1), (-1, 0), (0, -1)):
    v = Vector((dx, dy, 0)); u = v.cross(up)
    for side in (-1, 1):
        for i in range((N-8)//6):
            c = center + v * (5.25 + i*3.0) + u * (side * 2.45) + up * 0.004
            if all((round(p.x), round(-p.y)) in open_set for p in
                   (c + u*x + v*y for x in (-0.68, 0, 0.68) for y in (-1.32, -0.5, 0.5, 1.32))):
                grave(c, u, v, 1.32, 2.64, rnd.random() < 0.32)

# 뒤쪽 뾰족 아치는 벽을 뚫은 두 원호(arch_prism)에 맞춰 돌을 쐐기꼴로 깎는다.
stone = bmesh.new(); stone_uv = stone.loops.layers.uv.verify()
front_stone = bmesh.new(); front_uv = front_stone.loops.layers.uv.verify()
def ashlar(c, size, chip=0.012, front=False):
    half = Vector(size) * 0.5
    bm, uv = (front_stone, front_uv) if front else (stone, stone_uv)
    stone_bm(bm, uv, c-half, c+half, chip=chip, bevel=min(0.024, min(size)/5), dent=0.12)

def surround(along_y, t, width, spring):
    for sign in (-1, 1):
        a = t + sign * (width/2 + 0.115)
        for i in range(3):
            c = loc_pt(along_y, a, 0.08, (i+0.5)*spring/3)
            ashlar(c, (0.32, 0.21, spring/3-0.02) if along_y else (0.21, 0.32, spring/3-0.02))
        ashlar(loc_pt(along_y, a, 0.09, spring), (0.36, 0.36, 0.12))
        for i in range(5):
            lo = math.pi/3 * i/5 + 0.008
            hi = math.pi/3 * (i+1)/5 - 0.008
            depth = rnd.uniform(0.16, 0.23)
            vs = []
            for d in (-0.06, depth):
                for r, angle in ((width,lo), (width+0.23,lo), (width+0.23,hi), (width,hi)):
                    # 맨 윗돌은 가운데 선에서 맞닿는다.
                    x = 0.01 if i == 4 and angle == hi else r*math.cos(angle) - width/2
                    z = spring + r*math.sin(angle)
                    vs.append(stone.verts.new(loc_pt(along_y, t+sign*x, d, z)))
            faces = [stone.faces.new(vs[:4]), stone.faces.new(vs[4:])]
            for k in range(4):
                j = (k+1)%4
                faces.append(stone.faces.new((vs[k], vs[j], vs[j+4], vs[k+4])))
            bmesh.ops.recalc_face_normals(stone, faces=faces)
    ashlar(loc_pt(along_y, t, 0.16, spring+width*math.sin(math.pi/3)+0.065), (0.32, 0.32, 0.33))

# 눈구멍과 코의 윤곽이 무너지지 않도록 두개골은 잔뼈의 면 축소 단계에서 분리한다.
skull_parts = {}
LOOSE_BONES = flat('loose_bones', (.85, .80, .70, 1), .82)

def face_grid():
    """광대, 관자놀이와 눈썹뼈를 지나는 단면 사이에 곡선의 중점을 넣는다."""
    def refine(row):
        result = []
        for i,(a,b) in enumerate(zip(row, row[1:])):
            outer = row[max(0,i-1)] + row[min(len(row)-1,i+2)]
            result.extend((a, ((a+b)*9 - outer)/16))
        return result + [row[-1]]

    rows = []
    for j,(z, width, depth) in enumerate((
            (-.80, (.14,.27,.40,.52), (1.01,.99,.93,.82,.66)),  # 치조골
            (-.71, (.14,.27,.40,.55), (1.03,1.02,.97,.89,.63)),
            (-.61, (.19,.37,.56,.73), (1.02,.99,.89,.78,.41)),
            (-.31, (.15,.47,.77,.99), (1.12,.99,.88,.79,.31)),   # 광대
            ( .02, (.13,.49,.85,.97), (1.07,.98,.91,.70,.24)),
            ( .35, (.20,.49,.77,.98), (1.01,1.03,.98,.77,.27)),  # 눈썹뼈
            ( .61, (.20,.46,.72,.92), (.91,.89,.82,.64,.18)),
            ( .85, (.17,.39,.58,.73), (.70,.67,.58,.45,.09)),
            (1.02, (.12,.24,.36,.45), (.36,.34,.29,.21,.04)))):
        row = []
        for i in range(-4,5):
            k = abs(i)
            x = math.copysign(width[k-1],i) if i else 0
            h = z
            if j == 0: h += (.02,-.02,.015,0,.05)[k]
            if j == 2 and k == 0: h += .06
            if j == 3 and k in (1,3): h += .085
            if j == 5 and k in (1,3): h -= .095
            if j == 8: h += .065*(1-(k/4)**2)
            row.append(Vector((x,h,depth[k])))
        rows.append(refine(row))
    return list(zip(*(refine(col) for col in zip(*rows))))

SKULL_GRID = face_grid()

def sculpt_skull(mat, p, r, center, xaxis, zaxis, forward, loose=False):
    """눈과 코의 가장자리, 치아, 뒤통수를 별도로 조형한다. 크기는 반지름 기준이다."""
    if mat not in skull_parts:
        heads = bmesh.new()
        skull_parts[mat] = heads, heads.loops.layers.uv.verify()
    heads, head_uv = skull_parts[mat]
    s,t = center
    # 치아 마모와 광대의 깨진 자리는 방 배치 난수에 영향을 주지 않는다.
    detail = random.Random(str(tuple(round(v*1000) for v in p)))
    points, caps = [], []
    def vertex(q):
        v = heads.verts.new(p + r*(xaxis*q.x + zaxis*q.y + forward*q.z))
        points.append(v)
        return v

    def patch(verts, coords):
        f = heads.faces.new(verts)
        f.smooth = True
        for loop, st in zip(f.loops, coords): loop[head_uv].uv = st

    def portrait(q): return (s+q.x*.052, 1-t+q.y*.054)
    grid, tex = {}, {}
    chip = detail.choice((0, 0, 1, 15))
    for j,row in enumerate(SKULL_GRID):
        for i,q in enumerate(row):
            if chip and i == chip and j == 6:
                q = q + Vector((.068 if i == 1 else -.068, .045, -.12))
            grid[i,j] = vertex(q)
            tex[i,j] = portrait(q)

    cavities = ((2,6,6,10),(10,6,14,10),(6,4,10,8))
    def skin(*keys):
        patch([grid[k] for k in keys], [tex[k] for k in keys])

    for j in range(16):
        for i in range(16):
            if any(x0 <= i < x1 and z0 <= j < z1 for x0,z0,x1,z1 in cavities): continue
            skin((i,j),(i+1,j),(i+1,j+1),(i,j+1))
    # 코 위쪽은 삼각형으로 좁혀 콧등을 남긴다.
    for side in (-1,1):
        a,b = 8+side*2, 8+side
        for keys in (((a,6),(b,7),(a,7)), ((a,7),(b,7),(b,8),(a,8)), ((b,7),(8,8),(b,8))):
            skin(*(keys if side < 0 else keys[::-1]))

    for x0,z0,x1,z1 in cavities:
        nose = x0 == 6
        corners = [(x0,z0),(x1,z0),(x1,z1),(x0,z1)] if not nose else [(6,4),(10,4),(10,6),(8,8),(6,6)]
        keys = []
        for (x,y),(a,b) in zip(corners,corners[1:]+corners[:1]):
            steps = max(abs(a-x),abs(b-y))
            keys.extend((x+i*(a-x)//steps, y+i*(b-y)//steps) for i in range(steps))
        ring = [grid[k] for k in keys]
        uv = [tex[k] for k in keys]
        edge = [SKULL_GRID[y][x] for x,y in keys]
        mid = sum(edge, Vector()) / len(edge)
        # 바깥에서 한 번 솟고 안으로 말려 들어가는 골연. 깊은 곳일수록 얼굴 무늬를 좁혀 읽는다.
        layers = [(.93,.048),(.82,-.036),(.72,-.44)]
        if loose: layers.insert(2,(.76,-.19))
        for scale,lift in layers:
            inner, st = [], []
            for i,v in enumerate(edge):
                d = v*.62 + (edge[i-1]+edge[(i+1)%len(edge)])*.19 - mid
                q = mid + d*scale
                q.z += lift*.63 if nose else lift + .11*d.y
                inner.append(vertex(q))
                st.append(portrait(mid + d*(scale if lift > -.1 else .45)))
            for i,v in enumerate(ring):
                patch((ring[i-1],v,inner[i],inner[i-1]), (uv[i-1],uv[i],st[i],st[i-1]))
            ring,uv = inner,st
        caps.append((ring,uv))

    # 윗니는 치조골 안에서 시작한다. 한두 자리가 비거나 끝이 닳은 앞니와 송곳니를 섞는다.
    steps = 8 if loose else 5
    for side in (-1,1):
        for k in range(4 if loose else 3):
            if detail.random() < .14: continue
            x = side*(.084 + .158*k)
            depth = 1 - 1.22*x*x
            length = detail.uniform(.27,.36) + (.036 if k == 2 else 0)
            layers = [(0,.79),(.58,1),(1,.51 if k==2 else .77)]
            if loose: layers.insert(2,(.86,.92))
            prev = None
            for h,w in layers:
                ring, st = [], []
                for j in range(steps):
                    angle = j*math.tau/steps
                    dx,dz = math.cos(angle)*w*.078, math.sin(angle)*w*.085
                    q = Vector((x+dx,-.72-h*length,depth+dz-1.65*x*dx))
                    ring.append(vertex(q))
                    st.append((s+q.x*.037,1-t-.043-.010*h+.018*dz))
                if prev is None:
                    patch(ring[::-1],st[::-1])
                else:
                    for j,v in enumerate(ring):
                        patch((prev[j-1],prev[j],v,ring[j-1]),(uv[j-1],uv[j],st[j],st[j-1]))
                prev,uv = ring,st
            patch(prev,uv)

    # 붙박이 두개골은 선반 안쪽에 묻힌다. 바닥 것은 뒤통수의 둥근 윤곽까지 보인다.
    rim = [(i,0) for i in range(16)] + [(16,i) for i in range(16)]
    rim += [(i,16) for i in range(16,0,-1)] + [(0,i) for i in range(16,0,-1)]
    def crown(v):
        q = (v.co-p)/r
        return (s + q.dot(xaxis)*.027, 1-t+.034+q.dot(zaxis)*.016)
    ring = [grid[k] for k in rim]
    layers = [(.99,.94,-.24),(.69,.64,-.72)]
    if loose: layers = [(1,.97,-.10),(.94,.87,-.41),(.72,.66,-.71),(.39,.36,-.92)]
    stride = 1 if loose else 4
    for width,height,depth in layers:
        rear = []
        for x,y in rim[::stride]:
            q = SKULL_GRID[y][x]
            rear.append(vertex(Vector((q.x*width, (q.y-.12)*height+.12, depth))))
        step = len(ring)//len(rear)
        for i,v in enumerate(rear):
            j = i*step
            for k in range(1,step):
                tri = (ring[j-k+1],ring[j-k],v)
                patch(tri, [crown(q) for q in tri])
            quad = (ring[j-step+1],ring[j-step],rear[i-1],v)
            patch(quad, [crown(q) for q in quad])
        ring = rear
    back = vertex(Vector((0,.12,-1)))
    for i,v in enumerate(ring):
        tri = (v,ring[i-1],back)
        patch(tri, [crown(q) for q in tri])

    if loose:
        dz = -.017 - min(v.co.z for v in points)
        for v in points: v.co.z += dz
    # 3개 구멍의 바닥도 기울기와 접지 보정을 마친 뒤 막는다.
    for ring,uv in caps:
        panel_face(MORTAR, [v.co for v in ring], uv)

if '--burst-bones' in argv[4:]:
    # 방과 같은 두개골을 원점에 한 개만 조각한다. 눈·코 바닥은 파편에 붙여 함께 회전시킨다.
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from burst_bones import export_bones
    sculpt_skull('burst', Vector(), 1, FACE_CENTERS[1], Vector((1,0,0)), Vector((0,0,1)), Vector((0,-1,0)), True)
    export_bones(OUT, skull_parts['burst'][0])
    sys.exit(0)

for pos,radius,center,right,top,front in pile_heads:
    sculpt_skull(BONE_STACK, pos, radius, center, right, top, front)

def relics(c, n, width, height, seed, front=False, arched=False, full=False, loose=False):
    """c는 선반 바닥의 뒤쪽 가운데. u는 선반 길이, n은 벽에서 방 쪽, up은 높이."""
    rng = random.Random(seed)
    u = up.cross(n)
    mat = LOOSE_BONES if loose else FRONT_BONES if front else BONE_STACK
    if mat not in panels:
        bm = bmesh.new()
        panels[mat] = bm, bm.loops.layers.uv.verify()
    bm, uv = panels[mat]

    def face(verts, coords):
        f = bm.faces.new(verts)
        f.smooth = True
        for loop, st in zip(f.loops, coords): loop[uv].uv = st

    def skull(p, r):
        center = rng.choice(FACE_CENTERS)
        yaw = (.38 if n.y else -.38) + rng.uniform(-.58,.58)
        pitch = rng.uniform(.08,.55)
        roll = rng.uniform(-0.42,0.42) if rng.random() < .8 else rng.choice((-1,1))*1.12
        if loose:
            yaw = rng.uniform(-.88, .88)
            pitch = rng.uniform(.36, 1.12)
            roll = rng.choice((-1,1))*rng.uniform(.35, 1.65)
        forward = n*math.cos(yaw) + u*math.sin(yaw)
        right = u*math.cos(yaw) - n*math.sin(yaw)
        vertical = up*math.cos(pitch) - forward*math.sin(pitch)
        forward = forward*math.cos(pitch) + up*math.sin(pitch)
        xaxis = right*math.cos(roll) + vertical*math.sin(roll)
        zaxis = vertical*math.cos(roll) - right*math.sin(roll)
        sculpt_skull(mat, p, r, center, xaxis, zaxis, forward, loose)

    def bone(a, b, r):
        # 마디로 갈수록 두 갈래로 부풀고 가운뎃대는 완만하게 휜다.
        axis = (b-a).normalized()
        side = axis.cross(n).normalized()
        across = axis.cross(side)
        s = rng.choice((.024,.236,.354,.466))
        prev = []
        for k,thick in ((0,.90),(.065,1.58),(.19,.83),(.52,.68),(.81,.79),(.94,1.52),(1,.89)):
            center = a.lerp(b,k) + side*(r*.55*math.sin(k*math.pi))
            row = []
            for i in range(8):
                angle = math.tau*i/8
                bulge = 1+.16*math.cos(2*angle) if k < .1 or k > .9 else 1
                row.append(bm.verts.new(center + (side*math.cos(angle)+across*math.sin(angle))*(thick*r*bulge)))
            if prev:
                for i in range(8):
                    v0, v1 = .946+i*.0025, .9485+i*.0025
                    face((prev[i-1],prev[i],row[i],row[i-1]),
                         ((last,v0),(last,v1),(s+k*.06,v1),(s+k*.06,v0)))
            else:
                cap = [(s+.01*math.cos(i*math.tau/8),.956+.01*math.sin(i*math.tau/8)) for i in range(8)]
                face(row[::-1], cap[::-1])
            prev, last = row, s+k*.06
        face(row, cap)

    def fragments(base, span, h, depth):
        # 쌓인 뼈의 단면이 두개골 밑을 받친다. 얼굴이 없는 마디 부분만 각 층에 다르게 감는다.
        layers = max(1,round(h/.17))
        x = span/2
        prev = []
        for j in range(layers+1):
            row = []
            for k in range(5):
                z = h*j/layers + (rng.uniform(-.018,.018) if j else 0)
                d = depth + rng.uniform(-.028,.02) - .035*j/layers
                row.append(bm.verts.new(base + u*(k/2-1)*x + n*d + up*z))
            if prev:
                s = rng.random()
                for k in range(4):
                    t = s + k*span/6
                    face((prev[k],prev[k+1],row[k+1],row[k]),
                         ((t,.748),(t+span/6,.748),(t+span/6,.844),(t,.844)))
            prev = row
        # 옆과 윗면도 막아 사선에서 틈 사이로 배경이 비치지 않게 한다.
        rear = [bm.verts.new(v.co - n*(v.co-base).dot(n)) for v in row]
        for k in range(4):
            t = s + k*span/6
            face((row[k],row[k+1],rear[k+1],rear[k]),
                 ((t,.844),(t+span/6,.844),(t+span/6,.75),(t,.75)))
        for i,shift in ((0,1),(4,-1)):
            a = row[i]
            b = rear[i]
            low = base - u*x*shift
            d = bm.verts.new(low+n*depth)
            f = bm.verts.new(low)
            face((b,a,d,f) if i else (a,b,f,d), ((s,.84),(s+.07,.84),(s+.07,.75),(s,.75)))

    if loose:
        skull(c, rng.uniform(.134, .159))
        side = rng.choice((-1, 1))
        for j in range(rng.randint(1, 3)):
            angle = rng.uniform(-1.25, 1.25)
            half = (u*math.sin(angle) + n*math.cos(angle))*rng.uniform(.105, .24)
            r = rng.uniform(.019, .029)
            mid = c + u*(side*(.226+.065*j)) + n*rng.uniform(-.19,.19) + up*(r*1.5-.012)
            bone(mid-half, mid+half, r)
        return

    # 선반마다 쌓인 높이와 비탈 방향을 바꾼다. 뼈가 남긴 틈에는 어두운 안쪽 면이 보인다.
    count = max(2,round(width/rng.uniform(.28,.33)))
    step = width/count
    slope = rng.choice((-1,1))
    for i in range(count):
        x = (i+.5)*step - width/2
        t = 2*x/width
        limit = height
        if arched:
            limit = math.sqrt(max(0,1.3**2-(.65+abs(x)+.09)**2))-.06
        fill = .86 + slope*t*.13 if full else .66 + slope*t*.34
        if arched: fill = rng.uniform(.62,.91)
        top = max(.22,limit*fill*rng.uniform(.84,1.05))
        radius = min(.128,step*.43,top*.38)*rng.uniform(.87,1.05)
        levels = 2 if top > radius*3.95 and (rng.random() < .73 or top > .63) else 1
        base = c + u*x
        support = min(.235, max(.055,top - radius*1.98*levels))
        depth = rng.uniform(.145,.195)
        fragments(base, step*1.02, support+radius*.35, depth)
        for j in range(levels):
            z = support + radius*(.88+1.87*j)
            shift = rng.uniform(-.022,.022) + (slope*.056 if j else 0)
            p = base + u*shift + up*z + n*(depth-.018-j*.038)
            skull(p, radius)
        # 선반 바닥과 해골 사이에 짧은 뼈를 엇갈리게 쌓고 맨 앞쪽은 돌턱 바로 위에 눕힌다.
        for j in range(2 if support > .125 else 1):
            half = min(rng.uniform(.14,.26),width/2-.02)
            offset = max(half-width/2,min(width/2-half,x+rng.uniform(-.06,.06)))
            z = rng.uniform(.032,.048) if j == 0 else support*.66
            mid = c + u*offset + up*z + n*(depth+.032)
            delta = u*half + up*rng.uniform(-1,1)*min(.095,z-.023) + n*rng.uniform(-.018,.018)
            bone(mid-delta,mid+delta,rng.uniform(.017,.028))

def arch_bones(along_y, t):
    """아치 안쪽 빈 공간은 어둡게 남기고 선반 위에 뼈를 쌓는다."""
    n = Vector((1,0,0)) if along_y else Vector((0,-1,0))
    u = up.cross(n)
    c = loc_pt(along_y, t, 0.09, 1.2)
    ashlar(c, (0.34,1.38,0.09) if along_y else (1.38,0.34,0.09))
    for i in range(5):
        a, b = math.pi*i/15, math.pi*(i+1)/15
        x0 = 1.3*math.cos(a)-0.63; x1 = 1.3*math.cos(b)-0.63
        z0 = 1.3*math.sin(a); z1 = 1.3*math.sin(b)
        pts = ((-x0,z0), (x0,z0), (x1,z1), (-x1,z1))
        panel_face(MORTAR, [c - n*.105 + u*x + up*z for x,z in pts], [(0.5+x/2.4,z/2.4) for x,z in pts])
    relics(c - n*.078 + up*.045, n, 1.22, 1.04, f'arch:{t}:{along_y}', arched=True)

def memorial(c):
    """유골함과 첨탑을 올린 독립 기둥. 촛불은 기둥 밑동 앞의 기존 자리 안에 둔다."""
    cap = 'spire' if theme in ('b','f','royal') else 'urn'
    if (round(c.x), round(-c.y)) not in stubs:   # 부러진 앞기둥은 촛불만 남긴다
        carving(cap, c, rot=(0, 0, math.pi/2 if MIRROR else 0))
    candle_cluster(wax, wax_uv, c.x+0.55, c.y-0.55, 0, 5, 1)

def bone_shelf(c, n, width, height, front=False):
    """돌턱 안쪽에 어두운 뒷면을 두고 폭과 단 높이에 맞춰 유골을 쌓는다."""
    u = up.cross(n)
    def beam(x, z, w, h):
        dims = (0.31,w,h) if n.x else (w,0.31,h)
        ashlar(c + u*x + up*z + n*0.085, dims, 0.008, front)
    beam(0, 0.075, width, 0.15)
    beam(0, height-0.075, width, 0.15)
    for side in (-1,1): beam(side*(width/2-0.075), height/2, 0.15, height-0.3)
    p = c + up*(height/2) + n*.025
    seed = rnd.random()
    panel(MORTAR, p, u, up, width-.28, height-.28)
    if height > 1.3:
        relics(c + up*.15, n, width-.30, height/2-.20, seed, full=True)
        relics(c + up*(height/2+.045), n, width-.30, height/2-.20, 1-seed)
    else:
        relics(c + up*.15, n, width-.30, height-.30, seed, front=front)
    if height > 1.3: beam(0, height/2, width-0.28, 0.09)
    # 장식은 모든 선반의 배치를 정한 뒤에 깎아 기존 선반의 위치를 유지한다.
    mouldings.append((c,n,width,height,front))

def shelf_trim(c,n,width,height,front):
    """선반 상·하단에 돌림띠를 두고 세로 기둥 끝을 넓혀 돌끼리 맞물린 그늘을 만든다."""
    u = up.cross(n)
    bm, uv = (front_stone, front_uv) if front else (stone, stone_uv)
    for z in (0.13, height-0.13):
        dims = (0.12,width+0.055,0.065) if n.x else (width+0.055,0.12,0.065)
        half = Vector(dims)*0.5
        pos = c + up*z + n*0.214
        stone_bm(bm, uv, pos-half, pos+half, chip=0.009, bevel=0.016, dent=0)
        for side in (-1,1):
            pos = c + u*side*(width/2-0.075) + up*(z + (0.08 if z < height/2 else -0.08)) + n*0.18
            half = Vector((0.09,0.10,0.05))
            stone_bm(bm, uv, pos-half, pos+half, chip=0.008, bevel=0.016, dent=0)

mouldings = []
for along_y in (True, False):
    for t in spots:
        surround(along_y, t, 1.3, 1.2)
        if along_y or t != spots[1]: arch_bones(along_y, t)
        base = bpy.data.objects.get(f'bones_{"a" if along_y else "b"}{t}')
        if base is not None:
            normal = Vector((1,0,0)) if along_y else Vector((0,-1,0))
            relics(loc_pt(along_y, t, .01, .01), normal, 1.23, base['fill_height'],
                   f'{mdef["id"]}:{MIRROR}:{base.name}', full=True)
    if ('nw' if along_y else 'ne') in gates: surround(along_y, GATE_AT, 1.8, 1.5)
    n = Vector((1,0,0)) if along_y else Vector((0,-1,0))
    # 앞벽은 창과 빠진 돌을 비워 두고 바깥쪽에 납골함을 단다.
    for t in range(3, N-3, 3):
        if ROYAL and abs(t-GATE_AT) < 3: continue
        if any(axis == (0 if along_y else 1) and abs((ty if along_y else tx)-t) < 1.06+w/2
               for tx,ty,_,w,_,axis,_ in LEAKS): continue
        c = Vector((FRONT_OUT,-t,0)) if along_y else Vector((t,-FRONT_OUT,0))
        bone_shelf(c, n, 2.04, 1.27, front=True)
        if t % 6 == 3:
            p = c + n*0.045
            candle_cluster(wax, wax_uv, p.x, p.y, 1.27, 5, 1)

# 왕의 묘실. 높이가 있는 소품은 벽과 기존 기둥 위에만 올려 길을 비워 둔다.
def royal_hall():
    metal = bmesh.new(); uv = metal.loops.layers.uv.verify()
    iron = bmesh.new(); iuv = iron.loops.layers.uv.verify()
    coals = bmesh.new(); cuv = coals.loops.layers.uv.verify()
    fuel = random.Random("crypt:brazier")
    def gilt(c, size):
        half = Vector(size)*0.5
        stone_bm(metal, uv, c-half, c+half, chip=0.004, bevel=0.015, dent=0)

    def brazier(c):
        # 두꺼운 주철 잔에 황동 띠와 굽은 살을 두른다. 불씨 기준 높이는 그대로 둔다.
        # 예전 잔의 9단 × 16점만큼만 방 난수를 진행해 뒤에 배치할 석비와 심지를 보존한다.
        for _ in range(9*16): rnd.random()
        layout_state = rnd.getstate()
        lathe_bm(iron, iuv, c.x, c.y, [(r,c.z+z) for r,z in (
            (0,-0.04),(0.33,-0.04),(0.34,0.025),(0.31,0.07),(0.19,0.10),
            (0.14,0.16),(0.14,0.21),(0.19,0.26),(0.31,0.32),(0.40,0.42),
            (0.45,0.54),(0.48,0.56),(0.48,0.60),(0.46,0.625),(0.405,0.625),
            (0.39,0.55),(0.30,0.43),(0,0.43))], seg=40, wobble=0.008)
        for z,r in ((0.045,0.334),(0.19,0.156),(0.53,0.453)):
            lathe_bm(metal, uv, c.x, c.y, [(r+dr,c.z+z+dz) for dr,dz in
                     ((-0.022,-0.022),(0,-0.015),(0.006,0.01),(-0.014,0.021))], seg=32)
        rnd.setstate(layout_state)
        for j in range(12):
            a = j*math.tau/12
            d = Vector((math.cos(a), math.sin(a), 0))
            prev = c+d*0.17+up*0.25
            for r,z in ((0.33,0.32),(0.419,0.42),(0.46,0.526)):
                pt = c+d*r+up*z
                _cone(iron, prev, pt-prev, 0.031, 0.027, (pt-prev).length+0.004)
                prev = pt
            _cone(metal, prev, d, 0.042, 0.022, 0.043)
            if j%3 == 0:
                _cone(iron, prev, up+d*0.35, 0.063, 0.041, 0.14)
                _cone(iron, prev+up*0.13+d*0.045, up-d*0.32, 0.043, 0.005, 0.115)
        # 숯덩이마다 기울기와 크기를 달리해 틈 사이로 불씨가 드러난다.
        for j in range(27):
            a = j*2.39996
            dist = 0.344*math.sqrt(j/26)
            at = c + Vector((math.cos(a)*dist, math.sin(a)*dist, 0.635-dist*0.20+fuel.uniform(-0.024,0.024)))
            for v in bmesh.ops.create_icosphere(coals, subdivisions=1, radius=fuel.uniform(0.088,0.126))['verts']:
                v.co.z *= 0.76
                v.co = at + v.co*fuel.uniform(0.78,1.14)
        TORCH_TIPS.append((round(c.x,3), round(-c.y,3), round(c.z+0.65,3)))

    def banner(c, n, w, h, front=False):
        # 가로 봉에 걸린 천. 세로 주름이 끝으로 갈수록 벌어지고 가운데 끝은 길게 늘어진다.
        u = up.cross(n)
        _cone(metal, c-u*(w/2+0.12), u, 0.045, 0.045, w+0.24)
        rng = random.Random(f'banner:{tuple(c)}')
        tears = [(rng.uniform(.05,.95),rng.uniform(.085,.22)) for _ in range(5)]
        def fold(s, t):
            f = (0.04+0.045*t)*math.sin(s*math.tau*3)
            hem = .023*math.sin(57*s)+.014*math.sin(119*s)
            hem += max(d*max(0,1-abs(s-a)*26) for a,d in tears)
            drop = t*(h - 0.32*abs(2*s-1) - h*hem)
            return c + u*((s-0.5)*w) + n*(f+0.04+t*0.05) - up*drop
        for j in range(64):
            a, b = j/64, (j+1)/64
            panel_face(FRONT_VELVET if front else VELVET, (fold(a,1), fold(b,1), fold(b,0), fold(a,0)), ((a,0),(b,0),(b,1),(a,1)))
        crest(c + n*0.17 - up*(h*0.38), u, up, w*0.32, front)

    # 왕좌의 등받이는 북동쪽 뾰족 아치 안으로 들이고 팔걸이 앞끝은 벽 칸에 맞춘다.
    x = GATE_AT
    for w, depth, z in ((1.8,0.94,0.09), (1.63,0.84,0.26), (1.48,0.76,0.43)):
        ashlar(Vector((x,-0.015,z)), (w,depth,0.17))
    ashlar(Vector((x,0.05,1.41)), (1.63,0.3,2.0))
    panel(VELVET, Vector((x,-0.12,1.48)), Vector((1,0,0)), up, 1.4, 1.92)
    panel(VELVET, Vector((x,-0.25,0.53)), Vector((1,0,0)), Vector((0,1,0)), 1.23, 0.39)
    crest(Vector((x,-0.15,1.8)), Vector((1,0,0)), up, 0.55)
    for side in (-1,1):
        sx = x + side*0.7
        ashlar(Vector((sx,-0.24,0.69)), (0.21,0.44,0.43))
        gilt(Vector((sx,-0.25,0.94)), (0.24,0.46,0.1))
        gilt(Vector((sx,-0.14,1.68)), (0.1,0.1,1.47))
        candle_cluster(wax, wax_uv, sx, -0.34, 0.99, 4, 1)
    carving('canopy', (x,-.165,2.32))

    for along_y in (True, False):
        n = Vector((1,0,0)) if along_y else Vector((0,-1,0))
        u = up.cross(n)
        for side in (-1,1):
            # 뒤 문에는 장막, 앞 문에는 불붙은 돌기둥과 짧은 깃발.
            a = GATE_AT + side*2.27
            banner(loc_pt(along_y, a, 0.35, 2.96), n, 1.14, 2.52)
            p = n*((FRONT_IN+FRONT_OUT)/2) + u*(-a if along_y else a)
            ashlar(p + up*0.86, (0.87,0.87,1.72), front=True)
            gilt(p + up*1.7, (0.96,0.96,0.1))
            banner(p + n*0.46 + up*1.58, n, 0.8, 1.4, front=True)
            brazier(p + up*1.76)

    for tx, ty in memorials:
        if math.hypot(tx-GATE_AT, ty-GATE_AT) < 12:   # 중앙 문장 좌우로 멀리 선 두 기둥(화면 양끝)
            p = Vector((tx,-ty,0))
            for w, z, h in ((0.96,0.1,0.2), (0.83,0.27,0.14), (0.72,0.86,1.04), (0.95,1.46,0.16)):
                ashlar(p + up*z, (w,w,h))
            gilt(p + up*1.35, (0.86,0.86,0.08))
            for n in (Vector((1,0,0)), Vector((0,-1,0))):
                crest(p + n*0.38 + up*0.86, up.cross(n), up, 0.33)
            brazier(p + up*1.54)
        else: memorial(Vector((tx,-ty,0)))
    face_uv(metal, metal.faces, uv, 1.2)
    mesh_obj('regalia', metal, GOLD)
    face_uv(iron, iron.faces, iuv, 0.94)
    mesh_obj('brazier', iron, IRON)
    face_uv(coals, coals.faces, cuv, 0.45)
    mesh_obj('brazier_coals', coals, flat('coals', (0.12,0.08,0.055,1)))

if ROYAL: royal_hall()
else:
    for tx, ty in memorials: memorial(Vector((tx,-ty,0)))
for (tx,ty), high in wall_heights.items():
    for dx, dy in ((1,0),(0,1)):
        if high < 1.85 or (tx+dx,ty+dy) not in open_set or (tx+ty)%2: continue
        n = Vector((dx,-dy,0))
        bone_shelf(Vector((tx,-ty,0)) + n*0.49, n, 0.98, 1.68)

for moulding in mouldings: shelf_trim(*moulding)
face_uv(stone, stone.faces, stone_uv, 1.65)
mesh_obj('lid_crypt', stone, TRIM)

def scatter_bones():
    """벽과 석관 주변에만 흩어 놓고 중앙 문장과 출입로는 비운다."""
    rng = random.Random(f"bones:{mdef['id']}:{MIRROR}")
    mid = (N-1)*.5
    candidates = near_wall[:]
    rng.shuffle(candidates)
    # 뒤쪽 기둥 근처는 횃불이 뼈의 윤곽을 비추는 자리다.
    for tx,ty,_ in TORCH_TIPS:
        if min(tx,ty) >= 1.5: continue
        t = max(tx,ty)
        k = round(t + (1 if t < mid else -1))
        candidates.insert(0, (2,k) if tx < ty else (k,2))
    placed = []
    for x,y in candidates:
        if (x,y) not in open_set or min(abs(x-mid), abs(y-mid)) < 2.5 or not far((x,y), 2): continue
        if any((x-a)**2+(y-b)**2 < 6 for a,b in placed): continue
        pos = Vector((x+rng.uniform(-.14,.14), -y+rng.uniform(-.14,.14), 0))
        relics(pos, Vector((1,-1,0)).normalized(), 0, 0, rng.getrandbits(32), loose=True)
        placed.append((x,y))
        if len(placed) == N*2//3: break

scatter_bones()
if front_stone.verts: mesh_obj('front_shelves', front_stone, FRONT)
else: front_stone.free()
if wax.verts: mesh_obj('crypt_wax', wax, WAX)
else: wax.free()
for mat, (bm, _) in panels.items():
    obj = mesh_obj('lid_inlay', bm, mat)
    if mat in (BONE_STACK, FRONT_BONES): simplify_prop(obj, .36)
for mat, (heads, _) in skull_parts.items(): mesh_obj('lid_skulls', heads, mat)
rnd = _main_rnd

# ── 빛(굽기용 — 고른 하늘 + 왼쪽 위 약한 해) ──
sun = bpy.data.lights.new('sun', 'SUN'); sun.energy = 0.0; sun.angle = math.radians(10)
so = bpy.data.objects.new('sun', sun); sc.collection.objects.link(so); so.rotation_euler = (math.radians(38), 0, math.radians(-125))   # 화면 뒤 위에서 — 두 벽 안쪽 면이 다 빛을 받게

# ── 카메라 ──
s = (HB / 2 - H - 16) / 16; tc = s / 2; target = Vector((tc, -tc, 0))
d = Vector((-math.cos(math.radians(30)) / math.sqrt(2), math.cos(math.radians(30)) / math.sqrt(2), -math.sin(math.radians(30)))).normalized()
cam = bpy.data.cameras.new('cam'); cam.type = 'ORTHO'; cam.ortho_scale = W / K; cam.clip_end = 600
co = bpy.data.objects.new('cam', cam); sc.collection.objects.link(co); co.location = target - d * 250
co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler(); sc.camera = co

# ── 모양 낡음(2026-11-22 "벽과 기둥은 아직 새것 느낌"): 큰 돌 덩어리를 복셀로 다시 짜고(모서리 둥글게) 월드 좌표 잡음으로 밀고 당김(표면 울퉁불퉁·모서리 떨어짐) ──
tex_big = bpy.data.textures.new('wear_big', 'VORONOI'); tex_big.noise_scale = 0.35; tex_big.distance_metric = 'DISTANCE'
tex_fine = bpy.data.textures.new('wear_fine', 'CLOUDS'); tex_fine.noise_scale = 0.12; tex_fine.noise_depth = 3
def wear(o, voxel=0.045, big=0.07, fine=0.025):
    bpy.context.view_layer.objects.active = o
    md = o.modifiers.new('rm', 'REMESH'); md.mode = 'VOXEL'; md.voxel_size = voxel; md.use_smooth_shade = False
    bpy.ops.object.modifier_apply(modifier=md.name)
    for t, k, mid in ((tex_big, big, 0.6), (tex_fine, fine, 0.5)):
        d = o.modifiers.new('ds', 'DISPLACE'); d.texture = t; d.texture_coords = 'GLOBAL'; d.strength = k; d.mid_level = mid
        bpy.ops.object.modifier_apply(modifier=d.name)
    uv_box(o, 2.5)
heavy = [o for o in STRUCT if o.data.materials and o.data.materials[0] in (WALL, TRIM, FRONT) and max(o.dimensions) > 0.25 and not o.name.startswith(('wall_', 'front_', 'pa', 'pb', 'drum', 'pbase', 'pcap', 'blk', 'grate', 'door', 'sarc', 'lid', 'urn'))]   # 돌을 하나씩 쌓은 덩어리는 다시 깎지 않음(복셀 다시 짓기는 정점이 수십 배)
print('wear', len(heavy), flush=True)
for o in heavy:
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    wear(o)

# ── 내보내기(실시간 3D 시험판) ──
import struct
TEXMAP = {'floor': 'monastery_stone_floor', 'grave_slab': 'grave_slab', 'front_bones': 'bone_stack', 'loose_bones': 'bone_stack',
          'royal_seal': 'royal_seal', 'royal_velvet': 'royal_velvet', 'gilt': 'rock_surface',
          'front_seal': 'royal_seal', 'front_velvet': 'royal_velvet',
          'wall': 'rock_surface', 'trim': 'rock_surface', 'rubble': 'rock_surface', 'front': 'rock_surface', 'wood': 'dark_wooden_planks', 'iron': 'rusty_metal_04',
          'bone_stack': 'bone_stack', 'bone_pile': 'bone_pile', 'shroud': 'burial_shroud', 'wax': 'candle_wax'}   # 뒤 넷 = 직접 만든 질감(게임이 own PNG 로 읽음 — 원본 jpg 없음)
GAME_COL = {'iron': (0.42, 0.36, 0.32, 1), 'wood': (0.95, 0.9, 0.85, 1),    # 질감에 곱할 색(Blender 재질 색이 질감에 이어져 있어 따로)
            'floor': (0.76, 0.81, 0.86, 1),
            'wall': (0.66, 0.62, 0.58, 1), 'front': (0.66, 0.62, 0.58, 1), 'trim': (0.56, 0.53, 0.5, 1),
            'rubble': (0.56, 0.53, 0.5, 1),
            # 납골당 소품: 질감이 돌보다 밝아 0.8 이면 주인공 빛 아래 하얗게 떴다(2026-12-04 캡처) — 돌벽(0.66)쯤으로
            'bone_stack': (0.62, 0.58, 0.52, 1), 'bone_pile': (0.64, 0.6, 0.54, 1), 'shroud': (0.52, 0.5, 0.46, 1), 'wax': (0.8, 0.76, 0.66, 1)}
def wstr(f, t):
    b = t.encode('utf-8'); f.write(struct.pack('<i', len(b))); f.write(b)
def floor_joints():
    """게임의 바닥 질감에서 주변보다 어두운 줄눈을 찾는다. Blender 픽셀 원점은 UV와 같다."""
    rel = os.path.join('monastery_stone_floor', 'diff.png')
    own = os.path.join(os.path.dirname(MAPJ), '..', '..', 'OwnAssets', 'r3d', 'tex', rel)
    path = own if os.path.isfile(own) else os.path.join(TEX, 'monastery_stone_floor', 'diff.jpg')
    tex = img(path, nc=True)
    tex.scale(128, 128)
    rgb = np.array(tex.pixels[:]).reshape(128, 128, 4)[:, :, :3]
    bpy.data.images.remove(tex)
    gray = rgb @ [.299, .587, .114]
    bed = sum(np.roll(gray, k, axis) for k in (-4, 4) for axis in (0, 1))*.25
    # 얇은 틈이 격자점 사이로 빠지지 않도록 가장 깊은 부분을 주변 한 픽셀까지 반영한다.
    joint = np.clip((bed-gray-.018)*9, 0, 1)
    return np.maximum.reduce([np.roll(joint, (y,x), (0,1)) for y in (-1,0,1) for x in (-1,0,1)])

def worn_floor(bm):
    """기존 UV를 따라 윗면만 나눈다. 넓게 꺼진 곳과 돌 표면의 얕은 굴곡은 부드럽게 잇는다."""
    top = max(bm.faces, key=lambda f: f.normal.z)
    bmesh.ops.subdivide_edges(bm, edges=list(top.edges), cuts=N*8-1, use_grid_fill=True)
    joints = floor_joints()
    uv = bm.loops.layers.uv.active
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z > .99:
            f.smooth = True
    for v in bm.verts:
        x, y, z = v.co
        if z < -.001: continue
        rim = min(x+.5, FRONT_OUT-x, .5-y, FRONT_OUT+y)
        basin = noise((x*.63, y*.63, 1.4))
        chip = noise((x*1.8, y*1.8, 4.6))
        grain = noise((x*3.4, y*3.4, 5.1))
        u, w = next(lp[uv].uv for lp in v.link_loops if lp.face.smooth)
        joint = joints[int((w%1)*128), int((u%1)*128)]
        depth = max(0, min(.032, .009 + .016*basin + .009*chip + .004*grain + .015*joint))
        v.co.z = -depth * min(1, max(0, rim*2))
    bm.normal_update()

def weather_masonry(bm):
    """아치와 문을 뚫은 뒤, 보이는 큰 벽돌 면에 결을 따라 깎인 턱과 패임을 만든다."""
    bm.normal_update()
    faces = [f for f in bm.faces if len(f.verts) == 4 and f.calc_area() > .095
             and max(f.normal.x,-f.normal.y,f.normal.z) > .96
             and min(e.calc_length() for e in f.edges) > .16]
    if not faces: return
    # 기존 이음새를 건드리지 않도록 새로 생긴 안쪽 고리만 변형한다.
    border = set(bm.verts)
    bmesh.ops.inset_individual(bm, faces=faces, thickness=.056, depth=0, use_interpolate=True)
    bm.normal_update()
    for v in bm.verts:
        if v in border: continue
        x,y,z = v.co
        grain = math.sin(8*x-5*y+3*z) + .65*math.sin(27*x+19*y+31*z)
        v.co += v.normal*(.005 + .010*grain)

groups = {}
for o in sc.objects:
    if o.type != 'MESH' or o.hide_render: continue
    me = o.data
    if not me.polygons: continue
    me = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    me.transform(o.matrix_world)
    bm = bmesh.new(); bm.from_mesh(me)
    if o == floor:
        worn_floor(bm)
    elif o.name.startswith(('wall_', 'front_', 'blk')) and o.data.materials[0] in (WALL, FRONT):
        weather_masonry(bm)
    bmesh.ops.triangulate(bm, faces=bm.faces[:]); bm.to_mesh(me); bm.free()
    has_uv = len(me.uv_layers) > 0
    if has_uv: me.calc_tangents()
    mats = [m.name if m else 'none' for m in o.data.materials] or ['none']
    for poly in me.polygons:
        mname = mats[min(poly.material_index, len(mats) - 1)]
        if mname == 'blood': continue   # 핏자국은 게임이 따로 그림
        g = groups.setdefault(mname, ([], [], {}))
        for li in poly.loop_indices:
            lp = me.loops[li]; v = me.vertices[lp.vertex_index]
            nrm = lp.normal if poly.use_smooth else poly.normal
            if has_uv:
                t = lp.tangent; sign = lp.bitangent_sign; uv = me.uv_layers.active.data[li].uv
            else:
                t = Vector((1, 0, 0)); sign = 1.0; uv = (v.co.x / 2.4, v.co.y / 2.4)
            vv = (v.co.x, v.co.y, v.co.z, nrm.x, nrm.y, nrm.z, t.x, t.y, t.z, sign, uv[0], uv[1])
            key = tuple(round(c, 4) for c in vv)   # 같은 정점은 하나로(인덱스 공유 — 파일·정점 버퍼가 몇 배 준다)
            i = g[2].get(key)
            if i is None: i = g[2][key] = len(g[0]); g[0].append(vv)
            g[1].append(i)
    o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh_clear()
os.makedirs(OUT, exist_ok=True)
json.dump({'torches': TORCH_TIPS, 'leaks': LEAKS, 'candles': CANDLES}, open(os.path.join(OUT, 'torches.json'), 'w', encoding='utf-8'))   # 횃불 불꽃 자리(Tx, Ty, 높이 — 하위 칸)·앞벽 새는 빛 자리·납골당 촛불 심지 끝
with open(os.path.join(OUT, 'room.r3d'), 'wb') as f:
    groups.setdefault('gilt', ([], [], {}))
    f.write(b'R3D2'); f.write(struct.pack('<i', len(carvings)))
    for name, *transform in carvings:
        wstr(f, name)
        f.write(struct.pack('<9f', *transform))
    f.write(struct.pack('<i', len(groups)))
    for mname, (verts, idx, _) in groups.items():
        m = bpy.data.materials.get(mname)
        tex = TEXMAP.get(mname)
        diff = f'r3d/tex/{tex}/diff.jpg' if tex else ''
        nor = f'r3d/tex/{tex}/nor.jpg' if tex and tex not in ('royal_seal', 'royal_velvet') else ''
        col = (1, 1, 1, 1)
        if m and m.use_nodes and 'Principled BSDF' in m.node_tree.nodes:
            bc = m.node_tree.nodes['Principled BSDF'].inputs['Base Color']
            if not bc.is_linked: col = tuple(bc.default_value)
            em = m.node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value
            if em > 0: col = (col[0] * 4, col[1] * 4, col[2] * 4, 1)   # 불꽃: 밝게(시험판)
        col = GAME_COL.get(mname, col)
        if mname == 'gilt' and not ROYAL: col = (.72,.635,.48,1)
        wstr(f, mname); wstr(f, diff); wstr(f, nor); f.write(struct.pack('<4f', *col)); f.write(struct.pack('<f', 0.8))
        f.write(struct.pack('<ii', len(verts), len(idx)))
        for vv in verts: f.write(struct.pack('<12f', *vv))
        f.write(struct.pack(f'<{len(idx)}i', *idx))
        print('mat', mname, len(verts), flush=True)
print('exported', sum(len(v[0]) for v in groups.values()), 'verts', flush=True)
