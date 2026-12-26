"""순례자의 겉모습. 부품마다 면은 그대로 두고 점 자리만 장마다 다시 셈한다.

색은 점 색, 결은 uvw(펼친 자리)로 넣어 천이 움직여도 무늬가 미끄러지지 않는다.
"""
import numpy as np

import cloth
import rig
import sim
from rig import V, rad, smooth, unit


# ---------- 잡음
def _hash(i, j, seed):
    n = (i.astype(np.int64) * 374761393 + j.astype(np.int64) * 668265263 + seed * 974711) & 0xffffffff
    n = ((n ^ (n >> 13)) * 1274126177) & 0xffffffff
    return ((n ^ (n >> 16)) & 0xffff) / 65535.0


def vn(x, y, seed=0, wrap=None):
    x, y = np.broadcast_arrays(np.asarray(x, float), np.asarray(y, float))
    i, j = np.floor(x), np.floor(y)
    u, v = x - i, y - j
    u, v = u * u * (3 - 2 * u), v * v * (3 - 2 * v)
    a, b = i, i + 1
    if wrap:
        a, b = a % wrap, b % wrap
    return (_hash(a, j, seed) * (1 - u) + _hash(b, j, seed) * u) * (1 - v) + (_hash(a, j + 1, seed) * (1 - u) + _hash(b, j + 1, seed) * u) * v


def fbm(x, y, seed=0, n=4):
    s, a, t = 0, 0.5, 0
    for k in range(n):
        s = s + a * vn(x * 2 ** k, y * 2 ** k, seed + k * 17)
        t += a
        a *= 0.5
    return s / t


def lin(h):
    c = np.array([int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)])
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


ss = lambda a, b, x: (lambda u: u * u * (3 - 2 * u))(np.clip((np.asarray(x, float) - a) / (b - a), 0, 1))
mix = lambda a, b, k: a * (1 - k) + b * k


EDGE = '#86785f'


def stain(c, x, y, seed):
    """이끼와 마른 피처럼 바랜 얼룩. 한 가지 갈색으로 뭉치지 않게 한다."""
    a, b = fbm(x * 0.16, y * 0.16, seed + 71, 3), fbm(x * 0.21 + 9, y * 0.13, seed + 73, 3)
    l = (c @ np.array([0.3, 0.59, 0.11]))[..., None]
    c = mix(c, l * np.array([0.86, 1.06, 0.72]), (ss(0.50, 0.68, a) * 0.60)[..., None])
    return mix(c, l * np.array([1.40, 0.88, 0.70]), (ss(0.52, 0.70, b) * 0.45)[..., None])


class Part:
    """place(ctx) → (n, 3) 점. kind 는 재질 이름, col·uvw 는 점마다 하나."""
    def __init__(self, name, kind, faces, place, col, uvw, edge=None):
        self.name, self.kind, self.faces, self.place = name, kind, np.asarray(faces, np.int32), place
        self.col, self.uvw = np.asarray(col, np.float32), np.asarray(uvw, np.float32)
        self.edge = np.full(len(self.col), 9.0, np.float32) if edge is None else np.asarray(edge, np.float32)   # 0보다 작으면 뚫린 자리


def quads(nv, nu, wrap, base=0):
    r, c = np.meshgrid(np.arange(nv - 1), np.arange(nu if wrap else nu - 1), indexing='ij')
    n = (c + 1) % nu
    return base + np.stack([r * nu + c, r * nu + n, (r + 1) * nu + n, (r + 1) * nu + c], -1).reshape(-1, 4)


# ---------- 천: 거친 격자를 매끈하게 늘리고, 주름을 얹고, 해진 자리를 잘라 낸다
def _bases(n, k, wrap):
    """점 n 개를 k 배로 늘리는 캣멀롬 섞음 행렬."""
    m = n * k if wrap else (n - 1) * k + 1
    B = np.zeros((m, n))
    for i in range(m):
        s, u = divmod(i, k)
        u /= k
        w = (-0.5 * u + u * u - 0.5 * u ** 3, 1 - 2.5 * u * u + 1.5 * u ** 3, 0.5 * u + 2 * u * u - 1.5 * u ** 3, -0.5 * u * u + 0.5 * u ** 3)
        for o, x in zip((-1, 0, 1, 2), w):
            j = s + o
            B[i, j % n if wrap else min(max(j, 0), n - 1)] += x
    return B


