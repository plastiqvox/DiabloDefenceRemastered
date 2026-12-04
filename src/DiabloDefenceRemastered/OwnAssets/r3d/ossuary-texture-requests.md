# 납골당 소품 질감 요청 (2026-12-04)

액트 1 이름을 대성당 → 납골당으로 바꾸며 3D 방에 더할 소품의 질감. 소품 모양은 `tools/Room3D/export_room.py` 가 Blender 에서 짓고, 질감만 따로 만든다(기존 성당 질감과 같은 방식 — `texture-manifest.json`).

**진행(2026-12-04):** 다섯 가지 모두 받음(질감 네 쌍 1254² + `texture-manifest.json` 항목, 무늬 1024²). 주술진 무늬는 게임에 붙임(`WorldRenderer` 촛불 주술진 — gdd 47.1 그림). 질감 네 쌍은 아직 어느 방 메시도 쓰지 않는다 — 납골당 소품(`export_room.py`)을 지을 때 붙인다.

## 넣는 자리

- 질감마다 `OwnAssets/r3d/tex/<이름>/diff.png`(색) · `nor.png`(법선). 정사각, 2048 또는 1254 그대로.
- 프롬프트·생성 출처는 같은 폴더에 `diff.prompt.txt` 로 둔다.
- 법선 맵은 색 질감을 첫 그림으로 넣고 맨 아래 **법선 프롬프트**로 만든다(재질 설명 한 줄만 바꿈).

## 만들 것

| 이름 | 쓰는 곳 | 필수 |
|---|---|---|
| `bone_stack` | 벽 납골 선반·벽감(해골·긴 뼈가 빽빽이 쌓인 면) | 필수 |
| `bone_pile` | 바닥 뼈 무더기·흙과 섞인 뼛조각 | 필수 |
| `burial_shroud` | 시신을 덮은 수의·관 위 천 | 필수 |
| `candle_wax` | 촛대 무리·흘러내린 촛농 덩어리 | 있으면 좋음 |

관(나무)·쇠 장식은 기존 `dark_wooden_planks`·`rusty_metal_04` 를 쓴다.

### 주술진 무늬 `ritual_sigil` (버프 등불 → 촛불 주술진, 2026-12-04)

방 등불을 바닥 주술진 + 꼭짓점 촛불 다섯으로 바꾼다. 진 안에 서 있으면 촛불이 하나씩 붙고(켜는 시간 ÷ 5마다), 나가면 하나씩 꺼지며, 다 켜지면 무늬가 버프 색으로(저주면 붉게) 빛난다.
질감이 아니라 바닥에 겹쳐 그리는 그림 한 장이다 — `OwnAssets/objects/ritual_sigil.png`(투명 배경 PNG, 흰 선, 1024×1024). 색은 게임이 칠한다. 실제 종교 상징(다비드 별·오망성·십자가 등)은 쓰지 않는다.

```
Use case: game-ready decal
Asset type: a single top-down magic circle decal for a dark fantasy ossuary floor, to be tinted and made to glow by the game engine.
Primary request: An original arcane ritual circle seen exactly from above: two thin concentric outer rings with a band of small invented angular rune glyphs between them, five evenly spaced small round candle seats on the outer ring (at 72-degree intervals, one at the top), thin lines connecting the candle seats into an irregular five-point web that is NOT a pentagram or star, and a small closed eye-like sigil in the center. Hand-scratched chalk-and-bone-dust line quality, slightly uneven but symmetric overall. Must NOT contain any real religious or cultural symbol: no Star of David, no hexagram, no pentagram, no cross, no crescent, no swastika, no real alphabet or readable letters.
Output: pure white lines on a fully TRANSPARENT background (PNG with alpha), 1024x1024, circle centered and touching the canvas edges with a small margin, no shading, no color, no glow, no shadow, no texture fill, no text, no watermark, no perspective.
```

## 공통 꼬리말 (색 질감 프롬프트 끝에 그대로 붙임)

