"""납골당 층별 조각. Blender -b -P floor_sculpt.py -- <출력 폴더> [원형 이름 …]"""
import random
import sys
from math import cos, sin, tau, pi, sqrt
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from crypt_detail import Carving, X, Y, Z, radial, write_model

# CRY1 0~2는 기존 벽·금속용. 벽에 부착할 때 앞면은 -Y, 밑은 Z=0.
MATERIALS = ('wall', 'gilt', 'iron', 'effigy', 'ormolu', 'links', 'pall', 'emblem', 'briar', 'runner', 'vault', 'mourner', 'rubble')
STONE, GOLD, IRON, CLOTH, SEAL, ROOT, RUG, VAULT, MOURNER, RUBBLE = range(3, len(MATERIALS))


def fracture(c, foot, height, phase):
    # 부러진 쪽은 세로 홈 한쪽이 떨어져 나가 거친 속돌이 드러난다.
    rows = []
    for t,r in ((0,.94),(.07,1),(.37,1),(.67,.99),(.91,.98),(1,.92),(1,.76),(1,.44),(1,.14)):
        row = []
        for i in range(48):
            a = tau*i/48
            flute = (.083,.014,0,.014)[i%4]*min(1,t*5+.35)*r**4
            loss = .10*max(0,cos(a+phase)*3-2)*t*t
            p = radial(a)*((.326-flute-loss)*r)
            fault = .46*p.x-.24*p.y+.047*sin(18*p.y+phase)+.022*cos(29*p.x+phase)
            p.z = foot + t*height + t**3*(fault - 1.37*loss*r)
            row.append(p)
        rows.append(row)
    c.loft(rows,RUBBLE,sharp=(4,5))


def stump(c):
    c.turn([(0,.463),(.11,.465),(.17,.415),(.21,.413),(.265,.366)],
           RUBBLE,24,square=True,sharp=(1,2,3))
    c.turn([(.26,.354),(.31,.432),(.368,.43),(.41,.325),(.46,.313),(.49,.369),(.53,.35)],
           RUBBLE,24,sharp=(2,4,5))
    fracture(c,.515,.89,1.05)


def splinter(c):
    fracture(c,-.215,.448,2.13)


def fallen_cap(c):
    c.turn([(0,.29),(.05,.338),(.11,.358),(.16,.42),(.21,.424)], RUBBLE, 24, 8, .11)
    c.turn([(.18,.408),(.223,.465),(.29,.465),(.32,.407)], RUBBLE,24,square=True,sharp=(1,2))


def break_stone(mesh, design):
    # 온전한 기둥의 세로 홈이 읽히도록 결을 길게 편다. 파단면에만 잔 요철을 더한다.
    for loop in mesh.uv_layers.active.data:
        loop.uv.x *= .83
        loop.uv.y *= .52
    normals = [v.normal.copy() for v in mesh.vertices]
    for vertex in mesh.vertices:
        p = vertex.co
        x,y,z = p
        if design is fallen_cap or (design is stump and z < .26):
            chip = max(0, x-y-.54+.054*sin(21*z+9*y))
            p.x -= .39*chip
            p.y += .61*chip
            p.z -= .29*chip
        if design is stump and z < .54:
            continue
        gap = x+.06-.19*y+.034*sin(16*y+9*z)+.014*cos(44*y-18*z)
        bite = max(0,1-abs(gap)/.039)
        if design is stump:
            bite *= min(1,(z-.54)*2.4)
        normal = normals[vertex.index]
        cut = max(0,normal.z)*min(1,max(0,(z-1.02)*4 if design is stump else z*6))
        grain = .015*sin(71*x+43*y)+.012*cos(54*y-19*x)
        p += normal * (cut*grain-.052*bite)
    mesh.update()


def body(c, sections, folds):
    rows = []
    for z, w, d, offset in sections:
        row = []
        for j in range(32):
            a = tau*j/32
            k = 1 + folds*(cos(9*a+z*1.35) + .48*sin(5*a-z))
            row.append(Vector((w*k*cos(a), offset+d*k*sin(a), z)))
        rows.append(row)
    c.loft(rows, MOURNER)


