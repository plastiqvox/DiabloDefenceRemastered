# 주인공 시전 그림에서 원작 효과(번개·불·마법 빛)를 걷어낸 몸 동작을 만든다(2026-11-23 — 시전 효과는 게임 엔진 효과·광원이 그린다).
# 시전 세 동작(cast_lightning·cast_magic·cast_fire)은 같은 몸 동작에 효과만 다르므로, 두 동작 이상이 같은 픽셀 = 몸.
# 효과가 있던 자리는 몸 안이면 이웃 색으로 메우고, 그림자 자리는 그림자로 메운다. 몸과 떨어진 작은 조각(남은 효과)은 지운다.
# 결과는 겉모습마다 1배 아틀라스 <겉모습>cc.png·json(동작 cast) + inventory.json — RemasterSprites 의 원본으로 넣어 4배로 만든다(README).
# 실행: uv run --no-project --with pillow --with numpy --with scipy python -I clean_cast.py <Assets> <출력 폴더> [겉모습 …]
import json, os, sys
import numpy as np
from PIL import Image
from scipy import ndimage

A, OUT = sys.argv[1], sys.argv[2]
LOOKS = sys.argv[3:] or "sln slu slt smn smu smt shn shu sht".split()

def clean_look(look):
    meta = json.load(open(f"{A}/d1/hero/{look}.json", encoding="utf-8"))
    pages = {}
    def page(p):
        if p not in pages:
            pages[p] = np.array(Image.open(f"{A}/d1/hero/{look}" + ("" if p == 0 else f"_p{p+1}") + ".png").convert("RGBA")).astype(np.int16)
        return pages[p]
    acts = ["cast_lightning", "cast_magic", "cast_fire"]
    a0 = meta["actions"]["cast_lightning"]; cw, ch = a0["cell"]; F = a0["frames"]; D = a0["directions"]
    def cell(act, d, f):
        p, x, y, w, h, ox, oy = meta["actions"][act]["rects"][d * F + f]
        img = np.zeros((ch, cw, 4), np.int16)
        if w: img[oy:oy+h, ox:ox+w] = page(p)[y:y+h, x:x+w]
        return img
    def shadow(px): return (px[...,0] == 0) & (px[...,1] == 0) & (px[...,2] == 0) & (px[...,3] > 0) & (px[...,3] < 255)
    def lightning_like(px):
        r, g, b, a = px[..., 0], px[..., 1], px[..., 2], px[..., 3]
        mn = np.minimum(np.minimum(r, g), b); mx = np.maximum(np.maximum(r, g), b)
        return (((b > r + 10) & (b >= g)) | ((mn > 150) & (mx - mn < 60))) & (a > 0)
    def effectish(px, pink_rule=True):
        r, g, b, a = px[..., 0], px[..., 1], px[..., 2], px[..., 3]
        blue = (b > r + 10) & (b >= g)
        white = np.minimum(np.minimum(r, g), b) > 170
        fire = (r > 180) & (g > 90) & (b < 90) & (g > b + 40)
        pink = (r > 160) & (g > 100) & (b > 100)   # 빨간 옷 위에 겹친 번개(옷 빨강은 g·b 가 낮다)
        return (blue | white | fire | (pink & pink_rule) | lightning_like(px)) & (a > 0)
    def spread(px, target, solid, rounds=8):
        for _ in range(rounds):
            if not target.any(): break
            acc = np.zeros(px.shape, np.int32); cnt = np.zeros(px.shape[:2], np.int32)
            for dy, dx in ((1,0),(-1,0),(0,1),(0,-1)):
                ok = np.roll(np.roll(solid, dy, 0), dx, 1); sh = np.roll(np.roll(px, dy, 0), dx, 1)
                acc[ok] += sh[ok]; cnt += ok
            m = target & (cnt > 0)
            px[m] = (acc[m] / cnt[m][:, None]).astype(np.int16)
            solid = solid | m; target = target & ~m
        return px
    result = {}; holes_total = 0
    for d in range(D):
        for f in range(F):
            L, M, Fi = (cell(a, d, f) for a in acts)
            out_px = np.zeros_like(L); hole = np.ones(L.shape[:2], bool)
            for cond, src in ((np.all(L == M, -1), L), (np.all(L == Fi, -1), L), (np.all(M == Fi, -1), M)):
                m = cond & hole; out_px[m] = src[m]; hole &= ~cond
            for src in (L, M):
                m = hole & ~effectish(src) & ~shadow(src) & (src[..., 3] == 255); out_px[m] = src[m]; hole &= ~m
            out_px[hole] = 0
            bad = lightning_like(out_px) & ~(np.all(L == M, -1) & np.all(L == Fi, -1))   # 두 효과가 같은 팔레트 색으로 겹친 자리(셋 다 같으면 몸)
            out_px[bad] = 0; hole |= bad
            # 몸과 떨어진 작은 덩어리(남은 효과 조각) 지우기
            lab, n = ndimage.label(out_px[..., 3] > 0)
            if n > 1:
                sizes = ndimage.sum(np.ones_like(lab), lab, range(1, n + 1))
                small = np.isin(lab, [i + 1 for i, sz in enumerate(sizes) if sz < 12])
                out_px[small] = 0
            touched = hole & ((L[...,3] > 0) | (M[...,3] > 0) | (Fi[...,3] > 0))   # 효과가 있던 자리만 메움
            solid = out_px[..., 3] == 255
            body = ndimage.binary_fill_holes(ndimage.binary_closing(solid, iterations=1))
            out_px = spread(out_px, touched & body & ~solid, solid)
            sh = shadow(out_px)
            sh_area = ndimage.binary_closing(sh | (out_px[...,3] == 255), iterations=2) & ~(out_px[...,3] == 255)
            need = sh_area & (out_px[...,3] == 0) & touched
            if sh.any():
                out_px[need] = [0, 0, 0, int(np.median(out_px[sh][:, 3]))]
            result[(d, f)] = out_px; holes_total += int(touched.sum())
    return meta, cw, ch, F, D, result, holes_total

def write_atlas(look, cw, ch, F, D, frames):
    page = Image.new("RGBA", (F * cw, D * ch)); rects = []
    for d in range(D):
        for f in range(F):
            im = Image.fromarray(frames[(d, f)].astype(np.uint8)); bb = im.getbbox()
            if bb is None: rects.append([0, 0, 0, 0, 0, 0, 0]); continue
            x0, y0, x1, y1 = bb; px, py = f * cw + x0, d * ch + y0
            page.paste(im.crop(bb), (px, py)); rects.append([0, px, py, x1 - x0, y1 - y0, x0, y0])
    os.makedirs(f"{OUT}/d1/hero", exist_ok=True)
    page.save(f"{OUT}/d1/hero/{look}cc.png")
    json.dump({"format": 3, "pages": [[page.width, page.height]], "actions": {"cast": {"cell": [cw, ch], "directions": D, "frames": F, "rects": rects}}},
              open(f"{OUT}/d1/hero/{look}cc.json", "w", encoding="utf-8"))

inv = {"assets": []}
for look in LOOKS:
    meta, cw, ch, F, D, frames, touched = clean_look(look)
    write_atlas(look, cw, ch, F, D, frames)
    inv["assets"].append({"file": f"d1/hero/{look}cc.png"})
    print(look, "frames", len(frames), "touched", touched, flush=True)
json.dump(inv, open(f"{OUT}/inventory.json", "w", encoding="utf-8"), indent=1)
