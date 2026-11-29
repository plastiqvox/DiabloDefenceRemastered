# 실시간 3D 배경 방 짓기(2026-11-22 시험판 → 2026-11-23 성당 방 전부): 실제 크기 방을 규칙 배치로 짓고(고딕 대성당 — CC0 질감), 게임 방 메시(room.r3d)로 내보낸다.
# 배치 = 게임 맵 데이터(Data/maps/<id>.json 의 layout.place) + 막힌 칸(그 맵 그림 폴더 arena.json 의 cells). 원작 그림은 쓰지 않는다.
# 실행: blender -b -P export_room.py -- <arena.json> <map.json> <질감 폴더> <출력 폴더> [--mirror]
#   질감 폴더 = <이름>/diff.jpg·nor.jpg(Poly Haven CC0 — README). 출력 = <출력 폴더>/room.r3d(질감 경로는 자원 뿌리 기준 r3d/tex/<이름>/…).
import bpy, bmesh, json, math, os, random, re, sys
import numpy as np
from mathutils import Euler, Vector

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
# 돌 안에 또 줄눈이 지나가 얇은 판을 쌓은 상자 더미처럼 보였다. 긴 앞 턱만 줄눈 있는 벽 질감(LEDGE). 게임 색은 GAME_COL
WALL = pbr('wall', 'rock_surface', (0.66, 0.62, 0.58, 1))
TRIM = pbr('trim', 'rock_surface', (0.56, 0.53, 0.5, 1))
# 앞 두 변 벽(2026-11-29): 벽 돌과 같은 질감이지만 재질 이름이 따로 — 게임이 법선 빛에서 뺀다(카메라 쪽 면이 방 안 빛을 등져 새까맣게 보였다. RoomMeshRenderer)
FRONT = pbr('front', 'rock_surface', (0.66, 0.62, 0.58, 1))
LEDGE = pbr('ledge', 'stone_block_wall', (0.86, 0.83, 0.79, 1))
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
# ── 바닥(바닥 패스) ──
floor = box('floor', (-0.5, -(N - 0.5), -0.2), (N - 0.5, 0.5, 0.0), FLOOR, uv=2.25, struct=False)

# ── 뒤 두 벽(칸 안 얇게): 왼쪽 위 = tx 0 칸(X −0.5..0.1), 오른쪽 위 = ty 0 칸(Y −0.1..0.5) ──
gates = {g['side'] for g in mdef['layout'].get('gates', [])}
GATE = (14.5, 17.5)   # 문 자리(하위 칸 15·16 + 테두리)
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
        v = rnd.choice([v for v in newv if v.is_valid]); v.co += (Vector(c) - v.co) * rnd.uniform(0.15, 0.35)
    off = (rnd.random(), rnd.random())
    faces = {f for v in newv if v.is_valid for f in v.link_faces}
    for f in faces:
        ax = max(range(3), key=lambda i: abs(f.normal[i]))
        for lp in f.loops:
            p = lp.vert.co; u, w = {0: (p.y, p.z), 1: (p.x, p.z), 2: (p.x, p.y)}[ax]
            lp[uvl].uv = (u / 2.4 + off[0], w / 2.4 + off[1])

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