def mourner(c):
    # 1층 회랑과 왕묘. 부러진 후광과 날개, 돌 수의 아래 빈 얼굴.
    c.turn([(0,.62),(.12,.65),(.16,.65),(.22,.52),(.33,.50),(.36,.54),(.44,.56)],
           MOURNER, 24, square=True, sharp=(1,2,5))
    body(c, [(.41,.48,.42,0),(.49,.57,.46,0),(.63,.46,.42,0),(1.02,.38,.32,.02),
             (1.4,.32,.32,.04),(1.63,.34,.29,.03),(1.94,.41,.33,0),
             (2.13,.59,.32,.02),(2.26,.45,.23,.05),(2.36,.17,.14,.06)], folds=.148)
    body(c, [(2.07,.45,.30,0),(2.25,.41,.36,-.04),(2.49,.34,.38,-.09),
             (2.73,.31,.34,-.11),(2.89,.18,.24,-.05),(2.96,.04,.06,.03)], folds=.055)
    for s in (-1, 1):
        def stroke(points, radii, flat=1):
            c.rib([Vector((s*x,y,z)) for x,y,z in points], Y, radii, MOURNER, flat=flat)
        stroke([(0,-.43,2.8),(.23,-.49,2.67),(.26,-.49,2.46),(.21,-.43,2.31),
                (.31,-.31,2.16),(.46,-.21,1.86)], [.066,.077,.064,.05,.062,.02])
        stroke([(.34,0,2.11),(.55,-.11,2.04),(.52,-.25,1.77),(.45,-.38,1.61),
                (.20,-.48,1.76),(.048,-.53,1.94)], [.23,.245,.20,.235,.12,.075])
        for j in range(4):
            stroke([(.49,-.25,2.15-j*.07),(.42,-.33,1.75-j*.08),
                    (.37,-.23,1.32-j*.15),(.53,-.24,.52+j*.05)], [.042,.087,.056,.018])
        # 일부 깃은 끝까지 가늘어지기 전에 꺾여 두꺼운 단면만 남는다.
        breaks = {1:.63, 4:.24, 6:.56, 7:.19} if s < 0 else {0:.61, 2:.42, 4:.08}
        for j in range(9 if s < 0 else 5):
            a = j/8
            root = Vector((.94,.11,1.57+a))
            mid = Vector((1.13+.32*a,.17,1.14+a*1.95))
            tip = Vector((.98+.44*a,.18,1.05+a*2.48))
            if j in breaks:
                tip = root.lerp(mid,breaks[j])
                mid = root.lerp(tip,.73)
            stroke([(.28,.14,1.83+.3*a),(.63,.15,1.71+.62*a),root,mid,tip],
                   [.073,.168,.141,.095,.082 if j in breaks else .009], flat=.56)
    c.rib([Z*z-Y*.554 for z in (1.28,1.52,1.81,2.22)], X, [.009,.068,.08,.047], GOLD)
    c.rib([Vector((x,-.553,1.905)) for x in (-.28,-.2,0,.2,.28)], Y, [.038,.059,.032,.059,.038], GOLD)
    def halo(r,a):
        return Vector((cos(a)*r,.12,2.59+sin(a)*r))
    for r, start, end in [(.585,-.46,1.83),(.585,2.12,2.88),(.66,-.36,.83),(.66,1.14,2.81)]:
        c.rib([halo(r,start+j*(end-start)/15) for j in range(16)],Y,.038,GOLD)
    for a in (.03,1.49,2.71):
        c.rib([halo(r,a) for r in (.14,.56,.61,.69)],Y,[.043,.028,.052,.032],IRON)


