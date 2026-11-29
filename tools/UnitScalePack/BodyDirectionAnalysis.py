"""머리 폭으로 달라진 방향 배율을 몸 높이 기준의 고정 클립 배율로 보정한다."""
import argparse
import copy
import json
import pathlib
import statistics

import cv2
import numpy as np

parser = argparse.ArgumentParser()
parser.add_argument("source_work", type=pathlib.Path)
parser.add_argument("output", type=pathlib.Path)
parser.add_argument("--reviewed", action="store_true")
parser.add_argument("--exclude-heroes", action="store_true", help="디자인 변경 예정인 주인공을 보정 대상에서 제외")
args = parser.parse_args()
work, output = args.source_work, args.output
output.mkdir(parents=True, exist_ok=True)
entries = json.loads((work / "review-data.json").read_text("utf-8"))
if args.exclude_heroes:
    entries = [entry for entry in entries if entry["group"] != "heroes"]
refs = json.loads((work / "head-references.json").read_text("utf-8"))
matches = json.loads((work / "head-matches.json").read_text("utf-8"))
matches = {(r["id"], r["action"], r["direction"], r["frame"]): r for r in matches}
calibration = json.loads((work / "unit-scale-calibration.json").read_text("utf-8"))
original_calibration = copy.deepcopy(calibration)
selected = {entry["id"] for entry in entries}
calibration["units"] = [unit for unit in calibration["units"] if unit["id"] in selected]
units = {u["id"]: u for u in calibration["units"]}
cache = {}


def longest_run(row):
    edges = np.diff(np.r_[0, row, 0].astype(np.int16))
    starts, ends = np.where(edges == 1)[0], np.where(edges == -1)[0]
    return int((ends - starts).max()) if len(starts) else 0


def crop_alpha(entry, action, direction, frame):
    clip = entry["before"]["actions"][action]
    rect = clip["rects"][direction * clip["frames"] + frame - 1]
    key = (entry["id"], rect[0])
    if key not in cache:
        name = entry["id"] + ("" if rect[0] == 0 else "_p" + str(rect[0] + 1)) + ".png"
        page = cv2.imread(str(work / entry["beforeRoot"] / name), cv2.IMREAD_UNCHANGED)
        if page is None:
            raise ValueError("Missing atlas: " + name)
        cache[key] = page[:, :, 3]
    page = cache[key]
    return page[rect[2]:rect[2]+rect[4], rect[1]:rect[1]+rect[3]], rect, clip


def body_span(entry, action, direction, frame):
    crop, rect, clip = crop_alpha(entry, action, direction, frame)
    alpha = np.zeros((clip["cell"][1], clip["cell"][0]), np.uint8)
    alpha[rect[6]:rect[6]+rect[4], rect[5]:rect[5]+rect[3]] = crop
    ref = refs[f"{entry['id']}/{direction}"]
    x, y, width, height = ref["roi"]
    match = matches[(entry["id"], action, direction, frame)]
    # 위치 추정은 배율 추정보다 문턱을 낮춘다. 여기서는 머리 폭을 배율로 쓰지 않는다.
    trusted = match["score"] >= .7 and .7 <= match["correction"] <= 1.4
    if trusted:
        top = match["box"][1] + 4 * match["matched_scale"]
        method = "head-template"
    else:
        # 머리 위 무기·들어 올린 팔을 몸 높이에 포함하지 않는다.
        left, right = max(0, x-width), min(alpha.shape[1], x+width*2)
        lower, upper = max(0, y-int(height*.65)), min(alpha.shape[0]-3, y+height)
        need = max(12, int(width*.15))
        candidates = [yy for yy in range(lower, upper)
                      if all(longest_run(alpha[yy+dy, left:right] >= 200) >= need for dy in range(3))]
        if not candidates:
            raise ValueError(f"Body head not found: {entry['id']}/{action}/{direction}/{frame}")
        top = candidates[0]
        method = "head-window"
    origin_x = units[entry["id"]]["origin"][0] * 4
    half = max(width, int(rect[4]*.3))
    left, right = max(0, origin_x-half), min(alpha.shape[1], origin_x+half)
    need = max(6, int(width*.075))
    feet = [yy for yy in range(int(top+height), min(alpha.shape[0], rect[6]+rect[4]))
            if longest_run(alpha[yy, left:right] >= 200) >= need]
    if not feet or feet[-1] - top < height * 1.5:
        raise ValueError(f"Body feet not found: {entry['id']}/{action}/{direction}/{frame}")
    return (feet[-1]+1-top)/4, top, feet[-1]+1, method


