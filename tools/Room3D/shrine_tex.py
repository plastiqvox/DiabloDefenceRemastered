"""제사장(island.py)의 돌 질감을 굽는다. 원본은 GPT 의 그림 생성으로 만든 것이다.

blender -b --factory-startup --python-exit-code 1 -P tools/Room3D/shrine_tex.py -- <원본 폴더>

원본 폴더의 stone·flag·moss·cliff·earth.png 에서 이음매를 없애고 넓은 얼룩을 고르게 한 색 그림과,
밝기에서 뽑은 법선 그림을 OwnAssets/r3d/tex/shrine_<이름>/ 에 쓴다.
frieze.png 는 높이 그림이다. 네 줄(덩굴·잎·네 잎·밧줄)로 잘라 shrine_frieze.npz 에 담고 hewn.py 가 돌에 새긴다.
"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import wild
from wild import bpy

SRC = sys.argv[sys.argv.index('--') + 1]
TEX = os.path.join(wild.OWN, 'r3d', 'tex')
LUMA = np.array([0.299, 0.587, 0.114], dtype=np.float32)
SIZE = 1024


def read(path):
    img = bpy.data.images.load(os.path.abspath(path))
    img.colorspace_settings.name = 'Non-Color'
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    return px.reshape(h, w, 4)[::-1, :, :3]


def blur(a, s):
    """이음매가 이어지게 감아서 흐린다."""
    f = np.fft.rfft2(a, axes=(0, 1))
    y, x = np.fft.fftfreq(a.shape[0])[:, None], np.fft.rfftfreq(a.shape[1])[None]
    k = np.exp(-2 * (np.pi * s) ** 2 * (x * x + y * y))
    return np.fft.irfft2(f * (k[..., None] if a.ndim == 3 else k), a.shape[:2], axes=(0, 1)).astype(np.float32)


def wrap(a, m, axis):
    """양 끝 m 점을 겹쳐 잇는다. 섞인 자리가 흐려지지 않게 평균에서 벗어난 만큼을 키운다."""
    a = np.moveaxis(a, axis, 0)
    n = len(a) - m
    t = np.linspace(0, 1, m, dtype=np.float32).reshape(-1, *[1] * (a.ndim - 1))
    t = t * t * (3 - 2 * t)
    mid = a.mean((0, 1), keepdims=True) if a.ndim == 3 else a.mean()
    mix = mid + ((a[n:] - mid) * (1 - t) + (a[:m] - mid) * t) / np.sqrt(t * t + (1 - t) ** 2)
    return np.moveaxis(np.concatenate([mix, a[m:n]]), 0, axis)


def fit(a):
    """1254 → 1024. 가운데를 잘라도 이음매가 어긋나므로 크기를 줄인다(주기 그림의 저주파만 남긴다)."""
    f = np.fft.fftshift(np.fft.fft2(a, axes=(0, 1)), axes=(0, 1))
    (h, w), k = a.shape[:2], SIZE // 2
    f = f[h // 2 - k:h // 2 + k, w // 2 - k:w // 2 + k]
    return np.real(np.fft.ifft2(np.fft.ifftshift(f, axes=(0, 1)), axes=(0, 1))).astype(np.float32) * (SIZE * SIZE / (h * w))


def bake(name, mean, even, punch, steep, soft=1.2, raise_moss=0.0, chroma=1.0, knee=1.45):
    """mean = 맞출 평균 밝기, even = 넓은 얼룩을 고르는 정도, punch = 중간 크기 무늬를 키우는 정도, steep = 법선이 가파른 자리(95%)의 기울기, knee = 평균의 이 배수보다 밝은 얼룩(지의류)을 누른다."""
    color = fit(wrap(wrap(read(os.path.join(SRC, name + '.png')), 110, 0), 110, 1))
    luma = color @ LUMA
    wide = blur(luma, 120)
    color = color * (luma.mean() / np.maximum(0.03, wide))[..., None] ** even
    luma = color @ LUMA
    mid = blur(luma, 1.6) - blur(luma, 22)
    color = color * np.clip(1 + punch * mid / np.maximum(0.06, blur(luma, 22)), 0.35, 1.9)[..., None]
    luma = color @ LUMA
    level = luma / luma.mean()
    color = color * np.where(level > knee, (knee + (level - knee) * 0.30) / np.maximum(1e-6, level), 1)[..., None]
    luma = color @ LUMA
    color = luma[..., None] + (color - luma[..., None]) * chroma
    color = np.clip(color * (mean / luma.mean()), 0, 1)
    wild.save_image(color, os.path.join(TEX, 'shrine_' + name, 'diff.jpg'), 92)

    luma = color @ LUMA / mean
    high = 0.55 * (blur(luma, soft) - blur(luma, 9)) + 0.45 * (blur(luma, 2.6) - blur(luma, 30))
    # 금과 홈은 둘레보다 뚜렷이 어두운 가는 선이다
    high -= 0.9 * blur(np.clip(blur(luma, 6) - blur(luma, 0.9) - 0.10, 0, 1), 0.9)
    if raise_moss:      # 이끼는 어둡지만 돌보다 솟아 있다
        green = blur(np.clip((color[..., 1] - np.maximum(color[..., 0], color[..., 2])) * 14, 0, 1), 2.4)
        high = high * (1 - 0.6 * green) + raise_moss * (green + 0.25 * (blur(luma, 1.0) - blur(luma, 5)) * green)
    gx, gy = np.roll(high, -1, 1) - np.roll(high, 1, 1), np.roll(high, -1, 0) - np.roll(high, 1, 0)      # gy 는 그림의 아래쪽
    k = steep / np.percentile(np.hypot(gx, gy), 95)
    gx, gy = gx * k, gy * k
    n = np.stack([-gx, gy, np.ones_like(gx)], 2)
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    wild.save_image(n * 0.5 + 0.5, os.path.join(TEX, 'shrine_' + name, 'nor.jpg'), 95)
    print('SHRINE', name, color.shape, 'luma', round(float((color @ LUMA).mean()), 3), flush=True)


# 법선은 누른다. 낮게 비추는 촛불에 잔굴곡이 물결처럼 번들거린다
bake('stone', 0.43, 0.38, 0.30, 0.40, knee=1.6)
bake('flag', 0.43, 0.40, 0.45, 0.32, knee=1.6)
bake('moss', 0.38, 0.40, 0.10, 0.45, raise_moss=0.12, knee=1.5)
bake('cliff', 0.38, 0.40, 0.15, 0.55, knee=1.5)
bake('earth', 0.36, 0.45, 0.25, 0.50, knee=1.6)


def row(a, name, y0, y1, period):
    """높이 그림의 한 줄을 무늬가 몇 번 되풀이되는 길이로 자른다. period = 어림한 주기(점)."""
    a = a[y0:y1]
    best = None
    for n in range(1, 40):
        for q in np.arange(period - 6, period + 6.01, 1.0):
            w = int(round(n * q))
            if w < a.shape[1] * 0.55 or w > a.shape[1] - 14:
                continue
            for x in range(0, a.shape[1] - w - 12, 6):
                gap = float(np.abs(a[:, x:x + 12] - a[:, x + w:x + w + 12]).mean())
                if best is None or gap < best[0]:
                    best = (gap, x, w, n)
    gap, x, w, n = best
    t = np.linspace(0, 1, 12)[None]
    out = a[:, x:x + w].copy()
    out[:, :12] = a[:, x + w:x + w + 12] * (1 - t) + out[:, :12] * t
    print('FRIEZE', name, out.shape, 'repeat', n, 'gap', round(gap, 4), flush=True)
    return (np.clip(out, 0, 1) * 255).astype(np.uint8), n


art = read(os.path.join(SRC, 'frieze.png')) @ LUMA
k = art.shape[0] / 640
rows = {'vine': (2, 174, 214), 'leaf': (182, 345, 98), 'quatrefoil': (360, 524, 160), 'rope': (540, 638, 49)}
pack = {}
for name, (y0, y1, period) in rows.items():
    pack[name], n = row(art, name, int(y0 * k), int(y1 * k), period * k)
    pack[name + '_n'] = n
np.savez_compressed(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'shrine_frieze.npz'), **pack)
