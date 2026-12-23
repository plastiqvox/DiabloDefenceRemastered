"""부패 기생체의 몸. larva(phase) 가 걸음 위상 0~1 의 정점을 짓는다. 위상이 달라도 정점 차례는 같다."""
import math
import numpy as np

TAU = math.tau
L = 3.5
STEP, STANCE = .44, .58                      # 발이 앞뒤로 닿는 폭의 절반, 땅을 딛는 시간의 비율

# ── 잡음 ─────────────────────────────────────────────
PERM = np.concatenate([np.random.default_rng(3).permutation(256)] * 3)
GRAD = np.random.default_rng(4).normal(size=(256, 3)); GRAD /= np.linalg.norm(GRAD, axis=1, keepdims=True)
def perlin(p):
    i = np.floor(p).astype(int); f = p - i; i &= 255
    w = f * f * f * (f * (f * 6 - 15) + 10); out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                g = GRAD[PERM[PERM[PERM[i[..., 0] + dx] + i[..., 1] + dy] + i[..., 2] + dz]]
                d = (g * (f - np.array([dx, dy, dz]))).sum(-1)
                out = out + d * (w[..., 0] if dx else 1 - w[..., 0]) * (w[..., 1] if dy else 1 - w[..., 1]) * (w[..., 2] if dz else 1 - w[..., 2])
    return out * 1.6
def fbm(p, o=4):
    a, s, t = 1., 0., 0.
    for _ in range(o):
        s = s + a * perlin(p); t += a; a *= .5; p = p * 2.03 + 11.3
    return s / t
smooth = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
lerp = lambda a, b, t: a + (b - a) * t
mix = lambda a, b, t: a + (np.asarray(b) - a) * np.asarray(t)[..., None]
unit = lambda v: v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)

def grid(n, m, wrap=True, base=0):
    i, j = np.meshgrid(np.arange(n - 1), np.arange(m if wrap else m - 1), indexing='ij'); k = (j + 1) % m
    return np.stack([base + i * m + j, base + i * m + k, base + (i + 1) * m + k, base + (i + 1) * m + j], -1).reshape(-1, 4)
def bez(ps, n):
    t = np.linspace(0, 1, n)[:, None]; ps = [np.asarray(p, float) for p in ps]; k = len(ps) - 1
    return sum(math.comb(k, i) * (1 - t) ** (k - i) * t ** i * p for i, p in enumerate(ps))

class Tubes:
    """굵기가 변하는 관 여럿. s 는 관이 매달린 등뼈 자리, sac 은 물집 번호(−1 이면 물집이 아니다)."""
    def __init__(o, skip=1, thin=1): o.skip, o.thin, o.n = skip, thin, 0; o.v, o.f, o.c, o.w, o.s, o.sac = [], [], [], [], [], []
    def add(o, pts, rad, col=None, sides=10, swell=None, s=0., sac=-1):
        pts, rad = np.asarray(pts, float), np.asarray(rad, float)
        keep = np.unique(np.concatenate([np.arange(0, len(pts), o.skip), [len(pts) - 1]])); few = max(3, round(sides / o.thin)); at = np.linspace(0, sides, few, endpoint=False).astype(int)
        t = unit(np.gradient(pts, axis=0))[keep]; s = np.broadcast_to(np.asarray(s, float), (len(pts),))[keep]; pts = pts[keep]; n = len(pts)
        rad = rad[keep]; rad = rad[:, at] if rad.ndim == 2 else rad[:, None]
        w = np.zeros((n, few, 4))
        if swell is not None: w[..., :3] = np.asarray(swell[0])[keep][:, None] * swell[1]; w[..., 3] = swell[2]
        nrm = np.zeros_like(pts); ref = np.cross(t[0], [.3, .5, .81]); ref /= np.linalg.norm(ref)
        for i in range(n):
            ref = ref - t[i] * ref.dot(t[i]); ref /= max(np.linalg.norm(ref), 1e-9); nrm[i] = ref
        bi = np.cross(t, nrm); a = np.linspace(0, TAU, few, endpoint=False)
        ring = np.cos(a)[None, :, None] * nrm[:, None] + np.sin(a)[None, :, None] * bi[:, None]
        o.v.append((pts[:, None] + ring * rad[..., None]).reshape(-1, 3)); o.f.append(grid(n, few, True, o.n)); o.w.append(w.reshape(-1, 4))
        o.s.append(np.repeat(s, few)); o.sac.append(np.full(n * few, sac)); o.n += n * few
        if col is not None:
            col = np.asarray(col)[keep]; o.c.append((col[:, at] if col.ndim == 3 else np.repeat(col[:, None], few, 1)).reshape(-1, 3))
    def part(o): return Part(np.concatenate(o.v), np.concatenate(o.f), np.concatenate(o.c) if o.c else None, None, np.concatenate(o.w), np.concatenate(o.s), np.concatenate(o.sac))

