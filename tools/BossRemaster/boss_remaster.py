"""보스 리마스터 — 디자인 색 + AI 4배(2026-11-25 사용자 "로트피스트·블랙애시가 픽셀 뻥튀기처럼 보임", "리마스터 픽셀로 가자, 약간 디자인 변형을 가하고", "레오릭은?").

중간 보스는 일반 좀비·해골 궁수 리마스터본(원작 변종 색을 그대로 AI 확대 — 큰 색 덩어리)을 1.5~1.6배로 키워 그려 "일반 몬스터 뻥튀기" 로 보였다.
보스 변종 그림판만 원작 1배 프레임에서 다시 만든다:

1. 몸(알파 255)에 보스마다 디자인 색(밝기 → 색 줄기)을 입힌다 — 로트피스트 = 썩어 부푼 잿빛 초록·보라 살과 누런 독 물집, 블랙애시 = 그을린 뼈와 불씨. 레오릭은 색 그대로.
2. 색과 윤곽을 나눈다(tools/RemasterSprites 와 같은 생각 — 확대 프로그램의 알파 처리는 프레임마다 들쭉날쭉했다):
   색 = 몸 색을 빈칸으로 번지게 칠한 불투명 그림을 Real-ESRGAN(realesrgan-x4plus-anime — 일반 몬스터의 x4plus 보다 선이 또렷)으로 4배,
   윤곽 = 몸 마스크를 Scale2x 두 번(픽셀 아트용 — 대각 계단만 다듬음) → 살짝 흐림.
3. 그림자(알파 128 검정)는 4배 최근접 → 흐림 → 반투명(0.5) 검정으로 몸 아래에.
4. 리마스터 팩의 같은 변종 그림판(Assets/remaster/d1/monsters/<이름>[_pN]@<변종>.png)의 그 프레임 칸에 덮어쓰고 overlay.json 의 크기·sha256 을 고친다.

칸 자리는 리마스터 그림판 정의(remaster/.../<이름>.json — 1배 칸의 정확히 4배)를 그대로 쓴다. 원작 1배 파일은 읽기만 한다.
Real-ESRGAN 은 저장소 밖(공식 Windows 판 v0.2.5.0 — tools/DiabloAssetImporter/Table/upscale.json 의 해시와 같은 배포판).

실행(저장소 뿌리에서, 작업 폴더는 비어 있는 새 폴더):
    uv run --no-project --with pillow --with numpy python -I tools/BossRemaster/boss_remaster.py <Assets 폴더> <Real-ESRGAN 폴더> <작업 폴더>
"""

import hashlib
import json
import os
import subprocess
import sys

import numpy as np
from PIL import Image, ImageFilter

MODEL = "realesrgan-x4plus-anime"
PAD = 8   # 프레임 둘레 빈칸(확대가 가장자리를 자르지 않게)


# ── 디자인(1배 RGB 0..1 → RGB 0..1) ─────────────────────────────

def _lum(rgb):
    return rgb[..., 0] * 0.299 + rgb[..., 1] * 0.587 + rgb[..., 2] * 0.114


def _ramp(t, stops):
    """밝기 t(0..1)를 색 줄기 stops[(t, (r, g, b))] 로."""
    xs = [s[0] for s in stops]
    out = np.zeros(t.shape + (3,), np.float32)
    for c in range(3):
        out[..., c] = np.interp(t, xs, [s[1][c] / 255.0 for s in stops])
    return out


def _hue_sat(rgb):
    mx = rgb.max(-1)
    mn = rgb.min(-1)
    d = mx - mn
    sat = np.where(mx > 1e-6, d / np.maximum(mx, 1e-6), 0.0)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    hue = np.zeros_like(mx)
    m = d > 1e-6
    rr = m & (mx == r)
    gg = m & (mx == g) & ~rr
    bb = m & ~rr & ~gg
    hue[rr] = ((g - b)[rr] / d[rr]) % 6
    hue[gg] = (b - r)[gg] / d[gg] + 2
    hue[bb] = (r - g)[bb] / d[bb] + 4
    return hue / 6.0, sat


def rotfeast(rgb):
    """굶주린 로트피스트: 원작 변종의 붉은 얼룩 → 누런 초록 독 물집, 나머지 살 → 썩은 보라(어두움)·잿빛 초록(중간)·창백한 누런 살(밝음)."""
    lum = _lum(rgb)
    hue, sat = _hue_sat(rgb)
    red = ((hue < 0.06) | (hue > 0.94)) & (sat > 0.45)
    flesh = _ramp(np.clip(lum * 1.15, 0, 1), [(0.0, (20, 14, 24)), (0.2, (52, 36, 58)), (0.4, (84, 86, 66)),
                                               (0.62, (122, 128, 92)), (0.85, (170, 170, 126)), (1.0, (200, 196, 150))])
    blister = _ramp(np.clip(lum * 1.6, 0, 1), [(0.0, (54, 62, 20)), (0.45, (120, 150, 36)), (0.8, (176, 200, 62)), (1.0, (222, 236, 120))])
    return np.where(red[..., None], blister, flesh)