measurements = {}
for entry in entries:
    for action, clip in entry["before"]["actions"].items():
        if action not in ("idle", "walk", "attack", "cast"):
            continue
        for direction in range(5):
            samples = []
            for frame in range(1, clip["frames"]+1):
                if action in ("attack", "cast") and 2 < frame < clip["frames"]-1:
                    continue
                span, top, bottom, method = body_span(entry, action, direction, frame)
                correction = units[entry["id"]]["frames"][f"{action}/{direction}/{frame}"]["correction"]
                samples.append({"frame": frame, "height": span, "top": top, "bottom": bottom,
                                "previous_height": span * (correction if abs(correction-1) >= .01 else 1),
                                "method": method})
            measurements[(entry["id"], action, direction)] = samples

report = []
for entry in entries:
    unit = units[entry["id"]]
    fits = {}
    for action in entry["before"]["actions"]:
        if action not in ("idle", "walk", "attack", "cast"):
            continue
        # 장비가 다른 주인공은 같은 체격을 쓰고, 다른 종의 체격 차이는 유지한다.
        reference_id = "sln" if entry["group"] == "heroes" else entry["id"]
        target = statistics.median(statistics.median(s["height"] for s in measurements[(reference_id, action, d)]) for d in range(5))
        for direction in range(5):
            samples = measurements[(entry["id"], action, direction)]
            previous = statistics.median(s["previous_height"] for s in samples)
            factor = target / previous
            fits[f"{action}/{direction}"] = factor
            for frame in range(1, entry["before"]["actions"][action]["frames"]+1):
                key = f"{action}/{direction}/{frame}"
                value = unit["frames"][key]
                value["correction"] = round(value["correction"]*factor, 6)
            report.append({"id": entry["id"], "action": action, "direction": direction,
                           "target_body_height": target, "previous_body_height": previous,
                           "clip_factor": factor, "samples": samples})
    # 접히는 사망·특수 동작은 프레임별 높이 맞춤 없이 대기의 방향 보정만 이어받는다.
    for key, value in unit["frames"].items():
        action, direction, _ = key.split("/")
        if action not in ("idle", "walk", "attack", "cast"):
            value["correction"] = round(value["correction"]*fits[f"idle/{direction}"], 6)
    unit["body_direction_fit"] = fits
    mirror_scales = {}
    for action, clip in entry["before"]["actions"].items():
        for direction in range(5, clip["directions"]):
            view = 8-direction
            ratios = []
            for frame in range(1, clip["frames"]+1):
                # 같은 포즈를 반전한 그림끼리만 비교하므로 무기·자세 변화가 섞이지 않는다.
                a, _, _ = crop_alpha(entry, action, direction, frame)
                b, _, _ = crop_alpha(entry, action, view, frame)
                ya = np.where(a >= 200)[0]
                yb = np.where(b >= 200)[0]
                ratios.append(float((ya.max()-ya.min()+1)/(yb.max()-yb.min()+1)))
            ratio = statistics.median(ratios)
            mirror_scales[f"{action}/{direction}"] = ratio
            for frame in range(1, clip["frames"]+1):
                value = copy.deepcopy(unit["frames"][f"{action}/{view}/{frame}"])
                value["mirror_from"] = view
                unit["frames"][f"{action}/{direction}/{frame}"] = value
    unit["mirror_direction_scales"] = mirror_scales
    unit["mirror_from_canonical"] = True
    unit["mirror_scale_policy"] = "Mirror the corrected canonical pose around the foot anchor without another resize. Recorded direction scales describe the old registration difference."
    for key, value in unit["frames"].items():
        if not .7 <= value["correction"] <= 1.4:
            raise ValueError(f"Scale outside pack bounds: {entry['id']}/{key} = {value['correction']}")

calibration["reviewed"] = args.reviewed
calibration["method"] = "body-span-clip-directions-v2"
calibration["direction_policy"] = "One body-height fit per action/direction. Ignore weapons above the head. Attack/cast use first/last two poses. Die/special inherit idle direction fit. Existing temporal pose changes are preserved."
(output / "input-calibration.json").write_text(json.dumps(original_calibration, indent=2), encoding="utf-8")
(output / "unit-scale-calibration.json").write_text(json.dumps(calibration, indent=2), encoding="utf-8")
(output / "body-direction-report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
for entry in entries:
    print(entry["id"], {action: [round(units[entry["id"]]["body_direction_fit"][f"{action}/{d}"], 3) for d in range(5)]
                        for action in ("idle", "walk", "attack", "cast") if action in entry["before"]["actions"]})
