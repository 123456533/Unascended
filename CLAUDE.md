# Unascended (working title)

A single-player, 3D, story-driven magic game in low-poly style. The player is the child of a dead mage who rebelled against the Magus Supreme, and takes up that fight across 9 planets. Combat is spellbook-based and the world is destructible at every scale, from chipping a wall to scripted planetary events.

This file is read at the start of every session. Keep it accurate. The design documents in `docs/design/` are the source of truth for the game. If a document is silent or says "open", ask the owner. Do not invent rules, names, story or spells.

## Owner
The owner is new to programming and modeling. Explain what you are doing in plain words, define technical terms when you first use them, and make steps small and checkable. Say plainly what was and was not verified.

## Design documents (read what is relevant)
- `docs/design/magic.md`: flux, spellbooks, casting, controls, toggle spells
- `docs/design/world.md`: planets, terrain generation, travel, portals, sky
- `docs/design/destruction.md`: chunk fracture, hardness and power tiers, persistence
- `docs/design/story.md`: premise and lore
- `docs/design/baseline-test.md`: the current milestone (one spell, one tower)
- `docs/decisions.md`: decisions and reasons. Add an entry whenever a choice is made.
- `docs/art/style-reference.png`: rough art style reference (faceted low-poly, glowing magic, not final)

## Environment (verified)
- Windows. Project path `C:\Dev\Unascended`
- Unity 6000.7.1f1 (Unity 6.7 LTS), URP 17.7.0. Editor: `C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe` (path has spaces, always quote it)
- Installed: Input System 6.7.0, URP 17.7.0, ugui 2.7.0, Burst 2.0.0 (pulled in by URP), Collections 6.7.0, Test Framework 1.9.0 (dependency), Shader Graph 17.7.0, Rider and Visual Studio integrations.
- `Unity.Mathematics` has no package in 6.7. It ships inside the engine and works with no install.
- Unity 7 (CoreCLR) is expected in 2027. Avoid Mono-specific behavior where practical.
- Unity CLI 1.4.0 (`unity`, publisher Unity Technologies Inc.) is installed via `winget install Unity.CLI` and works with this project (see `docs/decisions.md`). Use it for compiling and running tests.

## Tools (helper scripts in `tools/`)
- `tools/run-tests.ps1`: runs tests with `unity test` and prints a summary (counts, failed test names and messages, compile errors). Run: `powershell -ExecutionPolicy Bypass -File tools\run-tests.ps1` (options: `-Mode PlayMode`, `-Filter <name>`, `-TimeoutSeconds <n>`). Writes `Logs/tests/<Mode>-results.xml` and `Logs/tests/<Mode>-editor.log`. Exit codes: 0 all passed, 8 tests failed, 6 no result (Editor open, compile error, crash), 14 timeout. It refuses to run while the Unity Editor is open. It checks the Editor's path, because the CLI's own background helper is also named `unity.exe`.

## Dev machine and budgets
RTX 3070 Ti (8 GB VRAM), i9-12900H, 16 GB RAM. Memory is tight.
Starting budgets (tune by measurement and record changes in `docs/decisions.md`):
- 60 fps in test scenes.
- About 300 live physics chunks per scene.
- Minimum chunk size set per progression stage, from data.
- Heavy geometry work (fracture, meshing, connectivity) runs in Burst jobs or is spread over frames.
- No per-frame heap allocations in hot paths.

## Game summary (details in the design docs)
- Single-player. Every player gets the same world. Each save stores only the player's destruction.
- 9 planets plus many moons. Planets are 100 to 1000 km around, stored as a data value.
- Flight with a staff costs no flux. The player can fly up to low and high orbit seamlessly. Interplanetary travel is by portal only.
- Combat: Flux bar, up to 3 equipped spellbooks (2-4 spells each) plus a staff or sword, scroll wheel sets spell power, mastery raises the power cap, toggle spells shade part of the flux bar.
- Destruction: runtime faceted chunk fracture, structural collapse, two progression levels, indestructible materials, per-save snapshots of modified structures (no replay on load).
- Art: low-poly, flat-shaded, faceted, with glowing emissive magic. Physical-matter spells must fit this style. Spellbooks are hand-made models.
- Not in the design: orbital-alignment magic. Do not build it.