def tattered(name, rest, wrap, colour, seed, up=(5, 5), depth=0.3, strips=26, slit=0.5, ripple=0.30, edge=EDGE, mud=0.5, lining=0.55, holes=0.0, flare=0.7, kind='cloth', side_wear=0.0, patches=4):
    """rest = 천의 펼친 격자. depth = 밑단이 들쭉날쭉한 깊이(천 길이에 대한 비율), slit = 찢긴 틈의 깊이."""
    rng = np.random.default_rng(seed)
    nv, nu = rest.shape[:2]
    BU, BV = _bases(nu, up[0], wrap), _bases(nv, up[1], False)
    mu, mv = BU.shape[0], BV.shape[0]
    length = np.zeros((nv, nu))
    length[1:] = np.cumsum(np.linalg.norm(np.diff(rest, axis=0), axis=2), 0)
    s = BV @ length @ BU.T                                   # 위에서 잰 길이
    full = float(length[-1].mean())
    U = np.arange(mu) / (mu if wrap else mu - 1)
    girth = float(np.linalg.norm(np.diff(rest[-1], axis=0), axis=1).sum()) * (1 + (1 / nu if wrap else 0))
    X = U * girth                                            # 밑단에서 잰 둘레 자리
    v = np.linspace(0, 1, mv)[:, None]
    # 가닥: 폭이 제각각이고 저마다 다른 길이에서 끝난다
    w = rng.uniform(0.45, 1.5, strips) ** 1.8
    cut = np.concatenate([[0], np.cumsum(w) / w.sum()])
    which = np.clip(np.searchsorted(cut, U, 'right') - 1, 0, strips - 1)
    ends = 1 - depth * rng.beta(1.3, 1.5, strips)
    tear = 1 - slit * rng.beta(1.1, 1.6, strips + 1)
    if not wrap:
        tear[0] = tear[-1] = 1
    end = ends[which] + 0.05 * (fbm(X * 0.55, 3.1, seed + 5, 3) - 0.5) * 2 + 0.035 * (vn(X * 2.3, 9.7, seed + 9) - 0.5) * 2
    pos = (U - cut[which]) / np.maximum(1e-6, cut[which + 1] - cut[which])
    lopsided = rng.uniform(-0.6, 0.6, strips)[which]
    end = end - rng.uniform(0.02, 0.15, strips)[which] * np.abs(pos * 2 - 1 - lopsided) ** 1.8   # 가닥 끝은 비스듬히 닳는다
    left, right = (U - cut[which]) * girth, (cut[which + 1] - U) * girth
    tl, tr = tear[which], tear[which + 1]
    gap = lambda t, d: ss(t, t + 0.35, v) * 0.75 - (d[None] + 0.35 * (fbm(d[None] * 0 + X[None] * 0.8, v * full * 0.6, seed + 3, 2) - 0.5))
    open_ = np.maximum(np.where(v > tl, gap(tl[None], left), -9), np.where(v > tr, gap(tr[None], right), -9))
    wear = fbm(X[None] * 0.34, v * full * 0.34, seed + 21, 3)
    field = np.minimum((end[None] - v) * full, np.where(open_ > -3, -open_ * 1.2, 9))
    if holes:
        thin = fbm(X[None] * 0.30, v * full * 0.13, seed + 25, 3)
        field = np.minimum(field, np.where(v > 0.3, (0.80 - holes * 0.12 * v - thin) * 14, 9))
    if side_wear and not wrap:
        d = np.minimum(U, 1 - U)[None] * girth
        field = np.minimum(field, d - side_wear * 2 * fbm(v * full * 0.45, 5.5, seed + 31, 3) * (0.3 + v))
    F = quads(mv, mu, wrap)
    F = F[(field.reshape(-1)[F] > 0).any(1)]
    near = np.clip(field, 0, 9)
    lift = rng.uniform(-1, 1, strips)[which][None] * ss(np.minimum(tl, tr)[None] - 0.1, 1.0, v) * flare
    ridge = (fbm(X[None] * 0.42 + 0.6 * vn(v * full * 0.12, 2.2, seed + 40), v * full * 0.055, seed + 41, 3) - 0.5) * 2
    small = (fbm(X[None] * 0.9, v * full * 0.42, seed + 51, 3) - 0.5) * 2
    crease = 1 - np.abs(fbm(X[None] * 0.62 + 0.9 * vn(v * full * 0.16, 4.4, seed + 44), v * full * 0.05, seed + 45, 3) - 0.5) * 2
    crease = ss(0.86, 1.0, crease) * ss(0.45, 0.60, fbm(X[None] * 0.12, v * full * 0.10, seed + 47, 2))                          # 가늘게 접힌 골
    bump = ripple * (1.7 * ridge * ss(0.02, 0.35, v) + 0.7 * small - 1.5 * crease) + lift
    # 색: 큰 얼룩, 아래로 갈수록 진흙, 닳은 가장자리는 밝게
    c = lin(colour)[None, None] * np.ones((mv, mu, 1))
    tone = 0.62 + 0.76 * fbm(X[None] * 0.10, v * full * 0.09, seed + 61, 3)
    tint = rng.uniform(0.80, 1.16, strips)[which][None] * ss(0.35, 0.8, v) + 1 - ss(0.35, 0.8, v)
    c = c * (tone * tint * (0.86 + 0.30 * wear) * (1 - 0.36 * crease))[..., None]
    c = stain(c, X[None] + 0 * v, v * full, seed)
    # 덧댄 조각과 꿰맨 자국
    for _ in range(patches):
        x0, y0, w_, h_ = rng.uniform(0, girth), rng.uniform(0.25, 0.8) * full, rng.uniform(2.2, 4.2), rng.uniform(2.5, 5.0)
        dx, dy = np.abs(X[None] - x0) / w_, np.abs(v * full - y0) / h_
        d = np.maximum(dx, dy) + 0.10 * (wear - 0.5)
        inside = 1 - ss(0.94, 1.0, d)
        c = mix(c, lin(edge)[None, None] * rng.uniform(0.28, 0.48) * (0.7 + 0.6 * tone[..., None]), 0.75 * inside[..., None])
        seam = np.exp(-((d - 1.0) / 0.07) ** 2)
        c = c * (1 - 0.55 * seam[..., None])
        bump = bump + 0.22 * inside
    k = (ss(1 - mud, 1.0, v + 0.18 * (wear - 0.5)) * 0.72)[..., None]
    c = mix(c, lin('#2c231b')[None, None] * (0.7 + 0.6 * tone[..., None]), k)
    e = ((1 - ss(0.0, 1.15, near)) * 0.42 * (0.4 + wear))[..., None]
    c = mix(c, lin(edge)[None, None], np.clip(e, 0, 1))
    used = np.unique(F)
    remap = np.full(mv * mu, -1, np.int32)
    remap[used] = np.arange(len(used))
    uvw = np.stack([np.broadcast_to(X, (mv, mu)), v * full * np.ones((1, mu)), np.full((mv, mu), seed * 3.7)], -1)

    def grid(g):
        return np.einsum('ij,jkc->ikc', BV, np.einsum('ij,kjc->kic', BU, g))

    def place(ctx):
        g = grid(ctx[name])
        return (g + cloth.normals(g, wrap) * bump[..., None]).reshape(-1, 3)[used]
    p = Part(name, kind, remap[F], place, c.reshape(-1, 3)[used], uvw.reshape(-1, 3)[used], field.reshape(-1)[used])
    p.grid, p.up, p.shape, p.rest = grid, up, (mv, mu), rest
    return p


# ---------- 대롱·고리
def frames_along(P, hint):
    T = np.gradient(P, axis=0)
    T /= np.linalg.norm(T, axis=1, keepdims=True) + 1e-9
    n = hint - T[0] * float(hint @ T[0])
    n = unit(n) if np.linalg.norm(n) > 1e-4 else unit(np.cross(T[0], V(0.3, 0.5, 0.8)))
    N = [n]
    for t in T[1:]:
        n = unit(n - t * float(n @ t))
        N.append(n)
    N = np.array(N)
    return T, N, np.cross(T, N)


def ring_tube(P, ra, rb, m, hint, rough=None):
    """P = (n, 3) 길, ra·rb = 두 쪽 굵기(n). 끝은 오므려 닫는다."""
    T, N, B = frames_along(P, hint)
    a = np.linspace(0, 2 * np.pi, m, endpoint=False)
    k = 1 if rough is None else 1 + rough
    x = (np.cos(a)[None] * ra[:, None] * k)[..., None] * N[:, None] + (np.sin(a)[None] * rb[:, None] * k)[..., None] * B[:, None]
    return (P[:, None] + x).reshape(-1, 3)


def tube_part(name, kind, n, m, path, colour, seed, rough=0.0, hint=V(0, 1, 0.1), scale=1.0, tone=0.35, freq=(1.2, 0.35), bands=None, sewn=None):
    """path(ctx) → (길 n×3, ra, rb). bands = (빈도, 깊이): 감은 끈의 층."""
    a = np.arange(m) / m
    i = np.arange(n)[:, None]
    R = rough * (vn(a[None] * m * freq[0], i * freq[1], seed, wrap=max(1, int(m * freq[0]))) - 0.5) * 2 if rough else np.zeros((n, m))
    t = 1 - tone / 2 + tone * fbm(a[None] * 5, i * 0.5, seed + 3, 3)
    if bands:
        phase = (i * bands[0] + a[None] * 1.0 + 0.35 * vn(i * 0.4, 0.5, seed)) % 1.0
        R = R + bands[1] * (phase - 0.5)
        t = t * (0.62 + 0.55 * ss(0.0, 0.45, phase))
    if sewn is not None:                                       # 옷감의 접힌 골과 여밈(색 곱, 굵기 더함)
        k, r = sewn((a[None] + 0.5) % 1.0 - 0.5, i / (n - 1))
        t, R = t * k, R + r
    c = lin(colour)[None, None] * t[..., None]
    uvw = np.stack([np.broadcast_to(a[None] * 6 * scale, (n, m)), np.broadcast_to(i * 1.0, (n, m)), np.full((n, m), seed * 1.3)], -1)
    F = quads(n, m, True)

    def place(ctx):
        P, ra, rb = path(ctx)
        return ring_tube(np.asarray(P, float), np.asarray(ra, float), np.asarray(rb, float), m, hint(ctx) if callable(hint) else hint, R)
    return Part(name, kind, F, place, c.reshape(-1, 3), uvw.reshape(-1, 3))


def bez(pts, n):
    """점을 잇는 매끈한 길(캣멀롬)."""
    P = np.asarray(pts, float)
    P = np.concatenate([[2 * P[0] - P[1]], P, [2 * P[-1] - P[-2]]])
    out = []
    for x in np.linspace(0, len(P) - 3 - 1e-6, n):
        i = int(x)
        u = x - i
        a, b, c, d = P[i:i + 4]
        out.append(0.5 * ((2 * b) + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u ** 3))
    return np.array(out)


