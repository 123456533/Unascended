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
