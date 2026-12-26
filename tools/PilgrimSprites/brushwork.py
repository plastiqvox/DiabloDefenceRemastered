"""구운 칸을 우리 원화의 붓질로 칠한다: python brushwork.py <차림> <작업 폴더> <방향,…> <동작:장-장+…> [--key 0,1,…] [--threads 1] [--keep]

--key 를 주면 열쇠 장만 차례로 칠하고, 물려줄 색을 key_<번호>_<방향>.npz 로 남긴다.
아니면 적힌 장이 구워지기를 기다려 칠하고, 구운 자료는 지운다(--keep 이면 남긴다). 이미 칠한 장은 건너뛴다.
결과는 <작업>/<차림>/s/<동작><장>_<방향>.png(3배, 알파를 곱하지 않은 색)와 칸 안의 자리를 적은 .json 이다.
"""
import json
import os
import subprocess
import sys
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import keyframes
import rig
from image import CLASS, LUMA, background, box, rank, read, read_f32, read_layers, shift, soft, soft_in, write, write_f32

PAD = 48                                # 붓질과 불빛이 번질 여백. 줄이는 배(SHRINK)의 배수
SHRINK = 4                              # 12배로 구워 3배로 줄인다
AROUND = ((0, 1), (1, 0), (0, -1), (-1, 0))
cls_of = lambda *names: [CLASS[n] for n in names]


def srgb(x):
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.maximum(x, 1e-9) ** (1 / 2.4) - 0.055)


class Brush:
    """붓질 도구. 한 번 띄워 두고 파일 이름을 보내면 칠이 끝날 때마다 ok 를 돌려준다."""
    def __init__(self, work, threads):
        exe = os.path.join(work, 'brush/bin/brush/release', 'brush' + ('.exe' if os.name == 'nt' else ''))
        self.p = subprocess.Popen([exe, os.path.join(work, 'atlas.f32'), str(threads)], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)

    def __call__(self, path, want, given):
        """want = 칸마다 (밝기순위, 재질, 결, 가장자리), given = 물려받은 색과 있음(0·1). → 색"""
        files = [path + '_t.f32', path + '_o.f32']
        write_f32(files[0], want)
        if given is not None:
            files.append(path + '_k.f32')
            write_f32(files[2], given)
        self.p.stdin.write('|'.join(files) + '\n')
        self.p.stdin.flush()
        if self.p.stdout.readline().strip() != 'ok':
            raise RuntimeError('붓질 도구가 멈췄다: ' + path)
        o = read_f32(files[1])
        for f in files:
            os.remove(f)
        return o


def ember(name):
    """등불 유리가 밝은 정도. 쓰러질 때 손끝의 촛불과 함께 꺼진다. 보이는 불꽃으로 켜고 끄면 유리가 장마다 깜박인다."""
    if not name.startswith('die'):
        return 1.0
    k = float(np.clip((int(name[3:5]) * rig.STEP['die'] - 0.28) / 0.46, 0, 1))
    return 1 - k * k * (3 - 2 * k)


class Cell:
    """구운 칸 하나."""
    def __init__(self, path):
        pad = lambda a: np.pad(a, [(PAD, PAD), (PAD, PAD)] + [(0, 0)] * (a.ndim - 2))
        with open(path + '.json') as f:
            j = json.load(f)
        b = pad(read(path + '_b.exr'))
        self.layers = d = {k: pad(v[..., :3]) for k, v in read_layers(path + '_d.exr').items() if k != 'Combined'}
        self.org = j['box'][0] - PAD, j['box'][2] - PAD
        self.ember = ember(os.path.basename(path))
        self.R, self.t, self.keys = np.array(j['R']), np.array(j['t']), j['keys']
        self.alpha = np.clip(b[..., 3], 0, 1)
        self.cls = np.round(d['id'][..., 0]).astype(int)
        self.solid = self.cls > 0
        self.part = np.where(self.solid, np.round(d['id'][..., 1]), 0).astype(int)
        self.edge = np.where(self.solid, d['id'][..., 2], 9)
        self.lit = srgb(np.clip((b[..., :3] @ LUMA) / np.maximum(self.alpha, 1e-3), 0, 4))
        self.stain = np.clip(d['mul'] * 2, 0, 2)
        self.nor = d['nor'] / (np.linalg.norm(d['nor'], axis=2, keepdims=True) + 1e-6)

    def on_key(self, i):
        """i 번째로 물려받는 열쇠 장에서 같은 몸 자리가 놓였던 픽셀(가로, 세로, 깊이)."""
        return self.layers[f'k{i}'] @ self.R + self.t