class Part:
    """v 자리, f 네모 면, c 색, wet 젖음, w 부푸는 방향과 물집 번호, s 매달린 등뼈 자리, sac 물집 번호."""
    def __init__(o, v, f, c, wet, w, s, sac):
        n = len(v); o.v, o.f, o.c, o.s = v, f, c, s
        o.wet = np.ones(n) if wet is None else wet; o.w = np.zeros((n, 4)) if w is None else w; o.sac = np.full(n, -1) if sac is None else sac

# ── 몸의 생김새 ─────────────────────────────────────────
KS = np.array([0, .05, .14, .28, .46, .62, .76, .86, .93, 1.0])
KR = np.array([.16, .27, .42, .56, .66, .67, .60, .53, .51, .57])
_f = np.linspace(0, 1, 400); _r = np.interp(_f, KS, KR)
for _ in range(60): _r[1:-1] = (_r[:-2] + 2 * _r[1:-1] + _r[2:]) / 4
EGGS = [(.55, .02, .50, .44)]                                     # 물집: s, 등에서 잰 각, 반지름, 몸에 잠긴 깊이
for s, a, r in [(.37, -.52, .25), (.42, .62, .28), (.33, .16, .23), (.71, -.62, .25), (.73, .50, .23), (.54, -1.02, .24), (.57, 1.06, .27),
                (.24, -.28, .17), (.25, .44, .15), (.17, .05, .13), (.45, -.98, .15), (.66, 1.04, .14), (.79, -.10, .15), (.64, -1.12, .13),
                (.80, .34, .10), (.30, .78, .12), (.19, -.42, .10), (.12, .22, .08), (.47, 1.16, .12), (.78, -.46, .11), (.29, -.80, .11), (.36, 1.02, .09), (.10, -.14, .06)]:
    EGGS.append((s, a, r, .45))
SOCKETS = [(.34, 1), (.56, 1), (.78, 1), (.30, -1), (.53, -1), (.75, -1)]
SOCKET_A = 1.72
ROWS = [(.015, .375, 21, .205, .027), (.17, .315, 17, .19, .024), (.36, .240, 13, .15, .020)]    # 이빨 줄: 깊이, 반지름, 개수, 길이, 굵기
NS, NA, NT = 62, 22, 17
IVORY, BROWN, BLACK = np.array([.43, .335, .200]), np.array([.092, .040, .016]), np.array([.030, .014, .010])