def weather_mourner(mesh):
    # 받침 모서리와 옷자락을 같은 단층으로 파내고, 후드 안쪽은 그늘이 고이도록 비운다.
    bm = bmesh.new()
    bm.from_mesh(mesh)
    # 금박이 벗겨진 후광과 십자가에 얇게 남은 철녹. 석관과 깃발의 금장에는 적용하지 않는다.
    for f in bm.faces:
        if f.material_index == GOLD:
            x,y,z = f.calc_center_median()
            loss = sin(13*x-11*z) + .52*sin(27*z+16*y) + .35*cos(53*x+37*z)
            if loss > .39:
                f.material_index = IRON
    visibility = [1.0]*len(bm.verts)
    for v in bm.verts:
        if v.link_faces[0].material_index != MOURNER:
            continue
        x,y,z = v.co
        if z < .45:
            loss = max(0, abs(x)-y-.96-.42*z+.038*sin(29*z+16*x))
            v.co.x -= (.52 if x > 0 else -.52)*loss
            v.co.y += .48*loss
        if y < -.20 and z < 1.55:
            fault = x + .32 - .39*z + .038*sin(z*15) + .016*sin(z*41)
            split = max(0,1-abs(fault)/.039)*min(1,(1.55-z)*3)
            v.co.y += .065*split
            visibility[v.index] -= .48*split
        if x < -.67 and z > 1.4:
            fault = x + .21 + z*.33 + .033*sin(z*17) + .015*cos(z*42)
            split = max(0,1-abs(fault)/.044)
            v.co.y += .029*split
            visibility[v.index] -= .6*split
        if y < -.18 and 2.25 < z < 2.79:
            hollow = max(0,1-(x/.235)**2-((z-2.52)/.27)**2)
            v.co.y += .19*hollow*min(1,(-y-.18)*4)
            visibility[v.index] -= .76*min(1,hollow*2)
    return stone_shade(mesh,bm,MOURNER,visibility)


def stone_shade(mesh,bm,material,visibility):
    # 근거리에서 다른 돌에 막힌 만큼 때가 남는다. 법선 뒤쪽과 멀리 떨어진 면은 제외한다.
    bm.normal_update()
    tree = BVHTree.FromBMesh(bm)
    # 구면에 고르게 분포한 방향 중 정점 앞쪽의 반구만 사용한다.
    rays = []
    for j in range(48):
        t, a = (j+.5)/24-1, j*pi*(3-sqrt(5))
        rays.append(Vector((sqrt(1-t*t)*cos(a),sqrt(1-t*t)*sin(a),t)))
    for v in bm.verts:
        if v.link_faces[0].material_index != material:
            continue
        origin = v.co + v.normal*.006
        total = shade = 0
        for ray in rays:
            weight = v.normal.dot(ray)
            if weight <= 0:
                continue
            total += weight
            distance = tree.ray_cast(origin,ray,.34)[3]
            if distance is not None:
                shade += weight*(1-distance/.34)
        visibility[v.index] *= 1-.67*shade/max(total,.001)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return visibility


def coffin(c):
    # 2층 벽감 위에 떠 있는 석관. 8각 단면과 덮개, 봉인 띠, 문살, 매단 고리.
    rows = []
    for z,w,d in [(0,1.19,.35),(.055,1.32,.44),(.13,1.32,.44),(.18,1.22,.37),
                  (.59,1.25,.38),(.64,1.35,.46),(.74,1.35,.46),(.79,1.29,.42),
                  (.82,1.31,.43),(1.04,1.15,.12),(1.07,1.14,.10)]:
        rows.append([Vector((x*w,y*d,z)) for x,y in
                     ((-.94,-1),(.94,-1),(1,-.71),(1,.71),(.94,1),(-.94,1),(-1,.71),(-1,-.71))])
    c.loft(rows,STONE,sharp=(1,2,4,5,6,7,8,9))
    # 뚜껑에 누운 수의상. 경사진 면을 가로질러 머리, 어깨, 두 손과 수의 주름을 새긴다.
    effigy = []
    for x,w,h,z in [(-.82,.06,.04,1.07),(-.73,.17,.15,1.1),(-.57,.165,.164,1.115),
                    (-.49,.106,.07,1.085),(-.40,.235,.15,1.055),(-.22,.212,.19,1.075),
                    (.12,.155,.115,1.068),(.52,.182,.09,1.06),(.69,.158,.104,1.08),(.77,.091,.07,1.067)]:
        effigy.append([Vector((x,w*cos(i*pi/8),z+h*sin(i*pi/8))) for i in range(16)])
    c.loft(effigy, STONE)
    for s in (-1,1):
        c.rib([Vector((x,s*y,z)) for x,y,z in [(-.4,.14,1.11),(-.20,.24,1.08),(-.05,.21,1.09),
               (-.16,.07,1.25),(-.27,.01,1.264)]], Z,[.088,.073,.082,.049,.038],STONE)
        for j in range(3):
            c.rib([Vector((x,s*(.02+.048*j),z-.026*j)) for x,z in [(0,1.19),(.27,1.173),
                   (.44,1.125),(.63,1.17),(.74,1.11)]],Z,.034,STONE)
        for j in range(3):
            c.rib([Vector((s*(.29+j*.31),y,z)) for y,z in [(-.53,.1),(-.43,.21),(-.43,.61),(-.48,.71)]],
                  X,[.056,.034,.034,.076],IRON)
    for j in range(-3,4):
        for s in (-1,1):
            x = .32*j
            c.rib([Vector((x+s*dx,-.402,z)) for dx,z in
                   ((.145,.14),(.144,.34),(.12,.47),(.025,.55),(0,.64))], Y,.025,GOLD)
    for s in (-1,1):
        x = s*.92
        c.rib([Vector((x,y,z)) for y,z in ((-.32,.02),(-.52,.08),(-.456,.33),
               (-.49,.71),(-.47,.85),(0,1.17),(.46,.86),(.47,.1))],X,.063,IRON,True,1.55)
        for j in range(13):
            a = .3 if j%2 else 1.65
            p = Vector((x+s*.022*j,-.47+.024*j,.57+j*.193))
            c.rib([p + (X*cos(a)+Y*sin(a))*.094*cos(i*pi/4)+Z*.158*sin(i*pi/4)
                   for i in range(8)], Y*cos(a)-X*sin(a), .043,IRON,True)
        c.rib([Vector((x+s*.26,y,2.94)) for y in (.64,.12,-.27,-.37)],X,.078,GOLD)
    for r in (.173,.22):
        c.rib([Vector((cos(i*pi/8)*r,-.46,.417+sin(i*pi/8)*r)) for i in range(16)], Y,.035,GOLD,True)


