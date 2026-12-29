# Spike results: baseline test

Measured results for `docs/design/baseline-test.md`, one step at a time. Write only what was measured or checked. Mark anything not measured as "not measured".

Since 2026-12-25 thin pillars give way under weight (load-bearing slice L1). All numbers for collapses and for many hits below are from before that and are measured again in slice L4. `B` now needs 2 shots instead of about 5.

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

## Step 5: debris cap (2026-12-24, done)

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

## Step 6: save and reload (slice 6e, 2026-12-24)

`tools/measure-breaks.ps1 -Save -Full`, in the Editor's Play mode, Game view 1707 x 768, VSync off. Everything twice, 5 saves and 3 loads each time, with the real keys `K` and `L`. Saves went to `Logs/measure/saves/`, not to the player's save. "Frame" is the longest frame of the game's own part around the save or load. KB = 1,024 bytes. Zipped = gzip, only tried out: the game does not zip.

**500 hits cannot be reached on this tower.** Tier 4 hits all around bring the top down at hit 21, and after hit 27 nothing is left in any line of the fixed pattern. So three more fixed patterns were added: tier 4 from the top down (45 hits possible), tiers 1 to 4 in turn (53) and tier 1 only (387).

Times are the median and the longest of 10 saves (hit file off) or 6 loads.

| Pattern, hits | Standing chunks | File, plain | File, zipped | Save, ms | Save frame, ms | Load, ms | Load frame, ms |
|---|---|---|---|---|---|---|---|
| Untouched (tier 4 series) | 180 | 126.7 KB | 9.0 KB | 14 / 25 | 19 / 30 | 16 / 19 | 22 / 24 |
| **Tier 4 all around, 10** | 259 | 274.4 KB | 65.4 KB | 22 / 32 | 26 / 38 | 33 / 39 | 42 / 52 |
| Tier 4 all around, 20 | 206 | 229.2 KB | 62.7 KB | 18 / 40 | 23 / 46 | 28 / 35 | 37 / 47 |
| Tier 4 all around, 27 (nothing left to hit) | 7 | 6.7 KB | 2.7 KB | 4 / 9 | 8 / 12 | 2 / 5 | 5 / 11 |
| Tier 4 all around, 50, 100, 200, 500 | not possible | | | | | | |
| Tier 4 top down, 10 | 169 | 140.2 KB | 22.3 KB | 22 / 29 | 27 / 33 | 18 / 27 | 24 / 38 |
| Tier 4 top down, 45 (nothing left to hit) | 16 | 14.4 KB | 5.1 KB | 19 / 27 | 23 / 33 | 4 / 6 | 8 / 13 |
| Tiers 1 to 4, 20 | 296 | 312.7 KB | 74.7 KB | 23 / 29 | 27 / 33 | 39 / 42 | 47 / 54 |
| **Tiers 1 to 4, 50** (top fell at hit 43) | 20 | 20.2 KB | 7.1 KB | 17 / 25 | 22 / 32 | 4 / 9 | 7 / 23 |
| **Tier 1, 50** | 405 | 492.4 KB | 126.2 KB | 30 / 35 | 34 / 39 | 54 / 62 | 65 / 73 |
| Tier 1, 100 | 554 | 734.1 KB | 209.7 KB | 40 / 44 | 44 / 48 | 79 / 90 | 94 / 105 |
| Tier 1, 200 | 715 | 980.9 KB | 312.3 KB | 40 / 51 | 45 / 55 | 108 / 124 | 126 / 141 |
| Tier 1, 387 (fell at hit 343, nothing left to hit) | 40 | 52.5 KB | 18.5 KB | 14 / 23 | 19 / 31 | 6 / 24 | 13 / 43 |
| **Base cut (key `B`, 5 hits)** | 3 | 3.1 KB | 1.3 KB | 4 / 11 | 7 / 14 | 2 / 5 | 5 / 13 |

- **Correct:** all 126 loads gave the same save again, character for character. Run 2 gave the same files as run 1 at all 21 stages.
- **Size follows the chunks that are left, not the hits.** 387 tier 1 hits leave a smaller file (52.5 KB) than no hits at all (126.7 KB).
- **But it grows with every hit while the tower stands.** Largest save along the way: 286.0 KB (tier 4), 152.9 KB (top down), 358.8 KB (all tiers), and **1,085.4 KB** (tier 1, 785 chunks after 295 hits). After about 200 hits it grows only slowly.
- One chunk takes 0.70 KB while the tower is untouched and up to 1.39 KB in a badly damaged one, because broken pieces have more corners.
- **Old limit (100 KB with 50 hits):** missed at 492.4 KB (tier 1). With all tiers it was 20.2 KB at 50 hits, but only because the tower had fallen. An untouched tower alone is already 126.7 KB.
- **Warning for whole cities:** 1,000 towers in the worst state measured would be about 1 GB plain, by arithmetic, and roughly 0.3 GB zipped. Every save writes everything again.
- **Saving makes frames over 33 ms.** 36 of 210 saves (hit file off): 6 of 10 with 405 chunks, all 20 with 554 and 715, and 10 now and then with fewer, twice with the untouched tower (up to 47.1 ms). While the top fell after a base cut: 8 saves, longest frame 13.5 ms.
- Where the time goes with 715 chunks (run 1, measured apart): copying the chunks 1.9 ms, making the text 16.2, writing and waiting for the disk 5.6, reading and checking the old save 5.9. The rest was not measured apart, probably the swap of the files on the disk. With few chunks the disk is nearly everything, and it varies a lot: a save of 20 chunks took 11 to 25 ms.
- **Loading makes frames over 33 ms:** 50 of 126 loads, nearly all of those with 259 chunks or more, up to 140.7 ms with 715 chunks.
- Zipping takes up to 47 ms (715 chunks), unzipping up to about 4 ms.
- With the hit file on (debug, as in the Editor) saves take about as long: the difference is smaller than the spread between saves. 42 of 210 frames were over 33 ms.
- `-Save` without `-Full` does only the tier 4 series and the base cut, once, in about a minute.
- Not measured: a built game, a slower disk, several structures, 500 hits on a structure large enough to take them.