def leg(tubes, k, ls, sgn, a0, knee, foot, out, up):
    """다리 하나. out·up 은 몸 바깥쪽과 위쪽이라, 뒤집힌 몸에서도 관절이 같은 쪽으로 꺾인다."""
    fwd = np.array([1., 0, 0])
    fem = bez([a0, a0 + out * .30 + up * .16, knee - out * .22 + up * .10, knee], 60)
    tib = bez([knee, knee + out * .24 - up * .10, foot + out * .13 + up * .56, foot], 90)
    pts = np.concatenate([fem, tib[1:]]); u = np.linspace(0, 1, len(pts)); kn = 60 / len(pts)
    rad = np.where(u < kn, lerp(.128, .070, u / kn), .076 * (1 - np.clip((u - kn) / (1 - kn), 0, 1)) ** .72 + .006)
    rad = rad + .050 * np.exp(-((u - kn) / .035) ** 2) + .020 * np.exp(-((u - kn - .10) / .03) ** 2) + .030 * np.exp(-((u - .04) / .05) ** 2)
    a = np.linspace(0, TAU, 28, endpoint=False)
    nq = np.stack([np.broadcast_to(u[:, None] * 22 + k * 7, (len(pts), 28)), np.broadcast_to(np.cos(a) * 1.1, (len(pts), 28)), np.broadcast_to(np.sin(a) * 1.1, (len(pts), 28))], -1)
    pit = np.clip(fbm(nq * 1.4, 4) * 2.4 - .25, 0, 1)
    R = rad[:, None] * (1 + .16 * fbm(nq * .8, 3) - .16 * pit + .05 * np.cos(a * 5 + 3 * u[:, None]))
    col = mix(np.broadcast_to(IVORY, (len(pts), 28, 3)).copy(), BROWN, np.clip(1.5 * pit + .75 * np.exp(-((u[:, None] - kn) / .05) ** 2) + .8 * fbm(nq * .5 + 9, 4) + .12, 0, .95))
    col = mix(col, BLACK, smooth(.68, .97, u)[:, None] * np.ones(28)); col = mix(col, [.30, .07, .06], (1 - smooth(0, .10, u))[:, None] * np.ones(28))
    tubes.add(pts, R, col, 28)
    for m in range(0, 9, 4):                                                                # 정강이 안쪽 가시
        i = 72 + m * 6; d = unit(np.gradient(pts, axis=0)[i]); o = unit(np.cross(d, fwd) * sgn * -1 + .35 * fwd * (-1) ** m)
        q0 = pts[i] + o * rad[i] * .7; ln = .13 * (1 - m / 13)
        tubes.add(bez([q0, q0 + o * ln * .6, q0 + o * ln + d * ln * .7], 8), np.linspace(.020, .001, 8), mix(np.broadcast_to(BROWN, (8, 3)).copy(), BLACK, np.linspace(0, 1, 8)), 8)

