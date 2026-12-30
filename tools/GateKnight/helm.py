"""문이 된 기사의 벗겨진 투구를 빚는다(2026-12-29). 몸에 붙은 투구 조각은 목 위에 얹혀 있을 때만 투구로 읽혀서, 떨어져 나간 뒤로는 이 모형을 그린다.

    python helm.py <gate_knight_helm.mesh>

원점은 투구 한가운데이고 앞이 -y, 위가 +z 다. 단위와 꼭짓점의 짜임은 팔(arm.py)과 같으며 뼈는 하나다.
"""
import gzip, struct, sys
import numpy as np
from arm import dent, noise, shade, smin, smooth, surface

RIM, TIP = -.62, 1.22                    # 목 테두리와 정수리의 높이


def girth(z):
    """높이마다 머리통의 반지름. 정수리로 갈수록 뾰족하다."""
    u = np.clip((z + .30) / (TIP + .30), 0, 1.2)
    return .70 * (1 - u ** 1.9) + .05 * smooth(-.35, RIM, z)


def shell(p, grow):
    """투구의 겉(grow 만큼 부풀린다)."""
    x, y, z = p[:, 0], p[:, 1], p[:, 2]
    back = y - .16 * np.clip(z, 0, 2)
    skull = (np.hypot(x, back / 1.16) - girth(z)) * .80
    # 새 부리처럼 앞으로 뻗은 얼굴 가리개
    a, b = np.array([0, -.30, -.08]), np.array([0, -1.32, -.34])
    q, ab = p - a, b - a
    t = np.clip(q @ ab / (ab @ ab), 0, 1)
    c = q - t[:, None] * ab
    snout = np.sqrt((c[:, 0] * 1.08) ** 2 + c[:, 1] ** 2 + (c[:, 2] * .98) ** 2) - (.60 - .50 * t)
    return smin(skull, snout, .16) - grow


def field(p):
    x, y, z = p[:, 0], p[:, 1], p[:, 2]
    side = np.abs(x)
    # 얼굴 가리개는 머리통 위에 덧대어 한 겹 두껍다
    lid = np.maximum(z - .46 - .25 * y, y + .02 + .25 * z)
    out = shell(p, 0)
    out = np.minimum(out, np.maximum(shell(p, .055), lid))
    ridge = smooth(.075, .0, side) * (y < .5)
    out = out - .050 * ridge
    d = np.maximum(out, -shell(p, -.075))
    d = np.maximum(d, RIM - z)
    # 눈구멍과 숨구멍
    slit = np.maximum(np.maximum(np.abs(z - .17 - .12 * side) - .068, y + .18), np.maximum(.045 - side, side - .60))
    d = np.maximum(d, -slit)
    for i in range(4):
        for j in range(2):
            c = np.hypot(y + .62 + .15 * i, z + .20 + .15 * j + .05 * i) - .036
            d = np.maximum(d, -np.maximum(c, .05 - side))
    # 눈구멍 둘레의 도드라진 테두리
    lip = np.abs(np.maximum(np.abs(z - .17 - .12 * side) - .125, side - .64)) - .022
    d = np.minimum(d, np.maximum(np.maximum(lip, shell(p, .095)), np.maximum(-shell(p, .02), y + .20)))
    # 가리개의 돌쩌귀
    d = np.minimum(d, np.maximum(np.hypot(y - .06, z - .14) - .15, np.abs(side - .70) - .10))
    d = smin(d, np.sqrt((side - .80) ** 2 + (y - .06) ** 2 + (z - .14) ** 2) - .07, .02)
    # 말린 목 테두리와 못
    around = np.arctan2(x, y / 1.16)
    d = smin(d, np.hypot(shell(p, .03), z - RIM) - .060, .03)
    k = 6.28318 / 18
    near = (around + k / 2) % k - k / 2
    d = np.minimum(d, np.sqrt((near * .72) ** 2 + (z - RIM - .15) ** 2 + (shell(p, .015) * 1.1) ** 2) - .042)
    # 찌그러진 자국
    d = d + .045 * np.exp(-((x - .42) ** 2 + (y - .20) ** 2 + (z - .62) ** 2) / .05)
    d = d + .016 * (noise(p * 5, 51) - .5) + .008 * (noise(p * 17, 52) - .5)
    return np.minimum(d, mail(p)).astype(np.float32)


def mail(p):
    """목을 덮던 사슬 드리개. 찢어진 채 테두리에 매달려 땅에 퍼진다."""
    x, y, z = p[:, 0], p[:, 1], p[:, 2]
    a = np.arctan2(x, y)
    fall = np.clip((RIM - z) / .55, 0, 1)
    r = np.hypot(x, y / 1.10) - (.70 + .42 * fall ** 1.5 + .05 * fall * np.sin(a * 7 + 1) + .03 * fall * np.sin(a * 13))
    d = np.abs(r * .8) - .040
    hem = RIM - .50 + .20 * noise(np.stack([np.cos(a) * 2.4, np.sin(a) * 2.4, a * 0], 1), 53) + .10 * noise(np.stack([np.cos(a) * 7, np.sin(a) * 7, a * 0], 1), 54)
    d = np.maximum(d, np.maximum(z - RIM, hem - z))
    return d - .020 * np.sin(a * 34) * np.sin(z * 44)


def color(v, n, ao, pit):
    m = .6 * noise(v * 2.6, 61) + .4 * noise(v * 8, 62)
    steel, dull, red = (np.array(c) for c in ((.60, .58, .55), (.36, .34, .32), (.34, .20, .12)))
    c = dull + (steel - dull) * smooth(.30, .62, m)[:, None]
    eaten = smooth(.56, .74, .6 * noise(v * 3.4, 63) + .4 * noise(v * 13, 64))
    c = c + (red - c) * (.8 * eaten)[:, None]
    c = c * (1 + .7 * np.clip(-pit * 2.0, 0, 1) - .5 * np.clip(pit * 2, 0, 1))[:, None]
    metal = np.clip(.85 - .55 * eaten, .3, 1)
    links = v[:, 2] < RIM - .05
    c[links] *= .55
    # 속은 빛이 닿지 않는다
    hollow = smooth(-.02, -.06, shell(v, 0)) * (v[:, 2] > RIM - .02)
    return c * (1 - .93 * hollow)[:, None] * (.45 + .55 * ao)[:, None], metal * (1 - .6 * hollow), ao * (1 - .9 * hollow)


def main(path):
    v, n, t = surface(field, (-1.35, -1.55, -1.25), (1.35, 1.40, 1.36), .030)
    ao, pit = shade(field, v, n), dent(field, v, n)
    c, metal, ao = color(v, n, ao, pit)
    row = np.zeros(len(v), np.dtype([('at', '<3f4'), ('n', 'u1', 4), ('c', 'u1', 4), ('b', 'u1', 4), ('w', 'u1', 4)]))
    row['at'] = v
    row['n'][:, :3] = np.round((n * .5 + .5) * 255)
    row['n'][:, 3] = np.round(np.clip(metal, 0, 1) * 255)
    row['c'] = np.round(np.clip(np.concatenate([c, ao[:, None]], 1), 0, 1) * 255)
    row['w'][:, 0] = 255
    with gzip.open(path, 'wb', 9) as o:
        o.write(struct.pack('<3i', 0x4D4C484B, len(row), t.size))
        o.write(row.tobytes() + t.astype('<u4').tobytes())
    print('점', len(row), '면', len(t))


if __name__ == '__main__':
    main(sys.argv[1])
