"""섬 아래 은하수의 그림 둘(HdrScene.fx 의 StarDisplay 가 쓴다).

blender -b --factory-startup --python-exit-code 1 -P tools/Room3D/stars.py

galaxy.jpg : 위에서 내려다본 나선 은하. 셰이더가 섬과 같은 등각으로 눕히고 아주 천천히 돌린다. 낱별은 셰이더가 찍으므로 여기에는 없다.
signs.png  : 별자리 열둘. R = 별과 옅은 빛무리, G = (번호 + 0.5) × 20 / 255. 켜진 수보다 번호가 작은 것만 보인다.
둘 다 은하 한가운데가 그림 가운데이고 반폭이 SPAN(월드 px)이다.
"""
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import wild

SPAN = 900.0
OUT = os.path.join(wild.OWN, 'r3d', 'stars')


def cloud(n, beta, seed, low=1.0):
    """주파수마다 1/f^beta 로 줄인 잡음(평균 0, 표준편차 1)."""
    rng = np.random.default_rng(seed)
    f = np.fft.rfft2(rng.standard_normal((n, n)))
    ky, kx = np.fft.fftfreq(n)[:, None] * n, np.fft.rfftfreq(n)[None] * n
    k = np.sqrt(kx * kx + ky * ky)
    f *= np.where(k < low, 0, 1 / np.maximum(k, 1) ** beta)
    a = np.fft.irfft2(f, s=(n, n))
    return ((a - a.mean()) / a.std()).astype(np.float32)


def step(a, b, v):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def galaxy(n=2048):
    ax = (np.arange(n) + 0.5) / n * 2 - 1
    x, y = np.meshgrid(ax.astype(np.float32), ax.astype(np.float32))
    wx, wy = cloud(n, 2.0, 1, 2), cloud(n, 2.0, 2, 2)
    x2, y2 = x + 0.030 * wx, y + 0.030 * wy
    r, th = np.hypot(x2, y2), np.arctan2(y2, x2)
    turn = np.log(np.maximum(r, 0.02) / 0.1) / math.tan(math.radians(19))
    arm = (0.5 + 0.5 * np.cos(2 * (th - turn))) ** 2.2
    side = (0.5 + 0.5 * np.cos(4 * (th - turn) + 1.1)) ** 3.0
    fine, mid, big = cloud(n, 1.25, 3, 6), cloud(n, 1.7, 4, 3), cloud(n, 2.2, 5, 1.5)
    disc = np.exp(-(r / 0.62) ** 2.2) * (1 - 0.35 * np.exp(-(r / 0.16) ** 2))
    mass = disc * (0.16 + 0.78 * arm + 0.26 * side) * np.exp(0.48 * mid + 0.20 * fine)
    # 팔 안쪽을 따라 흐르는 어두운 먼지 띠
    lane = (0.5 + 0.5 * np.cos(2 * (th - turn) - 1.05)) ** 5
    vein = np.exp(-np.abs(cloud(n, 1.55, 6, 5)) * 3.2)
    dark = np.clip(0.78 * lane * step(-0.9, 0.8, mid) + 0.62 * vein * step(-0.4, 1.2, big), 0, 0.93)
    glow = mass * (1 - dark)
    # 별이 뭉친 자리와 빈 자리. 낱별은 셰이더가 이 밝기를 따라 찍는다
    glow = glow * np.exp(0.42 * cloud(n, 1.0, 9, 14) - 0.09)
    core = np.exp(-(r / 0.105) ** 1.3)
    warm = np.clip(np.exp(-(r / 0.40) ** 1.8) + 0.55 * step(0.2, 1.6, big), 0, 1)[..., None]
    blue, sand = np.array([0.30, 0.42, 0.70], np.float32), np.array([0.78, 0.52, 0.36], np.float32)
    rgb = glow[..., None] * (blue * (1 - warm) + sand * warm) * 1.05
    # 멀리 번지는 보랏빛과 청록빛 성운
    haze = np.exp(-(r / 0.80) ** 2.4)
    for seed, col in ((21, (0.20, 0.09, 0.30)), (22, (0.05, 0.20, 0.24))):
        rgb += (step(0.2, 2.3, cloud(n, 1.9, seed, 2)) * haze * (1 - 0.8 * dark))[..., None] * np.array(col, np.float32) * 0.9
    # 새 별이 나는 자리의 옅은 붉은 기
    knot = step(1.55, 2.7, cloud(n, 1.2, 8, 12)) * arm * disc
    rgb += knot[..., None] * np.array([0.42, 0.11, 0.16], np.float32) * 0.8
    rgb += core[..., None] * np.array([0.62, 0.48, 0.34], np.float32) * 0.62
    rgb += np.array([0.010, 0.013, 0.021], np.float32) * (1 + 0.5 * big[..., None].clip(-1, 1))
    rgb = rgb / (1 + 0.55 * rgb.max(2, keepdims=True))
    wild.save_image(rgb, os.path.join(OUT, 'galaxy.jpg'), 94)


def signs(n=1536):
    rng = np.random.default_rng(12)
    px = 2 * SPAN / n
    red, best, idx = np.zeros((n, n), np.float32), np.full((n, n), 1e9, np.float32), np.zeros((n, n), np.float32)
    c = (np.arange(n) + 0.5) * px - SPAN
    x, y = np.meshgrid(c.astype(np.float32), c.astype(np.float32))
    # 첫 별자리들이 섬 앞과 옆의 잘 보이는 하늘에 놓이게 차례를 정한다
    for k, deg in enumerate((24, 158, 62, 335, 205, 118, 0, 180, 300, 242, 88, 270)):
        a = math.radians(deg + rng.uniform(-5, 5))
        far = 520 + 60 * rng.uniform(-1, 1)
        cx, cy = math.cos(a) * far, math.sin(a) * far
        d = np.hypot(x - cx, y - cy)
        near = d < best
        best[near], idx[near] = d[near], k
        # 별 예닐곱이 꺾인 줄을 이루며 놓인다. 줄은 긋지 않는다
        at, dirn = np.array([cx, cy]) - 60 * np.array([math.cos(a + 1.4), math.sin(a + 1.4)]), a + 1.4
        for i in range(int(rng.integers(6, 9))):
            power = rng.uniform(0.35, 0.9) if i % 3 else 1.25
            q = np.hypot(x - at[0], (y - at[1]) * 0.5)
            red += power * (np.exp(-(q / 1.25) ** 2) + 0.20 * np.exp(-(q / 5.0) ** 1.4))
            red += 0.045 * np.exp(-((x - at[0]) ** 2 + (y - at[1]) ** 2) / 34.0 ** 2)
            dirn += rng.uniform(-1.5, 1.5)
            at = at + rng.uniform(16, 52) * np.array([math.cos(dirn), 1.35 * math.sin(dirn)])
    wild.save_image(np.stack([red, (idx + 0.5) * 20 / 255, np.zeros_like(red)], 2), os.path.join(OUT, 'signs.png'))


galaxy()
signs()
print('EXPORT', OUT, [(f, os.path.getsize(os.path.join(OUT, f))) for f in os.listdir(OUT)])