def weather_coffin(mesh):
    # 뚜껑과 발치의 깨진 귀, 봉인 띠 아래로 이어지는 금. 수의상의 윤곽은 보존한다.
    bm = bmesh.new()
    bm.from_mesh(mesh)
    visibility = [1.0]*len(bm.verts)
    for v in bm.verts:
        if v.link_faces[0].material_index != STONE:
            continue
        x,y,z = v.co
        loss = max(0,x-y-1.41+.042*sin(37*z))
        v.co.x -= .54*loss
        v.co.y += .46*loss
        if y < -.22:
            line = x+.43+.34*z+.038*sin(13*z)+.018*sin(37*z)
            split = max(0,1-abs(line)/.054)
            v.co.y += .056*split
            visibility[v.index] *= 1-.63*split
        if x < -.9:
            v.co.z -= .13*max(0, -x-y-1.23)*max(0,1-abs(z-.71)*6)
    # 8각 단면의 긴 면에 결이 늘어지지 않도록 돌의 실제 길이로 UV를 잡는다.
    uv = bm.loops.layers.uv.active
    bm.normal_update()
    for f in bm.faces:
        if f.material_index != STONE: continue
        axis = max(range(3),key=lambda j:abs(f.normal[j]))
        for lp in f.loops:
            x,y,z = lp.vert.co
            lp[uv].uv = ((y if axis==0 else x)/1.8, (y if axis==2 else z)/1.8)
    return stone_shade(mesh,bm,STONE,visibility)


def cloth(c, at, nx, ny, mat, uv):
    rows = [[c.bm.verts.new(at(i/nx,j/ny)) for i in range(nx+1)] for j in range(ny+1)]
    for j in range(ny):
        for i in range(nx):
            corners = ((i,j),(i+1,j),(i+1,j+1),(i,j+1))
            face = c.bm.faces.new([rows[y][x] for x,y in corners])
            face.material_index = mat
            face.smooth = True
            for lp,(x,y) in zip(face.loops,corners):
                lp[c.uv].uv = uv(x/nx,y/ny)