def masonry(name, base, u, n, s0, s1, d0, d1, height, mat, courses=None, top_loss=0.28, holes=0.04, mortar=True):
    """벽 하나: base + u·s + n·d + z. s0..s1 을 따라, d0(뒤)..d1(앞) 두께, 높이 height. 돌 = mat, 뒤 줄눈 판 = MORTAR(mortar 거짓이면 없음)."""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    if courses is None:
        courses = []; z = 0.0
        while z < height - 0.15:
            h = rnd.uniform(0.3, 0.46); h = min(h, height - z); courses.append((z, z + h)); z += h
    g = 0.022
    for ci, (z0, z1) in enumerate(courses):
        top = ci == len(courses) - 1; second = ci == len(courses) - 2
        sa = s0 - rnd.uniform(0, 0.5) if ci % 2 else s0
        while sa < s1:
            sb = min(s1, sa + rnd.uniform(0.45, 0.95))
            if (top and rnd.random() < top_loss) or (second and rnd.random() < top_loss * 0.35):
                sa = sb; continue
            out = rnd.uniform(-0.02, 0.03)
            if rnd.random() < holes: out = -0.2      # 빠진 돌(움푹)
            if rnd.random() < 0.05: out = 0.07       # 튀어나온 돌
            a_ = max(sa, s0) + g / 2; b_ = sb - g / 2
            if b_ - a_ > 0.08:
                p0 = Vector(base) + u * a_ + n * d0; p1 = Vector(base) + u * b_ + n * (d1 + out)
                lo = (min(p0.x, p1.x), min(p0.y, p1.y), z0 + g / 2); hi = (max(p0.x, p1.x), max(p0.y, p1.y), z1 - g / 2 + rnd.uniform(-0.015, 0.015))
                stone_bm(bm, uvl, lo, hi)
            sa = sb
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o); me.materials.append(mat); STRUCT.append(o)
    if not mortar: return o, courses
    # 뒤 줄눈 판(앞면이 돌 앞면보다 0.05 뒤)
    p0 = Vector(base) + u * s0 + n * d0; p1 = Vector(base) + u * s1 + n * (d1 - 0.05)
    box(name + '_mortar', (min(p0.x, p1.x), min(p0.y, p1.y), 0), (max(p0.x, p1.x), max(p0.y, p1.y), height - 0.5), MORTAR)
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
if 'nw' in gates: niche_a(15.5, w=1.8, spring=1.5, through=True)
if 'ne' in gates: niche_b(15.5, w=1.8, spring=1.5, through=True)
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
if 'nw' in gates: split_mortar('wall_a_mortar', True, 15.5)
if 'ne' in gates: split_mortar('wall_b_mortar', False, 15.5)
print('masonry walls', len(wa.data.polygons), len(wb.data.polygons), flush=True)
# 문 통로 안쪽은 어둠(통로 뒤 막음판 — 검게)
if 'nw' in gates: box('void_a', (-0.5, -16.6, 0), (-0.45, -14.4, 2.9), VOID, struct=True)
if 'ne' in gates: box('void_b', (14.4, 0.45, 0), (16.6, 0.5, 2.9), VOID, struct=True)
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
if 'nw' in gates: arch_door('gdoor_a', True, 15.5)
if 'ne' in gates: arch_door('gdoor_b', False, 15.5)
# 벽기둥·처마돌·횃불(칸 안 — tx 0 칸은 X ≤ 0.45, ty 0 칸은 Y ≥ −0.45)
pil = [t + 1.5 for t in spots] + [GATE[0] - 0.5, GATE[1] + 0.5]
# 벽 횃불(2026-11-24 "등불이 LED 전구처럼 보임 — 횃불이면"): 벽기둥 앞면 쇠 판 + 내민 팔·받침 고리 + 바깥으로 기운 나무 자루 + 헝겊 머리.
# 불꽃은 메시로 두면 멈춰 있어 이글거리지 않는다("불이 매쉬로 고정") — 머리 끝 자리만 torches.json 으로 내보내 게임이 불 그림(움직임)·일렁이는 빛을 그린다
TORCH = {k: bmesh.new() for k in ('wood', 'iron')}
TORCH_TIPS = []
def _cone(bm, base, d, r1, r2, h, seg=8):
    r = bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r1, radius2=r2, depth=h)
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    for v in r['verts']: v.co = q @ (v.co + Vector((0, 0, h / 2))) + base
def torch(x, y, out):
    P = Vector((x, y, 0.0)); up = Vector((0, 0, 1)); side = Vector((-out.y, out.x, 0))
    bm = TORCH['iron']; uvl = bm.loops.layers.uv.verify()
    a = P + out * 0.02 + up * 1.6
    lo = [min(a[i] - out[i] * 0.025 - side[i] * 0.06, a[i] + out[i] * 0.025 + side[i] * 0.06) for i in range(2)]
    hi = [max(a[i] - out[i] * 0.025 - side[i] * 0.06, a[i] + out[i] * 0.025 + side[i] * 0.06) for i in range(2)]
    stone_bm(bm, uvl, (lo[0], lo[1], 1.45), (hi[0], hi[1], 1.78), chip=0.004, bevel=0.008, dent=0.0)   # 벽 판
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
    if i % 2 == 0:
        torch(0.42, -t, Vector((1, 0, 0))); torch(t, -0.42, Vector((0, -1, 0)))
