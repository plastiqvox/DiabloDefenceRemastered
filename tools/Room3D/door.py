"""성문의 문짝(2026-12-27 사용자 "왕관 없는 걸로 게임에 넣어줘"). forest.py 의 great_gate 가 부른다.

성문 컷신의 문(OwnAssets/cutscene/gate_path.png)과 같은 문으로 읽히게 짓는다: 검게 삭은 널, 덩굴처럼 말린 쇠 장식, 문틈에 걸친 둥근 놋쇠 자물쇠, 그 양옆의 손톱자국.
좌표는 성문 자리가 원점이다. x = 오른쪽, z = 위, 바깥(갇힌 사람들이 두드리던 쪽)이 -y 다. 난수는 이 파일 것만 쓴다.
"""
import math
import random

import wild
from wild import Matrix, Vector, np

WOOD, IRON, BRASS, PLATE, RAW, VOID = 'wild_door', 'wild_gate_strap', 'wild_gate_brass', 'wild_gate_lock', 'wild_gate_scratch', 'wild_void'
FACE = 0.029                    # 널의 바깥면(-y)까지의 거리
LOCK = 1.50                     # 자물쇠 가운데의 높이
LOW, MID, HIGH = 0.755, 1.73, 2.40      # 경첩 띠의 높이
LIFT = 1.32                     # 맨 위 띠 위쪽의 장식을 홍예 높이에 맞춰 늘리는 값. 컷신의 홍예는 이보다 낮다
SHEET = (1086, 1448)            # 문 질감(forest_gate)의 크기
# 질감에서 덩굴과 왕관이 없는 널: 왼쪽과 오른쪽 끝(px). 위아래는 470 아래만 쓴다
CLEAN = ((312, 398), (408, 498), (588, 676), (690, 780), (792, 890), (906, 988), (194, 300))


def upright(ob):
    ob.data.transform(Matrix.Rotation(math.pi / 2, 4, 'X'))
    return ob


def tone(ob, values):
    """구운 가림 대신 쓸 밝기(wild.py 의 shade). 널에 붙은 가장자리 점은 구우면 0 이 되어 장식이 통째로 검게 묻힌다."""
    n = len(ob.data.vertices)
    ob.data.attributes.new('shade', 'FLOAT', 'POINT').data.foreach_set('value', -np.broadcast_to(np.asarray(values, dtype=np.float32), n).copy())
    return ob


def at(px, py):
    """컷신 문 그림의 점(왼쪽 문짝)을 문짝 자리로 옮긴다."""
    z = (1390 - py) * 0.002886
    return (px - 689) * 0.002672, z if z < HIGH else HIGH + (z - HIGH) * LIFT


def curve(pts, step=0.022):
    p = [Vector(q) for q in pts]
    p = [p[0] * 2 - p[1]] + p + [p[-1] * 2 - p[-2]]
    out = []
    for i in range(1, len(p) - 2):
        a, b, c, d = p[i - 1:i + 3]
        n = max(2, int((c - b).length / step))
        for k in range(n):
            t = k / n
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out + [p[-2]]


