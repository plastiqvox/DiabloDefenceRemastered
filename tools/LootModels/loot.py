"""바닥에 떨어지는 전리품(포션·엘릭서·마법서·금화·보급 상자·정예 상자)의 3D 모델과 낙하 동작을 스프라이트로 굽는다.

blender -b --factory-startup --python-exit-code 1 -P loot.py -- <작업 폴더> <이름[:변형]> [프레임 목록|all|icon] [표본 수] [light]

이름은 CELLS 의 열쇠. chest:0~2 는 담긴 금화의 단계, bottle:0~11 은 그 상자에 꽂힌 물약 한 병, empty 는 빈 상자다.
vault:0~1 은 마법서 한 권·세 권이 든 정예 상자, vault:2 는 비운 정예 상자다.
oath 는 바닥에서 펼쳐지는 금서다. light 를 붙이면 조명을 모두 끄고 약액·마법서·금서의 잉크가 내는 빛만 찍는다(파일 이름에 g).

길이 1 = 10cm. 게임의 주인공 키(화면 63px)를 1.78m 로 보고 배율을 정하므로 모델의 치수가 곧 게임 안 크기다.
"""
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector, noise

PX = 63 / math.cos(math.radians(30)) / 17.8   # 월드 px / 길이 1
ART = 4                                       # 그림 픽셀 / 월드 px
FPS = 60
GRAVITY = 200.0

# 칸(월드 px)과 바닥에 닿는 점, 프레임 수. chest 의 변형은 담긴 금화의 단계, bottle 은 그 상자에 꽂힌 물약 한 병만 찍은 그림이다.
CELLS = {
    'heal': ((24, 60), (12, 54), 66), 'mana': ((24, 60), (12, 54), 66), 'rejuv': ((24, 60), (12, 54), 66),
    'elixir': ((32, 72), (16, 64), 72), 'tome': ((40, 72), (20, 60), 66),
    'oath': ((48, 80), (24, 64), 66),
    'few': ((36, 48), (18, 38), 60), 'pile': ((44, 52), (22, 40), 66), 'hoard': ((56, 60), (28, 44), 72),
    'chest': ((64, 84), (32, 66), 84), 'bottle': ((64, 84), (32, 66), 84), 'empty': ((64, 84), (32, 66), 1),
    'vault': ((64, 84), (32, 66), 84),
}


# ── 재질 ─────────────────────────────────────────────────

