"""DiabloDefenceRemastered의 두 자세를 같은 논리 좌표에서 비교한다. 원본은 읽기만 한다."""

import argparse
import csv
import json
import sys
from pathlib import Path

from PIL import Image


def measure(pose):
    file, action, frame, px, py, density = pose
    path = Path(file)
    frame, px, py, density = map(int, (frame, px, py, density))
    meta = json.loads(path.read_text(encoding="utf-8-sig"))
    clip = meta["actions"][action]
    frames, dirs = clip["frames"], clip["directions"]
    if not 1 <= frame <= frames or density < 1:
        raise ValueError(f"{action} 프레임은 1~{frames}, 배율은 양의 정수여야 함")
    if dirs < 1 or len(clip["rects"]) != dirs * frames:
        raise ValueError(f"{path} 동작의 방향·프레임 수 불일치")

    # 같은 페이지의 방향을 모아 고해상도 PNG를 한 번만 읽는다.
    pages = {}
    for d in range(dirs):
        page, *rect = clip["rects"][d * frames + frame - 1]
        if not 0 <= page < len(meta["pages"]):
            raise ValueError(f"{path} 방향 {d} 페이지 번호 오류")
        pages.setdefault(page, []).append((d, rect))

    result = [None] * dirs
    for page, entries in pages.items():
        suffix = f"_p{page + 1}" if page else ""
        with Image.open(path.with_name(path.stem + suffix + ".png")) as sheet:
            if sheet.size != tuple(meta["pages"][page]) or "A" not in sheet.getbands():
                raise ValueError(f"{sheet.filename} 시트 크기 또는 알파 채널 확인 필요")
            for d, (x, y, w, h, ox, oy) in entries:
                if min(x, y) < 0 or min(w, h) <= 0 or x + w > sheet.width or y + h > sheet.height:
                    raise ValueError(f"{path} 방향 {d} 빈 칸 또는 페이지 경계 초과")
                alpha = sheet.crop((x, y, x + w, y + h)).getchannel("A")
                mask = alpha.point(lambda a: 255 if a > 105 else 0)
                bounds = mask.getbbox()
                if not bounds:
                    raise ValueError(f"{path} 방향 {d} 측정 가능한 픽셀이 없음")
                bottom = (oy + bounds[3] - py) / density
                # 등록선 위아래 4 논리 px. 공중 자세에서 무릎을 발로 세지 않는다.
                lo, hi = max(0, py - oy - 4 * density), min(h, py - oy + 4 * density)
                band = mask.crop((0, lo, w, hi)).getbbox() if lo < hi else None
                center = span = None
                if band:
                    center = (ox + (band[0] + band[2]) / 2 - px) / density
                    span = (band[2] - 1 - band[0]) / density
                result[d] = bottom, center, span
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ("--a", "--b"):
        parser.add_argument(flag, required=True, nargs=6,
                            metavar=("JSON", "ACTION", "FRAME1", "PIVOT_X", "PIVOT_Y", "DENSITY"))
    args = parser.parse_args()
    try:
        a, b = measure(args.a), measure(args.b)
        if len(a) != len(b):
            raise ValueError("두 동작의 방향 수가 다름")
    except (OSError, KeyError, IndexError, ValueError, TypeError) as exc:
        parser.error(str(exc))

    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow(["dir", "bottom_a", "bottom_b", "center_a", "center_b", "span_a", "span_b"])
    for d, pair in enumerate(zip(a, b)):
        values = (v for metric in zip(*pair) for v in metric)
        writer.writerow([d, *("" if v is None else round(v, 3) for v in values)])


if __name__ == "__main__":
    main()