## Workflow rules
1. Work in small steps. Commit when a piece works, with a clear message. Never force-push or rewrite history without asking.
2. Ask before big architectural changes, new third-party packages, or engine setting changes.
3. Plan before building anything large: propose a short plan, wait for approval, then build.
4. Pure logic (fracture math, connectivity, tier checks, save and load) gets automated tests in the Unity Test Framework, designed so it can be tested without rendering.
5. Verify your own work. Compile and run tests after changes, and read the output. Report honestly what was and was not verified (for example "compiled but not run in Play mode").
6. Compile and test method: Unity cannot open the same project twice. If the Editor is open, batch mode fails, and the open Editor recompiles when its window gets focus. If the Editor is closed, use the Unity CLI, or `Unity.exe -batchmode -runTests ... -logFile <path>`, and read the log file. Keep helper scripts in `tools/` and document them here.
7. Keep serialization as text (Force Text, Visible Meta Files). Never commit `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `obj/`, or generated `.csproj`/`.sln` files. Large binaries use Git LFS (see `.gitattributes`).
8. Windows and PowerShell: use PowerShell-compatible commands. Quote paths with spaces.
9. Never hardcode world data. Planets, materials, spells, tiers and budgets live in data files (ScriptableObjects or JSON) read by code. Add validators for cross-references.
10. Work in vertical slices. Every task is broken into small slices, each producing something that runs end to end and can be checked, tested and committed on its own. Get a thin, rough version working from start to finish first, then refine it. Split any slice that touches more than about 3-4 files or can't be reviewed in one sitting, and say so when a slice is too big. Never write a large system in one pass.
11. One slice per session where practical. Start fresh sessions between slices. Before ending a session, update docs/decisions.md and note where work stopped.
12. Documents stay modular. Design docs are split by topic (magic, world, destruction, story). When one grows past a few pages, split it. Don't create giant single documents.

## Code conventions
- C#. Hot paths (fracture, meshing, connectivity, debris) are data-oriented and Burst-friendly: structs, `NativeArray` and Collections, Jobs, `Unity.Mathematics`. No LINQ, no boxing and no managed allocations per frame in these paths.
- Folders under `Assets/_Project/`: `Core/`, `Destruction/`, `Magic/`, `World/`, `Data/`, `Art/` (render assets such as materials), `Tests/`. Throwaway experiments go in `Assets/_Sandbox/` and are deleted or promoted deliberately.
- Generation (terrain, cities, props) must be deterministic: same seed and same version produce the same result on every computer.

## Current milestone
The baseline test in `docs/design/baseline-test.md`: one placeholder spell (Icicle) and one tower, runtime fracture, structural collapse, capped debris, and a deterministic save and reload. Record results in `docs/spike-results.md`. Do not start other systems until this passes or fails with measured numbers.

## Known state
- Repo is on `main` with Unity `.gitignore` and `.gitattributes` (LFS for png, jpg, psd, exr, fbx, blend, glb, gltf, obj, wav, mp3, ogg).
- The template's SampleScene and the throwaway `BurstMathTest.cs` were deleted. The test scene is `Assets/Scenes/BaselineTest.unity` (camera, light, a `TowerSpawner` that draws the tower and floor in Play mode, and a `BaselineCaster` that shows the scroll-wheel power readout), and it is the only scene in the build list.
- `Assets/_Project/` holds `Destruction/` (material, power tier, budget and tower data types, plus the `Chunk` struct, `TowerBuilder` and `SlabGeometry` that build the tower's 180 slabs as pure code, `SlabMesher` that turns slabs into flat-shaded mesh data, and `TowerSpawner` that draws them; assembly `Unascended.Destruction`), `Art/Materials/` (placeholder URP render materials StoneExterior, StoneInterior, FloorPlaceholder, IcicleIce; emission in this URP needs `m_LightmapFlags` 10, see `docs/decisions.md`), `Magic/` (placeholder Icicle spell data type whose size, cost and cast time keep growing above power 1, `PowerSelector` that turns scroll notches into power up to a cap that can go above 1, `FluxPool` (placeholder flux bar logic), `PowerLimit` (power cap = lower of the mastery limit and the flux limit), `BaselineCasterData` (scroll, flux and mastery values), `BaselineCasterState` (the caster's per-frame rules), and the `BaselineCaster` scene script that reads the wheel, click, cursor and debug keys and shows power, tier, mastery and the flux bar, `IcicleMesher`, `IcicleFlight` and `IcicleProjectiles` (the icicle mesh, flight path and drawing); assembly `Unascended.Magic`, which references `Unascended.Destruction`, `Unity.Collections` and `Unity.InputSystem`), `Core/` (`BaselineControls.inputactions`: Power on the scroll wheel, Cast on left click, MasteryDown / MasteryUp on `[` / `]`, RefillFlux on `R`, Aim on the mouse position; the template's `Assets/InputSystem_Actions.inputactions` is kept untouched and unused), `Data/` (Stone, IndestructibleFloor, PowerTiers, Icicle, BaselineBudgets, BaselineTower, BaselineCaster data files) and `Tests/EditMode/` (smoke test, power tier tests, spell and budget tests, tower builder tests, slab mesher tests, power selector tests, flux pool tests, power limit tests, icicle mesh, flight and drawing tests, controls tests that fake a mouse with the Input System's `InputTestFixture`, scene tests, and `DataValidator` with its tests; deliberately broken data files for the validator live in `Tests/EditMode/BrokenData/`, never in `Data/`). Step 0 and Step 1 are done (Step 1 checked by the owner in Play mode, baseline in `docs/spike-results.md`). Step 2 (Icicle) plan is approved (4 slices, see `docs/decisions.md`). Slice 1 (input and power) is done and checked by the owner in Play mode. Slice 2 (placeholder flux bar and debug mastery) is next: the owner decided mastery has no upper limit, power can go above 1 (still tier 4 above 1), and power is limited by flux capacity. Slice 2 is split into 2a (logic and tests) and 2b (scene and Play check); the owner approved the split and the placeholders in `docs/decisions.md`. Slice 2a is done (164 of 164 EditMode tests passed). Slice 2b is built and committed (178 of 178 passed): `BaselineCasterState` (plain C# rules: refill, cast spends flux, mastery steps, power cap) and `BaselineCaster` now draw a flux bar in the lower left, spend flux on left click (no projectile yet), and use debug keys `[` / `]` (mastery) and `R` (refill). Slice 2b was checked by the owner in Play mode and is closed. Step 2 slice 3 plan is approved (3a cast timing with gradual flux and no refill while casting, then 3b the icicle itself; all values in `docs/decisions.md`). No slice 3 questions are open: the owner settled the start check, refill paused while casting (re-confirmed at the start of 3a), power fixed at the click, aim follows the cursor, spawn 2 m in front of the camera, shape (1/8 width, 6 sides, pointed) and colour (pale ice blue, soft glow). Slice 3a is built and committed (192 of 192 passed): a click starts a cast (`BaselineCasterState.TryStartCast`) only if the whole cost fits and no cast is growing, flux drains smoothly over the cast time with no refill, and the readout shows "Ready" or "Casting N%"; `Tick` returns true on the frame a cast finishes (3b fires the icicle then); no icicle is drawn yet, and the scene file did not need editing. Slice 3a was checked by the owner in Play mode and is closed. Slice 3b (the icicle) is built and committed in two parts (250 of 250 passed): during a cast a 6-sided flat-shaded icicle (`IcicleMesher`, one 1 m mesh scaled by length) grows from nothing to full size 2 m along the cursor line, then flies toward the cursor at 40 m/s (`IcicleFlight`) and disappears after 3 s; drawn by `IcicleProjectiles` with the `IcicleIce` material; shape, spawn and flight values are in the Icicle data file; no impact detection yet. Slice 3b was checked by the owner in Play mode and is closed (250 of 250 passed after the check). Step 2 slice 4 is two slices: 4a (colliders, impact, yellow marker) then 4b (hit record with seed and tower-relative position and direction), each committed in two parts (logic, then scene). Slice 4a is built and committed (285 of 285 passed): each slab has a convex `MeshCollider` from its own mesh and the floor a `BoxCollider`, each labelled by an `ImpactTarget` (slab number, or -1 for the floor); each frame `IcicleProjectiles` raycasts the stretch the tip covered (`IcicleFlight.SweepFor`), so the hit is the same at any frame rate; on a hit the icicle disappears and `DebugMarkers` shows a yellow 0.3 m cube (at most 50, `DebugMarker` material, size and count in the caster data file); floor hits log "floor hit (not recorded)". Known limit: only the tip's line is checked (see `docs/decisions.md`). Slice 4a is closed. Slice 4b (hit record) is built and committed (303 of 303 passed): each slab hit is added to an in-memory `HitLog` as a `HitRecord` (number from 0, slab, power, tier, seed, position and direction in world and tower-relative coordinates); the seed comes from `HitSeed` (our own whole-number mix of the save seed and hit number, pinned by tests, never change it); the placeholder save seed is in `Data/Saves/BaselineSave.asset`; floor hits are not recorded; the readout shows the last hit. Slice 4b was checked by the owner in Play mode, and Step 2 is closed. Next: plan Step 3 (fracture) in a fresh session and wait for approval before building. The project uses the Input System package only; old `UnityEngine.Input` calls throw. The template's Readme and TutorialInfo were deleted. Other folders are created when their first file is added, not as empty folders.
