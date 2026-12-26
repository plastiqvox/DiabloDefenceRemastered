"""그림 읽고 쓰기와 칠에 함께 쓰는 셈. Blender 에 든 파이썬의 OpenImageIO 를 쓴다.

.f32 는 붓질 도구(brush)와 주고받는 꼴이다: int32 너비, 높이, 채널 뒤에 float32 줄.
"""
import os

import numpy as np
import OpenImageIO as oiio

# 재질 번호. 원화 조각(atlas)과 구운 자료(bake)가 같은 번호를 쓴다
CLASS = dict(rag=1, linen=2, skin=3, flesh=4, band=5, wood=6, rope=7, hair=8, wax=9, metal=10, dark=11, flame=12, boil=13, glass=14, bronze=15)
LUMA = np.array([0.3, 0.59, 0.11], np.float32)


def background():
    """굽고 칠하는 동안 다른 일을 방해하지 않게 우선순위를 낮춘다."""
    if os.name == 'nt':
        import ctypes
        kernel = ctypes.windll.kernel32
        kernel.SetPriorityClass(kernel.GetCurrentProcess(), 0x4000)


def read(path):
    return oiio.ImageBuf(path).get_pixels(oiio.FLOAT)


def write(path, a):
    """색에 알파를 곱하지 않은 그림을 그대로 적는다. 알려 주지 않으면 저장할 때 알파로 한 번 더 나눠 가장자리가 하얗게 뜬다."""
    a = np.ascontiguousarray(np.clip(a, 0, 1).astype(np.float32))
    spec = oiio.ImageSpec(a.shape[1], a.shape[0], a.shape[2], oiio.UINT8)
    spec.attribute('oiio:UnassociatedAlpha', 1)
    b = oiio.ImageBuf(spec)
    b.set_pixels(oiio.ROI(), a)
    b.write(path)


def read_layers(path):
    """다중 층 EXR → {층 이름: 그림}."""
    out = {}
    i = oiio.ImageInput.open(path)
    n = 0
    while i.seek_subimage(n, 0):
        s = i.spec()
        out[s.channelnames[0].split('.')[1]] = i.read_image(n, 0, 0, s.nchannels, oiio.FLOAT)
        n += 1
    i.close()
    return out


def write_f32(path, a):
    with open(path, 'wb') as f:
        np.array([a.shape[1], a.shape[0], a.shape[2]], np.int32).tofile(f)
        a.astype(np.float32).tofile(f)


def read_f32(path):
    with open(path, 'rb') as f:
        w, h, c = np.fromfile(f, np.int32, 3)
        return np.fromfile(f, np.float32).reshape(h, w, c)


def box(a, r):
    """한 변이 2r+1 인 상자 평균."""
    for ax in (0, 1):
        n = a.shape[ax]
        pad = [(0, 0)] * a.ndim
        pad[ax] = (r + 1, r)
        c = np.cumsum(np.pad(a, pad, mode='edge'), ax, dtype=np.float64)
        hi, lo = [slice(None)] * a.ndim, [slice(None)] * a.ndim
        hi[ax], lo[ax] = slice(2 * r + 1, 2 * r + 1 + n), slice(0, n)
        a = (c[tuple(hi)] - c[tuple(lo)]) / (2 * r + 1)
    return a.astype(np.float32)


def soft(a, r):
    return box(box(a, r), r)


def soft_in(l, m, r):
    """m 안쪽 값만 섞은 평균. 바깥의 빈 자리가 번져 들지 않는다."""
    return soft(l * m, r) / np.maximum(soft(m.astype(np.float32), r), 1e-4)


def rank(l, m):
    """m 안에서 밝기 순위(0~1). 원화와 모형의 밝기 분포가 달라도 서로 견줄 수 있다."""
    o = np.zeros(l.shape, np.float32)
    v = l[m]
    i = np.argsort(v, kind='stable')
    r = np.empty(len(v), np.float32)
    r[i] = (np.arange(len(v)) + 0.5) / len(v)
    o[m] = r
    return o


def shift(a, dy, dx):
    return np.roll(np.roll(a, dy, 0), dx, 1)
