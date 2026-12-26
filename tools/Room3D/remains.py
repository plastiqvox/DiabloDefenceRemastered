"""숲길에 남은 썩은 시체들. 가는 길에는 한둘, 성문 앞에는 여럿이다(docs/story.md 2.0).

blender -b --factory-startup --python-exit-code 1 -P tools/Room3D/remains.py [-- <미리 보기 폴더>]

말라붙은 몸을 다섯 자세로 짓고, 그 위에 수의를 떨어뜨려 멎은 모양을 remains.npz 에 적는다. forest.py 는 scatter 로 놓기만 한다.
이들은 앞서 관에서 나왔던 주인공들이다. 엔딩의 반전이 미리 드러나지 않도록 주인공의 망토나 가면은 쓰지 않는다. 누구인지 모를 만큼 삭은 수의만 입힌다.
몸 좌표: 머리가 +y, 위가 z. 단위는 칸이다.
"""
import math
import os
import random
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import wild
from wild import Matrix, Vector, bpy, noise

FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'remains.npz')
SKULL = os.path.join(wild.OWN, 'effects', 'burning_dead', 'bones.r3d')

# 머리, 목, 가슴, 골반, 그리고 오른쪽과 왼쪽의 (어깨, 팔꿈치, 손목, 엉덩이, 무릎, 발목). face = 얼굴이 보는 쪽
POSES = {
    # 엎드린 채 한 손을 앞으로 뻗었다
    'reach': dict(head=(0.05, 0.62, 0.10), neck=(0.02, 0.48, 0.12), chest=(0, 0.32, 0.13), hip=(0, -0.10, 0.11), face=(0.75, 0.35, -0.25),
                  R=((0.17, 0.42, 0.12), (0.27, 0.68, 0.05), (0.19, 0.92, 0.04), (0.09, -0.12, 0.10), (0.14, -0.50, 0.06), (0.12, -0.88, 0.05)),
                  L=((-0.17, 0.40, 0.12), (-0.34, 0.20, 0.06), (-0.30, -0.05, 0.04), (-0.09, -0.12, 0.10), (-0.29, -0.40, 0.07), (-0.16, -0.76, 0.05))),
    # 모로 웅크렸다
    'curl': dict(head=(0.20, 0.45, 0.11), neck=(0.12, 0.36, 0.14), chest=(0.04, 0.22, 0.16), hip=(-0.04, -0.18, 0.14), face=(0.85, -0.45, 0.05),
                 R=((0.08, 0.30, 0.06), (0.30, 0.16, 0.05), (0.38, 0.38, 0.04), (0.00, -0.20, 0.07), (0.38, -0.08, 0.06), (0.20, -0.44, 0.04)),
                 L=((0.08, 0.28, 0.25), (0.32, 0.10, 0.17), (0.44, 0.30, 0.06), (0.00, -0.22, 0.22), (0.40, -0.18, 0.17), (0.28, -0.54, 0.07))),
    # 반듯이 누워 고개가 돌아갔다
    'supine': dict(head=(-0.05, 0.63, 0.10), neck=(-0.01, 0.48, 0.10), chest=(0, 0.32, 0.12), hip=(0, -0.10, 0.10), face=(-0.55, 0.05, 0.85),
                   R=((0.18, 0.40, 0.10), (0.42, 0.28, 0.05), (0.52, 0.50, 0.04), (0.09, -0.12, 0.10), (0.17, -0.50, 0.12), (0.10, -0.88, 0.05)),
                   L=((-0.18, 0.40, 0.10), (-0.26, 0.14, 0.05), (-0.06, 0.04, 0.17), (-0.09, -0.12, 0.10), (-0.22, -0.46, 0.22), (-0.24, -0.70, 0.05))),
    # 두 팔로 기다 멎었다
    'crawl': dict(head=(-0.02, 0.60, 0.13), neck=(0, 0.47, 0.15), chest=(0, 0.31, 0.15), hip=(0.03, -0.10, 0.12), face=(-0.2, 0.9, -0.15),
                  R=((0.17, 0.42, 0.13), (0.32, 0.60, 0.05), (0.24, 0.84, 0.04), (0.12, -0.12, 0.11), (0.40, -0.18, 0.07), (0.34, -0.56, 0.05)),
                  L=((-0.17, 0.42, 0.13), (-0.28, 0.66, 0.05), (-0.18, 0.92, 0.04), (-0.07, -0.13, 0.10), (-0.12, -0.52, 0.06), (-0.16, -0.90, 0.05))),
    # 등을 기대고 앉아 고개를 떨구었다. 등은 +y 쪽 벽에 닿는다
    'sit': dict(head=(0.03, -0.16, 0.62), neck=(0.01, -0.06, 0.58), chest=(0, 0.02, 0.44), hip=(0, 0.04, 0.10), face=(0.1, -0.75, -0.65),
                R=((0.17, 0.00, 0.50), (0.27, -0.02, 0.24), (0.24, -0.24, 0.06), (0.09, 0.00, 0.10), (0.15, -0.36, 0.20), (0.13, -0.72, 0.05)),
                L=((-0.17, 0.00, 0.50), (-0.28, 0.02, 0.25), (-0.34, -0.20, 0.05), (-0.09, 0.00, 0.10), (-0.22, -0.38, 0.06), (-0.30, -0.74, 0.05))),
}