for k, m in (('wood', WOOD), ('iron', IRON)):
    b = TORCH[k]
    if k == 'wood': uvl = b.loops.layers.uv.verify(); face_uv(b, b.faces, uvl, 0.6, long_axis=2)
    if b.verts: mesh_obj(f'torch_{k}', b, m)
    else: b.free()
# 처마돌은 무너진 윗줄과 어울리지 않아 뺐다(2026-11-22 돌 쌓기)
# 십자가 하나(오른쪽 위 벽 첫 벽감 너머 두 번째)
if len(spots) > 1:
    x = spots[1]; box('cv', (x - 0.06, -0.12, 0.9), (x + 0.06, -0.06, 1.95), IRON); box('ch', (x - 0.32, -0.12, 1.5), (x + 0.32, -0.06, 1.62), IRON)

# ── 앞 두 변: 낮은 돌 턱(바닥 패스) ──
for _st in (False,):   # 앞 턱은 바닥 패스만(겹쳐 두면 겹친 면 그림자가 꼬여 바둑판이 됨)
    box('ledge_r', (N - 2.5, -(N - 0.5), 0), (N - 0.5, 0.5, 0.28), LEDGE, struct=_st)
    box('ledge_l', (-0.5, -(N - 0.5), 0), (N - 0.5, -(N - 2.5), 0.28), LEDGE, struct=_st)

# ── 앞 두 변 벽(2026-11-29 사용자 "7시·4시 방향 끝을 벽으로 감싸는 게 나을 것 같다 — 마감이 이상함", 높이는 "허리 높이 무너진 벽"):
# 턱 위 방 쪽 가장자리에 돌벽(재질 front — 게임이 법선 빛에서 빼 바닥처럼 서 있는 자리로 빛을 받는다). 카메라와 방 사이에 서므로 높이를 FRONT_H 안팎(화면 40px 남짓)으로 낮게 — 뒤 바닥·유닛을 거의 가리지 않는다.
# 몇 칸씩 끊어 높이를 달리 쌓아 윗선이 계단처럼 무너지고, 가끔 깊게 무너진 자리. 문 자리(se·sw — 하위 칸 15·16)는 비우고 양옆을 조금 높여 문설주처럼.
# 보이는 면은 바깥(카메라 쪽)이라 masonry 의 앞(d1)이 바깥이다. 막힘·걷기는 그대로(턱 칸은 원래 못 감)
FRONT_H = 0.85   # 주인공 그림(64px)의 허리쯤 — 1.0 은 마지막 줄에 선 주인공 다리를 거의 다 가렸다
FRONT_IN, FRONT_OUT = N - 2.45, N - 1.85   # 벽 두께(안쪽 면 = 마지막 걷는 칸 가장자리 바로 바깥)
def front_wall(tag, along_y, gate):
    u, n = (Vector((0, -1, 0)), Vector((1, 0, 0))) if along_y else (Vector((1, 0, 0)), Vector((0, -1, 0)))
    s_end = FRONT_OUT if along_y else FRONT_IN   # 앞 모서리: 오른쪽 아래 벽이 바깥 끝까지, 왼쪽 아래 벽은 그 안쪽 면에서 멈춤
    runs = [(-0.5, 14.5), (16.5, s_end)] if gate else [(-0.5, s_end)]
    k = 0
    for ri, (r0, r1) in enumerate(runs):
        s = r0
        while s < r1 - 0.05:
            e = min(r1, s + rnd.uniform(1.4, 3.2))
            if r1 - e < 0.8: e = r1
            h = FRONT_H * rnd.uniform(0.75, 1.25)
            if rnd.random() < 0.15: h = FRONT_H * rnd.uniform(0.65, 0.75)     # 깊게 무너진 자리(더 낮으면 윗줄 돌 빠짐과 겹쳐 벽이 거의 사라졌다)
            if gate and ((ri == 0 and e >= r1) or (ri == 1 and s <= r0)):
                h = FRONT_H * rnd.uniform(1.35, 1.5)                          # 문설주
            k += 1
            masonry(f'front_{tag}{k}', (0, 0, 0), u, n, s, e, FRONT_IN, FRONT_OUT, h, FRONT, top_loss=0.3, holes=0.03, mortar=False)   # 낮은 벽은 줄눈 판(거의 검정)이 끝·무너진 자리에서 검은 상자로 드러나 뺐다
            s = e
