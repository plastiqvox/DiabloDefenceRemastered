"""동작마다 천과 매단 것을 풀어 장별 상태를 저장한다: python sim.py <차림> <작업 폴더> [동작,…]

Blender 가 필요 없다(numpy 만 쓴다). 결과는 <작업 폴더>/sim/<차림>_<동작>.npz.
"""
import os
import sys
import time

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cloth
import rig
from rig import V, rad, rot, smooth, unit

DT = 1 / 60
# 차림마다 다른 것: 망토 길이, 등에 진 짐 때문에 굽는 각, 두건 모양
OUTFITS = {
    'staff': dict(cloak=52, load=0, cape=15.5),
    'bearer': dict(cloak=25, load=9, cape=14),
    'lantern': dict(cloak=38, load=-6, cape=19),
}


def skirt_rest():
    nv, nu = 18, 48
    a = np.linspace(0, 2 * np.pi, nu, endpoint=False)
    g = np.zeros((nv, nu, 3))
    for r in range(nv):
        s = r * 2.0
        w = 7.9 + 0.235 * s
        g[r] = np.stack([w * np.sin(a), w * 0.88 * np.cos(a), np.full(nu, 6.5 - s * 0.97)], 1)
    return g


def cape_rest(length, wrap, half, nu, back=1.0, front=1.0, spread=0.32, neck=5.4, shoulder=10.0, open_=False):
    """목에서 어깨를 덮고 내려오는 천. half = 등 가운데에서 앞섶까지 벌어진 각.
    open_ = 처음 놓을 때의 모양: 우산처럼 편 채로 어깨 위에서 떨어뜨려야 몸 안으로 말려 들지 않는다."""
    nv = int(round(length / 2.1)) + 1
    a = np.linspace(-np.pi, np.pi, nu, endpoint=False) if wrap else np.linspace(-rad(half), rad(half), nu)
    g = np.zeros((nv, nu, 3))
    scale = np.where(np.abs(a) < np.pi / 2, back + (1 - back) * np.sin(np.abs(a)) ** 2, front + (1 - front) * np.sin(np.abs(a)) ** 2)
    for r in range(nv):
        s = length * r / (nv - 1) * scale
        if open_ and r > 1:
            w, z = neck + 0.90 * s, 2.0 - 0.30 * s
        else:
            near = np.minimum(s, shoulder)
            w = neck + 0.86 * near + spread * (s - near)
            z = 2.2 - 0.50 * near - (s - near) * np.sqrt(1 - spread * spread)
        g[r] = np.stack([-w * np.sin(a) * 1.08, -w * np.cos(a) * 0.92, np.broadcast_to(z, (nu,))], 1)
    return g


def sleeve_rest():
    nv, nu = 12, 18
    a = np.linspace(0, 2 * np.pi, nu, endpoint=False)
    g = np.zeros((nv, nu, 3))
    for r in range(nv):
        k = r / (nv - 1)
        w = 3.9 + 3.1 * k ** 1.3
        g[r] = np.stack([w * np.cos(a), -w * np.sin(a), np.full(nu, -21.5 * k)], 1)
    return g


def arm_frame(a, b, side):
    z = unit(a - b)
    x = unit(np.cross(V(0, 1, 0.2), z)) if abs(z[1]) < 0.95 else V(1, 0, 0)
    y = np.cross(z, x)
    return np.stack([x, y, z], 1)


YOKE = 5
HOLD = 9.0      # 어깨 깃이 제 모양으로 돌아가는 빠르기(1/초)
# 망토는 소매 두께만큼 팔에서 더 떨어진다. 머리는 뺀다(넣으면 앞자락이 얼굴 위로 말려 올라간다)
FAT = np.array([0, 0, 0, 0, 0, 0, 0.6, 0, 1.0, 1.4, 1.0, 1.4])
BODY = [0, 1, 2, 3, 4, 5, 6, 8, 9, 10, 11]


def padded(c):
    return c[0][BODY], c[1][BODY], (c[2] + FAT)[BODY], (c[3] + FAT)[BODY]


def push_out(p, caps, thick):
    p = p.copy()
    for A, B, ra, rb in zip(*caps):
        ab = B - A
        t = np.clip((p - A) @ ab / max(1e-6, ab @ ab), 0, 1)
        d = p - A - t[:, None] * ab
        n = np.sqrt((d * d).sum(1)) + 1e-9
        p += d * np.maximum(0, (ra + (rb - ra) * t + thick) / n - 1)[:, None]
    return p


class Pendulum:
    """매단 것 하나. 길이는 그대로이고 끝이 흔들린다."""
    def __init__(self, length, damp):
        self.length, self.damp, self.p = length, damp, None

    def step(self, root):
        if self.p is None:
            self.p = root - V(0, 0, self.length)
            self.v = V(0, 0, 0)
        for _ in range(4):
            h = DT / 4
            self.v += V(0, 0, -cloth.G) * h
            self.v *= 1 - self.damp * h
            old = self.p
            q = old + self.v * h
            q = root + unit(q - root) * self.length
            q[2] = max(q[2], 3.0)
            self.v = (q - old) / h
            self.p = q
        return self.p.copy()


