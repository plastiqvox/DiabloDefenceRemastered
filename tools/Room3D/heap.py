"""눈을 뜨는 빈터 뒤에 산처럼 쌓인 관들(docs/story.md 2.0).

blender -b --factory-startup --python-exit-code 1 -P tools/Room3D/heap.py [-- <미리 보기 폴더>]

관과 뚜껑을 흙더미 위에 쏟아 멎은 자세를 coffin_heap.json 에 적는다. forest.py 는 그 자세를 읽어 build 로 짓는다.
쏟는 계산은 오래 걸리고 판마다 조금씩 다를 수 있어, 방을 구울 때마다 다시 하지 않고 정한 자세를 저장소에 둔다.
자리는 빈터 A 에서 잰 지은 좌표다(x = 화면 오른쪽, y = 화면 위쪽).
"""
import json
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import wild
from mathutils import Quaternion
from wild import Matrix, Vector, bpy, noise

FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'coffin_heap.json')
# 봉우리: 가운데, 반폭, 높이. 뒤로 갈수록 높아져 숲으로 이어지는 산등성이로 보인다
PEAKS = ((-5.7, 5.3, 3.9, 3.2, 3.3), (-9.6, 4.0, 3.0, 2.6, 2.1), (-2.2, 8.6, 3.0, 2.8, 2.3), (-7.0, 9.0, 4.8, 3.6, 4.4))
TALL, DEEP = 0.57, 0.052       # 뚜껑 덮은 관의 높이, 뚜껑의 두께


def dome(x, y):
    """관 밑에 깔린 흙더미의 높이."""
    z = 0.0
    for px, py, rx, ry, h in PEAKS:
        d = math.hypot((x - px) / rx, (y - py) / ry)
        if d < 1:
            z = max(z, h * (1 - d) ** 1.2)
    return z + (0.16 * noise.noise(Vector((x * 0.9, y * 0.9, 2.0))) * min(1, z) if z > 0 else 0)


def under(x, y, grow=1.0):
    """더미가 덮는 자리인가."""
    return any(math.hypot((x - px) / rx, (y - py) / ry) < grow for px, py, rx, ry, _ in PEAKS)