def wanted(c):
    """붓질 도구에 줄 그림. 불꽃과 등불 유리는 칠하지 않는다."""
    f = c.layers['flow']
    th = np.arctan2(-f[..., 1], f[..., 0])
    grain = 0.5 * np.arctan2(soft(np.sin(2 * th) * c.solid, 4), soft(np.cos(2 * th) * c.solid, 4))
    kind = np.where(np.isin(c.cls, cls_of('flame', 'glass')), 0, c.cls)
    g = (c.lit * np.clip(c.stain @ LUMA, 0.15, 1.3) ** 0.8).astype(np.float32)
    want = np.zeros(c.cls.shape + (4,), np.float32)
    for v in np.unique(kind):
        if v:
            m = kind == v
            want[..., 0][m] = rank(soft_in(g, m, 2), m)[m]
    want[..., 1], want[..., 2], want[..., 3] = kind, grain, np.clip(c.edge, 0, 9)
    return want


_keys = {}


def inherit(c, folder, d, before):
    """열쇠 장의 색을 몸 자리로 옮겨 온다. before = 이 번호보다 앞선 열쇠만 쓴다."""
    given = np.zeros(c.cls.shape + (4,), np.float32)
    for i, k in enumerate(c.keys):
        if k >= before:
            continue
        if (k, d) not in _keys:
            z = np.load(f'{folder}/key_{k}_{d}.npz')
            _keys[k, d] = {n: z[n] for n in z.files}
        z = _keys[k, d]
        oy, ox = z['org']
        h, w = z['part'].shape
        q = c.on_key(i)
        x, y, depth = (q[..., 0] - 0.5 - ox).astype(np.float32), (q[..., 1] - 0.5 - oy).astype(np.float32), q[..., 2]
        rx, ry = np.clip(np.round(x).astype(int), 0, w - 1), np.clip(np.round(y).astype(int), 0, h - 1)
        ok = c.solid & (x > 1) & (y > 1) & (x < w - 2) & (y < h - 2) & (given[..., 3] < 0.5)
        ok &= (z['part'][ry, rx] == c.part) & z['good'][ry, rx] & (np.abs(z['dep'][ry, rx] - depth) < 0.9)
        # 열쇠 장에서 비스듬히 눌려 있던 자리는 늘이지 않는다
        across = np.hypot(shift(x, 0, -1) - x, shift(y, 0, -1) - y)
        down = np.hypot(shift(x, -1, 0) - x, shift(y, -1, 0) - y)
        ok &= np.maximum(across, down) > 0.35
        x, y = x[ok], y[ok]
        ix, iy = x.astype(int), y.astype(int)
        ux, uy = (x - ix)[:, None], (y - iy)[:, None]
        O = z['O']
        given[ok, :3] = (O[iy, ix] * (1 - ux) + O[iy, ix + 1] * ux) * (1 - uy) + (O[iy + 1, ix] * (1 - ux) + O[iy + 1, ix + 1] * ux) * uy
        given[..., 3][ok] = 1
    return given


# 재질마다 명암을 얹는 세기와 밝기
SHADE = np.full(16, 0.66)
SHADE[cls_of('flesh', 'boil')] = 0.56
TONE = np.ones(16, np.float32)
TONE[cls_of('rag', 'linen', 'skin', 'flesh', 'band', 'rope', 'wax', 'boil', 'metal')] = 0.94, 1.02, 0.86, 1.10, 1.04, 0.95, 0.60, 0.72, 0.68
HUE = np.ones((16, 3), np.float32)       # 붉은 누더기가 보랏빛으로 뜨지 않게 푸른 기를 뺀다
HUE[CLASS['rag']] = 1.05, 0.95, 0.92