class Lag:
    """두건 끝처럼 몸보다 늦게 따라오는 점(어긋난 만큼만 돌려준다)."""
    def __init__(self, k=170.0, c=15.0, most=3.0):
        self.k, self.c, self.most, self.p = k, c, most, None

    def step(self, root):
        if self.p is None:
            self.p, self.v = root.copy(), V(0, 0, 0)
        for _ in range(4):
            self.v += ((root - self.p) * self.k - self.v * self.c) * DT / 4
            self.p = self.p + self.v * DT / 4
        d = self.p - root
        n = np.linalg.norm(d)
        return d * min(1.0, self.most / max(n, 1e-6))


class Wardrobe:
    def __init__(self, outfit):
        o = OUTFITS[outfit]
        self.load, self.cling, self.held = o['load'], 0.0, None
        self.skirt = skirt_rest()
        cloak = dict(length=o['cloak'], wrap=False, half=122, nu=46, front=0.82, back=1.14)
        cape = dict(length=o['cape'], wrap=True, half=180, nu=44, back=1.12, front=0.95, spread=0.45, neck=5.0)
        self.cloak, self.cape = cape_rest(**cloak), cape_rest(**cape)
        self.spread = dict(cloak=cape_rest(**cloak, open_=True), cape=cape_rest(**cape, open_=True))
        self.sleeve = sleeve_rest()
        self.c = dict(skirt=cloth.Cloth(self.skirt, True, 2), cloak=cloth.Cloth(self.cloak, False, YOKE, thick=0.7, drag=3.4), cape=cloth.Cloth(self.cape, True, YOKE, thick=1.2, drag=3.4),
                      sleeveR=cloth.Cloth(self.sleeve, True, 2, thick=0.35, bend=6e-4), sleeveL=cloth.Cloth(self.sleeve, True, 2, thick=0.35, bend=6e-4))
        self.lantern, self.bell, self.peak = Pendulum(9.0, 1.6), Pendulum(6.0, 2.0), Lag()

    def place(self, q):
        """몸에 붙은 채의 천 자리(처음 놓을 때와 맨 위 고정 줄에 쓴다)."""
        out = dict(skirt=q['P'] + self.skirt @ q['H'].T, cloak=q['top'] + self.cloak @ q['C'].T, cape=q['top'] + V(0, 0, 0.8) + self.cape @ q['C'].T)
        # 어깨를 덮는 줄은 몸에 얹혀 간다. 풀어 두면 앞이 트인 망토는 어깨에서 미끄러져 내린다
        caps = padded(rig.capsules(q))
        for n in ('cloak', 'cape'):
            for r in range(1, YOKE):
                for _ in range(3):
                    out[n][r] = push_out(out[n][r], caps, self.c[n].thick)
        for t, side in (('R', 1), ('L', -1)):
            f = arm_frame(q['S' + t], q['E' + t], side)
            out['sleeve' + t] = q['S' + t] + self.sleeve @ f.T
        return out

    def start(self, q):
        first = self.place(q)
        for n, lift in (('cloak', 0.0), ('cape', 1.2)):
            first[n] = q['top'] + V(0, 0, 0.8 + lift) + self.spread[n] @ q['C'].T
        for n, g in first.items():
            self.c[n].start(g)
        self.q, self.pin = q, self.place(q)

    def step(self, q, wind):
        pin = self.place(q)
        a, b = rig.capsules(self.q), rig.capsules(q)
        # 망토는 바람만이 아니라 등을 따라 움직인다. 몸이 확 꺾일 때 혼자 떠올라 뒤집히는 것을 막는다
        carry = tuple(np.asarray(wind) + self.cling * (0.5 * (q['top'] + q['mid']) - 0.5 * (self.q['top'] + self.q['mid'])) / DT)
        ride = carry
        if self.held is not None:                 # 가슴에 붙어 옮겨 갈 빠르기 + 기억해 둔 모양으로 돌아가는 빠르기
            x = self.c['cape'].x
            ride = np.asarray(wind) + (q['top'] + (x - self.q['top']) @ self.q['C'] @ q['C'].T - x) / DT + HOLD * (q['top'] + self.held @ q['C'].T - x)
        near = lambda n, wrap: (self.c[n].x.copy(), cloth.normals(self.c[n].grid(), wrap).reshape(-1, 3))
        for n in ('skirt', 'sleeveR', 'sleeveL', 'cloak', 'cape'):
            c = self.c[n]
            k = c.pinned
            if n in ('cloak', 'cape'):
                c.step(DT, self.pin[n][:k], pin[n][:k], padded(a), padded(b), carry if n == 'cloak' else ride, near('skirt', True) if n == 'cloak' else near('cloak', False), gap=1.7 if n == 'cloak' else 0.7)
            elif n == 'skirt':
                c.step(DT, self.pin[n][:k], pin[n][:k], tuple(x[:6] for x in a), tuple(x[:6] for x in b), wind)
            else:
                pick = [4, 5, 8, 9] if n == 'sleeveR' else [4, 5, 10, 11]
                c.step(DT, self.pin[n][:k], pin[n][:k], tuple(x[pick] for x in a), tuple(x[pick] for x in b), wind)
        self.q, self.pin = q, pin
        self.swing, self.ring = self.lantern.step(hook(q)), self.bell.step(q['WL'])
        self.drop = self.peak.step(q['skull'] + q['N'] @ V(0, -10, 2))

    def state(self):
        s = {n: c.grid() for n, c in self.c.items()}
        s['swing'], s['ring'], s['drop'] = self.swing, self.ring, self.drop
        return s


