"""도감에 넣을 전신 그림: python portrait.py <차림> <작업 폴더> <동작><장>_<방향> <나올 파일.png> [--seed 1] [--size 0.80]

bake.py 를 `--zoom 20 --pitch 76 --yaw 24` 처럼 눕히지 않은 카메라로 구운 칸 하나를 시트와 같은 붓질로 칠하고, 어두운 바탕에 세운다.
"""
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
from brushwork import Brush, Cell, finish, wanted
from image import LUMA, background, soft, write

WIDE, HIGH = 1024, 1536
FLOOR = 0.905                           # 발끝이 놓이는 높이


def resize(a, w, h):
    """넓이 평균으로 줄인다."""
    def axis(a, n):
        m = a.shape[0]
        edge = np.linspace(0, m, n + 1)
        total = np.concatenate([np.zeros((1,) + a.shape[1:]), np.cumsum(a, 0, dtype=np.float64)], 0)
        i = np.minimum(edge.astype(int), m - 1)
        f = (edge - i).reshape((-1,) + (1,) * (a.ndim - 1))
        at = total[i] * (1 - f) + total[i + 1] * f
        return ((at[1:] - at[:-1]) * n / m).astype(np.float32)
    return axis(axis(a, h).swapaxes(0, 1), w).swapaxes(0, 1)


def cloud(rng, w, h, fx, fy, octaves=5):
    """구름 무늬 0~1. fx, fy 는 가로세로에 드는 덩어리 수."""
    out, gain, total = np.zeros((h, w), np.float32), 1.0, 0.0
    for _ in range(octaves):
        gy, gx = max(2, int(fy)) + 3, max(2, int(fx)) + 3
        g = rng.random((gy, gx)).astype(np.float32)
        y, x = np.linspace(0, gy - 3.001, h), np.linspace(0, gx - 3.001, w)
        iy, ix = y.astype(int), x.astype(int)
        s = lambda t: t * t * (3 - 2 * t)
        uy, ux = s(y - iy)[:, None], s(x - ix)[None]
        a = g[iy][:, ix] * (1 - ux) + g[iy][:, ix + 1] * ux
        b = g[iy + 1][:, ix] * (1 - ux) + g[iy + 1][:, ix + 1] * ux
        out += gain * (a * (1 - uy) + b * uy)
        total += gain
        gain *= 0.55
        fx, fy = fx * 2.05, fy * 2.05
    return out / total


def backdrop(rng):
    """왼쪽 위에서 흐린 빛이 드는 어두운 바탕과, 발밑의 축축한 흙."""
    y, x = np.mgrid[0:HIGH, 0:WIDE].astype(np.float32)
    u, v = x / WIDE, y / HIGH
    smoke = cloud(rng, WIDE, HIGH, 3, 5)
    drift = cloud(rng, WIDE, HIGH, 9, 4)
    light = np.exp(-(((u - 0.16) / 0.55) ** 2 + ((v - 0.10) / 0.42) ** 2))
    middle = np.exp(-(((u - 0.5) / 0.52) ** 2 + ((v - 0.50) / 0.44) ** 2))
    wisp = np.clip((smoke - 0.34) * 2.6, 0, 1.3)
    tone = 0.050 + 0.34 * light * (0.18 + wisp) + 0.120 * middle * (0.25 + 1.0 * np.clip((drift - 0.3) * 2.2, 0, 1.2))
    colour = np.array([1.0, 0.77, 0.56]) * light[..., None] + np.array([0.98, 0.86, 0.74]) * (1 - light[..., None])
    p = tone[..., None] * colour
    # 흙바닥: 앞으로 올수록 결이 굵다
    line = 0.80
    down = np.clip((v - line) / (1 - line), 0, 1)
    soil = cloud(rng, WIDE, HIGH, 16, 90, 5) * 0.55 + cloud(rng, WIDE, HIGH, 60, 230, 3) * 0.45
    ground = (0.075 + 0.50 * np.clip(soil - 0.38, 0, 1)) * (0.35 + 0.9 * np.exp(-(((u - 0.45) / 0.42) ** 2 + ((v - 0.905) / 0.09) ** 2)))
    on = np.clip((v - line + 0.012 * (drift - 0.5)) / 0.05, 0, 1)
    on = (on * on * (3 - 2 * on))[..., None]
    p = p * (1 - on) + ground[..., None] * np.array([0.98, 0.80, 0.62]) * on
    fog = np.exp(-((v - line - 0.015) / 0.055) ** 2) * (0.25 + 0.75 * smoke)
    p += (fog * 0.075)[..., None] * np.array([0.95, 0.88, 0.80])
    return p.astype(np.float32), down


