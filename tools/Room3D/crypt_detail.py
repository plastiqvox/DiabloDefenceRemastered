"""납골당 조각 원형. Blender -b -P crypt_detail.py -- <출력 폴더> [원형 이름 …]"""
import math
import struct
import sys
from math import cos, sin, pi, tau
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector

Z = Vector((0, 0, 1))
X = Vector((1, 0, 0))
Y = Vector((0, 1, 0))
STONE, BRONZE, IRON = range(3)


def radial(a):
    return Vector((cos(a), sin(a), 0))


class Carving:
    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.verify()
        self.crease = self.bm.edges.layers.float.new('crease_edge')

    def loft(self, rows, material, sharp=(), closed=False):
        """단면을 잇는다. 돌림띠와 돌턱은 세분화 후에도 깎을 모서리를 남긴다."""
        rings = [[self.bm.verts.new(p) for p in row] for row in rows]
        n = len(rings[0])
        length = 0
        for j in range(len(rings) if closed else len(rings)-1):
            a, b = rings[j], rings[(j+1) % len(rings)]
            step = sum((v.co-w.co).length for v, w in zip(a, b)) / n
            for i in range(n):
                k = (i+1) % n
                f = self.bm.faces.new((a[i], a[k], b[k], b[i]))
                f.material_index = material
                f.smooth = True
                for lp, u, v in zip(f.loops, (i,i+1,i+1,i), (0,0,1,1)):
                    lp[self.uv].uv = (u/n, (length+v*step)/1.25)
                if j in sharp:
                    f.loops[0].edge[self.crease] = 1.0
            length += step
        if not closed:
            for row in (rings[0][::-1], rings[-1]):
                face = self.bm.faces.new(row)
                face.material_index = material
                for i, lp in enumerate(face.loops):
                    a = tau*i/n
                    lp[self.uv].uv = (0.5+0.4*cos(a), 0.5+0.4*sin(a))
        return rings

    def turn(self, profile, mat=STONE, sides=12, lobes=0, cut=0, square=False, sharp=(), origin=Vector()):
        rows = []
        for z, r in profile:
            points = []
            for j in range(sides):
                a = tau*j/sides
                radius = r * (1 - cut * (0.5 + 0.5*cos(a*lobes)))
                if square:
                    radius /= max(abs(cos(a)), abs(sin(a)))
                points.append(origin + radial(a)*radius + Z*z)
            rows.append(points)
        self.loft(rows, mat, sharp)

    def rib(self, path, normal, thickness, mat, closed=False, flat=1.0):
        # 곡선의 접선과 단면 법선으로 리브를 내민다. 굽은 손잡이와 잎맥도 같은 방식이다.
        rows = []
        for j, p in enumerate(path):
            l = j-1 if closed or j else 0
            h = (j+1) % len(path) if closed else min(len(path)-1, j+1)
            across = (path[h]-path[l]).cross(normal).normalized()
            r = thickness[j] if isinstance(thickness, list) else thickness
            rows.append([p + r * (normal * (flat*cos(tau*k/6)) + across * sin(tau*k/6)) for k in range(6)])
        self.loft(rows, mat, closed=closed)

    def band(self, r, z, thickness, mat=BRONZE, flat=1.0):
        self.rib([radial(tau*j/24)*r + Z*z for j in range(24)], Z, thickness, mat, True, flat)

    @staticmethod
    def weather_column(mesh, phase):
        # 세분한 기둥에 비스듬히 갈라진 홈을 내고 받침돌의 한 귀를 떼어낸다.
        bm = bmesh.new()
        bm.from_mesh(mesh)
        for vertex in bm.verts:
            x, y, z = vertex.co
            if z < .26 and x-y > .73:
                chip = (x-y-.73) * (.26+.12*sin(37*z+phase))
                vertex.co += Vector((-chip,chip,0))
            if not .66 < z < 1.99:
                continue
            along = z - 1.34
            angle = math.atan2(y,x) + .79 + phase
            seam = angle - .79*along - .1*sin(18*z) - .04*sin(37*z)
            taper = max(0, 1-abs(along)*1.58)
            depth = max(0, 1-abs(seam)/.115) * taper
            fork = max(0, 1-abs(seam+along*1.64)/.09) * max(0, 1-abs(along-.16)*6)
            vertex.co -= Vector((x,y,0)).normalized() * (.066*depth + .032*fork)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()

    def finish(self, name, strength, budget, texture='CLOUDS', materials=('wall', 'gilt', 'iron')):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces[:])
        mesh = bpy.data.meshes.new(name)
        for material in materials:
            mesh.materials.append(bpy.data.materials.get(material) or bpy.data.materials.new(material))
        self.bm.to_mesh(mesh)
        self.bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        bpy.context.view_layer.objects.active = obj
        sub = obj.modifiers.new('석공 곡면', 'SUBSURF')
        sub.levels = sub.render_levels = 3
        bevel = obj.modifiers.new('닳은 모서리', 'BEVEL')
        bevel.width, bevel.segments, bevel.angle_limit = min(0.009, strength*0.6), 2, 0.52
        tex = bpy.data.textures.new(name, texture)
        tex.noise_scale = 0.097 if texture == 'CLOUDS' else 0.17
        if texture == 'CLOUDS':
            tex.noise_depth = 2
        displace = obj.modifiers.new('석재 요철', 'DISPLACE')
        displace.texture, displace.strength = tex, strength
        displace.mid_level = 0.5
        for kind in ('SUBSURF', 'BEVEL', 'DISPLACE'):
            assert obj.modifiers[0].type == kind
            bpy.ops.object.modifier_apply(modifier=obj.modifiers[0].name)
        if name in ('pier', 'urn', 'spire'):
            self.weather_column(mesh, {'pier': .38, 'urn': -.22, 'spire': .03}[name])
        # 실루엣·단차·패임을 만든 다음 평평한 부분부터 줄인다. 최종 삼각형 수는 파일에 쓰기 직전에 검사한다.
        count = sum(len(p.vertices)-2 for p in mesh.polygons)
        if count > budget:
            reduce = obj.modifiers.new('평면 정리', 'DECIMATE')
            reduce.ratio = budget/count
            bpy.ops.object.modifier_apply(modifier=reduce.name)
        return mesh