STAFF = 74.0


def hook(q):
    """갈고리 지팡이에서 초롱을 매단 자리."""
    ax = q['axis']
    f = unit(q['C'][:, 1] - ax * float(q['C'][:, 1] @ ax))
    return q['butt'] + ax * (STAFF - 4.5) + f * 6.2


def wind(name, t):
    if name == 'walk':
        w = 2 * np.pi * t / (rig.STEP['walk'] * rig.FRAMES['walk'])
        return (5 * np.sin(w), -rig.SPEED * 0.75, 0)
    w = 2 * np.pi * t / 1.92
    return (7 * np.sin(w), -5 + 4 * np.cos(w), 0)


def run(outfit, name, out):
    w = Wardrobe(outfit)
    if name in ('hit', 'die'):      # 몸이 확 꺾이는 동작에서는 망토가 머리 위로 뒤집히지 않게 무겁게 끈다
        w.c['cloak'].drag = w.c['cape'].drag = 9.0
        w.cling = 0.75
    if name in ('cast', 'swing'):             # 팔을 떨칠 때 망토가 어깨 위로 치솟지 않을 만큼만
        w.c['cloak'].drag = w.c['cape'].drag = 7.0
        w.cling = 0.6
    n, step = rig.FRAMES[name], rig.STEP[name]
    before = rig.BEFORE.get(name, name)
    span = rig.FRAMES[before] * rig.STEP[before]
    sub = max(1, round(step / DT))
    dt_clip = step / sub
    solve = lambda m, t: rig.solve(rig.pose(m, t), w.load)
    # 자리 잡기: 곧게 선 몸에서 시작해 앞 동작의 자세로 옮긴 뒤 그 동작을 되풀이한다
    calm = rig.key(0, holdr=0, rh=(11, 9, 31), lh=(-11, 9, 31), lean=6, tip=0, head=0, pelvis=(0, 0, 35), fr=(5, 0, 0, 0, 8), fl=(-5, 0, 0, 0, -8), hip=0, chest=0)
    w.start(rig.solve(calm, 0))
    first = rig.pose(before, 0)
    for i in range(70):
        k = smooth(20, 66, i)
        p = {c: calm[c] * (1 - k) + first[c] * k for c in rig.VECTORS + ('s',)}
        p['axis'] = unit(p['axis'])
        w.step(rig.solve(p, w.load * k), wind(before, 0))
    turns = 3 if before == 'walk' else 2
    steps = round(span / DT)
    for i in range(turns * steps):
        t = (i + 1) * DT
        w.step(solve(before, t % span), wind(before, t))
    if name in ('cast', 'swing'):             # 짧은 어깨 깃은 뻣뻣하게 제 모양을 지킨다. 풀어 두면 목 위로 뒤집혀 말린 채 굳는다
        w.held = (w.c['cape'].x - w.q['top']) @ w.q['C']
        w.c['cape'].drag = 16.0
        w.bell.damp = 14.0                    # 손을 떨칠 때 종이 손 위로 떠오르지 않게
    frames = []
    total = n + 1 if name in rig.LOOP else n
    if name not in rig.BEFORE:
        w.step(solve(name, 0), wind(name, 0))
    for f in range(total):
        frames.append(w.state())
        if f == total - 1:
            break
        for j in range(sub):
            t = f * step + (j + 1) * dt_clip
            w.step(solve(name, t % span if name in rig.LOOP else t), wind(name, t))
    data = {k: np.array([s[k] for s in frames], np.float32) for k in frames[0]}
    if name in rig.LOOP:   # 한 바퀴 뒤의 어긋남을 고르게 나눠 없앤다
        for k, a in data.items():
            gap = a[n] - a[0]
            data[k] = np.array([a[i] - gap * (i / n) for i in range(n)], np.float32)
    os.makedirs(os.path.join(out, 'sim'), exist_ok=True)
    np.savez_compressed(os.path.join(out, 'sim', f'{outfit}_{name}.npz'), **data)
    return data


if __name__ == '__main__':
    outfit, out = sys.argv[1], sys.argv[2]
    for name in (sys.argv[3].split(',') if len(sys.argv) > 3 else rig.FRAMES):
        s = time.time()
        d = run(outfit, name, out)
        print(outfit, name, len(d['skirt']), f'{time.time() - s:.1f}s', 'max', float(np.abs(d['cloak']).max()).__round__(1), flush=True)