front_wall('r', True, 'se' in gates)
front_wall('l', False, 'sw' in gates)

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
    bm.verts.ensure_lookup_table(); n0 = len(bm.verts)
    stone_bm(bm, uvl, (-sx / 2, -sy / 2, -sz / 2), (sx / 2, sy / 2, sz / 2), chip=s * 0.22, bevel=s * 0.12, dent=0.8)
    bm.verts.ensure_lookup_table()
    rot = Euler((rnd.uniform(-0.3, 0.3), rnd.uniform(-0.3, 0.3), rnd.uniform(0, 6.28))).to_matrix()
    for v in bm.verts[n0:]:
        if v.is_valid: v.co = rot @ v.co + Vector((x, y, sz * (0.5 - sink)))

def brick_bm(bm, uvl, x, y, z, ang, tilt=0.25, k=1.0):
    """벽돌 하나(벽 돌과 같은 모양·질감, 조금 작게): z = 밑면 높이, ang = 바닥 방향 회전, tilt = 기울기 한도(라디안)."""
    sx, sy, sz = rnd.uniform(0.3, 0.5) * k, rnd.uniform(0.17, 0.26) * k, rnd.uniform(0.12, 0.2) * k
    bm.verts.ensure_lookup_table(); n0 = len(bm.verts)
    stone_bm(bm, uvl, (-sx / 2, -sy / 2, -sz / 2), (sx / 2, sy / 2, sz / 2), chip=0.016, bevel=0.02, dent=0.35)
    bm.verts.ensure_lookup_table()
    rot = Euler((rnd.uniform(-tilt, tilt), rnd.uniform(-tilt, tilt), ang)).to_matrix()
    for v in bm.verts[n0:]:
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
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    for along_x, group in ((True, xcells), (False, ycells)):
        def al(c): return c[0] if along_x else c[1]
        def cr(c): return c[1] if along_x else c[0]
        def put(a0, a1, k, z0, z1, out0, out1, top_cut):
            # a0..a1 잇는 축(하위 칸 좌표), k = 다른 축 칸, z0..z1 높이 → Blender 상자
            c0, c1 = k - 0.5 + g / 2 - out0, k + 0.5 - g / 2 + out1
            if along_x: lo, hi = (a0, -c1, z0), (a1, -c0, z1 - top_cut)
            else: lo, hi = (c0, -a1, z0), (c1, -a0, z1 - top_cut)
            stone_bm(bm, uvl, lo, hi, chip=0.018, bevel=0.022, dent=0.12)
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
                    if sa > s0: put(s0 + g / 2, sa - g / 2, k, z0 + g / 2, z1 - g / 2, rnd.uniform(-0.01, 0.015), rnd.uniform(-0.01, 0.015), 0.0)
                    while sa < s1 - 0.01:
                        sb = min(s1, sa + rnd.uniform(0.45, 0.85))
                        if s1 - sb < 0.22: sb = s1
                        out0 = rnd.uniform(-0.012, 0.016); out1 = rnd.uniform(-0.012, 0.016)
                        q = rnd.random()
                        if q < 0.03: out0 = out1 = -0.05            # 빠진 돌(앞면이 움푹)
                        elif q < 0.07: out0 = out1 = 0.04           # 튀어나온 돌
                        last = any(keep[byal[a]] == ci + 1 for a in range(math.floor(sa + 0.5 + 1e-6), math.ceil(sb - 0.5 - 1e-6) + 1) if a in byal)
                        put(sa + g / 2, sb - g / 2, k, z0 + g / 2, z1 - g / 2, out0, out1, rnd.uniform(0.0, 0.06) if last else 0.0)
                        sa = sb
    mesh_obj(name, bm, WALL)
    # 속(줄눈으로 보이는 어두운 덩어리): 칸마다 돌 윗면 조금 아래까지
    bm = bmesh.new()
    for c in comp:
        top = courses[keep[c] - 1][1] - 0.1   # 무너진 윗줄 돌은 0.06 까지 낮춘다 — 그보다 아래
        r = bmesh.ops.create_cube(bm, size=1.0)
        for v in r['verts']: v.co = Vector((c[0] + v.co.x * 0.78, -c[1] + v.co.y * 0.78, top / 2 + v.co.z * top))   # 빠진 돌(앞면 0.05 들어감)보다 안쪽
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
    if bm.verts: mesh_obj(name + '_fall', bm, TRIM)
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