def column(c, flutes, crown):
    # 층을 지어 쌓은 사각 받침, 주초의 볼록한 쇠시리와 오목한 목.
    c.turn([(0,.465),(.115,.465),(.16,.415),(.19,.415),(.225,.44),(.27,.44)], sides=16, square=True, sharp=(1,2,4))
    c.turn([(.258,.374),(.295,.445),(.367,.44),(.39,.335),(.458,.316),(.485,.367),(.52,.37),(.55,.32)], sharp=(3,5))
    c.band(.358,.483,.026)
    # 배흘림이 있는 몸통. 홈이 주초에서 얕게 시작해 주두 아래에서 사라진다.
    rings = []
    for z, r, depth in ((.51,.31,0),(.57,.316,0),(.66,.321,.065),(.95,.334,.071),
                        (1.49,.314,.069),(1.96,.286,.065),(2.06,.288,0),(2.1,.302,0)):
        row = []
        for j in range(flutes*4):
            a = tau*j/(flutes*4)
            notch = max(0, 1-abs(z-1.49)*5)*max(0,cos(a+0.86)*12-11)
            row.append(radial(a)*(r-depth*(1,.12,0,.12)[j%4]-.045*notch)+Z*z)
        rings.append(row)
    c.loft(rings, STONE, (1,6))
    c.turn([(2.04,.289),(2.08,.352),(2.15,.352),(2.18,.289),(2.33,.34),(2.5,.444),(2.54,.424)], sharp=(1,2))
    c.turn([(2.5,.381),(2.559,.461),(2.638,.461),(2.675,.403)], sides=16, square=True, sharp=(1,2))
    c.band(.331,2.135,.032)
    # 아칸서스 잎이 바깥으로 말리며 주두를 받친다. 중앙 능선 양쪽에 잎 가장자리를 접는다.
    for j in range(8):
        v = radial(tau*j/8)
        u = Z.cross(v)
        path = [(2.14,.30,.022),(2.23,.35,.086),(2.37,.388,.116),(2.48,.455,.09),(2.46,.52,.064),(2.394,.498,.012)]
        rows = []
        for z, r, w in path:
            rows.append([v*(r+d*w)+u*(x*w)+Z*z for x,d in ((-1,0),(-.65,-.26),(0,.51),(.65,-.26),(1,0),(0,-.54))])
        c.loft(rows, STONE if j%2 or crown == 'urn' else BRONZE)
    if crown == 'urn':
        c.turn([(2.65,.23),(2.71,.24),(2.77,.135),(2.84,.258),(3.02,.32),(3.15,.26),(3.17,.13),
                (3.22,.22),(3.265,.228),(3.31,.095),(3.395,.038)], BRONZE, 24, 8, .105, sharp=(1,7,8))
        for s in (-1,1):
            c.rib([X*(s*r)+Z*z for r,z in ((.19,2.86),(.38,2.88),(.396,3.18),(.28,3.2),(.155,3.16))],Y,.037,IRON)
    elif crown == 'spire':
        c.turn([(2.66,.347),(2.75,.35),(2.86,.224),(3.12,.18),(3.38,.045)],STONE,16,8,.25, sharp=(1,))
        c.band(.252,2.836,.04)
        for j in range(4):
            p = radial(pi*(j+.5)/2)*.437
            c.turn([(2.62,.1),(2.77,.094),(2.94,.024)], BRONZE, 8, origin=p)


