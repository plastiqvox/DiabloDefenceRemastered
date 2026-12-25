"""현재 레오릭 팩의 시전 체격·접지만 보정한다. 공격 보정을 중복 적용하지 않는다.

python -I LeoricCastCalibration.py <소스 루트> <빈 작업 폴더> [--reviewed]
입력은 현행 팩이며 원본 해시를 보존한다. 시전 12프레임의 방향별 배율은 고정한다.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

import cv2
import numpy as np


# 중립 시전의 몸통·하체와 대기 포즈를 함께 대조한 고정 배율.
# 측면의 더 편 다리까지 같은 높이로 누르지 않으며, 머리 폭만으로 정하지 않는다.
SCALES = {0: .90, 1: .89, 2: .88, 3: .88, 4: .90}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    parser.add_argument('work', type=Path)
    parser.add_argument('--reviewed', action='store_true')
    args = parser.parse_args()
    source = args.source / 'OwnAssets/remaster/own/bosses'
    baseline = args.work / 'baseline/high/bosses'
    baseline.mkdir(parents=True, exist_ok=False)
    hashes = {}
    for path in sorted(source.glob('skeleton_king*')):
        shutil.copy2(path, baseline / path.name)
        hashes[path.name] = hashlib.sha256(path.read_bytes()).hexdigest().upper()
    meta = json.loads((baseline / 'skeleton_king.json').read_text('utf-8'))
    cast, idle = meta['actions']['special'], meta['actions']['idle']
    assert cast['frames'] == 12 and cast['directions'] == 8
    pages = {}

    def crop(rect):
        page, x, y, w, h, _, _ = rect
        if page not in pages:
            name = 'skeleton_king' + ('' if page == 0 else f'_p{page+1}') + '.png'
            pages[page] = cv2.imread(str(baseline / name), cv2.IMREAD_UNCHANGED)
        return pages[page][y:y+h, x:x+w]

    def foot(rect, pixels):
        xs = np.arange(pixels.shape[1]) + rect[5]
        ys = np.arange(pixels.shape[0]) + rect[6]
        mask = (pixels[:, :, 3] >= 160) & (ys[:, None] >= 760)
        mask &= (xs[None, :] >= 300) & (xs[None, :] < 724)
        rows = np.flatnonzero(mask.sum(axis=1) >= 3)
        if not len(rows):
            raise ValueError('시전 접지한 발을 찾지 못함')
        return rect[6] + int(rows[-1])

    entries, measurements = {}, []
    for direction, ratio in SCALES.items():
        reference = idle['rects'][direction * idle['frames']]
        target = foot(reference, crop(reference))
        for frame in range(cast['frames']):
            rect = cast['rects'][direction * cast['frames'] + frame]
            pixels = crop(rect)
            pixels = cv2.resize(pixels, (round(pixels.shape[1] * ratio), round(pixels.shape[0] * ratio)),
                                interpolation=cv2.INTER_LINEAR_EXACT)
            x = round(round(512 + (rect[5] - 512) * ratio) / 4) * 4
            y = round(round(928 + (rect[6] - 928) * ratio) / 4) * 4
            predicted = [0, 0, 0, pixels.shape[1], pixels.shape[0], x, y]
            dy = round((target - foot(predicted, pixels)) / 4) * 4
            if abs(dy) > 24:
                raise ValueError(f'시전 접지 보정 과다: {direction}/{frame+1}: {dy}')
            entries[f'special/{direction}/{frame+1}'] = {'correction': ratio, 'offset_4x': [0, dy]}
            measurements.append({'direction': direction, 'frame': frame+1, 'correction': ratio,
                                 'target_4x': target, 'before_4x': foot(rect, crop(rect)), 'offset_4x': dy})
    calibration = {'reviewed': args.reviewed, 'units': [{'id': 'skeleton_king', 'group': 'bosses',
                   'origin': [128, 232], 'source_hashes': hashes,
                   'mirror_from_canonical': True, 'frames': entries}]}
    args.work.mkdir(parents=True, exist_ok=True)
    for name, value in [('calibration.json', calibration), ('measurements.json', measurements)]:
        (args.work / name).write_text(json.dumps(value, ensure_ascii=False, indent=2), 'utf-8')
    print(f'시전 60포즈, 방향별 고정 배율 {SCALES}, 최대 접지 이동 {max(abs(m["offset_4x"]) for m in measurements)/4:g}px')


if __name__ == '__main__':
    main()
