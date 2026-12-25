"""최종 PNG에서 반전 포즈의 몸 전체 배율이 서로 맞는지 검사한다."""
import argparse
import json
import pathlib

import cv2
import numpy as np

parser = argparse.ArgumentParser()
parser.add_argument("stage", type=pathlib.Path)
args = parser.parse_args()
stage = args.stage
calibration = json.loads((stage / "unit-scale-calibration.json").read_text("utf-8"))
pairs, failures = [], []
for unit in calibration["units"]:
    root = stage / "OwnAssets/remaster/own" / unit["group"]
    meta = json.loads((root / (unit["id"] + ".json")).read_text("utf-8"))
    pages = {}

    def crop(rect):
        page = rect[0]
        if page not in pages:
            name = unit["id"] + ("" if page == 0 else "_p" + str(page+1)) + ".png"
            image = cv2.imread(str(root / name), cv2.IMREAD_UNCHANGED)
            if image is None:
                raise ValueError("Missing image: " + name)
            pages[page] = image
        return pages[page][rect[2]:rect[2]+rect[4], rect[1]:rect[1]+rect[3]]

    for action, clip in meta["actions"].items():
        for direction in range(5, clip["directions"]):
            for frame in range(clip["frames"]):
                ra = clip["rects"][direction*clip["frames"]+frame]
                rb = clip["rects"][(8-direction)*clip["frames"]+frame]
                a, b = crop(ra), crop(rb)
                ya, yb = np.where(a[:, :, 3] >= 200)[0], np.where(b[:, :, 3] >= 200)[0]
                ha, hb = int(ya.max()-ya.min()+1), int(yb.max()-yb.min()+1)
                equal = np.array_equal(a, np.flip(b, axis=1))
                aligned = ra[5]+rb[5]+ra[3] == unit["origin"][0]*8 and ra[6] == rb[6]
                pair = {"id": unit["id"], "action": action, "direction": direction,
                        "frame": frame+1, "heights": [ha, hb], "gap": abs(ha-hb)/max(ha, hb)}
                pairs.append(pair)
                if not equal or not aligned:
                    failures.append(pair)
result = {"pairs": len(pairs), "failures": failures,
          "p95_height_gap": float(np.percentile([p["gap"] for p in pairs], 95)),
          "max_height_gap": max(p["gap"] for p in pairs)}
(stage / "direction-verification.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
print(json.dumps(result))
if failures:
    raise SystemExit(1)
