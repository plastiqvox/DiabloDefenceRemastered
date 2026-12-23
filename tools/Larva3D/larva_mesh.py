"""부패 기생체와 알의 자세를 모두 구워 rot_larva.mesh 하나로 묶는다.
blender -b --factory-startup --python-exit-code 1 -P tools/Larva3D/larva_mesh.py -- <출력 .mesh 절대 경로> [미리보기 폴더]
걷기는 larva_body.Larva 를 위상마다 새로 짓고, 나머지 동작은 위상 0 의 몸을 등뼈를 따라 휘어 만든다. 그래서 어느 자세끼리도 섞을 수 있다."""
import gzip, math, os, struct, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from larva_body import *

args = sys.argv[sys.argv.index('--') + 1:]
OUT, PREVIEW = args[0], args[1] if len(args) > 1 else None
WALK = 32
SPAN = 4.                                    # 자리를 16비트로 적을 때 1 에 해당하는 길이

def keys(t, *ks):
    """(시각, 값) 사이를 부드럽게 잇는다."""
    if t <= ks[0][0]: return ks[0][1]
    for (a, u), (b, v) in zip(ks, ks[1:]):
        if t <= b: return u + (v - u) * float(smooth(a, b, t))
    return ks[-1][1]
def turn_z(a): c, s = np.cos(a), np.sin(a); o, i = np.zeros_like(c), np.ones_like(c); return np.stack([np.stack([c, -s, o], -1), np.stack([s, c, o], -1), np.stack([o, o, i], -1)], -2)
def turn_y(a): c, s = np.cos(a), np.sin(a); o, i = np.zeros_like(c), np.ones_like(c); return np.stack([np.stack([c, o, -s], -1), np.stack([o, i, o], -1), np.stack([s, o, c], -1)], -2)   # 양수면 앞이 들린다

BASE = Larva(0.)
SS = np.linspace(0, 1, 401)
BP = BASE.path(SS); BD = np.gradient(BP, SS, axis=0)
at_s = lambda table, s: np.stack([np.interp(s, SS, table[..., k]) for k in range(table.shape[-1])], -1)

def bend(*, yaw=None, pitch=None, stretch=None, girth=None, pin=.5, shift=(0, 0, 0), open=0., sacs=None, legs=None, roll=0., lift=0., flat=1., scale=1., center=0., ground=0.):
    """위상 0 의 몸을 휜다. yaw·pitch·stretch·girth 는 등뼈 자리의 함수다. 다리는 legs(k) 가 (오므린 정도, 발, 무릎)을 준다. 발·무릎은 뿌리에서 잰 (바깥, 위, 앞)이다."""
    zero = np.zeros_like(SS)
    R = turn_z(zero if yaw is None else yaw(SS)) @ turn_y(zero if pitch is None else pitch(SS))
    d = np.einsum('nij,nj->ni', R, BD) * (1 + (zero if stretch is None else stretch(SS)))[:, None]
    p = np.concatenate([np.zeros((1, 3)), np.cumsum((d[1:] + d[:-1]) / 2, 0) * (SS[1] - SS[0])])
    p += at_s(BP, pin) - at_s(p, pin) + np.array(shift, float)
    if center: p[:, :2] -= center * p[:, :2].mean(0)
    g = np.ones_like(SS) if girth is None else girth(SS)
    RT = R.reshape(-1, 9)
    def move(v, s, sac=None):
        s = np.asarray(s, float); c, t = at_s(BP, s), unit(at_s(BD, s)); r = v - c; along = (r * t).sum(-1, keepdims=True) * t; across = r - along
        k = np.interp(s, SS, g) * (1 + .52 * open * smooth(.80, 1., s))
        if sac is not None and sacs is not None:
            on = sac >= 0; e = np.maximum(sac, 0); m = BASE.egg_at[e] - c; ma = (m * t).sum(-1, keepdims=True) * t
            mine = ma + (m - ma) * k[:, None] + (v - BASE.egg_at[e]) * sacs[e][:, None]
            q = np.where(on[:, None], mine, along + across * k[:, None])
        else: q = along + across * k[:, None]
        return at_s(p, s) + np.einsum('nij,nj->ni', at_s(RT, s).reshape(-1, 3, 3), q)
    out = {name: move(BASE.parts[name].v, BASE.parts[name].s, BASE.parts[name].sac) for name in ('body', 'teeth', 'sacs', 'veins', 'eyes')}
    tubes = Tubes(12, 5.6)
    for k, (ls, sgn) in enumerate(SOCKETS):
        a, knee, foot = BASE.stance(0., k); a2 = move(a[None], np.array([ls]))[0]; q, tf, tk = (0., None, None) if legs is None else legs(k)
        o, u = np.array([0, float(sgn), 0]), np.array([0, 0, 1.]); knee = knee + (a2 - a) * .5
        if q:
            Rs = at_s(RT, np.array([ls])).reshape(3, 3); t0, s0, u0 = (x[0] for x in BASE.frame(np.array([ls]))); t2, o2, u2 = Rs @ t0, Rs @ s0 * sgn, Rs @ u0; w = lambda c: a2 + o2 * c[0] + u2 * c[1] + t2 * c[2]
            foot = lerp(foot, w(tf), q); knee = lerp(knee, w(tk), q); o, u = unit(lerp(o, o2, q)), unit(lerp(u, u2, q))
        leg(tubes, k, ls, sgn, a2, knee, foot, o, u)
    out['legs'] = tubes.part().v
    V = np.concatenate([out[name] for name, *_ in KINDS])
    if roll:
        c, s, zc = math.cos(roll), math.sin(roll), .62; y, z = V[:, 1].copy(), V[:, 2] - zc; V[:, 1], V[:, 2] = c * y - s * z, s * y + c * z + zc
        n = len(out['body']); V[:, 2] -= ground * np.percentile(V[:n, 2], 3)      # 누운 등이 바닥에 닿게 내린다
    V[:, 2] = V[:, 2] * flat + lift
    return V * scale