class Iron:
    """두드려 편 쇠 줄기들. 등이 납작하고 가장자리가 널에 붙는다."""
    ACROSS = ((-1.0, 0.0, 0.30), (-0.74, 0.80, 0.85), (0.0, 1.0, 1.0), (0.74, 0.80, 0.85), (1.0, 0.0, 0.30))     # 폭, 높이, 밝기

    def __init__(self, rng):
        self.rng, self.v, self.f, self.uv, self.dim, self.knobs = rng, [], [], [], [], []

    def bar(self, line, width, high=0.022):
        """line = [(x, z)], width(t) = 반폭."""
        n, m, k = len(line), len(self.v), len(self.ACROSS)
        su, sv, run = self.rng.random(), self.rng.random(), 0.0
        rows = []
        for i, p in enumerate(line):
            t = line[min(i + 1, n - 1)] - line[max(i - 1, 0)]
            t = t.normalized()
            side = Vector((-t.y, t.x))
            if i:
                run += (p - line[i - 1]).length
            w = width(i / (n - 1))
            for a, h, d in self.ACROSS:
                q = p + side * (a * w)
                self.v.append((q.x, -FACE - h * high * min(1.0, w / 0.016), q.y))
                self.dim.append(d * (1 - 0.35 * wild.smooth(3.2, 4.2, q.y)))      # 홍예 밑은 그늘진다
            rows.append(run)
        for i in range(n - 1):
            for j in range(k - 1):
                a, b = m + i * k + j, m + (i + 1) * k + j
                self.f.append((a, b, b + 1, a + 1))
                self.uv += [(su + rows[i] * 0.6, sv + j * 0.02), (su + rows[i + 1] * 0.6, sv + j * 0.02), (su + rows[i + 1] * 0.6, sv + j * 0.02 + 0.02), (su + rows[i] * 0.6, sv + j * 0.02 + 0.02)]

    def scroll(self, pts, w0, w1, knob=0.036):
        """뿌리가 굵고 끝이 가늘게 말리는 줄기. 끝은 작은 구슬로 맺는다."""
        line = curve(pts)
        self.bar(line, lambda t: 1.18 * (w0 + (w1 - w0) * t))
        if knob:
            self.knobs.append((line[-1], knob))

    def leaf(self, pts, w=0.045):
        """줄기 어깨에서 갈라지는 뾰족한 잎."""
        self.bar(curve(pts, 0.016), lambda t: 0.004 + 1.12 * w * math.sin(math.pi * min(1.0, 0.18 + 0.82 * t)) ** 1.2 * (1 - 0.35 * t), 0.020)

    def items(self):
        # 거울상까지 한 메시에 담는다
        n = len(self.v)
        v = self.v + [(-x, y, z) for x, y, z in self.v]
        f = [tuple(reversed(q)) for q in self.f] + [tuple(i + n for i in q) for q in self.f]
        uv = [self.uv[4 * i + 3 - j] for i in range(len(self.f)) for j in range(4)] + self.uv
        out = [(IRON, tone(wild.mesh_obj('scroll', v, f, uv), self.dim * 2))]
        for p, r in self.knobs:
            out += [(IRON, tone(wild.stud((s * p.x, -FACE - 0.004, p.y), (0, -1, 0), r), 0.9)) for s in (-1, 1)]
        return out


def boards(rng, width, outline, height):
    """검게 삭은 널. 한 짝에 일곱 장이고, 질감의 성한 널을 한 장씩 골라 입힌다."""
    out, last = [], None
    for k in range(14):
        x0, x1 = -width / 2 + width * k / 14, -width / 2 + width * (k + 1) / 14
        a, b = (0.005 if k != 7 else 0.013), (0.005 if k != 6 else 0.013)
        foot = rng.uniform(0.0, 0.03)
        pts = [(px, max(py, foot)) for px, py in wild.clip_poly(outline, x0 + a, x1 - b)]
        o = upright(wild.apply(wild.bevel(wild.prism(pts, -0.07, 0.026 + rng.uniform(-0.005, 0.005)), 0.011, 1, 30)))
        cut = rng.choice([c for c in CLEAN if c != last])
        last, top = cut, rng.uniform(1300, 1440)
        me = o.data
        uv = (me.uv_layers.get('uv') or me.uv_layers.new(name='uv')).data
        for face in me.polygons:
            for i in face.loop_indices:
                x, y, z = me.vertices[me.loops[i].vertex_index].co
                u = cut[0] + (cut[1] - cut[0]) * min(1.0, max(0.0, (x - x0) / (x1 - x0))) + (6 * y if abs(face.normal.x) > 0.5 else 0)
                uv[i].uv = (u / SHEET[0], 1 - (top - (top - 470) * z / height) / SHEET[1])
        out.append((WOOD, o))
    return out


def straps(rng, width):
    """경첩 띠 셋과 문 밑의 덧띠, 못."""
    out = []

    def plate(pts, z0, z1):
        for side in (-1, 1):
            q = [(side * x, z) for x, z in pts]
            o = upright(wild.apply(wild.bevel(wild.prism(q if side > 0 else q[::-1], z0, z1), 0.010, 2, 30)))
            wild.box_uv(o, 0.6, (rng.random(), rng.random()))
            out.append((IRON, o))

    edge = width / 2 - 0.02
    for z, end, far, count in ((HIGH, 0.42, edge - 0.01, 5), (MID, 1.00, edge, 2), (LOW, 0.76, edge, 4)):
        h = 0.056
        tip = [(end + 0.20, z + h * 0.8), (end + 0.165, z + 0.108), (end + 0.10, z + 0.040), (end, z), (end + 0.10, z - 0.040), (end + 0.165, z - 0.108), (end + 0.20, z - h * 0.8)] if z != LOW else [(end, z + 0.036), (end, z - 0.036)]
        plate([(far, z - h), (far, z + h)] + tip, 0.024, 0.062)
        for k in range(count):
            x = far - 0.10 - (far - end - 0.34) * k / max(1, count - 1)
            out += [(BRASS, wild.stud((s * x, -0.060, z), (0, -1, 0), 0.034)) for s in (-1, 1)]
    plate([(edge, 0.055), (edge, 0.165), (0.045, 0.165), (0.045, 0.055)], 0.024, 0.046)
    for k in range(6):
        out += [(BRASS, wild.stud((s * (0.14 + 0.275 * k), -0.045, 0.11), (0, -1, 0), 0.026)) for s in (-1, 1)]
    return out


