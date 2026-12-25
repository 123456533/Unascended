# Spike results: baseline test

Measured results for `docs/design/baseline-test.md`, one step at a time. Write only what was measured or checked. Mark anything not measured as "not measured".

Dev machine: RTX 3070 Ti (8 GB VRAM), i9-12900H, 16 GB RAM. Unity 6000.7.1f1, URP 17.7.0.

## Step 1: build the chunk hierarchy and render the tower (baseline, 2026-12-21)

Status: done. This is the starting point the later steps are compared against.

What the scene holds (`Assets/Scenes/BaselineTest.unity`):
- Main Camera at (0, 12, -30), looking 5.71° down, 60° field of view. Directional Light.
- `TowerSpawner` at the origin. In Play mode it builds the tower from `Data/Towers/BaselineTower.asset` and a 40 m x 40 m x 1 m floor.

Tower numbers (from code and automated tests):

| Item | Value |
|---|---|
| Shape | Hollow 12-sided ring, 20 m tall, 6 m across the flats, 1 m walls |
| Layers | 10 layers of 2 m (12 slabs on even layers, 24 on odd layers) |
| Slabs (top-level chunks) | 180 |
| Slab volume, total | 321.54 m³ |
| Vertices / triangles, whole tower | 4,320 / 2,160 (24 / 12 per slab) |
| Scene objects made in Play mode | 182: 1 `Tower` parent, 180 slabs, 1 floor |
| Draw setup | One mesh and one renderer per slab, material `StoneExterior` |
| Floor | One box, material `FloorPlaceholder` |
| Colliders and physics bodies | 0 (not added until Step 2) |
| Anchored slabs | 12 (layer 0) |

Owner's visual check in Play mode (2026-12-21):
- Whole tower visible from the Main Camera: yes.
- Faces flat-shaded (faceted): yes.
- Holes or missing faces: none seen.

Automated tests: EditMode, 82 of 82 passed (`tools/run-tests.ps1`, about 20 s). They include 3 that open the saved scene and check the spawner's links and that the camera frames the whole tower at 16:9 and 4:3.

Not measured yet:
- Frame rate and frame times (pass mark: average 60 fps, no frame over about 33 ms). Nothing moves yet, so this is first measured once fracture exists. A Step 1 number from the Profiler or the Game view's Stats panel could still be added as a still-scene baseline.
- Memory use.
- Draw calls / batches for 180 separate slab objects.
- Save size (no saves yet, Step 6).
- PlayMode tests: none exist yet.

Changed during this step: none of the pass/fail numbers.

## Step 3: fracture (done)

Break times read from the on-screen readout by the owner in Play mode (2026-12-23, after slice 3d2). This is the time spent on the break itself (cutting, joining, meshes, colliders, scene objects), not the whole frame.

| Hit | Pieces | Slabs | Time |
|---|---|---|---|
| Tier not stated (counts fit tier 1) | 11 | 2 | 2.3 ms |
| Tier not stated (counts fit tier 2) | 23 | 4 | 5.5 ms |
| Tier 3 | not measured | | |
| Tier 4, undamaged and broken wall | see slice 3f below | | |

### Slice 3e2: cracks turn back before undamaged slabs (2026-12-23)

Edit mode tests, not Play mode, one run each. Before → after:

| Per hit | Tier 1 | Tier 2 | Tier 3 | Tier 4 |
|---|---|---|---|---|
| Straight outline (m) | 2.52 → 0.31 | 2.68 → 0.17 | 2.80 → 0.12 | 1.71 → 0.02 |
| Straight share of outline | 43% → 6% | 31% → 2% | 21% → 1% | 9% → 0% |
| Pieces | 10.7 → 14.0 | 18.1 → 22.1 | 35.8 → 40.8 | 70.3 → 75.3 |
| Slabs broken | 2.0 → 2.0 | 3.9 → 3.9 | 8.1 → 8.1 | 17.2 → 17.2 |
| Break time with scene objects (ms) | 2.90 → 2.95 | 3.46 → 4.04 | 6.27 → 7.03 | 12.08 → 12.55 |
| Break time, shapes only (ms) | 1.11 → 2.40 | 2.12 → 3.86 | 5.01 → 7.12 | 11.07 → 13.48 |

"With scene objects" breaks one tower slab after slab. "Shapes only" uses a fresh tower for each hit and includes making its chunk list. The longest frame of one tier 4 break went from 15.2 to 17.2 ms.

