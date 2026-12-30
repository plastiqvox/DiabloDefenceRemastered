"""격자 천의 작은 풀이(XPBD). 단위 = 화면 1배 px(사람 키 74), 초.

천은 행(위 → 끝단) × 열(둘레) 격자다. 맨 위 줄은 몸을 따라가고 나머지는 무게로 처진다. 몸은 굵기가 다른 캡슐 묶음,
겹쳐 입은 옷은 먼저 푼 안쪽 천을 면으로 삼아 밀어낸다. 난수를 쓰지 않아 다시 돌려도 같은 결과가 나온다.
"""
import numpy as np

G = 520.0
SUB = 8


class Cloth:
    def __init__(self, rest, wrap, pinned, stretch=2e-6, bend=2.5e-4, thick=0.45, drag=2.2):
        """rest = (행, 열, 3) 펼친 모양(길이의 기준), pinned = 고정하는 행 수, wrap = 둘레가 이어졌나."""
        self.nv, self.nu = rest.shape[:2]
        self.wrap, self.pinned, self.thick, self.drag = wrap, pinned, thick, drag
        R = rest.reshape(-1, 3)
        idx = np.arange(self.nv * self.nu).reshape(self.nv, self.nu)
        self.idx = idx
        self.w = np.ones(self.nv * self.nu)
        self.w[idx[:pinned].ravel()] = 0
        self.batch = []

        def put(a, b, alpha):
            a, b = a.ravel(), b.ravel()
            keep = (self.w[a] + self.w[b]) > 0
            a, b = a[keep], b[keep]
            if len(a):
                self.batch.append((a, b, np.linalg.norm(R[a] - R[b], axis=1), alpha, self.w[a], self.w[b]))

        def cols(step):
            n = self.nu if wrap else self.nu - step
            return [c for c in range(n)]

        for part in (0, 1):
            c = np.array([k for k in cols(1) if k % 2 == part])
            put(idx[:, c], idx[:, (c + 1) % self.nu], stretch)
        for part in (0, 1):
            r = np.arange(part, self.nv - 1, 2)
            put(idx[r], idx[r + 1], stretch)
        c = np.array(cols(1))
        for part in (0, 1):
            r = np.arange(part, self.nv - 1, 2)
            put(idx[np.ix_(r, c)], idx[np.ix_(r + 1, (c + 1) % self.nu)], stretch * 40)
            put(idx[np.ix_(r + 1, c)], idx[np.ix_(r, (c + 1) % self.nu)], stretch * 40)
        for part in ((0, 1), (2, 3)):
            c = np.array([k for k in cols(2) if k % 4 in part])
            put(idx[:, c], idx[:, (c + 2) % self.nu], bend)
            r = np.array([k for k in range(self.nv - 2) if k % 4 in part])
            put(idx[r], idx[r + 2], bend)
        # 위에서부터 잰 길이보다 멀어지지 않는다(늘어짐 막기)
        down = np.zeros((self.nv, self.nu))
        for r in range(pinned, self.nv):
            down[r] = down[r - 1] + np.linalg.norm(rest[r] - rest[r - 1], axis=1)
        self.reach = down.ravel() * 1.02
        self.root = np.repeat(idx[pinned - 1][None], self.nv, 0).ravel()
        self.free = np.flatnonzero(self.w > 0)

    def start(self, x):
        self.x = x.reshape(-1, 3).copy()
        self.v = np.zeros_like(self.x)

    def step(self, dt, pins0, pins1, caps0, caps1, wind=(0, 0, 0), inner=None, floor=0.35, gap=0.55):
        """pins = (고정 행, 열, 3) 이번 걸음의 처음과 끝, caps = (A, B, ra, rb), inner = 안쪽 천의 (점, 법선), gap = 거기서 띄울 두께."""
        h = dt / SUB
        x, v, w = self.x, self.v, self.w
        pin = self.idx[:self.pinned].ravel()
        gravity = np.array([0, 0, -G])
        wind = np.asarray(wind, float)
        near = None
        if inner is not None:
            P, N = inner
            d2 = ((x[self.free, None, :].astype(np.float32) - P[None].astype(np.float32)) ** 2).sum(-1)
            k = d2.argmin(1)
            off = ((x[self.free] - P[k]) * N[k]).sum(1)
            # 안쪽 천의 끝자락 너머에 있는 점은 밀지 않는다
            near = (P[k], N[k], (d2[np.arange(len(k)), k] - off * off < 5.0) & (off > -4.0))
        for s in range(SUB):
            u = (s + 1) / SUB
            v += gravity * h
            v += (wind - v) * min(1.0, self.drag * h)
            v[pin] = 0
            old = x.copy()
            x += v * h
            x[pin] = (pins0 * (1 - u) + pins1 * u).reshape(-1, 3)
            for a, b, L, alpha, wa, wb in self.batch:
                d = x[a] - x[b]
                n = np.sqrt((d * d).sum(1)) + 1e-9
                lam = (n - L) / (n * (wa + wb + alpha / (h * h)))
                d *= lam[:, None]
                x[a] -= d * wa[:, None]
                x[b] += d * wb[:, None]
            d = x - x[self.root]
            n = np.sqrt((d * d).sum(1)) + 1e-9
            far = (n > self.reach) & (w > 0)
            x[far] -= d[far] * (1 - self.reach[far] / n[far])[:, None]
            touch = np.zeros(len(x), bool)
            f = self.free
            y = x[f]
            if near is not None:
                P, N, ok = near
                over = ((y - P) * N).sum(1) - gap
                hit = ok & (over < 0)
                y[hit] -= N[hit] * over[hit][:, None]
            for A0, B0, A1, B1, ra, rb in zip(caps0[0], caps0[1], caps1[0], caps1[1], caps1[2], caps1[3]):
                A, B = A0 + (A1 - A0) * u, B0 + (B1 - B0) * u
                ab = B - A
                t = np.clip((y - A) @ ab / max(1e-6, ab @ ab), 0, 1)
                d = y - A - t[:, None] * ab
                n = np.sqrt((d * d).sum(1)) + 1e-9
                r = ra + (rb - ra) * t + self.thick
                hit = n < r
                if hit.any():
                    y[hit] += d[hit] * (r[hit] / n[hit] - 1)[:, None]
                    touch[f[hit]] = True
            low = y[:, 2] < floor
            y[low, 2] = floor
            y[low, :2] -= 0.7 * (y[low, :2] - old[f][low, :2])      # 땅에 닿은 자락은 쉽게 끌리지 않는다
            x[f] = y
            v[:] = (x - old) / h
            v[f[low]] *= (0.55, 0.55, 0)
            v[touch] *= 0.985
        speed = np.linalg.norm(v, axis=1)
        fast = speed > 300
        v[fast] *= (300 / speed[fast])[:, None]

    def grid(self):
        return self.x.reshape(self.nv, self.nu, 3).copy()


def normals(g, wrap):
    """격자 점의 법선(열이 늘어나는 쪽 × 아래쪽 = 바깥)."""
    if wrap:
        du = np.roll(g, -1, 1) - np.roll(g, 1, 1)
    else:
        du = np.gradient(g, axis=1)
    dv = np.gradient(g, axis=0)
    n = np.cross(du, dv)
    return n / (np.linalg.norm(n, axis=2, keepdims=True) + 1e-9)