def tracery(rng):
    """덩굴처럼 말린 쇠 장식. 점은 컷신 문 그림의 왼쪽 문짝에서 잰 자리다."""
    t = Iron(rng)
    p = lambda *q: [at(x, y) for x, y in q]
    # 맨 위 띠에서 솟아 문틈 앞에서 크게 말리는 줄기
    t.scroll(p((128, 545), (150, 490), (200, 462), (262, 462), (330, 425), (400, 372), (480, 344), (562, 356), (615, 402), (632, 455), (608, 505), (560, 522), (518, 498), (508, 455), (534, 430), (562, 440), (566, 462)), 0.042, 0.018)
    t.leaf(p((390, 380), (432, 392), (468, 385), (474, 412)))
    t.leaf(p((300, 446), (350, 450), (388, 470), (398, 508)))
    t.leaf(p((618, 410), (650, 440), (668, 470)), 0.03)
    t.scroll(p((205, 455), (270, 440), (322, 385), (344, 318), (398, 280), (452, 290), (474, 318)), 0.036, 0.016, 0.030)
    t.scroll(p((420, 278), (470, 232), (540, 208), (598, 230), (618, 274), (592, 304), (562, 288), (572, 266)), 0.034, 0.016, 0.032)
    t.leaf(p((560, 210), (600, 195), (625, 150)), 0.036)
    t.leaf(p((330, 360), (300, 330), (306, 296)), 0.034)
    # 띠 끝의 갈고리
    for z, x in ((557, 470), (790, 262)):
        for s in (-1, 1):
            y = lambda d: z + s * d
            t.scroll(p((x + 22, y(18)), (x + 2, y(42)), (x - 24, y(66)), (x - 50, y(52)), (x - 42, y(36))), 0.026, 0.014, 0.027)
    # 맨 위 띠 밑으로 늘어진 갈고리와, 가운데 띠에서 올라와 만나는 줄기
    t.scroll(p((205, 572), (160, 602), (136, 640), (152, 666), (170, 650)), 0.030, 0.015, 0.028)
    t.scroll(p((212, 775), (212, 695), (236, 638), (280, 622), (312, 645), (300, 676), (274, 668)), 0.030, 0.015, 0.030)
    t.leaf(p((300, 632), (338, 622), (345, 582)), 0.032)
    # 맨 아래 띠의 끝에서 문틈까지 갔다가 되돌아 말리는 긴 줄기
    t.scroll(p((388, 1130), (440, 1104), (510, 1090), (582, 1116), (626, 1176), (622, 1236), (578, 1282), (508, 1286), (440, 1246), (376, 1198), (308, 1180), (250, 1204), (232, 1258), (260, 1308), (306, 1316), (340, 1284), (322, 1246), (290, 1250), (292, 1272)), 0.042, 0.018)
    t.scroll(p((618, 1222), (578, 1252), (530, 1240), (506, 1202), (526, 1174), (560, 1184), (560, 1210)), 0.030, 0.015, 0.032)
    t.leaf(p((545, 1096), (575, 1088), (580, 1056)), 0.032)
    t.leaf(p((430, 1236), (392, 1246), (380, 1268)), 0.030)
    # 맨 아래 띠에서 위로 솟는 두 줄기
    t.scroll(p((372, 1120), (428, 1096), (456, 1050), (432, 1010), (388, 1010), (370, 1046), (392, 1070), (408, 1050)), 0.034, 0.016, 0.032)
    t.leaf(p((454, 1052), (484, 1040), (490, 1012)), 0.032)
    t.scroll(p((232, 1112), (172, 1082), (142, 1022), (162, 976), (212, 974), (242, 1010), (226, 1046), (198, 1036)), 0.034, 0.016, 0.034)
    t.leaf(p((156, 984), (196, 958), (186, 914)), 0.036)
    t.scroll(p((205, 1112), (270, 1108), (314, 1092), (304, 1072)), 0.026, 0.014, 0.026)
    t.scroll(p((210, 1146), (152, 1170), (124, 1206), (146, 1232), (168, 1216)), 0.030, 0.015, 0.028)
    return t.items()


def ring(radius, tube, y, z, segs=40):
    t = wild.Tubes()
    t.tube([(math.sin(math.tau * k / segs) * radius, y, z + math.cos(math.tau * k / segs) * radius) for k in range(segs + 1)], [tube] * (segs + 1), 6, cap=False)
    return t.obj('ring')