def standard(c):
    # 3층부터 왕의 인장이 주름을 따라 휘게 한다. 아랫단은 찢겨 실과 금실 테두리만 남았다.
    c.rib([Vector((x,0,2.77)) for x in (-1.04,-.93,-.84,.84,.93,1.04)], Y,
          [.018,.105,.052,.052,.105,.018], GOLD)
    def drape(u,v):
        t = 2*u-1
        fall = 2.53-.51*abs(t)-.15*sin(25*u)-.04*sin(49*u)
        for cut in (.136,.307,.735,.86):
            fall -= .47*max(0,1-52*abs(u-cut))
        fray = .023*sin(57*v+7*u)+.057*max(0,1-13*abs(v-.64+.37*u))
        return Vector((.817*t+.09*v*v-t**9*fray, -.051-.056*cos(u*18+v*1.8)-.023*sin(u*32+v*3)-.12*v*v,
                       2.774-2.14*v-(fall-2.25)*v**5))
    cloth(c,drape,72,14,CLOTH,lambda u,v:(u,1-v))
    for u in (.047,.953):
        c.rib([drape(u,j/18)-Y*.013 for j in range(19)],Y,.018,GOLD)
    for u in (.12,.15,.31,.317,.707,.725,.88):
        tip = drape(u,1)
        c.rib([tip+Z*.064,tip,tip-Z*.073,tip+X*.016-Z*(.12+.061*sin(u*95))],
              Y,[.01,.015,.008,.003],CLOTH)
    # 문장만 둥글게 잘라낸다. 판의 사각 귀퉁이가 벨벳을 가리지 않는다.
    def oval(u,v):
        a,b = u*2-1,v*2-1
        return (a*sqrt(1-.5*b*b), b*sqrt(1-.5*a*a))
    def emblem(u,v):
        x,y = oval(u,v)
        return drape(.5+x*.31,.43+y*.226)-Y*.031
    cloth(c,emblem,28,20,SEAL,lambda u,v:(.5+oval(u,v)[0]*.5,.5-oval(u,v)[1]*.5))


def roots(c):
    # 벽에서 뻗어 내려오다가 바닥에서 갈라지는 뿌리. 말단으로 갈수록 가늘어지는 맥을 휘감는다.
    for j in range(5):
        sign = 1 if j%2 else -1
        def trunk(t):
            return Vector((sign*(.29+t*t*(1.8-.22*j))+.23*sin(t*11+j*.91),
                           .26-.16*cos(t*13+j)-.43*sin(t*pi)-.67*t**4,
                           3.05*max(0,1-1.36*t)**1.26+.037+.29*(1-t)**3))
        path = [trunk(i/27) for i in range(28)]
        c.rib(path,Y,[(.22-.023*j)*(1-i/28)**.69 for i in range(28)],ROOT)
        for k in range(4):
            start = .145+k*.184
            branch = []
            for i in range(12):
                t = i/11
                p = trunk(start+t*.29)
                p.x += sign*t*(.82+.27*cos(i*.75+j))
                p.y -= sin(pi*t)*(.22+.12*cos(i+j))
                p.z += sin(pi*t)*.07
                branch.append(p)
            c.rib(branch,Y,[.074*(1-i/11)+.006 for i in range(12)],ROOT)


def aisle(c):
    # 왕묘로 이어지는 헤진 융단. 금실 테두리가 살아 있어야 천으로 읽힌다 — 옆단은 곧게 두고 몇 군데만 뜯고, 밟혀 밀린 주름과 뒤집힌 귀퉁이로 두께를 보인다.
    def strip(u,v):
        t = 2*u-1
        edge = .020*sin(39*v)+.012*cos(112*v)+.007*sin(234*v)
        bite = sum(depth*max(0,1-abs(v-pos)/width) for pos,width,depth in
                   ((.27,.016,.17),(.41,.012,-.15),(.66,.021,.20),(.88,.013,-.21)))
        edge += max(0,bite) if u<.5 else min(0,bite)
        x = t*1.30+abs(t)**9*edge + .05*sin(5*v+.7)
        y = 8.25*v
        # 앞단은 실이 풀려 들쭉날쭉하다.
        y += (1-v)**9*(.13*abs(sin(47*u))+.07*abs(sin(109*u+1))+.34*max(0,1-19*abs(u-.31)))
        fold = sum(h*2.718**(-((v-p-s*(u-.5))/w)**2) for p,s,w,h in
                   ((.115,.035,.0062,.085),(.139,.028,.0050,.055),(.475,-.05,.0070,.075),(.77,.04,.0056,.065)))
        curl = max(0,1-v/.045)*max(0,(t-.62)/.38)
        x -= .20*curl*curl
        y += .22*curl*curl
        return Vector((x,y,.020+.005*sin(54*v+u*5)+fold*(1-.35*abs(t))+.15*curl+.010*cos(u*34+v*21)**4*abs(t)**3))
    cloth(c,strip,32,220,RUG,lambda u,v:(u,v*1.7))