def main(A):
    option = lambda n, other: A[A.index(n) + 1] if n in A else other
    outfit, work, name, path = A[:4]
    size = float(option('--size', 0.80))
    background()
    c = Cell(f'{work}/{outfit}/{name}')
    o = Brush(work, 4)(f'{work}/{outfit}/{name}', wanted(c), None)
    fig = finish(c, o)
    a = fig[..., 3]
    ys, xs = np.where(a > 0.5)
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    m = 60                              # 불빛이 번질 여백
    y0, x0 = max(0, y0 - m), max(0, x0 - m)
    fig = fig[y0:y1 + m, x0:x1 + m]
    k = min(size * HIGH / (y1 - y0 - m), 0.90 * WIDE / (x1 - x0 - m))
    w, h = int(fig.shape[1] * k), int(fig.shape[0] * k)
    s = resize(np.concatenate([fig[..., :3] * fig[..., 3:], fig[..., 3:]], 2), w, h)
    top, left = int(FLOOR * HIGH - (y1 - y0) * k), int((WIDE - w) / 2 + float(option('--right', 0)))
    layer = np.zeros((HIGH, WIDE, 4), np.float32)
    Y0, X0, Y1, X1 = max(0, top), max(0, left), min(HIGH, top + h), min(WIDE, left + w)
    layer[Y0:Y1, X0:X1] = s[Y0 - top:Y1 - top, X0 - left:X1 - left]

    rng = np.random.default_rng(int(option('--seed', 1)))
    p, down = backdrop(rng)
    # 발밑 그림자: 몸을 바닥에 눕혀 오른쪽 뒤로 뉜다
    al = layer[..., 3]
    foot = int(FLOOR * HIGH)
    lie = np.zeros_like(al)
    for i in range(0, 150):
        row = foot - 8 - i
        src = foot - 1 - int(i * 5.2)
        if 0 <= src < HIGH and row >= 0:
            lie[row] = np.roll(al[src], int(i * 0.9))
    touch = np.zeros_like(al)
    near = al[foot - 70:foot + 4].max(0)
    touch[foot - 26:foot + 10] = near
    dark = np.clip(soft(lie, 9) * 0.55 + soft(touch, 14) * 0.65, 0, 0.86)
    p *= (1 - dark)[..., None]
    # 몸을 두른 어둠과 테두리에 스민 공기
    p *= (1 - 0.35 * np.clip(soft(al, 40), 0, 1))[..., None]
    # 촛불과 등불이 뒤의 공기를 데운다
    hot = np.clip(layer[..., 0] - 0.80, 0, 1) * np.clip(layer[..., 0] - layer[..., 2] - 0.35, 0, 1) * 14
    p += (np.clip(soft(hot, 70) * 3.4 + soft(hot, 150) * 5.0, 0, 0.30) * (0.55 + 0.9 * cloud(rng, WIDE, HIGH, 4, 7)))[..., None] * np.array([1.0, 0.56, 0.24])
    # 위에서 드는 빛: 머리는 밝고 발치로 갈수록 가라앉는다
    v = np.arange(HIGH, dtype=np.float32) / HIGH
    fall = np.interp(v, [0.1, 0.35, 0.62, 0.9], [1.16, 1.12, 0.94, 0.72])[:, None, None]
    b = np.clip(layer[..., :3] / np.maximum(al[..., None], 1e-3), 0, 1)
    b = np.clip(b + (b - 0.30) * 0.16, 0, 1) * np.where((b[..., :1] > 0.8), 1, fall)
    p = p * (1 - al[..., None]) + b * al[..., None]
    # 발치에 깔린 안개가 몸 앞으로 조금 넘어온다
    y, x = np.mgrid[0:HIGH, 0:WIDE].astype(np.float32)
    mist = np.exp(-((y / HIGH - FLOOR - 0.012) / 0.028) ** 2) * np.clip(cloud(rng, WIDE, HIGH, 5, 26, 4) * 1.9 - 0.62, 0, 1)
    p += (mist * 0.11)[..., None] * np.array([0.92, 0.86, 0.80])
    edge = np.clip(1.08 - 0.62 * np.hypot((x / WIDE - 0.5) * 1.25, y / HIGH - 0.52) ** 2.2, 0, 1)
    p *= edge[..., None]
    p += (rng.normal(0, 0.006, (HIGH, WIDE)))[..., None]
    write(path, p.astype(np.float32))


if __name__ == '__main__':
    main(sys.argv[1:])
