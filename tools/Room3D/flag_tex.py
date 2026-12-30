"""성문 앞 포석의 질감을 굽는다: 성당 바닥 석판(monastery_stone_floor)에서 화면 크기로도 읽히는 금, 얼룩, 이 빠진 자리만 키운다.

blender -b --factory-startup --python-exit-code 1 -P tools/Room3D/flag_tex.py

게임에서 돌 한 장은 100px 안팎이라 원본 그대로는 잔무늬가 밉맵에 뭉개져 민무늬 판으로 보인다.
"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import wild
from wild import bpy

TEX = os.path.join(wild.OWN, 'r3d', 'tex')


def read(path):
    img = bpy.data.images.load(path)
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


color = read(os.path.join(TEX, 'monastery_stone_floor', 'diff.png'))
normal = read(os.path.join(TEX, 'monastery_stone_floor', 'nor.png')) * 2 - 1
luma = color @ np.array([0.299, 0.587, 0.114], dtype=np.float32)
mid = blur(luma, 2.2) - blur(luma, 26)                 # 얼룩과 이 빠진 자리
line = np.clip(blur(luma, 7) - blur(luma, 1.2) - 0.022, 0, 1)      # 금과 줄눈: 둘레보다 어두운 가는 선
line = blur(line, 1.6)
gain = np.clip(1 + (1.9 * mid - 5.2 * line) / np.maximum(0.12, blur(luma, 26)), 0.22, 1.75)
wild.save_image(color * gain[..., None], os.path.join(TEX, 'gate_flag', 'diff.png'))
# 법선은 오히려 누른다. 낮게 비추는 촛불에 잔굴곡이 물결처럼 번들거린다. 짙어진 선만 파인 홈으로 읽히게 한다
high = 0.8 * blur(mid, 1.6) - 1.5 * line
gx = (np.roll(high, -1, 1) - np.roll(high, 1, 1)) * 2.2
gy = (np.roll(high, -1, 0) - np.roll(high, 1, 0)) * 2.2      # 그림의 아래쪽
bend = np.stack([normal[..., 0] * 0.75 - gx * 2, normal[..., 1] * 0.75 + gy * 2, normal[..., 2]], 2)
bend /= np.linalg.norm(bend, axis=2, keepdims=True)
wild.save_image(bend * 0.5 + 0.5, os.path.join(TEX, 'gate_flag', 'nor.png'))
print('FLAG', color.shape, float(gain.min()), float(gain.max()))