def drum_stack(bm, uvl, x, y, top, jagged):
    """기둥 몸통: 받침 돌 둘 + 0.3..top 까지 돌 원통(8각, 조금씩 비틀고 이 빠짐). jagged 면 맨 위 원통 윗면을 비스듬히 깨진 모양으로."""
    stone_bm(bm, uvl, (x - 0.46, y - 0.46, 0.0), (x + 0.46, y + 0.46, 0.16)); stone_bm(bm, uvl, (x - 0.4, y - 0.4, 0.16), (x + 0.4, y + 0.4, 0.3))
    z = 0.3
    while z < top - 0.03:
        h = min(rnd.uniform(0.28, 0.42), top - z)
        if top - (z + h) < 0.15: h = top - z
        last = z + h >= top - 0.03
        r = bmesh.ops.create_cone(bm, cap_ends=True, segments=8, radius1=0.33 + rnd.uniform(-0.02, 0.01), radius2=0.33 + rnd.uniform(-0.02, 0.01), depth=h - 0.02)
        rot = rnd.uniform(0, 0.8); cz = z + h / 2
        if last and jagged:
            topf = [f for f in {f for v in r['verts'] for f in v.link_faces} if all(v.co.z > 0 for v in f.verts)]
            pk = bmesh.ops.poke(bm, faces=topf)
            tilt = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0)).normalized() * 0.5
            for v in r['verts'] + pk['verts']:
                if v.co.z > 0: v.co.z += -(v.co.x * tilt.x + v.co.y * tilt.y) - rnd.uniform(0.0, 0.16) - (0.1 if v in pk['verts'] else 0.0)
            vs = list({v for v in r['verts'] + pk['verts']})
        else:
            vs = r['verts']
        for v in vs:
            vx, vy = v.co.x, v.co.y
            v.co = Vector((x + vx * math.cos(rot) - vy * math.sin(rot) + rnd.uniform(-0.012, 0.012), y + vx * math.sin(rot) + vy * math.cos(rot) + rnd.uniform(-0.012, 0.012), cz + v.co.z))
        if rnd.random() < 0.5:
            v = rnd.choice(r['verts']); v.co += (Vector((x, y, cz)) - v.co) * rnd.uniform(0.2, 0.4)
        bm.normal_update()
        for f in {f for v in vs for f in v.link_faces}:
            ax = max(range(3), key=lambda i: abs(f.normal[i]))
            for lp in f.loops:
                pp = lp.vert.co; uu, ww = {0: (pp.y, pp.z), 1: (pp.x, pp.z), 2: (pp.x, pp.y)}[ax]; lp[uvl].uv = (uu / 2.4 + rot, ww / 2.4 + cz)
        z += h

