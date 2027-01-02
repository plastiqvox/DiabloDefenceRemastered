"""Reborn의 실행 로그별로 실행 조건, 로딩 시간, 구역 전환, 방 통계, 상세 멈칫 표본을 분리해서 읽는다."""
import argparse
import heapq
import json
import re
from pathlib import Path

# slowest_texture와 따옴표로 감싼 GPU 이름에는 공백이 들어갈 수 있다.
FIELD = re.compile(r'(?:^| )(\w+)=(.*?)(?= \w+=|$)')
# 견줄 두 실행에서 같아야 하는 조건. GPU는 시각 질의 지원 여부, WINDOW는 도중에 바꾼 창 설정이다.
SETTINGS = ("GRAPHICS", "GPU", "RENDER", "HDR", "UPLOAD", "WINDOW", "WARMUP")
# 방 통계에는 들어가지 않는 로딩. 값은 그 줄의 이름 칸이다.
LOADS = {"ROOM3D": "map", "ASSETS": "stage"}
# --compare 가 같은 구역끼리 짝짓는 칸과 견주는 값
PLACE = ("act", "room", "map", "stage", "from", "to", "load")
ROOM_METRICS = ("s", "fps", "low", "worst_ms", "hitches_per_min", "gpu_ms")
CROSSING_METRICS = ("worst_ms", "hitches", "load_ms")


def value(raw):
    if raw in ("", "-"):
        return None
    if re.fullmatch(r"-?\d+", raw):
        return int(raw)
    if re.fullmatch(r"-?\d+\.\d+", raw):
        return float(raw)
    return raw.strip('"')


def fields_of(text):
    return {key: value(raw) for key, raw in FIELD.findall(text)}


def header(line):
    # 실행 인수 안에도 = 이 들어갈 수 있어 따로 뗀다.
    head, _, args = line.partition(" args=")
    return {**fields_of(head), "args": args[1:-1].replace('\\"', '"') if len(args) > 1 else None}


def other_ms(row):
    parts = [row.get(key) for key in ("frame_ms", "update_ms", "draw_ms", "prev_present_ms")]
    # 뒤의 두 칸은 2027-01-02 에 더해져 그 전 로그에는 없다.
    return None if None in parts else round(parts[0] - sum(parts[1:]) - (row.get("prev_rest_ms") or 0) - (row.get("between_ms") or 0), 1)


def summarize(path, top):
    settings, loads, crossings, rooms, hitches, dips, skipped = [], [], [], [], [], [], []
    run = exit_code = None
    sample_count = 0
    with path.open(encoding="utf-8-sig") as stream:
        for line_number, line in enumerate(stream, 1):
            line = line.strip()
            if line_number == 1 and line.startswith("seed="):
                run = header(line)
                continue
            kind, _, fields = line.partition(" ")
            if kind in SETTINGS:
                settings.append({"line": line_number, "setting": kind, "details": fields})
                continue
            if kind in LOADS:
                row = fields_of(fields)
                if isinstance(row.get("load_ms"), int):
                    loads.append({"line": line_number, "kind": kind, "name": row.get(LOADS[kind]), "load_ms": row["load_ms"]})
                continue
            if kind not in ("PERF_ROOM", "PERF_CROSS", "PERF_GPU", "PERF_HITCH", "PERF_DIP", "EXIT"):
                continue
            row = fields_of(fields)
            row["line"] = line_number
            if kind == "EXIT":
                exit_code = row.get("code")
                continue
            if kind == "PERF_CROSS":
                if isinstance(row.get("worst_ms"), (int, float)):
                    crossings.append(row)
                else:
                    skipped.append(line_number)
                continue
            if kind == "PERF_GPU":
                # 바로 앞 PERF_ROOM 의 GPU 시간을 그리기 단계로 나눈 줄이다.
                if rooms and all(rooms[-1].get(key) == row.get(key) for key in PLACE):
                    rooms[-1]["gpu_stages"] = {key: ms for key, ms in row.items() if key not in (*PLACE, "line")}
                else:
                    skipped.append(line_number)
                continue
            row.setdefault("gpu_ms", None)
            if kind == "PERF_ROOM" and isinstance(row.get("hitches"), int):
                row["hitches_per_min"] = round(row["hitches"] * 60 / row["s"], 1) if row.get("s") else None
                rooms.append(row)
            elif kind == "PERF_HITCH" and isinstance(row.get("frame_ms"), (int, float)):
                # GpuProbe가 늦게 출력할 수 있으므로 직전 방에 임의로 붙이지 않는다.
                sample_count += 1
                row["other_ms"] = other_ms(row)
                heapq.heappush(hitches, (row["frame_ms"], line_number, row))
                if len(hitches) > top:
                    heapq.heappop(hitches)
            elif kind == "PERF_DIP" and isinstance(row.get("fps"), (int, float)):
                dips.append(row)
            else:
                skipped.append(line_number)

    return {
        "log": str(path),
        "run": run,
        "exit_code": exit_code,
        "settings": settings,
        "loads": loads,
        "crossings": crossings,
        "rooms": rooms,
        "reported_room_hitches": sum(r["hitches"] for r in rooms) if rooms else None,
        "hitch_sample_count": sample_count,
        "slowest_samples": [row for _, _, row in sorted(hitches, reverse=True)],
        "dips": dips,
        "skipped_lines": skipped,
    }


