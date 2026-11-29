"""걷기 배율을 고정하고 대각선 반복 동작의 등록 위치 튐을 줄인다."""
import argparse
import copy
import json
import pathlib

import numpy as np

parser = argparse.ArgumentParser()
parser.add_argument("baseline_work", type=pathlib.Path)
parser.add_argument("direction_work", type=pathlib.Path)
parser.add_argument("output", type=pathlib.Path)
parser.add_argument("--reviewed", action="store_true")
args = parser.parse_args()
source, previous, output = args.baseline_work, args.direction_work, args.output
output.mkdir(parents=True, exist_ok=True)
calibration = json.loads((previous / "unit-scale-calibration.json").read_text("utf-8"))
if any(unit["group"] == "heroes" for unit in calibration["units"]):
    raise ValueError("Hero redesign is excluded from walk stabilization")
matches = json.loads((source / "head-matches.json").read_text("utf-8"))
matches = {(row["id"], row["direction"], row["frame"]): row for row in matches if row["action"] == "walk"}
bodies = json.loads((previous / "body-direction-report.json").read_text("utf-8"))
body_heights = {row["id"]: row["target_body_height"] for row in bodies if row["action"] == "walk"}
report = []


def cyclic_track(values, good):
    count = len(values)
    xs = np.where(good)[0]
    if len(xs) < count/2:
        raise ValueError("Too few head-position samples for diagonal registration")
    return np.interp(np.arange(count), np.r_[xs-count, xs, xs+count], np.tile(values[good], 3))


def max_step(track):
    return float(np.linalg.norm(track-np.roll(track, 1, axis=0), axis=1).max())


def integer_offsets(values, target):
    # 마지막→첫 프레임까지 함께 계산해 정수 좌표 반올림이 새 튐을 만들지 않게 한다.
    shifts = np.arange(-6, 7)
    placed = values[:, None]+shifts[None, :]
    unary = (placed-target[:, None])**2+.01*shifts[None, :]**2
    best_cost, best_path = float("inf"), None
    for start in range(len(shifts)):
        costs = np.full(len(shifts), np.inf)
        costs[start] = unary[0, start]
        parents = []
        for frame in range(1, len(values)):
            transitions = costs[None, :]+3*(placed[frame, :, None]-placed[frame-1, None, :])**2
            parent = transitions.argmin(axis=1)
            costs = transitions[np.arange(len(shifts)), parent]+unary[frame]
            parents.append(parent)
        closed = costs+3*(placed[-1]-placed[0, start])**2
        end = int(closed.argmin())
        if closed[end] < best_cost:
            best_cost = float(closed[end])
            path = [end]
            for parent in reversed(parents):
                path.append(int(parent[path[-1]]))
            best_path = shifts[np.array(path[::-1])]
    return best_path


for unit in calibration["units"]:
    meta = json.loads((source / "baseline/high" / unit["group"] / (unit["id"]+".json")).read_text("utf-8"))
    clip = meta["actions"]["walk"]
    count = clip["frames"]
    anchor = np.array(unit["origin"], dtype=float)*4
    scales = {}
    for direction in range(5):
        old = np.array([unit["frames"][f"walk/{direction}/{frame+1}"]["correction"] for frame in range(count)])
        fixed = float(np.median(old))
        if direction in (1, 3):
            # 굽히거나 옆으로 넓게 보이는 대각선 자세를 높이만 보고 확대하지 않는다.
            fixed = min(1.0, fixed)
        if abs(fixed-1) < .01:
            fixed = 1.0
        fixed = round(fixed, 6)
        scales[str(direction)] = fixed
        positions, prior_positions, confidence = [], [], []
        for frame in range(count):
            match = matches[(unit["id"], direction, frame+1)]
            rect = clip["rects"][direction*count+frame]
            point = np.array([match["box"][0]+match["box"][2]/2, match["box"][1]], dtype=float)

            def placed(ratio):
                if abs(ratio-1) < .01:
                    return point/4
                origin = np.round((anchor+(np.array(rect[5:7])-anchor)*ratio)/4)*4
                dimensions = np.round(np.array(rect[3:5])*ratio)
                return (origin+(point-np.array(rect[5:7]))*dimensions/np.array(rect[3:5]))/4

            positions.append(placed(fixed))
            prior_positions.append(placed(old[frame]))
            confidence.append(match["score"] >= .8 and .7 <= match["correction"] <= 1.4)
        positions = np.array(positions)
        offsets = np.zeros_like(positions)
        if direction in (1, 3):
            good = np.array(confidence)
            track = np.column_stack([cyclic_track(positions[:, axis], good) for axis in range(2)])
            spectrum = np.fft.rfft(track, axis=0)
            spectrum[3:] = 0  # 한 주기의 좌우 흔들림·두 번의 상하 움직임은 남긴다.
            smooth = np.fft.irfft(spectrum, n=count, axis=0)
            center = track.mean(axis=0)
            bounds = np.array([max(1., min(2., body_heights[unit["id"]]*.02)),
                               max(1., min(3., body_heights[unit["id"]]*.025))])
            smooth = np.clip(smooth, center-bounds, center+bounds)
            offsets = np.column_stack([integer_offsets(positions[:, axis], smooth[:, axis]) for axis in range(2)])
            if max_step(positions+offsets) >= max_step(positions)-.15:
                offsets = np.zeros_like(positions)
        for frame in range(count):
            entry = unit["frames"][f"walk/{direction}/{frame+1}"]
            entry["correction"] = fixed
            entry["source"] = "fixed-walk-scale"
            entry.pop("offset_4x", None)
            if direction in (1, 3):
                entry["offset_4x"] = [int(v*4) for v in offsets[frame]]
        report.append({
            "id": unit["id"], "direction": direction, "frames": count,
            "old_scale_range": [float(old.min()), float(old.max())], "fixed_scale": fixed,
            "old_max_head_step": max_step(np.array(prior_positions)),
            "new_max_head_step": max_step(positions+offsets),
            "old_loop_head_step": float(np.linalg.norm(np.array(prior_positions)[0]-np.array(prior_positions)[-1])),
            "new_loop_head_step": float(np.linalg.norm((positions+offsets)[0]-(positions+offsets)[-1])),
            "offsets_logical": offsets.astype(int).tolist(), "reliable_positions": int(sum(confidence)),
            "predicted_head_before": np.array(prior_positions).tolist(),
            "predicted_head_after": (positions+offsets).tolist()
        })
    for direction in range(5, 8):
        view = 8-direction
        scales[str(direction)] = scales[str(view)]
        for frame in range(1, count+1):
            entry = copy.deepcopy(unit["frames"][f"walk/{view}/{frame}"])
            entry["mirror_from"] = view
            unit["frames"][f"walk/{direction}/{frame}"] = entry
    unit["walk_fixed_scales"] = scales

calibration["reviewed"] = args.reviewed
calibration["method"] = "fixed-walk-scale-and-diagonal-registration-v3"
calibration["walk_policy"] = "One scale for the whole walk clip. No diagonal enlargement above original registration. Diagonal head-position track retains harmonics 0..2, with bounded sway and translation <=6 logical px. Other actions unchanged from v2."
(output / "unit-scale-calibration.json").write_text(json.dumps(calibration, indent=2), encoding="utf-8")
(output / "walk-stability-report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
for row in report:
    if row["direction"] in (1, 3):
        print(row["id"], row["direction"], "scale", round(row["fixed_scale"], 3),
              "max head step", round(row["old_max_head_step"], 2), "->", round(row["new_max_head_step"], 2),
              "loop", round(row["old_loop_head_step"], 2), "->", round(row["new_loop_head_step"], 2))
