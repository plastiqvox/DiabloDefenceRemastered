"""열쇠 장과 장마다의 몸 상태.

열쇠 장에 먼저 칠을 하고, 다른 장은 같은 몸 자리의 칠을 물려받는다. 그래서 움직여도 붓질이 자글거리지 않는다.
"""
import os

import numpy as np

import rig
import sim

KEYS = [('idle', 0), ('attack', 13), ('gaze', 0), ('pray', 0), ('die', 15), ('walk', 12)]
# 동작마다 물려받을 열쇠. 앞의 것일수록 먼저 쓴다
USE = dict(idle=[0, 1], walk=[0, 1, 5], attack=[0, 1], cast=[0, 1], swing=[0, 1], hit=[0, 1], gaze=[0, 1, 2], notice=[0, 1, 2], pray=[0, 1, 3], rise=[0, 1, 3], die=[0, 1, 3, 4])
MOST = 4
CELL, FOOT = (240, 208), 136            # 굽는 화면(1배 px)과 발 높이. 시트에 묶을 때 동작에 맞는 칸으로 자른다


def body(name):
    """몸과 천을 빌려 올 동작. 후려치기는 시전과 몸이 같고 촉수만 다르다."""
    return 'cast' if name == 'attack' else name


def frames(name):
    return rig.FRAMES[body(name)]


_state = {}


def context(work, outfit, name, f):
    """천 풀이(<작업>/sim) 와 뼈대를 합친 그 장의 몸 상태. 부품의 place 가 이것을 받는다."""
    like = body(name)
    if (outfit, like) not in _state:
        z = np.load(os.path.join(work, 'sim', f'{outfit}_{like}.npz'))
        _state[outfit, like] = {k: z[k] for k in z.files}
    ctx = {k: a[f].astype(float) for k, a in _state[outfit, like].items()}
    t = f * rig.STEP[like]
    ctx['q'] = rig.solve(rig.pose(like, t), sim.OUTFITS[outfit]['load'])
    ctx['motion'], ctx['t'] = name, t
    return ctx