# ── 동작 ──────────────────────────────────────────────
def attack(t):
    """뒤로 움츠렸다가 목을 늘여 물고, 문 채로 고개를 턴다. 무는 순간은 .583."""
    neck = keys(t, (0, 0), (.38, .66), (.56, -.16), (.80, -.10), (1, 0)); head = keys(t, (0, 0), (.38, .40), (.56, -.52), (.80, -.30), (1, 0))
    reach = keys(t, (0, 0), (.38, -.20), (.57, .46), (.76, .34), (1, 0)); slide = keys(t, (0, 0), (.38, -.30), (.57, .46), (.78, .34), (1, 0))
    shake = .30 * math.sin((t - .60) / .30 * math.tau * 1.5) * keys(t, (.60, 0), (.66, 1), (.80, .7), (.92, 0))
    jaw = keys(t, (0, 0), (.36, .40), (.53, .80), (.62, -.42), (.80, -.25), (1, 0)); tense = keys(t, (0, 0), (.38, 1), (.57, 0), (1, 0))
    return bend(yaw=lambda s: shake * smooth(.55, 1, s), pitch=lambda s: neck * smooth(.28, .66, s) + head * smooth(.72, .98, s), stretch=lambda s: reach * smooth(.35, .85, s),
                girth=lambda s: 1 + .12 * tense * np.exp(-((s - .45) / .2) ** 2) - .10 * max(0, reach) * smooth(.4, .8, s), pin=.24, shift=(slide, 0, 0), open=jaw)