def censer(c):
    # 벽에서 길게 휜 받침쇠와 세 줄의 사슬에 매단 향로. 뚜껑은 살 사이를 비워 둔다.
    for path, width in [([(.0,2.24),(.25,2.24),(.42,2.39),(.66,2.42),(.72,2.32),(.63,2.25)],.043),
                        ([(0,1.84),(.19,1.88),(.25,2.21),(.45,2.32),(.55,2.18),(.42,2.09),(.39,2.18)],.031)]:
        c.rib([Z*z-Y*d for d,z in path], X, width, IRON)
    p = -Y*.63
    c.turn([(.77,.026),(.88,.112),(.94,.076),(.99,.231),(1.18,.334),(1.22,.343),
            (1.24,.264),(1.18,.231),(1.065,.12)], BRONZE, 24, 8,.13, sharp=(4,5,6),origin=p)
    c.turn([(1.49,.114),(1.55,.128),(1.58,.045),(1.67,.073),(1.76,.018)], BRONZE, origin=p)
    for j in range(12):
        v = radial(tau*j/12)
        c.rib([p+v*r+Z*z for r,z in ((.112,.94),(.369,1.13),(.315,1.23),(.30,1.4),(.075,1.52))],
              Z.cross(v), [.018,.042,.035,.023,.036], IRON if j%2 else BRONZE)
    for j in range(3):
        v = radial(tau*j/3)
        for i in range(9):
            axis = (Z*1.08-v*.33).normalized()
            side = Z.cross(v) if i%2 else Z.cross(v).cross(axis)
            mid = p+Z*1.205+v*.323+axis*(.064+i*.126)
            c.rib([mid+axis*(.081*cos(tau*k/8))+side*(.044*sin(tau*k/8)) for k in range(8)],
                  axis.cross(side),.015,BRONZE,True)


def slab(c):
    # 석관 뚜껑의 가운데 등줄기를 타고 뻗는 나뭇잎 모양의 주철 띠와 둥근 매듭.
    for s in (-1,1):
        for h in (-1,1):
            path = [(0,.014),(.24,.036),(.35,.245),(.61,.324),(.82,.217),(.81,.117),(.63,.09),(.52,.154),(.63,.221)]
            c.rib([Vector((s*x,h*y,.216-.312*y)) for x,y in path], Z,
                  [.045,.05,.036,.043,.034,.028,.035,.023,.009], BRONZE)
        c.rib([Vector((s*x,0,.216)) for x in (.025,.30,.68,.91)],Y,[.058,.044,.036,.009],IRON)
    c.turn([(.184,.145),(.235,.176),(.274,.12),(.326,.035)],BRONZE,16,8,.18, sharp=(1,))


def rose(c, points, twist, lace):
    # 지면에서 0.03칸 이내. 바닥의 석재를 드러낸 채 문양을 금속으로 상감한다.
    c.band(1.87,.012,.053,IRON,.22)
    c.band(1.785,.014,.032,BRONZE,.28)
    c.band(.46,.014,.062,BRONZE,.18)
    c.band(.334,.012,.04,IRON,.24)
    for j in range(points):
        a = tau*j/points
        half = pi/points
        def pt(r,k):
            return radial(a + (k + twist*(r-.46))*half)*r + Z*.014
        path = [(.42,0),(.62,-.58),(1.08,-.94),(1.45,-.52),(1.92,0),
                (1.45,.52),(1.08,.94),(.62,.58)]
        if lace == 'lancet':
            path = [(.43,0),(.86,-.22),(1.29,-.85),(1.33,-.32),(1.968,0),
                    (1.33,.32),(1.29,.85),(.86,.22)]
        elif lace == 'clover':
            path = [(.42,0),(.76,-.29),(.97,-.89),(1.43,-1.06),(1.79,-.56),
                    (1.79,.56),(1.43,1.06),(.97,.89),(.76,.29)]
        c.rib([pt(r,k) for r,k in path], Z,.042,BRONZE,True,.24)
        c.rib([pt(r,k) for r,k in ((.64,0),(1.06,-.37),(1.59,0),(1.06,.37))], Z,.054,IRON,True,.20)
        c.rib([pt(r,1) for r in (1.41,1.56,1.71,1.83)], Z,[.017,.061,.09,.03], BRONZE,flat=.15)