def finish(c, o):
    """붓질 위에 형태의 명암, 먹선, 해진 끝, 테두리 빛, 불빛을 얹는다. → 12배 RGBA(알파를 곱하지 않은 색)"""
    o, al, edge, lit, nor = (np.asarray(a).astype(np.float32) for a in (o, c.alpha, c.edge, c.lit, c.nor))
    stain = c.stain.astype(np.float32)
    cls, part = c.cls, c.part
    solid = al > 0.5
    w = solid.astype(np.float32)
    p = o.copy()
    # 형태의 명암: 재질마다 가운데 밝기를 1로 두고 곱한다
    s = np.ones_like(lit)
    for v in np.unique(cls):
        m = cls == v
        if v and m.any():
            s[m] = lit[m] / np.median(lit[m])
    p *= (np.clip(soft_in(s, solid, 1), 0.12, 1.7) ** SHADE[cls])[..., None]
    p *= TONE[cls][..., None] * HUE[cls]
    # 얼룩과 진흙
    k = np.clip(stain, 0.2, 1.5)
    k = k * 0.38 + (k @ LUMA)[..., None] * 0.62
    k = k / np.maximum(k @ LUMA, 0.05)[..., None] * np.clip(k @ LUMA, 0.25, 1.25)[..., None] ** 0.75
    p *= np.where(np.isin(cls, cls_of('rag', 'linen', 'skin', 'band'))[..., None], k, 1)
    # 접힌 골은 먹으로, 마루는 밝게
    b1, b2, b3 = soft_in(lit, solid, 2), soft_in(lit, solid, 5), soft_in(lit, solid, 13)
    d = (b1 - b2) * 2.4 + (b2 - b3) * 0.9
    p *= np.clip(1 + np.minimum(d, 0) * 1.45 + np.maximum(d, 0) * 1.15, 0.38, 1.6)[..., None]
    # 부품이 갈리는 자리의 먹선. 한 부품이 크게 꺾이는 자리는 옅게
    line = np.zeros_like(lit)
    for dy, dx in AROUND:
        q = shift(part, dy, dx)
        both = (part > 0) & (q > 0)
        line = np.maximum(line, ((q != part) & both).astype(np.float32))
        line = np.maximum(line, (((shift(nor, dy, dx) * nor).sum(2) < 0.25) & both).astype(np.float32) * 0.5)
    p *= (1 - 0.42 * np.clip(box(line, 1) * 1.5, 0, 1))[..., None]
    # 젖은 촉수의 번들거림: 빛을 마주 보는 등줄기에 끊긴 줄로
    wet = np.isin(cls, cls_of('flesh'))
    if wet.any():
        up = np.clip(nor @ np.array([-0.38, 0.52, 0.765], np.float32), 0, 1) ** 26
        p += (np.where(wet, up, 0) * np.clip((o @ LUMA) * 3.2 - 0.15, 0.1, 1))[..., None] * np.array([0.62, 0.50, 0.47])
    # 해진 천 끝: 풀린 올이 밝고 바로 안쪽은 어둡다
    cloth = np.isin(cls, cls_of('rag', 'linen'))
    p = np.where((cloth & (edge < 0.36))[..., None], p * 1.30 + np.array([0.085, 0.066, 0.052]), p)
    p *= np.where(cloth & (edge >= 0.36) & (edge < 1.2), 0.70 + 0.30 * np.clip((edge - 0.36) / 0.8, 0, 1), 1)[..., None]
    # 테두리 빛: 오른쪽 위는 차갑게, 왼쪽 위는 따뜻하게
    rim = np.clip((1 - soft(w, 3)) * 2.2, 0, 1) * w
    nx, ny = nor[..., 0], nor[..., 1]
    p += (rim * np.clip(nx * 0.8 + ny * 0.5, 0, 1) ** 1.2)[..., None] * np.array([0.23, 0.27, 0.36]) * 0.75
    p += (rim * np.clip(-nx * 0.7 + ny * 0.5, 0, 1) ** 1.4)[..., None] * np.array([0.36, 0.27, 0.17]) * 0.55
    p *= (0.52 + 0.48 * np.clip((soft(w, 2) - 0.50) / 0.35, 0, 1))[..., None]
    fire, glass = cls == CLASS['flame'], cls == CLASS['glass']
    if fire.any() or (c.ember > 0 and glass.any()):
        p, al = burn(p, al, fire, glass, cls == CLASS['wax'], c.ember)
    p = np.clip(p, 0, 1)
    l = (p @ LUMA)[..., None]
    p = np.clip(l + (p - l) * (1.0 + 0.2 * np.clip((p.max(-1, keepdims=True) - 0.7) / 0.2, 0, 1)), 0, 1)
    p = np.clip(p * np.array([0.985, 0.985, 1.03]) + np.array([0.012, 0.010, 0.014]) * (1 - l), 0, 1)
    return np.concatenate([p, al[..., None]], 2).astype(np.float32)