### Saving in the background (slice 6f, 2026-12-24)

Same script, `-Save -Pattern tier1` and `-Save`, one run each. The game now only copies the chunks in the frame. Another thread makes the text and writes the file. "Before" is the table above.

| Pattern, hits | Standing chunks | Save frame before, ms | Save frame now, ms | Cost in the frame now, ms | In the background, ms |
|---|---|---|---|---|---|
| Untouched | 180 | 19 / 30 | 3.8 / 6.8 | 0.4 / 0.5 | 20 / 24 |
| Tier 4 all around, 10 | 259 | 26 / 38 | 5.0 / 6.5 | 0.6 / 3.6 | 22 / 31 |
| Tier 1, 50 | 405 | 34 / 39 | 4.2 / 6.9 | 1.0 / 1.4 | 36 / 40 |
| Tier 1, 100 | 554 | 44 / 48 | 6.1 / 12.0 | 1.5 / 1.6 | 40 / 44 |
| Tier 1, 200 | 715 | 45 / 55 | 6.7 / 8.7 | 1.9 / 2.1 | 53 / 55 |

Median / longest of 5 saves with the hit file off.

- **No save makes a frame over 33 ms any more:** longest 15.7 ms in 124 saves (hit file on and off, and while the top fell).
- The files have the same sizes as before. That they are the same to the last byte as a direct save is an automated test.
- Loading was not changed: up to 120 ms in one frame with 715 chunks.

## Load-bearing failure (slice L4, 2026-12-25)

`tools/measure-breaks.ps1 -Checks`, in the Editor's Play mode, power 1.00 (tier 4), Game view 1707 x 768, VSync off. Longest frame is the game's own part. "Check" is the most time in one frame. Limit: no frame over 33 ms.

A hit that fells something now takes two frames: the hit's own cracks in the first, what gives way after it (checks, pillar cracks, taking out what falls) in the second.

| Case | Average fps | Longest frame | Load check | Balance check |
|---|---|---|---|---|
| Untouched tower, 2 runs | 473 and 412 | 4.2 and 4.7 ms | does not run | does not run |
| 5 single shots, 2 runs | 332 to 410 and 292 to 356 | 23.1 and 30.5 ms | up to 0.7 ms | up to 3.0 ms |
| `B`, 2 runs | 313 and 334 | 24.0 and 22.1 ms | 1.8 and 1.4 ms | 1.3 and 1.2 ms |
| Cut from one side, tier 3, 2 runs | 310 and 335 | 25.4 and 21.3 ms | 0.7 and 0.5 ms | 1.8 and 1.5 ms |
| `K`, 3 times, 2 runs | 323 and 311 | 6.9 and 6.9 ms | does not run | does not run |
| `L`, 3 times, 2 runs (219 chunks) | 377 and 360 | **40.1 and 42.9 ms** | does not run | does not run |
| Shot after `L`, 2 runs | 359 and 350 | 18.6 and 17.7 ms | 0.7 ms | 3.5 and 3.1 ms |

**`B` before and after:**

| Version | Longest frame of `B` |
|---|---|
| Before L4, 2 runs | 43.5 and 37.5 ms |
| Checks in the warm-up, 2 runs | 40.8 and 42.9 ms |
| Trial: checking only near the damage, 1 run | 42.6 ms |
| What gives way in the next frame, 2 runs | 24.0 and 22.1 ms |

- **The checks were not the problem.** In the long frame of `B` they took under 2 ms. The pillar cracks took 10 ms and working out what falls 11 ms, on top of the hit's own cracks.
- Checking only near the damage (everything more than 5 m above the hit counts as one block) saved nothing that could be measured. Not kept.
- The warm-up practises both checks, but no clear gain could be measured. It takes about 245 ms while the scene loads (EditMode).
- `L` is over the limit, as before L4. Accepted for now, see the Revisit list in `docs/decisions.md`.

**The collapses and quick shots of Steps 4 and 5 again** (`-Collapse` and `-Rapid`). They replace the older numbers, which are from before pillars gave way.

| Case | Longest frame | Average fps right after | Most bodies | Draw calls right after |
|---|---|---|---|---|
| `B`, 2 runs | 30.1 and 27.1 ms | 286 and 265 | 220 and 224 | 3,264 and 3,412 |
| `B` with 12 quick shots, 2 runs | 28.8 and 24.2 ms | 244 and 230 | 300 and 300 | 3,923 and 4,059 |
| 15 quick shots | **33.9 ms** | 244 | 300 | 4,196 |
| Shots 16 to 50 | 22.1 ms | 254 | 300 | 4,226 |

- **33.9 ms is just over the limit.** It is the first strong hit after starting Unity, nothing gave way in it. The computer was slower during that run (341 fps for the untouched tower instead of about 470). First hits took 22.9 to 33.9 ms in L4, so there is no room left there.

**Many chunks** (`-Save -Pattern tier1`: weak hits all around until the tower falls):

| Hits | Chunks at the end | Load check | Balance check | Longest frame |
|---|---|---|---|---|
| 1 to 10 | 232 | 0.7 ms | 3.1 ms | 15.8 ms |
| 21 to 50 | 405 | 1.9 ms | 6.3 ms | 14.2 ms |
| 51 to 100 | 554 | 2.9 ms | 9.3 ms | 18.6 ms |
| 101 to 200, the tower falls at hit 170 | 150 | 6.7 ms | 11.9 ms | **84.8 and 82.6 ms** |

