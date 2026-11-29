"""걷기 수정이 다른 동작을 바꾸지 않았는지 최종 PNG·등록 좌표로 검사한다."""
import argparse
import json
import pathlib

import cv2
import numpy as np

parser = argparse.ArgumentParser()
parser.add_argument("previous", type=pathlib.Path)
parser.add_argument("stage", type=pathlib.Path)
args = parser.parse_args()
old = json.loads((args.previous / "unit-scale-calibration.json").read_text("utf-8"))
new = json.loads((args.stage / "unit-scale-calibration.json").read_text("utf-8"))
assert {unit["id"] for unit in old["units"]} == {unit["id"] for unit in new["units"]}
walk_frames, unchanged_frames, positioned_frames, clips = 0, 0, 0, 0
for unit in new["units"]:
    assert unit["group"] != "heroes"
    roots = [stage / "OwnAssets/remaster/own" / unit["group"] for stage in (args.previous, args.stage)]
    metas = [json.loads((root / (unit["id"]+".json")).read_text("utf-8")) for root in roots]
    caches = [{}, {}]

    def crop(side, rect):
        if rect[0] not in caches[side]:
            name = unit["id"]+("" if rect[0] == 0 else "_p"+str(rect[0]+1))+".png"
            image = cv2.imread(str(roots[side] / name), cv2.IMREAD_UNCHANGED)
            assert image is not None, name
            caches[side][rect[0]] = image
        return caches[side][rect[0]][rect[2]:rect[2]+rect[4], rect[1]:rect[1]+rect[3]]

    assert metas[0]["actions"].keys() == metas[1]["actions"].keys()
    for action, clip in metas[1]["actions"].items():
        prior = metas[0]["actions"][action]
        assert all(clip[key] == prior[key] for key in ("frames", "directions", "cell"))
        for direction in range(clip["directions"]):
            if action == "walk":
                scales = [unit["frames"][f"walk/{direction}/{frame+1}"]["correction"] for frame in range(clip["frames"])]
                assert max(scales) == min(scales), (unit["id"], direction, "walk scale pulses")
                if direction % 2:
                    assert max(scales) <= 1, (unit["id"], direction, "diagonal enlarged")
                clips += 1
            for frame in range(clip["frames"]):
                index = direction*clip["frames"]+frame
                if action != "walk":
                    a, b = prior["rects"][index], clip["rects"][index]
                    assert a[5:] == b[5:] and np.array_equal(crop(0, a), crop(1, b)), (unit["id"], action, direction, frame)
                    unchanged_frames += 1
                else:
                    walk_frames += 1
                    offset = unit["frames"][f"walk/{direction}/{frame+1}"].get("offset_4x", [0, 0])
                    assert all(value % 4 == 0 and abs(value) <= 24 for value in offset)
                    assert direction % 2 or offset == [0, 0]
                    positioned_frames += int(any(offset))
result = {"walk_frames": walk_frames, "fixed_walk_clips": clips, "scale_pulsation": 0,
          "nonwalk_frames_unchanged": unchanged_frames, "positioned_walk_frames": positioned_frames,
          "heroes_excluded": True}
(args.stage / "walk-verification.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
print(json.dumps(result))
