"""우리 원화에서 재질마다 붓질 조각을 떠 한 장으로 모은다: python atlas.py <작업>/atlas.f32 [--view 보기.png] [--art <art-previews 폴더>]

채널 = r g b 밝기순위 재질 결각도. 붓질 도구(brush)가 이 그림을 본보기로 삼아 모형을 칠한다.
"""
import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
from image import CLASS, LUMA, rank, read, soft, soft_in, write, write_f32

ART = os.path.join(HERE, '../../../art-previews/DiabloDefenceRemastered')
PAINTINGS = dict(
    staff='gate-knight-1226/gpt/staff/concept.png',
    bearer='gate-knight-1226/gpt/bearer/concept.png',
    lantern='gate-knight-1226/gpt/lantern/concept.png',
    arken='arken-2026-12-16/reference.png',
    isella='isella-moves-1225/paint/d0/character.png',
)
DOWN = math.pi / 2                      # 천의 결은 아래로 흐른다
# 길: (그림, 재질, 가운데 점들, 점마다의 반지름). 결은 길을 따라간다
STROKES = [
    ('staff', 'skin', [(655, 185), (645, 225)], [26, 20]),
    ('staff', 'skin', [(645, 250), (680, 320), (700, 365), (655, 435), (622, 468)], [18, 21, 22, 18, 12]),
    ('staff', 'skin', [(440, 245), (410, 310), (400, 370)], [22, 21, 16]),
    ('staff', 'skin', [(575, 350), (570, 400)], [18, 15]),
    ('staff', 'skin', [(465, 380), (500, 400)], [18, 18]),
    ('staff', 'skin', [(310, 625), (360, 620)], [20, 20]),
    ('bearer', 'skin', [(160, 268), (178, 300)], [22, 18]),
    ('bearer', 'skin', [(198, 330), (240, 415), (288, 455)], [15, 20, 18]),
    ('bearer', 'skin', [(432, 440), (425, 510)], [20, 18]),
    ('bearer', 'skin', [(368, 580), (430, 630), (490, 658)], [18, 20, 20]),
    ('bearer', 'skin', [(465, 160), (476, 195)], [15, 16]),
    ('lantern', 'skin', [(265, 350), (310, 430), (370, 500)], [14, 18, 16]),
    ('lantern', 'skin', [(512, 230), (470, 320), (455, 420)], [15, 17, 17]),
    ('lantern', 'skin', [(690, 310), (620, 360), (580, 410)], [13, 15, 13]),
    ('lantern', 'skin', [(775, 495), (700, 500), (640, 520)], [14, 16, 14]),
    ('lantern', 'skin', [(210, 515), (280, 550), (350, 575)], [14, 17, 14]),
    ('lantern', 'skin', [(220, 302), (250, 318)], [20, 20]),
    ('staff', 'flesh', [(735, 780), (745, 850), (700, 905), (620, 910), (545, 930), (512, 985), (535, 1050), (580, 1130), (608, 1210), (585, 1270), (530, 1298)],
     [26, 36, 34, 30, 30, 22, 25, 25, 23, 18, 12]),
    ('bearer', 'flesh', [(712, 840), (740, 900), (785, 950), (830, 915), (850, 850), (866, 775)], [24, 32, 26, 22, 17, 11]),
    ('lantern', 'flesh', [(680, 830), (672, 900), (692, 1000), (730, 1100), (770, 1200), (790, 1300), (760, 1360)], [32, 30, 28, 28, 32, 30, 24]),
    ('lantern', 'flesh', [(535, 690), (525, 760)], [9, 9]),
    ('lantern', 'flesh', [(572, 700), (577, 800)], [9, 7]),
    ('arken', 'boil', [(640, 205), (700, 195), (750, 215), (785, 240)], [34, 52, 50, 20]),
    ('arken', 'boil', [(620, 265), (665, 250)], [24, 26]),
    ('arken', 'boil', [(690, 1000), (700, 1045), (670, 1075)], [26, 34, 24]),
    ('staff', 'band', [(650, 1280), (645, 1320), (655, 1380), (682, 1440)], [28, 27, 30, 28]),
    ('bearer', 'band', [(397, 1240), (385, 1310), (375, 1380)], [32, 30, 28]),
    ('bearer', 'band', [(578, 1240), (562, 1300), (555, 1345)], [25, 24, 24]),
    ('bearer', 'band', [(375, 1420), (415, 1452)], [26, 22]),
    ('lantern', 'band', [(555, 1312), (540, 1360), (542, 1410)], [25, 22, 22]),
    ('staff', 'wood', [(330, 255), (345, 330), (347, 378)], [22, 18, 14]),
    ('staff', 'wood', [(347, 470), (346, 570)], [14, 14]),
    ('staff', 'wood', [(346, 690), (346, 900), (345, 1100), (345, 1300), (346, 1430)], [14, 14, 14, 14, 12]),
    ('bearer', 'wood', [(412, 640), (412, 760), (408, 830)], [13, 13, 13]),
    ('bearer', 'wood', [(397, 920), (375, 1000), (355, 1120), (335, 1220), (326, 1320), (316, 1440)], [13, 14, 15, 14, 13, 12]),
    ('lantern', 'wood', [(402, 880), (402, 1100), (402, 1300), (402, 1450)], [11, 11, 11, 11]),
    ('staff', 'rope', [(420, 850), (475, 878), (530, 888)], [9, 10, 8]),
    ('staff', 'rope', [(322, 425), (372, 425)], [20, 20]),
    ('bearer', 'rope', [(442, 692), (500, 740), (560, 790), (585, 815)], [9, 10, 10, 9]),
    ('bearer', 'rope', [(432, 802), (500, 765), (570, 720), (625, 660)], [9, 10, 10, 9]),
    ('bearer', 'rope', [(466, 930), (466, 1000), (490, 1080), (500, 1130)], [9, 9, 9, 9]),
    ('lantern', 'rope', [(430, 897), (540, 888)], [9, 8]),
    ('lantern', 'rope', [(382, 610), (418, 610)], [17, 17]),
    ('lantern', 'metal', [(420, 630), (478, 630)], [11, 11]),
    ('lantern', 'bronze', [(465, 1002), (465, 1036)], [12, 18]),
    ('lantern', 'metal', [(428, 716), (470, 716)], [7, 7]),
    ('bearer', 'wax', [(553, 215), (553, 270)], [13, 13]),
    ('bearer', 'wax', [(493, 258), (493, 276)], [11, 11]),
    ('bearer', 'wax', [(437, 262), (437, 277)], [11, 11]),
    ('bearer', 'wax', [(535, 290), (532, 350), (528, 405)], [11, 9, 5]),
    ('bearer', 'wax', [(491, 286), (491, 335)], [7, 4]),
]
# 다각형: (그림, 재질, 꼭짓점). 결은 아래로 흐른다
PATCHES = [
    ('staff', 'rag', [(255, 700), (300, 690), (270, 800), (250, 900), (205, 990), (165, 1070), (150, 1000), (170, 850), (195, 740)]),
    ('staff', 'rag', [(420, 455), (470, 445), (560, 425), (598, 470), (590, 520), (500, 530), (430, 560), (400, 520)]),
    ('staff', 'rag', [(400, 690), (480, 680), (600, 655), (640, 700), (600, 740), (540, 765), (440, 770), (390, 730)]),
    ('staff', 'rag', [(620, 610), (700, 600), (770, 660), (740, 695), (660, 705), (600, 640)]),
    ('bearer', 'rag', [(205, 790), (330, 700), (390, 760), (340, 825), (270, 850), (230, 900), (200, 880)]),
    ('bearer', 'rag', [(500, 530), (570, 515), (615, 560), (560, 590), (520, 615), (480, 600), (470, 560)]),
    ('bearer', 'rag', [(230, 900), (265, 885), (285, 960), (260, 1050), (235, 1055), (225, 980)]),
    ('bearer', 'rag', [(650, 685), (718, 695), (735, 785), (660, 785), (630, 740)]),
    ('lantern', 'rag', [(470, 480), (530, 415), (590, 450), (618, 545), (570, 545), (480, 575), (460, 520)]),
    ('lantern', 'rag', [(240, 705), (330, 640), (380, 640), (380, 690), (330, 740), (250, 760), (210, 780)]),
    ('lantern', 'rag', [(170, 835), (245, 810), (255, 900), (240, 1000), (205, 1045), (170, 1000), (135, 990)]),
    ('lantern', 'rag', [(640, 655), (718, 695), (735, 785), (650, 780), (620, 720)]),
    ('staff', 'linen', [(430, 812), (640, 785), (650, 840), (530, 865), (440, 845)]),
    ('staff', 'linen', [(390, 905), (465, 900), (465, 1060), (455, 1140), (390, 1135), (385, 1000)]),
    ('staff', 'linen', [(590, 975), (690, 965), (712, 1080), (695, 1125), (640, 1080), (600, 1080)]),
    ('bearer', 'linen', [(530, 925), (575, 905), (645, 1050), (590, 1070), (600, 1155), (560, 1195), (530, 1100)]),
    ('bearer', 'linen', [(412, 965), (452, 965), (452, 1120), (440, 1185), (400, 1195), (385, 1100)]),
    ('lantern', 'linen', [(530, 950), (580, 955), (608, 990), (590, 1040), (635, 1130), (560, 1110), (530, 1060)]),
    ('lantern', 'linen', [(430, 1250), (520, 1165), (600, 1145), (635, 1200), (560, 1215), (480, 1285), (440, 1310)]),
    ('lantern', 'linen', [(272, 820), (340, 785), (365, 850), (335, 900), (320, 970), (290, 940), (272, 880)]),
    ('lantern', 'linen', [(302, 1100), (380, 1065), (380, 1195), (340, 1225), (300, 1180)]),
    ('bearer', 'wood', [(392, 302), (452, 298), (430, 390), (410, 420), (400, 500), (335, 515), (345, 430)]),
    ('bearer', 'wood', [(455, 370), (515, 370), (520, 455), (470, 495), (450, 430)]),
    ('bearer', 'wood', [(556, 330), (573, 330), (600, 440), (600, 495), (560, 475)]),
    ('bearer', 'wood', [(330, 485), (380, 472), (360, 555), (310, 600), (292, 615), (302, 540)]),
    ('isella', 'hair', [(1080, 60), (1130, 45), (1140, 110), (1150, 200), (1140, 330), (1125, 430), (1100, 330), (1065, 200), (1060, 120)]),
]
# 조각에 섞이면 안 되는 자리(장식과 상처): (가운데 x, y, 반지름)
SKIP = dict(staff=[(500, 487, 26)], lantern=[(548, 440, 22), (573, 485, 12), (330, 682, 46), (688, 750, 18), (606, 1085, 44)])