The owner reported no problems in the Play check. Frame rate, memory and draw calls: see slice 3f below.

### Slice 3f: tier 4 hits in Play mode (2026-12-23)

Measured by `tools/measure-breaks.ps1`, not by hand: it plays the scene in the Editor with a pretend mouse and keyboard and reads the same counters as the Profiler. Power 1.00, 3840 x 2160, VSync off, laptop on mains power. One final run of 57 shots; the rapid shots gave the same piece counts in two earlier runs. "Frame" is the game's own part of a frame (`PlayerLoop`), without the Editor's windows.

| Limit | Result | |
|---|---|---|
| Average 60 fps or better | lowest average 108 fps (after 50 shots) | passed |
| No frame over 33 ms, first break after starting Unity | 102.4 ms (88 and 96 ms in earlier runs) | **failed** |
| No frame over 33 ms, every later break | longest 30.4 ms | passed, little room |
| Break work of 8 ms or less in one frame | 23.6 to 25.1 ms on undamaged wall | **failed** |

| Single shots | Pieces | Total break time | Most in one frame | Longest frame |
|---|---|---|---|---|
| 1, undamaged, first after starting Unity | 78 | 101.1 ms | 93.6 ms | 102.4 ms |
| 2 to 4, undamaged | 75 to 83 | 31.3 to 34.2 ms | 23.6 to 25.1 ms | 27.8 to 28.1 ms |
| 5 to 7, broken wall | 26 to 29 | 8.0 to 9.3 ms | 8.0 to 8.2 ms | 11.5 to 12.6 ms |

| Rapid shots (about 0.7 s apart) | Pieces per shot | Total break time | Most in one frame | Longest frame |
|---|---|---|---|---|
| 1 to 15 | 25 to 90 | 7.5 to 36.0 ms | 7.5 to 25.0 ms | 30.4 ms |
| 16 to 50 | 11 to 44 | 8.8 to 15.6 ms | 8.2 to 12.8 ms | 21.2 ms |

| Tower standing still | Untouched | After 7 single | After 15 rapid | After 50 rapid |
|---|---|---|---|---|
| Chunks | 180 | 482 | 766 | 1,422 |
| Average fps | 368 and 189 | 196 | 120 | 108 |
| Draw calls | 867 | 4,150 | 7,028 | 13,262 |
| SetPass calls (material or shader changes) | 18 | 22 | 27 | 34 |
| Triangles drawn | 12,418 | 48,476 | 75,188 | 139,082 |
| Mesh memory (MB) | 0.7 | 2.7 | 4.3 | 8.0 |
| C# memory (MB) | 36 | 38 | 37 | 35 |
| All Unity memory, Editor included (MB) | 1,282 and 1,351 | 1,449 | 1,529 | 1,612 |

- Frame rate varied a lot between runs: the untouched tower gave 189 to 415 fps, and the tower after 50 shots 108 to 172 fps. The cause was not looked into.
- About 9 to 10 KB of C# memory is allocated every frame, even with nothing happening. The cause was not looked into.
- Not measured: a built game (these are Editor numbers), how the time inside a break splits up, tier 3 in Play mode.

### Slices 3f1 and 3f2: warm-up and faster breaks (2026-12-23)

Same method and same shots as slice 3f, one run of 57 shots after both changes. The pieces are identical to the last bit (`SamePiecesTests`).

| Tier 4 | Before | After |
|---|---|---|
| Longest frame, first break after starting Unity (limit 33 ms) | 102.4 ms | 26.6 ms |
| Longest frame, all other breaks (limit 33 ms) | 30.4 ms | 25.7 ms |
| Break work in one frame, undamaged wall, shots 2 to 4 (limit 8 ms) | 23.6 to 25.1 ms | 13.0 to 20.4 ms (**still over**) |
| Break work in one frame, broken wall, shots 5 to 7 | 8.0 to 8.2 ms | 8.0 to 8.2 ms |
| Break work in one frame, rapid shots 1 to 15 | 7.5 to 25.0 ms | 8.1 to 16.7 ms |
| Lowest average frame rate (standing still, 1,422 chunks) | 108 fps | 110 fps |

Where the time goes in the frame of the hit (milliseconds, shots 1 to 4 on undamaged wall, one quick run each):