def spit(t):
    """앞몸을 치켜들고 배에서 목으로 담즙을 밀어 올려 내뿜는다. 내뿜는 순간은 .583."""
    neck = keys(t, (0, 0), (.42, 1.12), (.52, 1.05), (.61, .36), (.74, .44), (1, 0)); head = keys(t, (0, 0), (.42, -.30), (.52, -.05), (.61, -.62), (.74, -.48), (1, 0))
    wave, bulge = keys(t, (.10, .12), (.57, .97)), keys(t, (.06, 0), (.20, .34), (.48, .48), (.60, .10), (.66, 0)); spent = keys(t, (.45, 0), (.62, 1), (1, 0))
    jaw = keys(t, (0, 0), (.34, -.30), (.50, -.34), (.585, 1.0), (.74, .62), (1, 0)); reach = keys(t, (.50, 0), (.60, .26), (1, 0)); back = keys(t, (0, 0), (.44, -.34), (.60, .16), (1, 0))
    def legs(k):
        if k % 3 != 2: return 0., None, None
        q = keys(t, (.08, 0), (.36, .92), (.56, .80), (.80, 0)); wave = .10 * math.sin(t * 40 + k)
        return q, (1.02, -.05 + wave, .62), (.62, .52, .16)
    return bend(pitch=lambda s: neck * smooth(.22, .60, s) + head * smooth(.66, .96, s), stretch=lambda s: reach * smooth(.5, .9, s), pin=.18, shift=(back, 0, -.05 * bulge),
                girth=lambda s: 1 + bulge * np.exp(-((s - wave) / .12) ** 2) - .13 * spent * np.exp(-((s - .42) / .26) ** 2) + .08 * bulge * np.exp(-((s - .3) / .2) ** 2), open=jaw, legs=legs)
_burst = np.random.default_rng(5).uniform(.14, .46, len(EGGS)); _limp = np.random.default_rng(6).uniform(.30, .46, len(EGGS))
def death(t):
    """경련하며 솟구치고, 물집이 차례로 터지며 뒤집혀 다리를 오므린다."""
    arch = keys(t, (0, 0), (.12, .85), (.34, -.25), (.62, -.52), (1, -.60)); tail = keys(t, (0, 0), (.12, -.45), (.40, .30), (1, .46)); side = keys(t, (.05, 0), (.20, -.35), (.55, .75), (1, .92))
    sacs = np.array([keys(t, (0, 1), (b - .02, 1.24), (b + .05, w)) for b, w in zip(_burst, _limp)])
    limp = keys(t, (0, 0), (.12, -.7), (.36, .3), (1, 1))
    def legs(k):
        q = keys(t, (.06, 0), (.18, 1)); fold = keys(t, (.24, 0), (.60 + .05 * k, 1)); kick = (1 - fold) * .34 * math.sin(t * 38 + k * 2.1) + .07 * math.sin(t * 52 + k) * keys(t, (.6, 1), (.95, 0))
        return q, (lerp(1.25, .02 + .05 * k, fold), lerp(-.30, -1.12 - .05 * (k % 3), fold) + kick, lerp(.30 * (k % 3 - 1), .16, fold)), (lerp(.72, .98, fold), lerp(.45, -.72, fold) + .5 * kick, .16 * (k % 3 - 1))
    return bend(yaw=lambda s: side * (s - .45) * 1.5, pitch=lambda s: arch * smooth(.40, .95, s) + tail * (1 - smooth(.05, .5, s)), girth=lambda s: 1 - .17 * limp * (1 - .4 * smooth(.8, 1, s)),
                pin=.45, open=keys(t, (0, 0), (.12, .85), (.5, .35), (1, .42)), sacs=sacs, legs=legs, roll=keys(t, (.08, 0), (.44, 2.86), (.56, 2.52), (.70, 2.62)), ground=keys(t, (.08, 0), (.40, 1)),
                lift=keys(t, (.02, 0), (.17, .62), (.36, 0), (.45, .10), (.54, 0)), flat=keys(t, (.40, 1), (1, .84)))
