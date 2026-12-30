"""숲에 앉는 까마귀의 깃 질감을 굽는다(2026-12-27).

    python crow.py <OwnAssets/r3d/wild/crow_diff.png>

256×256 한 장. 32픽셀 너비 여덟 칸 가운데 왼쪽 네 칸은 날개깃과 꼬리깃(위 = 깃뿌리, 아래 = 깃끝), 다음 두 칸의 위쪽 절반은 몸을 덮은 비늘깃,
오른쪽 띠는 위에서부터 부리, 다리 비늘, 솜털, 눈알, 눈에 비친 빛이다. 자리는 Rendering/CrowBody.cs 와 같아야 한다.
"""
import struct
import sys
import zlib

import numpy as np

N = 256
rng = np.random.default_rng(0xC40)


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def vane(h, seed, split, edge, quill=1.0):
    """깃 한 장. quill 은 깃대가 드러나는 정도(비늘깃은 거의 안 보인다). 깃대에서 비스듬히 나가는 깃가지와 갈라진 틈, 볕에 바랜 가장자리."""
    r = np.random.default_rng(seed)
    y, x = np.mgrid[0:h, 0:32]
    u, t = (x - 15.5) / 15.5, (y + 0.5) / h
    away = np.abs(u)
    along = y - away * 13                                 # 깃가지는 끝 쪽으로 눕는다
    fine = np.interp(along, np.arange(-20, h + 4), r.uniform(-1, 1, h + 24))
    broad = np.interp(along / 7, np.arange(-4, h), r.uniform(-1, 1, h + 4))
    lum = 0.105 + 0.020 * fine + 0.022 * broad
    lum += 0.030 * np.exp(-((away - 0.38) / 0.22) ** 2) * (1 - 0.5 * t)      # 깃판의 볼록한 데에 도는 윤기
    lum += edge * smooth(0.70, 0.96, away) * (0.55 + 0.45 * fine) + edge * 1.1 * smooth(0.84, 0.99, t)
    for _ in range(split):                                                     # 깃가지가 벌어진 틈
        at, side = r.uniform(0.35, 0.95) * h, r.choice([-1, 1])
        gap = np.exp(-((along - at) / r.uniform(0.7, 1.4)) ** 2) * smooth(r.uniform(0.25, 0.6), 0.95, u * side)
        lum *= 1 - 0.75 * gap
    shaft = np.exp(-(u / (0.075 - 0.040 * t)) ** 2)
    lum = lum * (1 - 0.55 * quill * np.exp(-((away - 0.13) / 0.07) ** 2)) + 0.10 * quill * shaft * (1 - 0.6 * t)
    lum *= 0.72 + 0.28 * smooth(0.0, 0.35, t)
    # 볼록한 데는 남보랏빛, 바랜 가장자리는 흙빛
    cool = np.exp(-((away - 0.38) / 0.25) ** 2)[..., None]
    rgb = lum[..., None] * (np.array([1.09, 0.99, 0.92]) * (1 - cool) + np.array([0.97, 0.95, 1.10]) * cool)
    return rgb


img = np.full((N, N, 3), 0.075)
for c in range(4):
    img[:, c * 32:c * 32 + 32] = vane(N, 11 + c, 5, 0.050)
for c in range(2):
    img[:N // 2, 128 + c * 32:160 + c * 32] = vane(N // 2, 31 + c, 2, 0.030, 0.12)
    img[N // 2:, 128 + c * 32:160 + c * 32] = vane(N // 2, 41 + c, 2, 0.030, 0.12)
y, x = np.mgrid[0:64, 0:64]
grain = np.repeat(rng.uniform(-1, 1, (64, 1)), 64, 1) * 0.5 + rng.uniform(-1, 1, (64, 64)) * 0.5
horn = 0.115 + 0.018 * grain + 0.05 * smooth(40, 64, x)
img[0:64, 192:] = horn[..., None] * np.array([1.06, 1.0, 0.95])
scale = 0.085 + 0.055 * (np.abs((y % 8) - 3.5) < 2.4) + 0.012 * grain
img[64:128, 192:] = scale[..., None] * np.array([1.08, 1.0, 0.92])
img[128:192, 192:] = (0.060 + 0.012 * grain)[..., None] * np.array([1.05, 1.0, 0.95])
img[192:, 192:] = 0.012
img[236:248, 218:230] = 0.85        # 둘레를 까맣게 비워 작은 밉에서 부리로 번지지 않게 한다

data = (np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)
raw = b"".join(b"\0" + row.tobytes() for row in data)
chunk = lambda k, d: struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d))
with open(sys.argv[1], "wb") as f:
    f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", N, N, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))
