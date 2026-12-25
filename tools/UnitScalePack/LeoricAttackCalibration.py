"""현재 설치 팩에서 레오릭 공격의 확인된 팽창과 발 등록 오차만 보정한다.

사용: python -I LeoricAttackCalibration.py <게임/소스 루트> <빈 작업 폴더>
출력 baseline, calibration.json을 UnitScalePack에 넘긴다. 원본에 중복 적용하지 않는다.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

import cv2
import numpy as np


# 머리와 무릎에서 함께 확인된 앞쪽 공격 팽창만 완만하게 줄인다.
# 측면·후면은 관절 회전에 따른 측정 차이가 커서 배율을 유지한다.
# 숙이는 자세의 전체 높이를 서 있는 높이로 맞추지 않는다.
CURVES = {
    0: [.96, .96, .96, .96, .96, .96, .955, .945,
        .93, .92, .925, .935, .945, .955, .96, .96],
    1: [.98, .98, .98, .98, .975, .97, .96, .95,
        .935, .92, .925, .935, .95, .965, .975, .98],
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("work", type=Path)
    args = parser.parse_args()
    source = args.source / "OwnAssets/remaster/own/bosses"
    baseline = args.work / "baseline/high/bosses"
    baseline.mkdir(parents=True, exist_ok=False)
    hashes = {}
    for path in sorted(source.glob("skeleton_king*")):
        shutil.copy2(path, baseline / path.name)
        hashes[path.name] = hashlib.sha256(path.read_bytes()).hexdigest().upper()
    meta = json.loads((source / "skeleton_king.json").read_text("utf-8"))
    pages = {}

    def image(rect):
        p, x, y, w, h, _, _ = rect
        if p not in pages:
            name = "skeleton_king" + ("" if p == 0 else f"_p{p+1}") + ".png"
            pages[p] = cv2.imread(str(source / name), cv2.IMREAD_UNCHANGED)
        return pages[p][y:y+h, x:x+w]

    def bottom(rect, pixels=None):
        # 무기·망토를 제외한 하체에서 접지한 발을 찾는다. 공격은 한 발이 지면에 남는다.
        a = image(rect) if pixels is None else pixels
        xs = np.arange(a.shape[1]) + rect[5]
        ys = np.arange(a.shape[0]) + rect[6]
        mask = (a[:, :, 3] >= 160) & (ys[:, None] >= 760)
        mask &= (xs[None, :] >= 300) & (xs[None, :] < 724)
        rows = np.flatnonzero(mask.sum(axis=1) >= 3)
        if not len(rows):
            raise ValueError("접지한 발을 찾지 못함")
        return int(rows[-1])

    entries, measurements = {}, []
    attack, idle = meta["actions"]["attack"], meta["actions"]["idle"]
    assert attack["frames"] == 16 and attack["directions"] == 8
    for d in range(5):
        ir = idle["rects"][d * idle["frames"]]
        target = ir[6] + bottom(ir)
        for f in range(16):
            r = attack["rects"][d * 16 + f]
            ratio = CURVES.get(d, [1.] * 16)[f]
            a = image(r)
            # 패커와 같은 크기 반올림·등록 좌표로 접지를 예측한다.
            if abs(ratio - 1) >= .01:
                a = cv2.resize(a, (round(a.shape[1] * ratio), round(a.shape[0] * ratio)),
                               interpolation=cv2.INTER_LINEAR_EXACT)
                x = round(round(512 + (r[5] - 512) * ratio) / 4) * 4
                y = round(round(928 + (r[6] - 928) * ratio) / 4) * 4
            else:
                x, y = r[5:7]
            predicted = [0, 0, 0, a.shape[1], a.shape[0], x, y]
            foot = y + bottom(predicted, a)
            dy = round((target - foot) / 4) * 4
            if abs(dy) > 64:
                raise ValueError(f"등록 보정 과다: {d}/{f+1}: {dy}")
            entries[f"attack/{d}/{f+1}"] = {"correction": ratio, "offset_4x": [0, dy]}
            measurements.append({"direction": d, "frame": f+1, "correction": ratio,
                                 "target_4x": target, "before_4x": r[6]+bottom(r),
                                 "offset_4x": dy})
    calibration = {"reviewed": True, "units": [{"id": "skeleton_king", "group": "bosses",
                   "origin": [128, 232], "source_hashes": hashes, "max_offset_4x": 64,
                   "mirror_from_canonical": True, "frames": entries}]}
    for name, value in [("calibration.json", calibration), ("measurements.json", measurements)]:
        (args.work / name).write_text(json.dumps(value, ensure_ascii=False, indent=2), "utf-8")
    print(f"공격 80포즈 준비, 최대 접지 이동 {max(abs(m['offset_4x']) for m in measurements)/4:g}px")


if __name__ == "__main__":
    main()