def lying_drum(bm, uvl, cx, cy, ang, length, rad=0.32):
    """쓰러진 기둥 토막(옆으로 누운 8각 원통, 바닥에 조금 박힘)."""
    r = bmesh.ops.create_cone(bm, cap_ends=True, segments=8, radius1=rad, radius2=rad * rnd.uniform(0.94, 1.0), depth=length)
    ca, sa = math.cos(ang), math.sin(ang)
    for v in r['verts']:
        lx, ly, lz = v.co
        v.co = Vector((cx + lz * ca - lx * sa + rnd.uniform(-0.01, 0.01), cy + lz * sa + lx * ca + rnd.uniform(-0.01, 0.01), rad * 0.9 + ly))
    if rnd.random() < 0.7:
        v = rnd.choice(r['verts']); v.co += (Vector((cx, cy, rad * 0.9)) - v.co) * rnd.uniform(0.2, 0.4)
    face_uv(bm, {f for v in r['verts'] for f in v.link_faces}, uvl, 2.4, (rnd.random(), rnd.random()))

def open_spot(x, y, offs):
    """(x, y) 둘레 후보 중 막히지 않은 바닥 칸 자리."""
    out = []
    for dx, dy in offs:
        px, py = x + dx, y + dy; c = (round(px), round(-py))
        if c not in blocked and not ledge(*c) and c[0] > 0 and c[1] > 0: out.append((px, py))
    return out

def broken_pillar(tx, ty):
    """무너진 기둥(2026-11-24 "낮고 뭉툭"): 1.3~1.8 높이에서 비스듬히 깨진 몸통 + 둘레 바닥에 쓰러진 토막 둘·떨어진 머리돌·부스러기."""
    x, y = tx, -ty
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    drum_stack(bm, uvl, x, y, rnd.uniform(1.3, 1.8), True)
    mesh_obj(f'drumb{tx}{ty}', bm, WALL)
    spots = open_spot(x, y, [(1.15, -0.2), (0.3, -1.15), (-1.1, -0.35), (1.0, 0.75), (-0.4, 1.1), (1.2, -1.1), (-1.1, -1.0)])
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    for (px, py) in spots[:2]:
        lying_drum(bm, uvl, px, py, rnd.uniform(0, math.pi), rnd.uniform(0.32, 0.42))
    if bm.verts: mesh_obj(f'drumf{tx}{ty}', bm, WALL)
    else: bm.free()
    if len(spots) > 2:
        px, py = spots[2]
        bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
        stone_bm(bm, uvl, (-0.42, -0.42, 0.0), (0.42, 0.42, 0.15)); stone_bm(bm, uvl, (-0.48, -0.48, 0.15), (0.48, 0.48, 0.3), chip=0.06)
        mesh_obj(f'pcap{tx}{ty}', bm, WALL, loc=(px, py, 0.12), rot=(rnd.uniform(0.25, 0.4), rnd.uniform(-0.15, 0.15), rnd.uniform(0, 6.28)))
    bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
    for (px, py) in spots[:3]:
        for k in range(5):
            chunk_bm(bm, uvl, px + rnd.uniform(-0.6, 0.6), py + rnd.uniform(-0.6, 0.6), rnd.uniform(0.1, 0.3))
    if bm.verts: mesh_obj(f'blkp{tx}{ty}', bm, TRIM)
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
    mesh_obj(f'lid{tx}', bm, WALL, loc=((x0 + x1) / 2 + sx * 0.16, (y0 + y1) / 2 + rnd.uniform(-0.04, 0.04), 0.575), rot=(0.0, sx * 0.03, rnd.uniform(-0.1, 0.1)))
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