def lump(name, kind, centre, colour, seed, shape=lambda th, ph: 1.0, m=26, n=18, paint=None, tone=0.3):
    """공을 눌러 만든 덩이. centre(ctx) → (가운데, 3×3 축(반지름 곱))."""
    ph = np.linspace(0.02, np.pi - 0.02, n)[:, None]
    th = np.linspace(0, 2 * np.pi, m, endpoint=False)[None]
    d = np.stack([np.sin(ph) * np.sin(th), np.sin(ph) * np.cos(th), np.cos(ph) * np.ones_like(th)], -1)
    d = d * np.broadcast_to(np.asarray(shape(d[..., 0], d[..., 1], d[..., 2]) if shape.__code__.co_argcount == 3 else shape(th, ph)), d.shape[:2])[..., None]
    t = 1 - tone / 2 + tone * fbm(d[..., 0] * 2 + 7, d[..., 2] * 2 + d[..., 1], seed, 3)
    c = lin(colour)[None, None] * t[..., None]
    if paint is not None:
        c = paint(d, c)

    def place(ctx):
        o, A = centre(ctx)
        return (o + d @ np.asarray(A).T).reshape(-1, 3)
    return Part(name, kind, quads(n, m, True)[:, ::-1], place, c.reshape(-1, 3), (d * 4 + seed).reshape(-1, 3))


# ---------- 두건: 얼굴 앞의 챙에서 정수리를 넘어 목덜미로 내려가는 천. 안감까지 한 장으로 잇는다
def hood(colour, seed, peak=3.2, tall=0.0, deep=0.0):
    """peak = 뒤통수에 처진 뾰족한 끝, tall = 위로 솟은 높이, deep = 챙이 얼굴 앞으로 나온 길이."""
    lining, nb, na = 8, 52, 72
    b = np.concatenate([np.linspace(-1, 0, lining, endpoint=False), np.linspace(0, 1, nb - lining)])
    a = np.linspace(-1, 1, na)
    th = a * rad(166)
    o = np.clip(b, 0, 1)
    at = lambda xs, ys: np.interp(o, xs, ys)
    K = (0, 0.12, 0.3, 0.5, 0.68, 0.85, 1)
    Ty, Tz = at(K, (7.8 + deep, 5.6 + deep, 1.6, -3.2, -6.4, -7.8, -9.4)), at(K, (4.6, 7.2, 8.4, 7.4, 3.0, -2.8, -7.6))
    By, Bz = at(K, (3.4, 2.6, 0.6, -1.8, -3.8, -5.2, -6.2)), at(K, (-6.4, -7.0, -7.4, -7.6, -7.7, -7.6, -7.4))
    w = at(K, (5.0, 5.9, 6.5, 6.4, 6.0, 5.8, 6.2))
    roll = np.clip(-b, 0, 1)                                  # 안감은 챙에서 안으로 접혀 들어간다
    Ty, By = Ty - 5.5 * roll, By - 4.0 * roll
    Tz, Bz, w = Tz - 0.9 * ss(0, 0.25, roll), Bz + 0.6 * ss(0, 0.25, roll), w - 0.7 * ss(0, 0.25, roll)
    smooth3 = lambda x: np.convolve(np.pad(x, 2, mode='edge'), (0.1, 0.25, 0.3, 0.25, 0.1), 'valid')
    Ty, Tz, By, Bz, w = (np.concatenate([x[:lining + 1], smooth3(x)[lining + 1:]]) for x in (Ty, Tz, By, Bz, w))
    c, s = np.cos(th)[None], np.sin(th)[None]
    X = w[:, None] * s * (1 + 0.06 * c)
    Y = (Ty + By)[:, None] / 2 + (Ty - By)[:, None] / 2 * c
    Z = (Tz + Bz)[:, None] / 2 + (Tz - Bz)[:, None] / 2 * c
    B, A = b[:, None], a[None]
    tip = np.exp(-((B - 0.50) / 0.15) ** 2 - (A / 0.17) ** 2)
    Y, Z = Y - peak * tip, Z - 0.30 * peak * tip ** 2
    cone = np.exp(-((B - 0.36) / 0.20) ** 2 - (A / 0.30) ** 2)
    Y, Z = Y - 0.30 * tall * cone, Z + tall * cone
    base = np.stack([X, Y, Z], -1)
    nrm = cloth.normals(base, False)
    out = ss(-0.3, 0.1, B)
    low = ss(1.0, -6.0, Z)
    fold = 3.0 * (fbm(A * 3.4 + 1.2 * vn(B * 3, 1.1, seed), B * 3.4, seed, 2) - 0.5) + 1.7 * (fbm(A * 9, B * 2.2 + A * 2, seed + 4, 2) - 0.5) * (0.5 + 1.3 * low)
    crease = ss(0.80, 0.98, 1 - np.abs(fbm(A * 4.2 + 1.2 * vn(B * 4, 3.3, seed + 6), B * 1.6, seed + 7, 3) - 0.5) * 2)
    seam = np.exp(-(A / 0.012) ** 2) * (B > 0.05)
    base = base + nrm * ((fold - 0.85 * crease - 0.35 * seam) * out)[..., None]
    base[..., 1] += (0.75 * (fbm(a * 11, 1.7, seed + 8, 3) - 0.5) * 2)[None] * np.exp(-(B / 0.12) ** 2)
    tone = 0.62 + 0.72 * fbm(A * 3, B * 3, seed + 2, 4)
    col = lin(colour)[None, None] * (tone * np.where(B < -0.05, 0.40, 1.0) * (1 - 0.40 * crease * out) * (1 - 0.35 * seam))[..., None]
    col = stain(col, A * 6, B * 7, seed)
    col = mix(col, lin(EDGE)[None, None], (np.exp(-(B / 0.045) ** 2) * 0.35 * (0.4 + tone))[..., None])
    uvw = np.stack([np.broadcast_to(A * 16, (nb, na)), np.broadcast_to(B * 24, (nb, na)), np.full((nb, na), seed * 2.1)], -1)
    hang = ss(-1.0, -7.0, base[..., 2])[..., None]

    def place(ctx):
        q = ctx['q']
        M = q['F'] * 0.72 + q['N'] * 0.28
        x = unit(M[:, 0])
        y = unit(M[:, 1] - x * float(M[:, 1] @ x))
        M = np.stack([x, y, np.cross(x, y)], 1)
        P = q['skull'] + base @ M.T + (tip + (cone if tall else 0))[..., None] * ctx['drop']
        # 아래 자락은 머리가 아니라 목둘레를 따라간다
        neck = q['top'] + (base * V(0.96, 0.86, 1.0) + V(0, 1.2, 8.6)) @ q['C'].T
        return (P * (1 - hang) + neck * hang).reshape(-1, 3)
    return Part('hood', 'cloth', quads(nb, na, False), place, col.reshape(-1, 3), uvw.reshape(-1, 3))


def veil(colour, seed):
    """두건 안에서 얼굴을 가리고 가슴까지 내려오는 헝겊."""
    nb, na = 44, 34
    a, b = np.linspace(-1, 1, na)[None], np.linspace(0, 1, nb)[:, None]
    fold = 0.55 * np.sin(a * 9 + 1.5 * vn(b * 3, 0.5, seed)) * ss(0.1, 0.7, b) + 0.9 * (fbm(a * 3, b * 3, seed, 3) - 0.5)
    X = 3.9 * a * (1 - 0.12 * b)
    Y = 4.9 - 1.9 * a * a + 0.7 * np.exp(-((b - 0.30) / 0.10) ** 2 - (a / 0.22) ** 2) + fold * 0.6
    long = 12.5 + 3.0 * (vn(a * 4.3, 0.5, seed + 1) - 0.5) * 2 + 1.2 * (vn(a * 13, 0.5, seed + 2) - 0.5) * 2
    s = b * 16.0
    tone = 0.62 + 0.72 * fbm(a * 3, b * 4, seed + 3, 4)
    c = lin(colour)[None, None] * (tone * (1 - 0.35 * ss(0.2, 0.9, -fold)))[..., None]
    c = mix(stain(c, a * 5, b * 12, seed), lin('#2c231b')[None, None], (0.55 * ss(0.45, 1.0, b))[..., None])
    uvw = np.stack([np.broadcast_to(a * 5, (nb, na)), np.broadcast_to(s, (nb, na)), np.full((nb, na), seed * 1.9)], -1)

    def place(ctx):
        q = ctx['q']
        F = q['F']
        o = q['skull'] + F @ V(0, 0, 3.2)
        # 위는 얼굴을 따르고 아래로 갈수록 곧게 처진다
        k = ss(0.15, 0.6, b)
        down = F @ V(0, 0, -1)
        d = unit(down * 0.35 + V(0, 0, -1))
        P = o + X[..., None] * F[:, 0] + Y[..., None] * F[:, 1] + s[..., None] * (down * (1 - k)[..., None] + d * k[..., None])
        return (P + (b ** 1.5)[..., None] * ctx['drop'] * 0.8).reshape(-1, 3)
    return Part('veil', 'cloth', quads(nb, na, False), place, c.reshape(-1, 3), uvw.reshape(-1, 3), np.broadcast_to(long - s, (nb, na)).reshape(-1))