def skull():
    """납골당 두개골(가운데가 원점, 앞이 -y)."""
    raw = open(SKULL, 'rb').read()
    n = struct.unpack_from('<i', raw, 8)[0]
    at = 12 + n + 28
    nv, ni = struct.unpack_from('<ii', raw, at)
    v = np.frombuffer(raw, '<f4', nv * 12, at + 8).reshape(-1, 12)
    i = np.frombuffer(raw, '<i4', ni, at + 8 + nv * 48).reshape(-1, 3)
    return v[:, :3], v[:, 10:12], i


def husk(p, rng):
    """말라붙은 살이 뼈에 붙은 몸. 갈비와 등뼈는 수의가 찢긴 데로 비친다."""
    t = wild.Tubes()

    def bone(a, b, r0, r1, mid=0.72):
        a, b = Vector(a), Vector(b)
        c = [a.lerp(b, u) for u in (0, 0.12, 0.5, 0.88, 1)]
        t.tube([tuple(q) for q in c], [r0 * 0.8, r0, (r0 + r1) / 2 * mid, r1, r1 * 0.8], 7, vscale=0.6)

    neck, chest, hip = (Vector(p[k]) for k in ('neck', 'chest', 'hip'))
    spine = [neck, chest.lerp(neck, 0.4), chest, chest.lerp(hip, 0.5), hip]
    t.tube([tuple(q) for q in spine], [0.034, 0.040, 0.046, 0.044, 0.060], 7, vscale=0.6)
    along = (neck - hip).normalized()
    for side in ('R', 'L'):
        s, e, w, h, k, a = (Vector(q) for q in p[side])
        bone(neck.lerp(s, 0.2), s, 0.026, 0.036)
        bone(s, e, 0.036, 0.030)
        bone(e, w, 0.029, 0.021)
        bone(hip, h, 0.052, 0.054)
        bone(h, k, 0.052, 0.042)
        bone(k, a, 0.040, 0.026)
        # 손: 손등과 구부러진 손가락 넷, 엄지
        way = (w - e).normalized()
        over = way.cross(Vector((0, 0, 1))).normalized()
        palm = w + way * 0.055
        bone(w, palm, 0.022, 0.026, 1.0)
        for f in range(5):
            u = (f - 1.6) * 0.017
            out = (way + over * (u * 9 if f < 4 else 0.9)).normalized()
            q0 = palm + over * u
            q1 = q0 + out * rng.uniform(0.036, 0.050) + Vector((0, 0, 0.012))
            q2 = q1 + out * rng.uniform(0.026, 0.040) - Vector((0, 0, min(q1.z - 0.004, 0.034)))
            t.tube([tuple(q0), tuple(q1), tuple(q2)], [0.0085, 0.0080, 0.0045], 5, vscale=0.6)
        # 발: 앉거나 누우면 위로, 엎드리면 뒤로 눕는다
        shin = (a - k).normalized()
        toe = (shin * 0.4 + Vector((0.35 if side == 'R' else -0.35, 0, 0.9 if p['face'][2] > 0 or p['head'][2] > 0.4 else -0.05))).normalized() * 0.15
        t.tube([tuple(a - shin * 0.01), tuple(a + toe * 0.55), tuple(a + toe)], [0.030, 0.030, 0.014], 7, vscale=0.6)
    # 갈비: 등뼈에서 양옆으로 휘어 내려온다
    flat = Vector(p['R'][0]) - Vector(p['L'][0])
    wide = (flat - along * flat.dot(along)).normalized()
    back = along.cross(wide).normalized()
    if back.z < 0 and p['head'][2] < 0.4:
        back = -back
    for k in range(6):
        c = neck.lerp(hip, 0.16 + 0.085 * k)
        r = 0.135 * math.sin(math.pi * (0.32 + 0.09 * k))
        for s in (-1, 1):
            arc = [c + wide * (s * r * 1.15 * math.sin(q)) + back * (r * 0.62 * math.cos(q)) - along * (0.05 * q / 2) for q in (0.15, 0.7, 1.3, 1.9, 2.4)]
            t.tube([(q.x, q.y, max(0.012, q.z)) for q in arc], [0.012, 0.012, 0.011, 0.010, 0.007], 5, vscale=0.6)
    body = t.obj('husk')
    v, uv, tri = skull()
    face = Vector(p['face']).normalized()
    up = (Vector(p['head']) - neck).normalized()
    up = (up - face * up.dot(face)).normalized()
    m = Matrix.Translation(p['head']) @ Matrix((-up.cross(-face).normalized(), -face, up)).transposed().to_4x4() @ Matrix.Scale(0.088, 4)
    if m.to_3x3().determinant() < 0:
        m = m @ Matrix.Scale(-1, 4, (1, 0, 0))
    o = wild.mesh_obj('skull', [m @ Vector(q) for q in v.tolist()], tri.tolist(), [tuple(q) for q in uv[tri.ravel()]])
    return body, o