- **A tower worn down by about 170 weak hits makes two frames over the limit when it falls:** 83 to 85 ms, and 39 ms when the bodies are let go. It had 674 chunks. 49 ms of the first frame is taking the 493 chunks that fall out of the list, 20 ms the pillar cracks, 7 ms the load check. Fixed, see below.
- Checking only near the damage did not solve this one either: 76.3 ms, and 46.8 ms for letting go (1 run).
- The top falls at hit 170 now, before L1 it was hit 343.
- Not measured: a built game, a 3840 x 2160 view, more than one tower.

### The worn-down tower, fixed (2026-12-25)

Same settings, `-Checks -Part worn`: fixed weak hits until the tower falls (hit 170, 673 chunks before, 493 fall in one body).

| Longest frame | Before | After, 3 runs |
|---|---|---|
| What gives way | 83 to 85 ms | 25.8, 27.8 and 31.5 ms |
| Letting go of the bodies | 39 ms | 21.0 ms (1 run read) |

- Taking chunks out of the list one by one moved everything behind them every time. Now they go in one pass (49 ms became 4).
- Unity worked out the balance point of the big body again for each of its 493 colliders. Now once, at the end (25 ms became 3).
- Smaller savings: debris is removed in one batch, and the crack code asks the quick questions first.
- The pieces and the tower are the same to the last bit: compared by a fingerprint before and after the one-pass change, and by the existing tests.
- 31.5 ms leaves little room. The limit is kept with one tower of this size, not with bigger ones.
- All other cases again with the final code, 1 run: no frame over 33 ms except loading (39.2 ms). `B` 17.4 ms, cut from one side 16.2 ms, first hit after starting Unity 25.6 ms.

## Draw-call plan: before (slice D1, 2026-12-25)

`tools/measure-breaks.ps1 -Draw -Full`, in the Editor's Play mode, power 1.00 (tier 4), Game view 1707 x 768, VSync off. Three runs, middle value, everything standing still for 1 second. Times are milliseconds per frame. Every later slice is compared with this table.

- "Draw calls" counts all of them. Earlier tables left out 6 that are always there.
- "CPU preparing": the main thread works out what to draw. "CPU sending": a second thread passes the draw calls on. They run partly side by side, so their sum is work, not waiting time.
- "GPU": the time the graphics card needs for the camera's picture, without the Editor's own windows.

| | Untouched | After `B` | After 50 quick shots |
|---|---|---|---|
| Draw calls | 782 | 3,322 | 4,068 |
| of the three runs | 782 | 3,197 to 3,338 | 3,891 to 4,155 |
| CPU preparing | 1.28 | 1.43 | 1.54 |
| CPU sending | 0.86 | 2.61 | 3.72 (3.09 to 3.97) |
| GPU | 1.06 (0.40 to 1.07) | 1.35 (0.71 to 1.36) | 1.52 (1.47 to 1.53) |
| Average fps | 316 | 235 | 226 |
| Standing chunks | 180 | 0 | 81 |
| Fallen chunks, in bodies | 0 | 483 in 220 | 407 in 300 |

What shadows and ambient occlusion (soft contact shadows) cost, by switching them off for a moment:

| Draw calls / CPU sending / GPU | Untouched | After `B` | After 50 quick shots |
|---|---|---|---|
| As it is | 782 / 0.86 / 1.06 | 3,322 / 2.61 / 1.35 | 4,068 / 3.72 / 1.52 |
| Without shadows | 368 / 0.36 / 0.90 | 1,790 / 1.52 / 1.07 | 2,000 / 2.03 / 1.19 |
| Without ambient occlusion | 601 / 0.68 / 0.52 | 2,432 / 1.66 / 0.76 | 3,069 / 2.29 / 0.89 |
| Ambient occlusion from depth only | 782 / 0.86 / 1.12 | 3,326 / 2.56 / 1.37 | 4,066 / 3.68 / 1.54 |

- **Sending the draw calls is what grows with damage:** from 0.86 to 3.72 ms. Preparing hardly grows.
- **Shadows are about half of all draw calls.** Ambient occlusion is about a quarter, and up to half of the GPU time.
- **Ambient occlusion from depth only saves nothing.** That idea is dropped.
- The frame rate still has a lot of room with one tower. The gain is for several buildings and slower computers.
- GPU times of the same picture differ up to 2.7 times between runs (untouched and after `B`), probably because the graphics card slows itself down when it has little to do. Only the 50 shots are steady enough to judge a change of 10%.
- **One frame of 36.3 ms, over the limit of 33,** during the first 15 quick shots of one of the runs. The game code is the same as in L4. The longest break of those shots took 24.3 ms, and Unity's memory clean-up 3.1 ms of that frame. It is not caused by the draw-call plan, but there is no room there.
- Pictures for comparing the look are in `Logs/measure/pictures-before-draw-plan/`, on the dev machine only.
- Not measured: a built game (planned for Step 7), a 3840 x 2160 view, more than one tower.

### One stone material (slice D2, 2026-12-25)

Same script and settings, three runs, middle value. Before is D1. Ranges are the lowest and highest of the three runs.

