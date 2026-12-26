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
    gravedigger='gravedigger-20261215/concept.png',
    arken='arken-2026-12-16/reference.png',
    zombie='withered-zombie-2026-12-17-bdd01651/model.png',
    isella='isella-moves-1225/paint/d0/character.png',
)
DOWN = math.pi / 2                      # 천의 결은 아래로 흐른다
# 길: (그림, 재질, 가운데 점들, 점마다의 반지름). 결은 길을 따라간다
STROKES = [
    ('gravedigger', 'skin', [(400, 190), (300, 230), (225, 320), (170, 430)], [70, 95, 75, 50]),
    ('gravedigger', 'skin', [(890, 260), (930, 400), (975, 500), (1040, 640), (1050, 760)], [34, 40, 36, 30, 34]),
    ('gravedigger', 'skin', [(790, 960), (790, 1080), (860, 1160)], [40, 44, 40]),
    ('zombie', 'skin', [(300, 180), (285, 290), (245, 400), (200, 500), (168, 590)], [16, 17, 16, 16, 15]),
    ('zombie', 'skin', [(505, 140), (535, 270), (570, 350), (605, 470), (632, 570)], [17, 19, 18, 16, 15]),
    ('zombie', 'skin', [(170, 610), (180, 690), (160, 740)], [14, 16, 9]),
    ('zombie', 'skin', [(615, 610), (605, 700), (610, 750)], [14, 18, 10]),
    ('zombie', 'skin', [(1020, 120), (960, 300), (905, 420), (870, 570)], [17, 18, 17, 14]),
    ('zombie', 'skin', [(1220, 190), (1215, 330), (1270, 480), (1325, 590)], [18, 18, 19, 14]),
    ('zombie', 'skin', [(300, 600), (270, 760), (255, 920)], [24, 24, 18]),
    ('zombie', 'skin', [(480, 640), (455, 780), (420, 920)], [20, 20, 18]),
    ('zombie', 'skin', [(1010, 660), (970, 800), (930, 940)], [22, 20, 16]),
    ('zombie', 'skin', [(1195, 620), (1195, 760), (1185, 930)], [20, 22, 17]),
    ('zombie', 'skin', [(1100, 160), (1110, 260)], [60, 50]),
    ('arken', 'flesh', [(705, 560), (745, 680), (830, 760), (885, 860), (865, 980), (800, 1090), (745, 1190), (650, 1275), (560, 1325), (470, 1375), (395, 1400)],
     [28, 34, 32, 28, 32, 34, 32, 28, 26, 24, 22]),
    ('arken', 'flesh', [(400, 1430), (470, 1470), (600, 1490)], [16, 16, 8]),
    ('arken', 'flesh', [(430, 45), (345, 70), (300, 130), (312, 205), (370, 235)], [17, 24, 28, 28, 20]),
    ('arken', 'flesh', [(800, 395), (890, 360), (950, 300), (960, 240), (905, 225)], [34, 30, 20, 14, 8]),
    ('arken', 'boil', [(640, 205), (700, 195), (750, 215), (785, 240)], [34, 52, 50, 20]),
    ('arken', 'boil', [(620, 265), (665, 250)], [24, 26]),
    ('arken', 'boil', [(690, 1000), (700, 1045), (670, 1075)], [26, 34, 24]),
    ('gravedigger', 'band', [(420, 985), (385, 1070), (370, 1160), (385, 1235)], [52, 46, 50, 60]),
    ('gravedigger', 'wood', [(152, 575), (150, 700), (150, 800), (152, 900)], [26, 34, 30, 30]),
    ('zombie', 'rope', [(390, 390), (400, 470), (412, 585)], [10, 9, 9]),
    ('zombie', 'rope', [(985, 385), (1060, 378), (1135, 376)], [7, 7, 7]),
    ('gravedigger', 'metal', [(155, 1010), (165, 1090)], [24, 20]),
]
# 다각형: (그림, 재질, 꼭짓점). 결은 아래로 흐른다
PATCHES = [
    ('gravedigger', 'rag', [(345, 650), (420, 600), (500, 700), (520, 900), (515, 1040), (480, 930), (400, 905), (330, 880), (320, 780)]),
    ('gravedigger', 'rag', [(515, 700), (560, 720), (610, 880), (600, 1010), (560, 1090), (515, 1060)]),
    ('gravedigger', 'rag', [(610, 700), (735, 690), (820, 850), (815, 950), (700, 985), (610, 1000)]),
    ('gravedigger', 'rag', [(855, 640), (905, 690), (930, 800), (935, 930), (885, 900), (850, 850)]),
    ('isella', 'hair', [(1080, 60), (1130, 45), (1140, 110), (1150, 200), (1140, 330), (1125, 430), (1100, 330), (1065, 200), (1060, 120)]),
    ('gravedigger', 'metal', [(60, 1040), (140, 1035), (150, 1130), (100, 1150), (45, 1130)]),
    ('gravedigger', 'metal', [(185, 1040), (270, 1070), (265, 1150), (200, 1160)]),
]
# 조각에 섞이면 안 되는 자리(장식과 상처): (가운데 x, y, 반지름)
SKIP = dict(gravedigger=[(345, 130, 62), (385, 95, 40), (330, 205, 34), (375, 215, 30), (580, 825, 46), (535, 785, 42), (560, 740, 22), (765, 760, 62), (765, 690, 44), (437, 640, 30),
                         (845, 925, 40), (415, 560, 30)])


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
        ok = (l > 0.085) & (red < 0.16)
    else:
        ok = l > 0.02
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
        if kind == 'rag':               # 같은 누더기를 바랜 삼베 색으로도 쓴다
            l = (c @ LUMA)[..., None]
            pale = np.clip((l - 0.02) * 2.05, 0, 1) ** 0.86
            out.append((np.clip(pale * np.array([1.0, 0.93, 0.80]) * 0.93 + (c - l) * 0.7, 0, 1).astype(np.float32), use, grain, 'linen'))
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
