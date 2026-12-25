"""불타는 해골의 자폭 파편. export_room.py --burst-bones에서 납골당 두개골을 넘겨받는다."""
import math
import os
import struct

import bmesh
from mathutils import Vector


def shaft(kind):
    # 긴 뼈는 관절이 두 갈래로 벌어진다. 갈비뼈는 납작한 단면이 활처럼 휘고 한쪽 끝이 갈라진다.
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()
    rib, chip = kind == 'rib', kind == 'chip'
    split = kind != 'long'
    steps = 10 if chip else 16
    profile = [(0,.54),(.025,.94),(.065,1),(.11,.77),(.18,.56),(.32,.49),(.5,.46),
               (.68,.48),(.83,.56),(.91,.82),(.95,.98),(.985,.84),(1,.49)]
    if rib:
        profile = [(i/18, .85 + .35*math.cos(math.pi*i/18)) for i in range(19)]
    elif chip:
        profile = [(0,.5),(.18,1),(.66,.73),(1,.4)]
    elif split:
        profile = profile[:7] + [(.79,.52),(.94,.47),(1,.43)]

    prev = None
    for u, width in profile:
        arc = (u-.5)*2.65
        if rib:
            center = Vector((.59*math.sin(arc), .59*math.cos(arc)-.35, .03*math.sin(arc*2)))
            side = Vector((math.sin(arc), math.cos(arc), 0))
        else:
            center = Vector((2*u-1, .045*math.sin(4*u), .035*math.sin(6*u)))
            side = Vector((0,1,0))
        row = []
        for i in range(steps):
            a = i*math.tau/steps
            r = width*(.34 if chip else .092 if rib else .19)
            r *= 1 + .045*math.sin(3*a+u*13) + .028*math.cos(7*a-u*17)
            lobe = .23*math.cos(2*a)*width**3 if not rib else 0
            co = center + side*(math.cos(a)*r*(1+lobe))
            co.z += math.sin(a)*r*(.62 if rib else .85)
            if split and u >= .94:
                co -= side.cross(Vector((0,0,1))) * ((.31 if chip else .19 if not rib else .1)
                                                     * (.5+.35*math.cos(3*a)+.15*math.sin(7*a)) * u**8)
            row.append(bm.verts.new(co))
        if prev is None:
            bm.faces.new(row[::-1])
        else:
            for j in range(steps):
                f = bm.faces.new((prev[j-1], prev[j], row[j], row[j-1]))
                f.smooth = True
                for loop, t, k in zip(f.loops, (last,last,u,u), (j,j+1,j+1,j)):
                    loop[uv].uv = (.236+t*.06, .946+.02*k/steps)
        prev, last = row, u
    tip = bm.faces.new(row)
    tip.material_index = 2 if split else 0
    return bm


def export_bones(out, skull):
    # 선반에서 벽으로 막던 구멍도 독립된 두개골에서는 어두운 안쪽 면이 필요하다.
    holes = bmesh.ops.holes_fill(skull, edges=[e for e in skull.edges if e.is_boundary])
    for f in holes['faces']:
        f.material_index = 1
    for v in skull.verts:
        v.co.z -= 1.04
    parts = [('skull', skull), *((kind, shaft(kind)) for kind in ('long','rib','broken','chip'))]
    with open(os.path.join(out, 'bones.r3d'), 'wb') as stream:
        stream.write(struct.pack('<4si', b'R3D1', len(parts)))
        for name, bm in parts:
            bmesh.ops.triangulate(bm, faces=list(bm.faces))
            bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
            bm.normal_update()
            uv = bm.loops.layers.uv.active
            verts, indices = {}, []
            for face in bm.faces:
                # 접선 w에 표면 1, 눈·코 0, 부러진 단면 2를 기록한다.
                surface = (1,0,2)[face.material_index]
                for loop in face.loops:
                    v = loop.vert
                    normal = v.normal if face.smooth else face.normal
                    vertex = (*v.co, *normal, 1,0,0,surface, *loop[uv].uv)
                    indices.append(verts.setdefault(vertex, len(verts)))
            stream.write(struct.pack('<i', len(name)) + name.encode('ascii'))
            # 질감은 현재 방의 bone_stack을 빌린다.
            stream.write(struct.pack('<ii5fii', 0,0, 1,1,1,1,.8, len(verts),len(indices)))
            for vertex in verts:
                stream.write(struct.pack('<12f', *vertex))
            stream.write(struct.pack(f'<{len(indices)}i', *indices))
            print(name, len(indices)//3, 'tris')
            bm.free()