def disc(radius, z, y0, y1, segs=40):
    return upright(wild.apply(wild.bevel(wild.prism([(math.cos(math.tau * k / segs) * radius, z + math.sin(math.tau * k / segs) * radius) for k in range(segs)], y0, y1), 0.012, 2, 30)))


def lock(rng):
    """문틈에 걸친 둥근 놋쇠 자물쇠. 컷신에서 열쇠를 꽂는 바로 그 구멍이다."""
    o = disc(0.262, LOCK, 0.022, 0.066)
    wild.box_uv(o, 0.8, (0.31, 0.12))
    boss = disc(0.168, LOCK, 0.060, 0.076)
    wild.box_uv(boss, 0.8, (0.31, 0.12))
    out = [(PLATE, tone(o, 0.62)), (PLATE, tone(boss, 0.95)), (BRASS, tone(ring(0.248, 0.022, -0.066, LOCK), 0.85))]
    for k in range(8):
        a = math.tau * (k + 0.5) / 8
        out.append((BRASS, wild.stud((math.sin(a) * 0.208, -0.064, LOCK + math.cos(a) * 0.208), (0, -1, 0), 0.022)))

    def hole(g, y0, y1, part):
        c = LOCK + 0.050
        pts = [(math.cos(a) * (0.064 + g), c + math.sin(a) * (0.064 + g)) for a in np.linspace(-0.95, math.pi + 0.95, 11)] + [(-0.060 - g, LOCK - 0.118 - g), (0.060 + g, LOCK - 0.118 - g)]
        ob = upright(wild.prism(pts, y0, y1))
        wild.box_uv(ob, 0.8)
        out.append((part, ob))
    hole(0.018, 0.070, 0.088, BRASS)
    hole(0.0, 0.080, 0.0905, VOID)
    for z0, z1 in ((LOCK + 0.140, LOCK + 0.266), (LOCK - 0.266, LOCK - 0.155)):      # 문틈이 자물쇠를 둘로 가른다
        out.append((VOID, upright(wild.prism([(-0.006, z0), (0.006, z0), (0.006, z1), (-0.006, z1)], 0.060, 0.092))))
    return out


def claw(v, f, x, z, slant, length, half, front, phase):
    n, m = 7, len(v)
    for i in range(n + 1):
        t = i / n
        w = half * math.sin(math.pi * min(1, t * 1.1 + 0.05)) * (0.8 + 0.35 * math.sin(t * 11 + phase)) + 0.0042
        cx, cz = x + slant * length * t + 0.008 * math.sin(t * 7 + phase), z - length * t
        v += [(cx - w, front, cz), (cx + w, front, cz)]
    f += [(m + 2 * i, m + 2 * i + 2, m + 2 * i + 3, m + 2 * i + 1) for i in range(n)]


def claws(rng):
    """손톱자국. 자물쇠 양옆은 깊게 패였고, 문 아래쪽에는 얕은 자국이 드문드문 남았다."""
    v, f = [], []
    for side in (-1, 1):
        for x, z, length in ((0.40, 2.20, 0.62), (0.49, 2.14, 0.78), (0.58, 2.17, 0.90), (0.68, 2.12, 0.82), (0.79, 2.02, 0.60), (0.36, 1.98, 0.30), (0.88, 1.88, 0.36)):
            claw(v, f, side * (x + rng.uniform(-0.012, 0.012)), z + rng.uniform(-0.03, 0.03), side * rng.uniform(0.28, 0.36), length * rng.uniform(0.92, 1.06), rng.uniform(0.010, 0.015), -FACE - 0.007, rng.uniform(0, 6))
    for x, z in ((-0.27, 1.20), (0.13, 1.14), (0.41, 1.24), (-0.08, 0.86)):      # 쇠 장식 사이의 빈 널
        slant, length = rng.gauss(0.2 if x > 0 else -0.2, 0.2), rng.uniform(0.18, 0.34)
        for k in range(rng.choice((3, 4))):
            claw(v, f, x + (k - 1.5) * 0.052, z + rng.uniform(-0.03, 0.03), slant, length * rng.uniform(0.7, 1.05), 0.0055, -FACE - 0.007, rng.uniform(0, 6))
    ob = wild.mesh_obj('claws', v, f)
    wild.box_uv(ob, 0.8)
    return [(RAW, ob)]


def leaves(width, outline, height):
    """문짝 두 장의 [(재질, 물체)]. outline = 홍예 안쪽 윤곽."""
    rng = random.Random(71)
    out = boards(rng, width, outline, height) + straps(rng, width) + tracery(rng) + lock(rng) + claws(rng)
    out.append((VOID, upright(wild.prism([(x * 0.99, z) for x, z in outline], -0.16, -0.10))))
    return out
