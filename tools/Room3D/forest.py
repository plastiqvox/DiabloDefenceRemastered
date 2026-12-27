"""숲길: 관에서 눈을 떠 별무덤의 성문까지 걸어가는 길 한 장(story.md 4절).

blender -b --factory-startup --python-exit-code 1 -P tools/Room3D/forest.py -- <CC0 자산 폴더> [--water | --map]

--water 는 고인 물의 그림(water.png)만 다시 뽑는다. 방 메시는 이미 있는 것을 읽는다.
--map 은 막힌 칸과 자리(Data/maps/forest_road.json)만 다시 쓴다. 방은 굽지 않는다.
자산 폴더에는 Poly Haven(CC0)의 tex/<이름>/diff.jpg·nor.jpg 와 model/<이름>/<이름>.gltf 를 둔다. 쓰는 이름은 아래 tex·scan 호출에 있다.

화면 아래(y −)에서 위(y +)로: 관 빈터 A, 움푹 파인 숲길과 버려진 수레, 순례자 쉼터 B, 무너진 길가 사당 C, 초와 짐이 늘어선 오르막, 성문 앞 공터 D 와 성문.
걷는 바닥은 모두 평평하다. 높낮이는 걷지 못하는 둔덕과 물건으로만 준다. 카메라는 남쪽 위에서 보므로 길 북쪽 둔덕만 가파르게 세운다.
"""
import math
import os
import random
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import heap
import remains
import roompack
import wild
from thicket import GREEN, STRAW, bramble, fern, tuft
from wild import Matrix, Vector, bpy, noise, smooth

SRC = sys.argv[sys.argv.index('--') + 1]
MODEL = os.path.join(SRC, 'model')
NAME = 'forest_road'
OUT = os.path.join(wild.OWN, 'r3d', NAME)
MOON = (-0.55, 0.42, 0.72)

S = wild.Scene(36, 41)
R = S.rng
Q = random.Random(77)       # 숲을 채우는 것들의 씨앗. 사당과 성문의 돌이 달라지지 않게 따로 둔다


def tex(name, model=None):
    return wild.tex(SRC, name, model)


def own(name):
    return f'own/r3d/tex/{name}/diff.png', f'own/r3d/tex/{name}/nor.png'


def mat(name, pair, **kw):
    S.mat(name, diff=pair[0], nor=pair[1], **kw)


leaf_d, leaf_n = tex('dry_decay_leaves')
soil_d, soil_n = tex('forest_ground_04')
bark = tex('bark_willow_02')
planks = 'r3d/tex/dark_wooden_planks/diff.jpg', 'r3d/tex/dark_wooden_planks/nor.jpg'
rust = 'r3d/tex/rusty_metal_04/diff.jpg', 'r3d/tex/rusty_metal_04/nor.jpg'
cliff = tex('rock_face_03')
S.mat('wild_ground', diff=leaf_d + '|' + soil_d, nor=leaf_n + '|' + soil_n, color=(0.74, 0.71, 0.68), sat=0.36, rough=0.74)
mat('wild_trunk', bark, color=(0.62, 0.60, 0.60), sat=0.55, rough=0.70)
mat('wild_bough', bark, color=(0.50, 0.48, 0.48), sat=0.5, rough=0.78)
S.mat('wild_leaf', diff=leaf_d, nor='', color=(1.00, 0.88, 0.74), sat=0.50, rough=0.64)
mat('wild_wood', planks, color=(1.02, 0.94, 0.90), sat=0.62, rough=0.66)
mat('wild_iron', rust, color=(0.62, 0.55, 0.52), sat=0.7, rough=0.42)
S.mat('wild_cloth', diff='r3d/tex/monastery_stone_floor/diff.jpg', nor='', color=(0.62, 0.52, 0.47), sat=0.5, rough=0.85)
mat('wild_husk', own('bone_pile'), color=(0.84, 0.70, 0.58), sat=0.60, rough=0.60)      # 말라붙은 시체(remains.py)
mat('wild_skull', own('bone_pile'), color=(0.98, 0.90, 0.79), sat=0.45, rough=0.62)
mat('wild_shroud', own('burial_shroud'), color=(0.66, 0.64, 0.63), sat=0.22, rough=0.86)
mat('wild_rag', own('burial_shroud'), color=(0.50, 0.42, 0.36), sat=0.32, rough=0.80)      # 흙물이 든 수의
S.mat('wild_feather', color=(0.030, 0.030, 0.038), rough=0.45)
S.mat('wild_scratch', color=(0.36, 0.29, 0.23), rough=0.85)
mat('wild_rock', tex('rock_moss_set_02', 'rock_moss_set_02'), color=(0.72, 0.74, 0.76), sat=0.7, rough=0.66)
mat('wild_log', tex('dead_tree_trunk_02', 'dead_tree_trunk_02'), color=(0.62, 0.60, 0.60), sat=0.6, rough=0.7)
for k in (1, 2):
    mat(f'wild_stump{k}', tex(f'tree_stump_0{k}', f'tree_stump_0{k}'), color=(0.60, 0.58, 0.60), sat=0.45, rough=0.72)
mat('wild_stick', tex('dry_branches_medium_01', 'dry_branches_medium_01'), color=(0.66, 0.62, 0.60), sat=0.6, rough=0.75)
moss = tex('forest_leaves_02')
S.mat('wild_fern', diff=moss[0], nor='', color=(0.74, 0.72, 0.64), sat=0.46, rough=0.74)     # 고사리와 마른 풀. 질감의 이끼·낙엽 자리에서 색을 딴다
mat('wild_face1', moss, color=(0.46, 0.47, 0.42), sat=0.42, rough=0.82)     # 이끼 방석. 이 이름은 높이 지도에서 빠져 둘레에 그림자를 지우지 않는다
mat('wild_lantern', tex('wooden_lantern_01', 'wooden_lantern_01'), color=(0.80, 0.74, 0.70), sat=0.8, rough=0.5)
mat('wild_bank', tex('root_cluster_01', 'root_cluster_01'), color=(0.50, 0.50, 0.54), sat=0.42, rough=0.75)
mat('wild_crate', tex('wooden_crate_01', 'wooden_crate_01'), color=(0.52, 0.48, 0.46), sat=0.55, rough=0.62)
mat('wild_statue', tex('gothic_statue', 'gothic_statue'), color=(0.62, 0.63, 0.66), sat=0.35, rough=0.55)
mat('wild_stone', cliff, color=(0.58, 0.58, 0.61), sat=0.18, rough=0.58)
mat('wild_stone_old', tex('mossy_rock'), color=(0.60, 0.60, 0.63), sat=0.30, rough=0.62)
mat('wild_door', own('forest_gate'), color=(1.51, 1.48, 1.47), sat=0.99, rough=0.54)
gate_arch = ('own/r3d/tex/forest_gate/arch_diff.png', 'own/r3d/tex/forest_gate/arch_nor.png')
mat('wild_gate_arch', gate_arch, color=(0.56, 0.57, 0.61), sat=0.34, rough=0.65)
mat('wild_gate_strap', rust, color=(0.74, 0.74, 0.75), sat=0.39, rough=0.38)
S.mat('wild_gate_brass', diff=rust[0], color=(1.49, 1.32, 1.03), sat=0.18, rough=0.34)
S.mat('wild_gate_scratch', diff=rust[0], color=(1.14, 0.89, 0.75), sat=0.22, rough=0.85)
mat('wild_oldwood', planks, color=(0.84, 0.82, 0.80), sat=0.38, rough=0.70)     # 오래 삭은 관(heap.py)
mat('wild_newwood', planks, color=(1.24, 1.10, 0.98), sat=0.46, rough=0.66)     # 무덤지기가 새로 짠 관
mat('wild_canvas', own('burial_shroud'), color=(0.40, 0.32, 0.27), sat=0.55, rough=0.85)
mat('wild_robe', own('burial_shroud'), color=(0.40, 0.355, 0.345), sat=0.40, rough=0.88)
mat('wild_wax', own('candle_wax'), color=(0.92, 0.84, 0.72), sat=0.6, rough=0.5)
S.mat('wild_void', color=(0.004, 0.004, 0.006), rough=0.95)
S.mat('wild_carve', color=(0.045, 0.045, 0.050), rough=0.95)     # 비석에 새긴 글의 홈
S.mat('wild_char', diff=bark[0], nor=bark[1], color=(0.085, 0.080, 0.080), sat=0.3, rough=0.80)
S.mat('glow_ember', color=(3.2, 0.62, 0.07))

# ── 길의 모양 ─────────────────────────────────────────────────────

A = (-6.0, -31.0)        # 눈을 뜨는 빈터. 아래의 관·구덩이 자리는 이 점에서 잰 값이다
B = (7.0, -9.0)          # 순례자 쉼터
C = (-7.0, 6.5)          # 길가 사당
D = (1.5, 26.6)          # 성문 앞 공터
GATE = (1.5, 36.9)
# 둥근 빈터와 길가의 움푹한 자리(수레 둘, 돌무더기): 가운데, 반지름, 가장자리 굴곡의 위상
ROUND = ((*B, 5.7, 1.3), (*C, 6.6, 4.4), (*D, 10.0, 2.2), (6.3, -17.0, 1.9, 0.4), (1.6, -2.1, 1.7, 2.9), (-2.6, 13.3, 1.5, 5.0))
WAY = [(A[0] - 1.6, A[1] + 1.3), (A[0] - 0.6, A[1] + 2.9), (A[0] + 2.6, A[1] + 3.0), (A[0] + 5.0, A[1] + 4.6), (A[0] + 8.6, A[1] + 7.5),
       (6.6, -20.6), (10.0, -17.4), (10.6, -14.2), (8.6, -10.6), (4.6, -7.4), (0.4, -4.2), (-3.6, -1.4), (-6.6, 2.4), (-6.2, 6.8), (-3.8, 10.6), (0.4, 13.0), (4.2, 15.0),
       (5.0, 18.6), (2.6, 24.0), (1.5, 29.5), (1.5, 34.7)]


def spline(pts, step=0.4):
    out = []
    p = [Vector(q) for q in pts]
    p = [p[0] * 2 - p[1]] + p + [p[-1] * 2 - p[-2]]
    for i in range(1, len(p) - 2):
        a, b, c, d = p[i - 1:i + 3]
        n = max(2, int((c - b).length / step))
        for k in range(n):
            t = k / n
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out + [p[-2]]


LINE = spline(WAY)
LANE = np.array([tuple(p) for p in LINE], dtype=np.float32)


def road_np(x, y):
    """길 가운데 줄까지의 거리. 가는 쪽을 보고 왼쪽이 양수다."""
    best, side = np.full(x.shape, 99.0, dtype=np.float32), np.ones(x.shape, dtype=np.float32)
    for a, b in zip(LANE, LANE[1:]):
        d = b - a
        u, v = x - a[0], y - a[1]
        t = np.clip((u * d[0] + v * d[1]) / max(1e-9, float(d @ d)), 0, 1)
        r = np.hypot(u - d[0] * t, v - d[1] * t)
        near = r < best
        best = np.where(near, r, best)
        side = np.where(near, np.where(d[0] * v - d[1] * u >= 0, 1, -1), side)
    return best, side


def edge_np(x, y, road):
    """걷는 자리의 가장자리까지의 거리(안이 음수)."""
    u, v = x - A[0], y - A[1]
    a = np.arctan2(v, u)
    d = np.hypot(u / 1.04, v) - (8.3 + 0.55 * np.sin(a * 3 + 0.7) + 0.38 * np.sin(a * 5 + 2.1) + 0.22 * np.sin(a * 9))
    # 관 빈터의 위쪽과 옆은 숲이 관 사이까지 밀고 들어와 있다
    d += np.clip(np.sin(a) + 0.35, 0, 1) * (0.9 + 0.75 * np.sin(a * 6 + 0.6))
    for cx, cy, r, ph in ROUND:
        a = np.arctan2(y - cy, x - cx)
        wob = 0.34 * np.sin(a * 3 + ph) + 0.26 * np.sin(a * 5 + ph * 2.1) + 0.15 * np.sin(a * 9 + ph * 3)
        gap = np.hypot(x - cx, y - cy) - (r + wob * min(1, r / 5))
        if (cx, cy) == D:
            # 성문 앞 공터의 아래쪽은 줄기와 둔덕이 막아 오르막이 숲 사이로 난 길로 읽힌다
            k = np.clip((-np.sin(a) - 0.34) / 0.45, 0, 1)
            gap += 2.7 * k * k * (3 - 2 * k)
        d = np.minimum(d, gap)
    wide = 1.75 + 0.45 * np.clip((y - 8) / 8, 0, 1) + 0.24 * np.sin(x * 0.9 + y * 0.6) + 0.15 * np.sin(y * 1.9 - x * 0.7)
    return np.minimum(d, road - wide)


GX, GY, GS = -38.0, -62.0, 0.1
_x, _y = np.meshgrid(np.arange(GX, 38.01, GS, dtype=np.float32), np.arange(GY, 56.01, GS, dtype=np.float32))
ROAD, SIDE = road_np(_x, _y)
EDGE = edge_np(_x, _y, ROAD)
_g = np.gradient(EDGE[::4, ::4], GS * 4)
NORTH = np.repeat(np.repeat(wild.gauss(np.clip(_g[0], -1, 1), 1.5), 4, 0), 4, 1)[:EDGE.shape[0], :EDGE.shape[1]]   # 바깥이 화면 위쪽일수록 1


def sample(grid, x, y):
    u, v = (x - GX) / GS, (y - GY) / GS
    i, j = min(max(int(u), 0), grid.shape[1] - 2), min(max(int(v), 0), grid.shape[0] - 2)
    u, v = min(1.0, max(0.0, u - i)), min(1.0, max(0.0, v - j))
    return float((grid[j, i] * (1 - u) + grid[j, i + 1] * u) * (1 - v) + (grid[j + 1, i] * (1 - u) + grid[j + 1, i + 1] * u) * v)


def edge(x, y):
    return sample(EDGE, x, y)


def road(x, y):
    return sample(ROAD, x, y)


ACROSS = ROAD * SIDE


def across(x, y):
    """길 가운데 줄을 가로지른 자리(가는 쪽을 보고 왼쪽이 양수). 줄 위에서 끊기지 않게 부호째 보간한다."""
    return sample(ACROSS, x, y)


# 물이 고인 움푹한 자리: 가운데, 기울기, 긴 반지름, 짧은 반지름, 깊이
POOLS = [(-1.6, -27.0, 0.45, 1.05, 0.48, 0.085), (3.0, -23.3, 0.75, 1.25, 0.42, 0.095), (9.1, -18.6, 0.90, 0.95, 0.40, 0.090), (10.3, -13.0, 1.95, 1.15, 0.44, 0.095),
         (4.9, -8.2, 2.60, 0.85, 0.40, 0.075), (-1.5, -2.9, 2.55, 1.30, 0.46, 0.100), (-5.5, 0.6, 2.20, 0.85, 0.42, 0.085), (-9.9, 5.4, 0.60, 0.95, 0.50, 0.075),
         (-4.9, 9.4, 0.95, 0.95, 0.40, 0.080), (-0.9, 12.4, 0.50, 1.15, 0.44, 0.095), (4.7, 16.7, 1.40, 1.20, 0.42, 0.095), (3.9, 21.2, 2.00, 1.05, 0.48, 0.085), (-3.9, 26.9, 0.30, 0.95, 0.46, 0.070)]
WATER = -0.046       # 고인 물의 높이(눌러 담기 전)
# 게임은 높이 0.03 안쪽을 바닥으로 본다(RoomMesh.fx WildDepthPS). 걷는 자리가 그 선을 넘나들면 등고선마다 까만 톱니가 지므로,
# 걷는 자리의 요철은 이만큼 눌러 담고 명암은 누르기 전 모양의 법선으로 낸다
PRESS = 0.22


def press(z):
    return 0.026 * math.tanh(z * PRESS / 0.026)


def pool(x, y):
    """(가장 가까운 웅덩이까지의 타원 거리(1 = 물가), 깊이)."""
    best, deep = 9.0, 0.0
    for px, py, a, rx, ry, h in POOLS:
        u, v = x - px, y - py
        if abs(u) + abs(v) < 4:
            c, s = math.cos(a), math.sin(a)
            d = math.hypot((u * c + v * s) / rx, (-u * s + v * c) / ry) + 0.30 * noise.noise(Vector((x * 1.7, y * 1.7, 61)))
            if d < best:
                best, deep = d, h
    return best, deep


# 구덩이: 가운데, 기울기, 반폭, 반길이, 깊이. 무덤지기가 새로 판 자리다.
# 첫째는 빈터 한가운데에 있던 것으로 이제 파지 않는다(사용자 2026-12-26). 빼면 뒤따르는 배치의 난수가 밀려 숲 전체가 바뀌므로 자리만 비워 둔다
PITS = [(A[0] + 0.35, A[1] + 0.55, 0.50, 0.62, 1.18, 1.25),
        (-8.1, 23.6, 0.22, 0.60, 1.20, 1.45), (-7.9, 28.0, -0.16, 0.60, 1.20, 1.45), (-5.6, 32.6, -0.85, 0.60, 1.20, 1.35),
        (11.4, 23.0, -0.30, 0.60, 1.20, 1.45), (11.0, 28.4, 0.30, 0.60, 1.20, 1.45)]
# 파낸 흙더미: 자리, 반지름, 높이
MOUNDS = [(-10.1, 24.4, 1.25, 0.80), (-10.0, 28.7, 1.35, 0.95), (-7.3, 34.0, 1.15, 0.75), (13.4, 23.9, 1.30, 0.85), (13.0, 29.4, 1.30, 0.90)]


def pit_local(p, x, y):
    c, s = math.cos(p[2]), math.sin(p[2])
    dx, dy = x - p[0], y - p[1]
    return dx * c + dy * s, -dx * s + dy * c      # (짧은 쪽, 긴 쪽)


def pit_gap(x, y, pits=PITS):
    """가장 가까운 구덩이 벽까지의 거리(안이 음수). 실제로 파인 것만 볼 때는 PITS[1:] 을 준다."""
    best = 99.0
    for p in pits:
        if abs(x - p[0]) + abs(y - p[1]) < 6:
            u, v = pit_local(p, x, y)
            best = min(best, max(abs(u) - p[3], abs(v) - p[4]))
    return best


def relief(x, y):
    """(누르기 전 높이, 흙이 드러난 정도, 젖은 정도)."""
    e = edge(x, y)
    far = smooth(0.0, 6.0, e)
    n1 = noise.noise(Vector((x * 0.23, y * 0.23, 3.1)))
    n2 = noise.noise(Vector((x * 0.9, y * 0.9, 8.3)))
    z = 0.012 * n2 + (0.42 * n1 + 0.30 + 0.10 * n2) * far
    # 흙이 드러난 자리는 넓게 번지며 사라진다
    soil = 0.92 * smooth(-0.05, 0.95, noise.noise(Vector((x * 0.34 + 11, y * 0.34, 0.4))) + 0.45 * noise.noise(Vector((x * 1.3, y * 1.3, 5))) + 0.06)
    soil *= 1 - 0.7 * far
    wet = 0.0
    away = smooth(9.5, 13.5, math.hypot(x - A[0], y - A[1]))
    if e > 0 and away > 0:
        # 둔덕: 길 북쪽은 흙벽으로 서고, 남쪽은 길을 가리지 않게 완만하다
        high = (1.10 + 0.75 * noise.noise(Vector((x * 0.29, y * 0.29, 12))) + 0.14 * n2) * (1 - 0.60 * smooth(15, 20, y))
        k = smooth(-0.10, 0.55, sample(NORTH, x, y))
        easy = 0.62 * smooth(0.3, 5.0, e)
        rag = 0.30 * noise.noise(Vector((x * 1.4, y * 1.4, 21)))
        steep = smooth(0.12, 1.25, e + rag) + 0.22 * smooth(1.2, 4.5, e)
        z += away * high * (easy + (steep - easy) * k)
        face = smooth(0.05, 0.35, e + rag) * (1 - smooth(1.0, 1.7, e + rag)) * k * away
        z += 0.10 * face * noise.noise(Vector((x * 2.6, y * 2.6, 4)))
        soil = max(soil, 0.95 * face)
    off = road(x, y)
    if off < 2.6:
        # 사람과 수레가 다져 놓은 길. 성문 앞 포석이 깔린 데서는 요철이 잦아든다
        lane = smooth(3.0, 7.0, math.hypot(x - A[0], y - A[1]))
        bump = lane * (1 - 0.80 * smooth(23.5, 27.0, y)) * (1 - smooth(1.5, 2.3, off))
        n3 = noise.noise(Vector((x * 2.3, y * 2.3, 14)))
        s = across(x, y)
        soil = max(soil, (1 - smooth(0.45, 2.1, off + 0.55 * n2 + 0.30 * n3)) * lane * 0.96)
        # 발에 다져진 골과 발자국
        z += bump * (0.026 * noise.noise(Vector((x * 1.5, y * 1.5, 71))) + 0.022 * noise.noise(Vector((x * 3.4, y * 3.4, 73))) - 0.026 * math.exp(-(s / 0.26) ** 2))
        # 길가로 밀려난 흙
        z += bump * 0.060 * math.exp(-((off - 1.28 - 0.28 * n2) / 0.24) ** 2) * (0.75 + n3)
        # 두 번 지나간 수레의 바큇자국. 군데군데 뭉개져 끊긴다
        for shift, deep, key in ((0.0, 0.088, 40), (0.36, 0.050, 47)):
            keep = smooth(-0.42, 0.05, noise.noise(Vector((x * 0.42, y * 0.42, key))) + 0.10)
            line = shift + 0.11 * noise.noise(Vector((x * 0.55, y * 0.55, key + 3)))
            for w in (-0.47, 0.47):
                d = s - line - w
                g = math.exp(-(d / 0.115) ** 2) * keep * bump
                z += -deep * g + 0.34 * deep * math.exp(-((abs(d) - 0.25) / 0.085) ** 2) * keep * bump
                soil = max(soil, 0.97 * g)
                wet = max(wet, 0.75 * g * smooth(-0.1, 0.4, noise.noise(Vector((x * 0.3, y * 0.3, 52)))))
        # 바큇자국 사이에는 낙엽이 조금 남는다
        soil *= 1 - 0.30 * math.exp(-((s - 0.02) / 0.15) ** 2) * smooth(-0.1, 0.4, noise.noise(Vector((x * 0.8, y * 0.8, 58)))) * lane
    d, deep = pool(x, y)
    if d < 2.4:
        z -= deep * (1 - smooth(0.35, 1.25, d))
        soil = max(soil, 1 - smooth(1.0, 2.0, d))
        wet = max(wet, 1 - smooth(0.9, 2.2, d))
    for p in PITS[1:]:
        if abs(x - p[0]) + abs(y - p[1]) > 5.5:
            continue
        u, v = pit_local(p, x, y)
        rag = 0.10 * noise.noise(Vector((x * 2.1, y * 2.1, 1.7))) + 0.05 * noise.noise(Vector((x * 5, y * 5, 9)))
        d = max(abs(u) - p[3], abs(v) - p[4]) + rag * 0.45
        if d >= 1.6:
            continue
        rim = math.exp(-((d - 0.22) / 0.20) ** 2)
        z += 0.085 * rim * (0.7 + 0.8 * n2)
        z -= p[5] * (1 - smooth(-0.30, 0.03, d)) + (z if d < 0 else 0)
        soil = max(soil, 1 - smooth(0.25, 1.25, d + 0.35 * n2))
    for mx, my, r, h in MOUNDS:
        d = math.hypot((x - mx) / 1.15, y - my) / r
        if d < 1.5:
            lump = 0.16 * noise.noise(Vector((x * 1.7, y * 1.7, 31))) + 0.07 * noise.noise(Vector((x * 4.6, y * 4.6, 33)))
            z = max(z, h * (1 - smooth(0.0, 1.05, d + lump)) + 0.05 * noise.noise(Vector((x * 6, y * 6, 35))) * (1 - smooth(0.8, 1.3, d)))
            soil = max(soil, 1 - smooth(0.95, 1.35, d + lump))
    # 경계에서는 낱잎 크기로 성겨진다
    soil += 1.5 * soil * (1 - soil) * (0.75 * noise.noise(Vector((x * 2.7, y * 2.7, 81))) + 0.75 * noise.noise(Vector((x * 5.9, y * 5.9, 83))))
    return z, min(1.0, max(0.0, soil)), wet


