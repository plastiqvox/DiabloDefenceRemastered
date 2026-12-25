"""loot.py 가 구운 프레임을 게임의 아틀라스(loot, vault, blood_oath)로 묶는다.

blender -b --factory-startup --python-exit-code 1 -P pack.py -- <작업 폴더> <OwnAssets 폴더> [loot|vault|blood_oath]

4배 그림을 잘라 한 장에 채우고, 1배 그림은 같은 배치를 4×4 평균으로 줄인다. 파이썬에 그림 라이브러리가 없어도 되게 Blender 의 numpy 를 쓴다.
"""
import json
import os
import struct
import sys
import zlib

import bpy
import numpy as np

ART = 4
WIDTH = 4096
GAP = 4
# 동작 이름: (칸 월드 px, 변형 파일 이름들, 프레임 수). 변형은 아틀라스의 방향 칸에 넣는다.
ACTIONS = {
    'heal': ((24, 60), ['heal0'], 66), 'mana': ((24, 60), ['mana0'], 66), 'rejuv': ((24, 60), ['rejuv0'], 66),
    'elixir': ((32, 72), ['elixir0'], 72), 'tome': ((40, 72), ['tome0'], 66),
    'few': ((36, 48), ['few0', 'few1', 'few2'], 60), 'pile': ((44, 52), ['pile0', 'pile1'], 66), 'hoard': ((56, 60), ['hoard0'], 72),
    'chest': ((64, 84), ['chest0'], 84), 'chest_more': ((64, 84), ['chest1'], 84), 'chest_two': ((64, 84), ['chest2'], 84),
    'bottle': ((64, 84), [f'bottle{k}' for k in range(12)], 84), 'empty': ((64, 84), ['empty0'], 1),
    **{f'{k}_icon': ((28, 28), [v], 0) for k, v in
       {'heal': 'heal0', 'mana': 'mana0', 'rejuv': 'rejuv0', 'elixir': 'elixir0', 'tome': 'tome0', 'gold': 'few1', 'chest': 'chest2'}.items()},
}
# 약액의 빛만 찍은 그림(loot.py 의 light). 물건 그림과 같은 칸·프레임이고 게임이 어둠 위에 더한다.
for _name in ('heal', 'mana', 'rejuv', 'elixir', 'bottle'):
    ACTIONS[f'{_name}_light'] = (ACTIONS[_name][0], ACTIONS[_name][1], ACTIONS[_name][2])
# 정예 상자: 마법서 한 권·세 권, 비운 상자, 마법서가 내는 빛.
VAULT = {
    'one': ((64, 84), ['vault0'], 84), 'three': ((64, 84), ['vault1'], 84), 'empty': ((64, 84), ['vault2'], 1),
    'one_light': ((64, 84), ['vault0'], 84), 'three_light': ((64, 84), ['vault1'], 84),
}
OATH = {
    'oath': ((48, 80), ['oath0'], 66), 'oath_light': ((48, 80), ['oath0'], 66),
    'oath_icon': ((32, 32), ['oath0'], 0),
}
ATLASES = {'loot': ACTIONS, 'vault': VAULT, 'blood_oath': OATH}
# 뚜껑이 열리기 전에는 담긴 것이 달라도 같은 그림이고 병과 빛은 보이지 않는다. 병과 책은 솟아오른 뒤 움직이지 않는다.
LID, STILL, CLOSED = 41, 64, 83


def source(stem, light, frame):
    """프레임을 담은 파일 이름. 보일 것이 없으면 None."""
    if stem == 'oath0' and light and frame <= 36:   # 책이 열리기 전에는 잉크가 보이지 않는다.
        return None
    if stem.startswith('bottle'):
        if frame < LID:
            return None
        frame = min(frame, STILL)
    elif stem in ('chest1', 'chest2') and frame < LID:
        stem = 'chest0'
    elif stem == 'vault2':
        frame = CLOSED
    elif stem in ('vault0', 'vault1'):
        if frame < LID:
            if light:
                return None
            stem = 'vault0'
        frame = min(frame, STILL)
    return f"{stem}-{'g' if light else ''}{frame:03d}.png"


def read(path):
    im = bpy.data.images.load(path)
    im.colorspace_settings.name = 'Non-Color'
    im.alpha_mode = 'CHANNEL_PACKED'
    w, h = im.size
    px = np.empty(w * h * 4, np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    px = np.rint(px.reshape(h, w, 4)[::-1] * 255).astype(np.uint8)
    px[px[..., 3] < 3] = 0
    return px


def blur(px, sigma):
    r = int(sigma * 3)
    k = np.exp(-np.arange(-r, r + 1) ** 2 / (2 * sigma * sigma))
    k /= k.sum()
    for axis in (0, 1):
        px = np.apply_along_axis(np.convolve, axis, px, k, 'same')
    return px


def shine(px):
    """빛 그림: 더하기로 그리므로 투명도 없이 검정 위의 빛으로 바꾸고, 유리 밖으로 옅게 번지게 한다."""
    light = px[..., :3] * (px[..., 3:] / 255.)
    light = light + .42 * blur(light, 1.1 * ART) + .34 * blur(light, 3.2 * ART)
    out = np.full_like(px, 255)
    out[..., :3] = np.rint(np.minimum(light, 255))
    out[out[..., :3].max(2) < 3] = 0
    return out


def write(path, px):
    h, w = px.shape[:2]
    raw = px.reshape(h, w * 4).astype(np.int16)
    left = np.zeros_like(raw); left[:, 4:] = raw[:, :-4]
    up = np.zeros_like(raw); up[1:] = raw[:-1]
    options = [(0, raw), (1, raw - left), (2, raw - up), (3, raw - (left + up) // 2)]
    cost = np.stack([np.abs(((d + 128) & 255) - 128).sum(1) for _, d in options])
    pick = cost.argmin(0)
    rows = bytearray()
    for y in range(h):
        kind, data = options[pick[y]]
        rows.append(kind)
        rows += (data[y] & 255).astype(np.uint8).tobytes()

    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 6, 0, 0, 0))
                + chunk(b'IDAT', zlib.compress(bytes(rows), 9)) + chunk(b'IEND', b''))