def hatch(t):
    """막 속에 말려 있던 몸이 머리부터 펴지며 솟아 나오고, 점액을 털고 다리로 선다."""
    curl = lambda s: 5.3 * (1 - smooth(0, 1, np.clip(1.75 * t - .10 - .55 * (1 - s), 0, 1)))
    kap = curl(SS); yaw = np.concatenate([[0], np.cumsum((kap[1:] + kap[:-1]) / 2) * (SS[1] - SS[0])]); yaw -= np.interp(.5, SS, yaw)
    shake = .34 * math.sin((t - .55) * 44) * keys(t, (.55, 0), (.66, 1), (.80, .7), (.94, 0)); rise = keys(t, (.05, 0), (.36, 1.05), (.56, .70), (.86, 0)); nod = keys(t, (.10, 0), (.40, -.42), (.80, 0))
    def legs(k):
        a = .40 + .13 * (2 - k % 3); q = 1 - keys(t, (a, 0), (a + .26, 1)); out = keys(t, (a - .16, 0), (a + .06, 1))
        return q, (lerp(.10, .95, out), lerp(-.52, -.10, out), .12), (lerp(.40, .62, out), lerp(-.06, .42, out), .05)
    small = keys(t, (0, 0), (.80, 1))
    return bend(yaw=lambda s: np.interp(s, SS, yaw) + shake * (s - .3), pitch=lambda s: rise * smooth(.42, .82, s) + nod * smooth(.80, 1, s), girth=lambda s: np.full_like(s, lerp(.80, 1., small)), pin=.5,
                open=keys(t, (0, -.45), (.28, -.30), (.46, .75), (.70, .30), (1, 0)), sacs=np.full(len(EGGS), lerp(.62, 1., small)), legs=legs, center=1 - float(smooth(.35, .95, t)), scale=lerp(.68, 1., small), lift=keys(t, (0, .10), (.6, 0)))

CLIPS = [('walk', WALK, None), ('attack', 14, attack), ('spit', 15, spit), ('death', 16, death), ('hatch', 16, hatch)]

# ── 알 ───────────────────────────────────────────────
EN, EM, ROOTS = 32, 52, 14                   # 앞뒤 고리, 둘레 칸(위쪽 솔기에서 끊긴다), 바닥에 들러붙는 점액 줄기
def egg(kind, t=0.):
    """kind: fly 날아가는 알, squash 막 떨어진 알, rest 앉은 알, open 갈라지는 막(t 0~1)."""
    rng = np.random.default_rng(11); th = np.linspace(.02, math.pi - .02, EN); ph = np.linspace(-math.pi, math.pi, EM); T, F = np.meshgrid(th, ph, indexing='ij')
    split = 0. if kind != 'open' else keys(t, (0, .04), (.30, .34), (.62, .74), (1, .80)); fall = 0. if kind != 'open' else keys(t, (.18, 0), (.60, .66), (1, 1)); squash = {'fly': -.10, 'squash': .34}.get(kind, .06)
    d = np.stack([np.cos(T), np.sin(T) * np.sin(F), -np.sin(T) * np.cos(F)], -1)      # F 0 은 바닥, ±π 는 위쪽 솔기
    lump = .13 * fbm(d * 1.7 + 9, 3) + .030 * fbm(d * 5 + 31, 3); cord = np.exp(-(fbm(d * 1.35 + 50, 3) / .060) ** 2)
    ragged = .30 * fbm(np.stack([T * 5, np.sign(F), 0 * T], -1) + 3, 3) + .12 * np.sin(T * 9 + np.sign(F))
    gap = split * np.clip(np.sin(np.clip((T - .30) / 2.3, 0, 1) * math.pi) ** .6 + ragged * .5, 0, 1.2) * (np.abs(F) / math.pi) ** 1.6
    G = F * (1 - .62 * gap); r = 1 + lump + .045 * cord + .22 * gap * (np.abs(F) / math.pi) ** 4                       # 갈라진 가장자리는 밖으로 말린다
    crumple = fall * (.20 * fbm(d * 3.2 + 80, 3) + .10 * np.sin(F * 7 + 4 * fbm(d * 2, 2)))
    x = np.cos(T) * r * (1.04 + .16 * squash + .26 * fall); y = np.sin(T) * np.sin(G) * r * (.94 + .16 * squash + .40 * fall); z = -np.sin(T) * np.cos(G) * r
    h = lerp(.98, .30, fall) * (1 - .72 * squash); z = z * h * (1 + crumple) + h * .80; z = np.where(z < .05, .05 + (z - .05) * .12, z) if kind != 'fly' else z + .05
    P = np.stack([x + .10 * crumple, y * (1 + .4 * crumple), z], -1)
    amber, dark, blood, seam = np.array([.46, .30, .085]), np.array([.20, .17, .05]), np.array([.17, .012, .016]), np.array([.30, .040, .028])
    C = mix(np.broadcast_to(amber, P.shape).copy(), dark, np.clip(.45 + 1.4 * fbm(d * 2.4 + 14, 4), 0, .85)); C = mix(C, blood, .80 * cord); C = mix(C, seam, np.exp(-((math.pi - np.abs(F)) / .30) ** 2) * .85); C = mix(C, [.045, .034, .015], smooth(.35, -.75, d[..., 2]) * .55)
    skin = Part(P.reshape(-1, 3), grid(EN, EM, False), C.reshape(-1, 3), None, np.concatenate([d * .055, np.zeros(d.shape[:2] + (1,))], -1).reshape(-1, 4), np.zeros(EN * EM), None)
    roots = Tubes(1, 1); grown = {'fly': .05, 'squash': .7}.get(kind, 1.)
    for i in range(ROOTS):
        a = TAU * (i + rng.uniform(-.48, .48)) / ROOTS; ln = rng.choice([.16, .34, .62, .95]) * rng.uniform(.8, 1.2) * grown; b = a + rng.uniform(-1.1, 1.1); fat = rng.uniform(.045, .10); o, o2 = np.array([math.cos(a), math.sin(a), 0]), np.array([math.cos(b), math.sin(b), 0]); w = 1 + .22 * fall
        q = bez([o * .84 * w + [0, 0, .30 * (1 - .7 * fall)], o * 1.00 * w + [0, 0, .10], o * (.98 + ln * .5) * w + [0, 0, .0], o * .98 * w + o2 * ln + [0, 0, .01]], 9); v = np.linspace(0, 1, 9); q[:, :2] += (np.sin(v * 9 + i) * .05 * v)[:, None] * np.array([-o[1], o[0]])
        roots.add(q, (fat * (1 - v) ** .7 + .012 + .022 * np.exp(-((v - .72) / .12) ** 2)) * (.3 + .7 * grown), mix(np.broadcast_to(np.array([.155, .045, .030]), (9, 3)).copy(), [.24, .17, .05], v), 6)
    return {'shell': skin, 'roots': roots.part()}