def material(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    return m, m.node_tree.nodes, m.node_tree.links, m.node_tree.nodes['Principled BSDF']


def noise_node(nodes, links, scale, detail=5, rough=.6):
    co = nodes.new('ShaderNodeTexCoord')
    n = nodes.new('ShaderNodeTexNoise')
    n.inputs['Scale'].default_value = scale
    n.inputs['Detail'].default_value = detail
    n.inputs['Roughness'].default_value = rough
    links.new(co.outputs['Object'], n.inputs['Vector'])
    return n


def ramp(nodes, links, source, stops):
    r = nodes.new('ShaderNodeValToRGB')
    e = r.color_ramp.elements
    while len(e) < len(stops):
        e.new(.5)
    for el, (p, c) in zip(e, stops):
        el.position = p
        el.color = (*c, 1)
    links.new(source, r.inputs['Fac'])
    return r


def bump(nodes, links, bsdf, source, strength, distance=.05):
    b = nodes.new('ShaderNodeBump')
    b.inputs['Strength'].default_value = strength
    b.inputs['Distance'].default_value = distance
    links.new(source, b.inputs['Height'])
    links.new(b.outputs['Normal'], bsdf.inputs['Normal'])


def metal(name, dark, light, rough=.34, scale=2.6):
    """때가 낀 금속. 오목한 곳은 어둡고 닳은 모서리는 밝다."""
    m, n, l, b = material(name)
    tex = noise_node(n, l, scale, 7, .68)
    geo = n.new('ShaderNodeNewGeometry')
    ao = n.new('ShaderNodeAmbientOcclusion')
    ao.inputs['Distance'].default_value = .35
    ao.samples = 8
    mul = n.new('ShaderNodeMath'); mul.operation = 'MULTIPLY_ADD'
    mul.inputs[1].default_value = 3.2; mul.inputs[2].default_value = -1.6
    l.new(geo.outputs['Pointiness'], mul.inputs[0])
    add = n.new('ShaderNodeMath'); add.operation = 'ADD'
    l.new(tex.outputs['Fac'], add.inputs[0]); l.new(mul.outputs[0], add.inputs[1])
    r = ramp(n, l, add.outputs[0], [(.32, dark), (.66, light)])
    mix = n.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'
    mix.inputs['Factor'].default_value = .85
    l.new(r.outputs['Color'], mix.inputs['A']); l.new(ao.outputs['Color'], mix.inputs['B'])
    l.new(mix.outputs['Result'], b.inputs['Base Color'])
    b.inputs['Metallic'].default_value = 1
    rr = n.new('ShaderNodeMapRange')
    rr.inputs['To Min'].default_value = rough + .16; rr.inputs['To Max'].default_value = rough - .06
    l.new(tex.outputs['Fac'], rr.inputs['Value']); l.new(rr.outputs['Result'], b.inputs['Roughness'])
    bump(n, l, b, tex.outputs['Fac'], .22)
    return m


def solid(name, dark, light, rough=.7, scale=5, strength=.5, sheen=0):
    m, n, l, b = material(name)
    tex = noise_node(n, l, scale, 8, .65)
    l.new(ramp(n, l, tex.outputs['Fac'], [(.34, dark), (.66, light)]).outputs['Color'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = rough
    b.inputs['Coat Weight'].default_value = sheen
    b.inputs['Coat Roughness'].default_value = .35
    bump(n, l, b, tex.outputs['Fac'], strength)
    return m


def glass(name, tint, rough=.05):
    """두껍고 고르지 않은 옛 유리."""
    m, n, l, b = material(name)
    b.inputs['Base Color'].default_value = (*tint, 1)
    b.inputs['Transmission Weight'].default_value = 1
    b.inputs['Roughness'].default_value = rough
    b.inputs['IOR'].default_value = 1.47
    bump(n, l, b, noise_node(n, l, 1.7, 2).outputs['Fac'], .35, .12)
    return m


def liquid(name, deep, mid, hot, glow=1.0):
    """속에서 은은하게 빛나는 약액. 가장자리는 어둡고 휘도는 결만 밝다."""
    m, n, l, b = material(name)
    tex = noise_node(n, l, 1.15, 5, .55)
    tex.inputs['Distortion'].default_value = 1.8
    face = n.new('ShaderNodeLayerWeight'); face.inputs['Blend'].default_value = .38
    sub = n.new('ShaderNodeMath'); sub.operation = 'MULTIPLY_ADD'
    sub.inputs[1].default_value = -.62
    l.new(face.outputs['Facing'], sub.inputs[0]); l.new(tex.outputs['Fac'], sub.inputs[2])
    r = ramp(n, l, sub.outputs[0], [(.16, deep), (.46, mid), (.80, hot)])
    l.new(r.outputs['Color'], b.inputs['Emission Color'])
    b.inputs['Emission Strength'].default_value = glow
    b.inputs['Base Color'].default_value = (*(c * .5 for c in mid), 1)
    b.inputs['Roughness'].default_value = .12
    b.inputs['Transmission Weight'].default_value = .25
    b.inputs['IOR'].default_value = 1.34
    return m


# ── 형태 ─────────────────────────────────────────────────

def obj(name, bm, mat, parent=None, smooth=True, bevel=0):
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    if mat:
        me.materials.append(mat)
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    if bevel:
        mod = o.modifiers.new('bevel', 'BEVEL')
        mod.width = bevel
        mod.segments = 2
        mod.limit_method = 'ANGLE'
        mod.harden_normals = True
    o.parent = parent
    return o


def lathe(profile, sides=48, wobble=0, seed=0, facets=False):
    """단면을 돌려 깎는다. wobble 은 손으로 분 유리의 고르지 않은 정도."""
    bm = bmesh.new()
    rows = []
    for r, z in profile:
        if r < 1e-4:
            rows.append([bm.verts.new((0, 0, z))])
            continue
        row = []
        for i in range(sides):
            a = i * math.tau / sides
            k = 1 + wobble * noise.noise(Vector((math.cos(a) * 1.3, math.sin(a) * 1.3, z * .8 + seed * 9)))
            row.append(bm.verts.new((math.cos(a) * r * k, math.sin(a) * r * k, z)))
        rows.append(row)
    for a, b in zip(rows, rows[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            if len(a) == 1 and len(b) == 1:
                break
            if len(a) == 1:
                bm.faces.new((a[0], b[j], b[i]))
            elif len(b) == 1:
                bm.faces.new((a[i], a[j], b[0]))
            else:
                bm.faces.new((a[i], a[j], b[j], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def smooth_profile(points, steps=5):
    """캣멀롬으로 단면을 부드럽게 잇는다."""
    out = []
    p = [points[0], *points, points[-1]]
    for i in range(1, len(p) - 2):
        a, b, c, d = (Vector(q) for q in p[i - 1:i + 3])
        for k in range(steps):
            t = k / steps
            v = .5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3)
            out.append((max(v.x, 0), v.y))
    out.append(points[-1])
    return out


def ring(radius, z, thick, flat=1.0, sides=40, wobble=0):
    pts = [(radius + math.cos(a) * thick, z + math.sin(a) * thick * flat) for a in np.linspace(-math.pi, math.pi, 11)[:-1]]
    return lathe([*pts, pts[0]], sides, wobble)


def tube(points, radius, sides=8):
    bm = bmesh.new()
    prev = None
    for i, p in enumerate(points):
        d = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        u = d.cross(Vector((.13, .21, 1))).normalized()
        v = d.cross(u)
        row = [bm.verts.new(p + (u * math.cos(k * math.tau / sides) + v * math.sin(k * math.tau / sides)) * radius) for k in range(sides)]
        if prev:
            for k in range(sides):
                bm.faces.new((prev[k], prev[(k + 1) % sides], row[(k + 1) % sides], row[k]))
        prev = row
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def box(size, center=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        v.co = Vector(v.co[i] * size[i] + center[i] for i in range(3))
    return bm


class Flask:
    """유리병. 약액의 수면은 병이 기울어도 수평을 지키려 하고, 흔들리면 조금 늦게 따라온다."""

    def __init__(self, root, outer, wall, level, glass_mat, liquid_mat, sides=48, wobble=.05, smooth=True):
        inner = []
        for i, (r, z) in enumerate(outer):
            a = Vector(outer[max(i - 1, 0)]); b = Vector(outer[min(i + 1, len(outer) - 1)])
            t = (b - a).normalized()
            inner.append((max(r - wall * max(t.y, .25), .02), max(z + wall * t.x * .9, wall * 1.4)))
        shell = [(0, 0), *outer, *reversed(inner), (0, inner[0][1])]
        obj('glass', lathe(shell, sides, wobble), glass_mat, root, smooth)
        self.full = lathe([(0, inner[0][1] + .015), *[(max(r - .018, .01), z + .015) for r, z in inner], (0, inner[-1][1] + .015)], sides, wobble)
        self.volume = self._cut(Vector((0, 0, 1)), level).calc_volume()
        self.object = obj('liquid', self.full.copy(), liquid_mat, root, smooth)
        self.smooth = smooth

    def _cut(self, up, height):
        bm = self.full.copy()
        geo = bm.verts[:] + bm.edges[:] + bm.faces[:]
        cut = bmesh.ops.bisect_plane(bm, geom=geo, plane_co=up * height, plane_no=up, clear_outer=True)
        edges = [e for e in cut['geom_cut'] if isinstance(e, bmesh.types.BMEdge)]
        if edges:
            bmesh.ops.triangle_fill(bm, edges=edges, use_beauty=True)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        return bm

    def pour(self, up):
        up = up.normalized()
        d = [v.co.dot(up) for v in self.full.verts]
        lo, hi = min(d) + 1e-3, max(d) - 1e-3
        for _ in range(9):
            mid = (lo + hi) / 2
            bm = self._cut(up, mid)
            big = bm.calc_volume() > self.volume
            bm.free()
            lo, hi = (lo, mid) if big else (mid, hi)
        bm = self._cut(up, (lo + hi) / 2)
        bm.to_mesh(self.object.data)
        bm.free()
        for p in self.object.data.polygons:
            p.use_smooth = self.smooth and len(p.vertices) > 3


BRASS = ((.055, .028, .010), (.62, .37, .13))
CORK = ((.10, .050, .022), (.36, .20, .095))


def stopper(root, z, r, wax):
    """코르크와 그 위에 녹여 부은 밀랍."""
    obj('cork', lathe(smooth_profile([(0, z - .30), (r * .92, z - .30), (r, z + .02), (r * 1.06, z + .20), (r * .98, z + .26), (0, z + .27)], 3), 24, .10, 3), solid('cork', *CORK, .85, 7), root)
    bm = lathe(smooth_profile([(r * 1.12, z + .10), (r * 1.20, z + .22), (r * 1.02, z + .33), (r * .5, z + .36), (0, z + .35)], 4), 40, .16, 7)
    for v in bm.verts:   # 흘러내린 자리
        a = math.atan2(v.co.y, v.co.x)
        if v.co.z < z + .18:
            v.co.z -= .30 * max(0, noise.noise(Vector((math.cos(a) * 1.9, math.sin(a) * 1.9, 5)))) + .04
    obj('wax', bm, wax, root)


def cord(root, z, r):
    leather = solid('cord', (.035, .018, .010), (.16, .085, .042), .8, 9)
    for k in range(3):
        obj('cord', ring(r + .035, z + (k - 1) * .075, .045, 1, 32, .12), leather, root)
    pts = [Vector((r * .5 + .34 * u, -r * 1.05 - .10 * math.sin(u * 3), z - .60 * u - .12 * math.sin(u * 5))) for u in np.linspace(0, 1, 9)]
    obj('cord', tube(pts, .035), leather, root)


def potion(kind):
    root = bpy.data.objects.new(kind, None)
    bpy.context.scene.collection.objects.link(root)
    brass = metal('brass', *BRASS)
    if kind == 'heal':      # 둥글고 묵직한 병
        body = [(.56, .0), (.74, .05), (1.02, .36), (1.10, .76), (.96, 1.16), (.62, 1.42), (.37, 1.56), (.33, 1.84), (.44, 1.90), (.44, 1.99), (.35, 2.01)]
        level, neck, top = 1.16, (.35, 1.64), (2.0, .31)
        fluid = liquid('blood', (.016, .0004, .0008), (.20, .004, .005), (.95, .075, .030), .80)
        wax = solid('wax', (.05, .004, .004), (.22, .018, .014), .42, 4, .3, .3)
        tint = (.93, .80, .70)
    elif kind == 'mana':    # 목이 긴 눈물 모양
        body = [(.50, .0), (.66, .05), (.90, .34), (.92, .66), (.76, 1.08), (.52, 1.48), (.33, 1.82), (.28, 2.20), (.39, 2.27), (.39, 2.36), (.30, 2.38)]
        level, neck, top = 1.22, (.31, 1.98), (2.37, .26)
        fluid = liquid('frost', (.0004, .0014, .016), (.005, .030, .19), (.080, .34, .88), .80)
        wax = solid('wax', (.006, .010, .030), (.030, .055, .15), .42, 4, .3, .3)
        tint = (.72, .84, .92)
    else:                   # 허리가 잘록한 두 겹 병
        body = [(.52, .0), (.68, .05), (.93, .34), (.92, .66), (.62, .98), (.44, 1.12), (.56, 1.30), (.64, 1.52), (.50, 1.76), (.32, 1.92), (.29, 2.10), (.40, 2.16), (.40, 2.25), (.31, 2.27)]
        level, neck, top = 1.48, (.46, 1.12), (2.26, .27)
        fluid = liquid('dusk', (.009, .0005, .016), (.090, .008, .165), (.56, .15, .86), .80)
        wax = solid('wax', (.022, .006, .030), (.105, .030, .14), .42, 4, .3, .3)
        tint = (.86, .78, .92)
    flask = Flask(root, smooth_profile(body, 4), .075, level, glass('glass', tint), fluid, wobble=.055)
    stopper(root, *top, wax)
    if kind == 'rejuv':
        obj('band', ring(neck[0], neck[1], .085, 1.2, 40, .05), brass, root)
        for a in range(3):   # 허리띠에서 어깨로 뻗은 발톱
            c, s = math.cos(a * math.tau / 3 + .5), math.sin(a * math.tau / 3 + .5)
            pts = [Vector((c * r, s * r, z)) for r, z in [(.52, 1.10), (.67, 1.02), (.86, .84), (.98, .62), (.99, .48)]]
            obj('claw', tube(pts, .055), brass, root)
    else:
        obj('band', ring(top[1] + .10, top[0] - .06, .075, .9, 40, .05), brass, root)
        cord(root, neck[1], neck[0])
    return root, flask, (0, 0, .85)


def elixir():
    """왕실 연금술사의 병. 여덟 면으로 깎은 유리를 황동 발톱이 감싸고 뾰족한 마개를 끼웠다."""
    root = bpy.data.objects.new('elixir', None)
    bpy.context.scene.collection.objects.link(root)
    brass = metal('brass', (.060, .030, .010), (.80, .50, .17), .28)
    fluid = liquid('verdure', (.0005, .010, .005), (.006, .125, .050), (.34, .98, .26), 1.0)
    body = [(.52, .34), (.86, .62), (1.12, 1.12), (1.14, 1.42), (.86, 1.98), (.44, 2.32), (.33, 2.50), (.33, 2.72)]
    flask = Flask(root, body, .085, 1.62, glass('crystal', (.82, .95, .84), .02), fluid, 8, 0, False)
    foot = [(0, 0), (.86, 0), (.90, .07), (.74, .15), (.44, .22), (.40, .30), (.58, .40), (.56, .46), (0, .46)]
    obj('foot', lathe(foot, 40, .02), brass, root, bevel=.02)
    obj('collar', lathe([(.34, 2.60), (.47, 2.62), (.52, 2.72), (.47, 2.82), (.34, 2.84)], 32, .02), brass, root)
    for a in range(4):       # 몸을 감싸는 살. 어깨에서 바깥으로 말린다.
        c, s = math.cos(a * math.tau / 4 + math.pi / 8), math.sin(a * math.tau / 4 + math.pi / 8)
        path = [(.50, .36), (.90, .60), (1.17, 1.10), (1.20, 1.44), (.96, 1.95), (.62, 2.28), (.60, 2.46), (.76, 2.56), (.86, 2.46)]
        pts = [Vector((c * r, s * r, z)) for r, z in smooth_profile(path, 4)]
        obj('rib', tube(pts, .062), brass, root)
        bead = bmesh.new()
        bmesh.ops.create_uvsphere(bead, u_segments=14, v_segments=10, radius=.12)
        bmesh.ops.translate(bead, verts=bead.verts, vec=(c * 1.24, s * 1.24, 1.27))
        obj('bead', bead, brass, root)
    finial = [(0, 2.62), (.27, 2.62), (.27, 2.84), (.20, 2.90), (.33, 3.02), (.36, 3.16), (.22, 3.38), (.10, 3.62), (0, 3.86)]
    gem = lathe(finial, 8)
    obj('finial', gem, glass('stone', (.55, .95, .62), .03), root, False)
    obj('crown', lathe([(.26, 2.80), (.40, 2.86), (.42, 2.94), (.30, 3.00), (.24, 2.94)], 24), brass, root)
    return root, flask, (0, 0, 1.35)


def tome():
    """바닥에 떨어진 두꺼운 마도서. 표지를 위로 하고 눕는다."""
    root = bpy.data.objects.new('tome', None)
    bpy.context.scene.collection.objects.link(root)
    w, h, t = 2.75, 3.65, .92
    leather = solid('leather', (.018, .006, .005), (.135, .036, .022), .48, 3.2, .7, .25)
    brass = metal('brass', (.065, .032, .010), (.78, .49, .17), .30)
    # 책장 옆면의 겹
    pages, n, l, b = material('pages')
    co = n.new('ShaderNodeTexCoord')
    wave = n.new('ShaderNodeTexWave'); wave.bands_direction = 'Z'
    wave.inputs['Scale'].default_value = 5.2; wave.inputs['Distortion'].default_value = 1.4; wave.inputs['Detail Scale'].default_value = .6
    l.new(co.outputs['Object'], wave.inputs['Vector'])
    stain = noise_node(n, l, 1.3, 6)
    mix = n.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs['Factor'].default_value = .8
    l.new(ramp(n, l, wave.outputs['Fac'], [(.1, (.34, .22, .11)), (.7, (.80, .64, .40))]).outputs['Color'], mix.inputs['A'])
    l.new(ramp(n, l, stain.outputs['Fac'], [(.35, (.42, .32, .24)), (.6, (1, 1, 1))]).outputs['Color'], mix.inputs['B'])
    l.new(mix.outputs['Result'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = .85
    bump(n, l, b, wave.outputs['Fac'], .8, .04)
    block = box((w - .28, h - .30, t - .26), (.02, 0, t / 2))
    bmesh.ops.subdivide_edges(block, edges=block.edges, cuts=8, use_grid_fill=True)
    for v in block.verts:    # 앞마구리는 오목하고, 낱장이 고르지 않다
        if v.co.x > w / 2 - .2:
            v.co.x -= .10 * (1 - ((v.co.z - t / 2) / (t / 2 - .13)) ** 2)
        v.co.x += .025 * noise.noise(v.co * 3); v.co.y += .03 * noise.noise(v.co * 3 + Vector((7, 0, 0)))
    obj('pages', block, pages, root)
    for z in (.065, t - .065):
        board = box((w, h, .13), (.05, 0, z))
        bmesh.ops.subdivide_edges(board, edges=board.edges, cuts=10, use_grid_fill=True)
        for v in board.verts:
            edge = max(abs(v.co.x - .05) / (w / 2), abs(v.co.y) / (h / 2))
            v.co.z += .020 * noise.noise(v.co * 1.6) + (.035 * noise.noise(v.co * 2.7) if edge > .9 else 0)
        obj('board', board, leather, root, bevel=.035)
    # 둥근 책등과 도드라진 띠
    spine = bmesh.new()
    rows = []
    for y in np.linspace(-h / 2, h / 2, 41):
        band = max(0, 1 - min(abs(y - c) for c in (-1.25, -.45, .45, 1.25)) / .10)
        row = []
        for a in np.linspace(-math.pi / 2, math.pi / 2, 13):
            r = 1 + .16 * min(1, band * 1.6)
            row.append(spine.verts.new((-w / 2 + .06 - math.cos(a) * .27 * r, y, t / 2 + math.sin(a) * t / 2 * (1 + .03 * band))))
        rows.append(row)
    for p, q in zip(rows, rows[1:]):
        for i in range(12):
            spine.faces.new((p[i], p[i + 1], q[i + 1], q[i]))
    bmesh.ops.recalc_face_normals(spine, faces=spine.faces)
    obj('spine', spine, leather, root)
    top = t + .005
    # 황동 귀퉁이와 테두리 줄
    for sx in (-1, 1):
        for sy in (-1, 1):
            bm = bmesh.new()
            x0, y0 = .05 + sx * (w / 2 + .03), sy * (h / 2 + .03)
            pts = [(0, 0), (-.72, 0), (-.60, -.16), (-.40, -.20), (-.34, -.34), (-.20, -.40), (-.16, -.60), (0, -.72)]
            lo = [bm.verts.new((x0 + sx * px, y0 + sy * py, .0 if px == 0 or py == 0 else top - .02)) for px, py in pts]
            hi = [bm.verts.new((x0 + sx * px, y0 + sy * py, top + .05)) for px, py in pts]
            bm.faces.new(hi)
            for i in range(len(pts)):
                j = (i + 1) % len(pts)
                bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            obj('corner', bm, brass, root, False, .02)
            stud = lathe([(.11, 0), (.10, .05), (.05, .085), (0, .09)], 16)
            bmesh.ops.translate(stud, verts=stud.verts, vec=(x0 - sx * .20, y0 - sy * .20, top + .04))
            obj('stud', stud, brass, root)
    # 표지 가운데의 문장: 메테오 문양과 같은 원·일곱 획. 새겨진 선이 안에서부터 빛난다.
    glow, n, l, b = material('sigil')
    b.inputs['Base Color'].default_value = (.10, .03, .01, 1)
    heat = noise_node(n, l, 2.4, 4)
    l.new(ramp(n, l, heat.outputs['Fac'], [(.36, (.34, .060, .010)), (.52, (.95, .30, .045)), (.68, (1.3, .72, .22))]).outputs['Color'], b.inputs['Emission Color'])
    b.inputs['Emission Strength'].default_value = 1.15
    def at(bm, y=0):
        bmesh.ops.translate(bm, verts=bm.verts, vec=(.05, y, top))
        return bm
    obj('medal', at(lathe([(1.06, -.02), (1.06, .05), (1.0, .085), (.92, .085), (.88, .03), (0, .03)], 48)), brass, root)
    obj('dark', at(lathe([(.88, .035), (0, .036)], 48)), solid('pit', (.008, .004, .003), (.03, .012, .008), .5), root)
    obj('sigil', at(ring(.80, .045, .024, .7, 48)), glow, root)
    obj('sigil', at(ring(.36, .045, .018, .7, 32)), glow, root)
    star = [Vector((math.cos(k * 3 * math.tau / 7 + 1.571) * .78 + .05, math.sin(k * 3 * math.tau / 7 + 1.571) * .78, top + .05)) for k in range(8)]
    for p, q in zip(star, star[1:]):
        obj('sigil', tube([p, q], .021, 6), glow, root)
    gem = lathe([(.21, .02), (.20, .12), (.11, .20), (0, .22)], 10)
    obj('gem', at(gem), liquid('ember', (.10, .006, .002), (.62, .085, .012), (1.4, .55, .13), 1.2), root)
    # 앞마구리를 잠근 걸쇠
    for y in (-.95, .95):
        strap = box((.62, .30, .055), (w / 2 - .24, y, top + .035))
        obj('strap', strap, leather, root, False, .02)
        obj('hasp', box((.10, .36, t + .12), (w / 2 + .10, y, t / 2 + .01)), brass, root, False, .03)
        obj('plate', box((.20, .38, .07), (w / 2 - .52, y, top + .045)), brass, root, False, .03)
    return root, None, (0, 0, t / 2)


def oath_ink(light):
    """양피지 원화를 책장 윗면에만 입힌다. 발광 패스는 붉은 잉크와 양피지를 녹색 채널로 구분한다."""
    mat, n, l, b = material('oath ink')
    tex = n.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(os.path.join(os.path.dirname(__file__), 'blood_oath_pages.png'))
    if not light:
        l.new(tex.outputs['Color'], b.inputs['Base Color'])
        b.inputs['Roughness'].default_value = .82
        bump(n, l, b, noise_node(n, l, 14).outputs['Fac'], .22, .015)
        return mat
    rgb = n.new('ShaderNodeSeparateColor')
    l.new(tex.outputs['Color'], rgb.inputs['Color'])
    red = n.new('ShaderNodeMath'); red.operation = 'MULTIPLY_ADD'; red.use_clamp = True
    l.new(rgb.outputs['Green'], red.inputs[0]); red.inputs[1].default_value = -8
    l.new(rgb.outputs['Red'], red.inputs[2])
    ink = n.new('ShaderNodeEmission')
    ink.inputs['Color'].default_value = (.85, .003, .008, 1)
    l.new(red.outputs[0], ink.inputs['Strength'])
    l.new(ink.outputs[0], n['Material Output'].inputs['Surface'])
    return mat


def oath(light):
    """피의 서약. 마법서와 같은 궤도로 날다가 착지 충격으로 앞표지와 왼쪽 책장이 펼쳐진다."""
    root = bpy.data.objects.new('oath', None)
    bpy.context.scene.collection.objects.link(root)
    w, h, half = 3.85, 5.0, .64
    leather = solid('hide', (.008, .002, .003), (.15, .012, .012), .48, 4, .8, .22)
    brass = metal('brass', (.085, .032, .01), (.73, .43, .14))
    paper = solid('edges', (.18, .077, .03), (.64, .39, .17), .86)
    ink = oath_ink(light)
    halves = {-1: [], 1: []}
    curls = []
    wax, _, _, b = material('wax')
    b.inputs['Base Color'].default_value = (.49, .005, .003, 1)
    b.inputs['Emission Color'].default_value = (.8, .005, .003, 1)
    b.inputs['Emission Strength'].default_value = 0 if light else .85
    for side in halves:
        def part(name, bm, mat, bevel=0):
            o = obj(name, bm, mat, root, False, bevel)
            halves[side].append(o)
            return o
        part('board', box((w, h, .16), (side * w / 2, 0, .08)), leather, .065)
        for sy in (-1, 1):
            for dx, dy in ((.72, .24), (.24, .72)):
                part('corner', box((dx, dy, .24), (side * (w - dx / 2), sy * (h - dy) / 2, .08)), brass, .035)
            part('band', box((.32, .22, .19), (side * .21, sy * h * .36, .10)), brass, .025)
        # 공중에서 뒤집힐 때도 붉은 봉인이 보이도록 앞뒤 표지에 새긴다.
        for radius, mat in ((1.14, brass), (.97, leather), (.44, brass)):
            seal = ring(radius, -.02, .065, .75)
            bmesh.ops.translate(seal, verts=seal.verts, vec=(side * w / 2, 0, 0))
            part('seal', seal, mat)
        part('ruby', box((.50, .86, .14), (side * w / 2, 0, -.045)), wax, .06)
        # 겹겹이 쌓은 책장 가장자리와 굽은 속지. 접힌 상태에서는 두 면이 서로 겹치지 않는다.
        for i in range(5):
            part('leaves', box((w - .20 - .022 * (i % 3), h - .30 + .025 * (i % 2), .076),
                               (side * (w - .10) / 2, 0, .198 + i * .076)), paper, .016)
        bm = bmesh.new()
        uv = bm.loops.layers.uv.new()
        prev = []
        for j in range(13):
            row = []
            for i in range(25):
                u, v = i / 24, j / 12
                row.append(bm.verts.new((side * (.015 + (w - .18) * u), (v - .5) * (h - .25), half - .008)))
                if i and j:
                    corners = [prev[i-1], prev[i], row[i], row[i-1]]
                    face = bm.faces.new(corners if side > 0 else corners[::-1])
                    for loop in face.loops:
                        x, y, _ = loop.vert.co
                        loop[uv].uv = (.5 + .369 * x / (w - .165), .58 + .76 * y / (h - .25))
            prev = row
        page = part('vellum', bm, ink)
        page.shape_key_add(name='closed')
        curl = page.shape_key_add(name='opened')
        for pt in curl.data:
            u = abs(pt.co.x) / (w - .165)
            pt.co.z += (.16 + .44 * math.exp(-((u - .25) / .27)**2)) * math.sin(math.pi * u)
        curls.append(curl)

    def hinge(angle, x):
        pivot = Matrix.Translation((x, 0, half))
        for side, parts in halves.items():
            rotation = Matrix.Rotation(angle if side < 0 else 0, 4, 'Y')
            for o in parts:
                o.matrix_local = pivot @ rotation @ Matrix.Translation((0, 0, -half))

    hinge(math.pi, -w / 2)
    bpy.context.view_layer.update()
    fall = tumble(root, None, (0, 0, half), 'tome')

    def pose(f):
        fall(f)
        t = f / FPS - LAND
        # 떨어지기 직전 책등을 착지점에 맞춘다. 착지 후에는 뒷표지가 밀리지 않는다.
        u = min(1, max(0, (t + .23) / .23))
        u = u * u * (3 - 2 * u)
        root.rotation_quaternion = Quaternion((0, 0, 1), math.radians(23 * u)) @ root.rotation_quaternion
        a = min(1, max(0, t / .30))
        bounce = min(1, max(0, (t - .30) / .11))
        hinge(math.pi * (1 - a * a * (2 - a)) + .085 * math.sin(math.pi * bounce), -w / 2 * (1 - u))
        for curl in curls:
            curl.value = min(1, a * 4)
    return pose


# ── 금화 ─────────────────────────────────────────────────

COIN = (.36, .085)


def coin_mesh(seed):
    """손으로 두드려 찍은 금화. 테가 고르지 않고 가운데에 왕관 쓴 얼굴이 돋아 있다."""
    rnd = random.Random(seed)
    r, t = COIN
    bm = bmesh.new()
    sides = 36
    prof = [(0, .30), (.30, .30), (.62, .28), (.70, .30), (.78, .50), (.90, .50), (.985, .36), (1, 0)]
    prof = [*prof, *[(a, -b) for a, b in reversed(prof[:-1])]]
    cut = rnd.uniform(0, math.tau)
    rows = []
    for a, z in prof:
        row = []
        for i in range(sides):
            ang = i * math.tau / sides
            k = 1 + .035 * noise.noise(Vector((math.cos(ang), math.sin(ang), seed * 3.1)) * 1.7)
            k -= .05 * max(0, math.cos(ang - cut) - .86) / .14 * (a > .75)
            row.append(bm.verts.new((math.cos(ang) * a * r * k, math.sin(ang) * a * r * k, z * t * 2)))
        rows.append(row if a else [row[0]])
        if not a:
            for v in row[1:]:
                bm.verts.remove(v)
    for p, q in zip(rows, rows[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            f = [p[0], q[i], q[j]] if len(p) == 1 else [p[i], p[j], q[0]] if len(q) == 1 else [p[i], p[j], q[j], q[i]]
            bm.faces.new(f)
    for side in (1, -1):     # 두개골과 왕관
        parts = [((0, -.02), .19, .20), ((0, -.21), .11, .10), *[((x, .20 + .05 * (x == 0)), .055, .10) for x in (-.14, 0, .14)]]
        for (x, y), rx, ry in parts:
            b = bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=6, radius=1)
            for v in b['verts']:
                v.co = Vector((v.co.x * rx * r * 1.5 + x * r * 1.5, v.co.y * ry * r * 1.5 + y * r * 1.5, side * (t * .58 + v.co.z * t * .34)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new('coin')
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    return me


def gold_material(k):
    dark, light = [((.30, .14, .028), (.98, .60, .16)), ((.24, .105, .020), (.84, .47, .11)), ((.36, .19, .050), (1.0, .72, .28))][k]
    return metal(f'gold{k}', dark, light, .44, 3.4)


def sack(root):
    """목이 풀려 옆으로 쓰러진 가죽 주머니. 입에서 금화가 쏟아진다."""
    leather = solid('sack', (.030, .015, .008), (.17, .088, .042), .78, 2.6, .8)
    prof = smooth_profile([(0, 0), (.80, .06), (1.18, .50), (1.16, 1.05), (.80, 1.60), (.46, 1.90), (.44, 2.04), (.66, 2.34), (.74, 2.46)], 5)
    bm = lathe(prof, 56)
    for v in bm.verts:
        a = math.atan2(v.co.y, v.co.x)
        fold = math.exp(-((v.co.z - 1.95) / .55) ** 2)
        k = 1 + .16 * fold * math.sin(a * 9 + 1.7 * noise.noise(v.co)) + .13 * noise.noise(v.co * .9) + .05 * noise.noise(v.co * 2.6)
        v.co.x *= k; v.co.y *= k
    o = obj('sack', bm, leather, root)
    o.modifiers.new('thick', 'SOLIDIFY').thickness = .07
    obj('tie', ring(.50, 1.97, .06, 1, 40, .1), solid('cord', (.05, .028, .014), (.25, .15, .075), .8, 9), root)
    return o


def rigid_world(frames):
    scene = bpy.context.scene
    bpy.ops.rigidbody.world_add()
    world = scene.rigidbody_world
    world.substeps_per_frame = 24
    world.solver_iterations = 30
    world.point_cache.frame_end = frames
    scene.gravity = (0, 0, -GRAVITY)


def rigid(o, passive, shape, grip=(.95, .06, .82), kinematic=False):
    """grip = 마찰, 반발, 회전 감쇠."""
    bpy.context.view_layer.objects.active = o
    bpy.ops.rigidbody.object_add(type='PASSIVE' if passive else 'ACTIVE')
    rb = o.rigid_body
    rb.collision_shape = shape
    rb.friction, rb.restitution, rb.angular_damping = grip
    rb.linear_damping = .06
    rb.use_margin = True
    rb.collision_margin = .004
    rb.kinematic = kinematic
    return rb


def slab(size, center, grip):
    """보이지 않는 벽·바닥. 물리는 물체의 원점을 상자 가운데로 보므로 형태가 아니라 물체를 옮긴다."""
    o = obj('slab', box(size), None)
    o.location = center
    o.hide_render = True
    rigid(o, True, 'BOX', grip)
    return o


def hull(profile, matrix):
    """동전이 부딪히는 보이지 않는 몸."""
    o = obj('proxy', lathe(profile, 16), None)
    o.matrix_world = matrix
    rigid(o, True, 'CONVEX_HULL')
    o.hide_render = True


def turn(axis, degrees):
    return Matrix.Rotation(math.radians(degrees), 4, axis)


BOTTLE = [(0, 0), (.9, .1), (1.12, .8), (.6, 1.5), (.42, 2.35), (0, 2.4)]


def spill(kind, variant):
    """중력으로 실제로 떨어뜨려 멈춘 자리를 얻는다. 프레임마다의 자세 목록을 돌려준다."""
    scene = bpy.context.scene
    rnd = random.Random(f'{kind}{variant}')
    count = {'few': [6, 8, 7], 'pile': [30, 34], 'hoard': [92]}[kind][variant]
    spread = {'few': 5.0, 'pile': 2.6, 'hoard': 2.2}[kind]
    frames = CELLS[kind][2]
    grip = (.75, .22, .45) if kind == 'few' else (.95, .06, .82)
    rigid_world(frames + 40)
    slab((60, 60, 1), (0, 0, -.5), grip)
    # 금화 더미에 놓이는 물건: (뿌리, 놓인 자리, 바닥에 닿는 시각)
    props = []
    if kind in ('pile', 'hoard'):
        bag = bpy.data.objects.new('bag', None)
        scene.collection.objects.link(bag)
        sack(bag)
        size = .74 if kind == 'pile' else 1.0
        # 뒤쪽에 떨어져 입을 앞으로 두고 쓰러진다.
        rest = Matrix.Translation((1.25 * size, 1.35 * size, .92 * size)) @ turn('Z', -38) @ turn('X', 98) @ Matrix.Scale(size, 4)
        props.append((bag, rest, .40))
        hull([(0, .05), (1.1, .3), (1.2, .9), (.6, 1.75), (.62, 2.3), (0, 2.3)], rest)
    tracks = []
    for _, rest, land in props:
        poses = []
        for f in range(1, frames + 41):
            s = (f - 1) / FPS
            u = min(1, s / land)
            lift = max(0, 6 * (1 - u * u)) + (.34 * math.sin(math.pi * min(1, (s - land) / .13)) if s > land else 0)
            # 부딪히는 몸은 처음부터 누운 자리에 둔다. 떨어지는 물건으로 동전을 때리면 몇 개가 멀리 튕겨 나간다.
            poses.append(Matrix.Translation((0, 0, lift)) @ rest @ turn('X', -75 * (1 - u) ** 1.4))
        tracks.append(poses)
    coins = coin_set(count, rnd)
    seats = [(0, 0), *[(math.cos(k * math.pi / 3), math.sin(k * math.pi / 3)) for k in range(6)]]
    if kind == 'hoard':
        seats += [(math.cos(k * math.pi / 6 + .26) * 1.93, math.sin(k * math.pi / 6 + .26) * 1.93) for k in range(12)]
    pour = Vector((-.35, -.75, 0)) * {'few': 0, 'pile': .74, 'hoard': 1}[kind]
    for i, o in enumerate(coins):
        # 서로 겹치지 않게 벌집 자리로 층층이 쌓아 놓고 놓아준다. 겹친 채 시작하면 물리가 밀어내며 사방으로 튄다.
        slot = seats[i % len(seats)]
        layer = i // len(seats)
        flat = Matrix.Rotation(layer * .5, 2) @ Vector(slot) * .86 + Vector((rnd.uniform(-.04, .04), rnd.uniform(-.04, .04)))
        start = Vector((flat.x, flat.y, 3.4 + layer * .50)) + pour
        fly = Vector((flat.x * spread, flat.y * spread, rnd.uniform(27, 33) - (10 if props else 0)))
        if kind == 'few':
            fly += Vector((rnd.uniform(-2, 2), rnd.uniform(-2, 2), rnd.uniform(-4, 6)))
        q = Quaternion(Vector([rnd.uniform(-1, 1) for _ in range(3)]).normalized(), rnd.uniform(0, .45))
        spin = Quaternion(Vector([rnd.uniform(-1, 1) for _ in range(3)]).normalized(), rnd.uniform(.06, .30))
        o.rotation_mode = 'QUATERNION'
        rb = rigid(o, False, 'CYLINDER', grip, True)
        for f in (1, 2, 3):   # 짧게 끌어 준 속도를 물리가 이어받는다
            o.location = start + fly * ((f - 1) / FPS)
            o.rotation_quaternion = q
            o.keyframe_insert('location', frame=f); o.keyframe_insert('rotation_quaternion', frame=f)
            q = spin @ q
        rb.kinematic = True; rb.keyframe_insert('kinematic', frame=1); rb.keyframe_insert('kinematic', frame=2)
        rb.kinematic = False; rb.keyframe_insert('kinematic', frame=3)
    track = settle(coins, frames + 40)
    # 더미에서 떨어져 굴러간 동전은 처음부터 그리지 않는다. 줍는 자리가 한 덩어리로 읽혀야 한다.
    limit = {'few': 9, 'pile': 2.9, 'hoard': 3.6}[kind]
    kept = [i for i in range(count) if max(m[i].translation.xy.length for m in track) < limit]
    for i, o in enumerate(coins):
        o.hide_render = i not in kept
    drift = max((track[frames - 1][i].translation - track[-1][i].translation).length for i in kept)
    reach = max(track[-1][i].translation.xy.length for i in kept)
    print(f'SPILL {kind}{variant} coins={len(kept)}/{count} drift={drift:.3f} reach={reach:.2f}')

    def pose(f):
        f = min(f, frames - 1)
        for o, m in zip(coins, track[f]):
            o.matrix_world = m
        for (root, *_), poses in zip(props, tracks):
            root.matrix_world = poses[f]
    return pose


def coin_set(count, rnd, size=1):
    meshes = [coin_mesh(k) for k in range(6)]
    mats = [gold_material(k) for k in range(3)]
    for me in meshes:
        me.materials.append(mats[0])
    coins = []
    for i in range(count):
        o = bpy.data.objects.new(f'coin{i}', meshes[i % len(meshes)])
        bpy.context.scene.collection.objects.link(o)
        o.material_slots[0].link = 'OBJECT'
        o.material_slots[0].material = mats[rnd.choice((0, 0, 1, 1, 2))]
        k = rnd.uniform(.92, 1.08) * size
        o.scale = (k, k, k)
        coins.append(o)
    return coins


def settle(coins, frames):
    """물리를 끝까지 돌려 동전의 자세를 받아 적고 물리 세계를 지운다."""
    scene = bpy.context.scene
    track = []
    for f in range(1, frames + 1):
        scene.frame_set(f)
        dg = bpy.context.evaluated_depsgraph_get()
        track.append([o.evaluated_get(dg).matrix_world.copy() for o in coins])
    bpy.ops.rigidbody.world_remove()
    for o in coins:
        o.animation_data_clear()
    return track


# ── 보급 상자 ─────────────────────────────────────────────

CHEST = (7.2, 4.6, 2.75, 1.45)   # 폭, 깊이, 몸통 높이, 뚜껑 둥근 높이
INSIDE = 1.2                     # 바닥에 떨어지는 물약·금화와 같은 배율(pickups.json 의 scale)
KINDS = ('heal', 'mana', 'rejuv')
# 담긴 금화의 단계: (동전 수, 금화 바닥의 높이와 봉긋함, 앞바닥에 흩어지는 동전 수, 병이 꽂히는 자리들).
# 앞의 둘은 물약 한 병, 마지막은 두 배로 주는 방의 두 병. 병의 종류는 자리마다 따로 찍어 게임이 겹쳐 그린다.
FILL = (
    (44, -1.35, .45, 5, ((-.30, .05, -.85, -11, 6),)),
    (84, -.62, .72, 8, ((-.30, .10, .02, -12, 7),)),
    (90, -.55, 1.0, 12, ((-1.45, .05, .30, -13, 8), (1.45, .10, .34, 15, 4))),
)


def oak(name, dark, light):
    """결이 폭 방향으로 흐르는 묵은 참나무. 널마다 밝기가 조금씩 다르다."""
    m, n, l, b = material(name)
    co = n.new('ShaderNodeTexCoord')
    grain = n.new('ShaderNodeMapping'); grain.inputs['Scale'].default_value = (.35, 2.6, 2.6)
    l.new(co.outputs['Object'], grain.inputs['Vector'])
    tex = n.new('ShaderNodeTexNoise')
    tex.inputs['Scale'].default_value = 2.2; tex.inputs['Detail'].default_value = 8; tex.inputs['Roughness'].default_value = .7; tex.inputs['Distortion'].default_value = .6
    l.new(grain.outputs['Vector'], tex.inputs['Vector'])
    info = n.new('ShaderNodeObjectInfo')
    vary = n.new('ShaderNodeMath'); vary.operation = 'MULTIPLY_ADD'; vary.inputs[1].default_value = .16; vary.inputs[2].default_value = -.08
    l.new(info.outputs['Random'], vary.inputs[0])
    add = n.new('ShaderNodeMath'); add.operation = 'ADD'
    l.new(tex.outputs['Fac'], add.inputs[0]); l.new(vary.outputs[0], add.inputs[1])
    ao = n.new('ShaderNodeAmbientOcclusion'); ao.inputs['Distance'].default_value = .5; ao.samples = 8
    mix = n.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs['Factor'].default_value = .8
    l.new(ramp(n, l, add.outputs[0], [(.32, dark), (.70, light)]).outputs['Color'], mix.inputs['A'])
    l.new(ao.outputs['Color'], mix.inputs['B'])
    l.new(mix.outputs['Result'], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = .62
    bump(n, l, b, tex.outputs['Fac'], .55, .07)
    return m


def plank(size, center, mat, parent, seed):
    bm = box(size, center)
    bmesh.ops.subdivide_edges(bm, edges=[e for e in bm.edges if e.calc_length() > 1], cuts=7, use_grid_fill=True)
    for v in bm.verts:
        v.co += Vector([.045 * noise.noise(v.co * 1.1 + Vector((seed * 5, k * 9, 0))) for k in range(3)])
    return obj('plank', bm, mat, parent, False, .035)


def chest(level, kinds=(), books=None, light=False):
    """쇠띠를 두른 참나무 상자. 뚜껑이 젖혀지면 금화 사이에 꽂힌 물약이 드러난다. level 이 None 이면 금화가 없다.

    books 를 주면 정예 상자: 같은 틀을 검은 나무와 황동 띠로 짜고 붉은 천을 깔아 마법서를 그 수만큼 담는다.
    """
    w, d, h, arch = CHEST
    root = bpy.data.objects.new('chest', None)
    lid = bpy.data.objects.new('lid', None)
    hold = bpy.data.objects.new('hold', None)
    for o in (root, lid, hold):
        bpy.context.scene.collection.objects.link(o)
    lid.parent = hold.parent = root
    lid.location = (0, d / 2, h)
    wood = oak('oak', (.022, .009, .005), (.200, .078, .036))
    dark = oak('inner', (.010, .005, .003), (.062, .028, .015))
    iron = metal('iron', (.012, .011, .012), (.235, .205, .180), .40)
    brass = metal('brass', (.065, .032, .010), (.78, .49, .17), .30)
    if books is not None:
        wood = oak('ebony', (.007, .005, .006), (.066, .040, .036))
        iron = metal('trim', (.050, .024, .009), (.56, .34, .125), .36)
    wall, rows = .30, 3
    for k in range(rows):
        z, t = .16 + (k + .5) * (h - .16) / rows, (h - .16) / rows - .035
        for y in (-1, 1):
            plank((w, wall, t), (0, y * (d - wall) / 2, z), wood, root, k + y)
        for x in (-1, 1):
            plank((wall, d - wall * 2, t), (x * (w - wall) / 2, 0, z), wood, root, k + x * 3)
    plank((w - .2, d - .2, .22), (0, 0, .22), dark, root, 9)
    for y in (-1, 1):       # 안쪽 벽은 어둡다
        obj('inner', box((w - wall * 2, .03, h - .4), (0, y * (d / 2 - wall - .02), h / 2)), dark, root, False)
    for x in (-1, 1):
        obj('inner', box((.03, d - wall * 2, h - .4), (x * (w / 2 - wall - .02), 0, h / 2)), dark, root, False)

    def stud(x, y, z, axis, parent, r=.13):
        bm = lathe([(r, 0), (r * .92, r * .45), (r * .5, r * .78), (0, r * .85)], 14)
        bmesh.ops.transform(bm, verts=bm.verts, matrix=Matrix.Translation((x, y, z)) @ Vector((0, 0, 1)).rotation_difference(Vector(axis)).to_matrix().to_4x4())
        obj('stud', bm, brass, parent)
    # 몸통의 쇠띠, 모서리쇠, 테두리
    for x in (-2.05, 2.05):
        for y in (-1, 1):
            obj('strap', box((.62, .09, h - .02), (x, y * (d / 2 + .035), h / 2)), iron, root, False, .025)
        for z in (.55, 1.45, 2.30):
            stud(x, -d / 2 - .08, z, (0, -1, 0), root)
    for x in (-1, 1):
        for y in (-1, 1):
            obj('corner', box((.60, .10, h), (x * (w / 2 - .26), y * (d / 2 + .04), h / 2)), iron, root, False, .025)
            obj('corner', box((.10, .60, h), (x * (w / 2 + .04), y * (d / 2 - .26), h / 2)), iron, root, False, .025)
            obj('foot', box((.72, .72, .26), (x * (w / 2 - .22), y * (d / 2 - .22), .10)), iron, root, False, .05)
        for z in (.55, 1.45, 2.30):
            stud(x * (w / 2 - .28), -d / 2 - .09, z, (0, -1, 0), root, .10)
        for z in (.55, 2.30):
            stud(x * (w / 2 + .09), -d / 2 + .30, z, (x, 0, 0), root, .10)
        obj('rail', box((.14, d + .16, .24), (x * (w / 2 + .03), 0, h - .11)), iron, root, False, .03)
        # 옆 손잡이
        bm = ring(.52, 0, .075, 1, 28, .04)
        bmesh.ops.transform(bm, verts=bm.verts, matrix=Matrix.Translation((x * (w / 2 + .16), 0, 1.32)) @ turn('Y', 82 * x))
        obj('ring', bm, iron, root)
        obj('boss', box((.14, .50, .30), (x * (w / 2 + .08), 0, 1.86)), iron, root, False, .04)
    for y in (-1, 1):
        obj('rail', box((w + .16, .14, .24), (0, y * (d / 2 + .03), h - .11)), iron, root, False, .03)
    # 자물쇠판
    obj('plate', box((1.25, .13, 1.15), (0, -d / 2 - .09, h - .72)), brass, root, False, .05)
    obj('hole', box((.16, .03, .42), (0, -d / 2 - .165, h - .82)), dark, root, False)
    for x in (-.46, .46):
        for z in (h - .32, h - 1.12):
            stud(x, -d / 2 - .15, z, (0, -1, 0), root, .075)

    # 뚜껑: 둥글게 이어 붙인 널과 그 위의 쇠띠
    def arc(x0, x1, a0, a1, out, inn, n=6):
        bm = bmesh.new()
        prev = None
        for t in np.linspace(a0, a1, n + 1):
            def at(x, o):
                return bm.verts.new((x, -math.cos(t) * (d / 2 + o) - d / 2, math.sin(t) * (arch + o)))
            row = [at(x0, out), at(x1, out), at(x1, inn), at(x0, inn)]
            if prev:
                for i in range(4):
                    bm.faces.new((prev[i], prev[(i + 1) % 4], row[(i + 1) % 4], row[i]))
            else:
                bm.faces.new(row)
            prev = row
        bm.faces.new(prev[::-1])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        return bm
    staves = 7
    for k in range(staves):
        a0, a1 = math.pi * k / staves + .012, math.pi * (k + 1) / staves - .012
        obj('stave', arc(-w / 2, w / 2, a0, a1, 0, -.20, 3), wood, lid, False, .03)
    obj('lining', arc(-w / 2 + .1, w / 2 - .1, .02, math.pi - .02, -.21, -.24, 18), dark, lid, True)
    for x in (-1, 1):
        bm = bmesh.new()
        faces = []
        for off in (0, -.26):
            faces.append([bm.verts.new((x * (w / 2 + off - .01), -math.cos(t) * (d / 2 - .05) - d / 2, math.sin(t) * (arch - .05))) for t in np.linspace(0, math.pi, 17)])
        bm.faces.new(faces[0]); bm.faces.new(faces[1][::-1])
        for i in range(17):
            j = (i + 1) % 17
            bm.faces.new((faces[0][i], faces[0][j], faces[1][j], faces[1][i]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        obj('cap', bm, wood, lid, False)
        obj('strap', arc(x * (w / 2 - .30) - .30, x * (w / 2 - .30) + .34, 0, math.pi, .08, -.03, 20), iron, lid, False, .02)
        obj('strap', arc(x * 2.05 - .31, x * 2.05 + .31, 0, math.pi, .08, -.03, 20), iron, lid, False, .02)
        for t in (.5, 1.1, 2.0):
            for at in (x * 2.05, x * (w / 2 - .28)):
                stud(at, -math.cos(t) * (d / 2 + .08) - d / 2, math.sin(t) * (arch + .08), (0, -math.cos(t) * arch, math.sin(t) * d / 2), lid, .11)
    obj('rail', box((w + .16, .13, .22), (0, -d - .02, .10)), iron, lid, False, .03)
    obj('hasp', box((.62, .12, .98), (0, -d - .19, -.22)), brass, lid, False, .05)
    stud(0, -d - .25, -.46, (0, -1, 0), lid, .15)
    if level is not None:
        stock(hold, level, kinds)
    if books is not None:
        library(root, lid, hold, books, light)
    return root, lid, hold


# 정예 상자에 담긴 마법서의 자리(가운데 x·y·z, 좌우로 돌린 각, 뒤로 기댄 각). 앞이 한 권, 뒤가 세 권.
SHELF = {
    1: ((0, .15, 2.70, 0, 50),),
    3: ((-1.80, .60, 2.95, 14, 56), (1.80, .60, 2.95, -14, 56), (0, -.52, 2.45, 0, 42)),
}


def library(root, lid, hold, books, light):
    """정예 상자의 속: 붉은 천을 깔고 마법서를 뒤로 기대 놓는다. 책 뒤에서 새는 빛이 천과 뚜껑 안쪽을 물들인다.

    빛만 찍을 때(light)는 천에 번지는 빛을 약하게 둔다. 세면 어두운 방에서 붉은 천이 형광색으로 뜬다.
    """
    w, d, h, arch = CHEST
    iw, idp = w - .66, d - .66
    velvet = solid('velvet', (.026, .004, .005), (.060, .010, .010), .92, 1.1, .3)
    velvet.node_tree.nodes['Principled BSDF'].inputs['Sheen Weight'].default_value = .6
    velvet.node_tree.nodes['Principled BSDF'].inputs['Sheen Tint'].default_value = (.75, .16, .12, 1)
    cloth = bmesh.new()
    n = 28
    grid = []
    for y in np.linspace(-1, 1, n):
        row = []
        for x in np.linspace(-1, 1, n):
            edge = max(abs(x), abs(y)) ** 6     # 벽을 타고 오르며 접히는 가장자리
            p = Vector((x * iw / 2, y * idp / 2, 0))
            fold = .16 * noise.noise(p * 1.1) + .10 * noise.noise(p * 2.7 + Vector((4, 0, 0)))
            row.append(cloth.verts.new((p.x, p.y, .95 + 1.35 * edge + fold * (1 - .5 * edge))))
        grid.append(row)
    for a, b in zip(grid, grid[1:]):
        for i in range(n - 1):
            cloth.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    obj('velvet', cloth, velvet, root)
    obj('padding', arc_cloth(iw / 2 + .10, d, arch), velvet, lid)
    for x, y, z, side, back in SHELF.get(books, ()):
        book, _, center = tome()
        book.parent = hold
        book.matrix_local = Matrix.Translation((x, y, z)) @ turn('Z', side) @ turn('X', back) @ Matrix.Translation(-Vector(center))
    if books:
        ember = bpy.data.lights.new('ember', 'AREA')
        ember.shape = 'RECTANGLE'
        ember.size, ember.size_y = iw * (.55 if books == 1 else .85), .5
        ember.energy = (300 if books == 1 else 420) * (.16 if light else .8)
        ember.color = (1, .52, .20)
        o = bpy.data.objects.new('ember', ember)
        bpy.context.scene.collection.objects.link(o)
        o.parent = hold
        o.location = (0, 1.15, 2.05)
        o.visible_camera = False
        o.rotation_euler = (math.radians(180 - 12), 0, 0)   # 위를 본다


def arc_cloth(half, d, arch):
    """뚜껑 안쪽에 덧댄 천."""
    bm = bmesh.new()
    rows = []
    for t in np.linspace(.06, math.pi - .06, 20):
        rows.append([bm.verts.new((x, -math.cos(t) * (d / 2 - .27) - d / 2, math.sin(t) * (arch - .27) + .03 * noise.noise(Vector((x * 1.4, t * 3, 0))))) for x in np.linspace(-half, half, 16)])
    for a, b in zip(rows, rows[1:]):
        for i in range(15):
            bm.faces.new((a[i], b[i], b[i + 1], a[i + 1]))
    return bm


def stock(hold, level, kinds):
    """상자 속: 봉긋하게 쌓인 금화 사이에 물약이 꽂혀 있다. 물리로 한 번 쌓아 그 자리를 굳힌다.

    kinds 는 자리마다 그릴 물약의 종류. None 이면 자리만 비워 두어 병을 겹쳐 그려도 금화가 맞물린다.
    """
    w, d, h, _ = CHEST
    count, floor, dome, _, seats = FILL[level]
    rnd = random.Random('stock')
    rigid_world(150)
    iw, idp = w - .66, d - .66
    for k in (-1, 1):
        slab((iw + 1, 1, 14), (0, k * (idp / 2 + .5), h + 4), (.3, .05, .8))
        slab((1, idp + 1, 14), (k * (iw / 2 + .5), 0, h + 4), (.3, .05, .8))
    mound = bmesh.new()
    n = 14
    grid = [[mound.verts.new((x * iw / 2, y * idp / 2, h + floor + dome * (1 - x * x) * (1 - y * y * .8))) for x in np.linspace(-1, 1, n)] for y in np.linspace(-1, 1, n)]
    for a, b in zip(grid, grid[1:]):
        for i in range(n - 1):
            mound.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    bed = obj('bed', mound, gold_material(1), None, True)
    rigid(bed, True, 'MESH')
    for (x, y, z, side, back), kind in zip(seats, [*kinds, None, None]):
        rest = Matrix.Translation((x, y, h + z)) @ turn('Y', side) @ turn('X', back) @ Matrix.Scale(INSIDE, 4)
        hull(BOTTLE, rest)
        if kind:
            root, flask, _ = potion(kind)
            root.matrix_world = rest
            flask.pour(rest.to_3x3().inverted() @ Vector((0, 0, 1)))
            root.parent = hold
            for o in root.children_recursive:
                o['bottle'] = True
    coins = coin_set(count, rnd, INSIDE)
    for i, o in enumerate(coins):
        col, row, layer = i % 6, i // 6 % 4, i // 24
        o.location = ((col - 2.5) * 1.02 + rnd.uniform(-.05, .05), (row - 1.5) * .94 + rnd.uniform(-.05, .05), h + 3.4 + layer * .7)
        o.rotation_mode = 'QUATERNION'
        o.rotation_quaternion = Quaternion(Vector([rnd.uniform(-1, 1) for _ in range(3)]).normalized(), rnd.uniform(0, .6))
        rigid(o, False, 'CYLINDER')
    last = settle(coins, 150)[-1]
    kept = 0
    for o, m in zip(coins, last):
        inside = abs(m.translation.x) < iw / 2 and abs(m.translation.y) < idp / 2 and m.translation.z < h + 1.6
        o.hide_render = not inside
        kept += inside
        o.parent = hold
        o.matrix_world = m
    bed.parent = hold
    print(f'STOCK {level} coins={kept}/{len(coins)} top={max(m.translation.z for m in last) - h:.2f}')


def unlock(root, lid, hold, level, emptied=False):
    """묵직하게 떨어져 한 번 튀고, 뚜껑이 젖혀지며 든 것이 솟는다. 동전 몇 닢은 앞바닥에 흩어진다. emptied 면 뚜껑이 다 젖혀진 채."""
    frames = CELLS['chest'][2]
    w, d, h, _ = CHEST
    sink = 1.85 if level is not None else .8     # 뚜껑 밑에 숨어 있는 깊이. 책은 바닥을 뚫지 않을 만큼만 내린다.
    yaw = turn('Z', 33)
    corners = [Vector((x * w / 2, y * d / 2, 0)) for x in (-1, 1) for y in (-1, 1)]
    rnd = random.Random('loose')
    loose = []
    if level is not None:
        for i, o in enumerate(coin_set(FILL[level][3], rnd, INSIDE)):
            to = yaw @ Vector((.9 + rnd.gauss(0, 1.35), -d / 2 - .75 - abs(rnd.gauss(0, .95)), .10 + .012 * i))
            loose.append((o, yaw @ Vector((to.x * .25, -1.0, h + .4)), to, .76 + .015 * i, .34 + .10 * rnd.random(), Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0)).normalized(),
                          Quaternion((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0), rnd.uniform(0, .10))))

    def ease(t, a, b):
        u = max(0, min(1, (t - a) / (b - a)))
        return u * u * (3 - 2 * u)

    def pose(f):
        t = f / FPS
        rise, z0 = 8.0, 2.0
        up, fall = math.sqrt(2 * (rise - z0) / GRAVITY), math.sqrt(2 * rise / GRAVITY)
        if t < LAND:
            s = t * (up + fall) / LAND - up
            z, lean = rise - .5 * GRAVITY * s * s, math.radians(9) * (1 - (t / LAND) ** 2 * .45)
        else:
            u = t - LAND
            z = .34 * 4 * (u / .11) * (1 - u / .11) if u < .11 else 0
            lean = math.radians(5) * max(0, 1 - u / .11)
        tilt = Matrix.Rotation(lean, 4, Vector((.75, -.65, 0)))
        m = tilt @ yaw
        root.matrix_world = Matrix.Translation((0, 0, z - min((m @ c).z for c in corners))) @ m
        # 뚜껑은 젖혀지며 살짝 넘어갔다가 경첩에 걸려 되돌아온다.
        open_ = 1.10 * ease(t, .68, .90) - .10 * ease(t, .90, 1.04)
        lid.rotation_euler = (math.radians(-106) * (1 if emptied else open_), 0, 0)
        spring = 1.14 * ease(t, .71, .92) - .14 * ease(t, .92, 1.06)
        hold.location = (0, 0, -sink * (1 - spring))
        for o, a, b, t0, span, axis, flat in loose:
            u = (t - t0) / span
            o.hide_render = u <= 0
            u = max(0, min(1, u))
            hop = .5 * math.sin(math.pi * max(0, min(1, (t - t0 - span) / .10)))
            p = a.lerp(b, u)
            p.z = a.z + (b.z - a.z) * u + 2.6 * 4 * u * (1 - u) + (hop if t > t0 + span else 0)
            o.matrix_world = Matrix.Translation(p) @ (Quaternion(axis, 9 * (1 - u)) @ flat).to_matrix().to_4x4() @ Matrix.Scale(INSIDE, 4)
    return pose


# ── 낙하 ─────────────────────────────────────────────────

LAND = .60     # 바닥에 닿는 시각(초). 게임의 착지 연출(PickupArt.LandTime)과 맞춘다.


def tumble(root, flask, center, kind):
    """튀어 올랐다가 돌면서 떨어지고, 한 번 짧게 튄 뒤 바닥에서 뒤뚱거리다 선다."""
    frames = CELLS[kind][2]
    verts = [o.matrix_local @ v.co for o in root.children for v in o.data.vertices]
    step = max(1, len(verts) // 1500)
    verts = np.array([v[:] for v in verts[::step]])
    book = kind == 'tome'
    yaw = {'tome': -34, 'elixir': 12, 'heal': 20, 'mana': -25, 'rejuv': 5}[kind]
    rest = Quaternion((0, 0, 1), math.radians(yaw))
    axis = Vector((1, .35, .15) if not book else (.75, .8, .1)).normalized()
    rise, z0 = 11.0 if kind in ('heal', 'mana', 'rejuv') else 13.0, 3.0
    up = math.sqrt(2 * (rise - z0) / GRAVITY)
    fall = math.sqrt(2 * rise / GRAVITY)
    speed = (up + fall) / LAND
    lean0 = math.radians(9 if book else 13)
    com = Vector(center)
    slosh = Vector((0, 0, 1))
    result = []
    for f in range(frames):
        t = f / FPS
        after = t - LAND
        settle = max(0, 1 - max(after, 0) / ((frames - 4) / FPS - LAND))
        if after < 0:
            s = t * speed - up
            z = rise - .5 * GRAVITY * s * s
            left = 1 - t / LAND
            q = Quaternion(axis, math.tau * (1 if not book else 1) * left + 0) @ rest
            wob = lean0 * (1 - left)
        else:
            hop = [(.15, .62), (.09, .16)] if not book else [(.10, .30), (.06, .06)]
            z, u = 0, after
            for d, h in hop:
                if u < d:
                    z = h * 4 * (u / d) * (1 - u / d)
                    break
                u -= d
            q = rest
            wob = lean0 * math.exp(-after * (3.2 if not book else 13)) * settle ** 1.5
        a = 2.2 + 17 * max(after, 0) if not book else 2.6 + 26 * max(after, 0)
        q = Quaternion(Vector((math.cos(a), math.sin(a), 0)), wob) @ q
        m = np.array(q.to_matrix())
        low = (verts @ m.T)[:, 2].min()
        base = -low + max(z, 0)              # 가장 낮은 점이 바닥에 닿게
        if after < 0:
            base = max(-low, z - (m @ np.array(com))[2] + com.z)
        shift = q @ com - rest @ com
        loc = Vector((-shift.x, -shift.y, base))
        result.append((loc, q))
        root['pose'] = f

    def pose(f):
        nonlocal slosh
        loc, q = result[min(f, frames - 1)]
        root.rotation_mode = 'QUATERNION'
        root.location = loc
        root.rotation_quaternion = q
        if flask:
            up_now = q.inverted() @ Vector((0, 0, 1))
            slosh = slosh.lerp(up_now, .42) if 0 < f < frames - 1 else up_now
            flask.pour(slosh)
    return pose


# ── 촬영 ─────────────────────────────────────────────────

def area(name, loc, size, power, color, target=(0, 0, 1)):
    d = bpy.data.lights.new(name, 'AREA')
    d.size = size
    d.energy = power
    d.color = color
    o = bpy.data.objects.new(name, d)
    o.location = loc
    o.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.collection.objects.link(o)
    return o


def studio(size, origin, scale, samples, gold=False, light=False):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    prefs = bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type = 'OPTIX'
    prefs.get_devices()
    for d in prefs.devices:
        d.use = d.type == 'OPTIX'
    c = scene.cycles
    c.device = 'GPU'
    c.samples = samples
    c.use_adaptive_sampling = True
    c.adaptive_threshold = .02
    c.use_denoising = True
    c.denoiser = 'OPENIMAGEDENOISE'
    c.max_bounces = 14
    c.transmission_bounces = 12
    c.film_exposure = 1
    scene.render.film_transparent = True
    c.film_transparent_glass = True
    c.film_transparent_roughness = .2
    scene.render.use_persistent_data = True
    scene.render.filter_size = 1.2
    scene.view_settings.view_transform = 'Standard'
    scene.view_settings.look = 'None'
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.image_settings.compression = 40
    scene.render.resolution_x = round(size[0] * ART)
    scene.render.resolution_y = round(size[1] * ART)
    scene.render.resolution_percentage = 100
    world = bpy.data.worlds.new('crypt')
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (.030, .036, .050, 1)
    world.node_tree.nodes['Background'].inputs[1].default_value = 0 if light else .8
    # 왼쪽 위의 횃불, 오른쪽 뒤의 달빛 창, 앞바닥에서 되비치는 촛불. 방 안 배치와 같은 색을 쓴다.
    if not light:
        area('torch', (-7, -7, 11), 3.2, 1500, (1, .80, .56))
        area('window', (8, 7, 8), 3.0, 1050, (.52, .66, 1))
        area('candle', (4, -9, 1.8), 1.6, 240, (1, .58, .26))
    if gold and not light:   # 눕거나 기댄 동전의 윗면이 카메라로 되비추는 방향. 이 빛이 없으면 작은 화면에서 테두리만 남아 고리로 보인다.
        hearth = area('hearth', (0, 15, 8.5), 10, 1500, (1, .80, .50))
        lit = bpy.data.collections.new('lit')   # 유리에는 비추지 않는다. 병 속이 허옇게 뜬다.
        for o in scene.objects:
            if o.type == 'MESH' and not o.name.startswith(('glass', 'liquid')):
                lit.objects.link(o)
        hearth.light_linking.receiver_collection = lit
    cam = bpy.data.cameras.new('iso')
    cam.type = 'ORTHO'
    cam.ortho_scale = max(size) / scale
    cam.clip_end = 200
    o = bpy.data.objects.new('iso', cam)
    o.rotation_euler = (math.radians(60), 0, 0)
    view = o.rotation_euler.to_matrix()
    o.location = view @ Vector(((size[0] / 2 - origin[0]) / scale, (origin[1] - size[1] / 2) / scale, 60))
    scene.collection.objects.link(o)
    scene.camera = o


def main():
    work, target, mode, *rest = [*sys.argv[sys.argv.index('--') + 1:], 'all'][:5]
    samples = int(rest[0]) if rest and rest[0].isdigit() else 96
    light = 'light' in rest
    kind, _, variant = target.partition(':')
    bpy.ops.wm.read_factory_settings(use_empty=True)
    gold = kind in ('few', 'pile', 'hoard', 'chest', 'bottle')
    if kind == 'oath':
        pose = oath(light)
    elif kind == 'vault':
        root, lid, hold = chest(None, books=(1, 3, 0)[int(variant or 0)], light=light)
        pose = unlock(root, lid, hold, None, variant == '2')
    elif kind in ('chest', 'bottle', 'empty'):
        level, kinds = None if kind == 'empty' else int(variant or 0), ('heal', 'mana') if mode == 'icon' else ()
        if kind == 'bottle':     # 변형 = (금화 단계 + 몇 번째 병) × 3 + 종류. PickupArt.BottleCell 과 같은 차례
            row, which = divmod(int(variant or 0), len(KINDS))
            level = min(row, len(FILL) - 1)
            kinds = [None] * (row - level) + [KINDS[which]]
        root, lid, hold = chest(level, kinds)
        pose = unlock(root, lid, hold, level, kind == 'empty')
        if kind == 'empty':
            still, pose = pose, lambda f: still(CELLS['chest'][2] - 1)
    elif gold:
        pose = spill(kind, int(variant or 0))
    else:
        pose = tumble(*(potion(kind) if kind in ('heal', 'mana', 'rejuv') else elixir() if kind == 'elixir' else tome()), kind)
    size, origin, frames = CELLS[kind]
    os.makedirs(work, exist_ok=True)
    name = f'{kind}{variant or 0}'
    if mode == 'icon' and kind == 'oath':
        studio((32, 32), (16, 16), 3.65, samples)
        camera = bpy.context.scene.camera
        camera.rotation_euler.x = math.radians(29)
        camera.location = camera.rotation_euler.to_matrix() @ Vector((0, 0, 60))
        shots = [(frames - 1, 'icon')]
    elif mode == 'icon':       # 허리띠 칸 그림: 28px 칸에 꽉 차게
        pose(frames - 1)
        tall = {'heal': 2.42, 'mana': 2.80, 'rejuv': 2.70, 'elixir': 3.95}.get(kind, 2.6)
        scale = {'tome': 5.3, 'few': 7.6, 'chest': 2.95}.get(kind) or 25 / (tall * math.cos(math.radians(30)) + .9)
        studio((28, 28), {'tome': (14, 16.5), 'few': (14, 15), 'chest': (14, 20)}.get(kind) or (14, 26 - .45 * scale), scale, max(samples, 256), kind in ('few', 'chest'))
        shots = [(frames - 1, 'icon')]
    else:
        studio(size, origin, PX, samples, gold, light)
        if kind == 'bottle' and not light:   # 상자와 금화는 병을 가리기만 한다
            for o in bpy.context.scene.objects:
                if o.type == 'MESH' and not o.get('bottle'):
                    o.is_holdout = True
        shots = [(f, f"{'g' if light else ''}{f:03d}") for f in (range(frames) if mode == 'all' else sorted(int(x) % frames for x in mode.split(',')))]
    seen = 0
    for f, tag in shots:
        for g in range(seen, f + 1):   # 약액의 출렁임은 앞 프레임을 이어받으므로 건너뛰지 않는다
            pose(g)
        seen = f + 1
        bpy.context.scene.render.filepath = os.path.join(work, f'{name}-{tag}.png')
        bpy.ops.render.render(write_still=True)


main()