def inside(pts, w, h):
    y, x = np.mgrid[0:h, 0:w]
    m = np.zeros((h, w), bool)
    for (x0, y0), (x1, y1) in zip(pts, pts[1:] + pts[:1]):
        if y0 != y1:
            m ^= ((y0 > y) != (y1 > y)) & (x < (x1 - x0) * (y - y0) / (y1 - y0) + x0)
    return m


def along(pts, radii, w, h):
    """굵기가 변하는 길. → (안쪽, 길 방향의 결 각도)"""
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    best = np.full((h, w), 9.0, np.float32)
    grain = np.zeros((h, w), np.float32)
    P = np.array(pts, float)
    n = len(P)
    line, girth = [], []
    for k in np.linspace(0, n - 1, (n - 1) * 14 + 1):
        i = min(int(k), n - 2)
        u = k - i
        a, b, c, d = P[max(i - 1, 0)], P[i], P[i + 1], P[min(i + 2, n - 1)]
        line.append(0.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u ** 3))
        girth.append(radii[i] * (1 - u) + radii[i + 1] * u)
    line = np.array(line)
    for q, r, t in zip(line, girth, np.gradient(line, axis=0)):
        x0, x1 = int(max(0, q[0] - r - 1)), int(min(w, q[0] + r + 2))
        y0, y1 = int(max(0, q[1] - r - 1)), int(min(h, q[1] + r + 2))
        d = np.hypot(x[y0:y1, x0:x1] - q[0], y[y0:y1, x0:x1] - q[1]) / r
        near = d < best[y0:y1, x0:x1]
        best[y0:y1, x0:x1][near] = d[near]
        grain[y0:y1, x0:x1][near] = math.atan2(t[1], t[0])
    return best < 1, grain