| Part | Before | After |
|---|---|---|
| Find what is in reach, scatter crack points | 0.7 to 1.0 | 0.6 to 0.9 |
| Cut into pieces | 4.9 to 6.8 | 2.5 to 3.1 |
| Turn cracks at seams | 1.7 to 2.6 | 1.3 to 1.9 |
| Cut again for those | 1.1 to 2.0 | 0.9 to 1.3 |
| Join across seams | 6.5 to 9.5 | 3.8 to 5.3 |
| Update the chunk list | 0.8 to 1.2 | 0.8 to 1.4 |
| Scene objects for the slab that was hit | 2.8 to 3.6 | 2.9 to 3.4 |

Times vary by several milliseconds from run to run. A built game was not measured.

## Step 4: collapse (slice 4f, 2026-12-24)

Measured by `tools/measure-breaks.ps1 -Collapse`, `-Quick` and `-Rapid` in a real Unity window with a pretend mouse and keyboard, on power 1.00 (tier 4), VSync off. The Game view was 1707 x 768 this time (3840 x 2160 in Step 3), so frame rates cannot be compared with Step 3 directly. "Frame" is the game's own part of a frame (`PlayerLoop`). Evaporation is on in all of it (the Icicle's value). Unity's physics differs a little every time, so numbers vary from run to run.

| Limit | Result | |
|---|---|---|
| No frame over 33 ms: base cut, fall, landing | longest 23.3 ms | passed |
| No frame over 33 ms: the same with 12 quick shots at the top | longest 26.4 ms | passed |
| Average 60 fps or better after a collapse | lowest average 126 fps | passed |
| Same hits, same standing chunks at any frame rate | identical after each of 24 hits | passed |
| Many quick shots at the standing tower | see "Too many bodies" below | **failed** |

### A collapse, before and after smoothing

Two plain collapses and two with 12 shots, before and after. Longest frame in milliseconds:

| Moment | Before | After |
|---|---|---|
| First cutting hit after starting Unity | 33.9 | 23.3 |
| Other cutting hits | 18.8 | 18.7 |
| The top lands (671 t), no shots | 32.2 and 31.3 | 16.9 and 13.1 |
| The top lands (about 500 to 580 t), with shots | 42.9 and 34.5 | 19.1 and 25.7 |
| Its parts are let go, with shots | 23.0 and 30.9 | 19.5 and 23.4 |
| Shots at the falling top | 25.0 | 26.4 |

After smoothing:

| | Plain | Plain | 12 shots | 12 shots |
|---|---|---|---|---|
| Landings that broke something | 23 | 20 | 137 | 164 |
| The top split in | 5 | 2 | 2 | 5 |
| Most bodies | 347 | 293 | 1,346 | 1,475 |
| Most bodies moving at once | 282 | 242 | 1,169 | 1,393 |
| Most dissolve particles at once | 2,310 | 2,310 | 2,310 | 2,310 |
| Fallen chunks at the end | 599 | 511 | 1,590 | 1,676 |
| Average fps afterwards | 320 | 285 | 147 | 126 |
| Draw calls afterwards (untouched tower: 776) | 4,115 | 3,732 | 9,704 | 9,821 |
| Triangles drawn | 39,692 | 39,544 | 103,396 | 103,150 |
| Mesh memory (MB) | 3.2 | 2.8 | 8.8 | 9.0 |
| C# memory (MB) | 37 | 39 | 35 | 38 |
| All Unity memory, Editor included (MB) | 1,083 | 1,390 | 1,416 | 1,338 |

Evaporation costs 2 to 4.5 ms in the frame of a tier 4 hit, nearly all of it for making the particles. Choosing the pieces takes about 0.5 ms.

### Too many bodies (not solved, needs the cap of Step 5)

Rubble from high up breaks again when it lands, into about 8 pieces each time. Nothing limits that yet. The old code did the same (2,101 bodies after the 7 single shots).

| Shots at the standing tower | Bodies | Average fps, standing still | Longest frame | Draw calls |
|---|---|---|---|---|
| 7 single shots | about 2,000 (judged by draw calls) | 86 | 32.1 ms | 16,907 |
| 15 quick shots, two runs | 4,292 and 3,886 | 14 and 29 | 77 and 56 ms | 30,542 and 28,666 |
| 50 quick shots, two runs | 7,176 and 5,752 | 3 and 11 | 427 and 149 ms | 51,765 and 41,920 |