def shrine(c):
    # 왕좌의 첨두형 닫집. 양쪽 작은 첨탑에서 아치 두 겹이 귀꽃까지 올라간다.
    for s in (-1,1):
        base = X * (s * .761) - Y*.26
        c.rib([base + Y*d + Z*z for d,z in ((.27,-.24),(.17,-.18),(.04,-.12),(0,.07))],
              X, [.064,.076,.083,.094], BRONZE)
        c.turn([(0,.117),(.17,.146),(.22,.102),(.37,.121),(.78,.026)],BRONZE,12,6,.18, sharp=(1,),origin=base)
        for inset in (0,.12):
            path = [(.76,.09),(.63,.3),(.27,.435),(.085,.64),(0,.76)]
            c.rib([Vector((s*x,-.288,z-inset)) for x,z in path],Y,.055 if not inset else .025,BRONZE)
        c.rib([Vector((s*x,-.293,z)) for x,z in ((0,.19),(.245,.155),(.51,.26),(.34,.41),(.14,.32),(.24,.24))],Y,.034,IRON)
    c.turn([(.55,.038),(.73,.082),(.808,.131),(.9,.043),(1.08,.014)], BRONZE, 12, 6,.19, origin=-Y*.26)


def write_model(out, name, me, visibility=None):
    me.calc_loop_triangles()
    me.calc_tangents()
    if len(me.loop_triangles) < 10000:
        raise ValueError(f'{name}: 삼각형 하한 미달')
    # 갈라지는 법선·접선·UV만 별개 정점으로 분리한다. 게임의 RoomVertex와 같은 순서다.
    def values(src, key, n, dtype='<f4'):
        data = np.empty(len(src)*n, dtype=dtype)
        src.foreach_get(key, data)
        return data.reshape(-1,n)
    ids = values(me.loops, 'vertex_index', 1, '<i4')[:,0]
    verts = np.column_stack((values(me.vertices, 'co', 3)[ids], values(me.loops, 'normal', 3),
                             values(me.loops, 'tangent', 3), values(me.loops, 'bitangent_sign', 1),
                             values(me.uv_layers.active.data, 'uv', 2)))
    # 천사상과 매달린 석관은 접선 w의 절댓값에 정점별 차폐를 담고, 바이탱젠트 부호는 유지한다.
    if visibility is not None:
        verts[:,9] *= np.asarray(visibility)[ids]
    if not np.isfinite(verts).all():
        raise ValueError(name)
    tris = values(me.loop_triangles, 'loops', 3, '<i4')
    mats = values(me.loop_triangles, 'material_index', 1, '<i4')[:,0]
    with (out / (name+'.bin')).open('wb') as f:
        f.write(struct.pack('<4si', b'CRY1', len(np.unique(mats))))
        for mat in np.unique(mats):
            buf = verts[tris[mats == mat].reshape(-1)]
            _, first, index = np.unique(np.round(buf, 5), axis=0, return_index=True, return_inverse=True)
            f.write(struct.pack('<iii', mat, len(first), index.size))
            f.write(buf[first].astype('<f4').tobytes())
            f.write(index.astype('<i4').tobytes())
    print('carved', name, len(tris), 'tris', 'z', verts[:,2].min(), verts[:,2].max(), flush=True)


def main(args):
    out = Path(args[0])
    out.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)

    def bake(name, design, strength, budget, *params, texture='CLOUDS'):
        if args[1:] and name not in args[1:]:
            return
        c = Carving()
        design(c, *params)
        mesh = c.finish(name, strength, budget, texture)
        write_model(out, name, mesh)
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
        bpy.data.meshes.remove(mesh)

    bake('pier', column, .022, 14100, 10, 'plain')
    bake('urn', column, .018, 24100, 12, 'urn')
    bake('spire', column, .015, 23300, 8, 'spire', texture='VORONOI')
    bake('tomb', slab, .009, 13200)
    bake('censer', censer, .006, 21000)
    bake('canopy', shrine, .011, 15400)
    for theme, points, twist, motif in [('a',6,0,'clover'),('b',8,0,'lancet'),('c',5,.62,'petal'),('d',4,0,'lancet'),
                                         ('e',7,-.67,'clover'),('f',12,0,'petal'),('g',8,.69,'lancet'),('h',4,0,'clover'),
                                         ('court',10,.45,'petal')]:
        bake('rose_'+theme, rose, .002, 14100, points, twist, motif)


if __name__ == '__main__':
    main(sys.argv[sys.argv.index('--')+1:])