EGG_KINDS = [('shell', 5, None), ('roots', 6, None)]
EGG_CLIPS = [('fly', [('fly', 0)]), ('squash', [('squash', 0)]), ('rest', [('rest', 0)]), ('open', [('open', i / 11) for i in range(12)])]

# ── 묶기 ──────────────────────────────────────────────
def tris(parts, kinds):
    F, base = [], 0
    for name, *_ in kinds: f = parts[name].f + base; F.append(np.concatenate([f[:, [0, 1, 2]], f[:, [0, 2, 3]]])); base += len(parts[name].v)
    return np.concatenate(F)
def normals(V, F):
    fn = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]); N = np.zeros_like(V)
    for k in range(3): np.add.at(N, F[:, k], fn)
    return unit(N)
def occlusion(V, N, F):
    """서로 가려 어두워지는 정도. 자세가 바뀌어도 거의 같으므로 선 자세에서 한 번만 잰다."""
    from mathutils.bvhtree import BVHTree
    from mathutils import Vector
    tree = BVHTree.FromPolygons(V.tolist(), F.tolist()); g = unit(np.random.default_rng(1).normal(size=(26, 3))); AO = np.zeros(len(V))
    for i in range(len(V)):
        n = Vector(N[i]); o = Vector(V[i]) + n * .02; hit = tot = 0.
        for d in g:
            d = Vector(d); w = d.dot(n)
            if w < 0: d = -d; w = -w
            tot += w
            if d.z < 0 and o.z / -d.z < 1.4: hit += w * .8; continue
            h = tree.ray_cast(o, d, 1.4)
            if h[0] is not None: hit += w * (1 - h[3] / 1.4)
        AO[i] = 1 - hit / tot
    return AO