def worthy(c, kind):
    """너무 어두운 먹선이나 다른 재질의 색이 섞인 자리를 뺀다."""
    l, red = soft(c @ LUMA, 1), soft(c[..., 0] - c[..., 1], 1)
    if kind in ('flesh', 'boil'):
        ok = (l > 0.10) & (red > 0.045)
    elif kind in ('skin', 'rope', 'hair'):
        ok = l > 0.125
    elif kind == 'wood':
        ok = (l > 0.085) & (red < 0.25)
    else:
        ok = l > 0.065
    return soft(ok.astype(np.float32), 2) > 0.6


def crops(art):
    """→ [(색, 쓸 자리, 결, 재질)]"""
    pictures = {k: read(os.path.join(art, p))[..., :3] for k, p in PAINTINGS.items()}
    out = []
    for name, kind, pts, radii in [*STROKES, *((*p, None) for p in PATCHES)]:
        a = pictures[name]
        h, w = a.shape[:2]
        m = 26 + (max(radii) if radii else 0)
        xs, ys = [p[0] for p in pts], [p[1] for p in pts]
        x0, x1 = int(max(0, min(xs) - m)), int(min(w, max(xs) + m))
        y0, y1 = int(max(0, min(ys) - m)), int(min(h, max(ys) + m))
        c = a[y0:y1, x0:x1].copy()
        local = [(x - x0, y - y0) for x, y in pts]
        if radii:
            use, grain = along(local, radii, x1 - x0, y1 - y0)
        else:
            use = inside(local, x1 - x0, y1 - y0)
            grain = np.full(use.shape, DOWN, np.float32)
        yy, xx = np.mgrid[y0:y1, x0:x1]
        for nx, ny, nr in SKIP.get(name, []):
            use &= (xx - nx) ** 2 + (yy - ny) ** 2 > nr * nr
        use = use & worthy(c, kind)
        out.append((c, use, grain, kind))
    return out