def conditions(report):
    found = {f"run.{key}": raw for key, raw in (report["run"] or {}).items()}
    for row in report["settings"]:
        if row["setting"] != "WARMUP":   # 걸린 시간이라 실행마다 다르다
            seen = found.setdefault(row["setting"], [])
            if row["details"] not in seen:
                seen.append(row["details"])
    return found


def numbered(rows):
    seen, found = {}, {}
    for row in rows:
        place = tuple((key, row[key]) for key in PLACE if key in row)
        seen[place] = seen.get(place, 0) + 1
        found[place, seen[place]] = row
    return found


def paired(before, after, metrics):
    def name(key):
        return {**dict(key[0]), "occurrence": key[1]}

    old, new = numbered(before), numbered(after)
    rows = []
    for key in (key for key in old if key in new):
        row = name(key)
        for metric in metrics:
            a, b = old[key].get(metric), new[key].get(metric)
            row[metric] = {"before": a, "after": b, "change": None if a is None or b is None else round(b - a, 1)}
        a, b = old[key].get("gpu_stages"), new[key].get("gpu_stages")
        if a and b:
            # 0.005ms 가 안 되는 단계는 로그에 없다.
            row["gpu_stages"] = {stage: {"before": a.get(stage, 0), "after": b.get(stage, 0), "change": round(b.get(stage, 0) - a.get(stage, 0), 2)} for stage in {**a, **b}}
        rows.append(row)
    return {"matched": rows, "only_before": [name(key) for key in old if key not in new], "only_after": [name(key) for key in new if key not in old]}


def compare(before, after):
    old, new = conditions(before), conditions(after)
    return {
        "before": before["log"],
        "after": after["log"],
        "condition_differences": {key: {"before": old.get(key), "after": new.get(key)} for key in {**old, **new} if old.get(key) != new.get(key)},
        "rooms": paired(before["rooms"], after["rooms"], ROOM_METRICS),
        "crossings": paired(before["crossings"], after["crossings"], CROSSING_METRICS),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", nargs="+", type=Path)
    parser.add_argument("--top", type=int, default=5, help="로그별 느린 프레임 표본 수")
    parser.add_argument("--compare", action="store_true", help="로그 둘(전, 후)을 같은 구역끼리 견준다")
    args = parser.parse_args()
    if args.top < 1:
        parser.error("--top은 1 이상이어야 합니다.")
    if args.compare and len(args.logs) != 2:
        parser.error("--compare에는 로그 둘이 필요합니다.")
    try:
        reports = [summarize(path, args.top) for path in args.logs]
    except (OSError, UnicodeError) as exc:
        parser.error(str(exc))
    print(json.dumps(compare(*reports) if args.compare else reports, ensure_ascii=False, indent=2))
    return 0 if all(r["rooms"] or r["crossings"] or r["slowest_samples"] or r["dips"] for r in reports) else 1


if __name__ == "__main__":
    raise SystemExit(main())