def blackash(rgb):
    """불타는 블랙애시: 뼈 → 그을린 잿빛 갈색, 밝은 자리(뼈 모서리·관절·눈) → 불씨(주황 → 노랑)."""
    lum = _lum(rgb)
    t = np.clip((lum - 0.05) / 0.85, 0, 1)
    return _ramp(t, [(0.0, (16, 10, 10)), (0.25, (50, 36, 30)), (0.45, (92, 70, 56)), (0.58, (128, 96, 72)),
                     (0.7, (200, 96, 30)), (0.82, (250, 150, 50)), (0.92, (255, 210, 110)), (1.0, (255, 240, 180))])


BOSSES = [
    # (그림 이름, 변종, 디자인 — None 이면 색 그대로)
    ("zombie", "eth", rotfeast),       # 굶주린 로트피스트(×1.6)
    ("skelbow", "bashtb", blackash),   # 불타는 블랙애시(×1.5)
    ("sking", "genrl", None),          # 해골왕 레오릭(×1 — 원래 큰 그림, 같은 방식으로 맞춤)
]


def scale2x(m):
    """Scale2x(AdvMAME2x) — 값 배열을 섞지 않고 2배(대각 계단만 다듬음)."""
    p = np.pad(m, 1, mode="constant", constant_values=0)
    e, b, h, d, f = p[1:-1, 1:-1], p[:-2, 1:-1], p[2:, 1:-1], p[1:-1, :-2], p[1:-1, 2:]
    out = np.empty((m.shape[0] * 2, m.shape[1] * 2), m.dtype)
    out[0::2, 0::2] = np.where((b == d) & (b != f) & (d != h), d, e)
    out[0::2, 1::2] = np.where((b == f) & (b != d) & (f != h), f, e)
    out[1::2, 0::2] = np.where((d == h) & (d != b) & (h != f), d, e)
    out[1::2, 1::2] = np.where((h == f) & (d != h) & (b != f), f, e)
    return out


def bleed(rgb, mask, steps=PAD + 2):
    """몸 색을 빈칸으로 번지게(확대가 가장자리에 검은 테를 끌어들이지 않게) — 이웃 몸 색의 평균을 한 칸씩."""
    rgb = rgb.copy()
    known = mask.copy()
    for _ in range(steps):
        acc = np.zeros_like(rgb)
        cnt = np.zeros(mask.shape, np.float32)
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)):
            k = np.roll(known, (dy, dx), (0, 1))
            acc += np.roll(rgb, (dy, dx), (0, 1)) * k[..., None]
            cnt += k
        grow = ~known & (cnt > 0)
        rgb[grow] = acc[grow] / cnt[grow][..., None]
        known = known | grow
    return rgb


def page_file(name, page, variant):
    return f"{name}{'' if page == 0 else f'_p{page + 1}'}@{variant}.png"


def frames_of(src_dir, dst_dir, name):
    """(동작, 번호, 1배 칸, 4배 칸) — 빈 칸은 뺌."""
    with open(os.path.join(src_dir, name + ".json"), encoding="utf-8") as fh:
        one = json.load(fh)
    with open(os.path.join(dst_dir, name + ".json"), encoding="utf-8") as fh:
        four = json.load(fh)
    for action, a1 in one["actions"].items():
        a4 = four["actions"][action]
        if len(a1["rects"]) != len(a4["rects"]):
            raise SystemExit(f"{name}.{action}: 칸 수가 다르다({len(a1['rects'])} / {len(a4['rects'])})")
        for i, (r1, r4) in enumerate(zip(a1["rects"], a4["rects"])):
            if tuple(r4[3:5]) != (r1[3] * 4, r1[4] * 4):
                raise SystemExit(f"{name}.{action}: 4배 칸이 아니다 {r1} / {r4}")
            if r1[3] and r1[4]:
                yield action, i, r1, r4