def shrink(px):
    h, w = px.shape[0] // ART, px.shape[1] // ART
    b = px.reshape(h, ART, w, ART, 4).astype(np.float64)
    a = b[..., 3:]
    alpha = a.sum((1, 3))
    rgb = (b[..., :3] * a).sum((1, 3)) / np.maximum(alpha, 1)
    return np.rint(np.concatenate([rgb, alpha / (ART * ART)], 2)).astype(np.uint8)


def main():
    work, own, *pick = sys.argv[sys.argv.index('--') + 1:]
    for atlas in pick or ('loot', 'vault'):
        build(work, own, atlas)


def build(work, own, atlas):
    crops, order, used, done = [], {}, 0, {}
    for name, (cell, files, frames) in ATLASES[atlas].items():
        keys = []
        light = name.endswith('_light')
        for stem in files:
            last = None
            for file in ([source(stem, light, f) for f in range(frames)] or [f'{stem}-icon.png']):
                if file in done:
                    last = done[file]
                    keys.append(last)
                    continue
                px = read(os.path.join(work, file)) if file else np.zeros((cell[1] * ART, cell[0] * ART, 4), np.uint8)
                if px.shape[:2] != (cell[1] * ART, cell[0] * ART):
                    raise SystemExit(f'{file}: 칸 크기 {px.shape}')
                if light:
                    px = shine(px)
                ys, xs = np.nonzero(px[..., 3])
                box = [xs.min(), ys.min(), xs.max() + 1, ys.max() + 1] if len(xs) else [0, 0, ART, ART]
                if len(xs) and frames and not light and (box[0] == 0 or box[1] == 0 or box[2] == px.shape[1] or box[3] == px.shape[0]):
                    raise SystemExit(f'{file}: 칸 가장자리에 닿음 {box}')
                box = [box[0] // ART * ART, box[1] // ART * ART, -(-box[2] // ART) * ART, -(-box[3] // ART) * ART]
                crop = px[box[1]:box[3], box[0]:box[2]]
                if light:
                    crop[..., 3] = 255
                # 멈춘 뒤의 같은 그림은 한 번만 담는다.
                if last and last[1:] == tuple(box) and np.abs(crops[last[0]].astype(int) - crop).max() <= 2:
                    done[file] = last
                    keys.append(last)
                    continue
                last = done[file] = (len(crops), *(int(v) for v in box))
                crops.append(crop)
                keys.append(last)
        order[name] = (cell, len(files), max(frames, 1), keys)
    x = y = shelf = 0
    place = {}
    for i in sorted(range(len(crops)), key=lambda i: (-crops[i].shape[0], -crops[i].shape[1])):
        h, w = crops[i].shape[:2]
        if x + w > WIDTH:
            x, y, shelf = 0, y + shelf + GAP, 0
        place[i] = (x, y)
        shelf = max(shelf, h)
        x += w + GAP
    height = -(-(y + shelf) // 64) * 64
    if height > 4096:
        raise SystemExit(f'한 장에 안 들어감: {height}')
    page = np.zeros((height, WIDTH, 4), np.uint8)
    for i, (px, py) in place.items():
        h, w = crops[i].shape[:2]
        page[py:py + h, px:px + w] = crops[i]
        used += h * w
    for scale, folder, image in ((ART, 'remaster/own/items', page), (1, 'items', shrink(page))):
        k = ART // scale
        actions = {}
        for name, (cell, dirs, frames, keys) in order.items():
            rects = [[0, place[i][0] // k, place[i][1] // k, (x1 - x0) // k, (y1 - y0) // k, x0 // k, y0 // k] for i, x0, y0, x1, y1 in keys]
            actions[name] = {'cell': [cell[0] * scale, cell[1] * scale], 'directions': dirs, 'frames': frames, 'rects': rects}
        base = os.path.join(own, folder)
        os.makedirs(base, exist_ok=True)
        write(os.path.join(base, f'{atlas}.png'), image)
        body = ',\n'.join(f'    {json.dumps(n)}: {json.dumps(a, separators=(",", ":"))}' for n, a in actions.items())
        with open(os.path.join(base, f'{atlas}.json'), 'w', encoding='utf-8', newline='\n') as f:
            f.write(f'{{\n  "format": 3,\n  "scale": {scale},\n  "pages": [[{image.shape[1]}, {image.shape[0]}]],\n  "actions": {{\n{body}\n  }}\n}}\n')
    print(f'PACK {atlas} crops={len(crops)} page={WIDTH}x{height} fill={used / (WIDTH * height):.0%}')


main()
