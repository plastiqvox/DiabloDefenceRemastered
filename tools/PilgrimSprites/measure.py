"""게임이 쓰는 자리를 모형에서 잰다: python measure.py <작업 폴더> [차림…]

먼저 시전(cast) 때 볼트를 모으고 쏘는 촉수 끝을 PilgrimBody.cs 의 표 꼴로 쓴다(방향마다 한 줄, 장마다 바닥 x·바닥 y·높이, 0.1px).
표는 고른 차림의 평균이고, 차림마다 거기서 얼마나 떨어지는지도 적는다.
이어서 동작마다 몸이 발에서 어디까지 나가는지(1배 px)를 적는다. 시트의 칸을 정할 때 본다.
"""
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import horror
import keyframes
import outfits
import sim

FLAT, TALL = 0.5, math.cos(math.radians(30))        # 30도 내려다볼 때 바닥의 앞뒤와 높이가 화면에서 줄어드는 비율


def faced(P, d):
    """방향 d 로 선 몸의 점들 → 화면 가로, 화면 바닥 세로(아래가 +), 화면 높이."""
    a = math.radians(-180 - 45 * d)
    x = P[..., 0] * math.cos(a) - P[..., 1] * math.sin(a)
    y = P[..., 0] * math.sin(a) + P[..., 1] * math.cos(a)
    return np.stack([x, -y * FLAT, P[..., 2] * TALL], -1)


def cast_tips(work, outfit):
    """방향 × 장 × (바닥 x, 바닥 y, 높이)."""
    P = np.array([horror.bolt_point(keyframes.context(work, outfit, 'cast', f)) for f in range(keyframes.frames('cast'))])
    return np.array([faced(P, d) for d in range(8)])


def reach(work, outfit, parts, name):
    """동작 하나에서 몸이 나가는 범위(왼쪽, 오른쪽, 위, 아래)와 가장 낮은 높이."""
    lo, hi, low = np.full(2, np.inf), np.full(2, -np.inf), np.inf
    for f in range(keyframes.frames(name)):
        ctx = keyframes.context(work, outfit, name, f)
        P = np.concatenate([np.asarray(p.place(ctx)).reshape(-1, 3) for p in parts])
        low = min(low, P[:, 2].min())
        for d in range(8):
            v = faced(P, d)
            at = np.stack([v[:, 0], v[:, 1] - v[:, 2]], 1)
            lo, hi = np.minimum(lo, at.min(0)), np.maximum(hi, at.max(0))
    return lo[0], hi[0], lo[1], hi[1], low


if __name__ == '__main__':
    work = sys.argv[1]
    chosen = sys.argv[2:] or list(sim.OUTFITS)
    tips = {o: cast_tips(work, o) for o in chosen}
    mean = sum(tips.values()) / len(tips)
    print('시전 촉수 끝:', ' '.join(chosen))
    for row in np.round(mean * 10).astype(int):
        print('        ' + ', '.join(map(str, row.ravel())) + ',')
    for o in chosen:
        print(f'{o}: 평균에서 최대 {np.linalg.norm(tips[o] - mean, axis=-1).max():.2f}px')
    for o in chosen:
        parts = outfits.build(o)
        for name in keyframes.USE:
            x0, x1, y0, y1, low = reach(work, o, parts, name)
            print(f'{o:8}{name:7} 가로 {x0:7.1f} ~{x1:6.1f}  세로 {y0:6.1f} ~{y1:5.1f}' + ('  바닥 아래 %.1f' % -low if low < -1 else ''), flush=True)