def main(assets, esrgan, work):
    src_dir = os.path.join(assets, "d1", "monsters")
    dst_dir = os.path.join(assets, "remaster", "d1", "monsters")
    inp = os.path.join(work, "in")
    outp = os.path.join(work, "out")
    os.makedirs(inp, exist_ok=True)
    os.makedirs(outp, exist_ok=True)

    # 1. 디자인 색을 입힌 1배 몸(그림자 뺌)을 프레임마다 한 장씩
    for name, variant, design in BOSSES:
        pages = {}
        for action, i, r1, _ in frames_of(src_dir, dst_dir, name):
            p, x, y, w, h = r1[:5]
            if p not in pages:
                pages[p] = np.asarray(Image.open(os.path.join(src_dir, page_file(name, p, variant))).convert("RGBA"))
            crop = pages[p][y:y + h, x:x + w]
            body = crop[..., 3] == 255
            rgb = crop[..., :3].astype(np.float32) / 255.0
            if design is not None:
                rgb = np.where(body[..., None], design(rgb), rgb)
            full = np.zeros((h + PAD * 2, w + PAD * 2, 3), np.float32)
            mask = np.zeros(full.shape[:2], bool)
            full[PAD:PAD + h, PAD:PAD + w] = rgb
            mask[PAD:PAD + h, PAD:PAD + w] = body
            full = bleed(full, mask)
            Image.fromarray(np.clip(full * 255.0 + 0.5, 0, 255).astype(np.uint8), "RGB").save(os.path.join(inp, f"{name}@{variant}.{action}.{i:03d}.png"))

    # 2. Real-ESRGAN 4배
    exe = os.path.join(esrgan, "realesrgan-ncnn-vulkan.exe")
    subprocess.run([exe, "-i", inp, "-o", outp, "-n", MODEL, "-s", "4", "-t", "128", "-f", "png"], check=True,
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    # 3·4. 그림자와 합쳐 리마스터 그림판 칸에
    written = []
    for name, variant, _ in BOSSES:
        src_pages = {}
        dst_pages = {}
        n = 0
        for action, i, r1, r4 in frames_of(src_dir, dst_dir, name):
            p1, x1, y1, w1, h1 = r1[:5]
            p4, x4, y4, w4, h4 = r4[:5]
            if p1 not in src_pages:
                src_pages[p1] = np.asarray(Image.open(os.path.join(src_dir, page_file(name, p1, variant))).convert("RGBA"))
            if p4 not in dst_pages:
                dst_pages[p4] = np.array(Image.open(os.path.join(dst_dir, page_file(name, p4, variant))).convert("RGBA"))
            crop = src_pages[p1][y1:y1 + h1, x1:x1 + w1]
            body = crop[..., 3] == 255
            shadow = (crop[..., 3] > 0) & ~body
            color = np.asarray(Image.open(os.path.join(outp, f"{name}@{variant}.{action}.{i:03d}.png")).convert("RGB"), np.float32) / 255.0
            color = color[PAD * 4:PAD * 4 + h4, PAD * 4:PAD * 4 + w4]
            edge = Image.fromarray(scale2x(scale2x(body.astype(np.uint8) * 255)))
            ba = np.asarray(edge.filter(ImageFilter.GaussianBlur(0.7)), np.float32) / 255.0
            sh = Image.fromarray(np.kron(shadow.astype(np.uint8), np.ones((4, 4), np.uint8)) * 255)
            sa = np.asarray(sh.filter(ImageFilter.GaussianBlur(2)), np.float32) / 255.0 * 0.5
            a = ba + sa * (1 - ba)
            rgb = np.where(a[..., None] > 1e-6, color * ba[..., None] / np.maximum(a, 1e-6)[..., None], 0)
            frame = np.dstack([rgb, a])
            dst_pages[p4][y4:y4 + h4, x4:x4 + w4] = np.clip(frame * 255.0 + 0.5, 0, 255).astype(np.uint8)
            n += 1
        for p, arr in dst_pages.items():
            Image.fromarray(arr).save(os.path.join(dst_dir, page_file(name, p, variant)), compress_level=6)
            written.append(f"d1/monsters/{page_file(name, p, variant)}")
        print(f"{name}@{variant}: 프레임 {n}, 그림판 {len(dst_pages)}")

    # overlay.json 의 크기·sha256 을 새 파일로(게임은 목록과 배율만 읽지만 팩 검증과 어긋나지 않게)
    overlay_path = os.path.join(assets, "remaster", "overlay.json")
    with open(overlay_path, encoding="utf-8") as fh:
        overlay = json.load(fh)
    for e in overlay.get("files") or []:
        if isinstance(e, dict) and e.get("path") in written:
            data = open(os.path.join(assets, "remaster", *e["path"].split("/")), "rb").read()
            e["size"] = len(data)
            e["sha256"] = hashlib.sha256(data).hexdigest()
    with open(overlay_path, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(overlay, fh, ensure_ascii=False, indent=2)
        fh.write("\n")
    print(f"그림판 {len(written)} 장을 썼다")


if __name__ == "__main__":
    if len(sys.argv) != 4:
        raise SystemExit("사용: boss_remaster.py <Assets 폴더> <Real-ESRGAN 폴더> <작업 폴더>")
    main(sys.argv[1], sys.argv[2], sys.argv[3])
