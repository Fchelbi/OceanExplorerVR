# Pollution_Demo — performance (Unity Editor, Stats values)

## BEFORE — 2026-12-24 21:42
Scene: Pollution_Demo | Quality level: Mobile | URP asset: Mobile_RPAsset | Build target: Android | Frames: 9674 (with Stats: 9674)

| Measure | Average | Worst |
|---|---|---|
| FPS (Unity Editor on Mac) | 597.8 | 0.2 |
| Frame time (ms) | 1.67 | 6213.38 |
| Batches (draw calls) | 488 | 490 |
| SetPass calls | 60 | 61 |
| Triangles | 394659 | 394739 |
| Vertices | 378638 | |
| Shadow casters | 255 | |

## AFTER — 2026-12-24 21:46
Scene: Pollution_Demo | Quality level: Mobile | URP asset: Pollution_Quest_RPAsset | Build target: Android | Frames: 4218 (with Stats: 4218)

| Measure | Average | Worst |
|---|---|---|
| FPS (Unity Editor on Mac) | 290.7 | 0.2 |
| Frame time (ms) | 3.44 | 4163.90 |
| Batches (draw calls) | 274 | 279 |
| SetPass calls | 35 | 35 |
| Triangles | 147463 | 147672 |
| Vertices | 145385 | |
| Shadow casters | 55 | |

## Before / after summary (Pollution_Demo, Android build target, same view)

| Measure (Stats window) | Before | After | Change |
|---|---|---|---|
| Batches (draw calls) | 488 | 274 | −44 % |
| SetPass calls | 60 | 35 | −42 % |
| Triangles | 394 659 | 147 463 | −63 % |
| Vertices | 378 638 | 145 385 | −62 % |
| Shadow casters | 255 | 55 | −78 % |

What changed: own URP asset for this scene (MSAA 4x, shadows 2048 / 50 m / 2 cascades, soft shadows off,
4 per-pixel lights without shadows), Volume reduced to Color Adjustments + Tonemapping Neutral,
baked lighting (Subtractive, 30 texels, 2 lightmaps), 289 static objects (static batching), Lightmap UVs.
FPS in the Unity Editor on a Mac is not meaningful for the Quest: measure FPS on the headset with OVR Metrics Tool.

## AFTER — 2026-12-24 23:03
Scene: Pollution_Demo | Quality level: Mobile | URP asset: Pollution_Quest_RPAsset | Build target: Android | Frames: 7708 (with Stats: 7708)

| Measure | Average | Worst |
|---|---|---|
| FPS (Unity Editor on Mac) | 512.8 | 0.2 |
| Frame time (ms) | 1.95 | 4018.09 |
| Batches (draw calls) | 539 | 550 |
| SetPass calls | 40 | 40 |
| Triangles | 152052 | 152571 |
| Vertices | 156703 | |
| Shadow casters | 78 | |

## AFTER — 2026-12-29 23:20
Scene: Pollution_Demo | Quality level: Mobile | URP asset: Pollution_Quest_RPAsset | Build target: Android | Frames: 9027 (with Stats: 9027)

| Measure | Average | Worst |
|---|---|---|
| FPS (Unity Editor on Mac) | 591.9 | 0.2 |
| Frame time (ms) | 1.69 | 5268.02 |
| Batches (draw calls) | 338 | 338 |
| SetPass calls | 36 | 36 |
| Triangles | 131934 | 131934 |
| Vertices | 139726 | |
| Shadow casters | 109 | |
