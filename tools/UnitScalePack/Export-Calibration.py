"""검토한 머리 특징 측정값을 발 기준의 균일 배율 보정표로 변환한다."""
import argparse
import collections
import hashlib
import json
import pathlib

import numpy as np

parser = argparse.ArgumentParser()
parser.add_argument("work", type=pathlib.Path)
parser.add_argument("--reviewed", action="store_true", help="참조 영역·비교 화면 검토 후에만 지정")
args = parser.parse_args()
work = args.work
rows = json.loads((work / "head-matches.json").read_text("utf-8"))
entries = json.loads((work / "review-data.json").read_text("utf-8"))
views = json.loads((work / "view-scale.json").read_text("utf-8"))
grouped = collections.defaultdict(list)
for row in rows:
    grouped[(row["id"], row["action"], row["direction"])].append(row)

units = []
counts = collections.Counter()
for entry in entries:
    root = work / entry["beforeRoot"]
    meta = entry["before"]
    names = [entry["id"] + ".json"] + [
        entry["id"] + ("" if page == 0 else "_p" + str(page + 1)) + ".png"
        for page in range(len(meta["pages"]))
    ]
    hashes = {name: hashlib.sha256((root / name).read_bytes()).hexdigest().upper() for name in names}
    view_factors = views["sln" if entry["group"] == "heroes" else entry["id"]]["factors"]
    frames = {}
    for action, clip in meta["actions"].items():
        for direction in range(5):
            view_factor = view_factors[direction]
            if action not in ("idle", "walk", "attack", "cast"):
                # 사망·특수 동작의 접힘과 팽창은 유지하고 방향 배율만 고정한다.
                for frame in range(clip["frames"]):
                    frames[f"{action}/{direction}/{frame + 1}"] = {
                        "correction": round(view_factor, 6), "score": 1.0, "source": "view"
                    }
                continue
            measured = sorted(grouped[(entry["id"], action, direction)], key=lambda row: row["frame"])
            if len(measured) != clip["frames"]:
                raise ValueError(f"Incomplete measurements: {entry['id']}/{action}/{direction}")
            anchors = [i for i, row in enumerate(measured)
                       if row["score"] >= .88 and .85 <= row["correction"] <= 1.15]
            count = len(measured)
            if anchors and action in ("idle", "walk"):
                xs = np.array(anchors, dtype=float)
                ys = np.log([measured[i]["correction"] for i in anchors])
                values = np.exp(np.interp(np.arange(count), np.r_[xs-count, xs, xs+count], np.r_[ys, ys, ys]))
            elif anchors:
                # 가려지거나 회전하는 머리를 따라 프레임마다 확대하지 않는다.
                values = np.full(count, float(np.median([measured[i]["correction"] for i in anchors])))
            else:
                values = np.ones(count)
            for i, row in enumerate(measured):
                if action in ("idle", "walk") and anchors:
                    source = "measured" if i in anchors else "interpolated"
                else:
                    source = "clip" if anchors else "unchanged"
                counts[source] += 1
                frames[f"{action}/{direction}/{i + 1}"] = {
                    "correction": round(float(values[i]) * view_factor, 6),
                    "score": row["score"], "source": source
                }
    units.append({
        "id": entry["id"], "group": entry["group"],
        "origin": [128, 232] if entry["id"] == "skeleton_king" else [80, 136],
        "source_hashes": hashes, "view_factors": view_factors, "frames": frames
    })

output = {
    "reviewed": args.reviewed,
    "method": "same-view-head-ncc-and-cranium-radius-v1",
    "confidence_min": .88, "temporal_correction_bounds": [.85, 1.15],
    "view_correction_bounds": [.9, 1.1],
    "uncertain_policy": "Idle/walk: cyclic log-scale interpolation. Attack/cast: one trusted median per clip. No anchors: temporal factor 1. Other actions: fixed view factor only.",
    "units": units
}
(work / "unit-scale-calibration.json").write_text(json.dumps(output, indent=2), encoding="utf-8")
print(dict(counts))
