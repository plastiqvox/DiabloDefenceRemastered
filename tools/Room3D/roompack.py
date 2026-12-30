"""방 메시(room.r3d)를 손실 없이 줄인다. 도구는 풀어 놓은 R3D2 로 다루고, 파일로는 R3D3 으로 남긴다.

python roompack.py <room.r3d> …           R3D1·R3D2 를 R3D3 으로 바꿔 쓴다(이미 R3D3 이면 그대로 둔다)
python roompack.py --open <room.r3d> …    R3D3 을 R3D2 로 되돌린다
"""
import os
import struct
import sys
import zlib
from concurrent.futures import ThreadPoolExecutor

import numpy as np

GROUPS = ((0, 3), (3, 6), (6, 10), (10, 12))    # 위치, 법선, 접선과 가림, UV. 같은 뜻의 값끼리 모으면 더 줄어든다


def _head(raw):
    """재질 수 다음 자리와 재질 수. 앞의 배치 목록은 건너뛴다."""
    at = 4
    if raw[:4] != b'R3D1':
        placed = struct.unpack_from('<i', raw, at)[0]
        at += 4
        for _ in range(placed):
            at += 4 + struct.unpack_from('<i', raw, at)[0] + 36
    return at + 4, struct.unpack_from('<i', raw, at)[0]


def _body(raw, at):
    """재질 하나의 정점이 시작하는 자리, 정점 수, 인덱스 수."""
    for _ in range(3):
        at += 4 + struct.unpack_from('<i', raw, at)[0]
    at += 20
    return (at + 8, *struct.unpack_from('<ii', raw, at))


def pack(raw):
    raw = bytes(raw)
    if raw[:4] == b'R3D3':
        return raw
    at, count = _head(raw)
    start = bytearray(b'R3D3' + (struct.pack('<i', 0) if raw[:4] == b'R3D1' else b'') + raw[4:at])
    heads, bodies = [], []
    for _ in range(count):
        body, nv, ni = _body(raw, at)
        end = body + nv * 48 + ni * 4
        heads.append(raw[at:body])
        bodies.append((np.frombuffer(raw, '<f4', nv * 12, body).reshape(-1, 12), raw[body + nv * 48:end]))
        at = end
    if at != len(raw):
        raise ValueError('방 메시의 길이가 맞지 않는다')

    def squeeze(part):
        v, idx = part
        return zlib.compress(b''.join(v[:, a:b].tobytes() for a, b in GROUPS) + idx, 9)

    with ThreadPoolExecutor() as pool:
        for head, body in zip(heads, pool.map(squeeze, bodies)):
            start += head + struct.pack('<i', len(body)) + body
    return bytes(start)


def unpack(raw):
    if raw[:4] != b'R3D3':
        return raw
    at, count = _head(raw)
    out = bytearray(b'R3D2' + raw[4:at])
    for _ in range(count):
        body, nv, ni = _body(raw, at)
        size = struct.unpack_from('<i', raw, body)[0]
        flat = zlib.decompress(raw[body + 4:body + 4 + size])
        if len(flat) != nv * 48 + ni * 4:
            raise ValueError('방 메시의 재질 크기가 맞지 않는다')
        v = np.empty((nv, 12), '<f4')
        for a, b in GROUPS:
            v[:, a:b] = np.frombuffer(flat, '<f4', nv * (b - a), nv * a * 4).reshape(-1, b - a)
        out += raw[at:body] + v.tobytes() + flat[nv * 48:]
        at = body + 4 + size
    return bytes(out)


def load(path):
    with open(path, 'rb') as f:
        return unpack(f.read())


def save(path, raw):
    raw = pack(raw)
    with open(path, 'wb') as f:
        f.write(raw)
    return len(raw)


if __name__ == '__main__':
    turn = unpack if '--open' in sys.argv else pack
    for path in (a for a in sys.argv[1:] if a != '--open'):
        with open(path, 'rb') as f:
            old = f.read()
        new = turn(old)
        if unpack(new)[4:] != unpack(old)[4:]:
            raise SystemExit(f'{path}: 되돌린 값이 다르다')
        with open(path + '.new', 'wb') as f:
            f.write(new)
        os.replace(path + '.new', path)
        print(f'{path} {len(old) / 1e6:.1f}MB -> {len(new) / 1e6:.1f}MB')