def burn(p, al, fire, glass, wax, ember):
    """심지는 희고 끝은 주황인 불꽃, 호박빛 등불 유리, 둘레를 비추는 불빛, 옅은 빛무리."""
    F = np.where(fire, 1, glass * ember).astype(np.float32)
    g = np.stack([soft(F, r) for r in (10, 26, 60)], 0)
    glow = np.clip(g[0] * 1.1 + g[1] * 1.5 + g[2] * 1.6, 0, 0.42) * np.clip(0.45 + 0.55 * (p @ LUMA) * 2, 0, 1.2)
    glow = np.where(wax, glow * 0.45, glow)     # 초는 제 불빛에 하얗게 날아가지 않게
    p = p + glow[..., None] * np.array([1.0, 0.50, 0.16]) * 0.85
    low = np.roll(F, -9, 0)
    low[-9:] = 0
    heart = np.clip(soft(F * low, 3) * 1.5, 0, 1)[..., None]
    mid = np.clip(soft(F, 3) * 1.35, 0, 1)[..., None]
    c = np.array([0.93, 0.30, 0.05]) * (1 - mid ** 2) + np.array([1.0, 0.62, 0.16]) * mid ** 2
    c = c * (1 - heart ** 2.2) + np.array([1.0, 0.80, 0.56]) * heart ** 2.2
    p = np.where(fire[..., None], c, p)
    if ember > 0 and glass.any():
        ys = np.where(glass.any(1))[0]
        up = np.clip(1 - np.abs((np.arange(len(p)) - ys.mean()) / max(1, np.ptp(ys))) * 1.7, 0, 1)[:, None]      # 가운데의 불꽃 자리가 밝다
        k = (np.clip(soft(glass.astype(np.float32), 9) * 1.5 - 0.35, 0, 1) * up)[..., None]
        lamp = np.array([0.72, 0.29, 0.05]) * (1 - k) + np.array([1.0, 0.76, 0.32]) * k
        p = np.where(glass[..., None], p * (1 - ember) + lamp * ember, p)
    halo = np.clip(g[0] * 0.55 + g[1] * 0.55, 0, 0.42) * (1 - al)
    p = (p * al[..., None] + np.array([1.0, 0.46, 0.12]) * halo[..., None]) / np.maximum(al + halo, 1e-4)[..., None]
    return p, al + halo


def shrink(big):
    """알파를 곱해 줄인 뒤 조금 또렷하게 하고 다시 나눈다."""
    h, w = big.shape[:2]
    a = big[..., 3:]
    s = np.concatenate([big[..., :3] * a, a], 2).reshape(h // SHRINK, SHRINK, w // SHRINK, SHRINK, 4).mean((1, 3))
    a = s[..., 3:]
    c = s[..., :3] / np.maximum(a, 1e-3)
    blur = soft(s, 1)
    c = np.clip(c + (c - blur[..., :3] / np.maximum(blur[..., 3:], 1e-3)) * 0.12, 0, 1)
    return np.concatenate([np.where(a > 0.02, c, 0), np.where(a > 0.02, a, 0)], 2)


def paint(folder, name, d, brush, key=None):
    """칸 하나를 칠한다. key = 이 장이 몇 번째 열쇠인가. → 물려받은 넓이의 비율"""
    path = f'{folder}/{name}'
    c = Cell(path)
    want = wanted(c)
    given = inherit(c, folder, d, len(keyframes.KEYS) if key is None else key)
    share = float((given[..., 3] > 0.5)[want[..., 1] > 0].mean())
    o = brush(path, want, given if share > 0 else None)
    if key is not None:
        same = c.part > 0
        for s in AROUND:
            same &= shift(c.part, *s) == c.part
        np.savez(f'{folder}/key_{key}_{d}.npz', O=o, part=c.part, dep=c.on_key(c.keys.index(key))[..., 2].astype(np.float32), good=same, org=np.array(c.org))
    out = f'{folder}/s/{name}'
    os.makedirs(folder + '/s', exist_ok=True)
    write(out + '.tmp.png', shrink(finish(c, o)))
    os.replace(out + '.tmp.png', out + '.png')
    with open(out + '.json', 'w') as f:
        json.dump(dict(at=[v // SHRINK for v in c.org], cov=share), f)
    return share


def main(A):
    option = lambda n, other: A[A.index(n) + 1] if n in A else other
    work, faces = A[1], [int(x) for x in A[2].split(',')]
    folder = f'{work}/{A[0]}'
    background()
    brush = Brush(work, option('--threads', 1))
    start = time.time()
    if '--key' in A:
        for d in faces:
            for i in map(int, option('--key', '').split(',')):
                name, f = keyframes.KEYS[i]
                print('열쇠', name, d, f'{paint(folder, f"{name}{f:02d}_{d}", d, brush, i):.2f} {time.time() - start:.1f}s', flush=True)
        return
    for part in A[3].split('+'):
        name, span = part.split(':')
        a, _, b = span.partition('-')
        for d in faces:
            for f in range(int(a), int(b or a) + 1):
                n = f'{name}{f:02d}_{d}'
                if os.path.exists(f'{folder}/s/{n}.json'):
                    continue
                while not os.path.exists(f'{folder}/{n}.json'):
                    time.sleep(0.3)
                print(n, f'{paint(folder, n, d, brush):.2f} {time.time() - start:.1f}s', flush=True)
                if '--keep' not in A:
                    for e in ('_b.exr', '_d.exr', '.json'):
                        os.remove(f'{folder}/{n}{e}')


if __name__ == '__main__':
    main(sys.argv[1:])