def creep(c):
    # 왕묘 직전. 원판 밖으로 찢고 나와 매장 열을 따라 퍼진 뿌리와 얽힌 잔가지.
    for j in range(4):
        def route(t):
            a = .12*j + 1.09*t + .09*sin(t*9+j)
            r = 3.82+.25*sin(t*16+j)+.44*t+.115*j
            return Vector((r*cos(a),r*sin(a),.063+.049*sin(19*t+j)))
        c.rib([route(k/32) for k in range(33)],Z,[.145*(1-k/34)**.76 for k in range(33)],ROOT,flat=.74)
        for k in range(4):
            u = .17*k+.05
            limb = []
            for i in range(13):
                t = i/12
                point = route(u+t*.25)
                point += point.normalized()*t*(.31+.27*j+.12*sin(i+j))
                point.z = .06+.037*cos(i*1.26+j)
                limb.append(point)
            c.rib(limb,Z,[.076*(1-i/13) for i in range(13)],ROOT)


def vault(c):
    """폭 6칸의 궁륭 한 구간. 벽은 Y=0, 천장은 방 안쪽(-Y)으로 휜다."""
    rng = random.Random(7401)

    def point(x, z, lip=0):
        h = max(0, z-3.08)
        bow = .13*h + .098*h*h
        return Vector((x, -(.083+bow+lip), z))

    def masonry(rows, crease):
        rings = c.loft(rows, VAULT)
        for ring in (rings[0],rings[-1]):
            for v,w in zip(ring,ring[1:]+ring[:1]):
                c.bm.edges.get((v,w))[c.crease] = .78
        for a,b in zip(rings,rings[1:]):
            for v,w in zip(a,b):
                c.bm.edges.get((v,w))[c.crease] = crease

    def ledge(x0, x1, profile):
        # 앞면 한 귀가 비스듬히 떨어져 나간다. 뒷단은 맞물린 채로 남긴다.
        rows = []
        depth = rng.uniform(.07,.18) if rng.random() < .52 else .026
        broken = rng.choice((0,3))
        top = rng.choice((True,False))
        lo, hi = profile[0][1], max(z for _,z in profile)
        width = min((x1-x0)*.31, depth*1.24)
        for j,x in enumerate((x0, x0+width, x1-width, x1)):
            row = []
            tilt = rng.uniform(-.018,.018)
            for lip,z in profile:
                t = (z-lo)/(hi-lo)
                corner = t if top else 1-t
                chip = depth * corner if j == broken else 0
                if lip > -.19:
                    lip -= min(chip*.67, (lip+.22)*.65)
                    z += tilt + (1-2*t)*chip*.32
                    xoff = (1 if j == 0 else -1)*min(chip*.63,width*.85)
                else:
                    xoff = 0
                row.append(point(x+xoff,z,lip))
            rows.append(row)
        masonry(rows,.58)

    # 옛 벽 윗단은 곳곳이 낮다. 뒤판을 묻고 그 앞에 한 단씩 물려 쌓은 돌을 얹는다.
    # 곡면을 따라 안쪽에 연속된 속돌을 두어 깨진 틈으로 바깥이 비치지 않게 한다.
    backing = [(-3.04,-.51),(3.04,-.51),(3.04,-.18),(-3.04,-.18)]
    masonry([[point(x,z,lip) for x,lip in backing] for z in (2.41,3.08,3.8,4.6,5.4,6.2,7.4)],1)
    for i in range(6):
        x = i-3
        lip = rng.uniform(.095,.23)
        ledge(x+.01,x+.99, [(-.23,2.91),(.04,2.91),(.05,3.01),(lip-.03,3.06),
                            (lip,3.13),(lip-.03,3.18),(.05,3.20),(-.23,3.19)])

    # 아래 벽과 비슷한 돌 크기. 줄마다 들쭉날쭉한 단차와 빠진 돌을 섞는다.
    z = 3.16
    while z < 7.3:
        h = rng.uniform(.32,.47)
        a = -3.01
        while a < 3.01:
            b = a+rng.uniform(.46,1.04)
            if b > 2.65:
                b = 3.01
            q = rng.uniform(-.07,.062) if rng.random() > .09 else -.13
            ledge(a+.009,b-.009, [(-.25,z), (q-.043,z), (q,z+.047),
                                   (q,z+h-.05), (q-.032,z+h-.012), (-.25,z+h-.012)])
            a = b
        z += h

    # 받침돌에서 갈라지는 리브. 두 옆 구간이 공유하는 가운데 리브는 한 번만 만든다.
    def moulding(path, radius):
        rows = []
        for j, (x,z) in enumerate(path):
            a,b = path[max(0,j-1)], path[min(j+1,len(path)-1)]
            dx,dz = b[0]-a[0], b[1]-a[1]
            scale = radius/sqrt(dx*dx+dz*dz)
            rows.append([point(x+u*dz*scale,z-u*dx*scale,.045+v*radius)
                         for u,v in [(-1,-.65),(-1,.30),(-.85,.5),(-.62,.38),(-.46,.93),
                                     (0,1.29),(.46,.93),(.62,.38),(.85,.5),(1,.30),(1,-.65)]])
        c.loft(rows, VAULT, sharp=(0,len(rows)-1))

    for side in (-1,1):
        for reach, rise, radius in [(3.0,2.28,.166),(1.42,3.7,.13)]:
            # 둥근 아치 꼭짓점을 살짝 세워 첨두를 만든다.
            path = [(side*(3-reach*(1-cos(a*1.27))/(1-cos(1.27))),3.13+rise*sin(a*1.27)/sin(1.27))
                    for a in (i/10 for i in range(11))]
            moulding(path, radius)
    moulding([(-3,3.13+i*.46) for i in range(10)], .18)
    # 리브 교차부에 물린 쐐기돌과 꽃잎 모양의 돌장식.
    crown = point(0,5.42,.19)
    for radius,depth in [(.234,.042),(.117,.118)]:
        path = [crown+X*(radius*cos(a))+Z*(radius*sin(a))-Y*(depth+.58*radius*sin(a))
                for a in (tau*j/16 for j in range(16))]
        c.rib(path, Vector((0,-1,-.58)).normalized(),.052,VAULT,True)
    c.turn([(-.14,.12),(-.06,.22),(.048,.24),(.13,.12),(.17,.038)],
           VAULT, sides=24, lobes=6, cut=.24, origin=crown)
    c.turn([(2.56,.065),(2.61,.105),(2.68,.105),(2.74,.17),(2.91,.32),
            (2.98,.36),(3.01,.32),(3.08,.38),(3.21,.38),(3.25,.24)],
           VAULT, sides=20, lobes=5, cut=.16, sharp=(1,2,4,5,7,8), origin=Vector((-3,-.115,0)))