def shroud(p, key, body, head):
    """떨어뜨려 덮은 수의. 가장자리는 해지고 군데군데 구멍이 났다."""
    sit = p['head'][2] > 0.4
    nx, ny = 34, 54
    x0, x1, y0, y1 = (-0.44, 0.44, -0.66, 0.16) if sit else (-0.42, 0.42, -0.80, 0.58)
    if key == 'curl':
        x0, x1, y0, y1 = -0.30, 0.52, -0.52, 0.42
    c, h = Vector(p['chest']), Vector(p['hip'])
    v, uv = [], []
    for j in range(ny + 1):
        for i in range(nx + 1):
            x, y = x0 + (x1 - x0) * i / nx, y0 + (y1 - y0) * j / ny
            z = 0.36
            if sit:
                # 어깨에서 무릎으로 흘러내리는 비탈에서 떨어뜨린다
                z = 0.36 + 0.42 * wild.smooth(-0.42, 0.02, y)
            v.append((x, y, z + 0.015 * noise.noise(Vector((x * 6, y * 6, 3)))))
            uv.append((x * 0.8, y * 0.8))
    f = []
    seed = sum(map(ord, key))
    for j in range(ny):
        for i in range(nx):
            u, w = (i + 0.5) / nx, (j + 0.5) / ny
            rim = min(u, 1 - u, w, 1 - w)
            x, y = x0 + (x1 - x0) * u, y0 + (y1 - y0) * w
            torn = noise.noise(Vector((x * 5.5, y * 5.5, seed))) + 0.5 * noise.noise(Vector((x * 13, y * 13, seed)))
            if rim < 0.10 * (0.5 + 0.9 * (torn + 0.5)) or torn > 0.62:
                continue
            a = j * (nx + 1) + i
            f.append((a, a + 1, a + nx + 2, a + nx + 1))
    o = wild.mesh_obj('shroud', v, f, [uv[k] for q in f for k in q])
    ground = wild.mesh_obj('floor', [(-3, -3, 0), (3, -3, 0), (3, 3, 0), (-3, 3, 0)], [(0, 1, 2, 3)])
    fat = []
    # 천이 뼈 사이로 새지 않게 몸통에는 살을 붙여 받친다
    for a, b, r in ((p['neck'], p['chest'], 0.095), (p['chest'], p['hip'], 0.105)):
        t = wild.Tubes()
        t.tube([a, tuple(Vector(a).lerp(Vector(b), 0.5)), b], [r * 0.8, r, r * 0.95], 12)
        fat.append(t.obj('fat'))
    for q in (ground, body, head, *fat):
        bpy.context.view_layer.objects.active = q
        q.modifiers.new('hit', 'COLLISION')
        q.collision.thickness_outer, q.collision.cloth_friction = 0.012, 30
    m = o.modifiers.new('cloth', 'CLOTH')
    s = m.settings
    s.quality, s.mass, s.air_damping = 8, 0.25, 2.0
    s.tension_stiffness = s.compression_stiffness = 18
    s.shear_stiffness, s.bending_stiffness = 6, 0.12
    m.collision_settings.distance_min, m.collision_settings.collision_quality = 0.010, 4
    m.collision_settings.use_self_collision = True
    m.collision_settings.self_distance_min = 0.008
    m.point_cache.frame_end = 60
    sc = bpy.context.scene
    sc.frame_end = 60
    for n in range(1, 61):
        sc.frame_set(n)
    at = [tuple(q.co) for q in o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data.vertices]
    for q in (ground, *fat):
        bpy.data.objects.remove(q)
    o.modifiers.clear()
    o.data.vertices.foreach_set('co', [k for q in at for k in q])
    o.data.update()
    return o