- The first frame just over 33 ms (33.9) came at 9,299 draw calls, about 1,300 bodies judged by draw calls. Above roughly 2,000 bodies it happens often. The cap is meant to be about 300.
- Half or more of the slowest frames is Unity's own physics (for example 316 of 415 ms). Spreading the breaking work over more frames does not help that.
- Step 3's numbers after 50 shots (108 fps, 13,262 draw calls) were measured before anything could fall and are out of date.

### Notes

- Once or twice per start of Unity, the whole main thread has one frame of 62 to 125 ms while the game's own part is mostly short (2 to 32 ms). It also happens with the untouched tower and with the old code, so it is probably the Editor. Not proven, and a built game was not measured.
- Not measured: a built game, tiers 1 to 3, a full-size (3840 x 2160) view.

## Step 5: debris cap (2026-12-24, in progress)

### Before the cap (slice 5a)

Measured by `tools/measure-breaks.ps1 -Rapid` in a real Unity window, two runs, power 1.00 (tier 4), Game view 1707 x 768, VSync off. Only the counter is new, nothing is limited yet.

| 15 quick shots at the standing tower | Run 1 | Run 2 |
|---|---|---|
| Bodies about 1.5 s after the last shot (limit 300) | 3,255 | 3,598 |
| Bodies about 2 s later | 3,562 | 3,916 |
| Most moving at once | 3,047 | 3,396 |
| Landings that broke something | 402 | 448 |
| Bodies those landings added | 2,917 | 3,188 |
| Of those landings, bodies under 1 m³ | 390 | 439 |
| Average fps while shooting | 131 | 114 |
| Average fps right after | 37 | 30 |
| Longest frame while shooting (game's own part) | 39.05 ms | 51.51 ms |
| Longest frame right after (game's own part) | 40.1 ms | 54.8 ms |
| Draw calls right after | 27,348 | 29,743 |

- About 89% of the bodies come from landings, and 97 to 98% of those landings are of bodies under 1 m³. So the 1 m³ rule of slice 5c should remove most of the growth.
- Over 90% of the bodies still counted as moving (not put to rest by Unity) when the shots were over.
- Run 1 went on to 50 shots (run 2 was under 30 fps, so the script skipped the rest): 5,346 bodies, 17 fps, longest frame 112 ms.

### With the cap (slice 5b)

Same script and settings. The smallest debris goes first and simply vanishes (the final rule, one run): most bodies 300; 15 shots 256 fps while shooting and 252 right after, longest frame 25.3 ms, 4,410 draw calls; 50 shots 236 and 287 fps, longest frame 18.1 ms, 3,956 draw calls. No frame of the whole main thread was over 33 ms while shooting or after.

The table is from the first version of the rule, oldest first, two runs.

| Quick shots at the standing tower | 15, run 1 | 15, run 2 | 50, run 1 | 50, run 2 |
|---|---|---|---|---|
| Most bodies (limit 300) | 300 | 300 | 300 | 300 |
| Average fps while shooting | 235 | 232 | 207 | 240 |
| Average fps right after | 244 | 259 | 257 | 293 |
| Longest frame while shooting (game's own part) | 29.4 ms | 30.2 ms | 18.6 ms | 16.8 ms |
| Longest frame right after (game's own part) | 13.4 ms | 12.3 ms | 7.0 ms | 7.9 ms |
| Draw calls right after | 3,592 | 3,881 | 2,834 | 2,922 |

- No frame of the game's own part was over 33 ms. The whole main thread had one frame of 104 ms (run 1) and one of 101 ms (run 2), like the single long frames noted under Step 4 (probably the Editor, not proven).
- The columns for 50 shots are shots 16 to 50 for "while shooting". Only 13 to 18 of those 35 show up as breaks in the script's list. Why was not looked into; hits on debris too small to break would be one reason.
- The longest frames while shooting are close to the limit of 33 ms. Slice 5f looks at them.

### Small rubble stays whole on landing (slice 5c)

Same script and settings, one run, bodies under 1 m³ no longer break by landing.

| Quick shots at the standing tower | 15 | 50 (shots 16 to 50) |
|---|---|---|
| Most bodies (limit 300) | 300 | 300 |
| Average fps while shooting / right after | 284 / 285 | 249 / 282 |
| Longest frame while shooting (game's own part) | 28.1 ms | 16.9 ms |
| Landings that broke something, since the start | 13 (318 in 5b) | 29 (534 in 5b) |
| Bodies those landings added, since the start | 111 (2,335 in 5b) | 332 (4,105 in 5b) |
| Draw calls right after | 4,390 | 4,177 |

- The cap of 300 is still reached after about 10 shots, now mostly by pieces that the shots knock loose.
- The whole main thread had one frame of 94 ms, like the single long frames noted before (probably the Editor, not proven).

### Removed debris dissolves (slice 5d)

`tools/measure-breaks.ps1`, same settings. `-Rapid` one run:

| Quick shots at the standing tower | 15 | 50 (shots 16 to 50) |
|---|---|---|
| Most bodies (limit 300) | 300 | 300 |
| Average fps while shooting / right after | 292 / 277 | 246 / 292 |
| Longest frame while shooting (game's own part) | 25.3 ms | 21.1 ms |
| Draw calls right after | 4,424 | 4,114 |

`-Collapse`, longest frame of the game's own part, two base cuts without and two with 12 quick shots at the top:

| Moment | Without shots | With shots |
|---|---|---|
| Cutting | 34.7 and 21.8 ms | 20.4 and 19.7 ms |
| Falling and landing | 15.3 and 15.4 ms | **36.6** and 24.2 ms |
| Average fps right after | 321 and 304 | 257 and 266 |

- **Two frames were over the limit of 33 ms.** 34.7 ms: the first hit after starting Unity (the first hit of the later cuts took 17 to 18 ms). 36.6 ms: the parts of the landed top were let go while the cap was full; letting go took 31 ms, of which 13 ms was making room, and of that 3 ms particles. A collapse was last measured in 4f, before there was a cap, so how much of this is new in 5d is not known. For slice 5f.
- The particles, the Icicle's own included, cost at most 5.3 ms in any frame.
- The whole main thread had one frame each of 55, 59 and 126 ms, like the single long frames noted before (probably the Editor, not proven).

With part 3 (large chunks split first), `-Collapse` again, two base cuts without and two with 12 shots: longest frame of the game's own part 24.1 and 18.6 ms without shots, 23.5 and 25.5 ms with. None over 33 ms. The 36.6 ms frame did not come back, but physics differs from run to run, so that does not prove it is gone.

### All of it again, with removal in the warm-up (slice 5f)

`tools/measure-breaks.ps1`, same settings (power 1.00, Game view 1707 x 768, VSync off). The hidden warm-up now also practises removing debris and splitting a large removed chunk. Longest frame is the game's own part.

| Shots at the standing tower | 7 single | 15 quick | 50 quick (shots 16 to 50) |
|---|---|---|---|
| Most bodies (limit 300) | 300 | 300 | 300 |
| Average fps while shooting / right after | not measured / 243 | 255 / 268 | 221 / 270 |
| Longest frame | 30.2 ms | 31.0 ms | 17.1 ms |
| Draw calls right after | 4,270 | 4,450 | 4,236 |

| Base cut, two runs each | Without shots | With 12 quick shots |
|---|---|---|
| Longest frame, cutting | 29.7 and 20.1 ms | 19.0 and 18.3 ms |
| Longest frame, falling and landing | 15.9 and 14.0 ms | 26.6 and 24.6 ms |
| Most bodies | 185 and 179 | 300 and 300 |
| Average fps right after | 312 and 291 | 258 and 254 |

- **No frame over 33 ms**, so clearing still pieces early was not built (it was planned only for that case).
- The first removal of a scene took 4.0 to 6.2 ms before (three scenes) and 0.5 to 2.1 ms after.
- **Little room at the first hit after starting Unity:** 29.7 to 31.0 ms. It varies with how busy the computer is, not with this slice: old and new code taking turns gave 25.7 and 32.6 ms (old) and 30.2 and 30.7 ms (new). In the "before" run it was 22.6 ms. A small slowdown by this slice cannot be ruled out.
- With a game (BloonsTD6) running beside it everything took about twice as long, and four frames passed 33 ms: the first hit (39.7, 39.2 and 36.3 ms) and the sixth single shot (35.9 ms). Those runs are not in the tables.
- The whole main thread had single frames of 36 to 113 ms, like those noted before (probably the Editor, not proven).
- Not measured: a built game, a 3840 x 2160 view, tiers 1 to 3 in Play mode.