def finish_faces(mesh):
    # 열린 천에는 안과 밖이 없다. Blender의 연결 성분별 법선 재계산 후 앞면을 정한다.
    bm = bmesh.new()
    bm.from_mesh(mesh)
    # Decimate로 합쳐진 넓은 끝면은 접선을 계산하기 전에 삼각형으로 나눈다.
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts)>4])
    bm.normal_update()
    for mat, direction in ((CLOTH,-Y), (SEAL,-Y), (RUG,Z)):
        faces = [f for f in bm.faces if f.material_index == mat]
        if sum(f.normal.dot(direction)*f.calc_area() for f in faces) < 0:
            bmesh.ops.reverse_faces(bm, faces=faces)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


if __name__ == '__main__':
    args = sys.argv[sys.argv.index('--')+1:]
    out = Path(args[0])
    out.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for design, strength, budget in [(mourner,.043,43600),(coffin,.032,61000),(standard,.007,19100),
                                      (roots,.022,29700),(aisle,.002,15400),(creep,.014,23800),
                                      (vault,.072,37800),(stump,.032,29000),(splinter,.043,14300),
                                      (fallen_cap,.045,12800)]:
        if len(args)>1 and design.__name__ not in args[1:]:
            continue
        c = Carving()
        design(c)
        name = design.__name__
        mesh = c.finish(name,strength,budget,materials=MATERIALS)
        if design in (stump,splinter,fallen_cap):
            break_stone(mesh,design)
        finish_faces(mesh)
        weather = {mourner:weather_mourner,coffin:weather_coffin}.get(design)
        visibility = weather(mesh) if weather else None
        write_model(out,name,mesh,visibility)