def rows(o):
    """물체 → (점, 면 모서리의 점 차례, uv). 네모는 셋으로 나눈다."""
    me = o.data
    me.calc_loop_triangles()
    layer = (me.uv_layers.get('uv') or me.uv_layers[0]).data
    tri = [t.vertices[:] for t in me.loop_triangles]
    uv = [tuple(layer[k].uv) for t in me.loop_triangles for k in t.loops]
    return np.array([tuple(q.co) for q in me.vertices], np.float32), np.array(tri, np.int32), np.array(uv, np.float32)


def make():
    out = {}
    for n, (key, p) in enumerate(POSES.items()):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        body, head = husk(p, random.Random(60 + n))
        cloth = shroud(p, key, body, head)
        for part, o in (('body', body), ('skull', head), ('cloth', cloth)):
            for name, a in zip(('v', 'f', 'uv'), rows(o)):
                out[f'{key}_{part}_{name}'] = a
        print(f'REMAINS {key} tris={sum(len(out[f"{key}_{k}_f"]) for k in ("body", "skull", "cloth"))} cloth_z={out[f"{key}_cloth_v"][:, 2].max():.2f}')
    np.savez_compressed(FILE, **out)


def protos():
    """자세마다 [(재질, 물체)]."""
    d = np.load(FILE)
    out = []
    for key in POSES:
        items = []
        for part, mat in (('body', 'wild_husk'), ('skull', 'wild_skull'), ('cloth', 'wild_shroud')):
            v, f, uv = (d[f'{key}_{part}_{k}'] for k in ('v', 'f', 'uv'))
            items.append((mat, wild.mesh_obj(f'{key}_{part}', v.tolist(), f.tolist(), uv.tolist())))
        out.append((key, items))
    return dict(out)