class Larva:
    def __init__(o, phase):
        rng = np.random.default_rng(7); beat = lambda n, q=0.: math.sin(TAU * (n * phase + q))
        folds = np.sort(np.clip((np.arange(1, 15) + rng.uniform(-.16, .16, 14)) / 15.2, 0, 1))
        def radius(s):
            squeeze = 1 + .105 * np.sin(TAU * (1.4 * s - phase))        # 꿈틀거림: 부푼 마디가 앞으로 옮겨 간다
            return np.interp(s, _f, _r) * np.sqrt(np.clip(s / .035, 0, 1)) * squeeze
        def path(s):
            s = np.asarray(s, float)
            y = .34 * np.sin(TAU * (.85 * s - phase) + .4) * (.35 + .65 * smooth(.0, .5, s))
            y = y + .13 * smooth(.6, 1., s) * beat(2, .15)
            lift = (.50 + .10 * beat(2, .4)) * smooth(.62, 1.02, s) ** 1.3 + .085 * (1 + np.sin(TAU * (1.15 * s - phase + .2))) * smooth(0, .25, s)
            return np.stack([(s - .5) * L * .97 + .085 * np.sin(TAU * (1.4 * s - phase + .25)), y, np.interp(s, _f, _r) * .86 + .10 + lift], -1)
        def frame(s):
            e = 1e-3; t = unit(path(s + e) - path(s - e))
            side = unit(np.cross(np.array([0, 0, 1.]), t)); return t, side, np.cross(t, side)
        def anchor(s, a, out=0.):
            t, side, up = frame(np.array([s])); r = radius(np.array([s]))[0] + out
            return (path(np.array([s])) + r * (math.sin(a) * side * 1.05 + math.cos(a) * up))[0]
        o.path, o.frame, o.radius, o.anchor = path, frame, radius, anchor
        egg_at = [anchor(s, a, r * (1 - 2 * k * .62)) + np.array([-.10 * r * beat(2, .1 * i), .16 * r * beat(1, .13 * i + s), 0]) for i, (s, a, r, k) in enumerate(EGGS)]   # 몸보다 한 박자 늦게 출렁인다
        o.egg_at = np.array(egg_at)
        warts = [(rng.uniform(.06, .92), rng.uniform(-2.3, 2.3), rng.uniform(.016, .05)) for _ in range(120)]
        wart_at = [anchor(s, a) for s, a, _ in warts]

        def skin(s, a):
            """몸 거죽의 자리와 (주름, 알 둘레, 물집) 표시. s·a 는 같은 모양의 배열."""
            t, side, up = frame(s); c = path(s); r = radius(s)
            q = np.stack([s * 9, np.sin(a) * 1.6, np.cos(a) * 1.6], -1)
            wob = .010 * fbm(q * .9 + 5, 3) + .006 * np.sin(3 * a + 9 * s)
            crease = np.zeros_like(s); bulge = np.zeros_like(s)
            edges = np.concatenate([[0], folds, [1.02]])
            x = s + wob
            for k in range(len(edges) - 1):
                m = (x >= edges[k]) & (x < edges[k + 1]); f = np.where(m, (x - edges[k]) / (edges[k + 1] - edges[k]), 0)
                bulge = np.where(m, np.sin(np.pi * np.clip(f, 0, 1)) ** .55, bulge)
            for e in folds: crease = np.maximum(crease, np.exp(-((x - e) / .0052) ** 2))
            body = smooth(.02, .10, s) * (1 - .75 * smooth(.90, .99, s))
            d = .055 * (bulge - .7) * body - .030 * crease * body
            lobe = np.exp(-((np.abs(a) - 1.75) / .30) ** 2) * bulge * body                    # 옆구리에 처진 살
            d += .055 * lobe
            fine = np.sin(TAU * (s * 74 + 1.6 * fbm(q * 1.2, 3))) * (.35 + .65 * smooth(-.2, .4, fbm(q * .8 + 31, 2)))
            d += .0085 * fine * body + .020 * fbm(q * 1.5 + 3, 4) + .0060 * fbm(q * 9, 3)
            radial = np.sin(a)[..., None] * side * 1.05 + np.cos(a)[..., None] * up * np.where(np.cos(a) < 0, .84, 1.)[..., None]
            p = c + radial * r[..., None]
            ring = np.zeros_like(s); under = np.zeros_like(s)
            for (es, ea, er, _), at in zip(EGGS, egg_at):
                dist = np.linalg.norm(p - at, axis=-1) / er
                ring = np.maximum(ring, np.exp(-((dist - 1.0) / .20) ** 2) * min(1., er / .2 + .35)); under = np.maximum(under, 1 - smooth(.8, 1.0, dist))
            d += .050 * ring - .03 * under
            pus = np.zeros_like(s); tip = np.zeros_like(s)
            for at, (_, _, wr) in zip(wart_at, warts):
                k = np.linalg.norm(p - at, axis=-1) / wr
                pus = np.maximum(pus, np.exp(-k * k * .9)); tip = np.maximum(tip, np.exp(-k * k * 5)); d += .55 * wr * np.exp(-k * k * 1.6)
            for ls, sgn in SOCKETS:
                k = np.linalg.norm(p - anchor(ls, sgn * SOCKET_A), axis=-1)
                d += .075 * np.exp(-((k - .15) / .085) ** 2) + .02 * np.exp(-(k / .3) ** 2)
            return p + radial * d[..., None], radial, crease, ring, pus, tip, bulge, q

        ang = np.linspace(-math.pi, math.pi, NA, endpoint=False)
        S, A = np.meshgrid(np.linspace(0, 1, NS) ** .92, ang, indexing='ij')
        P, _, crease, ring, pus, tip, bulge, q = skin(S, A)
        pale, olive, bruise, dirt, red = [np.array(c) for c in ([.36, .335, .235], [.095, .105, .034], [.135, .040, .058], [.026, .016, .010], [.185, .014, .018])]
        back = .5 + .5 * np.cos(A)
        C = np.broadcast_to(pale, S.shape + (3,)).copy()
        C = mix(C, olive, np.clip(1.5 * fbm(q * 1.1 + 40, 5) + .42 * back - .12, 0, .9))
        C = mix(C, bruise, np.clip(2.2 * fbm(q * .8 + 90, 4) - .34, 0, .75))
        C = mix(C, [.58, .55, .42], np.clip(2.4 * fbm(q * 2.3 + 60, 4) - .5, 0, .6))
        veins = np.exp(-(fbm(q * 1.25 + 17, 4) / .020) ** 2) * smooth(-.2, .35, fbm(q * .7 + 71, 2))
        C = mix(C, [.20, .030, .060], .62 * veins)
        C = mix(C, dirt, np.clip(.85 * crease + .30 * (1 - bulge), 0, .9) * smooth(.02, .08, S))
        C = mix(C, red, np.clip(.95 * ring, 0, .92))
        C = mix(C, [.25, .030, .026], .75 * pus); C = mix(C, [.62, .50, .13], .9 * tip)
        C = mix(C, [.020, .012, .007], np.clip(3.2 * fbm(q * 4.5 + 200, 4) - .75, 0, .8))
        C = mix(C, [.120, .014, .020], smooth(.86, .985, S + .03 * fbm(q * 2, 3)) * np.clip(.9 + .5 * fbm(q * 3, 3), 0, 1))
        wet = np.clip(.75 + .5 * fbm(q * 1.8 + 120, 3) + .4 * ring, 0, 1)

        # 입술을 말고 목구멍으로 들어가는 고리. 이빨이 나는 자리는 잇몸이 부푼다.
        end_r = np.linalg.norm(P[-1] - path(1.), axis=-1); prof = []
        for i in range(NT):
            v = (i + 1) / NT
            if v < .26:
                th = v / .26 * math.pi; prof.append((.125 * math.sin(th) * 1.15, 1 - .26 * (1 - math.cos(th)) / 2, 0., math.sin(th)))
            else:
                g = (v - .26) / .74; prof.append((-1.25 * g ** 1.15, float(np.interp(g, [0, .1, .3, .55, .8, 1], [.74, .70, .57, .40, .20, .02])), g, 0.))
        prof = np.array(prof); t1 = frame(np.array([1.]))[0]
        depth_s = lambda depth: 1 - np.clip(depth, 0, 9) / L * .9
        def throat(depth, rad, a):   # depth 는 입술 면에서 안쪽(음수가 바깥)
            s = np.atleast_1d(depth_s(depth)); t, side, up = frame(s); c = path(s) + t1 * np.clip(-np.atleast_1d(depth), 0, 9)[:, None]
            return c + np.atleast_1d(rad)[:, None] * (np.sin(np.atleast_1d(a))[:, None] * side * 1.05 + np.cos(np.atleast_1d(a))[:, None] * up)
        TP = np.zeros((NT, NA, 3)); TC = np.zeros((NT, NA, 3))
        for i, (ax, k, g, lip) in enumerate(prof):
            rr = end_r * k * (1 + (.11 + .10 * g) * beat(2, -.35 * g))
            n = np.stack([np.full(NA, ax * 6), np.sin(ang) * 2.2, np.cos(ang) * 2.2], -1)
            rr = rr + lip * (.020 * np.abs(np.sin(ang * 23 + 5 * fbm(n * 1.2, 3))) + .045 * fbm(n * 1.3 + 8, 3) + .018 * np.clip(fbm(n * 7, 2) * 2, 0, 1)) + .016 * fbm(n * 2, 3) - .018 * np.cos(ang * 26 + 3 * fbm(n, 2)) * smooth(.02, .25, g) * k
            gum = np.zeros(NA)
            for dep, _, cnt, ln, tk in ROWS:
                for m in range(cnt):
                    ta = TAU * (m + .5 * (cnt % 2)) / cnt
                    da = np.abs((ang - ta + math.pi) % TAU - math.pi) * .34
                    gum += np.exp(-(da / (.9 * tk + .012)) ** 2 - ((-ax - dep) / .060) ** 2)
            TP[i] = throat(np.full(NA, -ax), rr - .040 * np.clip(gum, 0, 1), ang)
            col = mix(np.broadcast_to(np.array([.115, .010, .017]), (NA, 3)).copy(), [.29, .070, .062], np.clip(1.7 * fbm(n * 4, 4) + .02 + .55 * np.clip(gum, 0, 1), 0, .85)); col = mix(col, [.30, .235, .10], np.clip(2.4 * fbm(n * 5 + 60, 3) - .72, 0, .7))
            TC[i] = mix(col, [.020, .001, .003], np.full(NA, smooth(.18, .72, g)))
        o.parts = {'body': Part(np.concatenate([P, TP]).reshape(-1, 3), grid(NS + NT, NA), np.concatenate([C, TC]).reshape(-1, 3), np.concatenate([wet, np.ones((NT, NA))]).reshape(-1), None,
                                np.concatenate([S.reshape(-1), np.repeat(depth_s(-prof[:, 0]), NA)]), None)}

        legs = Tubes(12, 5.6)
        for k, (ls, sgn) in enumerate(SOCKETS): leg(legs, k, ls, sgn, *o.stance(phase, k), np.array([0, float(sgn), 0]), np.array([0, 0, 1.]))
        o.parts['legs'] = legs.part()

        teeth = Tubes(8, 5)
        for row, (dep, _, cnt, ln, tk) in enumerate(ROWS):
            lo = int(NT * .3); i = int(np.argmin(np.abs(prof[lo:, 0] + dep))) + lo
            for m in range(cnt):
                ta = TAU * (m + .5 * (cnt % 2)) / cnt + rng.uniform(-.03, .03); j = int(round((ta % TAU + math.pi) % TAU / TAU * NA)) % NA
                base = throat(np.array([-prof[i, 0]]), np.array([end_r[j] * prof[i, 1] * .97]), np.array([ta]))[0]; c = throat(np.array([dep]), np.array([0.]), np.array([0.]))[0]; inward = unit(c - base); fw = t1[0]
                l = ln * rng.choice([.45, .8, 1., 1.25], p=[.12, .28, .36, .24]) * rng.uniform(.88, 1.12); lean = np.cross(fw, inward) * rng.uniform(-.30, .30) * l
                bite = .5 + .5 * beat(2, .30 * row + .25)                                       # 줄마다 엇갈려 오므린다
                pts = bez([base - inward * .05, base + inward * .22 * l + fw * lerp(.80, .50, bite) * l, base + inward * lerp(.50, .85, bite) * l + fw * lerp(1.0, .56, bite) * l + lean * .6, base + inward * lerp(.72, 1.35, bite) * l + fw * lerp(.62, -.12, bite) * l + lean], 22)
                v = np.linspace(0, 1, 22); col = mix(mix(np.broadcast_to(np.array([.44, .33, .155]), (22, 3)).copy(), [.085, .022, .014], 1 - smooth(.08, .62, v)), [.62, .53, .34], smooth(.6, 1, v))
                teeth.add(pts, tk * (1 - v) ** .72 * rng.uniform(.85, 1.15) + .0012, col, 14, s=depth_s(dep))
        o.parts['teeth'] = teeth.part()

        # 물집과 그 위로 기어오르는 핏줄
        vessels = Tubes(8, 2.7); sacs = []; base = 0
        for e, ((es, ea, er, _), at) in enumerate(zip(EGGS, egg_at)):
            up = unit(at - path(np.array([es]))[0]); grow = er * (.13 if er > .4 else .25); n, m = (14, 20) if er > .4 else (9, 12) if er > .16 else (6, 8)
            th, ph = np.meshgrid(np.linspace(0, math.pi, n), np.linspace(0, TAU, m, endpoint=False), indexing='ij'); x = unit(np.cross(up, [.2, .9, .3])); y = np.cross(up, x)
            dv = np.cos(th)[..., None] * up + (np.sin(th) * np.cos(ph))[..., None] * x + (np.sin(th) * np.sin(ph))[..., None] * y
            v = at + dv * (er * (1 + .11 * fbm(dv * 1.5 + e * 3.1, 2) + .012 * fbm(dv * 8 + e * 3.1, 2)))[..., None]
            tone = .5 + .5 * fbm(dv * 2.2 + e, 3); low = smooth(.2, -.7, dv @ up)
            col = mix(mix(np.array([.42, .27, .07]) * np.ones(dv.shape), [.24, .22, .07], np.clip(tone, 0, 1)), [.20, .030, .022], .8 * low)
            sacs.append(Part(v.reshape(-1, 3), grid(n, m, True, base), col.reshape(-1, 3), None, np.concatenate([dv * grow, np.full(dv.shape[:2] + (1,), e)], -1).reshape(-1, 4), np.full(n * m, es), np.full(n * m, e))); base += n * m
            shell = lambda d: at + d * er * (1.004 + .11 * fbm(d[None] * 1.5 + e * 3.1, 2)[0])
            def crawl(d, head, width, left, depth):
                pts, rad, dirs = [], [], []; steps = int(left / .035)
                for i in range(steps):
                    dirs.append(d); pts.append(shell(d)); rad.append(1.8 * width * (1 - .80 * i / steps))
                    head = unit(head - d * head.dot(d) + rng.normal(size=3) * .30 + up * .05); d = unit(d + head * .035)
                    if depth < 1 and i > 3 and rng.random() < .09:
                        turn = unit(np.cross(d, head)) * rng.choice([-1, 1]); crawl(d, unit(head + turn * 1.1), width * (1 - .8 * i / steps) * .72, (left - i * .035) * .75, depth + 1)
                if len(pts) > 3: vessels.add(np.array(pts), np.array(rad), None, 8, (dirs, grow, e), es, e)
            for i in range(0 if er < .22 else 2 if er < .4 else 7):
                ph = TAU * (i + rng.uniform(-.3, .3)) / (3 if er < .14 else 7 if er < .4 else 13)
                crawl(math.cos(1.75) * up + math.sin(1.75) * (math.cos(ph) * x + math.sin(ph) * y), up, .034 * er ** .6, rng.uniform(.7, 1.7), 0)
        o.parts['sacs'] = Part(*[np.concatenate([getattr(p, k) for p in sacs]) for k in ('v', 'f', 'c', 'wet', 'w', 's', 'sac')])
        for es, ea, er, _ in EGGS[:3]:                                                       # 물집 둘레에서 살로 뻗는 핏줄
            for i in range(7 if er > .4 else 3):
                ph = rng.uniform(0, TAU); s, a = es + er / L * .92 * math.cos(ph), ea + er / .66 * .95 * math.sin(ph); ds, da = math.cos(ph) * .010, math.sin(ph) * .045
                ss, aa = [], []; n = int(rng.integers(14, 34) * (1.3 if er > .4 else .8))
                for _ in range(n):
                    ss.append(s); aa.append(a); ds += rng.normal() * .0030; da += rng.normal() * .016; s = min(.93, max(.04, s + ds)); a += da
                p, rad, *_ = skin(np.array(ss), np.array(aa)); vessels.add(p + rad * .003, np.linspace(.026 if er > .4 else .019, .004, n), None, 8, s=ss)
        o.parts['veins'] = vessels.part()

        eyes = Tubes(5, 5)
        for sg in (-1, 1):
            for s, a, r in [(.905, .74, .034), (.918, 1.02, .026), (.900, 1.26, .020), (.930, .60, .017), (.935, 1.22, .014)]:
                p, rd, *_ = skin(np.array([s]), np.array([sg * a])); th = np.linspace(0, math.pi, 16)
                eyes.add(p[0] + rd[0] * (r * .35 - r * np.cos(th))[:, None], np.maximum(r * np.sin(th), 1e-4), None, 24, s=s)
        o.parts['eyes'] = eyes.part()

    def stance(o, phase, k):
        """걷는 다리의 (뿌리, 무릎, 발). 세 발씩 번갈아 짚는다."""
        ls, sgn = SOCKETS[k]; a0 = o.anchor(ls, sgn * SOCKET_A, -.10); ph = (phase * 2 + (0 if (k % 3 + (sgn > 0)) % 2 else .5)) % 1
        w = max(0., (ph - STANCE) / (1 - STANCE)); w = w * w * (3 - 2 * w)
        stride = lerp(STEP, -STEP, ph / STANCE) if ph < STANCE else lerp(-STEP, STEP, w); lift = .46 * math.sin(math.pi * w)
        out = np.array([0, float(sgn), 0]); spread = (-.42, .02, .50)[k % 3]
        foot = np.array([(ls - .5) * L * .97 + spread + stride, sgn * (1.50 + .06 * (k % 3) - .10 * lift), lift])
        knee = lerp(a0, foot, .5) * [1, 1, 0] + out * .24 + np.array([.12 * spread, 0, a0[2] + .60 + .45 * lift])
        return a0, knee, foot

KINDS = [('body', 0, None), ('legs', 1, None), ('teeth', 1, None), ('sacs', 2, None), ('veins', 3, (.085, .0045, .008)), ('eyes', 4, (.004, .003, .003))]   # 부품, 재질 번호, 정점 색이 없을 때의 색