# ---------- 몸
def limb_path(points, radii, n):
    def f(ctx):
        P = bez(points(ctx), n)
        r = np.interp(np.linspace(0, 1, n), np.linspace(0, 1, len(radii)), radii)
        return P, r, r
    return f


def hand_parts(side, skin, seed, candle_hand=False):
    t = 'R' if side > 0 else 'L'
    tag = 'W' + t
    out = []

    def basis(ctx):
        q = ctx['q']
        w, e = q[tag], q['E' + t]
        fd = unit(w - e)
        g = q['g' + t]
        ax = q['axis']
        # 쥔 손: 손마디가 지팡이를 따라 늘어선다. 빈 손: 손가락이 팔 앞으로 뻗는다
        fr, ac, down = rig.hand_axes(q, t)
        return w, fd, g, ax, fr, ac, down, q['curl']

    def palm(ctx):
        w, fd, g, ax, fr, ac, _, _ = basis(ctx)
        y = unit(fd * g + fr * (1 - g))
        x = ax * g + ac * (1 - g)
        x = unit(x - y * float(x @ y))
        z = np.cross(x, y)
        return w - y * (1.5 * g + 0.4 * (1 - g)), np.stack([x * 1.75, y * 2.1, z * 0.95], 1)
    out.append(lump('palm' + t, 'skin', palm, skin, seed, m=14, n=10))
    for f in range(5):
        n = 9
        thumb = f == 4

        def path(ctx, f=f, thumb=thumb, n=n):
            w, fd, g, ax, fr, ac, down, curl = basis(ctx)
            o = (f - 1.5) * 0.98
            # 쥔 손가락: 지팡이 둘레를 감는다
            u = unit(-fd - ax * float(-fd @ ax))
            s = np.cross(ax, u) * side
            ang = np.linspace(0.15, 4.0, n) if not thumb else np.linspace(-0.2, -2.6, n)
            G = w + ax * (o if not thumb else 1.9) + (np.cos(ang)[:, None] * u + np.sin(ang)[:, None] * s) * 1.75
            # 빈 손가락: 뻗고 조금 굽힌다
            L = (3.6, 4.2, 4.0, 3.2, 2.8)[f]
            k = np.linspace(0, 1, n)[:, None]
            bend = 0.35 + 1.5 * curl
            th = k * bend
            straight = w + fr * 1.1 + ac * o * 1.0
            R = straight + (fr * np.sin(th) / bend + down * (1 - np.cos(th)) / bend) * L * 1.15 + ac * o * 0.22 * k
            if thumb:
                R = w + fr * 0.1 - ac * side * 1.5 + (fr * 0.75 - ac * side * 0.65 + down * 0.3) * k * L
            r = np.interp(np.linspace(0, 1, n), (0, 0.35, 0.5, 0.65, 0.9, 1), (0.56, 0.50, 0.56, 0.46, 0.40, 0.12))
            return G * g + R * (1 - g), r, r
        out.append(tube_part(f'finger{t}{f}', 'skin', n, 7, path, skin, seed + f, tone=0.25))
    return out


def head_parts(skin, seed, beard=None, wrap='#7d705b'):
    def shape(x, y, z):
        s = np.ones_like(x)
        g = lambda cx, cy, cz, w: np.exp(-((x - cx) ** 2 + (y - cy) ** 2 + (z - cz) ** 2) / (w * w))
        s = s + 0.34 * g(0, 1.0, -0.12, 0.17) + 0.20 * g(0, 0.98, 0.10, 0.16)      # 코
        s = s + 0.09 * (g(0.36, 0.85, 0.36, 0.22) + g(-0.36, 0.85, 0.36, 0.22) + g(0, 0.9, 0.42, 0.25))   # 눈썹 뼈
        s = s - 0.15 * (g(0.36, 0.90, 0.13, 0.17) + g(-0.36, 0.90, 0.13, 0.17))    # 눈구멍
        s = s + 0.05 * (g(0.55, 0.72, -0.14, 0.2) + g(-0.55, 0.72, -0.14, 0.2))    # 광대
        s = s - 0.13 * (g(0.52, 0.70, -0.46, 0.24) + g(-0.52, 0.70, -0.46, 0.24))  # 꺼진 볼
        s = s + 0.10 * g(0, 0.72, -0.86, 0.26)                                      # 턱
        return s

    def paint(d, c):
        x, y, z = d[..., 0], d[..., 1], d[..., 2]
        g = lambda cx, cy, cz, w: np.exp(-((x - cx) ** 2 + (y - cy) ** 2 + (z - cz) ** 2) / (w * w))
        k = np.clip(g(0.34, 0.80, 0.12, 0.17) + g(-0.34, 0.80, 0.12, 0.17), 0, 1)[..., None]
        c = mix(c, lin('#231a15')[None, None], 0.85 * k)
        k = np.clip(g(0, 0.86, -0.50, 0.13) + g(0.14, 0.84, -0.50, 0.10) + g(-0.14, 0.84, -0.50, 0.10), 0, 1)[..., None]
        return mix(c, lin('#3a251e')[None, None], 0.6 * k)

    def at(ctx):
        q = ctx['q']
        return q['skull'], q['F'] @ np.diag([3.6, 4.1, 5.0])
    out = [lump('head', 'skin', at, skin, seed, shape=shape, m=44, n=36, paint=paint)]

    def neck(ctx):
        q = ctx['q']
        P = bez([q['top'] - q['C'] @ V(0, 0, 3), q['top'] + q['N'] @ V(0, 0, 2), q['skull'] - q['F'] @ V(0, 0.8, 2)], 8)
        return P, np.full(8, 2.5), np.full(8, 2.7)
    out.append(tube_part('neck', 'skin', 8, 12, neck, skin, seed + 1))
    if beard:
        rng = np.random.default_rng(seed)
        for i in range(17):
            a = (i / 16 - 0.5) * 2
            ln, w, c = rng.uniform(5.5, 10.5) * (1 - 0.35 * abs(a)), rng.uniform(0.35, 0.65), rng.uniform(-0.7, 0.7)

            def strand(ctx, a=a, ln=ln, w=w, c=c):
                q = ctx['q']
                r = q['skull'] + q['F'] @ V(2.9 * a, 3.3 - 1.3 * a * a, -3.3 + 1.6 * a * a)
                d = unit(q['F'] @ V(0.10 * a, 0.35, -1) + V(0, 0, -0.9))
                P = bez([r, r + d * ln * 0.45 + q['F'] @ V(c * 0.4, 0.6, 0), r + d * ln + q['F'] @ V(c, 0.1, 0)], 9)
                return P, w * np.linspace(1, 0.12, 9), w * 0.7 * np.linspace(1, 0.12, 9)
            out.append(tube_part(f'beard{i}', 'hair', 9, 6, strand, beard, seed + 20 + i, tone=0.5))
    if wrap:   # 코 아래를 감은 헝겊
        def cloth_wrap(ctx):
            q = ctx['q']
            a = np.linspace(-2.35, 2.35, 26)
            P = q['skull'] + np.stack([3.95 * np.sin(a), 4.5 * np.cos(a) + 0.35 * np.exp(-(a / 0.35) ** 2), -2.4 - 0.5 * np.cos(a) + 0.2 * np.sin(a * 3)], 1) @ q['F'].T
            return P, np.full(26, 0.45), np.full(26, 1.9)
        out.append(tube_part('wrap', 'cloth', 26, 12, cloth_wrap, wrap, seed + 60, rough=0.14, hint=lambda ctx: ctx['q']['F'][:, 1] * -1))
    return out