def pack(name, parts, kinds, clips, poses, rest):
    """정점 수·색인 수·동작별 자세 수, 색인, 고정 정점(색 제곱근+가림, 부풀기, 재질), 자세. 자세는 앞 자세와의 차이를 성분별로 모아 적어 잘 눌린다."""
    F = tris(parts, kinds); n = len(poses[0]); sign = np.ones((n, 1)); base = 0
    for part, *_ in kinds:                       # 면이 안쪽을 보게 감긴 부품은 법선을 뒤집는다
        k = len(parts[part].v); f = F[(F[:, 0] >= base) & (F[:, 0] < base + k)]; c = poses[rest][f].mean((0, 1)); a, b, d = (poses[rest][f[:, i]] - c for i in range(3))
        if np.einsum('ij,ij->i', a, np.cross(b, d)).sum() < 0: sign[base:base + k] = -1
        base += k
    norm = [normals(v, F) * sign for v in poses]; AO = occlusion(poses[rest], norm[rest] * sign, F)
    C = np.concatenate([np.broadcast_to(np.asarray(tint), (len(parts[p].v), 3)) if parts[p].c is None else parts[p].c for p, _, tint in kinds])
    kind = np.concatenate([np.stack([np.full(len(parts[p].v), k), np.clip(parts[p].wet, 0, 1)], -1) for p, k, _ in kinds]).astype('<f2'); swell = np.concatenate([parts[p].w for p, *_ in kinds]).astype('<f2')
    u8 = lambda x: np.clip(np.round(x * 255), 0, 255).astype(np.uint8)
    fixed = np.concatenate([u8(np.sqrt(np.clip(C, 0, 1))), u8(AO)[:, None], swell.view(np.uint8).reshape(n, 8), kind.view(np.uint8).reshape(n, 4)], 1)
    grid16 = np.stack([np.concatenate([np.round(np.clip(v / SPAN, -1, 1) * 32767), np.round(m * 32767)], 1) for v, m in zip(poses, norm)]).astype(np.int32)      # 자세, 정점, 성분
    delta = (np.diff(grid16, axis=0, prepend=0) & 0xFFFF).astype('<u2').transpose(0, 2, 1).copy(); planes = delta.view(np.uint8).reshape(len(poses), 6, n, 2).transpose(0, 1, 3, 2)
    print(f'{name}: {n} vertices, {len(F)} triangles, {len(poses)} poses, reach {np.abs(np.stack(poses)).max():.2f}, kinds {[k for k, *_ in kinds]}')
    assert np.abs(np.stack(poses)).max() < SPAN and n < 65536
    return struct.pack(f'<4I{len(clips)}I', n, F.size, len(poses), len(clips), *clips) + F.astype('<u2').tobytes() + fixed.tobytes() + planes.tobytes()

if __name__ == '__main__':
    poses = []
    for i in range(WALK): o = Larva(i / WALK); poses.append(np.concatenate([o.parts[k].v for k, *_ in KINDS]))
    for _, count, act in CLIPS[1:]: poses += [act(i / (count - 1)) for i in range(count)]
    eggs = [egg(*q) for _, qs in EGG_CLIPS for q in qs]; shells = [np.concatenate([e[k].v for k, *_ in EGG_KINDS]) for e in eggs]
    raw = b'LRV2' + struct.pack('<f', SPAN) + pack('larva', BASE.parts, KINDS, [c for _, c, _ in CLIPS], poses, 0) + pack('egg', eggs[2], EGG_KINDS, [len(q) for _, q in EGG_CLIPS], shells, 2)
    data = gzip.compress(raw, 9, mtime=0); os.makedirs(os.path.dirname(OUT), exist_ok=True); open(OUT, 'wb').write(data); print(len(raw) >> 10, 'KB ->', len(data) >> 10, 'KB')
    if PREVIEW:
        os.makedirs(PREVIEW, exist_ok=True); col = lambda parts, kinds: np.concatenate([np.broadcast_to(np.asarray(t), (len(parts[p].v), 3)) if parts[p].c is None else parts[p].c for p, _, t in kinds])
        np.savez(os.path.join(PREVIEW, 'poses.npz'), poses=np.stack(poses), F=tris(BASE.parts, KINDS), C=col(BASE.parts, KINDS), eggs=np.stack(shells), EF=tris(eggs[2], EGG_KINDS), EC=col(eggs[2], EGG_KINDS))