def earth(origin, level, step=0.25, bury=0.0):
    """흙더미 메시. 가장자리는 땅 밑으로 내려 이음매를 감춘다. UV 는 숲 바닥 재질의 (흙, 젖음)이다."""
    x0, x1, y0, y1 = -14.0, 3.0, 2.0, 16.0
    nx, ny = int((x1 - x0) / step), int((y1 - y0) / step)
    v, uv, f, luv = [], [], [], []
    for j in range(ny + 1):
        for i in range(nx + 1):
            x, y = x0 + i * step, y0 + j * step
            z = dome(x, y)
            # 관 사이로 흙이 흘러내려 군데군데 반쯤 묻힌다
            z += max(0.0, 0.34 + 0.75 * noise.noise(Vector((x * 0.62, y * 0.62, 31)))) * min(1.0, z * 1.6) * bury
            low = level(x + origin[0], y + origin[1])
            v.append((x + origin[0], y + origin[1], low + (z if z > 0.02 else -0.25)))
            uv.append((0.80 + 0.18 * noise.noise(Vector((x * 1.4, y * 1.4, 7))), 0.2))
    for j in range(ny):
        for i in range(nx):
            q = (j * (nx + 1) + i, j * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i)
            if max(dome(x0 + (k % (nx + 1)) * step, y0 + (k // (nx + 1)) * step) for k in q) > 0.02:
                f.append(q)
                luv += [uv[k] for k in q]
    return wild.mesh_obj('heap', v, f, luv)


# ── 쏟기 ─────────────────────────────────────────────────────────

def pour(count=330, lids=44, seed=9, frames=300):
    rng = random.Random(seed)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    bpy.ops.rigidbody.world_add()
    sc.rigidbody_world.substeps_per_frame = 10
    sc.rigidbody_world.solver_iterations = 16
    sc.rigidbody_world.point_cache.frame_end = frames
    sc.frame_end = frames

    def body(o, kind, shape):
        bpy.context.view_layer.objects.active = o
        bpy.ops.rigidbody.object_add(type=kind)
        b = o.rigid_body
        b.collision_shape, b.friction, b.restitution, b.use_margin, b.collision_margin = shape, 1.0, 0.0, True, 0.012
        return b

    ground = wild.mesh_obj('ground', [(-40, -30, 0), (40, -30, 0), (40, 50, 0), (-40, 50, 0)], [(0, 1, 2, 3)])
    hill = earth((0, 0), lambda x, y: 0.0)
    for o in (ground, hill):
        if o.name not in sc.collection.objects:
            sc.collection.objects.link(o)
        body(o, 'PASSIVE', 'MESH')
    full = [tuple(p) for p in wild.coffin_outline(0.02)]
    cover = [tuple(p) for p in wild.coffin_outline(0.035)]
    items = []
    weight = [rx * ry * (h + 0.6) for _, _, rx, ry, h in PEAKS]
    for k in range(count + lids):
        px, py, rx, ry, _ = rng.choices(PEAKS, weight)[0]
        a, d = rng.uniform(0, math.tau), 1.02 * math.sqrt(rng.random())
        x, y = px + math.cos(a) * d * rx, py + math.sin(a) * d * ry
        kind = 'lid' if k % (1 + count // lids) == 2 and sum(i[1] == 'lid' for i in items) < lids else 'open' if rng.random() < 0.24 else 'box'
        tall = {'lid': DEEP, 'open': 0.52, 'box': TALL}[kind]
        o = wild.prism(cover if kind == 'lid' else full, -tall / 2, tall / 2)
        if o.name not in sc.collection.objects:
            sc.collection.objects.link(o)
        o.location = (x, y, dome(x, y) + 0.7 + 9.0 * k / (count + lids) + rng.uniform(0, 0.4))
        o.rotation_euler = (rng.gauss(0, 0.35), rng.gauss(0, 0.35), rng.uniform(0, math.tau))
        b = body(o, 'ACTIVE', 'CONVEX_HULL')
        b.mass, b.linear_damping, b.angular_damping = (8 if kind == 'lid' else 30), 0.62, 0.72
        items.append((o, kind, tall))
    for n in range(1, frames + 1):
        sc.frame_set(n)
    dg = bpy.context.evaluated_depsgraph_get()
    out = []
    for o, kind, tall in items:
        m = o.evaluated_get(dg).matrix_world.copy()
        loc, rot, _ = m.decompose()
        # 더미에서 멀리 굴러간 것과 길 쪽으로 쏟아진 것은 뺀다
        if loc.z < 0 or not under(loc.x, loc.y, 1.42) or loc.y < 1.75 + 0.75 * max(0.0, loc.x + 4.6):
            continue
        foot = m @ Vector((0, 0, -tall / 2))
        out.append({'kind': kind, 'at': [round(v, 4) for v in foot], 'turn': [round(v, 5) for v in rot]})
    with open(FILE, 'w', encoding='utf-8', newline='\n') as f:
        f.write('[\n' + ',\n'.join(json.dumps(o) for o in out) + '\n]\n')
    top = max(o['at'][2] for o in out)
    print(f'HEAP poured={len(items)} kept={len(out)} top={top:.2f}')
    return hill


def load():
    with open(FILE, encoding='utf-8') as f:
        return json.load(f)


def poses(origin):
    """[(종류, 놓을 행렬, 관 밑바닥 가운데)]."""
    shift = Matrix.Translation((origin[0], origin[1], 0))
    out = []
    for i in load():
        m = shift @ Matrix.LocRotScale(Vector(i['at']), Quaternion(i['turn']), None)
        out.append((i['kind'], m, m.translation.copy()))
    return out


def clear_ground(scene, origin, laid):
    """더미가 덮는 자리에 이미 심고 놓은 것을 걷어 낸다. 숲의 나머지 배치는 건드리지 않는다."""
    low = [p for _, _, p in laid if p.z < 0.9]
    bpy.context.view_layer.update()

    def gone(x, y):
        return under(x - origin[0], y - origin[1], 1.04) or any(math.hypot(x - p.x, y - p.y) < 0.95 for p in low)

    count = 0
    for part, obs in scene.parts.items():
        keep = []
        for o in obs:
            at = o.matrix_world.translation
            box = [o.matrix_world @ Vector(c) for c in o.bound_box]
            wide = max(max(c[k] for c in box) - min(c[k] for c in box) for k in (0, 1))
            if at.length < 1e-6:
                # 자리째 지은 메시(이끼 방석 등). 숲 전체를 덮는 한 장짜리는 둔다
                at = sum(box, Vector()) / 8
                if wide > 7:
                    keep.append(o)
                    continue
            if gone(at.x, at.y):
                count += 1
            else:
                keep.append(o)
        scene.parts[part] = keep
    scene.walk[:] = [w for w in scene.walk if not gone(w[0], w[1])]
    print(f'HEAP cleared={count}')


def band(y, half, z0, z1):
    """관을 두른 쇠띠 한 조각."""
    return wild.prism([(-half, y - 0.028), (half, y - 0.028), (half, y + 0.028), (-half, y + 0.028)], z0, z1, 'band')


def litter(scene, top, spot, rng, greens, leaves, moss, size=1.0):
    """top(BVHTree) 위에 낙엽을 떨구고 이끼를 붙인다. spot() 이 자리를 고른다. → (낙엽 수, 이끼 수)"""
    v, f, uv = [], [], []
    n = 0
    for _ in range(leaves * 6):
        x, y = spot()
        p, up, *_ = top.ray_cast(Vector((x, y, 20)), Vector((0, 0, -1)))
        if p is None or up.z < 0.72 or n >= leaves or noise.noise(Vector((x * 0.9, y * 0.9, 4))) < rng.uniform(-0.5, 0.35):
            continue
        size, turn = rng.uniform(0.045, 0.092), rng.uniform(0, math.tau)
        side = up.cross(Vector((math.cos(turn), math.sin(turn), 0))).normalized()
        along, curl, us, vs, o = side.cross(up), rng.uniform(0.15, 0.55), rng.random(), rng.random(), len(v)
        for lx, ly, lift in ((0, -1, 0), (0.60, -0.05, 1), (0, 1.1, 0.2), (-0.60, -0.05, 1)):
            v.append(p + side * (lx * size) + along * (ly * size) + up * (0.008 + lift * curl * size))
        for t in ((0, 1, 2), (0, 2, 3)):
            f.append(tuple(o + k for k in t))
            uv += [(us + 0.012 * (k % 2), vs + 0.012 * (k // 2)) for k in t]
        n += 1
    scene.add('wild_leaf', wild.mesh_obj('leaves', v, f, uv, smooth=False))

    # 이끼: 위를 보는 널 위에 얇게 붙고, 널 끝에서는 끊긴다
    v, f, uv = [], [], []
    pads = 0
    for _ in range(moss * 30):
        x, y = spot()
        p, up, *_ = top.ray_cast(Vector((x, y, 20)), Vector((0, 0, -1)))
        if p is None or up.z < 0.62 or pads >= moss or noise.noise(Vector((x * 0.5, y * 0.5, 9))) < -0.05:
            continue
        r, key = rng.uniform(0.16, 0.46) * size, rng.uniform(0, 90)
        cu, cv = rng.choice(greens)
        side = up.orthogonal().normalized()
        along, o, ring = up.cross(side), len(v), 14
        rows = [[p + up * 0.026]]
        for q in (0.5, 0.82, 1.0):
            row = []
            for i in range(ring):
                a = math.tau * i / ring
                d = r * q * (1 + 0.75 * noise.noise(Vector((math.cos(a) * 1.7 + key, math.sin(a) * 1.7, 0))) + (0.35 * noise.noise(Vector((a * 2.9, key, 5))) if q == 1 else 0))
                at = p + side * (math.cos(a) * d) + along * (math.sin(a) * d)
                hit = top.ray_cast(at + up * 0.12, -up, 0.24)
                row.append((hit[0] if hit[0] is not None else at - up * 0.05) + up * {0.5: 0.022, 0.82: 0.014, 1.0: -0.004}[q])
            rows.append(row)
        v += rows[0] + rows[1] + rows[2] + rows[3]
        faces = [(0, 1 + i, 1 + (i + 1) % ring) for i in range(ring)]
        for j in (0, 1):
            faces += [(1 + j * ring + i, 1 + (j + 1) * ring + i, 1 + (j + 1) * ring + (i + 1) % ring, 1 + j * ring + (i + 1) % ring) for i in range(ring)]
        for face in faces:
            f.append(tuple(o + k for k in face))
            uv += [(cu + (v[o + k] - p).dot(side) * 0.13, cv + (v[o + k] - p).dot(along) * 0.13) for k in face]
        pads += 1
    scene.add('wild_face1', wild.mesh_obj('moss', v, f, uv))
    return n, pads


def build(scene, origin, level, greens, sticks, brambles, ferns):
    """더미를 짓는다. 재질과 풀·가지는 forest.py 의 것을 쓰고, 위에는 낙엽과 이끼가 내려앉는다."""
    from mathutils.bvhtree import BVHTree
    rng = random.Random(29)
    laid = poses(origin)
    clear_ground(scene, origin, laid)
    scene.add('wild_ground', earth(origin, level, bury=1.0))
    boxes = [wild.coffin_box(random.Random(700 + k), rotten=0.12 if k < 3 else 0.45, plain=True) for k in range(7)]
    lids = [wild.coffin_lid(random.Random(720 + k), scratched=False, plain=True, rotten=0.0 if k < 2 else 0.4) for k in range(6)]
    for o in [q for b in boxes + lids for q in b if q is not None]:
        bpy.context.scene.collection.objects.unlink(o)
    # 몸통의 쇠띠는 널보다 조금 넓은 납작한 고리, 뚜껑의 쇠띠는 위에 얹힌 판이다
    hoops = [[], []]
    for y, half in ((-0.62, 0.281), (0.52, 0.366)):
        for s in (-1, 1):
            hoops[0].append(wild.move(band(y, 0.010, 0.0, 0.525), (s * half, 0, 0)))
        hoops[1].append(band(y, half + 0.035, 0.048, 0.060))
    hoops = [wild.join(h) for h in hoops]
    for o in hoops:
        bpy.context.scene.collection.objects.unlink(o)
    solid_v, solid_f = [], []

    def put(part, o, m):
        new = bpy.data.objects.new(o.name, o.data)
        bpy.context.scene.collection.objects.link(new)
        new.matrix_world = m
        scene.add(part, new)
        n = len(solid_v)
        solid_v.extend(m @ v.co for v in o.data.vertices)
        solid_f.extend(tuple(n + k for k in p.vertices) for p in o.data.polygons)

    for kind, m, at in laid:
        # 모두 오래 삭은 관이다. 새로 짠 나무는 불빛을 받으면 갓 만든 것처럼 보인다
        wood = rng.choices(('wild_wood', 'wild_oldwood'), (0.30, 0.70))[0]
        if kind == 'lid':
            put(wood, rng.choice(lids)[0], m)
        else:
            box = rng.choice(boxes if kind == 'open' else boxes[:3])
            put(wood, box[0], m)
            iron = rng.random() < 0.6
            if iron:
                put('wild_iron', hoops[0], m)
            if kind == 'open':
                put('wild_cloth', box[2], m)
            else:
                slip = rng.random() < 0.3
                cover = m @ Matrix.Translation((rng.uniform(-0.10, 0.10) if slip else 0, rng.uniform(-0.16, 0.16) if slip else 0, 0.528)) @ Matrix.Rotation(rng.uniform(-0.16, 0.16) if slip else rng.uniform(-0.02, 0.02), 4, 'Z')
                put(wood, rng.choice(lids)[0], cover)
                if iron:
                    put('wild_iron', hoops[1], cover)
        if at.z < 1.0 and kind != 'lid':
            for t in (-0.62, 0.0, 0.62):
                p = m @ Vector((0, t, 0.26))
                scene.block(p.x, p.y, 0.36)
    for px, py, rx, ry, _ in PEAKS:
        for k in range(7):
            a = math.tau * k / 7
            scene.block(origin[0] + px + math.cos(a) * rx * 0.55, origin[1] + py + math.sin(a) * ry * 0.55, min(rx, ry) * 0.42, shots=True)
        scene.block(origin[0] + px, origin[1] + py, min(rx, ry) * 0.6, shots=True)

    # 더미에 뿌리내린 마른 나무. 관을 헤치고 올라온 지 오래다
    for k, (x, y, h, r, lean) in enumerate(((-8.3, 7.4, 4.6, 0.20, (0.35, 0.1)), (-3.5, 7.9, 4.0, 0.17, (-0.30, 0.0)), (-11.0, 5.6, 3.6, 0.16, (-0.25, 0.1)), (-0.9, 9.9, 3.8, 0.16, (0.30, 0.1)), (-5.6, 10.6, 4.4, 0.18, (0.15, 0.1)))):
        trunk, bough = wild.tree(910 + k, h, r, lean, 'oak', 7, 0.9, near=True)
        z = level(x + origin[0], y + origin[1]) + dome(x, y) + 0.10
        for part, o in (('wild_trunk', trunk), ('wild_bough', bough)):
            scene.add(part, wild.move(o, (x + origin[0], y + origin[1], z)))

    top = BVHTree.FromPolygons(solid_v, solid_f)
    lap = BVHTree.FromPolygons([v.co for v in scene.parts['wild_ground'][-1].data.vertices], [tuple(p.vertices) for p in scene.parts['wild_ground'][-1].data.polygons])

    def drop(x, y):
        hit = top.ray_cast(Vector((x, y, 20)), Vector((0, 0, -1)))
        return (hit[0], hit[1]) if hit[0] is not None else (None, None)

    def spot():
        px, py, rx, ry, _ = rng.choice(PEAKS)
        a, d = rng.uniform(0, math.tau), 1.1 * math.sqrt(rng.random())
        return origin[0] + px + math.cos(a) * d * rx, origin[1] + py + math.sin(a) * d * ry

    # 관 사이의 흙에는 가시덤불과 고사리가 돋고, 부러진 가지가 걸려 있다
    grown = 0
    for _ in range(2500):
        x, y = spot()
        soil = lap.ray_cast(Vector((x, y, 20)), Vector((0, 0, -1)))[0]
        p, _ = drop(x, y)
        if soil is None or grown >= 90:
            continue
        spin = (rng.uniform(-0.15, 0.15), rng.uniform(-0.15, 0.15), rng.uniform(0, math.tau))
        if p is None or p.z < soil.z:
            if grown % 3 == 0:
                scene.add('wild_bough', wild.instance(rng.choice(brambles), soil, spin, rng.uniform(0.55, 1.0)))
            else:
                scene.add('wild_fern', wild.instance(rng.choice(ferns), soil, spin, rng.uniform(0.65, 1.1)))
            grown += 1
        elif rng.random() < 0.10:
            scene.add('wild_stick', wild.instance(rng.choice(sticks), p + Vector((0, 0, 0.02)), (rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), rng.uniform(0, math.tau)), rng.uniform(0.7, 1.4)))

    n, pads = litter(scene, top, spot, rng, greens, 1500, 190)
    print(f'HEAP coffins={len(laid)} leaves={n} moss={pads}')


def preview(folder, hill):
    """게임 카메라와 같은 각도의 회색 그림. 가운데가 눈을 뜬 자리다."""
    for o in list(bpy.context.scene.collection.objects):
        if o is not hill:
            bpy.context.scene.collection.objects.unlink(o)
    rng = random.Random(3)
    full, cover = [tuple(p) for p in wild.coffin_outline(0.0)], [tuple(p) for p in wild.coffin_outline(0.035)]
    for i in load():
        tall = {'lid': DEEP, 'open': 0.52, 'box': TALL}[i['kind']]
        o = wild.prism(cover if i['kind'] == 'lid' else full, 0, tall)
        if o.name not in bpy.context.scene.collection.objects:
            bpy.context.scene.collection.objects.link(o)
        o.matrix_world = Matrix.LocRotScale(Vector(i['at']), Quaternion(i['turn']), None)
        g = rng.uniform(0.35, 0.6)
        o.color = (g, g * 0.8, g * 0.6, 1) if i['kind'] != 'open' else (0.25, 0.3, 0.5, 1)
    sc = bpy.context.scene
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.color_type = 'OBJECT'
    sc.display.shading.show_shadows = sc.display.shading.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y = 1280, 720
    cam.data.type, cam.data.ortho_scale, cam.rotation_euler = 'ORTHO', 960 / 45.2548, (math.radians(60), 0, 0)
    for name, at in (('start', (-0.45, -2.65, 0)), ('near', (-2.0, 2.2, 0))):
        cam.location = Vector(at) + Vector((0, -0.8660, 0.5)) * 40
        sc.render.filepath = os.path.join(folder, f'heap_{name}.png')
        bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    hill_ = pour()
    if '--' in sys.argv:
        preview(sys.argv[sys.argv.index('--') + 1], hill_)