def body_parts(skin, robe, wrapc, seed):
    out = []

    def trunk(ctx):
        q = ctx['q']
        P = bez([q['P'] - q['H'] @ V(0, 0, 2), q['waist'], q['mid'], q['top'] - q['C'] @ V(0, 0, 2), q['top'] + q['C'] @ V(0, 0, 1.5)], 46)
        k = np.linspace(0, 1, 46)
        return P, np.interp(k, (0, 0.3, 0.55, 0.8, 1), (6.6, 6.5, 6.9, 6.4, 3.8)), np.interp(k, (0, 0.3, 0.55, 0.8, 1), (7.6, 7.3, 8.0, 8.6, 4.4))
    def tunic(a, k):
        fold = fbm(a * 26 + 0.7 * np.sin(k * 5 + a * 4), k * 0.35, seed + 3, 3)      # 어깨에서 허리띠로 내려오는 세로 골
        groove = ss(0.50, 0.32, fold)
        lap = a * 7.5 - (k - 0.35) * 1.6                       # 비스듬히 여민 앞섶
        front = np.abs(a) < 0.24
        line = np.exp(-(lap / 0.10) ** 2) * front
        return (0.70 + 0.55 * fold) * (1 - 0.40 * groove) * (1 - 0.60 * line), 0.05 * ss(0.0, 0.12, lap) * front - 0.045 * groove

    def sash(ctx):
        q = ctx['q']
        C, M, H = q['C'], q['M'], q['H']
        P = [q['top'] + C @ V(-6.0, -6.4, -1.0), q['top'] + C @ V(-6.4, 0.5, 2.6), q['top'] + C @ V(-4.4, 7.2, -4.0), q['mid'] + M @ V(0.6, 8.2, 2.0), q['waist'] + H @ V(5.6, 6.6, 1.5), q['waist'] + H @ V(8.6, 0.0, -0.8), q['waist'] + H @ V(5.0, -6.8, 1.0)]
        w = np.interp(np.linspace(0, 1, 44), (0, 0.2, 0.45, 0.8, 1), (1.6, 1.5, 2.1, 1.7, 1.5)) * (1 + 0.10 * np.sin(np.linspace(0, 19, 44)))
        return bez(P, 44), np.full(44, 0.55), w
    out.append(tube_part('sash', 'cloth', 44, 14, sash, wrapc, seed + 33, rough=0.16, tone=0.7, freq=(0.9, 0.12), hint=lambda ctx: -ctx['q']['C'][:, 1]))
    out.append(tube_part('trunk', 'cloth', 46, 84, trunk, robe, seed, hint=lambda ctx: ctx['q']['C'][:, 1], tone=0.4, freq=(0.6, 0.5), sewn=tunic))
    for t, side in (('R', 1), ('L', -1)):
        out.append(tube_part('arm' + t, 'cloth', 16, 14, limb_path(lambda c, t=t: [c['q']['S' + t], c['q']['S' + t] * 0.5 + c['q']['E' + t] * 0.5, c['q']['E' + t], c['q']['E' + t] * 0.5 + c['q']['W' + t] * 0.5, c['q']['W' + t] - unit(c['q']['W' + t] - c['q']['E' + t]) * 1.6], (3.2, 3.0, 2.3, 1.9, 1.25), 16), wrapc, seed + side + 5, rough=0.06, bands=(0.47, 0.30)))
        out.append(tube_part('leg' + t, 'cloth', 22, 14, limb_path(lambda c, t=t: [c['q']['J' + t], c['q']['J' + t] * 0.5 + c['q']['K' + t] * 0.5, c['q']['K' + t], c['q']['K' + t] * 0.5 + c['q']['A' + t] * 0.5, c['q']['A' + t]], (4.4, 3.8, 3.0, 2.7, 1.9), 22), wrapc, seed + side + 9, rough=0.05, bands=(0.45, 0.26)))

        def foot(ctx, t=t):
            T, o = ctx['q']['foot' + t]
            P = o + np.array([(0, -3.6, 1.7), (0, -2.4, 2.4), (0, -0.4, 3.0), (0, 2.0, 2.5), (0.0, 4.6, 1.6), (0.0, 6.8, 1.15), (0.0, 8.2, 0.9)]) @ T.T
            P = bez(P, 18)
            k = np.linspace(0, 1, 18)
            return P, np.interp(k, (0, 0.15, 0.4, 0.7, 0.9, 1), (0.05, 1.7, 2.2, 1.45, 1.0, 0.05)), np.interp(k, (0, 0.15, 0.4, 0.7, 0.9, 1), (0.05, 1.8, 2.1, 2.5, 2.2, 0.8))
        out.append(tube_part('foot' + t, 'cloth', 18, 16, foot, '#5a4b3b', seed + side + 13, rough=0.08, hint=lambda ctx, t=t: ctx['q']['foot' + t][0][:, 2], bands=(0.30, 0.20)))
    return out


# ---------- 지팡이와 매단 것
def staff_parts(colour, seed, crook=False):
    rng = np.random.default_rng(seed)
    n = 60
    k = np.linspace(0, 1, n)
    wob = np.stack([0.9 * (fbm(k * 3.0, 1.5, seed, 2) - 0.5) * 2, 0.9 * (fbm(k * 3.0, 7.5, seed + 1, 2) - 0.5) * 2], 1) * (np.sin(np.pi * k) ** 0.5)[:, None]
    r = 0.95 + 0.42 * k + 0.30 * (vn(k * 17, 0.5, seed + 2) - 0.4) + 0.35 * np.exp(-((k - 0.72) / 0.012) ** 2) + 0.3 * np.exp(-((k - 0.41) / 0.012) ** 2)
    r[0] = 0.5

    def side(ctx):
        q = ctx['q']
        ax = q['axis']
        f = unit(q['C'][:, 1] - ax * float(q['C'][:, 1] @ ax) + 1e-6)
        return ax, f, np.cross(f, ax)

    def shaft(ctx):
        ax, f, s = side(ctx)
        P = ctx['q']['butt'] + ax * (k * (sim.STAFF - 3))[:, None] + s * wob[:, :1] + f * wob[:, 1:]
        return P, r, r
    out = [tube_part('staff', 'wood', n, 12, shaft, colour, seed, rough=0.10, tone=0.7, freq=(0.6, 0.25))]

    def branch(points, radii, tag, m=22):
        def path(ctx):
            ax, f, s = side(ctx)
            P = bez([ctx['q']['butt'] + ax * a + f * b + s * c for a, b, c in points], m)
            rr = np.interp(np.linspace(0, 1, m), np.linspace(0, 1, len(radii)), radii)
            return P, rr, rr
        out.append(tube_part(tag, 'wood', m, 10, path, colour, seed + len(tag), rough=0.13, tone=0.7, freq=(0.6, 0.4)))
    L = sim.STAFF
    if crook:
        branch([(L - 5, 0, 0), (L - 1, 0.6, 0), (L + 3.0, 2.4, 0), (L + 3.2, 5.0, 0), (L + 0.2, 6.8, 0), (L - 3.2, 6.4, 0)], (1.35, 1.35, 1.2, 1.05, 0.9, 0.5), 'crook')
        branch([(L - 9, 0, 0), (L - 7, -1.6, 0.8), (L - 5.2, -2.6, 1.6)], (0.9, 0.75, 0.2), 'spur', 9)
    else:
        branch([(L - 5, 0, 0), (L - 1.5, 0.5, 0.2), (L + 1.4, 1.5, 0.1), (L + 3.6, 3.2, 0.2), (L + 3.2, 5.2, 0.4), (L + 1.4, 5.6, 0.4)], (1.35, 1.65, 2.15, 1.75, 1.2, 0.5), 'crown')
        branch([(L - 1.5, 0.2, 0), (L + 0.6, -0.8, 1.2), (L + 1.8, -1.2, 2.2)], (1.3, 1.0, 0.45), 'fork', 9)
        branch([(L - 14, 0, 0), (L - 12.4, 1.5, -1.2), (L - 11.4, 2.6, -1.8)], (0.8, 0.7, 0.25), 'spur', 9)
    # 감은 끈과 처진 헝겊 조각
    def lash(ctx):
        ax, f, s = side(ctx)
        a = np.linspace(0, 2 * np.pi * 6, 64)
        P = ctx['q']['butt'] + ax * (L - 11 + 4.2 * np.linspace(0, 1, 64) + 0.2 * np.sin(a * 0.7))[:, None] + (np.cos(a)[:, None] * f + np.sin(a)[:, None] * s) * 1.65
        return P, np.full(64, 0.36), np.full(64, 0.5)
    out.append(tube_part('lash', 'rope', 64, 6, lash, '#8b7a5c', seed + 31, tone=0.5))
    for i, (ln, w, off) in enumerate(((11.0, 1.35, 0.0), (7.5, 1.0, 1.4)) if not crook else ((8.0, 1.1, 0.4),)):
        def rag(ctx, ln=ln, w=w, off=off):
            ax, f, s = side(ctx)
            o = ctx['q']['butt'] + ax * (L - 9.0 - off) + s * 1.5 * (1 if off else -1)
            sway = (ctx['swing'] - sim.hook(ctx['q'])) / 9.0
            kk = np.linspace(0, 1, 14)[:, None]
            d = unit(V(0, 0, -1) * 0.75 + sway * 0.6)
            P = o + d * ln * kk + s * (0.8 * np.sin(kk * 5 + off)) + f * (0.5 * np.sin(kk * 7))
            taper = np.interp(kk[:, 0], (0, 0.15, 0.8, 1), (0.5, 1.0, 0.8, 0.15))
            return P, 0.22 * taper + 0.08, w * taper
        out.append(tube_part(f'rag{i}', 'cloth', 14, 8, rag, '#7b6a50', seed + 40 + i, rough=0.10, tone=0.6, hint=lambda ctx: ctx['q']['C'][:, 1]))
    return out