def scatter(scene, places, level, grass, seed=83):
    """places = [(x, y, 머리 쪽 각도, 자세, 묻힌 깊이)]. 시체마다 낙엽이 덮이고 둘레에 짧은 풀이 돋는다."""
    from mathutils.bvhtree import BVHTree
    import heap
    rng = random.Random(seed)
    kinds = protos()
    for items in kinds.values():
        for _, o in items:
            bpy.context.scene.collection.objects.unlink(o)
    solid_v, solid_f = [], []
    for x, y, turn, key, sink in places:
        size = rng.uniform(0.97, 1.05)
        m = Matrix.Translation((x, y, level(x, y) - sink)) @ Matrix.Rotation(turn, 4, 'Z') @ Matrix.Diagonal((rng.choice((-1, 1)) * size, size, size, 1))
        stained = rng.random() < 0.45
        for mat, o in kinds[key]:
            if mat == 'wild_shroud' and stained:
                mat = 'wild_rag'
            new = bpy.data.objects.new(o.name, o.data)
            bpy.context.scene.collection.objects.link(new)
            new.matrix_world = m
            scene.add(mat, new)
            n = len(solid_v)
            solid_v.extend(m @ v.co for v in o.data.vertices)
            solid_f.extend(tuple(n + k for k in p.vertices) for p in o.data.polygons)
        if key == 'sit':      # 누운 이는 넘어 다닌다. 막으면 문 앞의 싸울 자리가 잘게 끊긴다
            scene.block(x, y, 0.30)
        for _ in range(rng.randint(1, 3)):
            a, d = rng.uniform(0, math.tau), rng.uniform(0.35, 0.65)
            gx, gy = x + math.cos(a) * d, y + math.sin(a) * d
            scene.add('wild_fern', wild.instance(rng.choice(grass), (gx, gy, level(gx, gy) - 0.02), (rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), rng.uniform(0, math.tau)), rng.uniform(0.5, 0.8)))
        # 까만 깃털 두엇. 까마귀 것으로 보이지만 주인공의 망토와 같은 깃이다
        for _ in range(rng.choice((0, 0, 1, 2, 3))):
            a, d = rng.uniform(0, math.tau), rng.uniform(0.25, 0.75)
            fx, fy, r = x + math.cos(a) * d, y + math.sin(a) * d, rng.uniform(0, math.tau)
            z, c, s, long = min(level(fx, fy), 0.02) + 0.008, math.cos(r), math.sin(r), rng.uniform(0.10, 0.15)
            pts = [(0, -1.0), (0.11, -0.55), (0.15, 0.2), (0.05, 0.9), (0, 1.0), (-0.09, 0.8), (-0.13, 0.1), (-0.08, -0.6)]
            scene.add('wild_feather', wild.mesh_obj('feather', [(fx + (u * c - v * s) * long, fy + (u * s + v * c) * long, z + 0.010 * abs(u) / 0.15) for u, v in pts], [tuple(range(8))], [(0.5, 0.5)] * 8))
    top = BVHTree.FromPolygons(solid_v, solid_f)

    def spot():
        x, y, turn, _, _ = rng.choice(places)
        u, v = rng.uniform(-0.35, 0.35), rng.uniform(-0.8, 0.6)
        return x + u * math.cos(turn) - v * math.sin(turn), y + u * math.sin(turn) + v * math.cos(turn)

    n, _ = heap.litter(scene, top, spot, rng, ((0.5, 0.5),), 22 * len(places), 0)
    print(f'REMAINS placed={len(places)} leaves={n}')


def preview(folder):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    for n, (key, items) in enumerate(protos().items()):
        for k in (0, 1):
            for mat, o in items:
                q = wild.instance(o, ((n - 2) * 1.55, 0.9 - 2.0 * k, 0), (0, 0, 0.3 + k * 2.4))
                q.color = (0.42, 0.33, 0.25, 1) if mat != 'wild_shroud' else (0.50, 0.46, 0.40, 1)
        for _, o in items:
            sc.collection.objects.unlink(o)
    floor = wild.mesh_obj('floor', [(-9, -9, 0), (9, -9, 0), (9, 9, 0), (-9, 9, 0)], [(0, 1, 2, 3)])
    floor.color = (0.16, 0.14, 0.12, 1)
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.type, cam.data.ortho_scale, cam.rotation_euler = 'ORTHO', 8.4, (math.radians(60), 0, 0)
    cam.location = Vector((0, -0.8660, 0.5)) * 20
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.color_type = 'OBJECT'
    sc.display.shading.show_shadows = sc.display.shading.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y = 1600, 640
    sc.render.filepath = os.path.join(folder, 'remains.png')
    bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    make()
    if '--' in sys.argv:
        preview(sys.argv[sys.argv.index('--') + 1])