def pack(rows, width=2048):
    x = y = shelf = 0
    places = []
    for k in sorted(range(len(rows)), key=lambda k: -rows[k][0].shape[0]):
        h, w = rows[k][0].shape[:2]
        if x + w > width:
            x, y, shelf = 0, y + shelf, 0
        places.append((k, x, y))
        x += w
        shelf = max(shelf, h)
    height = (y + shelf + 15) // 16 * 16
    sheet = np.zeros((height, width, 6), np.float32)
    light = np.zeros((height, width), np.float32)
    for k, x, y in places:
        c, use, grain, kind = rows[k]
        h, w = use.shape
        s = sheet[y:y + h, x:x + w]
        s[..., :3], s[..., 4], s[..., 5] = c, np.where(use, CLASS[kind], 0), grain
        light[y:y + h, x:x + w] = soft_in(c @ LUMA, use, 3 if kind in ('flesh', 'skin', 'boil') else 4)
    for name, v in CLASS.items():
        m = sheet[..., 4] == v
        if m.any():
            sheet[..., 3][m] = rank(light, m)[m]
            print(name, int(m.sum()))
    return sheet


if __name__ == '__main__':
    A = sys.argv[1:]
    option = lambda n, other=None: A[A.index(n) + 1] if n in A else other
    sheet = pack(crops(option('--art', ART)))
    os.makedirs(os.path.dirname(os.path.abspath(A[0])), exist_ok=True)
    write_f32(A[0], sheet)
    if '--view' in A:
        write(option('--view'), sheet[..., :3] * np.where(sheet[..., 4:5] > 0, 1, 0.25))