places = expand_places(mdef['layout'])
covered = set(); first_pillar = True; wall_cells = []
for (piece, mx, my) in places:
    tx, ty = 2 * mx, 2 * my
    if piece == 'pillar':
        covered |= set(sub_cells(mx, my))
        if first_pillar: first_pillar = False; broken_pillar(tx, ty); continue
        bm = bmesh.new(); uvl = bm.loops.layers.uv.verify()
        drum_stack(bm, uvl, tx, -ty, 2.75, False)
        stone_bm(bm, uvl, (tx - 0.42, -ty - 0.42, 2.75), (tx + 0.42, -ty + 0.42, 2.9)); stone_bm(bm, uvl, (tx - 0.48, -ty - 0.48, 2.9), (tx + 0.48, -ty + 0.48, 3.05), chip=0.06)
        mesh_obj(f'drum{tx}{ty}', bm, WALL)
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
mesh_obj('blkscatter', sbm, TRIM)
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
mesh_obj('bones', bbm, BONE)
# 핏자국(Blender 미리보기만 — 내보내기에서 빼고 게임이 따로 그림): 게임 BloodPools 처럼 둘레 8칸이 다 열린 칸에만, 크기도 그 안(2026-11-24 "피웅덩이가 벽에")
pool_cells = [(x, y) for (x, y) in open_cells if all((x + dx, y + dy) not in blocked for dx in (-1, 0, 1) for dy in (-1, 0, 1))] or open_cells
for i in range(4):
    x, y = rnd.choice(pool_cells)
    bpy.ops.mesh.primitive_plane_add(size=rnd.uniform(1.2, 1.8), location=(x, -y, 0.004)); bpy.context.active_object.data.materials.append(BLOOD)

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
TEXMAP = {'floor': 'monastery_stone_floor', 'wall': 'rock_surface', 'trim': 'rock_surface', 'front': 'rock_surface', 'ledge': 'stone_block_wall', 'wood': 'dark_wooden_planks', 'iron': 'rusty_metal_04'}
GAME_COL = {'iron': (0.42, 0.36, 0.32, 1), 'wood': (0.95, 0.9, 0.85, 1),    # 질감에 곱할 색(Blender 재질 색이 질감에 이어져 있어 따로)
            'wall': (0.66, 0.62, 0.58, 1), 'front': (0.66, 0.62, 0.58, 1), 'trim': (0.56, 0.53, 0.5, 1), 'ledge': (1, 1, 1, 1)}
def wstr(f, t):
    b = t.encode('utf-8'); f.write(struct.pack('<i', len(b))); f.write(b)
groups = {}
for o in sc.objects:
    if o.type != 'MESH' or o.hide_render: continue
    me = o.data
    if not me.polygons: continue
    me = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    me.transform(o.matrix_world)
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.triangulate(bm, faces=bm.faces[:]); bm.to_mesh(me); bm.free()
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
json.dump({'torches': TORCH_TIPS}, open(os.path.join(OUT, 'torches.json'), 'w', encoding='utf-8'))   # 횃불 불꽃 자리(Tx, Ty, 높이 — 하위 칸)
with open(os.path.join(OUT, 'room.r3d'), 'wb') as f:
    f.write(b'R3D1'); f.write(struct.pack('<i', len(groups)))
    for mname, (verts, idx, _) in groups.items():
        m = bpy.data.materials.get(mname)
        tex = TEXMAP.get(mname)
        diff = f'r3d/tex/{tex}/diff.jpg' if tex else ''
        nor = f'r3d/tex/{tex}/nor.jpg' if tex else ''
        col = (1, 1, 1, 1)
        if m and m.use_nodes and 'Principled BSDF' in m.node_tree.nodes:
            bc = m.node_tree.nodes['Principled BSDF'].inputs['Base Color']
            if not bc.is_linked: col = tuple(bc.default_value)
            em = m.node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value
            if em > 0: col = (col[0] * 4, col[1] * 4, col[2] * 4, 1)   # 불꽃: 밝게(시험판)
        col = GAME_COL.get(mname, col)
        wstr(f, mname); wstr(f, diff); wstr(f, nor); f.write(struct.pack('<4f', *col)); f.write(struct.pack('<f', 0.8))
        f.write(struct.pack('<ii', len(verts), len(idx)))
        for vv in verts: f.write(struct.pack('<12f', *vv))
        f.write(struct.pack(f'<{len(idx)}i', *idx))
        print('mat', mname, len(verts), flush=True)
print('exported', sum(len(v[0]) for v in groups.values()), 'verts', flush=True)