def ground(x, y):
    """(높이, 흙이 드러난 정도, 젖은 정도, 누르기 전 높이)."""
    z, soil, wet = relief(x, y)
    flat = (1 - smooth(-0.1, 0.7, edge(x, y))) * smooth(0.45, 1.1, pit_gap(x, y, PITS[1:]))
    for mx, my, r, _ in MOUNDS:
        flat *= smooth(1.2, 1.7, math.hypot((x - mx) / 1.15, y - my) / r)
    return z + (press(z) - z) * flat, soil, wet, z


def terrain():
    """0.5 칸 격자를 자리마다 다르게 나눈다: 먼 숲 1, 길 밖 2, 길과 빈터 4, 구덩이 둘레 8. 맞닿는 변은 굵은 쪽에 맞춘다."""
    step, sub = 0.5, 8
    x0, y0 = -36.0, -60.0
    nx, ny = int(72 / step), int(114 / step)
    use = np.zeros((ny + 2, nx + 2), dtype=np.uint8)
    for j in range(ny):
        for i in range(nx):
            x, y = x0 + (i + 0.5) * step, y0 + (j + 0.5) * step
            e = edge(x, y)
            if e < 15.0:
                use[j + 1, i + 1] = 8 if pit_gap(x, y) < 0.8 or pool(x, y)[0] < 1.1 else 4 if road(x, y) < 1.9 or pool(x, y)[0] < 2.2 else 2 if e < 3.4 else 1
    pts, v, uv, full = {}, [], [], []

    def corner(i, j):
        key = (i, j)
        if key not in pts:
            x, y = x0 + i * step / sub, y0 + j * step / sub
            z, s, w, h = ground(x, y)
            ends = None
            if (i % sub == 0) != (j % sub == 0):
                pair = (use[j // sub + 1, i // sub], use[j // sub + 1, i // sub + 1]) if i % sub == 0 else (use[j // sub, i // sub + 1], use[j // sub + 1, i // sub + 1])
                w_ = sub // min(int(n) for n in pair if n)
                if i % sub == 0 and j % w_:
                    ends = (i, j // w_ * w_), (i, j // w_ * w_ + w_), (j % w_) / w_
                elif j % sub == 0 and i % w_:
                    ends = (i // w_ * w_, j), (i // w_ * w_ + w_, j), (i % w_) / w_
            if ends:
                a, b = corner(*ends[0]), corner(*ends[1])
                z = v[a][2] + (v[b][2] - v[a][2]) * ends[2]
                h = full[a] + (full[b] - full[a]) * ends[2]
                s, w = (uv[a][k] + (uv[b][k] - uv[a][k]) * ends[2] for k in (0, 1))
            else:
                w *= 0.9
            pts[key] = len(v)
            v.append((x, y, z))
            full.append(h)
            uv.append((s, w))
        return pts[key]

    f, luv = [], []
    for j in range(ny):
        for i in range(nx):
            n = int(use[j + 1, i + 1])
            if not n:
                continue
            w = sub // n
            for b in range(n):
                for a in range(n):
                    i0, j0 = i * sub + a * w, j * sub + b * w
                    q = (corner(i0, j0), corner(i0 + w, j0), corner(i0 + w, j0 + w), corner(i0, j0 + w))
                    f.append(q)
                    luv += [uv[k] for k in q]
    # 누르기 전 모양에서 법선을 얻은 뒤 높이를 눌러 담는다
    o = wild.mesh_obj('ground', [(p[0], p[1], h) for p, h in zip(v, full)], f, luv)
    nor = np.empty(len(v) * 3, dtype=np.float32)
    o.data.vertices.foreach_get('normal', nor)
    o.data.vertices.foreach_set('co', np.array(v, dtype=np.float32).ravel())
    o.data.update()
    o.data.normals_split_custom_set_from_vertices(nor.reshape(-1, 3).tolist())
    return o


TEXEL, DEEP = 0.03, 0.0005     # 물 그림 한 점의 크기(칸), 밝기 한 단계의 깊이(칸)
AFAR = 24.0                    # 물 그림이 담는 가장 먼 반사 거리(칸)


def depth(p, x, y):
    """웅덩이 p 의 물 깊이. 0 이 물가, 음수는 물보다 높은 땅.

    파낸 모양과 바큇자국을 그대로 따르면 물이 칼날처럼 가늘고 뾰족하다. 짧은 쪽으로 더 번지게 하고 요철은 조금만 따르며, 가장자리는 따로 흐트러뜨린다.
    """
    dx, dy = x - p[0], y - p[1]
    if math.hypot(dx, dy) > 2.6 or edge(x, y) > 0.1 or pit_gap(x, y) < 0.4:
        return -0.06
    c, s = math.cos(p[2]), math.sin(p[2])
    far = math.hypot((dx * c + dy * s) / (p[3] * 0.98), (dy * c - dx * s) / (p[4] * 1.55))
    far += 0.34 * noise.noise(Vector((x * 1.35, y * 1.35, 61))) + 0.16 * noise.noise(Vector((x * 3.3, y * 3.3, 62))) + 0.07 * noise.noise(Vector((x * 7.5, y * 7.5, 63)))
    if far > 1.6:
        return -0.06
    near, deep = pool(x, y)
    rest = ground(x, y)[3] + deep * (1 - smooth(0.35, 1.25, near))
    return max(-0.06, p[5] * (1 - far * far) - 0.16 * rest)


def shapes():
    """웅덩이마다 (왼쪽, 위, 깊이). 떨어져 나간 작은 물 조각은 구멍처럼 보여 지운다."""
    cuts = []
    for p in POOLS:
        px, py = p[:2]
        n = round(2.7 / TEXEL)
        d = np.array([[depth(p, px + (i + 0.5 - n) * TEXEL, py + (n - 0.5 - j) * TEXEL) for i in range(2 * n)] for j in range(2 * n)], dtype=np.float32)
        wet, main = d > 0, np.zeros(d.shape, dtype=bool)
        main[np.unravel_index(np.argmax(d), d.shape)] = True
        while True:      # 가장 깊은 곳에서 이어진 물만 남긴다
            grown = main.copy()
            for a, b in ((slice(1, None), slice(None, -1)), (slice(None, -1), slice(1, None))):
                grown[a] |= main[b]
                grown[:, a] |= main[:, b]
            grown &= wet
            if (grown == main).all():
                break
            main = grown
        d[wet & ~main] = -0.004
        ys, xs = np.nonzero(main)
        m = round(0.42 / TEXEL)       # 물결에 흔들린 반사와 젖은 둘레가 드는 여유
        j0, i0, j1, i1 = max(ys.min() - m, 0), max(xs.min() - m, 0), min(ys.max() + m + 1, 2 * n), min(xs.max() + m + 1, 2 * n)
        cuts.append((px + (i0 - n) * TEXEL, py + (n - j0) * TEXEL, d[j0:j1, i0:i1]))
    return cuts


def standing():
    """이미 구운 방 메시(room.r3d)에서 물에 비칠 삼각형(지은 좌표)과 달빛을 받은 밝기."""
    raw = roompack.load(os.path.join(OUT, 'room.r3d'))
    at, tris, tone, k = 12, [], [], math.sqrt(0.5)
    for _ in range(struct.unpack_from('<i', raw, 8)[0]):
        names = []
        for _ in range(3):
            n = struct.unpack_from('<i', raw, at)[0]
            names.append(raw[at + 4:at + 4 + n].decode('utf-8'))
            at += 4 + n
        color = struct.unpack_from('<3f', raw, at)
        nv, ni = struct.unpack_from('<ii', raw, at + 20)
        v = np.frombuffer(raw, '<f4', nv * 12, at + 28).reshape(-1, 12)
        t = np.frombuffer(raw, '<i4', ni, at + 28 + nv * 48).reshape(-1, 3)
        at += 28 + nv * 48 + ni * 4
        if names[0] in ('wild_leaf', 'wild_water') or not names[0].startswith('wild_'):
            continue
        p, q = v[:, :3], v[:, 3:6]
        built = np.stack([(p[:, 0] + p[:, 1]) * k, (2 * S.c - p[:, 0] + p[:, 1]) * k, p[:, 2]], 1)[t]
        moon = np.clip(((q[:, 0] + q[:, 1]) * k * MOON[0] + (q[:, 1] - q[:, 0]) * k * MOON[1] + q[:, 2] * MOON[2]) / np.linalg.norm(MOON), 0, 1)
        keep = built[:, :, 2].max(1) > 0.12
        tris.append(built[keep])
        tone.append(((0.35 + 0.65 * moon[t].mean(1)) * (sum(color) / 3))[keep])
    return np.concatenate(tris), np.concatenate(tone)


def backdrop(x, y):
    """방 밖으로 이어지는 숲(1 = 하늘). 멀수록 촘촘하고 안개에 옅은 줄기 세 겹. x, y = 물낯의 자리(지은 좌표)."""
    light = 0.86 + 0.14 * np.sin(x * 0.9 + 1.3 * np.sin(y * 0.7) + 0.4) * np.sin(y * 1.1 + 0.8 * np.sin(x * 0.6))
    for layer, (gap, wide, tone) in enumerate(((1.15, 0.13, 0.76), (1.9, 0.20, 0.57), (3.1, 0.30, 0.40))):
        for k in range(int(x.min() / gap) - 2, int(x.max() / gap) + 3):
            r = random.Random(k * 31 + layer * 7919)
            lean, girth, at = r.uniform(-0.10, 0.10), wide * r.uniform(0.6, 1.4), (k + r.uniform(0.1, 0.9)) * gap
            row = y - y.mean()
            mid = at + lean * row + 0.05 * np.sin(y * 2.1 + k)
            light = np.where(np.abs(x - mid) < girth * (1 - 0.06 * row), tone, light)
            for _ in range(4):
                y0, a, span, side = r.uniform(y.min() - 1.5, y.max()), r.uniform(0.25, 1.0), r.uniform(0.9, 2.4) * gap, r.choice((-1, 1))
                u, v = (x - at - lean * (y0 - y.mean())) * side, y - y0
                along, off = u * math.cos(a) + v * math.sin(a), v * math.cos(a) - u * math.sin(a) + 0.07 * np.sin(u * 3 + k)
                light = np.where((along > 0) & (np.abs(off) < 0.32 * girth * (1 - along / span)), tone, light)
    return light


def mirror(left, top, w, h, tris, tone, fine=3):
    """물낯에 비치는 것 (밝기(하늘 = 1), 거리(AFAR = 1)). 등각 정사영이라 되비친 시선은 어디서나 북쪽 위 30°다.

    높이 z 의 점은 남쪽으로 √3·z 내려온 물낯에 비치고 거리는 2z 다. 삼각형을 그렇게 눌러 고르게 점을 찍고 가까운 것을 남긴다.
    """
    cell = TEXEL / fine
    gx, gy = (tris[:, :, 0] - left) / cell, (top - tris[:, :, 1] + math.sqrt(3) * tris[:, :, 2]) / cell
    W, H = w * fine, h * fine
    on = (gx.max(1) > 0) & (gx.min(1) < W) & (gy.max(1) > 0) & (gy.min(1) < H)
    gx, gy, z, tone = gx[on], gy[on], tris[on][:, :, 2], tone[on]
    area = np.abs((gx[:, 1] - gx[:, 0]) * (gy[:, 2] - gy[:, 0]) - (gx[:, 2] - gx[:, 0]) * (gy[:, 1] - gy[:, 0])) / 2
    idx = np.repeat(np.arange(len(gx)), (area * 5 + 4).astype(int))
    r = np.random.default_rng(7).random((len(idx), 2), dtype=np.float32)
    swap = r.sum(1) > 1
    r[swap] = 1 - r[swap]
    x, y, z = (a[idx, 0] + (a[idx, 1] - a[idx, 0]) * r[:, 0] + (a[idx, 2] - a[idx, 0]) * r[:, 1] for a in (gx, gy, z))
    ok = (x >= 0) & (y >= 0) & (x < W) & (y < H) & (z > 0.02)
    spot, z, lum = y[ok].astype(int) * W + x[ok].astype(int), z[ok], tone[idx[ok]]
    near = np.full(W * H, 1e9, dtype=np.float32)
    np.minimum.at(near, spot, z)
    front = z <= near[spot]
    xs, ys = np.meshgrid(left + (np.arange(W) + 0.5) * cell, top - (np.arange(H) + 0.5) * cell)
    light, away = backdrop(xs, ys).astype(np.float32).ravel(), np.ones(W * H, dtype=np.float32)
    haze = 0.30 * (1 - np.exp(-2 * z[front] / 13))          # 먼 나무일수록 밤안개에 옅다
    light[spot[front]] = 0.20 * lum[front] * (1 - haze) + haze
    away[spot[front]] = np.minimum(1, 2 * z[front] / AFAR)
    return (a.reshape(h, fine, w, fine).mean((1, 3)) for a in (light, away))


def lay():
    """웅덩이 그림을 한 장에 놓는 자리: (왼쪽, 위, u, v, 깊이)들과 그림 크기."""
    cuts = shapes()
    wide = max(c.shape[1] for *_, c in cuts) * 3 + 6
    out, u, v, high = [], 0, 0, 0
    for x, y, c in cuts:
        if u + c.shape[1] > wide:
            u, v, high = 0, v + high + 2, 0
        out.append((x, y, u, v, c))
        u, high = u + c.shape[1] + 2, max(high, c.shape[0])
    return out, wide, v + high


def water_note(spots):
    return {'map': f'own/r3d/{NAME}/water.png', 'texel': TEXEL, 'depth': DEEP, 'afar': AFAR,
            'pools': [{'at': [round(k, 3) for k in S.game(x, y)[:2]], 'cut': [u, v, c.shape[1], c.shape[0]]} for x, y, u, v, c in spots]}


def water_sheet(spots, wide, high):
    """고인 물의 그림(StillWater.cs). R = 깊이(128 이 물가, 밝을수록 깊고 어두울수록 물보다 높은 땅), G = 물낯에 비치는 밝기, B = 비치는 것까지의 거리."""
    tris, tone = standing()
    sheet = np.zeros((high, wide, 3), dtype=np.float32)
    sky = []
    for x, y, u, v, c in spots:
        h, w = c.shape
        light, away = mirror(x, y, w, h, tris, tone)
        sheet[v:v + h, u:u + w] = np.stack([np.clip(np.round(128 + c / DEEP), 0, 255) / 255, light, away], 2)
        sky.append(float((light[c > 0] > 0.6).mean()))
    wild.save_image(sheet, os.path.join(OUT, 'water.png'))
    print(f'WATER sheet={wide}x{high} deepest={max(c.max() for *_, c in spots):.3f} sky=' + ' '.join(f'{k:.2f}' for k in sky))


if '--water' in sys.argv:
    import json
    note = os.path.join(OUT, 'sky.json')
    with open(note, encoding='utf-8') as f:
        kept = json.load(f)
    spots = lay()
    kept['water'] = water_note(spots[0])
    water_sheet(*spots)
    with open(note, 'w', encoding='utf-8') as f:
        json.dump(kept, f, indent=1)
    sys.exit()
PUDDLES = lay()

S.add('wild_ground', terrain())


def level(x, y):
    return ground(x, y)[0]


# ── 부품 ─────────────────────────────────────────────────────────

def hide(obs):
    """원형으로만 쓸 물체를 장면에서 뺀다."""
    for o in obs:
        if o is not None and o.name in bpy.context.scene.collection.objects:
            bpy.context.scene.collection.objects.unlink(o)
    return obs


def group(items, loc, rot=(0, 0, 0), scale=1.0):
    """[(재질, 물체)] 를 한 덩어리로 놓는다. 물체는 그대로 두고 사본을 놓으므로 원형을 여러 번 쓸 수 있다."""
    m = Matrix.LocRotScale(Vector(loc), wild.Euler(rot if isinstance(rot, tuple) else (0, 0, rot), 'XYZ'), Vector((scale,) * 3))
    for part, o in items:
        new = bpy.data.objects.new(o.name, o.data)
        bpy.context.scene.collection.objects.link(new)
        new.matrix_world = m @ o.matrix_basis
        S.add(part, new)


def proto(items):
    bpy.context.view_layer.update()
    hide([o for _, o in items])
    return items


def shade(ob, on):
    ob.data.polygons.foreach_set('use_smooth', np.full(len(ob.data.polygons), on))
    return ob


def upright(ob):
    """바닥에 눕혀 지은 판(x, y → 두께 z)을 세운다. 두께의 위쪽(z1)이 화면 앞(-y)을 본다."""
    ob.data.transform(Matrix.Rotation(math.pi / 2, 4, 'X'))
    return ob


def worn(ob, voxel=0.05, amp=0.016, freq=3.0, chips=0.16, tris=None, scale=0.5):
    """돌을 닳게 한다: 고르게 다시 나눈 뒤 모서리를 이지러뜨린다."""
    m = ob.modifiers.new('r', 'REMESH')
    m.mode, m.voxel_size, m.use_smooth_shade = 'VOXEL', voxel, True
    wild.apply(ob)
    me = ob.data
    s = Vector((R.uniform(-50, 50), R.uniform(-50, 50), R.uniform(-50, 50)))
    co = [v.co.copy() for v in me.vertices]
    nor = [v.normal.copy() for v in me.vertices]
    for v, p, n in zip(me.vertices, co, nor):
        d = amp * noise.noise(p * freq + s) + amp * 0.55 * noise.noise(p * freq * 2.9 + s)
        bite = noise.noise(p * 1.55 - s) + 0.35 * noise.noise(p * 5.2 - s)
        v.co = p + n * (d - chips * max(0.0, bite - 0.42))
    me.update()
    if tris:
        wild.decimate(ob, tris)
    shade(ob, True)
    m = ob.modifiers.new('w', 'WEIGHTED_NORMAL')
    m.mode, m.weight = 'FACE_AREA', 90
    wild.apply(ob)
    wild.box_uv(ob, scale, (R.uniform(0, 1), R.uniform(0, 1)))
    return ob


def cuboid(w, d, h, jitter=0.02):
    """가운데 바닥이 원점인 다듬은 돌 하나."""
    j = lambda: R.uniform(-jitter, jitter)
    lo = [(-w / 2 + j(), -d / 2 + j()), (w / 2 + j(), -d / 2 + j()), (w / 2 + j(), d / 2 + j()), (-w / 2 + j(), d / 2 + j())]
    o = wild.apply(wild.bevel(wild.prism(lo, 0, h + j()), min(w, d, h) * 0.12, 2, 30))
    wild.box_uv(o, 0.5, (R.uniform(0, 1), R.uniform(0, 1)))
    return shade(o, False)


def gothic(w, spring, rise, n=9):
    """뾰족한 홍예 윤곽(아래 왼쪽부터 시계 반대)."""
    q = (rise * rise + (w / 2) ** 2) / w
    c = w / 2 - q
    end = math.asin(min(1, rise / q))
    right = [(c + q * math.cos(end * i / n), spring + q * math.sin(end * i / n)) for i in range(n + 1)]
    return [(-w / 2, 0), (w / 2, 0)] + right + [(-x, y) for x, y in reversed(right[:-1])]


PLANKS = (0.113, 0.224, 0.333, 0.445, 0.562, 0.676, 0.786, 0.893)     # 널 질감에서 널 한 장의 가운데(V)


def lumber(ob, along, scale=0.40):
    """널 하나의 UV. 질감의 결(U)이 along 축(0 = x, 1 = y, 2 = z)을 따르고, 폭은 질감 속 널 한 장 안에 든다."""
    me = ob.data
    layer = me.uv_layers.get('uv') or me.uv_layers.new(name='uv')
    co = [v.co for v in me.vertices]
    mid = [(min(c[k] for c in co) + max(c[k] for c in co)) / 2 for k in range(3)]
    su, sv = R.random(), R.choice(PLANKS)
    for p in me.polygons:
        a = max(range(3), key=lambda k: abs(p.normal[k]))
        rest = [k for k in range(3) if k != a]
        u = along if along in rest else rest[0]
        v = rest[0] if rest[1] == u else rest[1]
        for li in p.loop_indices:
            c = co[me.loops[li].vertex_index]
            layer.data[li].uv = (c[u] * scale + su, (c[v] - mid[v]) * min(scale, 0.42) + sv)
    return ob


def stone():
    return R.choice(('wild_stone', 'wild_stone', 'wild_stone_old'))


def candle(x, y, z, h=None, r=None, lit=True):
    h, r = h or R.uniform(0.09, 0.26), r or R.uniform(0.028, 0.046)
    t = wild.Tubes()
    k = R.uniform(0, 9)
    drip = lambda u, a, p: 1 + 0.22 * max(0, noise.noise(Vector((math.cos(a) * 1.6 + k, math.sin(a) * 1.6, p.z * 3)))) + 0.55 * (1 - u) ** 5
    t.tube([(x, y, z - 0.02), (x, y, z + h * 0.35), (x, y, z + h * 0.7), (x, y, z + h * 0.93), (x, y, z + h)], [r, r, r * 0.96, r, r * 0.74], 8, vscale=2, lobes=drip)
    S.add('wild_wax', t.obj('candle'))
    if lit:
        S.candles.append((x, y, z + h + 0.015))


def candles(x, y, n, spread, lit=0.5, z=None, flat=0.6):
    """남겨 두고 간 초 무리."""
    laid = []
    for _ in range(n * 6):
        a, d = R.uniform(0, math.tau), spread * math.sqrt(R.random())
        px, py = x + math.cos(a) * d, y + math.sin(a) * d * flat
        if len(laid) < n and all(math.hypot(px - q[0], py - q[1]) > 0.085 for q in laid):
            laid.append((px, py))
            candle(px, py, level(px, py) if z is None else z, lit=R.random() < lit)


def lamp(x, y, z, radius, power, color=(255, 172, 96), flicker=0.18):
    S.lamps.append({'at': (x, y, z), 'radius': radius, 'color': list(color), 'power': power, 'flicker': flicker})


def fill(x, y, power=0.42, radius=105):
    """등을 보인 사람이 새까만 덩어리로 보이지 않게 앞(화면 아래쪽)에서 받치는 약한 촛빛."""
    lamp(x, y, 0.55, radius, power, (255, 190, 128), 0.10)


def ellipsoid(at, r, rot=(0, 0, 0), sub=3):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=sub, radius=1)
    o = bpy.context.object
    o.data.uv_layers[0].name = 'uv'
    return wild.move(o, at, rot, r)


def drape(rows, pleats, seed, uv=(1.7, 0.7), face=None):
    """세로로 늘어진 천 한 벌. rows = (높이, 좌우 반지름, 앞뒤 반지름, 앞뒤 치우침, 주름 깊이)이고 앞은 -y 다. face = 두건 앞을 도려낼 높이."""
    rng = random.Random(seed)
    k, ph = rng.uniform(0, 90), rng.uniform(0, math.tau)
    rows = np.array(rows, dtype=float)
    # 줄 사이를 매끈하게 잇는다
    t = np.concatenate([[0], np.cumsum(np.hypot(np.diff(rows[:, 0]), np.diff(rows[:, 1])))])
    m = max(16, int(t[-1] / 0.034))
    fine = np.linspace(0, t[-1], m)
    cols = [np.interp(fine, t, rows[:, c]) for c in range(5)]
    for _ in range(3):
        cols = [np.concatenate([c[:1], (c[:-2] + 2 * c[1:-1] + c[2:]) / 4, c[-1:]]) for c in cols]
    n = 64
    v, f, uvs = [], [], []
    for j in range(m):
        z, rx, ry, cy, deep = (c[j] for c in cols)
        for i in range(n):
            a = math.tau * i / n
            ca, sa = math.cos(a), math.sin(a)
            # 굵은 주름과 잔주름이 서로 다른 데서 갈라진다
            drift = 1.5 * noise.noise(Vector((ca * 1.3, sa * 1.3, z * 1.1 + k)))
            w = math.sin(a * pleats + ph + 2.2 * drift)
            w = 0.62 * (abs(w) ** 0.7 * (1 if w > 0 else -1)) + 0.38 * math.sin(a * (pleats * 2 - 3) + 1.7 * ph + 3 * drift)
            r = 1 + deep * w + 0.7 * deep * noise.noise(Vector((ca * 1.8 + k, sa * 1.8, z * 2.2)))
            v.append((ca * rx * r, sa * ry * r + cy, z + 0.012 * noise.noise(Vector((ca * 3, sa * 3, k + z * 4)))))
            uvs.append((i / n * uv[0], fine[j] * uv[1]))
    flat = []
    for j in range(m - 1):
        for i in range(n):
            quad = (j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i)
            x, y, z = (sum(v[q][c] for q in quad) / 4 for c in range(3))
            if face and y < cols[3][j] and (x / 0.105) ** 2 + ((z - face) / 0.145) ** 2 < 0.96:
                continue
            f.append(quad)
            flat += [(uvs[q][0] + (uv[0] if i == n - 1 and w in (1, 2) else 0.0), uvs[q][1]) for w, q in enumerate(quad)]      # 한 바퀴 돌아온 솔기
    return shade(wild.mesh_obj('drape', v, f, flat), True)


def hood(rows, zc, hw=0.105, hh=0.145):
    """두건의 열린 앞: (테, 속의 어둠). rows 는 drape 와 같은 값이다."""
    rows = np.array(rows, dtype=float)
    at = lambda z: [float(np.interp(z, rows[:, 0], rows[:, c])) for c in (1, 2, 3)]
    ring = []
    for i in range(25):
        a = math.tau * i / 24
        x, z = math.cos(a) * hw * (1.0 if math.sin(a) > 0 else 1 - 0.35 * math.sin(a) ** 2), zc + math.sin(a) * hh
        rx, ry, cy = at(z)
        ring.append((x, cy - ry * math.sqrt(max(0.05, 1 - (x / rx) ** 2)) - 0.012, z))
    t = wild.Tubes()
    t.tube(ring, [0.021] * 25, 6, vscale=0.7, cap=False)
    rx, ry, cy = at(zc)
    return t.obj('rim'), ellipsoid((0, cy, zc), (rx * 0.90, ry * 0.86, hh * 1.25), sub=2)


def pilgrim(kind):
    """그 자리에 굳은 순례자. kneel = 무릎 꿇고 고개 숙임, slump = 벽에 기대 늘어짐. 앞은 -y.

    두건 달린 겉옷 한 벌이 몸을 덮는다. 머리와 어깨가 따로 둥글게 보이지 않게 두건 자락이 어깨로 흘러내린다.
    """
    if kind == 'kneel':
        rows = ((-0.03, 0.40, 0.66, 0.15, 0.13), (0.05, 0.37, 0.62, 0.15, 0.12), (0.16, 0.34, 0.53, 0.12, 0.11), (0.30, 0.31, 0.38, 0.07, 0.10), (0.52, 0.295, 0.265, 0.02, 0.085),
                (0.74, 0.335, 0.215, -0.04, 0.07), (0.82, 0.275, 0.200, -0.08, 0.06), (0.90, 0.180, 0.185, -0.14, 0.04), (1.03, 0.180, 0.200, -0.20, 0.02), (1.13, 0.135, 0.155, -0.20, 0.02),
                (1.20, 0.060, 0.080, -0.14, 0.02), (1.225, 0.004, 0.004, -0.11, 0.0))
        zc = 1.01
        extra = []
    else:
        rows = ((-0.03, 0.46, 0.44, 0.00, 0.13), (0.05, 0.42, 0.40, 0.02, 0.12), (0.18, 0.37, 0.33, 0.07, 0.11), (0.35, 0.335, 0.275, 0.12, 0.10), (0.56, 0.310, 0.225, 0.17, 0.085),
                (0.73, 0.335, 0.200, 0.18, 0.07), (0.80, 0.275, 0.190, 0.15, 0.06), (0.88, 0.180, 0.185, 0.09, 0.04), (0.99, 0.180, 0.195, 0.03, 0.02), (1.08, 0.130, 0.150, 0.04, 0.02),
                (1.145, 0.060, 0.080, 0.09, 0.02), (1.17, 0.004, 0.004, 0.12, 0.0))
        zc = 0.965
        t = wild.Tubes()
        for side, reach in ((-1, 0.98), (1, 0.90)):
            t.tube([(side * 0.12, 0.05, 0.13), (side * 0.15, -0.30, 0.17), (side * 0.19, -0.58, 0.15), (side * 0.21, -reach + 0.10, 0.10), (side * 0.22, -reach, 0.09)],
                   [0.17, 0.155, 0.125, 0.105, 0.05], 14, vscale=0.7, rough=0.5, seed=side + 4)
        extra = [t.obj('legs')]
    k = {'kneel': 2, 'slump': 3}[kind]
    rim, face = hood(rows, zc)
    return [('wild_robe', wild.decimate(drape(rows, 9, 600 + k, face=zc), 3000)), ('wild_robe', rim), ('wild_void', face)] + [('wild_robe', o) for o in extra]


def sack(k):
    """짐 보따리: 목을 묶은 자루. 묶은 위로 천 끝이 벌어진다."""
    fat = 1 + 0.12 * math.sin(k * 2.1)
    lean = 0.05 * math.sin(k * 1.7)
    rows = ((-0.03, 0.21, 0.19, 0, 0.05), (0.02, 0.28 * fat, 0.25, 0, 0.05), (0.11, 0.31 * fat, 0.27, lean * 0.3, 0.05), (0.21, 0.27 * fat, 0.24, lean * 0.6, 0.06), (0.29, 0.17, 0.155, lean * 0.9, 0.10),
            (0.335, 0.068, 0.064, lean, 0.12), (0.36, 0.066, 0.062, lean, 0.12), (0.40, 0.105, 0.095, lean * 1.1, 0.20), (0.455, 0.145, 0.130, lean * 1.3, 0.26), (0.448, 0.125, 0.110, lean * 1.3, 0.26), (0.38, 0.03, 0.03, lean, 0.1))
    o = wild.decimate(drape(rows, 7, 640 + k, (1.1, 0.9)), 900)
    t = wild.Tubes()
    t.tube([(0.078 * math.cos(math.tau * i / 10), lean + 0.073 * math.sin(math.tau * i / 10), 0.348 + 0.006 * math.sin(i * 2)) for i in range(11)], [0.014] * 11, 5, cap=False)
    return [('wild_canvas', o), ('wild_trunk', t.obj('rope'))]


def staff(k):
    """순례자의 지팡이: 옹이 진 막대 끝에 천 조각을 묶었다. 밑이 원점."""
    rng = random.Random(900 + k)
    n = 12
    pts = [Vector((0.028 * math.sin(i * 0.8 + k) + 0.0042 * i * (k % 3 - 1), 0.02 * math.sin(i * 0.63 + 2 * k), i / n * 1.98 - 0.12)) for i in range(n + 1)]
    t = wild.Tubes()
    t.tube(pts, [0.024 + 0.006 * math.sin(i * 1.9 + k) + (0.020 if i >= n - 1 else 0) for i in range(n + 1)], 7, vscale=0.9, rough=0.3, seed=k)
    if k % 2:
        top = pts[-1]
        t.tube([top + Vector((0.10 * (1 - math.cos(a)) * (1 if k % 4 == 1 else -1), 0, 0.10 * math.sin(a))) for a in np.linspace(0, 4.0, 9)], [0.026 - 0.0016 * i for i in range(9)], 6, vscale=0.9)
    items = [('wild_trunk', t.obj('staff'))]
    v, f, uv = [], [], []
    for s in range(1 + k % 3):
        z0, length, a = 1.52 - 0.10 * s, rng.uniform(0.32, 0.62), rng.uniform(-0.9, 0.9) - math.pi / 2
        m = len(v)
        for i in range(8):
            u = i / 7
            w = 0.045 * (1 - 0.35 * u)
            c = Vector((math.cos(a) * (0.03 + 0.10 * u), math.sin(a) * (0.03 + 0.10 * u), z0 - length * u))
            side = Vector((-math.sin(a), math.cos(a), 0)) * w
            wave = Vector((math.cos(a), math.sin(a), 0)) * 0.03 * math.sin(u * 7 + s + k)
            v += [c + side + wave, c - side + wave]
            uv += [(0.1 * s, u * 0.6), (0.1 * s + 0.12, u * 0.6)]
        f += [(m + 2 * i, m + 2 * i + 1, m + 2 * i + 3, m + 2 * i + 2) for i in range(7)]
    items.append(('wild_robe', wild.mesh_obj('strip', v, f, [uv[i] for q in f for i in q])))
    return items


SACKS = [proto(sack(k)) for k in range(5)]
STAFFS = [proto(staff(k)) for k in range(7)]
KNEEL, SLUMP = (proto(pilgrim(k)) for k in ('kneel', 'slump'))
crate_parts = wild.scan(MODEL, 'wooden_crate_01', 520)
rocks = wild.scan(MODEL, 'rock_moss_set_02', 260)
logs = wild.scan(MODEL, 'dead_tree_trunk_02', 1800)
sticks = wild.scan(MODEL, 'dry_branches_medium_01', 90)
lantern = wild.scan(MODEL, 'wooden_lantern_01', 1600)
stumps = [wild.scan(MODEL, n, 640) for n in ('tree_stump_01', 'tree_stump_02')]
banks = wild.scan(MODEL, 'root_cluster_01', 3600)
statue = wild.scan(MODEL, 'gothic_statue', 9000)


def put_sack(x, y, z=None, s=None, turn=None, tip=0.0):
    group(R.choice(SACKS), (x, y, (level(x, y) if z is None else z) - 0.015), (tip, 0, R.uniform(0, 6.28) if turn is None else turn), s or R.uniform(0.85, 1.35))


def put_crate(x, y, turn, z=None, s=1.0, roll=0.0):
    z = level(x, y) if z is None else z
    m = Matrix.LocRotScale(Vector((x, y, z - 0.01)), wild.Euler((0, roll, turn), 'XYZ'), Vector((s, s, s * 1.12)))
    lo = min(o['base'] for o in crate_parts)
    for o in crate_parts:
        new = bpy.data.objects.new('crate', o.data)
        bpy.context.scene.collection.objects.link(new)
        new.matrix_world = m @ Matrix.Translation((o['mid'][0], o['mid'][1], o['base'] - lo))
        S.add('wild_crate', new)


def crate_offsets():
    """scan 은 조각마다 원점을 옮기므로 궤짝 조각들의 제자리를 다시 읽는다."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODEL, 'wooden_crate_01', 'wooden_crate_01.gltf'))
    bpy.context.view_layer.update()
    got = sorted((o for o in bpy.data.objects if o not in before and o.type == 'MESH'), key=lambda o: o.name)
    for o, keep in zip(got, crate_parts):
        co = np.empty(len(o.data.vertices) * 3, dtype=np.float32)
        o.data.vertices.foreach_get('co', co)
        m = np.array(o.matrix_world)
        co = co.reshape(-1, 3) @ m[:3, :3].T + m[:3, 3]
        lo, hi = co.min(0), co.max(0)
        keep['mid'], keep['base'] = [float(v) for v in (lo + hi) / 2], float(lo[2])
    for o in [o for o in bpy.data.objects if o not in before]:
        bpy.data.objects.remove(o)


crate_offsets()


def put_staff(x, y, lean=0.12, k=None, turn=None):
    a = R.uniform(0, math.tau) if turn is None else turn
    group(R.choice(STAFFS) if k is None else STAFFS[k], (x, y, level(x, y)), (lean * math.sin(a), lean * math.cos(a), R.uniform(-0.6, 0.6)))


def lay_staff(x, y, a):
    """땅에 눕힌 지팡이."""
    group(R.choice(STAFFS), (x, y, level(x, y) + 0.05), (math.pi / 2 - 0.03, 0, a), 0.98)


def put_rock(x, y, size, sink=0.2, k=None):
    o = rocks[k] if k is not None else R.choice(rocks)
    s = size / max(o['size'][0], o['size'][1])
    top = level(x, y) + o['size'][2] * s * (1 - sink)
    S.add('wild_rock', wild.instance(o, (x, y, level(x, y) - o['size'][2] * s * sink), (R.uniform(-0.12, 0.12), R.uniform(-0.12, 0.12), R.uniform(0, 6.28)), s))
    return top


def cairn(x, y, n=5, size=0.42):
    """쌓아 올린 돌."""
    z = level(x, y) - 0.04
    for i in range(n):
        o = R.choice(rocks)
        s = size * (1 - 0.13 * i) / max(o['size'][0], o['size'][1])
        flat = (s, s, s * 0.62)
        S.add('wild_rock', wild.instance(o, (x + R.uniform(-0.03, 0.03), y + R.uniform(-0.03, 0.03), z), (R.uniform(-0.05, 0.05), R.uniform(-0.05, 0.05), R.uniform(0, 6.28)), flat))
        z += o['size'][2] * flat[2] * 0.80


def put_lantern(x, y, z=None, s=0.95, turn=0.6, radius=190, power=1.25):
    z = level(x, y) if z is None else z
    for o in lantern:
        S.add('wild_lantern', wild.instance(o, (x, y, z), (0, 0, turn), s))
    S.candles.append((x, y, z + 0.21 * s))
    lamp(x, y - 0.05, z + 0.42, radius, power, (255, 176, 96), 0.16)


# ── 관 ───────────────────────────────────────────────────────────

boxes = [wild.coffin_box(random.Random(100 + k), rotten=0.0 if k == 0 else 0.22) for k in range(4)]
lids = [wild.coffin_lid(random.Random(200 + k)) for k in range(3)]
for b in boxes + lids:
    hide(b)
BOX = ('wild_wood', 'wild_iron', 'wild_cloth')
LID = ('wild_wood', 'wild_iron', 'wild_scratch')


def put(parts, names, loc, rot, scale=1.0):
    for o, part in zip(parts, names):
        if o is not None:
            S.add(part, wild.instance(o, loc, rot, scale))


def coffin(x, y, turn, sink=0.12, pitch=0.0, roll=0.0, lid='off', kind=None, side=None):
    """turn = 머리가 향하는 쪽(화면 위쪽이 0, 시계 반대). lid: off 옆에 엎어짐 · lean 옆구리에 기댐 · none."""
    x, y = x + A[0], y + A[1]
    z = level(x, y)
    put(boxes[C_R.randrange(1, 4) if kind is None else kind], BOX, (x, y, z - sink), (pitch, roll, turn))
    c, s = math.cos(turn), math.sin(turn)
    for t in (-0.62, 0.0, 0.62):
        S.block(x - s * t, y + c * t, 0.36)
    side = side if side is not None else C_R.choice((-1, 1))
    k = C_R.randrange(3)
    if lid == 'off':
        d = side * C_R.uniform(0.80, 1.0)
        lx, ly = x + c * d - s * C_R.uniform(-0.3, 0.3), y + s * d + c * C_R.uniform(-0.3, 0.3)
        # 안쪽(손톱자국)이 위로 오게 엎어져 있다
        put(lids[k], LID, (lx, ly, level(lx, ly) + 0.055), (math.pi + C_R.uniform(-0.03, 0.03), C_R.uniform(-0.05, 0.05), turn + C_R.uniform(-0.35, 0.35)))
    elif lid == 'lean':
        d = side * 0.62
        put(lids[k], LID, (x + c * d, y + s * d, z + 0.24), (0.0, side * 0.98, turn + C_R.uniform(-0.12, 0.12)))


def edge_a(x, y):
    """빈터 A 의 관을 놓을 때 쓰는 가장자리(A 에서 잰 좌표)."""
    a = math.atan2(y, x)
    d = math.hypot(x / 1.04, y) - (8.3 + 0.55 * math.sin(a * 3 + 0.7) + 0.38 * math.sin(a * 5 + 2.1) + 0.22 * math.sin(a * 9))
    t = x * EXIT[0] + y * EXIT[1]
    if t > 0:
        d = min(d, max(abs(-x * EXIT[1] + y * EXIT[0] + 0.55 * math.sin(t * 0.42)) - 1.7, t - 17))
    return d


# 관의 자리는 처음 확정한 빈터와 똑같이 나오도록 따로 씨앗을 둔다
C_R = random.Random(41)
EXIT = (0.76, 0.65)
PIT = (0.35, 0.55)
# 주인공의 관: 다른 관과 같은 크기, 뚜껑만 멀쩡하게 옆으로 밀려 있다
HERO = (-2.75, -1.15)
START = (-1.05, -1.75)
coffin(*HERO, 0.30, sink=0.16, lid='off', kind=0, side=-1)


def seg_gap(a, b):
    """두 관의 축 사이 거리(축을 다섯 점으로 본다)."""
    pts = [[(x - math.sin(t) * u, y + math.cos(t) * u) for u in (-0.85, -0.42, 0, 0.42, 0.85)] for x, y, t in (a, b)]
    return min(math.dist(p, q) for p in pts[0] for q in pts[1])


# 나머지 관은 흩어 놓되, 사이로 두 사람이 지날 틈을 남긴다. 머리는 대체로 꺼진 자리를 향한다
laid = [(*HERO, 0.30)]
for want, lo, hi, gap in ((9, -7.4, -2.5, 3.1), (13, -1.1, 0.55, 1.35)):
    got = tries = 0
    while got < want and tries < 6000:
        tries += 1
        x, y = C_R.uniform(-10, 10), C_R.uniform(-10, 10)
        t = math.atan2(x - PIT[0], PIT[1] - y) + C_R.uniform(-0.75, 0.75)
        ends = [(x - math.sin(t) * u, y + math.cos(t) * u) for u in (-1.0, 0, 1.0)]
        if not (lo < edge_a(x, y) < hi) or min(math.hypot(px - PIT[0], py - PIT[1]) for px, py in ends) < 3.1:
            continue
        # 나가는 길과 시작 자리는 비운다
        if any(px * EXIT[0] + py * EXIT[1] > 3 and abs(-px * EXIT[1] + py * EXIT[0]) < 2.3 for px, py in ends) or min(math.dist(p, START) for p in ends) < 1.9:
            continue
        if any(seg_gap((x, y, t), o) < (gap if edge_a(o[0], o[1]) > -2 and lo > -2 else 2.7) for o in laid):
            continue
        laid.append((x, y, t))
        got += 1
print(f'COFFINS {len(laid)}')
for i, (x, y, a) in enumerate(laid[1:]):
    if i % 6 == 4:
        # 발치가 들리거나 머리가 꺼진 관
        coffin(x, y, a, sink=0.02, pitch=C_R.choice((-1, 1)) * C_R.uniform(0.20, 0.34), roll=C_R.uniform(-0.12, 0.12), lid=C_R.choice(('off', 'none')))
    elif i % 5 == 2:
        coffin(x, y, a, sink=C_R.uniform(0.30, 0.38), roll=C_R.uniform(-0.06, 0.06), lid='lean')
    else:
        coffin(x, y, a, sink=C_R.uniform(0.06, 0.26), pitch=C_R.uniform(-0.06, 0.06), roll=C_R.uniform(-0.10, 0.10), lid='off')
put_lantern(A[0] - 1.85, A[1] + 0.05)      # 주인공의 관 머리맡의 등불

# 새로 짠 관: 뚜껑을 덮어 못질까지 마쳤다
NEW = []
for k in range(3):
    b, l = wild.coffin_box(random.Random(500 + k)), wild.coffin_lid(random.Random(510 + k), scratched=False)
    lid = []
    for i in range(4):
        dz = R.uniform(-0.006, 0.006)
        o = wild.apply(wild.bevel(wild.prism(wild.clip_poly(wild.coffin_outline(0.035), -0.426 + 0.215 * i, -0.219 + 0.215 * i), dz, 0.05 + dz), 0.010, 1, 30))
        lid.append(('wild_newwood', wild.move(lumber(o, 1, 0.42), (0, 0, 0.525))))
    NEW.append(proto([('wild_newwood', b[0]), ('wild_iron', b[1]), ('wild_iron', wild.move(l[1], (0, 0, 0.525)))] + lid))
    hide([b[2], l[0]])


def new_coffin(x, y, turn, z=None, lean=None):
    """lean = 세워 기댄 각도(없으면 눕힌다). 세우면 뚜껑이 화면 앞을 보고 발치가 (x, y) 에 닿는다."""
    z = level(x, y) if z is None else z
    if lean is None:
        group(R.choice(NEW), (x, y, z - 0.02), (0, 0, turn))
        for t in (-0.62, 0, 0.62):
            S.block(x - math.sin(turn) * t, y + math.cos(turn) * t, 0.38)
        return
    m = Matrix.Translation((x, y, z - 0.03)) @ Matrix.Rotation(turn, 4, 'Z') @ Matrix.Rotation(lean, 4, 'X') @ Matrix.Translation((0, wild.COFFIN / 2, 0))
    for part, o in R.choice(NEW):
        new = bpy.data.objects.new('new', o.data)
        bpy.context.scene.collection.objects.link(new)
        new.matrix_world = m @ o.matrix_basis
        S.add(part, new)
    S.block(x, y + 0.15, 0.42)

# ── 버려진 수레와 짐 ─────────────────────────────────────────────


def wheel():
    """굴대가 x 축인 바퀴."""
    t = wild.Tubes()
    t.tube([(0, 0.44 * math.cos(math.tau * i / 22), 0.44 * math.sin(math.tau * i / 22)) for i in range(23)], [0.036] * 23, 6, vscale=0.8, cap=False)
    for k in range(8):
        a = math.tau * k / 8 + 0.2
        t.tube([(0, 0.05 * math.cos(a), 0.05 * math.sin(a)), (0, 0.43 * math.cos(a), 0.43 * math.sin(a))], [0.026, 0.021], 5, vscale=0.8, cap=False)
    t.tube([(-0.09, 0, 0), (-0.05, 0, 0), (0.05, 0, 0), (0.09, 0, 0)], [0.05, 0.075, 0.075, 0.05], 8, vscale=0.8)
    band = wild.Tubes()
    band.tube([(0, 0.475 * math.cos(math.tau * i / 22), 0.475 * math.sin(math.tau * i / 22)) for i in range(23)], [0.013] * 23, 4, cap=False)
    return [('wild_wood', t.obj('wheel')), ('wild_iron', band.obj('band'))]


WHEEL = proto(wheel())


def cart(x, y, turn, pitch=-0.22, roll=0.0, off=0, cover=True):
    """두 바퀴 손수레. 끌채가 +y. off = 빠져나간 바퀴 쪽(-1 왼쪽, 1 오른쪽, 0 성함)."""
    items = []
    for k in range(5):
        x0 = -0.47 + 0.188 * k
        items.append(('wild_wood', lumber(wild.board([(x0 + 0.004, -0.85), (x0 + 0.184, -0.85), (x0 + 0.184, 0.85 + R.uniform(-0.05, 0.05)), (x0 + 0.004, 0.85)], 0.52, 0.565, R), 1)))
    for side in (-1, 1):
        for r in range(2):
            if side == off and r == 1:
                continue
            z = 0.60 + 0.15 * r
            items.append(('wild_wood', lumber(wild.board([(side * 0.47 - 0.02, -0.85), (side * 0.47 + 0.02, -0.85), (side * 0.47 + 0.02, 0.80), (side * 0.47 - 0.02, 0.80)], z, z + 0.12, R), 1)))
        for py in (-0.80, 0.0, 0.76):
            items.append(('wild_wood', wild.board([(side * 0.51 - 0.025, py - 0.03), (side * 0.51 + 0.025, py - 0.03), (side * 0.51 + 0.025, py + 0.03), (side * 0.51 - 0.025, py + 0.03)], 0.46, 0.92, R, grain=2)))
    items.append(('wild_wood', wild.board([(-0.46, 0.79), (0.46, 0.79), (0.46, 0.83), (-0.46, 0.83)], 0.58, 0.80, R, grain=0)))
    t = wild.Tubes()
    t.tube([(-0.68, -0.10, 0.46), (0.68, -0.10, 0.46)], [0.035, 0.035], 7)
    for side in (-1, 1):
        t.tube([(side * 0.38, -0.6, 0.50), (side * 0.38, 0.8, 0.50), (side * 0.36, 1.5, 0.52), (side * 0.33, 2.15, 0.56)], [0.036, 0.036, 0.032, 0.026], 7, rough=0.1)
    items.append(('wild_trunk', t.obj('shaft')))
    for side in (-1, 1):
        if side != off:
            for part, o in WHEEL:
                new = bpy.data.objects.new('w', o.data)
                bpy.context.scene.collection.objects.link(new)
                items.append((part, wild.move(new, (side * 0.61, -0.10, 0.46), (R.uniform(0, 1), 0, 0))))
    # 실린 짐
    for sx, sy, s in ((-0.20, -0.52, 1.25), (0.22, -0.45, 1.05), (0.12, 0.02, 1.15), (-0.24, 0.10, 0.95), (0.0, -0.25, 1.1)):
        for part, o in R.choice(SACKS):
            new = bpy.data.objects.new('s', o.data)
            bpy.context.scene.collection.objects.link(new)
            items.append((part, wild.move(new, (sx, sy, 0.55 + (0.22 if sx == 0 else 0)), (R.uniform(-0.3, 0.3), R.uniform(-0.3, 0.3), R.uniform(0, 6)), s)))
    if cover:
        # 짐 위로 덮였다가 한쪽으로 흘러내린 거적
        v, f, uv = [], [], []
        nx, ny, k = 22, 16, R.uniform(0, 40)
        for j in range(ny + 1):
            for i in range(nx + 1):
                s, w = i / nx * 2 - 1, j / ny
                n = noise.noise(Vector((s * 2.2, w * 3.1, k)))
                hang = max(0.0, abs(s) - 0.52) / 0.48
                px = (min(abs(s), 0.52) / 0.52 * 0.52 + 0.05 * smooth(0, 0.3, hang) + 0.05 * hang * n) * (1 if s > 0 else -1)
                pz = 1.06 + 0.11 * n + 0.05 * math.sin(s * 5 + w * 4) - 0.62 * hang * (1.15 if s * (off or 1) > 0 else 0.7) - 0.10 * smooth(0.7, 1.0, w)
                v.append((px, -0.93 + 0.95 * w + 0.05 * n, pz))
                uv.append((s * 0.8, w * 0.9))
        for j in range(ny):
            for i in range(nx):
                q = (j * (nx + 1) + i, j * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i)
                if noise.noise(Vector((i * 0.30, j * 0.34, k))) < 0.44:
                    f.append(q)
        items.append(('wild_canvas', wild.mesh_obj('cover', v, f, [uv[i] for q in f for i in q])))
    group(items, (x, y, level(x, y) - 0.02 - 0.18 * abs(math.sin(roll))), (pitch, roll, turn))
    c, s = math.cos(turn), math.sin(turn)
    for px, py, r in ((0, -0.6, 0.55), (0, 0.0, 0.6), (0, 0.6, 0.5), (0, 1.3, 0.34), (0, 1.9, 0.30)):
        S.block(x + c * px - s * py, y + s * px + c * py, r)


def lay_wheel(x, y, tilt=(0.10, 1.45, 0.4)):
    group(WHEEL, (x, y, level(x, y) + 0.10), tilt)


# 첫째 수레: 굽이에서 바퀴가 빠져 주저앉았다
cart(6.3, -16.9, 0.95, pitch=-0.16, roll=0.34, off=1)
lay_wheel(7.9, -17.9, (0.06, 1.42, 0.7))
put_crate(5.0, -18.0, 0.5, roll=0.05)
put_crate(4.75, -17.7, -0.3, z=level(4.75, -17.7) + 0.36, s=0.92)
S.block(4.9, -17.9, 0.5)
for x, y in ((5.8, -18.5), (4.4, -18.5), (7.4, -15.6)):
    put_sack(x, y)
put_lantern(5.35, -18.05, level(5.0, -18.0) + 0.37, 0.8, 0.2, 200, 1.05)
# 둘째 짐: 둘째 숲길 북쪽 움푹한 자리에 엎어진 수레
cart(1.6, -2.0, -0.85, pitch=0.30, roll=-0.10, off=0, cover=False)
for x, y in ((0.4, -2.7), (0.1, -2.3), (2.9, -2.9)):
    put_sack(x, y, tip=R.uniform(-0.5, 0.5))
put_crate(2.75, -1.6, 1.1)
S.block(2.75, -1.6, 0.4)


def signpost(x, y, turn):
    """글이 닳아 없어진 길표. 널 하나는 떨어져 기대 있다."""
    items = [('wild_wood', wild.board([(-0.055, -0.055), (0.055, -0.055), (0.055, 0.055), (-0.055, 0.055)], -0.1, 1.95, R, grain=2))]
    for z, w0, w1, a in ((1.50, -0.18, 0.92, 0.06), (1.18, -0.80, 0.20, -0.10)):
        o = lumber(upright(wild.board([(w0, -0.11), (w1, -0.10), (w1 + 0.03, 0.02), (w1 - 0.02, 0.11), (w0, 0.11)], 0.055, 0.095, R)), 0)
        items.append(('wild_wood', wild.move(o, (0, 0, z), (0, a, 0))))
        for sx in (-0.03, 0.03):
            items.append(('wild_iron', wild.stud((sx, -0.097, z), (0, -1, 0), 0.016)))
    group(items, (x, y, level(x, y)), (0.05, 0.06, turn))
    S.block(x, y, 0.22)


signpost(12.5, -15.4, 0.25)
top = put_rock(12.05, -15.95, 0.8, 0.35)
candles(12.05, -15.98, 5, 0.18, 0.7, z=top - 0.06)
candles(12.75, -15.9, 7, 0.42, 0.45)
put_sack(13.2, -15.2)
put_staff(13.0, -14.6, 0.16, 1)
lamp(12.3, -16.1, 0.7, 175, 0.85)

# ── 순례자 쉼터 ─────────────────────────────────────────────────

FIRE = (7.1, -4.9)


def campfire(x, y):
    z = level(x, y)
    for k in range(10):
        a = math.tau * k / 10 + R.uniform(-0.12, 0.12)
        put_rock(x + 0.50 * math.cos(a), y + 0.50 * math.sin(a), R.uniform(0.20, 0.30), 0.30)
    t = wild.Tubes()
    for k in range(8):
        a = math.tau * k / 8 + R.uniform(-0.3, 0.3)
        r = R.uniform(0.34, 0.50)
        t.tube([(x + math.cos(a) * r, y + math.sin(a) * r, z + 0.05), (x + math.cos(a) * r * 0.45, y + math.sin(a) * r * 0.45, z + 0.15), (x - math.cos(a) * 0.06, y - math.sin(a) * 0.06, z + R.uniform(0.24, 0.34))],
               [0.056, 0.050, 0.030], 7, rough=0.45, seed=k)
    S.add('wild_char', t.obj('char'))
    ash = shade(ellipsoid((x, y, z), (0.40, 0.40, 0.06)), True)
    wild.box_uv(ash, 0.8)
    S.add('wild_char', ash)
    # 재 속에 남은 불씨
    v, f, uv = [], [], []
    for k in range(90):
        a, d = R.uniform(0, math.tau), 0.34 * math.sqrt(R.random())
        px, py, s = x + math.cos(a) * d, y + math.sin(a) * d, R.uniform(0.016, 0.046)
        pz = z + 0.066 * math.sqrt(max(0, 1 - (d / 0.42) ** 2)) + 0.012 + (R.uniform(0.02, 0.11) if k % 3 == 0 else 0)
        n = len(v)
        for i in range(5):
            b = math.tau * i / 5 + a
            v.append((px + math.cos(b) * s * R.uniform(0.6, 1.2), py + math.sin(b) * s * R.uniform(0.6, 1.2), pz + R.uniform(-0.004, 0.012)))
        f.append(tuple(range(n, n + 5)))
        uv += [((1 - d / 0.34) * R.uniform(0.35, 1.0), 0)] * 5
    S.add('glow_ember', wild.mesh_obj('ember', v, f, uv, smooth=False))
    S.fires.append({'at': (x, y, z + 0.12), 'size': 0.56})      # 꺼져 가는 불길
    lamp(x, y - 0.1, z + 0.40, 300, 1.25, (255, 138, 58), 0.30)
    S.block(x, y, 0.62)


def figure(kind, x, y, turn, s=1.0, r=0.42):
    group(kind, (x, y, level(x, y) - 0.02), (0, 0, turn), s)
    S.block(x, y, r)


def creep(x, y, reach, n, seed):
    """굳은 몸을 타고 오른 뿌리."""
    rng = random.Random(seed)
    t = wild.Tubes()
    for k in range(n):
        a = rng.uniform(0, math.tau)
        p = Vector((x + math.cos(a) * reach * 1.7, y + math.sin(a) * reach * 1.4, level(x, y) - 0.06))
        path = [p]
        h = rng.uniform(0.25, 0.75)
        for i in range(1, 9):
            u = i / 8
            r = reach * (1.7 - 0.86 * smooth(0, 0.55, u) - 0.28 * smooth(0.5, 1, u))
            b = a + 1.3 * u * (1 if k % 2 else -1) + 0.18 * math.sin(i * 1.7 + k)
            path.append(Vector((x + math.cos(b) * r, y + math.sin(b) * r * 0.86, level(x, y) + 0.02 + h * smooth(0.35, 1.0, u) + 0.03 * math.sin(i * 2.1))))
        t.tube(path, [0.034 * (1 - 0.82 * i / 8) + 0.004 for i in range(9)], 6, rough=0.4, seed=seed + k)
    S.add('wild_trunk', t.obj('creep'))


def bench(x, y, a, length=1.35, r=0.20):
    """불가에 끌어다 놓은 통나무 걸상. 톱으로 자른 양 끝이 밝다."""
    t = wild.Tubes()
    n = 7
    pts = [Vector((length * (i / n - 0.5), 0.02 * math.sin(i * 1.3 + x), r * 0.78 + 0.012 * math.sin(i * 0.9 + y))) for i in range(n + 1)]
    t.tube(pts, [r * (1.0 + 0.05 * math.sin(i * 2.1 + x * 3)) for i in range(n + 1)], 13, ureps=3, vscale=0.6, rough=0.13, seed=x, cap=False)
    items = [('wild_trunk', t.obj('bench'))]
    for end in (0, n):
        c, k = pts[end], 13
        v = [tuple(c)] + [(c.x + 0.004 * (1 if end else -1), c.y + math.cos(math.tau * i / k) * r * 0.985, c.z + math.sin(math.tau * i / k) * r * 0.985) for i in range(k)]
        f = [(0, 1 + i, 1 + (i + 1) % k) if end else (0, 1 + (i + 1) % k, 1 + i) for i in range(k)]
        o = wild.mesh_obj('cut', v, f, [(v[q][1] * 0.35 + 0.3, v[q][2] * 0.35 + 0.224) for tri in f for q in tri], smooth=False)
        items.append(('wild_newwood', o))
    # 도끼로 쳐 낸 옹이
    t = wild.Tubes()
    for u, b in ((-0.31, 0.9), (0.22, 2.3)):
        p = Vector((length * u, math.cos(b) * r * 0.8, r * 0.78 + math.sin(b) * r * 0.8))
        t.tube([p, p + Vector((0.03, math.cos(b) * 0.09, math.sin(b) * 0.09))], [0.055, 0.045], 7)
    items.append(('wild_trunk', t.obj('knot')))
    group(items, (x, y, level(x, y) - 0.03), (0, 0, a))
    for k in (-0.4, 0.0, 0.4):
        S.block(x + math.cos(a) * k, y + math.sin(a) * k, 0.34)


def bedroll(x, y, a, z=None):
    """말아서 끈으로 묶은 담요."""
    v, f, uv = [], [], []
    turns, n, wide = 2.6, 40, 0.74
    for i in range(n + 1):
        b = math.tau * turns * i / n
        r = 0.045 + 0.115 * i / n
        for k in range(5):
            u = k / 4 - 0.5
            sag = 0.012 * noise.noise(Vector((u * 5 + x, b, 3)))
            v.append((u * wide + 0.012 * math.sin(b * 1.7), math.cos(b) * (r + sag), max(0.0, 0.155 + math.sin(b) * (r + sag))))
            uv.append((u * 0.5, i / n * 1.4))
    for i in range(n):
        for k in range(4):
            f.append((i * 5 + k, i * 5 + k + 1, i * 5 + k + 6, i * 5 + k + 5))
    t = wild.Tubes()
    for u in (-0.2, 0.2):
        t.tube([(u, math.cos(math.tau * i / 12) * 0.170, 0.155 + math.sin(math.tau * i / 12) * 0.166) for i in range(13)], [0.012] * 13, 4, cap=False)
    group([('wild_canvas', wild.mesh_obj('roll', v, f, [uv[q] for face in f for q in face])), ('wild_trunk', t.obj('tie'))], (x, y, level(x, y) if z is None else z), (0, 0, a))


def leaned_staff(x, y, k, lean, turn):
    """꽂아 두고 간 지팡이."""
    group(STAFFS[k], (x, y, level(x, y)), (lean * math.sin(turn), lean * math.cos(turn), Q.uniform(-0.6, 0.6)))


# 불가의 빈자리 셋. 앉았던 사람들은 길을 더 갔거나, 비석 앞에 서 있다
campfire(*FIRE)
bench(7.6, -3.55, -0.10)
bench(5.1, -4.35, 1.12, 1.25, 0.19)
bench(9.35, -4.45, -1.12, 1.30, 0.21)
fill(7.1, -5.9, 0.35)
bedroll(8.55, -3.25, 0.35)
bedroll(4.55, -3.55, 1.45)
group(SACKS[1], (6.45, -3.35, level(6.45, -3.35) - 0.01), (0, 0, 2.1), 1.15)
group(SACKS[3], (9.95, -3.75, level(9.95, -3.75) - 0.01), (0, 0, 0.6), 1.25)
group(SACKS[2], (4.35, -4.9, level(4.35, -4.9) - 0.01), (0, 0, 4.0), 1.2)
for x, y, k, lean, turn in ((6.75, -3.05, 1, 0.16, 2.2), (6.95, -2.95, 4, 0.10, 0.4), (4.35, -4.15, 3, 0.20, 1.2), (10.05, -4.35, 5, 0.17, 4.9), (8.95, -3.05, 2, 0.12, 5.6)):
    leaned_staff(x, y, k, lean, turn)
group(STAFFS[0], (9.9, -5.2, level(9.9, -5.2) + 0.05), (math.pi / 2 - 0.03, 0, 0.5), 0.98)
# 비어 있는 자리: 지팡이와 보따리만 남았다
for x, y, a in ((2.7, -7.5, 1.1),):
    put_sack(x, y, s=1.15)
    lay_staff(x + 0.35 * math.cos(a), y - 0.55, a)
    S.block(x, y, 0.28)
S.add('wild_log', wild.instance(logs[0], (12.0, -11.4, level(12.0, -11.4) - 0.10), (0, 0, 1.15), 0.72))
for t in (-0.9, -0.3, 0.3, 0.9):
    S.block(12.0 + math.cos(1.15) * t, -11.4 + math.sin(1.15) * t, 0.34)
top = put_rock(1.45, -9.3, 0.95, 0.30)
candles(1.45, -9.35, 6, 0.24, 0.6, z=top - 0.07)
S.block(1.45, -9.3, 0.5)
lamp(1.55, -9.6, 0.7, 150, 0.7)

# ── 무너진 길가 사당 ─────────────────────────────────────────────

SHRINE = (-7.9, 12.75)


def blocks(items, x0, x1, y, depth, z0, top, row=0.32, along='x', drop=0.05):
    """막돌을 줄눈 어긋나게 쌓은 벽. top(u) = 그 자리의 높이."""
    k = 0
    z = z0
    while True:
        u, any_ = x0 - (0.22 if k % 2 else 0.0), False
        while u < x1 - 0.06:
            w = min(R.uniform(0.38, 0.62), x1 - max(u, x0))
            a = max(u, x0)
            w = min(u + w, x1) - a if u < x0 else w
            m = a + w / 2
            if w > 0.10 and z + row * 0.6 < top(m) + R.uniform(-0.10, 0.10) and R.random() > drop * (z > z0 + 0.5):
                o = cuboid(w - 0.014, depth + R.uniform(-0.05, 0.05), row - 0.012)
                at = (m, y + R.uniform(-0.015, 0.015), z) if along == 'x' else (y + R.uniform(-0.015, 0.015), m, z)
                items.append((stone(), wild.move(o, at, (R.uniform(-0.012, 0.012), R.uniform(-0.012, 0.012), (0 if along == 'x' else math.pi / 2) + R.uniform(-0.02, 0.02)))))
                any_ = True
            u = a + w
        z += row
        k += 1
        if not any_ or k > 30:
            return


def arch(items, inner, outer, y0, y1, keep=lambda i: True, tris=700):
    """홍예석. 두 윤곽의 점이 짝을 이룬다."""
    n = len(inner)
    for a in range(2, n - 1, 2):
        b = min(a + 2, n - 1)
        if not keep((a - 2) / (n - 3)):
            continue
        pts = [inner[a], inner[a + 1], inner[b], outer[b], outer[a + 1], outer[a]]
        items.append((stone(), worn(upright(wild.prism(pts[::-1], y0, y1)), 0.04, 0.008, 4, 0.12, tris)))


def shrine(x, y):
    items = []
    for w, d, z0, z1 in ((3.9, 2.7, -0.2, 0.17), (3.2, 2.1, 0.1, 0.36)):
        items.append(('wild_stone', worn(wild.prism([(-w / 2, -d / 2), (w / 2, -d / 2), (w / 2, d / 2), (-w / 2, d / 2)], z0, z1), 0.05, 0.012, 2.4, 0.16, 3000)))
    blocks(items, -1.45, 1.45, 0.86, 0.36, 0.34, lambda u: 2.75 - 0.35 * max(0, u) - 0.5 * max(0, u - 0.7) + 0.2 * noise.noise(Vector((u * 2, 0, 1))))
    blocks(items, -0.62, 0.72, -1.27, 0.36, 0.34, lambda u: 2.55, along='y')
    blocks(items, -0.30, 0.72, 1.27, 0.36, 0.34, lambda u: 0.9 + 0.9 * smooth(0.0, 0.7, u), along='y')
    for side in (-1, 1):
        z = 0.34
        while z < (2.05 if side < 0 else 1.85):
            h = R.uniform(0.28, 0.40)
            items.append((stone(), wild.move(worn(wild.prism([(-0.22, -0.22), (0.22, -0.22), (0.22, 0.22), (-0.22, 0.22)], 0, h - 0.01), 0.038, 0.008, 4, 0.12, 520), (side * 1.20, -0.78, z), (0, 0, R.uniform(-0.04, 0.04)))))
            z += h
    inner, outer = gothic(1.98, 1.98, 1.02, 10), gothic(2.76, 1.98, 1.48, 10)
    arch(items, inner, outer, -0.20 + 0.78, 0.20 + 0.78, lambda t: t > 0.36, 620)
    # 왼쪽 지붕돌만 남았다. 오른쪽 것은 미끄러져 벽에 기대 있다
    slab = lambda w, d: worn(wild.prism([(-w / 2, -d / 2), (w / 2, -d / 2), (w / 2, d / 2), (-w / 2, d / 2)], 0, 0.15), 0.045, 0.014, 2.2, 0.20, 1500)
    items.append(('wild_stone_old', wild.move(slab(1.05, 0.98), (-0.98, -0.42, 2.90), (0.02, -0.66, 0.02))))
    items.append(('wild_stone_old', wild.move(slab(1.10, 0.95), (-0.95, 0.53, 2.90), (-0.03, -0.70, -0.03))))
    items.append(('wild_stone_old', wild.move(slab(1.30, 1.10), (2.02, -0.10, 0.62), (0.05, 1.02, 0.12))))
    items.append(('wild_stone', wild.move(worn(wild.prism([(-0.70, -0.42), (0.70, -0.42), (0.70, 0.45), (-0.70, 0.45)], 0, 0.42), 0.045, 0.010, 3, 0.12, 1400), (0, 0.22, 0.34))))
    items.append(('wild_statue', wild.instance(statue[0], (0, 0.24, 0.75), (0, 0, 0), 0.92)))
    # 지붕과 기둥을 움켜쥔 뿌리
    t = wild.Tubes()
    for k, pts in enumerate((((-2.35, 1.70, 1.5), (-2.05, 1.25, 2.25), (-1.72, 0.80, 2.62), (-1.35, 0.2, 2.78), (-1.52, -0.55, 2.45), (-1.50, -0.98, 1.7), (-1.42, -1.04, 0.9), (-1.62, -1.35, 0.25), (-1.95, -1.9, -0.10)),
                             ((-2.35, 1.75, 2.3), (-1.85, 1.35, 2.95), (-1.05, 0.90, 3.12), (-0.5, 0.1, 3.36), (-0.62, -0.75, 3.02), (-0.86, -1.06, 2.42), (-1.02, -1.08, 1.6), (-0.98, -1.12, 0.7), (-0.80, -1.45, 0.25), (-0.72, -2.0, -0.08)),
                             ((-2.30, 1.80, 1.9), (-1.35, 1.50, 2.85), (-0.35, 1.05, 3.06), (0.35, 0.72, 2.75), (0.62, 0.55, 2.0), (0.66, 0.50, 1.2), (0.82, 0.25, 0.62), (1.0, -0.4, 0.40)),
                             ((-2.40, 1.65, 0.9), (-2.15, 1.05, 1.65), (-1.90, 0.60, 1.80), (-1.62, 0.1, 1.5), (-1.66, -0.35, 0.8), (-1.9, -0.8, 0.25), (-2.4, -1.3, -0.08)),
                             ((-2.35, 1.70, 1.9), (-1.85, 1.05, 2.55), (-1.45, 0.3, 2.70), (-1.20, -0.6, 2.72), (-0.95, -1.03, 2.62), (-0.25, -1.03, 2.86), (0.22, -1.05, 2.60), (0.35, -1.08, 2.1), (0.30, -1.06, 1.75)))):
        p = spline(pts, 0.22)
        n = len(p) - 1
        r0 = (0.125, 0.145, 0.085, 0.10, 0.075)[k]
        p = [q + 0.035 * Vector((noise.noise(q * 1.9 + Vector((k * 5, 0, 0))), 0, noise.noise(q * 1.9 + Vector((0, k * 5, 0))))) for q in p]
        t.tube(p, [r0 * (1 - 0.72 * i / n) + 0.008 for i in range(n + 1)], 8, ureps=2, vscale=0.6, rough=0.45, seed=k * 3.1)
        for _ in range(3):
            i = R.randrange(n // 4, n - 2)
            q = wild.wander(R, p[i], (R.uniform(-1, 1), -0.5, -0.8), R.uniform(0.35, 0.9), 6, 0.35, (0, 0, -2.4))
            t.tube(q, [r0 * 0.30 * (1 - 0.85 * j / 6) + 0.003 for j in range(7)], 5, rough=0.4, seed=k)
    items.append(('wild_trunk', t.obj('grip')))
    # 굴러떨어진 돌
    for bx, by, a in ((2.4, -0.9, 0.5), (1.75, -1.75, 1.2), (2.9, 0.3, 0.2), (-2.6, -0.6, 0.8), (0.95, -1.72, 0.3)):
        items.append((stone(), wild.move(cuboid(R.uniform(0.34, 0.55), R.uniform(0.30, 0.42), 0.30), (bx, by, -0.05), (R.uniform(-0.2, 0.2), R.uniform(-0.25, 0.25), a))))
    group(items, (x, y, 0.0))
    for bx in np.arange(-1.9, 1.95, 0.45):
        for by in (-1.0, -0.4, 0.2, 0.8):
            S.block(x + float(bx), y + by, 0.36)
    for bx, by in ((2.4, -0.9), (1.75, -1.75), (2.9, 0.3), (-2.6, -0.6)):
        S.block(x + bx, y + by, 0.30)


shrine(*SHRINE)
x, y = SHRINE
grip = wild.tree(377, 8.4, 0.62, (-0.42, 0.16), 'oak', 12, 0.8, near=True)
S.add('wild_trunk', wild.move(grip[0], (x - 2.35, y + 1.75, level(x - 2.35, y + 1.75) - 0.05)))
S.add('wild_bough', wild.move(grip[1], (x - 2.35, y + 1.75, level(x - 2.35, y + 1.75) - 0.05)))
S.block(x - 2.35, y + 1.75, 0.9, shots=True)
candles(x - 0.55, y - 1.14, 9, 0.34, 0.55, z=0.17, flat=0.28)
candles(x + 0.62, y - 1.14, 9, 0.36, 0.55, z=0.17, flat=0.28)
candles(x, y - 0.82, 8, 0.55, 0.65, z=0.36, flat=0.22)
candles(x - 0.1, y - 1.75, 16, 0.95, 0.35, flat=0.30)
candles(x - 2.35, y - 1.55, 7, 0.36, 0.45)
lamp(x, y - 1.35, 0.95, 320, 1.10)
lamp(x, y - 0.35, 1.15, 120, 0.85)
fill(x + 2.1, y - 3.5)
lay_staff(x + 1.45, y - 2.95, 0.3)
put_staff(x - 2.75, y - 1.9, 0.14, 3)
put_staff(x - 3.1, y - 1.5, 0.20, 5)
put_sack(x - 2.95, y - 2.35)
cairn(x + 3.3, y - 1.35, 5, 0.50)
S.block(x + 3.3, y - 1.35, 0.35)

# ── 순례자가 들여다보는 비석 ─────────────────────────────────────

SPOTS = []      # (설 자리로 고른 곳, 바라보는 곳). 걷는 칸이 정해진 뒤 그 둘레에서 몸이 서는 자리를 고른다


def carving(w, z0, z1, front):
    """닳아 읽히지 않는 이름들. 줄마다 짧은 획 몇이 한 글자다."""
    v, f = [], []

    def stroke(xa, za, xb, zb, r=0.0058):
        d = Vector((xb - xa, zb - za)).normalized() * r
        m = len(v)
        v.extend([(xa - d.y, front, za + d.x), (xa + d.y, front, za - d.x), (xb + d.y, front, zb - d.x), (xb - d.y, front, zb + d.x)])
        f.append((m, m + 1, m + 2, m + 3))

    z = z1
    while z > z0:
        x = -w / 2 + R.uniform(0, 0.05)
        while x < w / 2 - 0.04:
            # 글자가 떨어져 나간 자리
            if noise.noise(Vector((x * 3.1, z * 4.3, w * 40))) < 0.22:
                h = 0.062
                stroke(x, z, x + R.uniform(-0.006, 0.006), z - h)
                if R.random() < 0.7:
                    stroke(x, z - R.uniform(0, 0.5) * h, x + 0.032, z - R.uniform(0.2, 1.0) * h)
                if R.random() < 0.5:
                    stroke(x + 0.032, z - R.uniform(0, 0.3) * h, x + 0.030, z - h)
            x += R.uniform(0.050, 0.066) + (0.045 if R.random() < 0.2 else 0)
        z -= 0.112
    return wild.mesh_obj('carving', v, f, [(0, 0)] * 4 * len(f)) if f else None


def stele(x, y, turn, kind, tilt=(0.0, 0.0), stand=(0.95, -0.5)):
    """길가 비석. 앞(-y)이 글 쪽. 순례자는 글을 비켜 앞쪽 옆에 서므로 화면에서 비석도 사람도 가리지 않는다."""
    items = []
    part = ('wild_stone', 'wild_stone_old', 'wild_stone')[kind]
    if kind == 0:       # 둥근 머리
        w, h = 0.80, 1.42
        pts = [(-w / 2, -0.1), (w / 2, -0.1)] + [(math.cos(a) * w / 2, h - 0.34 + math.sin(a) * 0.34) for a in np.linspace(0, math.pi, 11)]
    elif kind == 1:     # 뾰족한 머리
        w, h = 0.74, 1.55
        pts = [(-w / 2, -0.1), (w / 2, -0.1), (w / 2, 1.02), (w * 0.40, 1.22), (w * 0.22, 1.42), (0, h), (-w * 0.22, 1.42), (-w * 0.40, 1.22), (-w / 2, 1.02)]
    else:               # 윗동이 부러짐
        w, h = 0.88, 1.12
        pts = [(-w / 2, -0.1), (w / 2, -0.1), (w / 2, 0.72), (w * 0.27, 0.86), (w * 0.10, 0.80), (-w * 0.12, 1.04), (-w * 0.30, 1.00), (-w / 2, h)]
    items.append((part, wild.move(worn(upright(wild.prism(pts, -0.12, 0.12)), 0.032, 0.010, 3.4, 0.16, 1700), (0, 0, 0.16))))
    top = {0: 1.02, 1: 1.02, 2: 0.66}[kind]
    marks = carving(w * 0.74, 0.30, top + 0.16, -0.129)
    if marks:
        items.append(('wild_carve', marks))
    if kind < 2:        # 머리의 둥근 표지: 해도 달도 아닌 빈 고리
        t = wild.Tubes()
        cz = 1.34 if kind == 0 else 1.40
        t.tube([(0.115 * math.cos(math.tau * i / 18), -0.120, cz + 0.115 * math.sin(math.tau * i / 18)) for i in range(19)], [0.020] * 19, 6, cap=False)
        ring = t.obj('ring')
        wild.box_uv(ring, 0.6)
        items.append((part, ring))
    items.append(('wild_stone', worn(wild.prism([(-w / 2 - 0.14, -0.27), (w / 2 + 0.14, -0.27), (w / 2 + 0.14, 0.25), (-w / 2 - 0.14, 0.25)], -0.2, 0.17), 0.045, 0.012, 3, 0.18, 800)))
    group(items, (x, y, level(x, y) - 0.03), (tilt[0], tilt[1], turn))
    if kind == 2:
        o = worn(wild.prism([(-0.40, -0.17), (0.12, -0.22), (0.40, 0.02), (0.22, 0.20), (-0.36, 0.19)], 0, 0.22), 0.035, 0.012, 3.4, 0.16, 700)
        S.add('wild_stone', wild.move(o, (x + 0.98, y - 0.28, level(x + 0.98, y - 0.28) - 0.05), (0.12, -0.10, 0.7)))
        S.block(x + 0.98, y - 0.28, 0.26)
    c, s = math.cos(turn), math.sin(turn)
    for t in (-0.28, 0.28):
        S.block(x + c * t, y + s * t, 0.30)
    side = -1 if stand[0] > 0 else 1
    candles(x + side * 0.42, y - 0.40, 5, 0.24, 0.7, flat=0.5)
    lamp(x + 0.15 * side, y - 0.62, 0.62, 165, 0.95)
    SPOTS.append(((x + stand[0], y + stand[1]), (x, y)))


def barrow(x, y, a):
    """돌무덤: 사람 하나 길이로 쌓은 막돌 더미."""
    c, s = math.cos(a), math.sin(a)
    for u in (-0.75, -0.4, -0.05, 0.3, 0.65):
        for v in (-0.24, 0.10):
            put_rock(x + c * u - s * v + R.uniform(-0.05, 0.05), y + s * u + c * v, R.uniform(0.36, 0.50), 0.30)
    for u in (-0.5, -0.1, 0.35):
        o = R.choice(rocks)
        k = R.uniform(0.34, 0.46) / max(o['size'][0], o['size'][1]) * 1.5
        S.add('wild_rock', wild.instance(o, (x + c * u, y + s * u, level(x, y) + 0.13), (R.uniform(-0.2, 0.2), R.uniform(-0.2, 0.2), R.uniform(0, 6)), k))
    for u in (-0.6, 0, 0.6):
        S.block(x + c * u, y + s * u, 0.40)


# 쉼터의 셋
stele(2.45, -10.75, 0.42, 0, (0.03, -0.07), (0.98, -0.45))
stele(10.95, -5.70, -0.38, 1, (-0.02, 0.05), (-0.98, -0.45))
stele(11.75, -8.60, -0.44, 2, (0.04, 0.03), (-0.98, -0.45))
barrow(12.55, -7.25, 0.25)
put_staff(13.2, -7.0, 0.14, 3)
# 사당의 넷: 둘은 제단 앞, 둘은 길가 비석
sx, sy = SHRINE
SPOTS.append(((sx - 0.95, sy - 2.45), (sx - 0.35, sy - 1.45)))
SPOTS.append(((sx + 0.80, sy - 2.50), (sx + 0.25, sy - 1.45)))
fill(sx - 0.1, sy - 3.4, 0.40, 140)
stele(-12.15, 8.75, 0.44, 1, (0.02, 0.09), (0.98, -0.45))
stele(-1.75, 7.75, -0.42, 0, (0.03, 0.06), (-0.98, -0.45))
barrow(-12.9, 7.35, 1.2)

def headroom(x, y, crown=True, into=-0.15):
    """이 자리에 선 물건이 뒤쪽(화면 위쪽) 걷는 자리를 가리지 않는 가장 큰 높이. crown = 옆으로 뻗은 가지까지 따진다(가지는 높이 달려 가까운 바닥은 가리지 않는다).

    into = 걷는 자리의 가장자리를 이만큼까지는 덮어도 되는 폭(음수가 바깥)."""
    best = 99.0
    for u, k in ((-2.4, 0.80), (-1.6, 0.66), (-0.7, 0.577), (0.0, 0.577), (0.7, 0.577), (1.6, 0.66), (2.4, 0.80)):
        if abs(u) > 1 and not crown:
            continue
        t = 4.0 if abs(u) > 1 else 0.4
        while t < 23:
            if edge(x + u, y + t) < -into:
                best = min(best, (t - 0.2) * k)
                break
            t += 0.4
    for kx, ky in SIGHT:
        if abs(kx - x) < (2.0 if crown else 1.2) and 0 < ky - y < 20:
            best = min(best, max(0.3, (ky - y - 0.5) * 0.577))
    return best


# 나무로 가리지 않을 볼거리: 사당, 비석, 수레, 길표, 새 무덤, 널 더미
SIGHT = [SHRINE, (SHRINE[0] - 1.5, SHRINE[1] - 1), (SHRINE[0] + 1.5, SHRINE[1] - 1), (6.3, -16.9), (1.6, -2.0), (12.5, -15.4), (-7.3, 20.6), (-8.95, 26.1), (12.6, 26.2), (12.55, -7.25), (-12.9, 7.35)]
SIGHT += [look for _, look in SPOTS] + [(p[0], p[1]) for p in PITS[1:]] + [(m[0], m[1]) for m in MOUNDS]


# ── 성문으로 오르는 길 ───────────────────────────────────────────

# 두고 간 지팡이가 길가에 꽂혀 있고, 성문에 가까울수록 초와 짐이 촘촘하다
NOOK = (-2.6, 13.6)
cairn(*NOOK, 6, 0.62)
S.block(*NOOK, 0.42)
candles(NOOK[0], NOOK[1] - 0.55, 12, 0.60, 0.5)
lamp(NOOK[0], NOOK[1] - 0.7, 0.6, 185, 0.9)
for k, (dx, dy) in enumerate(((-0.75, 0.25), (-0.45, 0.5), (0.35, 0.55), (0.8, 0.2), (1.05, 0.45))):
    put_staff(NOOK[0] + dx, NOOK[1] + dy, R.uniform(0.05, 0.22), k)
lit = 0
for i, p in enumerate(LINE[:-1]):
    if not 9.5 < p.y < 19.5:
        continue
    d = (LINE[i + 1] - p).normalized()
    n = Vector((-d.y, d.x))
    want = 0.30 + 0.45 * smooth(10, 18, p.y)
    for side in (-1, 1):
        if R.random() > want:
            continue
        for reach in (1.5, 1.8, 2.1, 2.4, 2.7):
            q = p + n * side * (reach + R.uniform(0, 0.25))
            if -0.35 < edge(*q) < 0.55:
                break
        else:
            continue
        if any(math.hypot(q.x - c[0], q.y - c[1]) < c[2] + 0.30 for c in S.walk) or road(*q) < 1.45:
            continue
        kind = R.random() if headroom(q.x, q.y, False) > 2.0 else R.uniform(0.40, 1.0)
        if kind < 0.40:
            put_staff(q.x, q.y, R.uniform(0.04, 0.24))
        elif kind < 0.60:
            put_sack(q.x, q.y)
        elif kind < 0.68:
            put_crate(q.x, q.y, R.uniform(0, 3))
            S.block(q.x, q.y, 0.34)
        elif kind < 0.76:
            cairn(q.x, q.y, R.randint(3, 5), R.uniform(0.32, 0.46))
            S.block(q.x, q.y, 0.26)
        else:
            top = put_rock(q.x, q.y, R.uniform(0.55, 0.8), 0.32)
            candles(q.x, q.y - 0.04, R.randint(3, 6), 0.16, 0.6, z=top - 0.06)
            candles(q.x, q.y - 0.45, R.randint(2, 6), 0.32, 0.4)
            S.block(q.x, q.y, 0.34)
            lit += 1
            if lit % 3 == 1:
                lamp(q.x, q.y - 0.4, 0.6, 165, 0.85)
print(f'WAYSIDE lamps={lit}')

# ── 성문 ─────────────────────────────────────────────────────────


def scratches(w, z0, z1, front, count, clear_x=0.0):
    """문 바깥쪽을 긁어 댄 손톱자국. 서너 줄이 한 손이다."""
    v, f, laid = [], [], []
    got = tries = 0
    while got < count and tries < 9000:
        tries += 1
        x, z = R.gauss(0, w * 0.30), z0 + (z1 - z0) * R.betavariate(1.9, 2.1)
        # 손자국끼리는 거의 겹치지 않고, 자물쇠 판 둘레는 비운다
        if abs(x) > w / 2 - 0.16 or (abs(x) < 0.30 and 1.30 < z < 2.35) or any(abs(x - q[0]) < 0.21 and abs(z - q[1]) < 0.30 for q in laid):
            continue
        laid.append((x, z))
        slant, length = R.gauss(-0.25 if x > 0 else 0.25, 0.30), R.uniform(0.20, 0.50)
        gap = R.uniform(0.046, 0.062)
        for k in range(R.choice((3, 4, 4))):
            n, m = 6, len(v)
            lx, lz, ll = x + (k - 1.5) * gap, z + R.uniform(-0.03, 0.03) - 0.02 * abs(k - 1.5), length * R.uniform(0.65, 1.05)
            for i in range(n + 1):
                t = i / n
                half = 0.0100 * math.sin(math.pi * min(1, t * 1.15 + 0.06)) * (0.8 + 0.35 * math.sin(t * 11 + k * 2 + got)) + 0.0020
                cx, cz = lx + slant * ll * t + 0.010 * math.sin(t * 7 + got), lz - ll * t
                v += [(cx - half, front, cz), (cx + half, front, cz)]
            f += [(m + 2 * i, m + 2 * i + 2, m + 2 * i + 3, m + 2 * i + 1) for i in range(n)]
        got += 1
    return wild.mesh_obj('claws', v, f, [(0.2, 0.2)] * 4 * len(f))


def gate_board(ob, width, height):
    """옆면은 널결을 남기고, 앞뒷면은 열두 장을 한 번에 펼쳐 왕관을 문틈에 맞춘다."""
    lumber(ob, 2, 0.36)
    me = ob.data
    uv = me.uv_layers['uv'].data
    for face in me.polygons:
        if abs(face.normal.y) < 0.49:
            continue
        for i in face.loop_indices:
            x, _, z = me.vertices[me.loops[i].vertex_index].co
            # 홍예가 위를 덮으므로 왕관은 맨 위 경첩 바로 위까지 내린다.
            uv[i].uv = (0.5 + 0.99 * x / width, 0.12 + 0.92 * z / height)
    return ob


def gate_moulding(ob, spring):
    """문설주에서 홍예 꼭대기까지 가시덩굴 띠를 잇는다. 좌우는 거울상이다."""
    me = ob.data
    uv = me.uv_layers['uv'].data
    # 두 고딕 원호의 중심을 가운데로 맞추고, 폭은 기둥의 0.525에서 꼭대기의 0.62까지 늘린다.
    coords = []
    for vertex in me.vertices:
        x, y, z = ob.matrix_basis @ vertex.co
        dx, dz = abs(x) + 0.50, max(z - spring, 0.0)
        angle = math.atan2(dz, dx)
        bend = math.sin(angle) ** 2
        across = (math.hypot(dx, dz) - 2.15 + 0.05 * bend) / (0.525 + 0.095 * bend)
        u = 0.04 + 0.92 * across + max(0.0, y + 0.31) * 1.75
        v = 2 * angle / 1.36 + min(z - spring, 0.0) / 1.60
        coords.append((u, v))
    for i, loop in enumerate(me.loops):
        uv[i].uv = coords[loop.vertex_index]
    return ob


def great_gate(x, y):
    """벽 없이 홀로 선 성문. 앞(-y)이 숲 쪽, 곧 갇힌 사람들이 두드리던 바깥면이다."""
    items = []
    W, SPRING, RISE = 3.30, 2.45, 2.05
    inner, outer, crown = gothic(W, SPRING, RISE, 12), gothic(W + 1.05, SPRING, RISE + 0.62, 12), gothic(W + 1.75, SPRING, RISE + 1.02, 12)
    # 문짝: 한 짝에 널 여섯
    for k in range(12):
        x0, x1 = -W / 2 + W * k / 12, -W / 2 + W * (k + 1) / 12
        a, b = (0.004, 0.004) if k not in (5, 6) else ((0.004, 0.016) if k == 5 else (0.016, 0.004))
        pts = wild.clip_poly(inner, x0 + a, x1 - b)
        foot = R.uniform(0.0, 0.05)
        pts = [(px, max(py, foot)) for px, py in pts]
        o = upright(wild.apply(wild.bevel(wild.prism(pts, -0.07, 0.03 + R.uniform(-0.005, 0.005)), 0.012, 1, 30)))
        items.append(('wild_door', gate_board(o, W, SPRING + RISE)))
    # 쇠 띠: 끝이 창날처럼 벌어진 경첩띠 넷과 못
    for z in (0.42, 1.28, 2.14, 2.98):
        lim = W / 2 - 0.05 if z < SPRING else W / 2 - 0.30
        for side in (-1, 1):
            pts = [(side * 0.10, z - 0.035), (side * 0.20, z - 0.085), (side * 0.30, z - 0.050), (side * lim, z - 0.062), (side * lim, z + 0.062), (side * 0.30, z + 0.050), (side * 0.20, z + 0.085), (side * 0.10, z + 0.035)]
            o = upright(wild.apply(wild.bevel(wild.prism(pts if side > 0 else pts[::-1], 0.030, 0.062), 0.010, 1, 30)))
            wild.box_uv(o, 0.6, (R.random(), R.random()))
            items.append(('wild_gate_strap', o))
            for k in range(6):
                items.append(('wild_gate_brass', wild.stud((side * (0.32 + (lim - 0.40) * k / 5), -0.064, z), (0, -1, 0), 0.034)))
    # 띠 사이의 못 줄
    for z in (0.85, 1.71, 2.56):
        for k in range(12):
            px = -W / 2 + W * (k + 0.5) / 12
            if abs(px) < W / 2 - (0.05 if z < SPRING else 0.25):
                items.append(('wild_gate_brass', wild.stud((px, -0.034, z), (0, -1, 0), 0.022)))
    # 자물쇠 판과 손잡이 고리
    o = upright(wild.apply(wild.bevel(wild.prism([(-0.17, 1.36), (0.17, 1.36), (0.20, 1.62), (0.14, 1.92), (-0.14, 1.92), (-0.20, 1.62)], 0.030, 0.078), 0.014, 2, 30)))
    wild.box_uv(o, 0.8)
    items.append(('wild_gate_strap', o))
    hole = [(math.cos(a) * 0.036, 1.665 + math.sin(a) * 0.036) for a in np.linspace(-0.9, math.pi + 0.9, 9)] + [(-0.040, 1.54), (0.040, 1.54)]
    items.append(('wild_void', upright(wild.prism(hole, 0.070, 0.0800))))
    for sx, sz in ((-0.13, 1.42), (0.13, 1.42), (-0.10, 1.86), (0.10, 1.86)):
        items.append(('wild_gate_brass', wild.stud((sx, -0.079, sz), (0, -1, 0), 0.022)))
    t = wild.Tubes()
    for side in (-1, 1):
        c = Vector((side * 0.52, -0.105, 1.52))
        t.tube([c + Vector((0.135 * math.sin(math.tau * k / 18), -0.030 * (1 - math.cos(math.tau * k / 18)) / 2, 0.135 * math.cos(math.tau * k / 18))) for k in range(19)], [0.020] * 19, 7, cap=False)
        items.append(('wild_gate_brass', wild.stud((side * 0.52, -0.036, 1.655), (0, -1, 0), 0.062)))
    items.append(('wild_gate_brass', t.obj('ring')))
    marks = scratches(W, 0.62, 3.0, -0.0375, 62)
    wild.box_uv(marks, 0.8)
    items.append(('wild_gate_scratch', marks))
    items.append(('wild_void', upright(wild.prism([(px * 0.99, py) for px, py in inner], -0.16, -0.10))))
    # 문틀: 안쪽 홍예, 한 단 물러난 바깥 홍예
    for ring0, ring1, y0, y1, tris in ((inner, outer, -0.34, 0.34, 900), (outer, crown, -0.40, 0.20, 700)):
        first = len(items)
        arch(items, ring0, ring1, y0, y1, tris=tris)
        for side in (-1, 1):
            a, b = abs(ring0[0][0]), abs(ring1[0][0])
            z = 0.10
            while z < SPRING - 0.04:
                h = min(R.uniform(0.34, 0.50), SPRING - z)
                o = worn(wild.prism([(-(b - a) / 2, -y1), ((b - a) / 2, -y1), ((b - a) / 2, -y0), (-(b - a) / 2, -y0)], 0, h - 0.012), 0.045, 0.010, 3.4, 0.14, 700)
                items.append((stone(), wild.move(o, (side * (a + b) / 2, 0, z), (0, 0, R.uniform(-0.015, 0.015)))))
                z += h
        if ring0 is inner:
            for i in range(first, len(items)):
                items[i] = ('wild_gate_arch', gate_moulding(items[i][1], SPRING))
    # 홍예 위에 남은 성벽 한 조각. 위와 옆이 허물어졌다
    def half(z):
        """바깥 홍예의 반폭(그 높이에서)."""
        if z < SPRING:
            return crown[1][0]
        for p, q in zip(crown[2:], crown[3:]):
            if p[1] <= z <= q[1]:
                return p[0] + (q[0] - p[0]) * (z - p[1]) / max(1e-6, q[1] - p[1])
        return 0.0
    reach = lambda z: (4.05 - 0.10 * z if z < 1.9 else 3.35 - 0.10 * z) + 0.45 * noise.noise(Vector((z * 1.1, 3, 0))) if z < 3.7 else 3.0 - 0.55 * (z - 3.7)
    row, k = 0.36, 0
    while 0.10 + k * row < 5.35:
        z = 0.10 + k * row
        for side in (-1, 1):
            end = reach(z) + (0.25 if side > 0 else -0.10) * math.sin(z * 2.2) - (0.35 * max(0, z - 5.2) if side < 0 else 0.9 * max(0, z - 4.6))
            u = max(half(z), half(z + row)) - (0.10 if k % 2 else 0) if z < SPRING + RISE + 1.0 else (0.0 if k % 2 else -0.22)
            u = max(u, 0.0 if side > 0 or z < SPRING + RISE + 1.0 else 0.2)
            while u < end - 0.10:
                w = min(R.uniform(0.42, 0.72), end - u + 0.12)
                items.append((stone(), wild.move(cuboid(w - 0.014, 0.74 + R.uniform(-0.05, 0.05), row - 0.012), (side * (u + w / 2), 0.02 + R.uniform(-0.02, 0.02), z), (R.uniform(-0.012, 0.012), R.uniform(-0.015, 0.015), R.uniform(-0.02, 0.02)))))
                u += w
        k += 1
    # 문턱 두 단
    for w, y0, y1, z1 in ((6.0, -1.72, -1.10, 0.085), (4.9, -1.12, -0.56, 0.175), (4.9, -0.58, 0.05, 0.180)):
        u = -w / 2 + R.uniform(-0.1, 0.1)
        while u < w / 2 - 0.2:
            b = min(R.uniform(0.62, 1.15), w / 2 - u + 0.1)
            o = worn(wild.prism([(-b / 2 + 0.010, y0), (b / 2 - 0.010, y0), (b / 2 - 0.010, y1), (-b / 2 + 0.010, y1)], -0.25, z1), 0.045, 0.012, 2.8, 0.16, 620)
            items.append((stone(), wild.move(o, (u + b / 2, R.uniform(-0.03, 0.03), R.uniform(-0.016, 0.008)), (R.uniform(-0.010, 0.010), R.uniform(-0.012, 0.012), R.uniform(-0.012, 0.012)))))
            u += b
    items.append(('wild_stone', worn(wild.prism([(-2.4, -0.1), (2.4, -0.1), (2.4, 0.5), (-2.4, 0.5)], -0.25, 0.15), 0.08, 0.012, 2.6, 0.1, 600)))
    # 양옆의 부러진 여덟모 기둥
    for side, tall in ((-1, 6), (1, 3)):
        px, py = side * 5.05, -0.35
        octo = lambda r: [(math.cos(math.tau * (i + 0.5) / 8) * r, math.sin(math.tau * (i + 0.5) / 8) * r) for i in range(8)]
        items.append(('wild_stone', wild.move(worn(wild.prism([(-0.62, -0.62), (0.62, -0.62), (0.62, 0.62), (-0.62, 0.62)], -0.2, 0.30), 0.05, 0.012, 2.6, 0.18, 1500), (px, py, 0))))
        items.append(('wild_stone', wild.move(worn(wild.prism(octo(0.52), 0, 0.17), 0.045, 0.010, 3, 0.12, 900), (px, py, 0.29))))
        z = 0.45
        for i in range(tall):
            h = R.uniform(0.50, 0.62)
            items.append((stone(), wild.move(worn(wild.prism(octo(0.41), 0, h - 0.014), 0.045, 0.010, 3, 0.30 if i == tall - 1 else 0.13, 1000), (px + R.uniform(-0.015, 0.015), py, z), (0, 0, R.uniform(-0.05, 0.05)))))
            z += h
    for bx, by, rot, L in ((6.4, -1.45, (0.0, math.pi / 2, 0.5), 0.75), (7.1, -0.55, (0.0, math.pi / 2, -0.35), 0.60)):
        o = worn(wild.prism([(math.cos(math.tau * i / 8) * 0.41, math.sin(math.tau * i / 8) * 0.41) for i in range(8)], -L / 2, L / 2), 0.045, 0.012, 3, 0.20, 1000)
        items.append(('wild_stone_old', wild.move(o, (bx, by, 0.34), rot)))
    group(items, (x, y, 0.0))
    for bx in np.arange(-5.4, 5.45, 0.45):
        S.block(x + float(bx), y, 0.62)
    for bx in np.arange(-2.6, 2.65, 0.45):
        S.block(x + float(bx), y - 0.85, 0.45)
    for bx, by in ((6.4, -1.45), (7.1, -0.55)):
        S.block(x + bx, y + by, 0.55)


great_gate(*GATE)


def pave(x, y, w, d):
    """성문 앞에 남은 포석 한 장. 바닥과 거의 같은 높이라 걸어 다닌다."""
    j = lambda k: R.uniform(-0.055, 0.055) * k
    pts = [(-w / 2 + j(1), -d / 2 + j(1)), (R.uniform(-0.1, 0.1) * w, -d / 2 + j(0.7)), (w / 2 + j(1), -d / 2 + j(1)), (w / 2 + j(1), d / 2 + j(1)), (R.uniform(-0.1, 0.1) * w, d / 2 + j(0.7)), (-w / 2 + j(1), d / 2 + j(1))]
    o = wild.apply(wild.bevel(wild.prism(pts, -0.16, 0.0), 0.030, 2, 30))
    wild.box_uv(shade(o, False), 0.50, (R.random(), R.random()))
    S.add(stone(), wild.move(o, (x, y, 0.014 + R.uniform(-0.010, 0.008)), (R.uniform(-0.010, 0.010), R.uniform(-0.010, 0.010), R.uniform(-0.05, 0.05))))


# 문 앞은 넓게 깔려 있고, 멀어질수록 흙에 묻혀 몇 장만 남는다
y = GATE[1] - 1.80
while y > 25.6:
    d = R.uniform(0.50, 0.82)
    near = smooth(27.0, 34.2, y)
    half = 1.7 + 1.9 * near
    x = GATE[0] - half + R.uniform(-0.4, 0.2)
    while x < GATE[0] + half:
        w = R.uniform(0.55, 1.25)
        off = abs(x + w / 2 - GATE[0]) / half
        n = noise.noise(Vector((x * 0.45 + 4, y * 0.42, 9)))
        if R.random() < 0.05 + 1.05 * near - 0.75 * off * off + 0.9 * n:
            pave(x + w / 2, y - d / 2, w - R.uniform(0.04, 0.09), d - R.uniform(0.04, 0.08))
        x += w
    y -= d

# 문 앞까지 와서 멈춘 사람들과 그들이 켜 둔 초
gx, gy = GATE
figure(SLUMP, gx - 2.80, gy - 0.80, 0.18)
figure(SLUMP, gx + 2.75, gy - 0.78, -0.25, 0.97)
figure(KNEEL, gx - 1.75, gy - 1.98, math.pi - 0.20, 1.02)
figure(KNEEL, gx + 1.95, gy - 1.94, math.pi + 0.28, 0.98)
creep(gx - 2.80, gy - 0.80, 0.40, 5, 31)
creep(gx - 1.75, gy - 1.98, 0.40, 5, 32)
fill(gx - 1.75, gy - 2.9)
fill(gx + 1.95, gy - 2.9)
candles(gx - 1.95, gy - 1.42, 13, 0.62, 0.5, z=0.07, flat=0.30)
candles(gx + 1.95, gy - 1.42, 13, 0.62, 0.5, z=0.07, flat=0.30)
candles(gx - 1.45, gy - 0.72, 7, 0.55, 0.6, z=0.17, flat=0.22)
candles(gx + 1.35, gy - 0.72, 7, 0.55, 0.6, z=0.17, flat=0.22)
candles(gx - 3.4, gy - 1.55, 9, 0.55, 0.45)
candles(gx + 3.5, gy - 1.45, 9, 0.55, 0.45)
lamp(gx - 1.75, gy - 1.35, 0.75, 270, 1.0)
lamp(gx + 1.75, gy - 1.35, 0.75, 270, 1.0)
lamp(gx, gy - 3.2, 3.6, 420, 0.55, (112, 142, 205), 0.0)      # 문 앞면에 되비친 달빛
for dx, dy, k in ((-4.35, -1.62, 1), (-3.2, -1.45, 4), (4.25, -1.55, 2), (4.65, -1.45, 5), (3.05, -1.50, 0)):
    put_staff(gx + dx, gy + dy, R.uniform(0.05, 0.2), k)
put_sack(gx - 3.7, gy - 2.15)
put_sack(gx + 4.9, gy - 1.9)

# ── 무덤지기의 일터 ──────────────────────────────────────────────

SPADE = []


def spade():
    t = wild.Tubes()
    t.tube([(0, 0, 0.30), (0.01, 0, 0.8), (0, 0, 1.42)], [0.022, 0.020, 0.022], 7, vscale=0.9)
    t.tube([(-0.10, 0, 1.43), (0.10, 0, 1.43)], [0.022, 0.022], 7, vscale=0.9)
    o = upright(wild.apply(wild.bevel(wild.prism([(-0.13, 0.36), (-0.12, 0.10), (0, -0.02), (0.12, 0.10), (0.13, 0.36)], -0.012, 0.012), 0.005, 1, 30)))
    wild.box_uv(o, 0.8)
    return [('wild_wood', t.obj('haft')), ('wild_iron', o)]


SPADE = proto(spade())
for p in PITS[1:]:
    c, s = math.cos(p[2]), math.sin(p[2])
    for v in (-1.1, -0.55, 0, 0.55, 1.1):
        for u in (-0.32, 0.32):
            S.block(p[0] + c * u - s * v, p[1] + s * u + c * v, 0.46)
for mx, my, r, h in MOUNDS:
    S.block(mx, my, r * 0.95)
group(SPADE, (-9.6, 28.2, 0.62), (0.16, -0.14, 0.3))
group(SPADE, (12.75, 23.6, 0.55), (0.10, 0.20, -0.4))
new_coffin(-8.95, 26.1, 1.28)
new_coffin(12.6, 26.2, -1.20)
new_coffin(gx - 3.72, gy - 0.98, 0.06, lean=1.27)
new_coffin(gx + 3.60, gy - 1.00, -0.08, lean=1.24)
new_coffin(gx - 5.05, gy - 1.42, -0.10, lean=1.20)
# 아직 짜지 않은 널 더미
for k in range(9):
    w = 0.19
    r, i = divmod(k, 4)
    o = wild.board([(-w / 2, -0.95 + R.uniform(-0.08, 0.08)), (w / 2, -0.95), (w / 2, 0.95 + R.uniform(-0.08, 0.08)), (-w / 2, 0.95)], 0, 0.045, R)
    S.add('wild_newwood', wild.move(lumber(o, 1), (-7.3 + (i - 1.5) * 0.21 + R.uniform(-0.02, 0.02), 20.6, level(-7.3, 20.6) + 0.02 + r * 0.05), (0, 0, 0.0 + R.uniform(-0.05, 0.05))))
S.block(-7.3, 20.0, 0.45)
S.block(-7.3, 21.0, 0.45)
put_lantern(-7.0, 20.9, level(-7.3, 20.6) + 0.13, 0.9, 0.4, 190, 0.70)
put_lantern(9.85, 24.6, None, 0.95, 0.2, 210, 1.10)
# 공터 둘레에도 지팡이가 꽂혀 있다
for deg in (196, 203, 212, 226, 236, 248, 292, 306, 318, 331, 344, 352, 14, 22, 158, 150):
    a = math.radians(deg + R.uniform(-3, 3))
    for r in np.arange(8.6, 12.0, 0.15):
        x, y = D[0] + math.cos(a) * r, D[1] + math.sin(a) * r
        if edge(x, y) > -0.30:
            break
    if road(x, y) < 1.9 or pit_gap(x, y) < 0.4 or any(math.hypot(x - c[0], y - c[1]) < c[2] + 0.2 for c in S.walk):
        continue
    if headroom(x, y, False) > 2.0:
        put_staff(x, y, R.uniform(0.04, 0.22))
    if deg % 4 == 0:
        candles(x + 0.3, y - 0.3, 5, 0.30, 0.5)

# ── 흙벽에 드러난 뿌리 ───────────────────────────────────────────

near_blocks = lambda x, y, r: any(math.hypot(cx - x, cy - y) < cr + r for cx, cy, cr, _ in S.walk)
set_ = []
for _ in range(5000):
    x, y = R.uniform(-20, 20), R.uniform(-24, 19)
    e = edge(x, y)
    if not 0.75 < e < 1.05 or sample(NORTH, x, y) < 0.60 or math.hypot(x - A[0], y - A[1]) < 12 or near_blocks(x, y, 1.0):
        continue
    if any(math.hypot(x - q[0], y - q[1]) < 3.6 for q in set_):
        continue
    nx, ny = edge(x + 0.3, y) - edge(x - 0.3, y), edge(x, y + 0.3) - edge(x, y - 0.3)
    s = R.uniform(0.72, 0.95)
    S.add('wild_bank', wild.instance(banks[0], (x, y + 0.15, level(x, y - 0.6) - 0.42 * s), (0, 0, math.atan2(-nx, ny) + R.uniform(-0.12, 0.12)), (s, s * 0.8, s)))
    set_.append((x, y))
print(f'BANKS {len(set_)}')

# ── 나무 ─────────────────────────────────────────────────────────


def timber(seed, h, r0, roots, limbs, broken=False, fine=True):
    """굵은 마른 나무 → (줄기와 뿌리, 가지). broken = 윗동이 꺾여 결이 찢긴 줄기. fine = 길섶에서 가까이 보는 것."""
    rng = random.Random(seed)
    trunk, bough = wild.Tubes(), wild.Tubes()
    phase, lob = rng.uniform(0, math.tau), rng.choice((3, 4, 5))
    steps = max(6, round(h * (1.9 if fine else 1.1)))
    pts = wild.wander(rng, (0, 0, -0.35), (rng.uniform(-0.10, 0.10), rng.uniform(-0.10, 0.10), 1), h + 0.35, steps, 0.075, (0, 0, 0.9))

    def flare(t, a, p):
        k = math.exp(-max(0.0, p.z) / 0.50)
        ridge = 0.5 + 0.5 * math.cos(lob * a + phase + p.z * 0.5)
        return 1 + 0.80 * k + (0.60 * k + 0.13) * (ridge ** 1.6 - 0.35)

    radii = [r0 * ((1 - 0.30 * i / steps) if broken else ((1 - i / steps) ** 0.72 * 0.88 + 0.045)) for i in range(steps + 1)]
    sides = 15 if fine else 9
    trunk.tube(pts, radii, sides, ureps=3, vscale=0.42, lobes=flare, rough=0.26, seed=seed * 1.7, cap=not broken)
    if broken:
        # 꺾인 자리: 한쪽이 길게 찢겨 서고 속은 패였다
        top, r, rim = pts[-1], radii[-1], len(trunk.v) - sides
        for j in range(sides):
            a = math.tau * j / sides
            tear = max((0.5 + 0.5 * math.cos(a - phase)) ** 2.0, 0.55 * (0.5 + 0.5 * math.cos(a - phase - 2.3)) ** 3)
            p = trunk.v[rim + j]
            trunk.v[rim + j] = p + Vector((0, 0, r0 * 1.15 * tear + rng.uniform(-0.12, 0.26) * (0.6 + 0.6 * tear))) - (p - top) * 0.08 * tear
        for j in range(sides):
            p = trunk.v[rim + j]
            q = top + (p - top) * 0.70
            trunk.v.append(Vector((q.x, q.y, top.z + (p.z - top.z) * 0.62 - 0.16)))
        trunk.v.append(top - Vector((0, 0, 0.55 * r0 + 0.1)))
        for j in range(sides):
            k = (j + 1) % sides
            trunk.f.append((rim + j, rim + k, rim + sides + k, rim + sides + j))
            trunk.uv += [(j / sides * 3, 0.0), ((j + 1) / sides * 3, 0.0), ((j + 1) / sides * 3, 0.12), (j / sides * 3, 0.12)]
            trunk.f.append((rim + sides + j, rim + sides + k, rim + 2 * sides))
            trunk.uv += [(j / sides * 3, 0.12), ((j + 1) / sides * 3, 0.12), (j / sides * 3, 0.35)]
    for k in range(roots):
        a = math.tau * (k + rng.uniform(-0.28, 0.28)) / roots + phase / lob
        length = rng.uniform(1.1, 2.3) * (0.70 + r0)
        n = 9 if fine else 5
        p = Vector((math.cos(a) * r0 * 0.75, math.sin(a) * r0 * 0.75, rng.uniform(0.20, 0.36)))
        path, d = [p], a
        for i in range(1, n + 1):
            d += rng.uniform(-0.34, 0.34)
            t = i / n
            z = p.z * (1 - t) ** 3.0 - r0 * 0.10 - 0.08 * t + 0.050 * math.sin(i * 1.5 + k * 2.1) * (0.35 + t)
            q = path[-1] + Vector((math.cos(d), math.sin(d), 0)) * (length / n)
            path.append(Vector((q.x, q.y, z)))
        trunk.tube(path, [r0 * (0.46 * (1 - i / n) ** 1.6 + 0.07 * (1 - i / n) + 0.02) for i in range(n + 1)], 6 if fine else 4, ureps=2, vscale=0.6, rough=0.50, seed=k + seed, cap=False)

    def grow(start, direction, length, r, level):
        n = (7, 4, 3)[level]
        path = wild.wander(rng, start, direction, length, n, (0.19, 0.27, 0.33)[level], (0, 0, 0.3 if level < 2 else 0.1))
        rr = [r * (1 - i / n) ** 0.8 + 0.011 for i in range(n + 1)]
        bough.tube(path, rr, (6, 4, 3)[level], ureps=1, vscale=0.6, rough=0.18 if level == 0 else 0.0, seed=start[0] * 3 + level, cap=False)
        if level == 2:
            return
        for _ in range((3, 2)[level] if fine else (2, 1)[level]):
            i = rng.randint(max(1, n // 3), n - 1)
            t = (path[i + 1] - path[i]).normalized()
            out = (t + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.35, 0.8)))).normalized()
            grow(path[i], out, length * rng.uniform(0.38, 0.62), rr[i] * rng.uniform(0.45, 0.66), level + 1)

    first = 0.42 if broken else 0.32
    for k in range(limbs):
        i = min(steps - 1, int((first + (0.93 - first) * (k + rng.uniform(0, 0.8)) / limbs) * steps))
        a = k * 2.4 + phase + rng.uniform(-0.5, 0.5)
        if broken and k:
            # 부러지고 남은 가지 밑동
            length = rng.uniform(0.35, 0.8)
            q = wild.wander(rng, pts[i], (math.cos(a), math.sin(a), rng.uniform(0.1, 0.7)), length + radii[i], 3, 0.15)
            bough.tube(q, [radii[i] * 0.34, radii[i] * 0.26, radii[i] * 0.20, radii[i] * 0.10], 6, ureps=1, vscale=0.6)
        else:
            length = h * rng.uniform(0.24, 0.38) if not broken else min(1.9, h * rng.uniform(0.30, 0.45))
            grow(pts[i], (math.cos(a), math.sin(a), rng.uniform(0.20, 0.70)), length + radii[i], radii[i] * rng.uniform(0.32, 0.50), 0)
    return trunk.obj('trunk'), bough.obj('bough')


# (키, 굵기, 뿌리, 가지)
TALL = [(h, r, timber(300 + k, h, r, 9, 6), timber(300 + k, h, r, 5, 6, fine=False)) for k, (h, r) in enumerate(((9.4, 0.62), (10.4, 0.74), (8.6, 0.50), (11.4, 0.66), (9.8, 0.44)))]
SNAG = [(h, r, timber(340 + k, h, r, 9, n, True), timber(340 + k, h, r, 5, n, True, False)) for k, (h, r, n) in enumerate(((1.7, 0.60, 0), (2.4, 0.48, 2), (3.1, 0.64, 2), (4.0, 0.52, 3), (5.2, 0.66, 4), (6.6, 0.54, 4)))]
for _, _, a, b in TALL + SNAG:
    hide(a + b)

placed = []
COUNT = {}


def tally(name):
    COUNT[name] = COUNT.get(name, 0) + 1


def clear(x, y, r):
    return not near_blocks(x, y, r) and pit_gap(x, y) > r + 0.18 and all(math.dist((x, y), p) > r + 0.75 for p, _ in SPOTS)


def apart(x, y, r, gap):
    return all(math.hypot(px - x, py - y) > gap + pr + r for px, py, pr in placed)


def plant(x, y, tall=None):
    """길과 볼거리를 가리지 않는 가장 큰 나무를 심는다. 하늘이 트인 데는 키 큰 줄기, 뒤로 길이 지나는 데는 꺾인 줄기다."""
    e = edge(x, y)
    if not apart(x, y, 0.4, 0.75 if e < 3 else 1.35):
        return False
    lift = level(x, y)
    scale = Q.uniform(0.88, 1.14)
    full, bare = headroom(x, y, True, 0.10) - lift, headroom(x, y, False, 0.55) - lift
    pick = [p for p in TALL if p[0] * scale * 0.96 < full]
    kind = 'tall'
    if not pick:
        pick = [p for p in SNAG if (p[0] + 1.0) * scale < bare][-3:]
        kind = 'snag'
        if tall is None and sample(NORTH, x, y) < 0.35:
            # 화면 아래쪽에 줄기 토막이 울타리처럼 늘어서지 않게, 대부분은 낮은 것으로 바꾼다
            if not apart(x, y, 0.4, 2.6) or Q.random() > 0.5:
                return (stump if Q.random() < 0.35 else bush)(x, y)
    if not pick:
        return False
    h, r, near, distant = Q.choice(pick)
    r *= scale
    if e < r * 1.25 + 0.12 or not apart(x, y, r, 0.75 if e < 3 else 1.35) or not clear(x, y, r + 0.10):
        return False
    # 비탈에서는 낮은 쪽 뿌리가 뜨지 않게 조금 내려 심는다
    z = (lift + min(level(x + a * r * 1.6, y + b * r * 1.6) for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)))) / 2 - 0.04
    t, b = near if e < 2.6 else distant
    turn, size = Q.uniform(0, math.tau), (scale, scale, scale * Q.uniform(0.94, 1.0))
    S.add('wild_trunk', wild.instance(t, (x, y, z), (0, 0, turn), size))
    S.add('wild_bough', wild.instance(b, (x, y, z), (0, 0, turn), size))
    S.block(x, y, r * 1.3, shots=True)
    placed.append((x, y, r))
    tally(kind + (' near' if e < 2.6 else ' far'))
    return True


def stump(x, y):
    """잘린 그루터기."""
    size = Q.uniform(0.95, 1.5)
    if edge(x, y) < size * 0.42 or not apart(x, y, size * 0.4, 0.6) or not clear(x, y, size * 0.5):
        return False
    which = Q.randrange(2)
    o = stumps[which][0]
    k = size / max(o['size'][0], o['size'][1])
    S.add(f'wild_stump{which + 1}', wild.instance(o, (x, y, level(x, y) - 0.12 * o['size'][2] * k), (0, 0, Q.uniform(0, math.tau)), k))
    S.block(x, y, size * 0.36)
    placed.append((x, y, size * 0.40))
    tally('stump')
    return True


BRAMBLES = hide([bramble(700 + k) for k in range(5)])


def bush(x, y, size=None):
    size = size or Q.uniform(0.80, 1.35)
    if COUNT.get('bush', 0) >= 135 or edge(x, y) < 0.35 or not clear(x, y, 0.45 * size) or headroom(x, y, False, 0.35) < 0.85 * size + level(x, y) * 0.5:
        return False
    S.add('wild_bough', wild.instance(Q.choice(BRAMBLES), (x, y, level(x, y) - 0.03), (Q.uniform(-0.1, 0.1), Q.uniform(-0.1, 0.1), Q.uniform(0, math.tau)), (size, size, size * Q.uniform(0.8, 1.1))))
    tally('bush')
    return True


# 눈에 띄는 큰 나무는 자리를 정해 두고, 바깥은 거리에 따라 흩어 심는다
for x, y in ((-9.0, 2.6), (-6.8, 6.9), (-2.8, 8.2), (1.4, 9.3), (-10.0, -2.8), (-10.6, -6.4), (9.9, -3.2), (10.4, -6.8)):
    plant(x + A[0], y + A[1], True)
for x, y in ((3.4, -1.0), (9.8, -1.9), (13.4, -5.0), (6.3, -0.9), (-14.6, 8.6), (-13.2, 12.2), (-4.6, 15.6), (-1.6, 16.4), (-8.6, 17.6), (-11.0, 20.4), (-12.6, 26.4), (-11.6, 31.6), (-9.0, 36.6),
             (8.6, 14.6), (11.6, 18.4), (14.2, 20.6), (15.0, 26.6), (14.4, 32.4), (13.2, 36.6)):
    plant(x, y, True)
for _ in range(30000):
    x, y = Q.uniform(-30, 30), Q.uniform(-56, 48)
    e = edge(x, y)
    if not 0.5 < e < 13.0 or (abs(x - GATE[0]) < 7.0 and y > 34.0) or Q.random() > (1.0 if e < 4.0 else 0.24 if e < 7.5 else 0.05):
        continue
    # 군데군데 성긴 자리를 남긴다
    if noise.noise(Vector((x * 0.22, y * 0.22, 66))) < -0.42 and e > 1.5:
        continue
    plant(x, y)

# ── 쓰러진 줄기·그루터기·덤불·바위 ───────────────────────────────


def inside_fight(x, y):
    """싸우는 빈터의 가운데."""
    return math.dist((x, y), B) < 4.4 or math.dist((x, y), C) < 5.2 or math.dist((x, y), D) < 8.7


def lay_log(x, y, a, k):
    S.add('wild_log', wild.instance(logs[0], (x, y, level(x, y) - 0.14 * k), (0, 0, a), k))
    for t in (-1.5, -0.75, 0, 0.75, 1.5):
        S.block(x + math.cos(a) * t * k, y + math.sin(a) * t * k, 0.36)
        placed.append((x + math.cos(a) * t * k, y + math.sin(a) * t * k, 0.2))
    tally('log')


for x, y, a, k in ((A[0] - 8.4, A[1] - 4.9, 0.5, 1.05), (A[0] + 0.9, A[1] - 9.4, 0.12, 1.1), (A[0] - 5.6, A[1] - 10.4, -0.4, 1.0), (A[0] + 7.4, A[1] - 9.6, 0.5, 1.15),
                   (13.6, -11.9, 1.2, 1.0), (1.4, -13.6, 2.5, 0.95), (-13.4, 1.3, 2.2, 1.05), (0.6, 5.0, 1.4, 1.0), (10.6, 16.4, 0.5, 1.05), (-6.0, 16.6, 0.2, 0.95)):
    if not near_blocks(x, y, 0.2):
        lay_log(x, y, a, k)
for _ in range(4000):
    x, y = Q.uniform(-22, 22), Q.uniform(-46, 32)
    e = edge(x, y)
    if COUNT.get('log', 0) >= 24:
        break
    if not 0.9 < e < 5.0 or not 0.7 < headroom(x, y, False, 0.3) < 3.2:
        continue
    # 길과 나란히 눕는다
    a = math.atan2(edge(x, y + 0.4) - edge(x, y - 0.4), edge(x + 0.4, y) - edge(x - 0.4, y)) + math.pi / 2 + Q.uniform(-0.5, 0.5)
    k = Q.uniform(0.75, 1.2)
    ends = [(x + math.cos(a) * t * k, y + math.sin(a) * t * k) for t in (-1.6, -0.8, 0, 0.8, 1.6)]
    if all(edge(*p) > 0.5 and clear(*p, 0.35) and apart(*p, 0.2, 0.3) for p in ends) and all(abs(level(*p) - level(x, y)) < 0.35 for p in ends):
        lay_log(x, y, a, k)
for _ in range(9000):
    x, y = Q.uniform(-24, 24), Q.uniform(-46, 38)
    e = edge(x, y)
    if 0.5 < e < 6 and COUNT.get('stump', 0) < 26 and Q.random() < 0.10 and headroom(x, y, False, 0.4) < 3.0 and not (abs(x - GATE[0]) < 7 and y > 34):
        stump(x, y)
    elif 0.4 < e < 7 and COUNT.get('bush', 0) < 105 and Q.random() < (0.30 if sample(NORTH, x, y) < 0.2 else 0.06) and not (abs(x - GATE[0]) < 6 and y > 33):
        bush(x, y)

for _ in range(6500):
    x, y = R.uniform(-22, 22), R.uniform(-45, 40)
    e = edge(x, y)
    size = R.uniform(0.35, 0.95) if e > -0.4 else R.uniform(0.14, 0.34)
    if not -6 < e < 6 or R.random() > (0.105 if e > -0.4 else 0.045) or not clear(x, y, size * 0.6) or road(x, y) < 1.2 + size * 0.5:
        continue
    if e < -0.4 and inside_fight(x, y) and size > 0.2:
        continue
    if abs(x - GATE[0]) < 5.2 and y > GATE[1] - 1.8:
        continue
    o = R.choice(rocks)
    k = size / max(o['size'][0], o['size'][1]) * 1.5
    S.add('wild_rock', wild.instance(o, (x, y, level(x, y) - o['size'][2] * k * R.uniform(0.18, 0.38)), (R.uniform(-0.2, 0.2), R.uniform(-0.2, 0.2), R.uniform(0, 6.28)), k))
    if size > 0.4 and e < 1:
        S.block(x, y, size * 0.72)

# 길에 박힌 돌: 등만 드러나 발에 닳았다
flat_rocks = []
for o in rocks:
    new = bpy.data.objects.new('cobble', o.data.copy())
    bpy.context.scene.collection.objects.link(new)
    wild.decimate(new, 84)
    new['size'] = o['size']
    flat_rocks.append(new)
hide(flat_rocks)
cobbles = []
for _ in range(9000):
    p = Q.choice(LINE)
    x, y = p.x + Q.gauss(0, 1.1), p.y + Q.gauss(0, 1.1)
    size = Q.uniform(0.09, 0.20) if Q.random() < 0.7 else Q.uniform(0.20, 0.36)
    # 큰 돌은 몇 개씩 모여 박혀 있다
    if len(cobbles) >= 270 or y > 27 or road(x, y) > 1.9 or math.hypot(x - A[0], y - A[1]) < 4.5 or noise.noise(Vector((x * 0.7, y * 0.7, 88))) < 0.02 or not clear(x, y, size * 0.5):
        continue
    if any(math.hypot(x - q[0], y - q[1]) < (size + q[2]) * 0.62 for q in cobbles):
        continue
    cobbles.append((x, y, size))
    o = Q.choice(flat_rocks)
    k = size / max(o['size'][0], o['size'][1]) * 1.35
    # 작은 돌은 바닥 판정(0.03) 안에 두고, 큰 돌만 위로 솟아 제 그림자를 진다
    top = 0.029 if size < 0.24 else 0.075
    S.add('wild_rock', wild.instance(o, (x, y, top - o['size'][2] * k * 0.55), (Q.uniform(-0.04, 0.04), Q.uniform(-0.04, 0.04), Q.uniform(0, 6.28)), (k, k, k * 0.55)))

# ── 길로 기어 나온 뿌리 ─────────────────────────────────────────

runners = wild.Tubes()
got = 0
for x, y, r in sorted(placed, key=lambda p: edge(p[0], p[1])):
    e = edge(x, y)
    if e > 3.0 or r < 0.36:
        continue
    gx_, gy_ = edge(x - 0.3, y) - edge(x + 0.3, y), edge(x, y - 0.3) - edge(x, y + 0.3)
    toward = math.atan2(gy_, gx_)
    for k in range(Q.choice((1, 2, 2, 3))):
        a = toward + Q.uniform(-0.75, 0.75)
        length = e + Q.uniform(0.6, 1.9)
        n = max(8, int(length / 0.22))
        p = Vector((x + math.cos(a) * r * 0.9, y + math.sin(a) * r * 0.9))
        thick = r * Q.uniform(0.20, 0.30)
        path, w = [], Q.uniform(0, 9)
        for i in range(n + 1):
            u = i / n
            path.append(Vector((p.x, p.y, level(p.x, p.y) + thick * (1 - 0.8 * u) * (0.35 + 0.55 * math.sin(i * 0.85 + w)) - 0.05 * smooth(0.8, 1.0, u))))
            a += Q.uniform(-0.30, 0.30)
            p = p + Vector((math.cos(a), math.sin(a))) * (length / n)
        if any(math.dist((q.x, q.y), at) < 0.55 for q in path for at, _ in SPOTS) or any(pit_gap(q.x, q.y) < 0.2 or near_blocks(q.x, q.y, 0.05) for q in path[4:]):
            continue
        rr = [thick * (1 - u / n) ** 0.7 + 0.012 for u in range(n + 1)]
        runners.tube(path, rr, 6, ureps=1, vscale=0.7, rough=0.40, seed=w, cap=False)
        i = Q.randint(n // 3, n * 2 // 3)
        fork = [path[i]]
        b = a + Q.choice((-0.9, 0.9))
        for j in range(5):
            b += Q.uniform(-0.35, 0.35)
            q = fork[-1] + Vector((math.cos(b), math.sin(b), 0)) * 0.18
            fork.append(Vector((q.x, q.y, level(q.x, q.y) + rr[i] * 0.5 * (0.6 - 0.25 * j))))
        runners.tube(fork, [rr[i] * 0.6 * (1 - j / 5.5) + 0.008 for j in range(6)], 5, ureps=1, vscale=0.7, rough=0.3, cap=False)
        got += 1
S.add('wild_trunk', runners.obj('runners'))
print(f'TREES {COUNT} cobbles={len(cobbles)} runners={got}')

# ── 잔가지·고사리·마른 풀·이끼 ──────────────────────────────────

for _ in range(3600):
    x, y = R.uniform(-20, 20), R.uniform(-44, 39)
    e = edge(x, y)
    if e < 5.0 and R.random() < (0.15 if e > -1.5 else 0.05) and clear(x, y, 0.1) and not (e < -0.5 and road(x, y) < 0.9) and not (abs(x - GATE[0]) < 2.4 and y > 29):
        o = R.choice(sticks)
        S.add('wild_stick', wild.instance(o, (x, y, level(x, y) - 0.015), (R.uniform(-0.1, 0.1), R.uniform(-0.1, 0.1), R.uniform(0, 6.28)), R.uniform(0.6, 1.25)))

FERNS = hide([fern(800 + k, GREEN if k % 2 else STRAW) for k in range(6)])
TUFTS = hide([tuft(820 + k, GREEN[:2] + STRAW if k % 3 else STRAW) for k in range(8)])


def fallen():
    """시체의 자리(remains.py). 길가에는 둘뿐이고, 성문 앞에는 문으로 기어가다 멎은 이들이 몰려 있다. 싸우는 한가운데는 비운다."""
    rng = random.Random(57)
    out = []

    def fits(x, y, gap):
        return not near_blocks(x, y, 0.42) and pit_gap(x, y, PITS[1:]) > 0.9 and pool(x, y)[0] > 1.3 and all(math.hypot(x - p[0], y - p[1]) > gap for p in out)

    for ax, ay in ((9.3, -14.2), (1.0, 13.6)):
        best = None
        for _ in range(1500):
            x, y = ax + rng.uniform(-3, 3), ay + rng.uniform(-3, 3)
            if -0.75 < edge(x, y) < -0.25 and road(x, y) > 1.15 and fits(x, y, 1.0) and (best is None or math.dist((x, y), (ax, ay)) < math.dist(best, (ax, ay))):
                best = (x, y)
        if best is None:
            raise SystemExit(f'길가 시체의 자리가 없다: {ax}, {ay}')
        out.append((*best, rng.uniform(0, math.tau), 'curl' if ay < 0 else 'reach', 0.03))
    # 문기둥 아래에 기대앉은 둘
    for dx in (-2.75, 2.80):
        out.append((GATE[0] + dx, GATE[1] - 1.55, rng.uniform(-0.25, 0.25), 'sit', 0.01))
    for _ in range(9000):
        if len(out) >= 21:
            break
        x, y = rng.uniform(-9.5, 12.5), rng.uniform(19.5, GATE[1] - 1.3)
        close = smooth(24, 35, y)
        if not -3.1 < edge(x, y) < -0.45 or road(x, y) < 2.0 - 0.35 * close or rng.random() > 0.12 + 0.88 * close or not fits(x, y, 0.85):
            continue
        # 머리는 문을 향한다
        turn = math.atan2(x - GATE[0], GATE[1] - y) + rng.gauss(0, 0.55)
        out.append((x, y, turn, rng.choice(('reach', 'reach', 'crawl', 'crawl', 'supine', 'curl')), rng.choice((0.0, 0.02, 0.05, 0.08))))
    return out


FALLEN = fallen()


def pad(x, y, r):
    """이끼 방석. 가장자리가 흙 밑으로 잠겨 들쭉날쭉하게 끝난다."""
    k, n = Q.uniform(0, 90), 12
    cu, cv = Q.choice(GREEN)
    cu, cv = cu + Q.uniform(-0.03, 0.03), cv + Q.uniform(-0.03, 0.03)
    low = edge(x, y) < 0.6      # 걷는 자리에서는 바닥 판정 안에 눕힌다
    v = [(x, y, min(0.028, level(x, y) + 0.02) if low else level(x, y) + 0.055)]
    for ring in (0.40, 0.75, 1.0):
        for i in range(n):
            a = math.tau * i / n
            q = r * ring * (1 + 0.62 * noise.noise(Vector((math.cos(a) * 1.5 + k, math.sin(a) * 1.5, 0))) + (0.30 * noise.noise(Vector((a * 2.3, k, 5))) if ring == 1.0 else 0))
            px, py = x + math.cos(a) * q, y + math.sin(a) * q
            z = level(px, py)
            up = {0.40: 0.050, 0.75: 0.030, 1.0: -0.035}[ring] + 0.022 * noise.noise(Vector((px * 3, py * 3, k)))
            v.append((px, py, min(0.028, z + up * 0.36) if low and z < 0.03 else z + up))
    f = [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)]
    for j in (0, 1):
        f += [(1 + j * n + i, 1 + (j + 1) * n + i, 1 + (j + 1) * n + (i + 1) % n, 1 + j * n + (i + 1) % n) for i in range(n)]
    S.add('wild_face1', wild.mesh_obj('moss', v, f, [(cu + (v[q][0] - x) * 0.13, cv + (v[q][1] - y) * 0.13) for face in f for q in face]))


# 이끼는 나무 밑동과 축축한 그늘에, 고사리는 그 가장자리에, 마른 풀은 낙엽 사이에 무리 지어 난다
damp = lambda x, y: noise.noise(Vector((x * 0.38, y * 0.38, 101)))
pads = []
for x, y, r in placed:
    if edge(x, y) < 3.2:
        a = Q.uniform(0, math.tau)
        pads.append((x + math.cos(a) * r * 1.1, y + math.sin(a) * r * 1.1, Q.uniform(0.5, 0.95) + r * 0.5))
for _ in range(2600):
    x, y = Q.uniform(-20, 20), Q.uniform(-44, 36)
    e = edge(x, y)
    if -5 < e < 4 and damp(x, y) > (0.12 if e > -1.2 else 0.22) and road(x, y) > 2.0 and pit_gap(x, y) > 1.6 and Q.random() < 0.5 and all(math.hypot(x - p[0], y - p[1]) > 0.8 for p in pads):
        pads.append((x, y, Q.uniform(0.35, 0.85)))
for x, y, r in pads:
    if edge(x, y) > -0.4:
        pad(x, y, r)
        continue
    # 트인 땅에서는 큰 방석이 오려 붙인 천처럼 보인다. 잔 이끼로 흩어 놓는다
    for _ in range(int(5 + r * 16)):
        a, d = Q.uniform(0, math.tau), abs(Q.gauss(0, 0.55)) * r
        pad(x + math.cos(a) * d * 1.3, y + math.sin(a) * d, Q.uniform(0.05, 0.17) * (1.25 - 0.5 * min(1, d / r)))
grown = [0, 0]
for _ in range(9000):
    x, y = Q.uniform(-22, 22), Q.uniform(-45, 38)
    e = edge(x, y)
    if e > 5 or road(x, y) < 1.75 or not clear(x, y, 0.10) or (abs(x - GATE[0]) < 5.0 and y > GATE[1] - 2.2) or pool(x, y)[0] < 1.1:
        continue
    w = damp(x, y)
    if e > -1.3 and w > -0.05 and grown[0] < 250 and Q.random() < 0.28 and all(math.hypot(x - p[0], y - p[1] + 0.35) > 1.25 for p in FALLEN):
        k = Q.uniform(0.60, 1.15)
        S.add('wild_fern', wild.instance(FERNS[Q.randrange(3) * 2 + (1 if w > 0.10 else 0)], (x, y, level(x, y) - 0.03), (Q.uniform(-0.12, 0.12), Q.uniform(-0.12, 0.12), Q.uniform(0, 6.28)), k))
        grown[0] += 1
    elif grown[1] < 640 and Q.random() < (0.55 if noise.noise(Vector((x * 0.6, y * 0.6, 103))) > 0.10 else 0.05) and not (inside_fight(x, y) and Q.random() < 0.5):
        k = Q.uniform(0.70, 1.30)
        S.add('wild_fern', wild.instance(Q.choice(TUFTS), (x, y, level(x, y)), (Q.uniform(-0.1, 0.1), Q.uniform(-0.1, 0.1), Q.uniform(0, 6.28)), k))
        grown[1] += 1
print(f'UNDER moss={len(pads)} fern={grown[0]} grass={grown[1]}')


# ── 낙엽 ─────────────────────────────────────────────────────────

def leaves(count):
    """가운데 잎맥에서 접힌 마른 잎. 땅 질감의 낙엽이 끝나는 자리에 낱장으로 흩어져 경계를 푼다."""
    v, f, uv = [], [], []
    n = 0
    while n < count:
        x, y = Q.uniform(-20, 20), Q.uniform(-44, 40)
        e = edge(x, y)
        if e > 3.2 or pit_gap(x, y, PITS[1:]) < 0.05:
            continue
        z, soil, wet, deep = ground(x, y)
        want = 0.30 + 0.70 * smooth(0.08, 0.30, soil) * (1 - smooth(0.45, 0.92, soil)) - 0.22 * smooth(0.7, 0.98, soil)
        if any(math.hypot(x - p[0], y - p[1]) < p[2] * 2.2 for p in placed):
            want += 0.35      # 나무 밑동에 쌓인다
        if Q.random() > want * (0.65 + 0.7 * noise.noise(Vector((x * 0.7, y * 0.7, 2)))) or deep < WATER:
            continue
        size, a = Q.uniform(0.045, 0.092), Q.uniform(0, math.tau)
        c, s = math.cos(a) * size, math.sin(a) * size
        tx, ty, curl = Q.uniform(-0.45, 0.45), Q.uniform(-0.45, 0.45), Q.uniform(0.15, 0.55) * size
        # 비탈에서는 비탈을 따라 눕는다
        gx_, gy_ = ((level(x + 0.06, y) - z) / 0.06, (level(x, y + 0.06) - z) / 0.06) if e > 0 else (0.0, 0.0)
        if math.hypot(gx_, gy_) > 0.9:
            continue
        o = len(v)
        us, vs = Q.random(), Q.random()
        for lx, ly, up in ((0, -1, 0), (0.60, -0.05, 1), (0, 1.1, 0.2), (-0.60, -0.05, 1)):
            px, py = lx * c - ly * s, lx * s + ly * c
            up = z + px * gx_ + py * gy_ + 0.006 + up * curl + abs(tx * px + ty * py)
            v.append((x + px, y + py, min(up, 0.029) if e < 0 else up))      # 바닥 판정을 넘으면 잎마다 까만 점이 붙는다
        for t in ((0, 1, 2), (0, 2, 3)):
            f.append(tuple(o + k for k in t))
            uv += [(us + 0.012 * (k % 2), vs + 0.012 * (k // 2)) for k in t]
        n += 1
    return wild.mesh_obj('leaves', v, f, uv, smooth=False)


S.add('wild_leaf', leaves(14000))

# ── 관의 산 ──────────────────────────────────────────────────────
# 다른 배치가 모두 끝난 뒤에 얹는다. 앞에서 난수를 쓰면 숲 전체의 자리가 바뀐다
heap.build(S, A, level, GREEN, sticks, BRAMBLES, FERNS + TUFTS)
put_lantern(A[0] - 3.35, A[1] + 2.15, turn=1.9, radius=210, power=0.95)
# 달이 산 너머에서 비춰 이쪽 면은 그늘이다. 하늘에서 되비친 찬 빛으로 앞면을 받친다
for dx, dy, z, r, k in ((-9.6, 1.6, 4.2, 330, 0.95), (-4.4, 3.0, 5.4, 360, 1.00), (-1.0, 6.4, 5.0, 300, 0.85), (-7.4, 6.2, 7.0, 340, 0.90)):
    lamp(A[0] + dx, A[1] + dy, z, r, k, (128, 158, 214), 0.0)


# ── 앞서 간 이들 ─────────────────────────────────────────────────
remains.scatter(S, FALLEN, level, TUFTS)
# 문 앞의 시체가 숲 그늘에 묻히지 않게 양쪽에서 찬 하늘빛으로 받친다
for dx in (-5.6, 5.6):
    lamp(GATE[0] + dx, GATE[1] - 5.2, 3.2, 270, 0.80, (128, 158, 214), 0.0)

# ── 쓰기 ─────────────────────────────────────────────────────────


def lattice(x, y, size, seed):
    """부드러운 얼룩(-1..1)."""
    g_ = np.random.default_rng(seed).random((96, 96)).astype(np.float32) * 2 - 1
    u, v = x / size + 48, y / size + 48
    i, j = np.floor(u).astype(int), np.floor(v).astype(int)
    a, b = u - i, v - j
    a, b = a * a * (3 - 2 * a), b * b * (3 - 2 * b)
    i, j = i % 95, j % 95
    return (g_[j, i] * (1 - a) + g_[j, i + 1] * a) * (1 - b) + (g_[j + 1, i] * (1 - a) + g_[j + 1, i + 1] * a) * b


def falloff(x, y, lo, hi, low):
    """길에서 멀어질수록 어두워진다. 숲 깊은 곳도 줄기가 비칠 만큼(low)은 남긴다."""
    i = np.clip(np.round((x - GX) / GS).astype(int), 0, EDGE.shape[1] - 1)
    j = np.clip(np.round((y - GY) / GS).astype(int), 0, EDGE.shape[0] - 1)
    k = np.clip((hi - EDGE[j, i]) / (hi - lo), 0, 1)
    return low + (1 - low) * k * k * (3 - 2 * k)


def glades(x, y):
    """우듬지가 트여 달빛이 떨어지는 자리. 빛과 그늘이 또렷이 갈린다."""
    k = 0.80 * lattice(x + 0.4 * y, y, 3.4, 5) + 0.42 * lattice(x, y, 1.5, 6)
    for cx, cy, r, up in ((A[0], A[1] - 0.5, 6.4, 0.75), (*B, 4.4, 0.45), (*C, 5.0, 0.55), (D[0], D[1] + 1, 8.0, 0.65), (GATE[0], GATE[1] - 2, 4.5, 0.60)):
        k += up * np.exp(-((x - cx) ** 2 + (y - cy) ** 2) / r ** 2)
    k = np.clip((k + 0.22) / 0.62, 0, 1)
    return k * k * (3 - 2 * k)


def moon_mask(obs, path, size=1600):
    """달빛 그림(Moonlight.fx): R = 가지 사이로 새는 달빛, G = 하늘빛, B = 줄기 그림자(1 = 빛)."""
    t = (np.arange(size) + 0.5) / size * 2 * SPAN - SPAN
    tx, ty = np.meshgrid(t, t)
    h = math.sqrt(0.5)
    x, y = (tx - ty) * h, -(tx + ty) * h
    leaf = wild.project(obs, ('wild_bough',), tilt, S.c, SPAN, size, ((0.25, 3.5, 1.4, 1.1), (3.5, 6.5, 2.8, 1.0), (6.5, 99.0, 5.0, 0.85)))
    stem = wild.project(obs, ('wild_trunk',), tilt, S.c, SPAN, size, ((0.25, 1.6, 1.1, 1.2), (1.6, 4.0, 1.9, 0.95), (4.0, 99.0, 3.4, 0.55)))
    moon = (0.26 + 0.74 * leaf) * (0.16 + 0.84 * glades(x, y)) * falloff(x, y, 3.0, 13.0, 0.50)
    # 관의 산은 하늘이 트여 능선까지 달빛을 받는다
    over = np.exp(-(((x - A[0] + 6.0) / 5.4) ** 2 + ((y - A[1] - 7.0) / 5.0) ** 2) ** 2)
    moon = np.maximum(moon, over * (0.45 + 0.55 * leaf) * 0.98)
    wild.save_image(np.stack([moon, falloff(x, y, 1.0, 13.0, 0.62), 0.22 + 0.78 * stem], 2), path)


LIGHTS = 60      # 한 화면에 셈하는 점 빛은 64개다(LightMath, 주인공에게 가까운 순)


def snuff():
    """길 어디에 서도 화면의 점 빛이 LIGHTS 를 넘지 않게, 촘촘한 무리부터 초를 끈다. 초 몸통은 그대로 남는다.

    사당과 성문의 초는 화면의 초점이라 나중에 끈다.
    """
    keep = lambda c: 0.40 if math.dist(c[:2], GATE) < 5 or math.dist(c[:2], SHRINE) < 3.5 else 1.0
    seen = lambda p, x, y, r: abs(p[0] - x) * 45.25 < 480 + r and abs(-(p[1] - y) * 22.63 - p[2] * 39.19) < 270 + r
    most = 0
    for q in LINE + [Vector(B), Vector(C), Vector(D)]:
        lamps = sum(seen(l['at'], q.x, q.y, l['radius']) for l in S.lamps)
        while True:
            here = [c for c in S.candles if seen(c, q.x, q.y, 64)]
            if lamps + len(here) <= LIGHTS:
                break
            S.candles.remove(max(here, key=lambda c: keep(c) * (0.5 + sum(1 / (0.12 + math.dist(c, o)) for o in here if o is not c and math.dist(c, o) < 1.0))))
        most = max(most, lamps + len(here))
    print(f'LIGHTS lamps={len(S.lamps)} candles={len(S.candles)} most={most}')


snuff()
g = S.game
tilt = (g(*MOON[:2])[0] - S.c, g(*MOON[:2])[1] - S.c, MOON[2])
SPAN = 38.0
sky = {'moon': [round(v, 4) for v in tilt], 'moon_color': [0.95, 1.4, 2.55], 'fill': [0.032, 0.05, 0.097], 'under': [0, 0, 0],
       'mask': f'own/r3d/{NAME}/moon.png', 'span': SPAN, 'air': 0.004,
       # 주인공의 관 뚜껑: 누운 자리와 머리 쪽, 게임에서 놓일 때의 머리 쪽(LooseLid.cs 가 떼어 따로 움직인다)
       'lid': {'at': [51.42, 65.12, 0.0], 'head': [0.8075, 0.5899], 'rest': [-0.8075, -0.5899]},
       'water': water_note(PUDDLES[0])}


def even_ground(path):
    """땅의 접선을 한 방향으로 고른다.

    땅의 UV 는 자리가 아니라 (흙, 젖음)이라 접선의 부호가 삼각형 안에서도 뒤집힌다. 셰이더는 그 부호 붙은 값의 크기를
    주변광 가림으로 읽으므로, 부호가 섞인 삼각형 가운데가 0 을 지나 까만 줄이 된다. 땅 셰이더는 접선을 쓰지 않는다.
    """
    raw = roompack.load(path)
    at, count = 12, struct.unpack_from('<i', raw, 8)[0]
    out = bytearray(raw[:12])
    for _ in range(count):
        head, names = at, []
        for _ in range(3):
            n = struct.unpack_from('<i', raw, at)[0]
            names.append(raw[at + 4:at + 4 + n].decode('utf-8'))
            at += 4 + n
        at += 20
        nv, ni = struct.unpack_from('<ii', raw, at)
        body, end = at + 8, at + 8 + nv * 48 + ni * 4
        if names[0] == 'wild_ground':
            v = np.frombuffer(raw, '<f4', nv * 12, body).reshape(-1, 12).copy()
            i = np.frombuffer(raw, '<i4', ni, body + nv * 48)
            v[:, 6:9] = 1, 0, 0
            v[:, 9] = np.abs(v[:, 9])
            uniq, back = np.unique(v.view(np.dtype((np.void, 48))), return_inverse=True)
            out += raw[head:at] + struct.pack('<ii', len(uniq), ni) + uniq.tobytes() + back.ravel()[i].astype('<i4').tobytes()
            print(f'GROUND verts {nv} -> {len(uniq)}')
        else:
            out += raw[head:end]
        at = end
    roompack.save(path, out)


if '--map' not in sys.argv:
    obs = wild.export(S, OUT, sky)
    even_ground(os.path.join(OUT, 'room.r3d'))
    water_sheet(*PUDDLES)
    moon_mask(obs, os.path.join(OUT, 'moon.png'))
marks = [(f'walk_{k + 1}', tuple(p)) for k, p in enumerate(LINE[4:-1:6] + [LINE[-1]])]
marks += [('fight_1', B), ('fight_2', C), ('boss', D), ('gate', (GATE[0], GATE[1] - 2.2))]
# 싸우는 동안 뿌리와 가시덩굴이 솟아 막는 길목(BrierGate.cs). 두 끝을 잇는 선이 길을 가로지른다. 1·2 는 쉼터의 앞뒤, 3·4 는 사당의 앞뒤, 5 는 성문 앞 공터로 들어서는 길
for k, (a, b) in enumerate((((8.20, -16.83), (10.75, -19.37)), ((0.57, -2.97), (-1.98, -5.52)), ((-3.39, 0.99), (-5.94, -1.56)), ((-2.69, 13.29), (-0.14, 10.75)), ((2.55, 16.83), (5.41, 13.97)))):
    marks += [(f'bar_{k + 1}', a), (f'bar_{k + 1}_to', b)]
# 성문 양옆의 기사 석상. 게임이 실시간 모형으로 세우고(GateKnightArt.cs) 오른쪽(2)만 깨어난다
marks += [('statue_1', (-0.60, 31.60)), ('statue_1_to', (-0.60, 30.18)), ('statue_2', (3.60, 31.60)), ('statue_2_to', (3.60, 30.18))]


# 성문 앞 공터로 들어서는 길의 오른쪽: 평평한 낙엽 바닥인데 길 가장자리 곡선에 걸려 막히던 자리(가운데, 반지름).
# 앞에 놓인 낮은 촛불 돌도 막지 않는다. 뒤의 가시덤불과 그루터기는 그대로 막는다
OPEN = (7.3, 20.2, 1.18)
S.walk[:] = [w for w in S.walk if math.dist(w[:2], (6.8, 19.5)) > 0.3]


def walkable():
    """걷는 칸(rows = ty, cols = tx). 두 칸 너비로 이어지지 않는 구석은 몸이 들어가지 못하므로 뺀다."""
    n, h = S.n, math.sqrt(0.5)
    free = np.zeros((n, n), dtype=bool)
    for ty in range(n):
        for tx in range(n):
            a, b = tx - S.c, ty - S.c
            x, y = (a - b) * h, -(a + b) * h
            free[ty, tx] = (edge(x, y) < 0 or math.dist((x, y), OPEN[:2]) < OPEN[2]) and pit_gap(x, y, PITS[1:]) > 0.1 and y < GATE[1] and not any((x - q[0]) ** 2 + (y - q[1]) ** 2 < (q[2] + 0.18) ** 2 for q in S.walk)
    wide = free[:-1, :-1] & free[1:, :-1] & free[:-1, 1:] & free[1:, 1:]
    sx, sy = (int(v) for v in S.game(A[0] + START[0], A[1] + START[1])[:2])
    todo = [(sx + i, sy + j) for i in (-1, 0, 1) for j in (-1, 0, 1) if wide[sy + j, sx + i]]
    seen = set(todo)
    while todo:
        x, y = todo.pop()
        for q in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if 0 <= q[0] < n - 1 and 0 <= q[1] < n - 1 and wide[q[1], q[0]] and q not in seen:
                seen.add(q)
                todo.append(q)
    out = np.zeros((n, n), dtype=bool)
    for x, y in seen:
        out[y:y + 2, x:x + 2] = True
    return out


FREE = walkable()


def room(x, y):
    """가장 가까운 막힌 칸까지의 거리(칸)."""
    gx_, gy_ = g(x, y)[:2]
    return min(math.hypot(max(abs(tx - gx_) - 0.5, 0), max(abs(ty - gy_) - 0.5, 0)) for ty, tx in zip(*np.nonzero(~FREE)) if abs(tx - gx_) < 5 and abs(ty - gy_) < 5)


# 눈 뜨는 자리와 순례자 자리는 게임 자료가 가리키므로 정해 둔 값을 쓴다. 배경을 고쳐 막히면 여기서 멈춘다
start = (A[0] - 0.45, A[1] - 2.65)
STAND = ((3.49, -11.24), (9.91, -6.19), (10.80, -9.04), (-8.82, 10.30), (-7.08, 10.30), (-11.27, 8.01), (-2.70, 7.31))
if room(*start) < 1.30:
    raise SystemExit(f'눈 뜨는 자리가 좁다: {room(*start):.2f}')


def open_cell(x, y):
    a, b = g(x, y)[:2]
    return bool(FREE[int(round(b)), int(round(a))])


# 순례자가 서는 자리. 비석에서 0.8~1.2 떨어진 앞쪽(화면 아래쪽)이다
for k, (at, (_, look)) in enumerate(zip(STAND, SPOTS)):
    if not open_cell(*at) or room(*at) < 0.34:
        raise SystemExit(f'순례자 자리 {k + 1} 에 설 곳이 없다: {at} {room(*at):.2f}')
    print(f'WALK pilgrim_{k + 1} room {room(*at):.2f}')
    marks += [(f'pilgrim_{k + 1}', at), (f'pilgrim_{k + 1}_to', look)]
wild.write_map(S, NAME, '숲길: 관 빈터에서 성문 앞까지(story.md 4절)', open_cell, start, 'northeast', marks, f'own/r3d/{NAME}')