| Before → after | Untouched | After `B` | After 50 quick shots |
|---|---|---|---|
| Draw calls | 782 → 782 | 3,322 → 1,768 | 4,068 → 2,150 (2,100 to 2,289) |
| expected | no change | about 1,700 | about 2,200 |
| CPU preparing | 1.28 → 1.18 | 1.43 → 1.33 | 1.54 → 1.48 |
| CPU sending | 0.86 → 0.72 | 2.61 → 1.96 | 3.72 → 2.64 |
| CPU together | 2.14 → 1.90 | 4.04 → 3.29 | 5.26 → 4.12 (target 2.6 at the end of the plan) |
| GPU | 1.06 → 0.43 | 1.35 → 0.69 | 1.52 → 0.77 (0.68 to 1.32) |
| Average fps | 316 → 388 | 235 → 284 | 226 → 257 |
| Standing chunks | 180 → 180 | 0 → 0 | 81 → 58 |
| Fallen chunks, in bodies | 0 → 0 | 483 in 220 → the same | 407 in 300 → 460 in 300 |
| Mesh memory (MB) | 0.73 → 0.79 | 2.71 → 2.90 | not compared |

- **Draw calls came out as expected**, 47% fewer once things are broken. The untouched tower had one material per slab already.
- **Not all of the time saved is from this slice.** The untouched tower is drawn exactly as before and was still faster this time (CPU 11%, GPU more than half), so the computer itself was faster. The GPU gain can't be trusted for that reason. It did not get worse.
- **The slow frame of D1 repeats, at the same shot:** 33.3 ms in one of three runs (D1: 36.3 ms, of which 3.1 ms Unity's memory clean-up). The limit is 33. It is the biggest break of the quick shots, 101 pieces from 27 chunks, with 24.2 ms of break work in one frame (24.3 in D1). Drawing is a small part of it. The other runs stayed under 33 ms (longest 32.3).
- **Look:** in the pictures of the untouched tower no colour differs by more than 2 of 255 steps from before. Broken stone was compared by eye only, because it lands differently every time.
- Shadows are still about half of all draw calls, ambient occlusion about a quarter.
- Not measured: a built game, a 3840 x 2160 view.

### One mesh per fallen body (slice D3, 2026-12-25)

Same script and settings, three runs, middle value. Ranges are the lowest and highest of the three runs.

| D1 → D2 → D3 | Untouched | After `B` | After 50 quick shots |
|---|---|---|---|
| Draw calls | 782 → 782 → 782 | 3,322 → 1,768 → 953 (909 to 1,038) | 4,068 → 2,150 → 1,591 (1,377 to 1,665) |
| expected | no change | about 900 | about 1,650 |
| target at the end of the plan | 100 | 1,100 | 1,500 |
| CPU preparing | 1.28 → 1.18 → 1.21 | 1.43 → 1.33 → 1.23 | 1.54 → 1.48 → 1.38 |
| CPU sending | 0.86 → 0.72 → 0.74 | 2.61 → 1.96 → 0.93 | 3.72 → 2.64 → 1.79 |
| CPU together | 2.14 → 1.90 → 1.95 | 4.04 → 3.29 → 2.16 | 5.26 → 4.12 → 3.17 (target 2.6) |
| GPU | 1.06 → 0.43 → 0.42 | 1.35 → 0.69 → 0.58 | 1.52 → 0.77 → 1.18 (0.64 to 1.22) |
| Average fps | 316 → 388 → 370 | 235 → 284 → 309 | 226 → 257 → 271 |
| Standing chunks | 180 | 0 | 81 → 58 → 52 |
| Fallen chunks, in bodies | 0 | 483 in 220 → the same → 499 in 230 | 407 in 300 → 460 in 300 → 421 in 300 |
| Bodies drawn as one mesh | 0 | 7 (6 to 8) | 23 (16 to 24) |
| Mesh memory (MB) | 0.73 → 0.79 → 0.79 | 2.71 → 2.90 → 3.50 | not compared → not compared → 3.62 |

- **Draw calls came out as expected**, 46% fewer than D2 after `B` and 26% fewer after 50 shots. Only a few bodies have several chunks, but they hold more than half of the fallen chunks after `B`.
- **The CPU time saved is real this time.** The untouched tower, which D3 does not change, took about as long as in D2 (1.95 and 1.90 ms).
- **Targets:** after `B` reached. After 50 shots not yet: 1,591 draw calls of 1,500 and 3.17 ms of 2.6. The rest is loose pieces, which are bodies of one chunk (D3 can't help there), and the standing tower (D4).
- **GPU after 50 shots:** the middle value is higher than in D2 (1.18, was 0.77) and lower than in D1 (1.52). The ranges of D2 and D3 are almost the same (0.68 to 1.32, and 0.64 to 1.22), so this looks like the graphics card's changing speed. Not proven.
- **Merging is cheap:** at most 0.74 ms for one body, once per body, and at most 9.1 ms for a whole frame with a merge in it.
- **The 36.3 ms frame did not repeat over the limit.** At the same shot (101 pieces from 27 chunks) the game's part of the frame took 29.7, 31.3 and 29.2 ms (D1: up to 36.3, D2: up to 33.3, limit 33). D3 did not make that break faster, no merging runs in it, and the difference is within what varies between runs. So it can come back. With the Editor's own work included, that frame was 33.08 ms in one run (D1: 38.0, D2: 35.2).
- No other frame of the game was over 33 ms. In the first of the three runs three frames took 46 to 56 ms in the Editor, with 1 to 2 ms of game in them. They come where the script saves its pictures, which only the first run does.
- **Mesh memory:** about 0.6 MB more after `B`, for the merged copies.
- Not measured: a built game, a 3840 x 2160 view, loading (`L`) times.

### One mesh per 2 m of the standing tower (slice D4, 2026-12-25)

Same script and settings. **The laptop ran on battery**, before and after, and is slower then. So times are only compared with a "before" run of the same afternoon (the code of D3, three runs), not with the tables above. Draw calls do not depend on that. After: five runs, middle value, lowest and highest in brackets. A sixth run is left out after 50 shots, because the computer went to sleep during it.

| D3 → D4, both on battery | Untouched | After `B` | After 50 quick shots |
|---|---|---|---|
| Draw calls | 782 → 62 | 908 → 914 (906 to 1,002) | 1,597 → 1,370 (1,358 to 1,401) |
| target at the end of the plan | 100, reached | 1,100, reached | 1,500, reached |
| CPU together (preparing plus sending) | 2.70 → 1.80 | 3.04 → 3.00 | 4.49 → 4.10 (3.94 to 4.25) |
| GPU | 1.97 → 1.85 | 1.89 → 1.91 | 2.06 → 2.04 |
| Mesh memory (MB) | 0.79 → 1.10 | 3.40 → 3.40 | 3.60 → 3.77 |
| Standing chunks | 180 | 0 | 52 → 56 |

- **All three draw-call targets are reached.** After `B` nothing stands, so D4 changes nothing there.
- **The CPU target (2.6 ms after 50 shots) can't be judged on battery.** It is met on mains power (below). On battery D4 saves about 9% there.
- **D5 as planned would not help.** Tried while measuring (one run): without shadows of pieces under 0.5 m, draw calls after 50 shots go from 1,358 to 1,356, because no piece that small is left (the debris cap removes the smallest first). After `B` 26 are left, 931 to 890.
- **Merging is cheap:** at most 0.57 ms for one section, at most 0.26 ms in a frame for switching back, and at most 13 ms for a whole frame with a section merge in it. Sections are drawn as single chunks for about 0.5 s after a hit.
- **During the quick shots** 95% of the frames have at most about 1,660 draw calls (one run 2,215).
- **Frames over 33 ms on battery, before and after D4:** the biggest break of the quick shots (known, Revisit list), up to 41.0 ms before and up to 40.2 after, and the first hit of `B`, 84.4 ms in one run before and 33.7 and 34.9 after. No merging was seen to cause one. Whether they stay under 33 on mains power has to be measured there.
- **Look:** the picture of the untouched tower is the same as after D3, to the last byte. Broken stone was compared by eye only.
- Not measured: times on mains power, a built game, a 3840 x 2160 view, loading (`L`) times.

### D3 and D4 again, both on mains power (2026-12-25)

`measure-breaks.ps1 -Draw -Full` on D4 (commit `83173f4`) and right after it on D3 (`14cab75`), three runs each, middle value, lowest and highest in brackets. On mains power from start to end, kept awake. This replaces the battery times above for judging the targets. Windows reported its power mode as Balanced in both runs, not Best performance; it was the same for both.

| D3 → D4 | Untouched | After `B` | After 50 quick shots |
|---|---|---|---|
| Draw calls | 782 → 62 | 909 → 914 (902 to 943) | 1,606 (1,556 to 1,610) → 1,363 (1,281 to 1,365) |
| target | 100, **met** | 1,100, **met** | 1,500, **met** |
| CPU preparing plus sending | 1.68 → 0.98 | 1.78 → 1.62 | 2.68 (2.56 to 2.72) → 2.36 (2.30 to 2.51) |
| target | none | none | 2.6, **met** |
| GPU | 0.40 → 0.34 | 0.52 → 0.48 | 0.61 → 0.61 (0.57 to 0.66) |
| target: at most 10% worse than D1 | 1.06, **met** | 1.35, **met** | 1.52, **met** |
| Longest frame, the three runs | 5.1, 5.6, 5.4 → 3.7, 7.6, 5.9 | 25.4, 18.0, 18.2 → 21.6, 16.5, 17.4 | 26.8, 27.7, 29.5 → 23.4, 26.6, 27.4 |
| target: 33 | **met** | **met** | **met** |
| The 36.3 ms frame of D1 | does not apply | does not apply | does not repeat |

"Longest frame" is the game's part of a frame (PlayerLoop, as in the earlier tables), in everything measured up to that moment: standing still, the cut and the fall, and all 50 shots.

- **The CPU target is met:** 2.36 ms of 2.6, and every run was under it (2.30 to 2.51). Times are only compared within the same day, because the computer's speed varies: the same D3 code took 3.17 ms when D3 was built and 2.68 now. D1 was not measured again.
- **What D4 itself saves after 50 shots:** 12% of the CPU time and 15% of the draw calls. After `B` nothing stands, so the small differences there are chance.
- **The 36.3 ms frame:** that break (101 pieces from 27 chunks) took 26.8, 24.6 and 29.5 ms with D3. With D4 it came up in one run only, 27.4 ms. In the other two the same clicks hit something else, and their longest frames were 23.4 and 26.6 ms. No frame of the game was over 33 ms, with D3 or D4.
- **The longest frame of a hit did not get longer** (target: at most 2 ms longer).
- With the Editor's own work included, one frame of D4 was over 33 ms: 90.8 ms on the untouched tower in the first run, with at most 1.9 ms of game in any frame there. Like the slow Editor frames noted in D3, it is not the game.
- The first `B` run of D4 had a larger Game view (2560 x 1220) than all others (1707 x 768). The middle values hide it, and its times were not worse.
- What is left after 50 shots with D4, by switching things off for a moment (draw calls / CPU / GPU): as it is 1,363 / 2.36 / 0.61, without any shadows 676 / 1.39 / 0.46, without ambient occlusion 1,024 / 1.89 / 0.30.
- Not measured: a built game, a 3840 x 2160 view, loading (`L`) times.

### Draw-call plan: final summary (D4 closed, 2026-12-25)

Both on mains power, the same day, middle of three runs (table above). "Longest frame" is the longest of all three runs.

| Target | D3 | D4 |
|---|---|---|
| At most 100 draw calls untouched | 782, missed | 62, **met** |
| At most 1,100 after `B` | 909, met | 914, **met** |
| At most 1,500 after 50 quick shots | 1,606, missed | 1,363, **met** |
| CPU for drawing after 50 shots: at most 2.6 ms | 2.68, missed | 2.36, **met** |
| GPU at most 10% worse than D1 (1.06, 1.35 and 1.52 ms) | 0.40, 0.52 and 0.61, met | 0.34, 0.48 and 0.61, **met** |
| No frame of the game over 33 ms, except loading | longest 29.5, met | longest 27.4, **met** |
| Longest frame of a hit at most 2 ms longer | compared with | 27.4 against 29.5, **met** |

- **All draw-call targets are met on D4, and so are the CPU, GPU and frame time targets.** Draw calls went from 782, 3,322 and 4,068 in D1 to 62, 914 and 1,363, and one tower runs at about 340 fps after 50 quick shots.
- The 36.3 ms frame seen in D1 did not repeat on mains power. The longest frame of D4 is 27.4 ms.
- D5 is not built: it would save almost nothing after 50 shots. What could be done later is in the Revisit list of `docs/decisions.md`.
- The owner's Play check of D4 is good.
- Not measured: a built game (Step 7), a 3840 x 2160 view, more than one tower, slower computers, loading (`L`) times.

## Step 7: final measurements

### Slice 7a: in the Editor (2026-12-29)

`tools/measure-breaks.ps1` with `-NoBurst`, seven Unity sessions one after another: `-Checks` three times, `-Draw -Full` once (three runs inside), `-Save -Pattern tier1` three times. Power 1.00 (tier 4) unless noted, Game view 1707 x 768, VSync off, on mains power. "Longest frame" is the game's own part of a frame. Averages are the middle of three runs, limits are judged by the worst of all runs. This is not the verdict: the built game (7c) decides the speed limits.

**Accepted by the owner (2026-12-29): slice 7a counts as passed.** The six frames of 33.0 to 36.3 ms are accepted, with the Balanced power mode as the likely reason. That reason is not proven: no run on Best performance was made to compare. The numbers below stay as measured.

- **Power mode:** the owner set Best performance, but Windows reported Balanced before and after every run. The laptop is a Razer, and Razer Synapse may manage performance by itself, so what Windows reports may not be the whole picture (owner). The numbers of 2026-12-25 were taken on Balanced too.
- **Burst:** switched off with Unity's start option `--burst-disable-compilation`. That it had an effect was not checked separately. Our own code uses no Burst.

| Target | Editor, worst of all runs | |
|---|---|---|
| Average 60 fps or better | lowest 227 fps with strong hits (during quick shots); 89 fps while weak hits follow each other without a pause | met |
| No frame over 33 ms during fracture and collapse | **36.3 ms**, six frames over (below) | over the limit, **accepted by the owner** |
| At most 300 debris bodies | 300 | met |
| No frame over 33 ms while saving | 12.8 ms | met |
| At most 1.5 KB per standing chunk | 1.37 KB | met |
| At most 1.5 MB for the tower | 920 KB (674 chunks, after 168 weak hits) | met |
| Loaded tower matches the save | tests passed; all 63 measured loads gave the same save, character for character | met |
| Same hits give the same tower | tests passed; the save files of the three runs are the same to the last byte at all 7 stages | met |
| Volume, loose parts and tier depth | tests passed | met |
| Load time (no limit) | 98 ms, longest frame 112 ms (554 chunks) | recorded |

Tests: EditMode 842 of 842, PlayMode 27 of 27, one run each, none failed.

**The frames over 33 ms**, loading left out:

| Moment | Each run, longest frame in ms | Over 33 |
|---|---|---|
| First strong hit after starting Unity | 25.5, **33.1**, **33.0** (33.03) | 2 of 3 |
| Biggest break of the first 15 quick shots | 27.0, **33.7**, 27.2 | 1 of 3 |
| A tower worn down by 170 weak hits falls (493 chunks) | 28.8, 30.1, **34.3**, **35.5**, 30.9, **36.3** | 3 of 6 |

- These are the three moments the plan did not accept in advance. Each is over by at most 3.3 ms, and not in every run.
- In the strong hits most of the time is cutting and joining the pieces. In the fall it is the pillar cracks (15 to 19 ms) and the load check (6 to 7 ms).
- The first session was the fastest (untouched tower 433 fps, later 391 and 370), and every frame over 33 ms came after it. Heat is a possible reason, not proven.

| All moments | Average fps, middle (lowest to highest) | Longest frame, ms, each run |
|---|---|---|
| Untouched tower | 391 (370 to 433) | 4.1, 10.7, 4.1 |
| Single shots 2 to 5 | 281 to 415 | 20.0, 25.8, 24.0 |
| `B` | 284 (272 to 374) | 15.5, 22.8, 23.8 |
| Cut from one side, tier 3 | 289 (274 to 385) | 17.0, 22.4, 19.7 |
| Quick shots 1 to 15 | 240 (239 to 276) | 27.0, 33.7, 27.2 |
| Quick shots 16 to 50 | 228 (227 to 256) | 17.6, 18.9, 18.5 |
| Standing still after `B` | 319 (299 to 365) | not listed |
| Standing still after 50 quick shots | 290 (266 to 307) | not listed |
| `K`, 219 chunks | 297 (274 to 388) | 7.5, 7.7, 8.8 |
| `L`, 219 chunks | 302 (282 to 393) | 38.5, 46.0, 50.3 |
| 170 weak hits until it falls | 92 (89 to 105) | 28.8, 30.1, 34.3 |

| Loading, by standing chunks | 180 | 232 | 268 | 405 | 554 |
|---|---|---|---|---|---|
| Longest frame of 9 loads, ms | 29.2 | 42.9 | 50.6 | 81.0 | 112.0 |

Drawing and memory, middle of three runs:

| | Untouched | After `B` | After 50 quick shots |
|---|---|---|---|
| Draw calls | 62 | 913 | 1,389 |
| CPU for drawing, ms | 1.12 | 2.04 | 2.83 |
| GPU, ms | 0.44 | 0.82 | 1.17 |
| Mesh memory, MB | 1.10 | 3.40 | 3.81 |

- CPU for drawing after 50 shots was 2.36 ms on 2026-12-25 (target of the draw-call plan: 2.6). Draw calls are about the same, so this may be the computer's speed. Not a limit of the baseline test, and not looked into.
- All Unity memory, Editor included, was about 1.0 to 1.1 GB. C# memory was 32 to 35 MB.
- Raw output is in `Logs/measure/step7a/` (this machine only). The save files there are for the comparison with the built game.
- Not measured: a built game (7c), a larger view, more than one tower.

### Slice 7c: the built game (2026-12-29)

A normal Windows build (not a development build) from commit 5a0a2b5, started eight separate times with `-NoBurst`: `-Checks` three times, `-Draw -Full` once (three runs inside), `-Save -Pattern tier1` three times, and `-Checks` once more in a small window. Full screen at 2560 x 1440 except the small one, VSync off, power 1.00 (tier 4) unless noted. **Every time is of the whole frame**, waiting for the graphics card included; only the measuring code's own time is taken off. Averages are the middle of three runs, limits are judged by the worst of all runs. This is not the verdict (7d).

- **Power:** on mains and on Best performance before and after every run (`Logs/measure/step7c/progress.txt`). Razer Synapse: "High performance" (owner; exact name not noted).
- **Burst:** the build reports it as off. In the Editor it was switched off with the same start option, but the Editor's real state was not read. Our own code uses no Burst.
- **Open meanwhile:** the Claude desktop app, Edge, Steam and Realtek Audio Console, all nearly idle (processor load 2 to 5% before and after the runs).

| Target | Built game, worst of all runs | |
|---|---|---|
| Average 60 fps or better | lowest 205 fps with strong hits (one shot after `L`); 124 fps while weak hits follow each other without a pause | met |
| No frame over 33 ms during fracture and collapse | 22.4 ms | met |
| At most 300 debris bodies | 300 | met |
| No frame over 33 ms while saving | 16.4 ms | met |
| At most 1.5 KB per standing chunk | 1.37 KB | met |
| At most 1.5 MB for the tower | 920 KB (674 chunks, after 168 weak hits) | met |
| Loaded tower gives the same save | all 63 loads, character for character | met |
| Same fixed hits give the same save file as the Editor | same to the last byte at all 7 stages, in all three starts | met |
| Load time (no limit) | 61 ms, longest frame 74 ms (554 chunks) | recorded |

No number was missed. In the check, drawing and small-window runs no frame passed 33 ms even with the measuring code's own time counted, loading included.

| All moments, 2560 x 1440 | Average fps, middle (lowest to highest) | Longest frame, ms, each run |
|---|---|---|
| Untouched tower | 345 (343 to 893) | 2.6, 3.2, 3.1 |
| First strong hit after starting | 333 (333 to 826) | 14.9, 20.9, 17.4 |
| Single shots 2 to 5 | 317 to 803 | 15.2, 16.0, 16.1 |
| `B` | 330 (329 to 545) | 12.9, 18.3, 15.2; in the drawing runs 22.3, 14.1, 14.8 |
| Cut from one side, tier 3 | 331 (331 to 331) | 12.3, 12.5, 13.0 |
| Quick shots 1 to 15 | 297 (291 to 300) | 16.4, 17.0, 22.4 |
| Quick shots 16 to 50 | 289 (285 to 294) | 12.5, 12.3, 17.1 |
| Standing still after `B` | 339 (339 to 340) | not listed |
| Standing still after 50 quick shots | 314 (312 to 314) | not listed |
| `K`, 219 chunks | 317 (198 to 317) | 11.8, 15.1, 14.7 |
| `L`, 219 chunks | 316 (202 to 320) | 23.7, 23.3, 21.9 |
| Shot after `L` | 251 (205 to 328) | 10.0, 9.9, 11.1 |
| 170 weak hits until it falls (673 chunks) | 138 (124 to 157) | 16.6, 21.4, 21.6 |

| Loading, by standing chunks | 180 | 232 | 268 | 405 | 554 |
|---|---|---|---|---|---|
| Longest frame of 9 loads, ms | 20.5 | 27.1 | 32.4 | 54.8 | 74.2 |

| Drawing and memory, middle of three runs | Untouched | After `B` | After 50 quick shots |
|---|---|---|---|
| Draw calls | 62 | 914 | 1,422 |
| CPU for drawing, GPU, mesh memory | not available | not available | not available |

- **Memory** (Unity's own count): 432 MB untouched, at most 621 MB. C# memory 7 to 18 MB. The Editor needs 1.0 to 1.3 GB.
- **Not available in a normal build:** time per part of a break, load check, balance check, pillar cracks, physics, CPU and GPU time for drawing, mesh memory, memory allocated per frame, and the runs without shadows or ambient occlusion.
- **Speed over time:** the first start began at about 900 fps and fell to about 330 within its first minute; later full-screen starts began at about 345. The graphics chip was at 65 °C before the first run and 80 to 86 °C after each run. Heat is the likely reason, not proven.
- **The 100 ms frame seen once in 7b** (first start of a new build, just after the first click) did not show in any of the eight starts. This build had been started before, so a brand new build was not tested.

**How much the resolution matters:** one run in a window of 1707 x 768, against the middle of the three full-screen runs.

| | 1707 x 768 | 2560 x 1440 |
|---|---|---|
| Untouched tower, fps | 759 | 345 |
| `B`, fps | 552 | 330 |
| 170 weak hits, fps | 148 | 138 |
| Longest frame without loading, ms (worst) | 22.3 | 22.4 |
| Longest frame of `L`, 219 chunks, ms (worst) | 26.3 | 23.7 |

The average fps depends on the resolution, the longest frames do not: that work is done by the processor.

**The Editor again, same evening, on Best performance** (`-Checks` three times, `-Draw -Full` once, after the build runs, 1707 x 768, the game's own part of a frame):

| Moment | Editor 7a (Balanced), ms | Editor 7c (Best performance), ms | Build, ms |
|---|---|---|---|
| First strong hit | 25.5, 33.1, 33.0 | **35.5**, 28.9, 30.9 | 14.9, 20.9, 17.4 |
| Biggest of quick shots 1 to 15 | 27.0, 33.7, 27.2 | **35.0**, 29.4, 31.9 | 16.4, 17.0, 22.4 |
| Worn-down tower falls | 28.8, 30.1, 34.3 | 30.1, **37.4**, **33.4** | 16.6, 21.4, 21.6 |

- The Editor still has frames over 33 ms on Best performance (four, loading left out). So the Balanced power mode, accepted in 7a as the likely reason, does not explain them. The laptop was warm from the build runs, so the two sets are not a clean comparison of the power modes.
- The build has none, at the same moments with the same hits, although it counts the whole frame. So these misses only show when running in the Editor.
- Raw output is in `Logs/measure/step7c/` (this machine only). The save files were compared with all seven stages of `Logs/measure/step7a/save1/saves/`.
- Not measured: the owner's check by hand (7d), loading more than 554 chunks, a brand new build's first start, a slower computer, more than one tower. The automated tests were not run again, because no code changed.

### Slice 7d: final table and verdict (2026-12-29)

**Verdict: the baseline test is PASSED, without exceptions. Accepted by the owner on 2026-12-29.**

Every limit of `docs/design/baseline-test.md` against slices 7a (Editor) and 7c (built game). Nothing was measured again. The key numbers were read again from the raw logs, and all save files were compared again. Speed limits are judged by the built game, exact matches by the tests and the file comparison.

| Target | Editor (7a) | Built game (7c) | Result |
|---|---|---|---|
| Average 60 fps or better, during and after a collapse | lowest 74 fps | lowest 95 fps | met |
| No frame over 33 ms during fracture and collapse | 36.3 ms (six frames over) | 22.4 ms | met in the built game, which decides; missed in the Editor |
| At most 300 debris bodies | 300 | 300 | met |
| No frame over 33 ms while saving | 12.8 ms | 16.4 ms | met |
| At most 1.5 KB per standing chunk | 1.37 KB | 1.37 KB | met |
| At most 1.5 MB for the tower | 920 KB | 920 KB | met |
| Loaded tower matches the saved one, without hit records or fracture code | tests passed; 63 of 63 loads gave the same save | 63 of 63 loads gave the same save | met |
| Same hits give the same tower | tests passed; three runs the same to the last byte | same as the Editor to the last byte, 7 stages in each of 3 starts | met |
| Fracture keeps the volume, loose parts are found, tiers give the right depth | tests passed | not run in the build (tests run in the Editor) | met |
| Load time (no limit) | 98 ms, longest frame 112 ms | 61 ms, longest frame 74 ms | recorded |

Tests: EditMode 842 of 842, PlayMode 27 of 27 (slice 7b, the same code as the build).

| Lowest to highest over all runs | Editor (7a) | Built game (7c, 2560 x 1440) |
|---|---|---|
| Untouched tower, average fps | 370 to 433 | 343 to 893 |
| Collapse after `B`, average fps | 272 to 374 | 329 to 545 |
| 50 quick shots, average fps | 227 to 276 | 285 to 300 |
| 170 weak hits until the tower falls, average fps | 89 to 105 | 124 to 157 |
| Only the fall at the end of those (about 11 frames), average fps | 74 to 80 | 95 to 121 |
| First strong hit, longest frame, ms | 25.5 to 33.1 | 14.9 to 20.9 |
| Quick shots 1 to 15, longest frame, ms | 27.0 to 33.7 | 16.4 to 22.4 |
| Worn-down tower falls, longest frame, ms | 28.8 to 36.3 | 16.6 to 21.6 |
| All memory Unity counts, MB | 971 to 1,366 (Editor included) | 422 to 621 |
| C# memory, MB | 31 to 55 | 7 to 18 |
| Loading, longest frame, 180 to 554 chunks, ms | 26 to 112 | 19 to 74 |
| Loading 150 chunks after 200 weak hits, longest frame, ms | 55 to 61 | 47 to 52 |

Corrections to 7a and 7c, found while reading the logs again. None changes a result:
- The lowest averages given there (89 and 124 fps) are for the whole series of weak hits. The fall alone is lower: 74 fps in the Editor, 95 in the build. Both are over 60.
- Editor memory reached 1.37 GB and its C# memory 55 MB (7a said about 1.1 GB and 35 MB).
- The loading table in 7c left out the tower after 200 weak hits: 52 ms with only 150 chunks. So loading time does not depend on the standing chunks alone.

What the result covers: one tower on this laptop, on mains power. The 300 limit counts bodies; one body can hold several chunks. Loading makes one long frame (accepted). The other known limits accepted in advance are in the Step 7 plan entry in `docs/decisions.md`.

Everything is met where the approved rules judge it, so there are no exceptions to list.

Check by hand: The owner answered "seems good" and accepted. At that moment the computer showed no normal start of the build (no `Player.log`) and no save with `K` (the save was still from 25 Dec, 03:17), so the check by hand, above all `K` and `L` in the build, is not confirmed.