```
Output: a single square 2048x2048 texture swatch filling the ENTIRE canvas, no margins, no labels, no text or watermark. This is a real material texture asset, NOT a room rendering, NOT an illustration in perspective. Flat orthographic material scan. Seamlessly periodic in BOTH axes: left/right and top/bottom edges must join naturally, with features continuing across borders. Avoid any compositional center, large unique stain, border, vignette, frame or bright hotspot. Neutral even cross-polarized diffuse capture: NO directional lighting, cast shadows, contact shadow gradients, specular reflections, baked ambient occlusion or tone-mapping. All lighting is added by the game. Detailed natural grain without oversharpened white edges. Desaturated realistic dark-fantasy palette with readable midtones.
```

## 색 질감 프롬프트

### bone_stack

```
Use case: stylized-concept
Asset type: production tileable base-color/albedo texture for a real-time 3D dark fantasy ossuary game.
Primary request: A flat wall face of an underground ossuary, densely stacked human bones seen straight-on: tightly packed rows of long-bone ends (round knobby femur and humerus heads) with occasional rows of skulls facing outward, all fitted together like masonry. Old dry bone, ivory to yellowed gray-brown, dusty, some chipped and cracked, dark gaps between bones. Rows roughly horizontal with natural irregularity, consistent physical scale (a skull about 1/10 of the swatch width). No blood, no gore, no flesh, no symbols, no candles, no stone frame.
```

### bone_pile

```
Use case: stylized-concept
Asset type: production tileable base-color/albedo texture for a real-time 3D dark fantasy ossuary game.
Primary request: Top-down orthographic view of a loose heap of old scattered human bones mixed with gray dust and small stone grit: broken ribs, long bones, vertebrae, jaw fragments, a few small skull pieces, randomly overlapping. Dry ivory to gray-brown bone, darker dusty soil between pieces. Even density everywhere, no single dominant skull, consistent scale. No blood, no gore, no flesh, no symbols.
```

### burial_shroud

```
Use case: stylized-concept
Asset type: production tileable base-color/albedo texture for a real-time 3D dark fantasy ossuary game.
Primary request: Flat orthographic swatch of an old coarse linen burial shroud cloth. Loose plain weave, frayed threads, faded off-white to grimy gray-beige, uneven grime and dust stains, small moth holes and thin tears, faint fold creases only as color variation. Matte and dry. No blood, no symbols, no embroidery, no strong wrinkles or shading.
```

### candle_wax

```
Use case: stylized-concept
Asset type: production tileable base-color/albedo texture for a real-time 3D dark fantasy ossuary game.
Primary request: Flat orthographic swatch of old accumulated candle wax: layered drips and pooled solidified wax, creamy ivory to dirty yellowed beige with soot-gray streaks and embedded dust. Matte, slightly waxy grain. No candles, no flames, no wick, no holder, no symbols.
```

## 법선 프롬프트 (색 질감을 첫 그림으로 넣고, `Material:` 줄만 질감에 맞게)

```
Use case: precise-object-edit
Asset type: a tangent-space OpenGL RGB normal map paired with the provided albedo image for a real-time 3D material.
Image 1 is the exact UV-aligned source albedo. Convert only its surface relief into a technical RGB tangent-space normal map. Preserve ALL features at the same image coordinates and SAME square framing.
Material: <bone_stack: rounded bone ends and domed skulls bulging out, deep dark gaps between bones | bone_pile: rounded overlapping bones raised above a flat dusty ground | burial_shroud: fine woven cloth texture, soft shallow folds, thin frayed threads | candle_wax: soft rounded drips and pooled wax layers>
The result must be a REAL normal texture: flat areas RGB(128,128,255); red encodes local +X slope; GREEN UP/OpenGL +Y; blue remains predominantly bright (roughly 230-255), and vectors are normalized. Uniform flat surfaces are neutral lavender-blue. Do NOT produce a blue-tinted photograph. Remove every albedo color and every illumination/shadow/specular component. Normal vectors represent GEOMETRY only, never light direction. Keep restrained microrelief for the game's existing normal strength 1.2. No dramatic inflated shapes or noisy neon rainbow. Tileable seamless wrap on both axes, preserving exact edge layout of Image 1. Entire canvas filled; no text, label, borders, legend, checkerboard, vignette, transparency, or scene. Output ONLY the normal map.
```