def on_cloth(part, cols, rows, lift):
    """천 위에 얹힌 것: 천의 격자를 따라가는 길(줄 rows = 0~1, 열 cols = 0~1)."""
    mv, mu = part.shape
    r = np.clip((np.asarray(rows) * (mv - 1)).astype(int), 0, mv - 1)
    c = (np.asarray(cols) * mu).astype(int) % mu

    def path(ctx):
        g = part.grid(ctx[part.name])
        return g[r, c] + cloth.normals(g, True)[r, c] * np.asarray(lift, float)[..., None]
    return path


def belt_parts(skirt, seed, colour='#8a7755'):
    out = []
    n = 90
    for j, z in enumerate((4.6, 3.5)):
        a = np.linspace(0, 2 * np.pi, n)

        def loop(ctx, z=z, a=a, j=j):
            q = ctx['q']
            P = q['P'] + np.stack([8.9 * np.sin(a), 7.9 * np.cos(a), z + 0.35 * np.sin(a * 2 + j) - 0.9 * np.cos(a)], 1) @ q['H'].T
            return P, np.full(n, 0.62), np.full(n, 0.62)
        out.append(tube_part(f'belt{j}', 'rope', n, 8, loop, colour, seed + j, tone=0.5, bands=(0.62, 0.35), hint=V(0, 0, 1)))
    for j, (col, end) in enumerate(((0.035, 0.80), (0.075, 0.62), (0.055, 0.46))):
        m = 26
        rows = np.linspace(0.06, end, m)
        f = on_cloth(skirt, col + 0.012 * np.sin(rows * 9 + j), rows, 0.9 + 0.3 * np.sin(rows * 12))
        out.append(tube_part(f'cord{j}', 'rope', m, 7, lambda ctx, f=f, m=m: (f(ctx), np.interp(np.linspace(0, 1, m), (0, 0.86, 0.90, 0.95, 1), (0.42, 0.42, 0.95, 0.7, 0.85)), np.interp(np.linspace(0, 1, m), (0, 0.86, 0.90, 0.95, 1), (0.42, 0.42, 0.95, 0.7, 0.85))), colour, seed + 10 + j, tone=0.5, bands=(0.7, 0.3)))
    return out


def candle(name, at, height, r, seed, lit=False):
    """녹아내린 초. at(ctx) → (밑, 위쪽 향, 옆)."""
    n = 14
    k = np.concatenate([np.linspace(0, 1, n - 1), [0.985]])     # 마지막 고리는 윗면을 막는다
    rr = r * np.interp(k, (0, 0.08, 0.3, 0.8, 0.93, 1.0), (1.45, 1.25, 1.02, 1.0, 1.08, 0.86))
    rr[-1] = 0.03

    def path(ctx):
        o, u, _ = at(ctx)
        return o + u * (k * height)[:, None], rr, rr
    out = [tube_part(name, 'wax', n, 12, path, '#b5a789', seed, rough=0.16, tone=0.3, freq=(0.6, 0.18))]

    def wick(ctx):
        o, u, s = at(ctx)
        return bez([o + u * height * 0.98, o + u * (height + 0.5), o + u * (height + 1.1) + s * 0.3], 5), np.full(5, 0.16), np.full(5, 0.16)
    out.append(tube_part(name + 'w', 'wood', 5, 5, wick, '#1f1814', seed + 1))
    return out


# ---------- 등짐: 관 널과 다 탄 초, 둘둘 만 이불, 어깨끈
def load_frame(q):
    """널의 가운데와 축. 등에 붙어 가되 몸보다 조금 덜 눕는다."""
    C = q['C']
    lean = rad(-9)
    z = unit(C[:, 2] * np.cos(lean) + C[:, 1] * np.sin(lean))
    x = C[:, 0]
    y = np.cross(z, x)
    return q['top'] + C @ V(0, -10.6, -6.5), np.stack([x, y, z], 1)


BOARD = 58.0                                            # 널의 길이


def board_width(k):
    return np.interp(k, (0, 0.03, 0.66, 0.97, 1), (4.7, 5.2, 8.4, 5.6, 5.0))


def pressed(part):
    """널에 눌린 천. 널을 뚫고 나온 자리를 등 쪽으로 밀어 넣는다."""
    place = part.place

    def under(ctx):
        P = place(ctx)
        o, A = load_frame(ctx['q'])
        l = (P - o) @ A
        k = (l[:, 2] + 25.0) / BOARD
        hit = (k > -0.02) & (k < 1.02) & (np.abs(l[:, 0]) < board_width(k) + 2.0) & (l[:, 1] < 1.6) & (l[:, 1] > -22.0)
        l[hit, 1] = 1.6
        return np.where(hit[:, None], o + l @ A.T, P)
    part.place = under
    return part


def load_parts(seed):
    out = []
    n, m, L = 74, 56, BOARD
    k = np.linspace(0, 1, n)
    wide = board_width(k)
    thick = 0.95 * np.interp(k, (0, 0.015, 0.985, 1), (0.4, 1, 1, 0.4))
    a = np.linspace(0, 2 * np.pi, m, endpoint=False)
    p = lambda v: np.sign(v) * np.abs(v) ** 0.28
    x, y = wide[:, None] * p(np.cos(a))[None], thick[:, None] * p(np.sin(a))[None]
    z = np.repeat((k * L - 25.0)[:, None], m, 1)
    chip = (fbm(z * 0.5, np.sign(x) * 3.3, seed, 3) - 0.5) * 1.2
    x = x + np.sign(x) * chip * (np.abs(x) > wide[:, None] * 0.9)
    lane = np.abs(((x + 100.0) / 3.6) % 1.0 - 0.5) * 2                 # 널빤지 이음매
    seam = ss(0.90, 1.0, lane)
    y = y - np.sign(y) * 0.35 * seam
    # 가운데에 새긴 테두리 홈
    rim = np.abs(np.abs(x) - (wide[:, None] - 1.7)) < 0.28
    rim &= (k[:, None] > 0.06) & (k[:, None] < 0.94)
    tone = 0.55 + 0.85 * fbm(x * 1.6, z * 0.10, seed + 3, 4)
    c = lin('#54483b')[None, None] * (tone * (1 - 0.65 * seam) * np.where(rim, 0.55, 1.0))[..., None]
    c = stain(c, x, z, seed)
    base = np.stack([x, y, z], -1).reshape(-1, 3)
    F = quads(n, m, True)
    caps_ = []
    for row in (0, n - 1):                                             # 위아래 마구리
        for i in range(m // 2 - 1):
            q4 = [row * m + i, row * m + i + 1, row * m + m - 2 - i, row * m + m - 1 - i]
            caps_.append(q4 if row else q4[::-1])
    F = np.concatenate([F, np.array(caps_)])

    def place(ctx):
        o, A = load_frame(ctx['q'])
        return o + base @ A.T
    out.append(Part('board', 'wood', F, place, c.reshape(-1, 3), np.stack([x * 1.2, z, np.full_like(x, seed)], -1).reshape(-1, 3)))
    # 위쪽 모서리와 어깨에 선 초
    for i, (cx, h, r, cz) in enumerate(((-3.9, 2.0, 0.95, L - 25.2), (-1.7, 6.2, 1.05, L - 25.2), (0.9, 1.3, 1.25, L - 25.2), (2.7, 4.4, 0.90, L - 25.2), (4.5, 0.9, 0.90, L - 25.4))):
        def at(ctx, cx=cx, cz=cz, i=i):
            o, A = load_frame(ctx['q'])
            return o + A @ V(cx, 0.1 * (i % 3 - 1), cz), unit(A @ V(0.06 * (i - 2), 0, 1)), A[:, 0]
        out += candle(f'candle{i}', at, h, r, seed + 30 + i)

        def drip(ctx, cx=cx, cz=cz, i=i, r=r):                        # 널을 타고 흘러 굳은 촛농
            o, A = load_frame(ctx['q'])
            kk = np.linspace(0, 1, 12)
            P = np.stack([cx + 0.25 * np.sin(kk * 7 + i), np.full(12, -1.15), cz + 0.3 - kk * (3.5 + 2.6 * ((i * 37) % 5) / 4)], 1)
            return o + P @ A.T, r * np.interp(kk, (0, 0.7, 0.9, 1), (0.75, 0.32, 0.42, 0.1)), 0.42 * np.interp(kk, (0, 0.7, 0.9, 1), (0.9, 0.7, 1.0, 0.2))
        out.append(tube_part(f'drip{i}', 'wax', 12, 8, drip, '#a89a7d', seed + 50 + i, rough=0.10))
    # 널을 묶은 밧줄
    for i, lz in enumerate((-12.0, -10.8, 9.5, 10.7)):
        def rope(ctx, lz=lz, i=i):
            o, A = load_frame(ctx['q'])
            t = np.linspace(0, 2 * np.pi, 60)
            w = np.interp((lz + 25) / L, k, wide) + 0.45
            P = np.stack([w * p(np.cos(t)), 1.35 * p(np.sin(t)), lz + 0.35 * np.sin(t * 2 + i) + 0.5 * np.cos(t)], 1)
            return o + P @ A.T, np.full(60, 0.42), np.full(60, 0.42)
        out.append(tube_part(f'bind{i}', 'rope', 60, 7, rope, '#7f6e51', seed + 60 + i, tone=0.5, bands=(0.7, 0.35), hint=V(0, 0, 1)))
    # 둘둘 만 이불과 자루
    def roll(ctx):
        o, A = load_frame(ctx['q'])
        t = np.linspace(-1, 1, 34)
        P = o + np.stack([t * 11.5, -4.4 + 0.5 * np.cos(t * 3), -15.5 - 1.2 * t * t], 1) @ A.T
        r = np.interp(np.abs(t), (0, 0.45, 0.52, 0.60, 0.94, 1.0), (4.0, 3.9, 3.0, 3.8, 3.6, 0.05))
        return P, r, r * 0.92
    out.append(tube_part('roll', 'cloth', 34, 26, roll, '#5d5546', seed + 70, rough=0.10, tone=0.7, freq=(0.5, 0.35), hint=lambda ctx: ctx['q']['C'][:, 2]))
    for i, t in enumerate((-0.52, 0.52)):
        def tie(ctx, t=t):
            o, A = load_frame(ctx['q'])
            h = np.linspace(0, 2 * np.pi, 30)
            P = o + np.stack([np.full(30, t * 11.5), -4.2 + 3.5 * np.cos(h), -15.9 + 3.5 * np.sin(h)], 1) @ A.T
            return P, np.full(30, 0.45), np.full(30, 0.45)
        out.append(tube_part(f'tie{i}', 'rope', 30, 7, tie, '#7f6e51', seed + 80 + i, tone=0.5, bands=(0.7, 0.35), hint=V(1, 0, 0)))

    def sack(ctx):
        o, A = load_frame(ctx['q'])
        return o + A @ V(-5.6, -3.9, -4.6), A @ np.diag([4.2, 3.4, 5.4])
    out.append(lump('sack', 'cloth', sack, '#665a45', seed + 90, shape=lambda x, y, z: 1 - 0.55 * np.exp(-((z - 0.80) / 0.13) ** 2) + 0.12 * ss(0.86, 1.0, z) + 0.16 * (fbm(x * 3 + 5, z * 2.0 + y * 2, seed + 91, 3) - 0.5) * 2, m=34, n=26, tone=0.6))
    def cord(ctx):                                                    # 자루 목을 위쪽 밧줄에 매단 끈
        o, A = load_frame(ctx['q'])
        P = bez([o + A @ V(*c) for c in ((-5.6, -4.6, -0.6), (-5.4, -3.6, 2.5), (-5.0, -1.9, 6.0), (-4.8, -1.4, 9.8))], 20)
        return P, np.full(20, 0.42), np.full(20, 0.42)
    out.append(tube_part('cord', 'rope', 20, 7, cord, '#7f6e51', seed + 93, tone=0.5, bands=(0.7, 0.35), hint=lambda ctx: ctx['q']['C'][:, 0]))
    # 어깨끈
    for side in (-1, 1):
        def strap(ctx, side=side):
            q = ctx['q']
            C = q['C']
            P = bez([q['top'] + C @ V(6.2 * side, *yz) for yz in ((-9.0, -4.0), (-5.0, 2.6), (1.0, 4.4), (6.4, 1.6), (9.6, -5.5), (8.6, -12.0), (3.0, -14.5), (-5.0, -14.0))], 40)
            return P, np.full(40, 0.42), np.full(40, 0.95)
        out.append(tube_part(f'strap{side}', 'rope', 40, 8, strap, '#5c4a36', seed + 95 + side, tone=0.5, hint=lambda ctx: ctx['q']['C'][:, 1]))
    return out


# ---------- 앞장의 초롱과 손종
def turned(name, kind, prof, m, colour, seed, at, tone=0.45, close=True):
    """돌려 깎은 모양. prof = (높이, 반지름) 줄, at(ctx) → (밑, 3×3 축)."""
    prof = np.array(prof, float)
    n = len(prof)
    a = np.linspace(0, 2 * np.pi, m, endpoint=False)
    base = np.stack([prof[:, 1:2] * np.cos(a)[None], prof[:, 1:2] * np.sin(a)[None], np.repeat(prof[:, :1], m, 1)], -1).reshape(-1, 3)
    t = 1 - tone / 2 + tone * fbm(np.arange(m)[None] * 0.5, np.arange(n)[:, None] * 0.6, seed, 3)
    c = lin(colour)[None, None] * t[..., None]

    def place(ctx):
        o, A = at(ctx)
        return o + base @ A.T
    return Part(name, kind, quads(n, m, True), place, c.reshape(-1, 3), (base + seed).astype(np.float32))


def hanging(root, end):
    z = unit(root - end)
    x = unit(np.cross(V(0, 1, 0.01), z)) if abs(z[1]) < 0.98 else V(1, 0, 0)
    return np.stack([x, np.cross(z, x), z], 1)


def lantern_parts(seed):
    def at(ctx):
        h, e = sim.hook(ctx['q']), ctx['swing']
        A = hanging(h, e)
        return e - A[:, 2] * 4.6, A
    lift = lambda ctx, P: (lambda o, A: o + np.asarray(P, float) @ A.T)(*at(ctx))
    iron = '#4b4238'
    out = [turned('lbase', 'metal', [(0, 0.1), (0, 2.5), (0.35, 2.75), (0.8, 2.6), (1.0, 2.1), (1.0, 0.1)], 18, iron, seed, at),
           turned('lroof', 'metal', [(6.3, 0.1), (6.3, 2.9), (6.7, 2.85), (7.7, 1.7), (8.7, 0.75), (9.2, 0.6), (9.3, 0.1)], 18, iron, seed + 1, at)]
    for i in range(6):
        g = 2 * np.pi * i / 6

        def post(ctx, g=g):
            P = lift(ctx, [(2.25 * np.cos(g), 2.25 * np.sin(g), z) for z in np.linspace(0.9, 6.4, 5)])
            return P, np.full(5, 0.24), np.full(5, 0.24)
        out.append(tube_part(f'lpost{i}', 'metal', 5, 6, post, iron, seed + 5 + i))

    def loop(ctx):
        t = np.linspace(-0.3, np.pi + 0.3, 14)
        P = lift(ctx, np.stack([1.0 * np.cos(t), 0 * t, 9.2 + 1.4 * np.sin(t)], 1))
        return P, np.full(14, 0.24), np.full(14, 0.24)
    out.append(tube_part('lloop', 'metal', 14, 6, loop, iron, seed + 15))

    def chain(ctx):
        h = sim.hook(ctx['q'])
        o, A = at(ctx)
        k = np.linspace(0, 1, 16)
        return h + (o + A[:, 2] * 10.4 - h) * k[:, None], np.full(16, 0.26), np.full(16, 0.26)
    out.append(tube_part('lchain', 'metal', 16, 6, chain, iron, seed + 16, bands=(0.5, 0.6)))
    out += candle('lcandle', lambda ctx: (at(ctx)[0] + at(ctx)[1] @ V(0, 0, 1.0), at(ctx)[1][:, 2], at(ctx)[1][:, 0]), 2.2, 0.95, seed + 20)

    out.append(turned('lglass', 'ember', [(1.0, 1.9), (2.2, 2.0), (3.6, 2.0), (5.0, 2.0), (6.2, 1.8)], 16, '#c87a2a', seed + 24, at, tone=0.7))

    def flame(ctx):
        o, A = at(ctx)
        s = 1 + 0.12 * np.sin(ctx['t'] * 2 * np.pi / 0.48)
        return o + A @ V(0, 0, 4.3), A @ np.diag([1.0, 1.0, 1.7 * s])
    out.append(lump('lflame', 'flame', flame, '#ffb050', seed + 25, shape=lambda x, y, z: 1 - 0.35 * ss(0, 1, z), m=12, n=10))
    return out


def bell_parts(seed):
    def at(ctx):
        w, e = ctx['q']['WL'], ctx['ring']
        A = hanging(w, e)
        return e - A[:, 2] * 1.6, A
    bronze = '#6f5a36'
    out = [turned('bell', 'metal', [(0.25, 1.6), (0, 2.15), (0.25, 2.2), (0.9, 1.75), (2.2, 1.35), (3.2, 1.1), (3.7, 0.6), (3.8, 0.1)], 18, bronze, seed, at)]

    def cord(ctx):
        w = ctx['q']['WL']
        o, A = at(ctx)
        k = np.linspace(0, 1, 10)
        return w + (o + A[:, 2] * 3.8 - w) * k[:, None], np.full(10, 0.28), np.full(10, 0.28)
    out.append(tube_part('bellcord', 'rope', 10, 6, cord, '#8a7755', seed + 1))
    return out


def last_candle(seed):
    """쓰러질 때 왼손에 쥔 초 토막. 다른 동작에서는 크기를 0 으로 두어 보이지 않는다."""
    def at(ctx):
        q = ctx['q']
        d = unit(q['WL'] - q['EL'])
        return q['WL'] + d * 0.8 - V(0, 0, 0.6), unit(d * 0.75 + V(0, 0, 0.65)), q['C'][:, 0]
    out = candle('last', at, 5.2, 0.95, seed)
    for p in out:
        def place(ctx, f=p.place):
            P = f(ctx)
            k = float(ss(0.50, 0.70, ctx['t'])) if ctx['motion'] == 'die' else 0.0
            c = ctx['q']['WL']
            return c + (P - c) * k
        p.place = place
    return out


# ---------- 차림
def build(outfit):
    rest = sim.Wardrobe(outfit)
    skin = '#7a6d61'
    P = []
    if outfit == 'staff':
        tone = dict(skirt='#5a4a3c', cloak='#544d44', cape='#6a5c4a', hood='#63543f', sleeve='#665641', wrap='#7b6b57', trunk='#514a40')
    elif outfit == 'bearer':
        tone = dict(skirt='#4a423b', cloak='#4f4a43', cape='#5b5247', hood='#575047', sleeve='#585048', wrap='#776b58', trunk='#4a463f')
    else:
        tone = dict(skirt='#554437', cloak='#5b4d3e', cape='#6b5946', hood='#675542', sleeve='#62503c', wrap='#7b6b57', trunk='#54483c')
    skirt = tattered('skirt', rest.skirt, True, tone['skirt'], 11, depth=0.20, strips=30, slit=0.55, ripple=0.34, mud=0.42)
    P.append(skirt)
    P.append(tattered('cloak', rest.cloak, False, tone['cloak'], 23, depth=0.27, strips=17, slit=0.62, ripple=0.36, mud=0.38, holes=0.5, side_wear=1.6, flare=1.0))
    P.append(tattered('cape', rest.cape, True, tone['cape'], 37, up=(5, 6), depth=0.45, strips=13, slit=0.42, ripple=0.34, mud=0.15, patches=3))
    for t in 'RL':
        P.append(tattered('sleeve' + t, rest.sleeve, True, tone['sleeve'], 41 + ord(t), up=(5, 5), depth=0.22, strips=9, slit=0.35, ripple=0.24, mud=0.25, flare=0.35))
    P.append(hood(tone['hood'], 53, **{'staff': dict(peak=7.5, deep=0.6), 'bearer': dict(peak=1.2, deep=0.2), 'lantern': dict(peak=1.0, tall=9.0, deep=0.3)}[outfit]))
    P += head_parts(skin, 61, beard={'staff': '#8a8172', 'bearer': '#4d443b', 'lantern': None}[outfit], wrap=None)
    if outfit == 'lantern':
        P.append(veil('#7d705c', 67))
    P += body_parts(skin, tone['trunk'], tone['wrap'], 71)
    P += hand_parts(1, skin, 81) + hand_parts(-1, skin, 91)
    P += staff_parts('#5b4633', 101, crook=outfit == 'lantern')
    P += belt_parts(skirt, 111)
    P += last_candle(121)
    if outfit == 'bearer':
        P = [pressed(p) if p.name in ('cape', 'cloak', 'sleeveR', 'sleeveL') else p for p in P] + load_parts(131)
    if outfit == 'lantern':
        P += lantern_parts(141) + bell_parts(171)
    return P
