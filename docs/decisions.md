# Decisions log

Newest at the bottom. Add the date, the decision and the reason.

## 2026-12-20
- Engine: Unity 6.7 LTS (6000.7.1f1) with URP. Reason: Burst and Jobs suit the geometry-heavy destruction work, and C# works well with Claude Code.
- Single-player. Every player gets the same world from a fixed generator and seed plus baked cities and pinned story locations. Destruction is stored in each player's own save as a log of events applied on top of the shared world. (Log replaced by snapshots, see 2026-12-23.)
- Planets are 100 km to 1000 km in circumference. Planet size is a data value, not hardcoded.
- Interplanetary travel is by portal only. The player can fly with a staff up to low and high orbit, and the climb from surface to orbit is seamless.
- Destruction is runtime, chunk-based and faceted (low-poly), not pre-fractured and not pixel-based. Two levels of destruction unlock with progress. Planetary destruction is mostly scripted.
- Orbital-alignment magic is NOT part of the design (it was an early assumption and is not in the owner's design document). Do not build it unless the owner decides to.
- The first milestone is the baseline test in docs/design/baseline-test.md.
- Git LFS also tracks .glb, .gltf and .obj model files. Reason: 3D model exports are large binary or bulky files that bloat normal Git history.
- Baseline test tier rules (test-only placeholder, not final design): all four power tiers affect stone, and each higher tier breaks it more. Tier 1 chips small shards, tier 2 knocks off larger pieces, tier 3 breaks the hit slab into medium chunks, tier 4 shatters the whole slab. The indestructible floor ignores all tiers. Reason: destruction.md leaves the tier lists open, and the test needs working values.
- Baseline tower starts as top-level slabs only. Medium chunks, shards and rubble are made at runtime when a chunk is hit. Reason: matches destruction.md ("not pre-fractured").
- Baseline determinism check: after save and reload, only chunks still attached to the tower must match. Falling debris does not have to match. Reason: Unity physics does not give exactly the same results every run, and the hit log rebuilds attached geometry deterministically. (Reloading now uses a snapshot, not the hit log, see 2026-12-23. Falling debris still does not have to match.)
- Baseline save format: readable JSON first. Move to binary only if it goes over the size budget. Reason: JSON is easy to inspect while debugging.
- Delete the throwaway `Assets/Scripts/BurstMathTest.cs`. Reason: smoke test only, not part of the project.
- Tests run through the official Unity CLI (`unity` 1.4.0, publisher Unity Technologies Inc., installed with `winget install Unity.CLI`), not raw `Unity.exe -batchmode`. Reason: CLAUDE.md prefers it, and a trial `unity test --mode EditMode` on this project with Editor 6000.7.1f1 compiled, finished and exited 0. It also has clear exit codes (0 passed, 8 tests failed, 6 no result, for example when the Editor is open). Like batch mode, it refuses to run while the project is open in the Editor.
- Empty project folders (`Core/`, `Destruction/`, `Magic/`, `World/`, `Data/`) are created when their first file is added, not ahead of time. Reason: git does not store empty folders, but Unity makes a `.meta` file for each one, which leaves stray files in other copies.
- The template SampleScene was deleted and replaced by `Assets/Scenes/BaselineTest.unity` (made by the owner in the Editor), the only scene in the build list. Reason: nothing in the template scene was ours, and it held the deleted smoke-test script.
- The remaining Step 0 data work is split into three slices (rule 10: it would touch about 10 files in one pass). Order: (1) materials and tiers, (2) spell and budgets, (3) validator. Details in the work-stopped note below.
- Game data files are Unity ScriptableObjects (text YAML `.asset` files), not JSON. Reason: the owner can view and edit them in the Inspector, and references between them are asset links that a validator can check. (Save files stay JSON, see above.)
- Power tier boundaries: a power exactly on a boundary belongs to the higher tier (0.25 is tier 2, 0.5 is tier 3, 0.75 is tier 4). Power 1 is tier 4. Power outside 0-1 is clamped, and NaN throws an error because it means a bug. Reason: baseline-test.md lists the ranges ("0-0.25, 0.25-0.5, ...") without saying which side owns the boundary. Test-only placeholder; the owner can change it.
- Baseline stone has hardness tier 1, meaning every power tier from 1 up affects it. A hit affects a material when its power tier is at least the hardness tier. The indestructible floor uses the indestructible flag, and its hardness tier is ignored. Reason: follows the placeholder tier rule above ("all four power tiers affect stone").
- Material and power tier types live in `Assets/_Project/Destruction/` (assembly `Unascended.Destruction`). Data files live in `Assets/_Project/Data/`. Reason: destruction is what compares power with hardness.
- The owner confirmed the three placeholders above (ScriptableObject data files, boundary goes to the higher tier, hardness meaning "affected when power tier is at least hardness tier"). They are still test placeholders, not final design.
- Icicle spell data (`IcicleSpellData`, `Data/Spells/Icicle.asset`) stores each value at power 0 and at power 1, blended in a straight line between. Placeholder values: length 0.2 m to 10 m (from baseline-test.md), flux cost 2 to 40 (against an assumed placeholder bar of 100), cast time 0.25 s to 0.5 s. Power outside 0-1 is clamped and NaN throws, same as the tier table. Reason: baseline-test.md says only "more flux" and "slightly longer cast time (tune)", and magic.md leaves the flux formula open. Test-only placeholder, not waiting on owner confirmation yet.
- The Icicle type is Icicle-specific, in its own `Magic/` folder and assembly `Unascended.Magic`, not a general spell type. Reason: magic.md says each spell reacts to power in its own way, and the spell system is out of scope for the baseline test.
- Destruction budgets (`DestructionBudgets`, `Data/Budgets/BaselineBudgets.asset`) live in the `Destruction` assembly: at most 300 live physics chunks, minimum chunk size 0.25 m, measured as the longest side of the chunk's bounding box. Reason: 300 comes from CLAUDE.md. destruction.md leaves per-stage minimum sizes open, so the baseline test uses one value. Test-only placeholder, not waiting on owner confirmation yet.

- Data validator (`DataValidator`) lives in the EditMode test assembly, not in an Editor tool. It checks every `.asset` in `Assets/_Project/Data/`: the file's C# type exists, no link field points at a missing asset, and values make sense (tier list above 0, rising, ending at exactly 1; non-indestructible material hardness tier is a tier that exists; chunk cap above 0; minimum chunk size above 0; icicle lengths above 0; flux cost and cast time not negative). A data type with no checks is itself reported, so new types must get checks. Reason: it reads files through the AssetDatabase (Editor-only), and a test is enough for now. It can be promoted to an Editor menu item later if the owner wants to check data from the Inspector.
- Deliberately broken data files live in `Assets/_Project/Tests/EditMode/BrokenData/` (outside `Data/`, so the real check stays clean): one points at a C# type that does not exist, one is a material with hardness tier 9. A test requires every file in that folder to be caught. Reason: proves the validator catches problems, not just that it runs.
- `PowerTierTable` gained a read-only `UpperBound(index)` so the validator can read the boundaries.
- Unity 6.7 note: `SerializedProperty.objectReferenceInstanceIDValue` is obsolete and is a compile error. Use `objectReferenceEntityIdValue` and compare with `EntityId.None`.
- The owner approved all five slice 2 values as placeholders to tune after measurement: icicle length 0.2 m to 10 m, flux cost 2 to 40, cast time 0.25 s to 0.5 s, live physics chunk cap 300, and minimum chunk size 0.25 m. `minChunkSize` is the value most likely to change once performance is measured, because it controls how many pieces fracture can make before debris dissolves.
- Step 1 ("build the chunk hierarchy and render the tower") is split into four slices: (1) tower data file, (2) pure code that builds slab shapes, with tests, (3) pure code that turns slabs into flat-shaded meshes, with tests, plus exterior and interior placeholder materials, (4) a spawner that draws the tower and floor in BaselineTest.unity. Reason: rule 10.
- Baseline tower shape (owner decision, placeholder to tune): a hollow 12-sided ring, never a true circle, to fit the low-poly style. 20 m tall, 6 m wide measured across two opposite flat sides, 1 m walls, 10 layers of 2 m. Even layers (0 = bottom) have 1 slab per side (12 slabs); odd layers have 2 slabs per side (24 slabs), with the seam at mid-side, so vertical seams stagger like brickwork. 180 slabs in total. Reason: a slab that wraps a corner of the ring bends and is no longer convex, so the first proposed layout (8 slabs per layer) could not fit 12 sides. The owner chose the staggered 12/24 layout.
- Baseline floor (owner decision, placeholder): a flat 40 m x 40 m slab using the IndestructibleFloor material. Not in a data file yet; it is added in slice 4.
- Tower data type `TowerData` lives in the `Destruction` assembly, data file `Data/Towers/BaselineTower.asset` links to Stone. Validator checks: material set, height, width and wall thickness above 0, at least 3 sides, wall thinner than half the width (stays hollow), at least 1 layer, at least 1 slab per side.
- Broken-link test file `Tests/EditMode/BrokenData/BrokenMissingLink.asset`: a tower whose material link points at a GUID that does not exist. It proves the general "link points at a missing asset" check, which was untested in Step 0.
- `Chunk` struct (in `Destruction/`): id, parent id (`-1` = none), level (`Slab`, `Medium`, `Shard`, `Rubble`), anchored flag, and `CornerStart`/`CornerCount` into one shared corner list instead of corners stored inside the chunk. Reason: slabs have 8 corners but fracture pieces will have varying counts. A fixed-size struct plus one flat list works in `NativeArray` and Burst jobs. A chunk's shape is the convex shape spanned by its corners.
- `TowerShape` is a plain struct copy of `TowerData`'s numbers, and `TowerBuilder.Build(shape, chunks, corners)` fills caller-owned `NativeList`s. Reason: keeps the builder free of Unity objects, so it can later move into a Burst job without changes. It is plain C# for now, not yet compiled with Burst (not needed at 180 slabs).
- Tower layout in world space: centred on the origin, base at y = 0, side 0's flat face points along +X. Cuts along a side run straight toward the tower's centre, so slabs are wedge-shaped blocks and neighbours share cut faces exactly. Slab corner order and face list are in `SlabGeometry` (slice 3 meshing uses it). The face list does not fix which way faces point; code finds "outward" by pointing away from the slab's centre.
- Destruction and EditMode test assemblies now reference `Unity.Collections` (already installed, not a new package). `Unity.Mathematics` needed no reference, as CLAUDE.md says.
- Watch (determinism across computers): the builder uses `math.sin`/`math.cos` in plain C#. Same computer gives bit-identical results (tested). Different CPUs or the move to Unity 7 (CoreCLR) could differ in the last bit. That is harmless for the starting tower, but it matters for fracture replay. Revisit in Step 6 (save and reload), for example Burst's deterministic float mode or avoiding trig in replayed paths. (Since 2026-12-23 saves do not depend on replay, so this now affects only the determinism test and regenerated planet-scale events.)
- `SlabMesher` (in `Destruction/`) turns a slab's 8 corners into mesh data by appending to caller-owned `NativeList`s: positions, one normal per vertex, and a triangle index list. Each face has its own 4 vertices sharing that face's normal (flat shading, the faceted look): 24 vertices and 12 triangles per slab, 4,320 vertices and 2,160 triangles for the tower. Reason: same Burst-friendly pattern as `TowerBuilder`. Copying the lists into a `UnityEngine.Mesh` is left to slice 4, which is the first code that touches Unity objects.
- Winding rule: every triangle (a, b, c) is ordered so cross(b - a, c - a) points away from the slab's centre. That is the side Unity draws (clockwise as seen by the viewer). A face's direction comes from the cross product of its two diagonals, then is flipped if it points inward.
- The whole tower's 4,320 vertices fit Unity's default 16-bit mesh index limit (65,535), if slice 4 puts the tower in one mesh. Fractured towers will need more; decide in Step 3.
- Materials not made in slice 3: the owner's request for this session described slice 3 as the mesh only, so the placeholder exterior and interior materials (earlier owner decision: make both in slice 3) were not made. Owner decision: make both at the start of slice 4, in the Editor, where they are first used and can be seen.
- Slice 4 materials (owner chose "Option A", 2026-12-21): instead of making them by hand in the Editor, a throwaway editor script run in batch mode made three URP Lit render materials in `Assets/_Project/Art/Materials/`: `StoneExterior` (light grey, 0.62/0.60/0.56), `StoneInterior` (darker warm grey, 0.46/0.43/0.39) and `FloorPlaceholder` (dark grey, 0.24/0.25/0.27), all smoothness 0.1. Colours are placeholders, not art direction. The script was then deleted (not committed). Reason: Unity writes the files itself, so shader and GUID links are correct. `Art/` is a new folder under `_Project/` for render assets, which are not destruction data. `StoneInterior` is not used yet: `TowerSpawner` has only slab and floor material fields.
- Render materials are separate from destruction materials: `Data/Materials/Stone.asset` and `IndestructibleFloor.asset` hold hardness and flags; `Art/Materials/*.mat` hold the look.
- `BaselineTest.unity` now holds a `TowerSpawner` at the origin (Tower = BaselineTower, Slab Material = StoneExterior, Floor Material = FloorPlaceholder, Floor Size 40 x 40, Floor Thickness 1), added by editing the scene file with Unity closed, at the owner's request. The camera was not moved: at (0, 12, -30) looking 5.71° down it already frames the 20 m tower, and a new test proves it.
- `BaselineSceneTests` (3 tests) opens the saved scene and checks the spawner, its links and floor values, and that every corner of the spawned tower's bounds is inside the Main Camera's view at 16:9 and 4:3.

- Step 1 closed (2026-12-21): the owner checked the tower in Play mode. Whole tower visible, flat-shaded faces, no holes or missing faces. Baseline recorded in `docs/spike-results.md` (first entry; the file is new). Frame rate, memory and draw calls were not measured in Step 1.
- Step 2 plan proposed (four slices: (1) colliders and the `Hit` record with a fixed-formula seed, (2) test fly camera and crosshair, (3) casting and flying the icicle with impact detection, (4) placeholder flux bar and mastery). Not approved yet. (Replaced by the plan below.)
- Step 2 plan approved by the owner (2026-12-21), replacing the one above: (1) input and the power value, (2) placeholder flux bar and debug mastery, (3) spawning and launching the icicle with size from power, (4) impact detection and the hit log (expected to split into 4a colliders and 4b hit record). Aiming: fixed camera, icicle flies from the camera toward the mouse cursor; no fly camera in Step 2.
- Input: the project uses the Input System package only (Project Settings `activeInputHandler: 1`, "Input System Package (New)"). The old `UnityEngine.Input` calls would throw. The template's `Assets/InputSystem_Actions.inputactions` stays untouched (owner decision) and is still the project-wide actions asset; the baseline test uses its own controls file.
- Deleted the template's `Assets/Readme.asset` and `Assets/TutorialInfo/` (owner decision, own commit). Checked first: no asset, scene or setting references their GUIDs, and no project code uses them. EditMode tests still passed (82 of 82) after the deletion.
- Scroll step (owner decision, placeholder): power changes by 0.05 per scroll wheel notch, so 20 notches from 0 to 1. Stored in `Data/Caster/BaselineCaster.asset` (`BaselineCasterData`, in `Magic/`), which slice 2 extends with flux and mastery values. Power starts at 0 when the scene starts, and wheel up means more power.
- Power is stored as a whole number of notches, and power = notches / 20, so tier boundaries (0.25, 0.5, 0.75) are hit exactly instead of drifting from repeatedly adding 0.05. For that reason the step must divide 1 evenly (0.05, 0.1, 0.25...); the validator and `PowerSelector` reject other steps. Logic lives in `PowerSelector` (plain C#, `Magic/`), which also holds a power cap for slice 2's mastery (cap rounds down to a whole notch, and power above a lowered cap drops to it).
- Scroll input: with no Input System settings file in the project, the package default "uniform across all platforms" applies, so one wheel notch reads about 1 (Windows raw is 120). `scrollUnitsPerNotch` (1) in the caster data can be raised if one click moves more than one step. Partial scroll (touchpads) adds up until it reaches a notch; within 1% of a notch counts as one.
- Baseline controls file: `Assets/_Project/Core/BaselineControls.inputactions` (new `Core/` folder, since controls are not magic- or destruction-specific). One action map "Baseline": `Power` on `<Mouse>/scroll/y`, `Cast` on `<Mouse>/leftButton` (bound now, used from slice 2). No C# class is generated from it; `BaselineCaster` links the file and looks actions up by name.
- `Unascended.Magic` now references `Unascended.Destruction` (for the power tier table) and `Unity.InputSystem`. The EditMode test assembly also references `Unity.InputSystem.TestFramework`, the test helper inside the installed Input System package (not a new package), which fakes a mouse in tests.
- `BaselineCaster` (scene script in `Magic/`) reads the scroll wheel each frame and shows "Power 0.25 (tier 2 of 4)" in a top-left box drawn with Unity's simple built-in debug GUI (IMGUI). The text is rebuilt only when power changes. Placeholder, not real UI. Added to `BaselineTest.unity` as a new object "BaselineCaster" by editing the scene file with Unity closed.
- Step 2 slice 1 closed (2026-12-21): the owner checked it in Play mode with a real mouse. Each wheel click moved power by exactly one step (0.05), tiers changed at the right values (0.25, 0.5, 0.75), and there were no Console errors. So `scrollUnitsPerNotch` = 1 is right for the owner's mouse with the default Input System setting. Stopping at 0 and at 1 was not separately reported by the owner; it is covered by automated tests. After the check, the tests still passed (120 of 120), and opening the project in the Editor changed no files.
- Slice 2 answers from the owner (2026-12-21, placeholders to tune): flux refills at 10 per second; debug keys `[` / `]` lower / raise mastery and `R` refills flux; the flux bar is a plain bar in the lower left, drawn like the power readout.
- Mastery has no upper limit (owner decision). Higher mastery lets power go above 1, so the icicle can grow past house-sized. The owner chose this over "mastery makes spells cheaper" and "mastery raises the flux bar". Recorded in `baseline-test.md` as a baseline-test rule. magic.md is not changed yet: it already says higher maximum power needs more mastery, and whether "no upper limit" is final game design is for the owner to confirm.
- Power is also limited by flux capacity (owner decision): power cannot be raised past the point where one cast would cost more than the maximum flux (the bar's capacity, not the flux currently left). Reason given by the owner's rule; with the old 0-1 range this limit could never be reached (power 1 costs 40 of 100), which is why power now goes above 1.
- Power above 1 is tier 4 (owner decision). The tier table is unchanged (4 tiers, last boundary 1); `PowerTierTable` already clamps power above 1 to the top tier. The destruction test keeps its 4 tiers.
- Code consequences (for slice 2, done in slice 2a, see below): `IcicleSpellData.Blend` clamps power to 0-1 and must instead continue the straight line above 1; `PowerSelector.SetCap` clamps the cap to 1 and must allow higher caps; tests that expect power to stop at 1 change to "stops at the cap".
- Slice 2a built (2026-12-21), with these code choices (not game rules):
  - `IcicleSpellData.Blend` continues the straight line above 1 with no top limit; power below 0 still counts as 0; NaN and now also infinity throw.
  - `PowerSelector.SetCap` accepts caps above 1, still starts at 1, and counts a negative cap as 0. To stop the notch count overflowing, a cap is limited to `MaxNotches` (1,000,000,000 notches, power 50,000,000 at a 0.05 step), which also covers an infinite cap.
  - `FluxPool` (new, plain C#, `Magic/`): capacity, starts full, `CanAfford`/`TrySpend` (a spend it cannot pay in full is refused and takes nothing), `Refill(seconds)` up to capacity, `RefillToFull` (for the `R` key in 2b), `Fraction` (for drawing the bar). A cost of 0 is always affordable. Bad input (negative, NaN, infinite) throws.
  - `PowerLimit` (new, plain C#, `Magic/`): `FromMastery` (= mastery, never below 0), `StepMastery` (whole steps, floor 0, no top), `FromFlux` (highest power on the scroll notch grid whose cost is no more than the capacity), `Combined` (the lower of the two). `FromFlux` first guesses from the straight line, then re-checks the real cost and steps down if a rounding error let it land one notch too high. If cost does not rise with power, flux never limits power (infinity); if even power 0 costs more than the capacity, the limit is 0 and every cast will be refused.
  - The flux and mastery numbers live in `Data/Caster/BaselineCaster.asset` (rule 9): `fluxCapacity` 100, `fluxRefillPerSecond` 10, `startingMastery` 1, `masteryStep` 0.25. "Starts full" is in the code, not a data value. The validator checks capacity above 0, refill and starting mastery not negative, step above 0. Not checked: the validator does not compare the caster's capacity with the Icicle's cost at power 0 (two separate files with no link between them).
  - Slice 2a touched 8 existing files and added 4 new ones (plus their `.meta` files). That is more than the usual 3-4, but it is the scope the owner approved for 2a, and 7 of the files are tests or test helpers.

- Slice 2b built (2026-12-21), with these code choices (not game rules):
  - `BaselineCasterState` (new, plain C#, `Magic/`) holds the selector, the flux pool and mastery for one scene run, and keeps the selector's cap at `PowerLimit.Combined(mastery, flux limit)`. `Tick` refills, `TryCast` spends the Icicle's cost at the current power (refused and spends nothing if short), `StepMastery` is the `[` / `]` keys, `RefillToFull` is `R`. Reason: the scene script cannot be tested without Play mode; this class can. `BaselineCaster` only reads input, calls it, and draws.
  - `BaselineCaster` now links the Icicle data file (new `spell` field; scene file edited with Unity closed) because a click needs the cost.
  - Each frame, in order: refill, mastery keys, refill key, scroll, click. A key or click counts on the frame it is pressed (holding does not repeat).
  - Controls file: actions `MasteryDown` (`<Keyboard>/leftBracket`), `MasteryUp` (`<Keyboard>/rightBracket`), `RefillFlux` (`<Keyboard>/r`). The Input System names keys by their place on a US keyboard, so on other layouts the keys in those places work.
  - Readout (top left, debug GUI): power and tier, "Mastery 1.00 (power cap 1.00)", "Click cost 2.0 flux", and a key hint. The cost line was added so the Play check can see that higher power costs more. Flux bar (lower left): dark background, blue fill, "Flux 62 / 100" text, 300 x 28 pixels. Colours and sizes are placeholders.

- Step 2 slice 2b closed (2026-12-21): the owner ran the Play check and reported that nothing differed from the expected results. Checked: the starting readout and full bar; clicks at power 0.50 and 1.00 drained about 21 and 40; a third quick click at power 1.00 with about 20 left did nothing; the bar refilled at about 10 per second and stopped at 100; `R` filled it; mastery `]` / `[` moved the cap and pulled power down; at mastery 4 the cap was 2.55 (flux limit), one click at 2.55 drained to about 1 and the next did nothing; no Console errors. After the check, with Unity closed: EditMode 178 of 178 passed, and opening the project in the Editor changed no files.

- Slice 3 answers from the owner (2026-12-21, placeholders to tune): the icicle flies at 40 m/s in a straight line with no drop; it disappears after 3 s if it hits nothing; the shot waits for the cast time after the click; during the cast time a basic animation grows the icicle until it reaches its full size; flux is spent gradually while it grows (not at the click); no new cast can start while one is growing. Recorded in `baseline-test.md`. With the current data, cast time is 0.25 s at power 0, 0.5 s at power 1, 0.75 s at power 2 and 0.89 s at power 2.55. Still open: icicle colour. Replaces slice 2b's "spend the whole cost at the click".
- Slice 3 plan proposed (2026-12-21), not approved yet: split into 3a (the cast takes time: click starts a cast, flux drains gradually over the cast time, clicks are ignored while casting, readout shows cast progress; no icicle drawn) and 3b (the icicle: low-poly mesh grows in front of the camera during the cast, then flies toward the cursor at 40 m/s and disappears after 3 s; no impact detection, so it passes through the tower until slice 4). Suggested defaults awaiting the owner: start check (a cast starts only if the bar holds the whole cost at the click), power and aim locking, refill during casting, icicle thickness, spawn point, colour.
- Slice 3 plan approved by the owner (2026-12-21): 3a (cast timing, gradual flux, no icicle drawn) then 3b (the icicle). All suggested defaults approved except one:
  - Refill pauses while casting (owner's change): the bar does not refill while a cast is growing, so a cast drains exactly its cost. Refill resumes when the icicle fires.
  - Start check: a cast starts only if the bar holds the whole cost at the click; otherwise nothing happens. With refill paused and the whole cost checked up front, a started cast can never run out partway.
  - Power is locked at the click; scrolling during a cast changes power for the next cast only.
  - Aim follows the cursor while the icicle grows; it fires toward where the cursor points when it finishes.
  - The icicle grows 2 m in front of the camera, back end fixed, tip growing toward the aim (placeholder, in data).
  - Shape: base width 1/8 of the length, 6 sides tapering to a point (placeholder, in data).
  - Colour: pale ice blue with a soft glow (emissive), to match the art reference's glowing magic (placeholder).
- Refill during casting re-confirmed (2026-12-21, start of slice 3a): the owner's slice 3a request repeated the earlier suggestion "keeps refilling during a cast"; asked, the owner confirmed the recorded change: refill pauses while a cast grows.

- Slice 3a built (2026-12-21), with these code choices (not game rules):
  - All in `BaselineCasterState` (no new class): `TryStartCast` replaces `TryCast`. It refuses (changes nothing) if a cast is growing or `Flux.CanAfford(cost)` is false, and otherwise fixes power (`CastPower`), cost and cast time at the click. No flux is spent at the click.
  - `Tick(seconds)` now returns a bool: true on the frame the cast finishes (for slice 3b to fire the icicle). When not casting it refills; while casting it drains to cost x (elapsed / cast time), using exactly the cost on the last frame. A frame longer than the rest of the cast finishes it with exactly the cost and no refill in that frame (the leftover time is not refilled). A cast time of 0 finishes on the next Tick. Bad frame time (negative, NaN, infinite) throws.
  - Drain takes at most what is left in the bar, to absorb float rounding. Rounding over many 60 fps frames can leave the bar about 0.00001 off the exact value; this can only matter for a click whose cost equals the flux left to the last decimal.
  - The debug `R` key still works during a cast: it fills the bar and the cast drains the rest of its cost.
  - Readout: a fifth line, "Ready" or "Casting 45%" (whole percent, rounded down). The text is rebuilt only when the percent changes. Readout box height 140 to 168 pixels.
  - The scene file was not edited: the caster already links everything 3a needs (controls, caster data, tiers, Icicle), so only the script's code changed.
  - Tests: `BaselineCasterStateTests` rewritten from 10 to 24 (the old click tests now run a whole cast). Also checked by hand: turning refill back on during casts made 11 of them fail (exit 8); restoring the rule made all 192 pass.

- Step 2 slice 3a closed (2026-12-21): the owner ran the Play check and reported that everything looked as expected. Checked: the "Ready" line and full bar at the start; a click at power 1 showed "Casting N%" for about half a second while the bar slid smoothly to about 60 with no refill, then refill resumed; fast repeated clicks during a cast counted once; a click with about 20 left at power 1 did nothing; at mastery 4 and power 2.55, scrolling down during the cast did not change it (bar drained to about 1) and the next cast used the lower cost; no Console errors. After the check, with Unity closed: EditMode 192 of 192 passed, and opening the project in the Editor changed no files.

- Slice 3b scope (2026-12-21): the owner's slice 3b request gave the full scope (mesh, growth, flight, data, validator, tests, one Play check), so it was built in one session without a separate size proposal. It touched about 16 files (half of them tests), more than the usual 3-4, so it was committed in two parts: logic and tests first, then the scene.

- Slice 3b built (2026-12-21), with these code choices (not game rules):
  - Icicle data file (`IcicleSpellData`) gains `sides` 6, `baseWidthPerLength` 0.125, `spawnDistance` 2 m, `flightSpeed` 40 m/s, `lifetimeSeconds` 3. Validator: at least 3 sides, width and speed and lifetime above 0, spawn distance not negative, all finite.
  - Shape (`IcicleMesher`, `Magic/`): a 6-sided pointed shape (a hexagonal pyramid) with a flat back end. Base width is measured corner to corner. The back end is at the object's origin and the tip points along +Z, so the object's position is the back end and its forward is the aim. Flat-shaded: 24 vertices, 10 triangles.
  - One 1 m mesh is built once and scaled by the length, because width is a fixed fraction of length (a test shows the scaled mesh equals one built at full size). No mesh is made per frame.
  - Growth: length = full length x cast progress (0 at the click, full at the end). Length 0 is hidden.
  - Spawn and aim: the back end sits 2 m along the line from the camera through the cursor, and the tip points along that line, so the icicle flies exactly toward the point under the cursor. It follows the cursor while it grows and fires along the line at the moment the cast finishes. Consequence to watch in the Play check: seen from the camera the icicle points straight away from you, so you see its flat back end, and at high power (1.25 m wide at power 1, 3.1 m at power 2.55, only 2 m from the camera) it covers much of the view while it grows. The spawn distance is in the data file if this needs tuning.
  - Flight (`IcicleFlight`): position = start + direction x speed x time since firing, worked out from the time, not added up per frame. Gone at exactly the lifetime.
  - Drawing (`IcicleProjectiles`, plain class owned by `BaselineCaster`): one object for the growing icicle, and flying ones are hidden and reused when their time runs out (no objects made or destroyed per frame once enough exist). Each frame: cast tick, move flying icicles, fire if the cast just finished (so a new one starts at its spawn point), input, then show the growing one.
  - Controls: new `Aim` action on `<Mouse>/position`. The caster aims from the camera tagged MainCamera.
  - Material `Art/Materials/IcicleIce.mat` (URP Lit): base colour (0.75, 0.9, 1.0), smoothness 0.7, emission colour (0.25, 0.45, 0.6). Linked on the caster in the scene (scene file edited with Unity closed).
  - Learned: in this URP version the glow (emission) is switched on by the material's lighting flag `RealtimeDirectEmission` (value 8), not by the keyword in the file. URP recalculates keywords on import and dropped `_EMISSION` when the flags were 2. The material now uses `m_LightmapFlags: 10`, the same as URP's own emissive template material, and Unity keeps it.
  - Readout cost line now also shows the icicle length: "Click cost 40.0 flux   Icicle 10.00 m".
  - Tests: EditMode 192 to 250. New: `IcicleMesherTests` (26), `IcicleFlightTests` (14), `IcicleProjectilesTests` (7), validator tests (+9), controls tests (+2), scene test checks the material link. Also checked by hand: flipping the back end's triangles made 7 mesh tests fail (exit 8). That check showed the volume test could not see a flipped back end (measured from the origin, which lies in the back end's plane); it now measures from a point off the shape and fails on a flipped back end.

- Step 2 slice 3b closed (2026-12-21): the owner ran the Play check and reported that everything was good. Checked: the icicle grows during the cast, follows the cursor while growing, flies toward the cursor and passes through the tower, disappears after about 3 s, its size matches the power, and earlier slices still work with no Console errors. The owner raised no problem with the colour, the glow or the icicle covering the view at high power, so the 2 m spawn distance stays. After the check, with Unity closed: EditMode 250 of 250 passed, and opening the project in the Editor changed no files.

- Slice 4 answers from the owner (2026-12-21):
  - Colliders: one per slab, and one for the floor.
  - On impact the icicle just disappears, and a tiny temporary debug marker appears at the hit point to help the Play check.
  - Seed: a deterministic mix of the save seed and the hit's number, stored explicitly in the hit record. It must not depend on time, frame rate or physics randomness.
  - Hit positions are stored relative to the tower (tower-local), not only in world coordinates.
  - All commits pushed to GitHub (`origin/main` at `96b1001`, 18 commits sent; earlier commits had never been pushed).
- Slice 4 split (4a colliders and impact, 4b hit record) proposed to the owner, not approved yet.
- Slice 4 follow-up answers from the owner (2026-12-21):
  - Save seed: a fixed placeholder value in a data file for now (the save system in Step 6 will make one per save).
  - Floor hits: the icicle disappears and a marker appears, but no hit record is made. The Console prints "floor hit (not recorded)".
  - Debug marker: a small cube about 0.3 m wide, at most 50 at a time with the oldest reused, size in a data file. Bright yellow, not magenta, because magenta looks like Unity's missing-material pink.
  - Hit direction is stored both in world coordinates and relative to the tower, like the position.
  - The owner approved the 4a/4b split with these changes and asked for the updated split before building (proposed below in chat, not approved yet).
- Slice 4 plan approved by the owner (2026-12-21): two slices, 4a and 4b. The owner turned down a further split into 4a-1/4a-2/4b-1/4b-2. Each slice is larger than the usual 3-4 files, so each is committed in two parts (logic and tests, then scene), as in 3b, with one Play check per slice.
  - 4a (colliders and impact): a collider shaped like each slab (180) and a box collider for the floor, each traceable to its slab number. Each frame the icicle sweeps the stretch its tip just covered (no skipping through slabs, same hit at any frame rate). On a hit the icicle disappears and a bright yellow cube about 0.3 m wide appears (at most 50, oldest reused; size and count in the caster data file; plain unlit yellow `DebugMarker` material). Floor hits print "floor hit (not recorded)". Detection follows the icicle's centre line, so a large icicle whose side grazes the tower can pass by (accepted limit for this test).
  - 4b (hit record): number (from 0), slab, power, tier, seed, and position and direction both in world coordinates and relative to the tower. Seed = our own fixed whole-number mix of the save seed and the hit number, with pinned test values. Placeholder save seed (12345) in a new data file with a validator check. Hits kept in a list in memory (saving is Step 6). Slab hits are recorded, floor hits are not. A readout line shows the last hit.

- Slice 4a built (2026-12-22), in two commits (logic and tests, then scene), with these code choices (not game rules):
  - `ImpactTarget` (new, `Destruction/`): a label next to each collider holding the slab number (`Chunk.Id`), or -1 for the floor.
  - `TowerSpawner`: each slab gets a convex `MeshCollider` built from its own render mesh (8 corners, so the collider is exactly the slab); the floor gets a `BoxCollider` of the floor's size. No Rigidbody. The spawner calls `Physics.SyncTransforms()` once after spawning so raycasts see the new colliders straight away (needed in Edit mode tests, harmless in Play).
  - `IcicleFlight.SweepFor`: the stretch checked each frame runs from the tip's last position to its new one. The first stretch starts at the back end at firing, so a tip that grew into a wall before it fired is still caught at the outer face. Later stretches start 1 mm behind the last tip, so a surface exactly on the join between two frames is not missed. The stretch stops at the lifetime (3 s).
  - `IcicleProjectiles.Tick`: one `Physics.Raycast` per flying icicle per frame along that stretch (trigger colliders ignored, no allocations). On a hit the icicle is hidden and reused later, and the hit (point, surface normal, direction, label) is listed in `Impacts` for that frame only.
  - `DebugMarkers` (new, `Magic/`): unit cube mesh (meshed like a slab) scaled to the data size, no collider, so icicles fly through markers. Objects are made the first time they are needed, then the oldest is moved.
  - Caster data file: `hitMarkerSize` 0.3, `hitMarkerMaxCount` 50. Validator: size above 0 and finite, count at least 1.
  - Material `Art/Materials/DebugMarker.mat`: URP Unlit, base colour (1, 0.9, 0). Linked on the caster in the scene (scene file edited with Unity closed; Unity did not rewrite it or the material).
  - `BaselineCaster`: after moving the icicles, shows a marker at each hit and logs `floor hit (not recorded)` for floor hits. Slab hits print nothing (the hit record and readout line are slice 4b).
  - Tests: EditMode 250 to 285. New: `IcicleImpactTests` (10: stops at the outer face at (3, 5, 0.25) on the expected frame and disappears; a tip already grown past the wall still hits the outer face on frame 1; same slab and point at 30, 60 and 144 fps and with uneven frames, for three shots; a power 0 icicle stops at the outer face at 30, 144 and 2 fps; floor hit labelled as floor; a miss vanishes at 3 s with no hit), `DebugMarkersTests` (9), `IcicleFlightTests` (+7 for the stretch), `TowerSpawnerTests` (+3: every slab has a convex collider from its own mesh labelled with its number; every collider fits its slab, checked by every corner lying on the collider and a point 5 cm out from each face being exactly 5 cm away; floor box is 40 x 1 x 40 with its top at 0; the old "no colliders" test now checks no Rigidbody and 181 colliders), validator (+5), scene test (+1 link check, +1 for the floor message).
  - Also checked by hand: making each frame check only the icicle's own body (no stretch between frames) made 3 impact tests fail (exit 8: power 0 went through the tower at 30 and 2 fps, and the floor hit was missed); restoring the stretch made all pass. At 144 fps the broken version happened to still hit, because a 0.28 m step cannot jump a 1 m wall.
- Known limitation (accepted by the owner, 2026-12-22, revisit when wider spells or beams arrive): hit detection follows only the line of the icicle's tip. A large icicle (1.25 m wide at power 1, 3.1 m at power 2.55) whose side grazes a slab, or that passes a corner with its body but not its tip, flies through without a hit. A fix would sweep the icicle's shape (for example a sphere or capsule cast with the icicle's width) instead of a line.

## 2026-12-23
- Persistence is snapshot-first (owner decision). A save stores the remaining chunks of each modified structure (shapes, positions, attachments), and loading builds them directly with no re-simulation. This replaces replaying a log of hits as the main save method. Reasons:
  - Load time: a replay redoes every fracture and collapse, so loading slows down with every hit ever made.
  - Fragility: a replay needs the code and the CPU's arithmetic to give exactly the same results, so a code change or a different computer could break old saves.
  - Compounding bugs: each replayed hit builds on the last, so one small difference early on grows.
- The hit record and seed stay, for fracture variety, debugging and a determinism test. A save must not depend on replaying them. The slice 4b plan (hit record) is unchanged.
- Parametric event records with on-demand regeneration are kept only for planet-scale events far away. Reason: storing every chunk at that scale is not practical.
- Cost to watch: snapshots are larger than a hit log. The baseline's 100 KB save limit was set for the log, so Step 6 measures the real size and the limit is set again. The format is still readable JSON first, binary if it is too big.
- Documents only. No code changed; no save code exists yet.
- Step 2 slice 4a closed (2026-12-23): the owner reported the Play checks done and slices 1 to 4a done. No problems were reported.
- Slice 4b built (2026-12-23), with these code choices (not game rules):
  - `HitSeed`: seed = Mix(Mix(save seed) + hit number x 0x9E3779B9), 32-bit whole numbers that wrap around, where Mix is the published MurmurHash3 finishing step written out in our own code. Every step is reversible, so two hits in one save never share a seed. A seed can be 0 (one hit number in 4 billion), so Step 3 must not feed it to a random generator that refuses 0 (`Unity.Mathematics.Random` does).
  - `HitRecord`: plain numbers only (number, slab, power, tier, seed, position and direction in world and tower-relative coordinates). `HitLog`: the list in memory; a hit's number is its place in the list. Floor hits and unlabelled objects are refused and use no number.
  - `ImpactTarget` now also names the structure its slab belongs to (the `Tower` object), which tower-relative values are measured from. So the caster needs no link to the tower.
  - The recorded power is the one fixed at the click, carried by the icicle, not the wheel's power at impact.
  - Hits that land in the same frame are listed in the order they happened (time of impact, then firing order). Before, that order was not guaranteed, so a slow frame could have swapped two hits' numbers and seeds.
  - `BaselineSaveData` type and `Data/Saves/BaselineSave.asset` (save seed 12345). The validator rejects 0 as "not set". Linked on the caster in the scene (one line added with Unity closed; Unity did not rewrite it).
  - Readout: two more lines for the last hit (number, slab, tier, seed, then tower-relative position), and a bigger box.
  - Tests: EditMode 285 to 303. The pinned seeds were worked out by a separate Perl script, not by the C# code. Same records at 144, 60, 30 and 2 fps and with uneven frames. Also checked by hand: removing the same-frame sorting made the frame rate test fail (exit 8: at 2 fps hit 0 was recorded on slab 13 instead of 108); restoring it made all 303 pass again.

- Step 2 slice 4b closed (2026-12-23): the owner ran the Play check and reported that everything worked. Checked: "none yet" at the start and the text fits the box; hits numbered #0, #1, #2 with exactly the pinned seeds (1667532479, 645339372, 3209483079); sensible slab numbers and tower-relative positions; a floor hit leaves a marker and the Console line but no record and uses no number; the tier is the one at the click, not at impact; numbering and seeds start again after a restart; no Console errors.
- Step 2 (fire the icicle and detect impacts) closed (2026-12-23): all slices (1, 2a, 2b, 3a, 3b, 4a, 4b) are built and checked by the owner in Play mode.
- Step 3 (fracture) plan approved by the owner (2026-12-23), five slices, one per session:
  - 3a: fracture math only, plain C#, evenly scattered points, nothing visible.
  - 3b: an icicle hit swaps the slab for 8 pieces at every tier. Needs a mesher for any convex piece (`StoneInterior` on interior faces), a live list of the tower's current chunks (exact shapes; chunk numbers never reused; the thing Step 6 saves), and a readout of piece count and break time in ms. Hitting a piece again is recorded but breaks nothing. Only pieces touching the floor stay anchored.
  - 3c: depth from tier and hardness, points crowded near the impact, amounts per depth in a new data file with validator checks.
  - 3d: pieces break again by the same rules down to the minimum size. Tests: volume holds after 50 hits; the same 50 hits on a fresh tower give the same chunks.
  - 3e: measure tier 4 hits, single and rapid, into `docs/spike-results.md`. Optimise only if a frame passes 33 ms or one break takes over 8 ms, and then only the part measured slow. Building colliders is expected (not measured) to cost more than the cutting, and Burst would not fix that.
  - 3b to 3d are each committed in parts: logic and tests, then scene and docs, then a closing note after the owner's Play check.
- Step 3 answers from the owner (2026-12-23, placeholders to tune):
  - Penetration by large-mass projectiles is planned, not built. The text and two open questions are in `destruction.md`.
  - Pieces do not fall in Step 3. They stay in place, drawn about 2% smaller so cracks show. Falling comes with Step 4.
  - Depth = power tier - hardness tier + 1. Zero or less means no effect; indestructible always means no effect.
  - Starting amounts. Depth 1: about 6 small shards within 0.4 m of the hit plus 3 large pieces. Depth 2: about 8 larger pieces within 0.8 m plus 3 large. Depth 3: about 10 medium chunks across the slab. Depth 4: about 30 pieces across the slab, smallest near the hit.
  - Only the slab that was hit breaks, even for a 10 m icicle, until penetration exists. (Replaced later on 2026-12-23: breaking spreads to neighbouring slabs, see below.)
  - Chunks under 0.5 m (twice the 0.25 m minimum) stop breaking.
- Room for penetration: fracture receives only a shape, points or a count, and a seed, never tiers or the spell, so an energy rule can later replace the one function that picks depth. Changes needed then: material toughness, projectile density, mass and speed in hit records, an icicle that flies on after a hit (several records per shot), hit detection over the icicle's full width, and breaking that finishes before the icicle moves on. Open then: whether hardness tiers still block a hit with enough energy.
- Slice 3a built (2026-12-23), with these code choices (not game rules):
  - `HitRandom`: random stream from a hit's seed, built on `HitSeed.Mix`. Seed 0 works. Never change it; tests pin values worked out by a separate Perl script.
  - `ConvexShape` and `ConvexClipper`: a solid with any number of flat faces, and a plane cut. The opening is closed by following its rim from edge to edge, with no angles or trig. Each face stores its direction and whether a cut made it (`Interior`). Cutting uses doubles; finished pieces are floats. Corners within 0.000001 m of the plane count as on it. An opening that is not one closed loop throws an error.
  - `VoronoiFracture`: scatters points (each is the best of 8 tries, farthest from the others), then cuts the shape halfway to every other point. `ConvexPieces` holds complete shapes, so drawing or saving needs no seed.
  - Plain C#, written to suit Burst, but not compiled with Burst.
  - Tests: EditMode 303 to 334. All 180 slabs at 1, 2, 8 and 30 pieces: closed, convex, total volume within 0.01%. No overlaps, pieces stay inside the slab, outside area is kept, each piece is the part closest to its point, same seed is bit-identical on this computer, different seeds differ, bad input throws, and thousands of random cuts, half of them exactly through existing corners. `PieceChecks` holds the shared geometry checks.
  - Also checked by hand: cutting 1 cm short of halfway made 6 tests fail, and not closing the opening made 15 fail (exit 8 both times); restoring the code made all 334 pass.
- Slice 3b built (2026-12-23), with these code choices (not game rules):
  - `LiveChunks`: the list of chunks that exist now, with exact shapes (this is what Step 6 saves). Breaking removes a chunk and adds its pieces at the end. Numbers carry on after the slabs (180, 181, ...) and are never reused, so the list is always in number order.
  - Anchoring: a piece is anchored only if its parent was and one of its original outside faces lies flat on the floor (within 0.1 mm).
  - `ConvexMesher`: mesh data for any convex piece, with outside faces (`StoneExterior`) and cut faces (`StoneInterior`) in separate lists.
  - `DestructibleStructure`: sits on the `Tower` object and swaps a hit slab's object for one per piece. The caster reaches it through the label on whatever was hit, so it needs no link to the tower.
  - Only the drawn mesh is 2% smaller. Colliders have the exact shape, so a shot cannot slip through a crack. Each piece therefore has two meshes.
  - Two hits on one slab in the same frame: the first breaks it, the second is recorded on the piece now at that spot. Otherwise records would depend on the frame rate.
  - Piece count (8) and drawn size (0.98) are fields on `TowerSpawner` for now. They move into the slice 3c data file.
  - Readout: "Last break: 8 pieces in 1.23 ms (187 in tower)". The time covers cutting, meshes, colliders and scene objects. The last-hit line now says "chunk" instead of "slab", because it can be a piece.
  - Tests: EditMode 334 to 357. Also checked by hand: two deliberate bugs (every piece of a bottom slab stays anchored; colliders shrunk like the drawn mesh) made 3 tests fail (exit 8); restoring the code made all pass.
  - Found while testing: Unity's `Collider.ClosestPoint` was up to 18 cm wrong on some pieces whose colliders are right. Rays, which the icicle uses, met every corner of all 1,440 pieces within 5 mm and every face within 1 mm. Do not use `ClosestPoint` for exact work on pieces.
  - To watch: from the camera (27 m from the tower) a 2% crack is about half a pixel wide, so it may be hard to see. The owner judges this in the Play check.

- Step 3 slice 3b closed (2026-12-23): the owner ran the Play check and reported that everything was good. Drawn size stays at 0.98 (2% smaller). The owner gave no break times, so break time in Play mode is still not recorded (3e measures it).

- Breaking spreads to neighbouring slabs (owner decision 2026-12-23, after the slice 3b Play check). In the owner's words: destruction should act like real life, and since the tower is one material, the neighbouring slabs should be affected too.
  - This replaces the Step 3 answer "Only the slab that was hit breaks". It does not wait for penetration.
  - Slab seams are how the tower is built in code, not weak lines in the stone, so damage must not stop at a seam. Indestructible materials still never break.
  - The approved plan for slices 3c to 3e assumed one slab per hit, so it needs revising. No code changed yet: today a hit still breaks one slab.
  - Answers (the owner agreed to all four suggestions, 2026-12-23):
    - Reach is a distance from the impact that grows with power: well under a metre for weak hits, several slabs for the strongest. Exact distances are still to be proposed, as values in the data file.
    - A weak hit right next to a seam chips both slabs.
    - Cracks run straight across seams, so seams disappear inside the damaged area.
    - Spreading is its own slice, right after 3c. So 3c still breaks only the slab that was hit.
  - To watch: more slabs per hit means more pieces, colliders and break time, so it presses on the 33 ms frame limit and the 300 live chunk cap (once pieces fall, Step 4).

- Step 3 revised plan approved by the owner (2026-12-23). Order: 3c (strength matters, one slab per hit), 3d1 (breaking spreads to neighbours), 3d2 (seams disappear), 3e (old 3d: pieces break again), 3f (old 3e: measure). One slice per session, each committed in parts as before.
  - Reach from the impact point, by depth: 0.4 m, 0.8 m, 1.5 m, 2.5 m for depths 1 to 4. Placeholders to tune, kept in a data file. Reach follows depth (tier - hardness + 1), so harder materials are damaged less far. For stone (hardness 1), depth equals tier.
  - A rough simulation of random hits (not measured in Unity) gives about 2, 4, 8 and 19 slabs in reach. A tier 4 hit covers about 5 m of a 6 m wide tower; the owner calls that a strong test.
  - 3c keeps the approved amounts, applied to the slab that was hit: 6 small + 3 large, 8 + 3, 10, 30.
  - 3d1: one set of crack points per hit cuts every slab in reach, so cracks line up across seams, but seams still show as cracks. Small pieces are then counted per hit, not per slab (6, 8, 16, 30), plus 1 or 2 large leftovers per affected slab. A slab grazed by only a few centimetres stays whole.
  - 3d2: parts of one piece on both sides of a seam are joined if the result is still convex and its volume matches. Simulated: a tier 4 hit drops from about 135 parts to about 45 or more. Seam cracks may stay at the inside of the tower's 12 corners.
  - Safeguard for 3d2 (owner): joining seams is the riskiest part. If it turns out far more complex than planned, stop and ask the owner before going on. It is an optimisation (it helps the 300 live chunk cap) more than a design need.

- Slice 3c built (2026-12-23), with these code choices (not game rules):
  - `FractureData` and `Data/Fracture/BaselineFracture.asset`: reach, near pieces and large pieces for each depth, plus the drawn size (0.98). `FractureData.DepthFor` is the one place that turns tier and hardness into a depth. A depth past the end of the list uses the last entry. The validator checks the file.
  - `VoronoiFracture.ScatterAround`: near points sit between the hit and the reach, closer together near the hit. Large points sit outside the reach but at most twice as far, which boxes the small pieces in a little. If hardly any of the slab lies outside the reach, fewer large pieces are made.
  - The temporary fields on `TowerSpawner` are gone. Without fracture data it warns, and hits break nothing.
  - A hit too weak for the material is still recorded.
  - Tests: EditMode 357 to 399. Also checked by hand: passing the hit position in world coordinates made the new moved-tower test fail (exit 8); restoring the code made all pass.
  - The collider test now allows 1 cm at a corner (was 5 mm): one flat sliver out of 2,700 pieces had two corners 6 mm off. Faces, which stop shots, were within 0.7 mm (limit stays 1 mm).
  - To judge in the Play check: depth 1 pieces are bigger than "small shards within 0.4 m" suggests. Their corners reach about 0.8 m from the hit, because 3 large flat-sided pieces cannot wrap tightly around a small spot. In a trial, 7 large pieces made the small ones about half the volume. Not changed: 3 is the approved number.
  - Break time in Edit mode tests (not Play mode), one slab: tiers 1 to 3 about 2 ms, tier 4 about 6 ms, slowest 8 to 9 ms (one first break took 28 ms). Tier 4 is already near the 8 ms limit from the plan with one slab, so 3d1 will very likely pass it. Watch this in 3d1 instead of waiting for 3f.

- Step 3 slice 3c closed (2026-12-23): after being asked for the Play check, the owner reported "looks good". The amounts stay as they are, including 3 large pieces at depths 1 and 2. The owner gave no break times, so break time in Play mode is still not recorded.

- Slice 3d1 built (2026-12-23): a hit breaks every whole slab within reach along one shared set of cracks. Code choices (not game rules):
  - `SpreadFracture`: small points for the whole hit (6, 8, 16, 30), within the reach and inside the stone, then large points. Every slab in reach is cut by all of them, so both sides of a seam are cut by the same planes. It replaces the one-slab version from 3c.
  - "1 or 2 large leftovers per slab" became: the slab that was hit gets up to 2 at depths 1 and 2 and up to 1 at depths 3 and 4; each neighbour gets 1; a slab completely inside the reach gets none. These are counts of points: a neighbour's piece can cross the seam, so a slab can end up with more parts than that. Joining them is 3d2.
  - "Grazed by only a few centimetres" became 5 cm (`grazeDepth` in the fracture data file).
  - A hit on a piece still breaks nothing, not even whole slabs beside it. Pieces near a new hit do not break either. Both are 3e.
  - Frame limit: the hit decides all shapes at once (about 7 ms at tier 4). Only making the scene objects is spread over frames, at most about 8 ms per frame (`buildMillisecondsPerFrame` in the fracture data file). The slab that was hit is swapped at once. The others keep their old object, which has the same outline, until their turn, so shots never find a gap and frame rate cannot change the result.
  - Readout: "Last break: 133 pieces from 17 slabs   (296 in tower)", then "24.1 ms over 4 frames, longest 8.3 ms". The box is a little taller.
  - Measured over 60 random hits per tier (pieces, most pieces, slabs): tier 1: 15, 32, 2.0. Tier 2: 31, 43, 3.9. Tier 3: 65, 83, 8.1. Tier 4: 133, 166, 17.2. The tier 4 numbers match the plan's simulation (about 135).
  - Time in Edit mode tests, not Play mode: a 143-piece tier 4 break took 23 to 24 ms in total, spread over 3 frames, longest 10.5 ms. Without spreading it would all be in one frame, close to the 33 ms limit before anything is drawn.
  - Tests: EditMode 399 to 448. Checked by hand with deliberate bugs, all caught: cracks shifted 1 cm in one slab, no graze rule, waiting slabs made hollow, hits on waiting slabs lost (this one only after a shot was added to the frame rate test).
  - Collider check changed: facets under 0.5 mm wide are no longer aimed at (every missed ray was at one under 0.25 mm), and up to 4 pieces per broken tower may have a sharp tip trimmed by 1 to 3 cm (measured: about 5 pieces in 28,000, worst 2.4 cm). The old limit was 1 cm.
  - To watch: a tier 4 hit makes about 8 pieces under 5 cm thick, mostly where a crack runs close beside a seam. 3d2 should join many of them. If not, they matter once pieces fall (Step 4) and for the 300 chunk cap.

- Step 3 slice 3d1 closed (2026-12-23): the owner ran the Play check and reported that all of it works. The amounts, the 5 cm graze rule and the 8 ms per frame stay as they are. The owner gave no break times, so break time in Play mode is still not recorded (3f measures it).

- Slice 3d2 built (2026-12-23): parts of one piece on both sides of a seam become one piece. Code choices (not game rules):
  - `SeamJoiner`: two parts with the same crack point are joined when exactly one slab plane lies between them and both are behind all other slab planes (so the result has no dents). The joined shape is cut again from those planes and the original crack planes, and is thrown away if its volume differs from its parts. It turned out about as complex as planned, so the safeguard was not needed.
  - A piece can now come from several slabs. `LiveChunk.ParentId` is the lowest of them; `LiveChunks.PiecesOf(slab)` lists every piece that holds some of a broken slab.
  - A slab that no crack crosses stays whole and is not joined to anything.
  - A joined piece gets its scene object with the first of its slabs. For a few frames it can overlap the old object of a slab that still waits. Hits there are passed on to the right piece, as in 3d1.
  - Measured over 60 random hits per tier, average pieces before and after joining: tier 1: 15 to 11. Tier 2: 31 to 18. Tier 3: 65 to 36. Tier 4: 133 to 70 (most 87).
  - Tier 4 is well above the "about 45 or more" from the plan's simulation. A test that does not use the joining rule found no two pieces left that could be joined, so the rest cannot be joined two at a time while pieces must stay convex. The likely reason is the inside of the tower's 12 corners (not measured separately).
  - Pieces under 5 cm thick at tier 4: 7.7 to 1.2 per hit.
  - Time in Edit mode tests, not Play mode: joining takes about 5 ms at tier 4 (2 ms at tier 3, under 1 ms below), all in the frame of the hit. Fewer objects make up for it: one tier 4 break took 21.8 ms in total over 2 frames, but its longest frame was 15.6 ms (one break in 3d1: 10.5 ms). Still under 33 ms, but nothing is drawn in that number. If 3f shows a stutter, Burst or moving the first object to the next frame are the options.
  - Tests: EditMode 448 to 461. The volume check in the spread test is now per hit instead of per slab, because pieces cross slabs; the seam-crack test looks at the parts before joining.

- Step 3 slice 3d2 closed (2026-12-23): the owner ran the Play check and reported that all things are good. First break times from Play mode: 11 pieces from 2 slabs in 2.3 ms, and 23 pieces from 4 slabs in 5.5 ms (tiers not stated; the counts fit tiers 1 and 2). No tier 4 time was given, so 3f must measure it.

- Connected fall (owner decision 2026-12-23, not built): when part of a structure loses its support, each connected group of chunks falls together as a single rigid body, keeping its jagged shape. A group only breaks apart if impact energy (from landing or being hit) exceeds what the material can take; small drops don't shatter it. When Step 4 is planned, the attachment graph, the grouping and the impact breaking are designed around this rule.

- Slice 3d3 approved by the owner (2026-12-23), before 3e and 3f: the outline of a break should not look square. Large leftovers get a "still part of the wall" mark and are drawn at full size, so no crack shows along the slab edges. If the measurement or the Play check shows too many straight stretches in the outline, stop and propose a fix instead of adding one.
  - The mark only affects how a piece is drawn. It must not stop a piece from falling.
  - Requirement for Step 4: leftovers must detach when they are unsupported (cutting the base of the tower must drop the top). The owner decides the Step 4 design when it is planned.
  - Requirement for Step 6: the automatic save test must also compare the "still part of the wall" mark.

- Slice 3d3 built (2026-12-23): `LiveChunk.PartOfWall` marks large leftovers, `DestructibleStructure` draws marked pieces at full size and small ones at 0.98. Shapes, piece counts, colliders and hits are unchanged.
  - Measured on the tower's outer face, 30 random hits per tier. Straight outline (along slab edges) per hit before and after: tier 1: 8.2 to 2.5 m. Tier 2: 11.8 to 2.7 m. Tier 3: 17.0 to 2.8 m. Tier 4: 24.5 to 1.7 m.
  - Share of the remaining outline that is straight: 43%, 31%, 21%, 9%. More than half was straight in 8, 5, 1 and 0 of the 30 hits.
  - Cause: a small piece that reaches a slab's edge ends there when the next slab did not break. No fix added; the owner judges it in the Play check.
  - Tests: EditMode 461 to 469.

- Step 3 slice 3d3 closed (2026-12-23): in the Play check the owner found the outline much better, with still a little tendency to be square, and everything else fine. No break times were given.
- Slice 3e2 added by the owner (2026-12-23), after 3e and before 3f and Step 4: when a small piece reaches the edge of an undamaged slab, that slab breaks too, so the piece continues into it and ends in an irregular crack instead of at the straight slab edge. Hiding the crack was rejected, because the hole left by falling pieces (Step 4) would still be straight. Expected costs, not measured: more pieces per hit, more break time, and damage slightly past the reach.

- Slice 3e built (2026-12-23): pieces break again. Code choices (not game rules):
  - A hit breaks the chunk it lands on and everything else in reach, slabs and pieces, by the same depth, reach and 5 cm graze rule. Pieces under 0.5 m (longest side of their box, `DestructionBudgets.SmallestToBreak`, twice the minimum) stay whole. If the piece that was hit is too small but others in reach are not, the break starts at the nearest of those.
  - Old pieces beside the one that was hit are separate bodies: only crack points inside them break them, and at least two are needed. Whole slabs and the chunk that was hit are cut by all points, as before. Reason: with every crack running through every old piece, one tier 4 hit on broken stone made up to 1,475 pieces, and 50 hits left 17,032 chunks. Now: at most 75 pieces per hit and 1,116 chunks.
  - Known effect: when such a neighbour breaks, its pieces are not joined across seams, so a seam can show there.
  - `SeamJoiner` never joins across a crack from an earlier hit. Old cracks stay cracks.
  - "Still part of the wall" mark: a leftover of a leftover keeps it, a leftover of a small piece never gets it.
  - A piece can break before it ever got a scene object. The old object then stays until its turn and is swapped for the newest pieces, so frame rate still cannot change the result.
  - `TowerSpawner` has a new link to `BaselineBudgets` (one line added in the scene with Unity closed). Without it, hits break nothing and a warning is shown.
  - Readout: "from 17 chunks" instead of "from 17 slabs", because pieces count too.
  - Measured in Edit mode tests, not Play mode, 50 hits on one side of the tower (chunk list only, no scene objects). Chunks after 50 hits: tier 1: 670. Tier 2: 762. Tier 3: 893. Tier 4: 1,116. Slowest hit at tier 4: 12.4 ms (40.6 ms before a quick box check was added to the point search, which changed no result).
  - Hitting one spot with tier 1: nothing breaks any more after 11 hits.
  - Collider check: Unity trims corners a little, 1.6 mm at most. Along a very sharp tip that looks like up to 4.4 cm. The test now checks the real gap (limit 2 mm) and allows 5 cm along the tip (was 3 cm).
  - Tests: EditMode 469 to 482, with the two from the plan: volume holds after 50 hits, and the same 50 hits on a fresh tower give the same chunks to the last bit (on this computer). A deliberate bug (pieces without an object are ignored) was caught.
  - To watch: the tower can hold over 1,000 pieces, each with its own object and collider. The 300 cap is for falling chunks (Step 4). 3f must measure frame rate and memory with a heavily broken tower.

- Step 3 slice 3e closed (2026-12-23): the owner's Play check was good. The tier 4 "Last break" lines (undamaged and broken wall) were not in the owner's message, so they are not recorded yet.

- Slice 3e2 built (2026-12-23): breaks no longer end in straight slab edges. The approach changed twice after measuring, both times with the owner's approval.
  - First version (the small piece continues into the next slab, which breaks too): the straight outline almost vanished, but pieces per hit rose 79%, 56%, 32% and 15% (tiers 1 to 4) and slabs broken at tier 1 went from 2.0 to 5.3. Over the agreed 35% limit, so dropped.
  - Built instead (owner decision): the crack turns back before the seam. The small piece ends in an irregular crack inside its own slab and the undamaged slab stays whole. Shapes really change. No extra slabs break, and the 5 cm graze rule is unchanged.
  - `SeamTurner`: each undamaged slab that a small piece touches over at least 5 cm (the `grazeDepth` value) gets at most one extra crack point, 1 to 30 cm behind the seam. The point takes the stone along the seam as a large leftover ("still part of the wall"). It works once per hit; new points only take room from existing pieces, so they cannot lead to more slabs. Old pieces and old cracks are left alone.
  - The possible places are fixed spots on the slab (12 x 12 on the side touched most), with depths from the seed. An earlier version used the corners of the touching area, and a hit 1.6 thousandths of a millimetre away moved a point by 8 cm. A minimum distance between points was tried, changed nothing, and was removed.
  - `SpreadFracture.CutWithNewPoints` re-cuts only the parts a new point changes. A test checks that this equals cutting everything.
  - The owner accepted judging the 35% break time limit with scene objects included. Shapes only is over it at tiers 1 to 3.
  - Collider test: for pieces under 2 mm thick (2 to 4 per fully broken tower) it measures the real distance from corner to collider, still with a 2 mm limit, because rays slide past them.
  - Numbers: `docs/spike-results.md`. 50 hits on one side at tier 4 leave 1,155 chunks (1,116 before).
  - Tests: EditMode 482 to 490.

- Step 3 slice 3e2 closed (2026-12-23): after the Play check the owner reported that it seems good. No break times were given.

- Slice 3f measured (2026-12-23). Numbers: `docs/spike-results.md`.
  - The owner asked for the measuring to be done for them, so it is automatic: `tools/measure-breaks.ps1` and `Tests/Measure/BreakMeasurement.cs` (Editor-only assembly `Unascended.Tests.Measure`, no game code changed). It can be run again after every later slice.
  - Real mouse and keyboard are removed from that Unity window while it runs. Only switching them off left the aim at the real mouse's last position, so some shots missed the tower. The script now stops with an error if a shot at undamaged wall breaks nothing.
  - Both limits for optimising were passed: the first break after starting Unity makes a frame of about 100 ms (limit 33), and a tier 4 break on undamaged wall takes 24 to 25 ms in one frame (limit 8). Later frames stay under 33 ms (longest 30.4). The 8 ms limit is judged on the most work in one frame, because spreading over frames is an approved fix and does not shorten the total.
  - Any optimisation needs its own plan, approved by the owner. Nothing is optimised yet.

- Slice 3f1 built (2026-12-23, approved by the owner): a hidden warm-up when the scene loads. `TowerSpawner.WarmUp` breaks the tower twice at full strength before the first picture (once whole, once where it is already broken), then builds it again from scratch. Reason: C# code is compiled the first time it runs.
  - First break after starting Unity: longest frame 102.4 ms before, 28.2 ms after (`tools/measure-breaks.ps1`, one run). The remaining extra few ms compared with later breaks were not looked into.
  - Real hits give exactly the same pieces as without it (new test). Nothing is recorded and no chunk numbers are used up.
  - Cost: loading takes longer. About 39 ms in an Edit mode test where the code was already compiled; the first load after starting Unity takes longer (not measured).
  - Tests: EditMode 490 to 491.

- Slice 3f2 built (2026-12-23, approved by the owner): faster breaks, same pieces. Numbers: `docs/spike-results.md`.
  - Measured first: about 17 of the 21 ms in the hit frame was geometry (cutting, turning cracks at seams, cutting again, joining). Only those steps were changed. The reach is unchanged.
  - Burst was tried first and does not work on the dev machine: Windows Smart App Control blocks the unsigned files that Burst makes (`Burst could not load ... blocked by a Windows code integrity policy` in the Editor log). Unity then silently runs plain C# instead. The attempt is on the local branch `burst-breaks`, marked unproven: it never ran in Burst, so whether the pieces stay the same is unknown. Smart App Control is a security setting, so only the owner decides about it.
  - Built instead, in plain C#: crack planes are worked out once per hit, planes too far away to cut are skipped, and lists are read as spans (one safety check per list instead of one per value). Formulas and their order are unchanged. `ConvexClipper` is now a static class without working lists.
  - `SamePiecesTests` pins a fingerprint of the pieces of 8 series of 40 hits, taken from the code before the change. If pieces are ever meant to change, replace the values and note it here.
  - Work in the hit frame went from 24 to 25 ms down to 13 to 20 ms. That is still over 8 ms, but no frame passes 33 ms. Not done, needs the owner: making the first slab's scene objects one frame later (about 3 ms less), spreading the geometry over 2 to 3 frames, or Burst.
  - `BreakMarkers` names the parts of a break in the Profiler. `tools/measure-breaks.ps1 -Quick` prints the time per part.
  - Measuring script: Unity sometimes resets the pretend mouse to the corner during a run, which made shots miss. It is now put back, and a missed shot stops the run with an explanation.
  - Tests: EditMode 491 to 499.

- RISK, address before Step 7 (owner's request, 2026-12-23): draw calls grow with damage, from 867 for the untouched tower to 13,262 after 50 tier 4 shots (1,422 chunks), about 9 per chunk. One tower still runs at 108 fps or more on the dev laptop, but several broken buildings, or a slower computer, may not. Every chunk is its own object with its own mesh and up to two materials (outside, interior).
  - Settings checked: the SRP Batcher is on, which makes each draw call cheaper but does not lower the number. Shadows are drawn in 4 distance steps (cascades), and each can draw a chunk again. Ambient occlusion (soft contact shadows) uses a depth and direction pass, which probably draws every chunk once more (not measured).
  - Proposal, in this order, each measured before and after: (1) one material for both kinds of face, with the colour stored in the mesh, so a chunk is never drawn twice for its materials; (2) merge the drawn meshes of chunks that are not moving, per part of the tower, and rebuild only the part that was hit, while colliders and the chunk list stay per chunk; (3) try 2 shadow cascades instead of 4 and ambient occlusion from depth only, which changes the look slightly, so the owner judges it.
  - Not recommended: Unity's own static batching (it still issues a draw call per chunk) and the GPU Resident Drawer (it gains by drawing copies of the same mesh, and here every chunk is different).
  - Best moment: after Step 4, because falling chunks decide what counts as "not moving". Nothing is built yet.

- Step 3 closed (2026-12-23): the owner did the Play check after slices 3f1 and 3f2 and it felt fine. EditMode 499 of 499 passed. The owner accepts 13 to 20 ms of break work in the hit frame on undamaged wall, which is over the 8 ms limit, because every measured frame of a break stayed under 33 ms. The options for going further stay in the slice 3f2 entry.

- Smart App Control stays ON on the dev machine for now (owner's decision, 2026-12-23).
  - What it is: a Windows security feature that blocks programs and code files that are not signed or known to be safe.
  - Why it has not been turned off: it protects the whole computer, it has no exception list for a single program such as Unity, and turning it back on may not be simple (check Microsoft's current instructions first). The game does not need Burst yet: breaks are smooth in plain C#.
  - What it costs: Burst code silently runs as plain C# on this machine, so Burst speed cannot be measured or tested here, and the branch `burst-breaks` stays unproven and unmerged.
  - Look at it again if heavy work (collapse, terrain) is too slow in plain C#. Only the owner changes this setting.

- Draw call plan approved by the owner (2026-12-23): the three steps in the RISK entry above, in that order, after Step 4 and before Step 7, each measured before and after. The owner judges the look change of the third step (shadows and ambient occlusion). Nothing is built yet.

- Step 4 (collapse) plan approved by the owner (2026-12-23). One slice per session where practical, each committed in parts as before. Numbers are placeholders to tune and live in data files.
  - How it works: an attachment graph lists which chunks hold on to which. After a hit, everything that can't be reached from the chunks standing on the floor falls, one rigid body per connected group. Each chunk keeps its exact collider. Fallen chunks leave the tower's list at once, so that list only holds what still stands.
  - 4a1: attachments (updated only around each hit) and the group search. Logic and tests only, nothing visible.
  - 4a2: cut the base, the top falls as one piece. Mass from volume, a small push on loose pieces, a debug key that fires real tier 4 hits around the base. Landing breaks nothing yet, and hits on fallen pieces are recorded but do nothing. Risk: the top may jam on the rubble below it. If the push isn't enough, stop and bring options. After the owner's Play check, ask whether to add a slice for load-bearing failure before 4b.
  - 4b: falling and landed pieces can be hit, by the same rules as the wall, and a body splits if its connection is cut. Bodies that fall off the floor are removed.
  - 4c: landing damage. Energy from mass and speed into the surface is compared with a strength value on the material. Above it, the landing point is treated like a hit of depth 1 to 4. A short pause between breaks prevents endless chains. First PlayMode tests.
  - 4d: big landings split a body along a few large cracks that ignore slab seams (option B). The share of straight slab edges on remnants and falling pieces stays under 10% (tune). If the cracks look too flat, the next option is zigzag cracks made from smaller cells.
  - 4e (added by the owner 2026-12-24): evaporation. The proposed plan is under "Evaporation" below.
  - 4f (was 4e until 2026-12-24): measure a base cut and landing with evaporation included (frame times, bodies, memory, draw calls), smooth it if a frame passes 33 ms, close Step 4. The draw-call plan comes after it.
  - Not in Step 4: the 300 chunk cap (Step 5). Until then nothing limits falling pieces, so a base cut could pass 300 (estimate) and run slowly.
- Step 4 answers from the owner (2026-12-23):
  - Small pieces come loose and fall one by one. Large leftovers stay attached to whatever they touch.
  - Contact of at least 0.05 m² holds (tune).
  - A thin pillar doesn't snap under the weight above it. Temporary, see the Revisit list.
  - Stone drops about 2 m unharmed (tune). Density 2,500 kg/m³.
  - Falling debris doesn't damage the standing tower yet. Wanted eventually, see the Revisit list.
  - Loose pieces get a small push in the direction of the shot (tune).
  - Debug key `B` cuts the base.
  - Big landings: option B, a few large cracks through the whole body. Rejected: chips only (the top stays one big block) and splitting along slab seams (boxy).
- Doc gaps filled in `destruction.md` (owner's request, 2026-12-23): nothing broken looks boxy, falling pieces included; leftovers count as ordinary pieces; the draw-call risk.

- Slice 4a1 built (2026-12-23): who holds whom, and what falls. Logic and tests only, the scene does not use it yet. Code choices (not game rules):
  - `Attachments`: a list of chunk pairs that touch over at least `leastHoldingArea` (new value on the material files, 0.05 m²). `Update` drops pairs whose chunks are gone and compares only new chunks with the rest. `FindFalling` lists what the floor does not hold up, one group per connected cluster, ordered by lowest chunk number.
  - `LiveChunk.Loose`: true for small pieces made by a hit. They hold on to nothing, not even the floor. This is separate from the "still part of the wall" mark, which is only for drawing.
  - `LiveChunks.Remove` takes fallen chunks out. Their numbers are never reused.
  - Measured in Edit mode tests, not Play mode: cutting the base with level tier 4 shots at 1.5 m height, taking out what falls after each shot, dropped the top (about 180 chunks, 264 to 270 of 322 m³) as one group after 5 to 16 shots in 5 runs with different seeds. Slowest update and search: 0.8 ms (170 chunks).
  - To watch in 4a2: those cuts left only 0 to 7 chunks standing, so there is hardly a stump. The debug key may need to aim higher. Shots also fly through holes and hit the far wall, which helps the cut.
  - Contact check: on a broken tower of 319 chunks, all surfaces minus twice the contacts equal the outside of the untouched tower (675.232 m²), so no contact is missed or counted twice.
  - Tests: EditMode 499 to 520. Checked by hand with two deliberate bugs together (small pieces never come loose, contact areas measured wrongly): 8 tests failed; restoring the code brought back exactly the version that passed 520 of 520.

- Slice 4a2, part built (2026-12-23): bodies and falling work, but the top jams on the rubble. Stopped for the owner to choose a fix, as the plan says. Key `B` is not connected yet. Code choices (not game rules):
  - A hit decides at once what falls, and it leaves the chunk list then. The bodies are let go when every piece of the break has its object, a few frames later, because new pieces would overlap old objects and be thrown apart.
  - `LiveChunks.Fallen` keeps the shapes of fallen chunks until their bodies are made. Bodies sit under "Tower (fallen)", next to the Tower object.
  - New placeholder values: density 2,500 kg/m³ (material files), push on loose pieces 2 m/s (`loosePushSpeed`, fracture file). Groups of attached chunks get no push.
  - `BaseCut` (for key `B`): level tier 4 hits at 1.5 m height, 12 per round, 0.1 s apart, at most 3 rounds, until more than half the chunks fall as one group. Recorded hits by the same rules, but no icicle flies, and the shots look past fallen pieces. The same cut comes out at 20 and 144 frames per second.
  - The warm-up's second practice hit now goes to a standing leftover, because the small pieces have fallen.
  - Shots can now meet pieces in the air, so which chunk a quick second icicle hits depends on Unity's physics. The same hit records still give the same tower.
  - Step 3 tests changed because pieces no longer stay in place (all in `DestructibleStructureTests`): `HitSwapsTheSlabsInReach...`, `EveryPieceHasItsNumber...` (top down, fallen pieces checked too; corner limit 2 mm to 3 mm, because the new order of hits gave one of 2.13 mm), `HittingAPieceBreaksItAgain` (now `HittingAStandingPiece...`), `ManyHitsOnOneSpotEndInPiecesTooSmallToBreak` (now `...MakeAHoleThroughTheWall`), `PiecesThatBreakBeforeTheyHaveObjects...`, `SecondHitInTheSameFrame...`, `SlabsWaitingForTheirPieces...`, `MaterialDecides...`, `ReadoutShows...`.
  - One tier 1 hit can already open a hole through the 1 m wall (seen in one test).
  - Tests: EditMode 520 to 533. Nothing run in Play mode.
- Slice 4a2 jam measurements (2026-12-23): Unity's physics run in Edit mode tests, 8 cuts per row (4 save seeds, cut at 1.5 m and at 4 m). The top always comes off as one body (561 to 671 t). A free fall of 1 m takes 0.45 s. The friction, size and ignore rows were switched on when the cut was complete, with the 2 m/s push. The experiment code was not kept.

  | What was tried | Time until the top had dropped 1 m |
  |---|---|
  | Push 2 m/s (built) | 2.2 to 6.3 s, and 3 of 8 not within 8 s |
  | Push 5 m/s | 1.6 to 6.2 s |
  | Push 8 m/s | 1.1 to 5.5 s |
  | Push 12 m/s | 0.8 to 5.5 s |
  | Loose pieces 10% smaller | 0.7 to 2.7 s |
  | Loose pieces almost without friction (0.05) | 0.5 to 2.8 s |
  | Loose pieces pass through the big group | 0.4 to 2.7 s |

- Slice 4a2 jam fixed and key `B` connected (2026-12-24). The owner asked for velocity instead of slippery rubble, at 12 m/s; built as an outward kick for the rubble under a big falling group. Normal hits keep the 2 m/s push.
  - Measured as before (8 cuts each), time until the top had dropped 1 m: kick 0.5 to 2.9 s; slippery rubble 0.5 to 2.8 s; both together 0.4 to 2.7 s, but then about 90% of the rubble slid off the floor (kick alone: about 4 to 13%).
  - Rule (placeholders in the fracture file): a group of at least 20 m³ (`collapseLeastVolume`) kicks loose pieces below its balance point and within its width, down to 5 m under its lowest point (`collapseKickDepth`), away from its middle at 12 m/s (`collapseKickSpeed`).
  - Tests: EditMode 533 to 542. With the built rule the top dropped 1 m in 0.5 to 1.3 s (4 save seeds, cut at 1.5 m).
  - Run once in Play mode by a temporary script with a pretend mouse and keyboard (not kept), and seen in screenshots: `B` took off the top (602 t) in 0.43 s, it dropped 1.3 m in 0.7 s and 2.4 m in 7 s, and leaned on the rubble without falling over.
  - Seen there, for the owner to judge: after one shot per tier, 90 of 93 fallen small pieces were still sitting in the wall. They are loose, but wedged between their neighbours.
  - Seen there, for slice 4f: frames up to 54 ms during the collapse (limit 33 ms). The screenshots taken at the same time may be part of that. Not measured properly yet.

- Slice 4a2 changed after the owner's first look (2026-12-24): the outward burst was "too strong for sure", and small pieces did not fall out after single shots. Owner decisions, replacing both the burst and the fixed 2 m/s push:
  - Loose pieces are slippery: friction 0.05 (`looseFriction`, fracture file; Unity's normal value is 0.6).
  - The icicle's force moves what it hits: its weight (real shape x ice density 917 kg/m³, `density` in the Icicle file; 3.1 t at power 1, about 0.03 kg at power 0) times its 40 m/s is shared among the loose pieces within the tier's reach, the nearest the fastest (a quarter of the speed 1 m away), none faster than the icicle. Fallen pieces are shoved too. Standing wall does not move.
  - If something solid is behind a piece, its momentum turns round and it flies back toward the shooter. Built as: standing wall, the floor or a bigger falling group within 1 m of its middle (`blockedWithin`). Other loose pieces do not count.
  - The shove only moves pieces that already fell, so it never changes which pieces break.
  - Measured (physics in Edit mode tests, 6 shots per tier at power 0.2, 0.4, 0.6 and 1): loose pieces that left their place within 4 s, tiers 1 to 4: 58%, 86%, 92%, 90%. With normal friction and the same force: 27%, 20%, 5%, 9%. Making colliders 2% smaller changed almost nothing, so it was not built.
  - Base cut without the burst (8 cuts): the top drops 1 m in 0.4 to 2.8 s. 8 to 19% of the bodies slide off the floor within 8 s.
  - Run once in Play mode by a temporary script (not kept) and seen in screenshots: on the ground 4 s after the shot: 5 of 6, 5 of 8, 18 of 27 and 41 of 52 pieces (tiers 1 to 4), leaving jagged holes. `B`: the top (602 t) dropped 2 m in 0.7 s, then stood leaning about 10 degrees on the rubble.
  - For slice 4f: the first shot after starting Unity had a frame of 85 ms (92 ms before this change too), and frames of 48 and 52 ms came during the collapse, both right after a screenshot. Limit 33 ms. Causes not looked into. The warm-up does not practise the shove.
  - Tests: EditMode still 542 (two added, two for the removed values dropped).
  - Left for later by the owner: the other points of the Play check.
- Loose pieces get normal friction back (owner, 2026-12-24, after the second look: "it works now", but the sliding "does look ridiculous"). A grippy floor was turned down by the owner because it won't work for the future of the game. The owner preferred normal friction after leaving the wall, or after a short time; built as both in one rule:
  - A loose piece stays slippery until it is 0.5 m from where it was let go (`gripAfterDistance`), and gets Unity's normal friction 0.5 s later (`gripAfterSeconds`), both in the fracture file. Pieces still wedged in the wall stay slippery. It does not depend on the ground (`DestructibleStructure.RestoreFriction`, once per physics step).
  - Measured in simulation, always slippery against the new rule (4 shots per tier, 8 base cuts):
    - Slid after landing: 4.6 m, now 1.2 m on average. Still moving 6 s after the shot: 23%, now 1%.
    - Down from the wall, tiers 1 to 4: 66, 84, 89, 85%, now 70, 84, 86, 84%.
    - Top dropped 1 m after `B`: 0.4 to 2.8 s in both. Bodies off the floor 8 s after a base cut: 12%, now 1%.
  - Seven other settings (distance 0 to 1 m, delay 0 to 2 s) were close; a 2 s delay slid further (1.5 to 2.2 m). The 0.5 m and 0.5 s are tunable.
  - Run once in Play mode by a temporary script (not kept): 5 of 6, 6 of 8, 18 of 27 and 42 of 52 pieces on the ground about 4 s after the shot. After `B` the top dropped 2.1 m in about 2 s, then tipped over and lay on its side by about 8 s. Frame times were not measured in this run.
  - Tests: EditMode 542 to 545.
- Flying and wedged pieces (owner, 2026-12-24, after the third look: "things seem to be fixed", but separated pieces tend to get stuck and some "unrealistically fly out when hit, especially at larger powers"). The owner took both suggestions:
  - The standing wall within reach absorbs its share of the icicle's momentum, by weight and distance like the loose pieces. A shot at something that already fell loses nothing to the wall.
  - No hit makes a piece faster than 6 m/s (`fastestShove`), also when hits add up. Suggested as about 10; 6 measured better.
  - A loose piece still wedged in its place is tugged sideways at 3 m/s every 0.5 s, at most 8 times (`tugSpeed`, `tugAfterSeconds`, `mostTugs`), each time toward the next of the open sides, starting with back toward the shooter. Wedged = something within 10 cm above it or on both sides; a piece that only lies on a ledge is left alone. Suggested as straight toward the open side after about 1 s; changing sides and tugging sooner freed more.
  - Measured in simulation (3 seeds, 3 shots each at or beside the last hole, all values in the fracture file):
    - Still wedged at power 0.2, 0.4, 0.6, 1 and 2: 30, 8, 16, 25, 23 pieces before; 18, 5, 7, 6, 6 now (of 74, 90, 215, 459, 459).
    - Furthest piece at power 1 and 2: 124 and 453 m before; 19 and 57 m now. The far ones are pieces that go off the edge of the floor, which are not removed until 4b.
  - Run once in Play mode by a temporary script (not kept): 5 of 6, 21 of 24, 47 of 53 and 38 of 41 pieces on the ground 7 s after the shot, furthest 15 m. After `B` the top dropped 2 m in 1 s, and 7.3 m by 7 s. Worst frame 18 to 22 ms during hits and collapse, without screenshots, but 107 ms at the first shot (for slice 4f).
  - Tests: EditMode 545 to 552.
- Slice 4a2 closed (2026-12-24): the owner ran the fourth Play check and reported that it all looks good. The owner chose to go straight to 4b, so load-bearing failure is not added before it; it stays on the Revisit list.
- Slice 4b built and closed (2026-12-24, the owner reported that everything looks good): hits break what fell, bodies split, bodies off the floor are removed. Code choices (not game rules):
  - Fallen chunks live in a second chunk list (`DestructibleStructure.Fallen`), with their shapes where they were before they fell. A hit on a moved and turned body is turned back to there, so the wall's breaking code is used unchanged. Only the body that was hit breaks, not others lying against it.
  - A hit record on a fallen chunk stores that turned-back spot. So the records alone give the same chunks again, standing and fallen, whatever the physics did (tested).
  - Pieces made by breaking something that fell are numbered from 1,000,000, so the standing tower's numbers never depend on them.
  - Pieces ride along on their body until all have their objects, then every loose piece and every group that still holds together goes on as its own body, with the speed that part had. The heaviest group stays the old body.
  - What is left of the body that was hit takes its share of the icicle's momentum by weight, like the wall does, but it does move.
  - Pieces of a loose piece that already got away are not slippery: they have nothing to slide out of.
  - A body is removed when its balance point is 20 m below the tower's foot (`removeBelowDepth`, budgets file, placeholder), one per physics step.
  - The warm-up also practises one hit on a fallen chunk. The readout says "(now 9 bodies)" for such hits.
  - Replaced test: `HitsOnFallenPiecesAreRecordedAndBreakNothing` (the old rule). `FallenChunksKeepTheirShapesUntilForgotten` became `RemovedNumbersAreNeverReused`.
  - Run once in Play mode by a temporary script (not kept), 13 tier 4 shots at the top: 3 while it fell, 10 after it landed. All broke it; the 3 standing chunks did not change; the top went from 671 to 450 t. Break work per frame 8 to 24 ms, three frames of 49 to 52 ms, all three within a moment of a screenshot (for slice 4f). 721 bodies at the end, over twice the cap of 300 that Step 5 will enforce.
  - Yellow hit markers stay where the hit was, so they hang in the air when the body moves on.
  - Tests: EditMode 552 to 564.

- Slice 4c built and closed (2026-12-24, the owner did the Play check and reported that it seems good): what falls breaks where it lands. Code choices (not game rules), all values placeholders to tune:
  - Landing energy = half the body's mass x speed squared, with the speed of the spot that touches, straight into the surface. The far end of a tipping top is fast, its foot is slow. Using the whole mass for one spot counts more energy than a real tipping body puts there; it keeps the rule simple and the 2 m limit the same for every shape.
  - `strength` on the material files: 50,000 joules per cubic metre of the falling body. For stone that is a drop of 2.04 m (6.3 m/s), the same for every size.
  - Depth: the energy above the limit pays for broken stone at the same price per cubic metre. Depth 2, 3 and 4 need enough for half a ball of that depth's reach (1.1, 7.1 and 33 m³); anything less is depth 1. So a boulder breaks deeper than a pebble from the same height, and the whole top goes to depth 4 soon after it passes the limit.
  - Landing on something that moves counts only the lighter one's share. Fallen things slower than 0.5 m/s (`lyingStillSpeed`, fracture file) count as ground.
  - Pause: for 0.25 s after any break (`landingPauseSeconds`, fracture file) landing cannot break the new parts. A hard landing inside the pause is lost, not saved up.
  - Only the falling body breaks. The standing tower takes no damage (Revisit list). Pieces under 0.5 m do not break, as with hits. Pieces broken by landing are not slippery and get no shove.
  - Landings are not in the hit log. They have their own list and seeds (`DestructibleStructure.Landings`), because Unity's physics is not exactly repeatable and they would change the seeds of later hits, and with them the standing tower. So the hit records still give the same standing tower, but no longer the same fallen pieces.
  - The hardest landing is carried out first, within the 8 ms per frame for breaking. The readout says "Last landing (depth 2)" instead of "Last break".
  - Measured in PlayMode tests: a 3.6 t block stays whole from 1.5 m, breaks at depth 2 from 4 m and depth 3 from 40 m. After a base cut (2 runs) the top (665 t) broke once, at 17.6 and 8.8 m/s, both depth 4, and lost 24 and 41 t; 22 and 34 small landings, all depth 1. Bodies went from 266 to 461 and 556 (the cap of 300 is Step 5). Longest frame 14 and 20 ms, but run without a window, so not a real frame rate. The warm-up does not practise landings.
  - Tests: EditMode 564 to 583. First PlayMode tests: 5 of 5 passed (`Tests/PlayMode/LandingTests.cs`). Two deliberate bugs (no pause, turning ignored) made the two tests for them fail.

- Slice 4d built and closed (2026-12-24, the owner did the Play check and reported that it was good): big landings split a body along a few large cracks. Code choices (not game rules), all values placeholders to tune:
  - A few points are spread through the stone of the whole body, and every spot goes with the nearest one. The cracks are the flat planes in between. They cut through slabs and ignore the seams. The spot that touches still breaks as in 4c.
  - Parts: 2 just over the limit, one more each time the energy grows by the limit again, at most 5 (`mostSplitParts`). Only bodies of at least 8 m³ (`splitLeastVolume`, about 20 t). Both in the fracture file. Parts that are still that big can split again when they land hard after the pause.
  - `LiveChunk.Side` says which part a chunk is in; chunks on different sides let go of each other. A crack that goes less than 5 cm into a chunk (`grazeDepth`) does not cut it, and chunks under 0.5 m stay whole.
  - Straight slab edges, as a share of the surface where large parts come apart (8 cases: 4 cuts, 2 and 5 parts): 0.0 to 0.2% in seven, 8.1% in one (limit 10%). This measures the large cracks only, not the whole outline of what stands or falls.
  - Each split also leaves up to about 13 tiny splinters, which are bodies of their own.
  - Measured in one PlayMode test run: the top (665 t) landed at 17.1 m/s and split in 5 (175, 161, 127, 121 and 60 t). Most break work in one frame 26 ms, longest frame 28 ms, without a window, so not a real frame rate. 539 bodies at the end.
  - Tests: EditMode 583 to 600, PlayMode 5 of 5.
  - If the owner finds the cracks too flat: zigzag cracks made from smaller cells, as the plan says.

- Evaporation, a new design requirement (owner, 2026-12-24): most spells evaporate some of the matter they destroy (pieces crumble and dissolve). The amount varies per spell and is stored in each spell's data. For the Icicle test spell, the pieces it hits directly dissolve. Nothing is built yet.
  - It becomes Step 4 slice 4e, after 4d. The old 4e (measure, smooth, close Step 4) is now 4f, so the final numbers include evaporation. Older entries that said "for slice 4e" about measuring now say 4f.
- Slice 4e plan, proposed (2026-12-24) and since answered and built, see the two entries below. Two parts as before: logic and tests, then the scene.
  - Data: `evaporation` in the Icicle file, from 0 (nothing dissolves) to 1 (everything hit directly dissolves). Icicle: 1. In between, the pieces nearest the impact go first, until that share of the directly hit volume is reached. The dissolve time is a look value for all spells, so it goes in the fracture file.
  - Validator: `evaporation` must be a real number from 0 to 1, and the dissolve time above 0 and finite. Each check gets a test with a wrong value.
  - Hit directly: the small loose pieces made by this hit that come within half the icicle's width of the impact point (0.6 m at power 1, about 1 cm at power 0), and always the piece at the impact point itself. Worked out from the shapes in the chunk list, not from physics, so the same hit always dissolves the same pieces. The hit record also stores the width and the evaporation value, so records still give the same chunks.
  - Order inside one hit: break, choose what dissolves, take it out of the chunk list, update the attachments, then find what falls. The same for the wall and for fallen bodies, which get lighter. Numbers of dissolved pieces are never reused.
  - Attachment graph: small loose pieces hold nothing up already, so dissolving them drops nothing new by itself. If an attached chunk dissolves, its attachments go with it, and whatever only it held up falls in the same hit, by the normal rule. Rubble is different: something resting on loose pieces is held by physics, so it sinks when they dissolve, and resting bodies must be woken up for that.
  - Look (placeholder): the piece shrinks to nothing while it fades, about 0.4 s. It has no collider and no body from the start of the hit, so it blocks nothing and is never saved. Fading needs a see-through version of the stone materials, which adds draw calls while it lasts.
  - Shove: dissolved pieces get none. Their share of the icicle's momentum counts as absorbed, so the other pieces don't fly faster than now.
  - Volume tests: dissolved volume is counted separately (also in the break result and the readout). Standing + fallen + dissolved = volume before, for the wall and for a moving body. With `evaporation` 0 the pieces are exactly the same as today, and the dissolved volume is 0.
  - More tests: the right pieces dissolve on a moved and turned body; a bridge held by one chunk falls when that chunk dissolves; the same records give the same chunks; no objects or meshes are left behind.
  - Landing damage (4c, 4d) has no spell, so it evaporates nothing. Key `B` uses the Icicle's value. Limiting debris stays in Step 5.
  - Play check: shoot the wall, the falling top and the landed top. The pieces at the hit dissolve, the ones around them fly off as before.
- Questions to the owner before 4e was built (answered below):
  1. "Hit directly": everything within half the icicle's width of the impact (recommended: a bigger icicle dissolves more), or only the one piece at the impact point?
  2. Large leftovers and small attached chunks that are hit directly but don't break: stay (recommended, so a hit never removes a big block at once), or dissolve too? If they stay, dissolving never makes anything lose its support with the Icicle, but the rule above is still built and tested for other spells.
  3. Same `evaporation` at every power (recommended for the test spell), or changing with power?
  4. Look: shrink and fade in place for about 0.4 s (recommended), or fall while dissolving?

- Evaporation answers from the owner (2026-12-24), all as temporary placeholders, because every spell will be different:
  - Hit directly = within half the icicle's width of the impact. Large chunks that are hit but don't become small pieces stay. The same share at every power.
  - Look: the dissolving pieces break into many smaller particles, and those shrink and fade in 0.4 s. Other spells will look different later: bright beams, for example, will just remove the stone.
- Slice 4e built and closed (2026-12-24, the owner did the Play check and reported that it looks great). Differences from the proposed plan, and code choices:
  - The whole look is in the spell's file, not the fracture file, because it differs per spell: `evaporation` 1, `dissolveMaterial`, `dissolveParticles` 30 per piece, `dissolveSeconds` 0.4, `dissolveDrift` 0.5 m/s. Without a dissolve material the pieces are simply gone, which is what a bright beam needs.
  - `DestructibleStructure` only takes the stone away and lists the pieces (`Evaporated`). The spell's side draws them (`DissolveEffect`, one particle system). The hit record stores the share and the radius, so records still give the same chunks.
  - Dissolved pieces take their share of the icicle's force with them. Bodies that rested on something dissolved are woken, so they fall.
  - On a moving body the particles stay where the hit was, they do not fly along.
  - The planned test with a bridge held by one dissolving chunk was not written: with these rules only loose pieces dissolve, and they hold nothing up.
  - Measured: a tier 4 hit with radius 0.6 m on undamaged wall dissolved 19 of 84 pieces (3.0 m³). After a base cut in Play mode 657 bodies in one run; longest frame 28 and 29 ms, without a window.
  - Checked in pictures taken by a temporary script (not kept): particles, shrinking, fading, and the hole that is left.
  - Tests: EditMode 600 to 613, PlayMode 5 to 7.

- Slice 4f built and closed (2026-12-24, the owner did the Play check and reported that everything was good): collapse measured and smoothed. Numbers: `docs/spike-results.md`, "Step 4". Code choices (not game rules):
  - Measured first: the frame in which the top landed took 31 to 43 ms, letting its parts go up to 31 ms, and the first hit after starting Unity 34 ms (limit 33).
  - A landing with large cracks is now done in three steps that may be in different frames: the break where it touches, the large cracks, working out what still holds together. Until the last step it moves on as one body. A hit in between goes first, and the cracks then go through what is left.
  - Letting go more than 20 bodies (`mostBodiesInBusyFrame`, fracture file, tune) waits for a frame without other breaking work.
  - The hidden warm-up also practises a whole hit with its shove, large cracks, and the dissolve particles.
  - Result: longest frame in a collapse 26 ms, also with 12 quick shots at the falling top.
  - New PlayMode test `SameTowerTests`: a whole collapse with evaporation, landings and shots at the top, at 144, 60, 15 and uneven frames per second. What stands is identical to the last bit after each of the 24 hits, while the number of landings differed (172 to 228). A deliberate bug (seed depending on the frame length) made it fail.
  - `tools/measure-breaks.ps1` has new switches `-Collapse` and `-Rapid`. New Profiler names for evaporation, large cracks, shove, loose pieces and particles.
  - NOT solved: many quick shots at a standing tower. 15 shots leave about 4,000 bodies and 14 to 29 fps, because rubble breaks again on landing and nothing limits it. Half or more of the slowest frames is Unity's physics, so spreading work does not help. Proposal, not built: the cap on live debris, which is Step 5 of the baseline test. It should come right after Step 4 and before the draw-call plan, because it also removes most of those draw calls.
  - Found while testing: after `B`, the top lands hard and splits in only about half of the cuts (26 of 48 with the new code, 25 of 48 with the old, within 14 s, no window). Otherwise it sinks onto its own rubble and stays one piece. Not changed. For the owner to judge.
  - `TheTopSplitsWhereItLandsAndThenComesToRest` failed once because of that. It now drops the cut-off top from 10 m beside the rubble, so it always lands hard.
  - Tests: EditMode 613 to 614, PlayMode 7 to 8.
- Step 4 closed (2026-12-24). Owner decisions with it:
  - Order: the debris limit (Step 5) comes next, before the draw-call plan. This replaces "after Step 4" in the draw-call entries above. The draw-call plan still comes before Step 7.
  - The Step 5 plan must cover two things: the cap of 300 live bodies, and rubble that breaks again on landing (about 8 new bodies each time, which is where most bodies come from).
  - Extra debris is removed with the existing evaporation animation (`DissolveEffect`: particles that shrink and fade). To solve in the plan: that code is on the spell's side (`Magic/`), and the destruction code cannot call it directly.
  - The top sometimes staying in one piece is fine for now, see the Revisit list.

- Step 5 plan (debris cap) approved by the owner (2026-12-24), with all recommended answers. Only slice 5a may be built first. A *body* is one object that Unity's physics moves; it holds one chunk (a loose piece) or many (the fallen top).
  - Answers:
    1. The cap counts bodies, 300, resting ones included. Chunks are shown but not capped.
    2. Lying still goes first, oldest first; then moving, oldest first; bodies of 8 m³ and up last. (Replaced 2026-12-24: only size counts, see slice 5b below.)
    3. Bodies under 1 m³ stay whole when they land (tune in 5c). This changes the 4c rule that every size breaks from the same height. Spells still break small pieces.
    4. Single pieces under 0.25 m dissolve as they break off, instead of becoming bodies.
    5. Debris uses the Icicle's dissolve look, with about 10 particles per piece instead of 30.
    6. Thin pillars that snap under weight wait until Step 6 works (Revisit list).
  - Never exceeded: all bodies are made in `LetGo`, so room is made there before any new body exists. If one break makes more than the cap, its smallest new pieces dissolve without becoming bodies.
  - Dissolving: body and collider go at once, only particles remain for 0.4 s, and they keep the piece's speed. A landing the body was waiting to carry out is dropped. Neighbours are woken, so what rested on it falls.
  - The cap only touches the `Fallen` list, never `Live`, the hit log or the hit seeds.
  - Slices, each committed as logic with tests, then scene, then a closing commit after the owner's Play check:
    - 5a: counter on screen, more numbers in the measuring script, "before" numbers for 15 shots.
    - 5b: the cap with the simplest rule (oldest first, big ones last, pieces just vanish). `SameTowerTests` also with a cap of 10. 15 and 50 shot numbers.
    - 5c: small rubble stays whole on landing (value in the fracture file, validator check, rule in `destruction.md`).
    - 5d: dissolve look for debris (`DissolveEffect` moves to `Destruction/`), then single pieces under 0.25 m dissolve.
    - 5d, added by the owner (2026-12-24): larger chunks that are removed split into several smaller chunks first, and those again if needed, until they are small enough to dissolve or after 3 rounds. Proposed, not yet confirmed by the owner:
      - What is left after round 3 dissolves whatever its size.
      - The splitting pieces are only drawn (no body, no collider), so they never count toward the cap of 300 and the cap stays exact.
      - To settle at the start of 5d: from what size a chunk splits, into how many pieces, how long a round takes, and whether it also applies to what a spell dissolves. The number of drawn pieces needs its own limit: 4 pieces per round is already 64 after 3 rounds.
      - It becomes its own part of 5d, after the plain dissolve works.
    - 5e: lying still first, then moving. (Skipped, owner decision 2026-12-24, see below.)
    - 5f: measure, warm-up for removal, smooth, close Step 5. Only if a frame passes 33 ms: clear a few still pieces early.


- Slice 5a built and closed (2026-12-24, the owner did the Play check and reported that it seems good): the debris counter. Code choices (not game rules):
  - The readout has a line like "Debris 128 / 300 bodies   (40 moving, 210 chunks)", counted again four times per second. "Moving" means Unity has not put the body to rest. The limit comes from the budgets file (`maxLivePhysicsChunks`; the name says chunks, but it counts bodies). Nothing is limited yet, so the number passes 300.
  - `DestructibleStructure.CountDebris`, `MostBodies`, and `BodiesFromLandings` (for measuring).
  - `tools/measure-breaks.ps1 -Rapid` also prints most bodies, and how many came from landings.
  - "Before" numbers: `docs/spike-results.md`, "Step 5". 15 quick shots leave 3,562 and 3,916 bodies; about 89% come from landings, nearly all of bodies under 1 m³.
  - For 5e: over 90% of the bodies still counted as moving when the shots were over, so "lying still" cannot simply mean "Unity put it to rest". Use the speed instead (`lyingStillSpeed` exists).
  - Tests: EditMode 614 to 616, PlayMode 8 to 9.

- Slice 5b built and closed (2026-12-24, the owner did the Play check and reported it clear): never more than 300 bodies. Code choices (not game rules, unless marked):
  - Owner decision (2026-12-24), replaces answer 2 of the plan: big parts go last, based only on size, not on age. So the smallest go first, old or new (pure code in `DebrisCap`). This holds for one huge break too. The first version went by age, with 8 m³ as "big"; that value is gone. Removed debris just vanishes until 5d.
  - Follows from it: once the cap is reached, small chips of a new shot can vanish at once while larger old rubble stays.
  - To settle before 5e: that slice was "lying still first, then moving". With only size counting, ask the owner whether 5e is still wanted.
  - `DestructibleStructure.MakeRoom` runs inside `LetGo`, the one place that makes bodies, before any new one exists. What rested on something removed is woken.
  - `MostBodies` comes from the budgets file. Tests can set their own.
  - Five old tests compare or add up all debris and need more than 300 bodies, so they set 10,000: `EveryPieceHasItsNumberMaterialsAndExactCollider`, `CuttingABodyAllAroundSplitsItInTwo`, `HitsWhileItFallsAndWhilePiecesWaitForTheirObjects`, `TheRecordsAloneGiveTheSameChunksWhateverThePhysicsDid`, `RecordsWithDissolvingGiveTheSameChunks`.
  - `SameTowerTests` also runs with a cap of 10: same standing tower. It counts the real bodies before every physics step and checks that no objects or meshes are left behind.
  - For Step 6: with the cap, the hit records alone still give the same standing tower, but no longer the same debris.
  - Measured (`docs/spike-results.md`): after 15 quick shots 252 fps instead of 37 and 30; no frame of the game's own part over 33 ms, also with 50 shots.
  - Tests: EditMode 616 to 624, PlayMode 9 (one of them extended).

- Slice 5c built and closed (2026-12-24, the owner did the Play check and reported that it looks good, so the limit stays 1 m³): bodies under 1 m³ stay whole when they land. Code choices (not game rules):
  - The limit is `landingLeastVolume` in the fracture file (1 m³, tune; 0 means every size breaks). The validator rejects a negative value and one above `splitLeastVolume`. It counts the whole body, so a small group under 1 m³ stays whole too.
  - The rule is `LandingDamage.StaysWhole`, asked when a touch-down is noticed (`DestructibleStructure.Touched`). Hits do not ask it.
  - The smallest whole slab of the tower is 1.34 m³, so every slab can still break. A test guards that: a limit above it would fail.
  - Measured (`docs/spike-results.md`): during 15 quick shots 13 landings broke something, instead of 318 in slice 5b, none of them small. The cap of 300 is still reached.
  - Tests: EditMode 624 to 633, PlayMode 9 to 11.

- Slice 5d parts 1 and 2 built and closed (2026-12-24, the owner did the Play check and reported that it is good, so the look and the 10 particles stay): removed debris dissolves. Code choices (not game rules):
  - `DissolveEffect` moved from `Magic/` to `Destruction/`. How it looks is a `DissolveLook` (material, particles, seconds, drift). Each spell keeps its own in its file; the Icicle's file did not change. Debris has its own in the fracture file (10 particles, 0.4 s, 0.5 m/s drift, the same material as the Icicle, all tune).
  - The particles start where the piece is now and keep its speed and spin.
  - What the cap removes dissolves this way (`DestructibleStructure.DissolveBody`). Bodies far below the floor still just vanish.
  - Single pieces under `minChunkSize` (0.25 m, longest side) dissolve at the break and never become bodies (`DissolveTooSmall`). At the break and not when bodies are made, so the result does not depend on the frame rate. A small chunk that holds on to others stays. They take their share of the icicle's force along, so the other pieces do not fly faster.
  - They are rare: 14 pieces in 24 hits on the wall, and 91 pieces (0.09 m³) in a test with a base cut and 100 physics steps of shots. So most of what fades is removed by the cap.
  - The readout adds them to "dissolved". `DestructibleStructure.Dissolved` counts all debris that dissolved; with what stands, fell and evaporated it adds up to the whole tower (tested).
  - Measured (`docs/spike-results.md`): particles cost at most 5.3 ms in a frame. Two single frames were over 33 ms: 34.7 (first hit after starting Unity) and 36.6 (many bodies let go and removed at once). For slice 5f.
  - Larger chunks that split up to 3 times before dissolving: part 3, see the next entry.
  - Tests: EditMode 633 to 636, PlayMode 11 to 13. The Icicle's look is pinned to numbers taken from the code before the move. Six older tests now count dissolved pieces too.

- Slice 5d part 3 built and closed, and with it slice 5d (2026-12-24, the owner did the Play check and reported that it looks good, so the values stay): large removed chunks split before they dissolve. The owner took all suggestions, and said it is mainly for later in the game, when larger things are dissolved. So it goes by size, and ordinary rubble dissolves as before.
  - Values (fracture file, all tune): chunks over 2 m (longest side) split into 4 parts (`dissolveWholeSize`, `dissolveSplitPieces`), 0.15 s per round, at most 3 rounds. After that what is left dissolves whatever its size. At most 200 splitting pieces at once; above that, chunks dissolve right away.
  - Only for removed debris now. The values are part of the look (`DissolveSplit` in `DissolveLook`), so a later spell can have its own. The Icicle's does not split.
  - Code: `DissolveSplitter`. The pieces are only drawn (`Graphics.RenderMesh`): no bodies or colliders, not saved, never counted toward the 300. They fly straight on with the chunk's speed and spin, without gravity, so one can pass through the floor in the at most 0.45 s it takes.
  - Every chunk of a removed group splits on its own.
  - Found by `SameTowerTests` while building: the rotation of spinning pieces drifted through rounding until Unity complained. It is normalised every step now.
  - Measured with four base cuts: no frame of the game's own part over 33 ms (longest 25.5 ms). The first large split after starting Unity is not in the warm-up, that is for 5f.
  - Tests: EditMode 636 to 643, PlayMode 13 to 14.

- Slice 5e skipped (owner decision 2026-12-24): only size decides which debris goes, not whether it lies still or moves. Reason: 5e would let a big stone lying still vanish before a small moving one, against the rule that big parts go last, and removed debris now fades, which hides the removal. If it ever bothers in a bigger scene: size first, and among pieces of about the same size the still one goes first.

- Slice 5f built and closed, and with it Step 5 (2026-12-24, the owner did the Play check and reported that it seems good): removal in the hidden warm-up, everything measured again. Numbers: `docs/spike-results.md`, "Step 5". Code choices (not game rules):
  - `TowerSpawner.WarmUp` also breaks one slab while no bodies are allowed, so all debris is removed, and splits one large cube through all its rounds (`DestructibleStructure.WarmUpDissolving`, `DissolveEffect.WarmUp`). The practice itself is now `TowerSpawner.Practise`, so a test can look at it.
  - The first removal of a scene took 4.0 to 6.2 ms before and 0.5 to 2.1 ms after.
  - No frame of the game's own part over 33 ms (longest 31.0), so clearing still pieces early was not built.
  - Little room: the first hit after starting Unity takes about 30 to 31 ms. Old code varied from 22.6 to 32.6 ms, so a small slowdown by this slice cannot be ruled out.
  - Measure only with other programs closed: with a game running everything took about twice as long and four frames passed 33 ms.
  - `CuttingABodyAllAroundSplitsItInTwo` failed once: since 5d it did not count tiny pieces that dissolve. Repeated 30 times on the old code, it would have failed 5 times. It and two other tests now count them.
  - Tests: EditMode 643 to 645, PlayMode 14.

- Step 6 plan (save and reload) approved by the owner (2026-12-24), with one change: debris is not saved. A *snapshot* is a file that lists the chunks that exist now. Only slice 6a may be built first.
  - Answers:
    1. Debris is not saved, neither settled nor moving. Loading always clears existing debris and never restores any. Fallen sections, a fallen top included, do not exist after loading. Large fallen sections could be saved later if it feels wrong (Revisit list). This settles the open question from Step 5.
    2. The hit log goes in a separate, optional file. Loading must work without it. (Narrowed on 2026-12-24: a debug tool only, see "Hit log is debug-only and capped" below.)
    3. Debug keys `K` (save) and `L` (load), one save slot, and loading only when `L` is pressed.
    4. Save files go in Windows' per-user game folder, outside the project, so they are never committed. The Console prints the path.
    5. If a save is damaged, say that a backup exists but do not load it automatically, so an older tower never appears unnoticed.
    6. Order: Step 6, then load-bearing failure (thin pillars), then the draw-call plan, then Step 7. Raise the pillars as soon as slice 6e closes.
    7. The 100 KB limit was an early guess. The new limit is set from measurements.
  - Slices:
    - 6a: thin version. Standing chunks to JSON and back, keys, readout.
    - 6b: broken towers. All marks, attachments, save seed, next chunk and hit numbers. The same next hit on the original and the loaded tower gives identical pieces. A second save and load changes nothing.
    - 6c: hit log as a debug tool (changed by the owner on 2026-12-24, reasons below). A debug setting that writes the hit log file, the cap on the list in memory, and the separate determinism test. Tests: the list never holds more than N hits and drops the oldest first; numbers and seeds carry on unchanged past the cap; the tower loads identically with the hit log file, without it, and after hits were dropped.
    - 6d: file safety and versions. Write to a temporary file and swap it in, keep a backup, clear errors for missing, damaged or wrong-tower files. Freeze the format as version 1, with a sample file that must always load.
    - 6e: measure size, save time and load time at 0, 10, 50, 100, 200 and 500 hits, then close Step 6.
  - If the file is too big: zip the JSON first (built into C#), binary only after that.

- Hit log is debug-only and capped (owner, 2026-12-24). It changes slice 6c. Nothing of it is built yet.
  - The hit log is a development and testing tool, not part of normal saves.
  - Writing the hit log file is a debug setting: on in development, off by default in a shipped game.
  - The list of hits in memory keeps only the most recent N, so it can never grow without limit. N: 4,000 (tune, in a data file). One record is about 80 bytes, so that is about 0.3 MB, and it is 8 times the largest test in 6e (500 hits). Proposed together with the 6b Play check; the owner answered "everything looks good", taken as a yes.
  - The save snapshot keeps only the counters: save seed and next hit number. They are all that later hits need to get the right seeds.
  - What follows from it: a hit's number is no longer its place in the list once old hits are dropped, so the next number must be counted separately. Replaying hits from an untouched tower (the determinism test) only works while none have been dropped.

- Slice 6a built and closed (2026-12-24, the owner did the Play check and reported that it all seems to work): what stands of the tower is saved to a JSON file and loaded back. Code choices (not game rules):
  - `StructureSnapshot` (`Destruction/`) holds the chunks, turns them into JSON with one line per chunk, and fills an empty `LiveChunks`. `SaveFile` writes and reads the file. `TowerSpawner.TakeSnapshot` and `Load`, `DestructibleStructure.AddSaved`, and in `BaselineCaster` the keys `K` and `L` and a readout line with chunks, KB and milliseconds.
  - The marks of each chunk and the next chunk number are saved already, because a loaded tower cannot be broken properly without them. Still for 6b: attachments (worked out from the shapes for now), the save seed and the hit number. So the first shot after a restart does not yet break the same as it would have without one.
  - Unity's own JSON tool (`JsonUtility`) gives every number back exactly, except that it turns -0 into 0. That is the same number, so 0 is written from the start.
  - Loading also removes icicles in the air, the yellow markers and a running base cut. Flux, power and mastery stay as they are.
  - Saving works while a break is still being built: the list of standing chunks is complete at the hit.
  - The save is read before the old tower is removed. A missing save only gives a message. A damaged one is not handled properly yet (6d).
  - The file is `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Unascended\Saves\baseline.json`. `DefaultCompany` is Unity's placeholder company name; changing it in the project settings later moves the folder.
  - First sizes, from tests: untouched tower 114.9 KB (180 chunks), after one tier 4 hit 144.2 KB (199 chunks). Already over the old 100 KB guess. 6e measures properly.
  - Tests: EditMode 645 to 653, PlayMode 14 to 17.

- Slice 6b built and closed (2026-12-24, the owner did the Play check and reported that everything looks good): a broken tower comes back complete, and later hits do the same as without saving. Code choices (not game rules):
  - Each chunk's line in the file lists the earlier chunks it holds on to and the area they touch over. Loading takes these as they are (`Attachments.SetSaved`) and no longer works them out from the shapes. Only new pieces are compared with their neighbours after that.
  - The first line also has the save seed and the next hit number. After loading, the caster starts a new, empty hit list that goes on with them (`HitLog.SaveSeed`, `NextNumber`), so the next hit gets the seed it would have had.
  - `K` during a break waits until every piece has its object and the falling parts are let go (3 frames in the test), then saves the tower as it is then. `L` pressed meanwhile waits for that save. A waiting save goes before the hits of its frame, so quick shots cannot hold it up.
  - Files from slice 6a are refused with a clear error in the Console: they have no attachments, so the whole tower would fall at the first hit. The version stays 1, because the format is only fixed in 6d.
  - A tower of which nothing stands saves and loads as an empty one with its floor.
  - Size in the test: 310.2 KB after 50 mixed hits (271 chunks, 545 attachments). 6e measures properly.
  - Tests: EditMode 653 to 661, PlayMode 17 to 19. The 50-hit test loads without fracture data and without hit records.

- Slice 6c built and closed (2026-12-24): the hit records go in a second file that no save needs. The owner asked Claude to do the Play check. A temporary script did it in a normal Unity window with a pretend mouse and keyboard and the real save file: 4 shots, `K`, 2 more shots, `L`, Play stopped, hit file deleted, Play started, `L`, one more shot. Both loads gave exactly the saved tower, the second with one warning, and the next hit got the right number. Claude also compared the screenshots. Code choices (not game rules):
  - `HitFile` (`Destruction/`) writes `baseline.hits.json` beside `baseline.json` each time `K` saves, one line per hit, and `L` reads it back into the debug list. The tower itself only ever comes from the save.
  - Two saves can have the same save seed and number of hits (the test scene always uses 12345). So the hit file holds a *fingerprint* of its save: one number worked out from every byte of that file.
  - Missing, damaged or from another save: one warning in the Console, an empty hit list, and the tower loads as always. Hits go on with the numbers and seeds from the save.
  - Settings in `Data/Saves/BaselineSave.asset`: `hitFile` (development only, always, never; now development only, so off in a shipped game) and `mostHits` (4,000). Switched off, the file is neither written nor read, and there is no warning.
  - The list in memory drops the oldest hits first. `HitLog.NextNumber` is counted separately, and `BreakMeasurement` uses it instead of the length of the list.
  - Determinism test, apart from saving: 57 hits (50 on the wall, some on fallen chunks, then the base cut) go through the file to an untouched tower. The same chunks, marks and attachments stand before the cut (271 chunks after the first 50 hits) and after it (1 chunk). Replaying only works while no hits have been dropped.
  - Size: 21.4 KB for 57 hits.
  - Tests: EditMode 661 to 674, PlayMode 19 to 20.

- Slice 6d built and closed (2026-12-24): safe saves, and the format fixed as version 1. The owner asked Claude to do the Play check. A temporary script did it in a normal Unity window with a pretend mouse and keyboard and the real save path: `L` with no file, `K`, a shot, `K`, the file cut in half (by the script, not in Notepad), another shot, `L` (message, tower and 112 pieces of rubble unchanged), `K` (good backup kept), a shot, `L` (tower as saved, no rubble). Claude also looked at the screenshots. The owner's own save was put back unchanged; it is from before 6d, so it is refused until the next `K`. Code choices (not game rules):
  - `SaveFile.Write` writes `baseline.new.json`, makes Windows put it really on the disk, and swaps it in. The save before becomes `baseline.backup.json`. A damaged save never replaces the backup: the older, good backup stays, or `K` after damage would destroy the last good copy.
  - If saving fails (disk full, file open in another program), the message is "Not saved!", both old files stay, and an `L` that waited for this save is dropped, so no older tower appears.
  - The file ends with a *checksum*: one number worked out from everything before it (`Checksum`, also used for the hit file's fingerprint). Any changed or missing character shows. It finds accidents, it does not stop cheating.
  - `SaveFile.TryRead` gives a reason instead of an exception: missing, cannot be opened, damaged, another tower, newer game. All are checked before the old tower is removed, so it stays, with its debris and hit list. One warning in the Console with the details and paths. For a missing or damaged save it says that a backup exists and how to use it by hand. A backup that cannot be loaded is not called good.
  - A save with the right checksum but impossible contents (written wrongly by the game itself) counts as damaged too (`StructureSnapshot.FindNonsense`).
  - "Another tower" goes by the name of the tower's data file.
  - Saves from before 6d have no checksum and are refused as damaged. They are not kept as a backup either.
  - Version 1 is fixed. A change of format needs the next number, an upgrade step (`SaveUpgrades`, from each version to the next, so old steps never change) and a sample file. `EveryVersionHasASampleAndAnUpgrade` fails if one is missing. In every version the file stays JSON with a "version" number and ends with this checksum, so an older game can tell "newer" from "damaged". Zipping the file in 6e would need a decision about that.
  - The sample is `Tests/EditMode/SampleSaves/save-v1.json`: 208 chunks after 5 hits, 178.7 KB. Never change it. `.gitattributes` keeps its line endings, because the checksum counts them.
  - The upgrade tests use made-up formats numbered -1 and 0, since there never was a version before 1.
  - Tests: EditMode 674 to 695, PlayMode 20 to 22.

- Material-based stress fracturing planned (owner, 2026-12-24). A new design requirement, nothing of it is built. Details: `docs/design/destruction.md`, "Material-based stress fracturing".
  - Simple version, right after Step 6: the strength of a connection (from contact area and material) against the weight above it, on the same attachment graph. This is the load-bearing failure of the Revisit list.
  - Full version, later, after the baseline test: stress concentrates and spreads, and cracks form along the lines of stress.
  - Material data files gain mechanical properties. The exact list is open. Candidates: density, strength under compression and under tension, toughness (energy to break), brittle or ductile behaviour.
  - Reason for defining them once per material: the same properties should drive penetration energy, landing damage and load-bearing failure.
  - Exist already in `DestructibleMaterial`: hardness tier, indestructible flag, density, landing strength (`strength`, energy per m³) and `leastHoldingArea`. Open: how landing strength relates to toughness.

- Slice 6e built and closed (2026-12-24, the owner did the Play check and reported that it looks fine): saving and loading measured. Numbers: `docs/spike-results.md`, "Step 6".
  - `tools/measure-breaks.ps1 -Save` (code in `Tests/Measure/SaveMeasurement.cs`): fixed hits that are the same in every run, with the real keys, into its own files. `-Full` does four patterns twice, `-Pattern` one pattern once.
  - 500 tier 4 hits are not possible on this tower: its top falls at hit 21, and nothing is left to hit after 27. So patterns that last longer were added. Tier 1 lasts longest, 387 hits.
  - The size follows the chunks that are left, not the hits. But it grows while a tower stands: up to 1,085 KB with 785 chunks.
  - New limits for this test (owner): at most 1.5 KB per standing chunk and 1.5 MB for this tower, unzipped. Reason: worst measured 1.39 KB and 1.06 MB. The old 100 KB was a guess for an event log; even an untouched tower is 126.7 KB.
  - Saving made frames of up to 55 ms, so the owner added slice 6f.

- Slice 6f built (2026-12-24): saving in the background. Reason: making the text and waiting for the disk took nearly all of the time. Code choices (not game rules):
  - `BackgroundSave` (`Destruction/`) runs `SaveFile.Write` on another thread, with a copy of the chunks (`StructureSnapshot`) and of the hit list. It writes one save at a time.
  - `K` while a save is being written copies the tower at once and writes that next. A still newer `K` replaces the one that waits, so not every `K` ends in a file of its own. `L` waits for the last of them.
  - Closing the game or stopping Play waits until a save that has begun is written. A `K` that still waits for a break to be finished is lost then, as before.
  - The readout shows the time in the frame, then the time in the background.
  - Tests: the file, its backup and its hit file are the same to the last byte as from a direct save, although the tower breaks on and is thrown away meanwhile. In the scene: three `K` and an `L` while the tower breaks, and closing the scene during a save. The tests hold the background thread still, so they do not depend on luck.
  - Measured: longest frame 15.7 ms in 124 saves. Loading still makes one long frame (up to 120 ms with 715 chunks), accepted for now.
  - Tests: EditMode 695 to 696, PlayMode 22 to 24.

- Saves for cities (owner, 2026-12-24), nothing of it is built:
  - Untouched buildings do not need saving, they come from the baked data. So saves hold damaged structures only.
  - A compact format and incremental saves (only what changed since the last save) matter for cities: 1,000 towers at 1 MB each would be about 1 GB.
  - Zipping and saving only changed structures wait for cities. Measured already: zipped, the big saves are about a third of the size.

- Step 6 closed (2026-12-25): the owner checked slice 6f in Play mode. Save and reload is done.

- Load-bearing failure (thin pillars) plan approved (owner, 2026-12-25). Slices: L1 the top falls (thin version), L2 the pillar breaks well, L3 balance, L4 measure and close. One per session, each with a Play check by the owner.
  - Method: *maximum flow*. All weight must find a way to the floor through the connections, none carrying more than contact area x `loadStrength`. Rejected: passing weight down chunk by chunk, because the chunks beside a hole get too much and a gap of about a quarter of the base could fell the tower (calculated).
  - Looked at once per hit that breaks something, in the hit itself, before any physics.
  - L2: an overloaded pillar breaks with the normal crack code at the overloaded contact, at most 6 spots per hit (data value). Tests: pieces fill the pillar exactly, never more spots than the limit, the top still falls when a pillar is too small to break, the cap holds. Owner checks: it shatters, does not look boxy, and the top does not hang on its rubble.
  - L3: at heights 0.5 m apart, each connected part above that height is looked at. If its center of mass is not over the outline around its remaining contacts, those let go and physics tips it. Tests: 5 of 12 sides left on one side tips, 8 of 12 stands, an untouched tower and a small ledge stay, same hits same result, and in Play mode the top moves toward the missing side. Readout "gave way: balance".
  - L4: both checks join the warm-up, `measure-breaks.ps1` reports their time, results in `docs/spike-results.md`. Limit: no frame over 33 ms.
  - Owner's answers:
    1. Two material values, each defined once: `strength` (energy, for landing and later penetration) and `loadStrength` (weight per area). One number cannot serve both: 50,000 against 1,230,000.
    2. With the balance check (L3) a tower cut from one side falls when just over half of its base is gone. The 60% holds for damage spread around the base.
    3. The balance check skips parts under 8 m³, as a data value.
    4. An overloaded tower in an older save stands until its next hit. Loading checks nothing.
  - Owner's notes: `loadStrength` and the failure share must be easy to tune in Play without code changes. Every changed test or measurement is listed with its reason. If the checks push a frame over 33 ms in L4, first try checking only near the damage, and bring that result with the options.

- Slice L1 built (2026-12-25): thin pillars give way and the top falls. Code choices (not game rules):
  - `LoadCheck` (`Destruction/`): the sums, without scene objects. Whole newtons, so the same chunks always give the same answer. Tested against trying every possible part of 60 random small walls. The contact with the floor is worked out from the chunk's shape (`LiveChunks.FloorArea`).
  - `DestructibleStructure.GiveWay`: pillars break into 8 even loose pieces (`pillarPieces`, fracture file), the part above falls by the existing rules, and the rest is checked again until it holds. Seeds come from the hit's seed, so later hits keep their numbers and seeds.
  - Which chunk is the pillar: the one that held the part up, when it could not carry that whole part alone, and the one above when it is smaller (or when the other is sound). The first rule was "the smaller of the two". With it the top stayed propped up on a stump in 1 of 10 base cuts. More pieces per pillar did not help (tried up to 40). With the new rule 0 of 20 jammed, with 4, 8, 12 or 16 pieces, and the top had sunk 1 m after 2.5 s on average.
  - Tuning: change `Load Strength` in `Data/Materials/Stone.asset` during Play. It counts from the next hit, and the readout shows the share at once ("Load: falls below 40% of the base"). The share is not a second setting, it follows: height x density x gravity / `loadStrength`. For 30% set 1,635,000, for 50% 981,000. Changes to data files during Play stay after stopping.
  - The save format did not change (version 1). Nothing half-failed is ever in a save.
  - `B` now needs 2 shots, before 5: the second one flies through the first hole and hits the far wall, and together they take about 64% of the base. Hardly anything of the base stands afterwards.
  - The validator refuses a tower so high that it would fall under its own weight.
- Tests and measurements changed by slice L1:
  - Edited: `LandingTests.TheTopSplitsWhereItLandsAndThenComesToRest`, only its log line. It read the body of the top at the end, which can be gone by then because the top breaks up further. No check was changed.
  - Not edited, but they now see an earlier collapse: every test that cuts the base (`FallingTests`, `BrokenTowerSaveTests`, `SameTowerTests`, `SaveLoadTests`, `LandingTests`). `SameTowerTests` compares only 1 standing chunk at the end instead of several. It still compares all standing chunks after each of the 21 hits, 260 of them before the cut.
  - `AttachmentsTests.OnePillarLeftKeepsTheTopUp` stays true as it is: it tests only what is connected, not weight.
  - Numbers in `docs/spike-results.md` for collapses and for many hits (Steps 4 to 6) are from before L1. They are measured again in L4.
  - New: 26 EditMode tests (`LoadCheckTests`, `GiveWayTests`, validator).

- Slice L2 built (2026-12-25): the pillar breaks well. Closed: the owner did the Play check and reported that everything looks good. Code choices (not game rules):
  - `PillarBreak` (`Destruction/`) uses the crack code of a hit (`LiveChunks.BreakAround`). The spot is the middle of the overloaded contact, in the smaller of the two chunks there, or at the floor when that is where it is overloaded (`LoadCheck.Spots`, the most weight first). The other chunk gets a spot only when L1's rule says it gives way too and the first cracks left it whole.
  - At most 6 spots per hit (`Most Pillar Spots`), counted over all rounds of looking. Overloaded pillars beyond that, and pillars too small to break, come loose in one piece. What is too heavy also lets go of the floor, so it always falls.
  - The cracks run on into the part that falls, so its underside is jagged. They never go into sound wall beside the pillar.
  - A pillar whose own spot is still to come is left alone by the spots before it. Without this, pillars side by side broke into a few big slabs and the top hung on them.
  - The cracks have their own amounts (`Pillar Cracks`, fracture file), so tuning them does not change hits: reach 2.5 m, 16 small pieces, 1 large. Tried 10 settings on towers with only 1 to 4 pillars left. With a reach of 1.5 or 2 m the top often hung on pairs side by side (not down 1 m after 6 s). With 2.5 m it was down 1 m within 0.8 s in all 40 runs.
  - `pillarPieces` (L1, 8 even pieces) is gone, `Pillar Cracks` replaces it.
  - Tuning during Play, counting from the next hit: `Load Strength` in `Data/Materials/Stone.asset`; `Pillar Cracks` and `Most Pillar Spots` in `Data/Fracture/BaselineFracture.asset`.
  - Readout: a line under the load line, "cracked at 4 spots into 108 pieces", and "1 came loose whole" when that happens.
  - The save format did not change.
  - Not measured in Play: frame times. In tests a weak hit that fells the top takes about 20 to 27 ms, all in one frame. The limit is 33 ms, so a strong hit that also breaks pillars may pass it. That is L4.
- Tests changed by slice L2:
  - `DestructibleStructureTests.EveryPieceHasItsNumberMaterialsAndExactCollider`: the limit of 4 trimmed pieces stays, but a corner that looks trimmed is now measured on the collider alone, without its body. Reason: it reported 13 trimmed pieces, and alone all 13 were exact (0.0 mm). Unity had placed a body of 189 chunks 0.2 mm off, and rays that graze sharp edges made 10 to 14 mm of that. The other limits (3 mm gap, 5 cm along the ray) are still checked on the body.
  - `LandingTests.TheTopSplitsWhereItLandsAndThenComesToRest`: the floor is 160 m wide in this test instead of 40 m. No check changed. Reason: the top still splits into 5 large parts, but with the new cracks they rolled over the edge of the floor and were removed before the end (5 of 5 runs).
  - `GiveWayTests.ThePillarsSnapAndTheTopFallsAsOneBody`: also checks 4 spots, and the text of one check changed. `ReadoutShows...`: two more lines.
  - The validator checks the new values instead of `pillarPieces`.
  - New: `PillarBreakTests`, and more in `GiveWayTests`, `FallingTests` and the validator tests. EditMode 722 to 760, PlayMode 24.

- Slice L3 built (2026-12-25): balance. Closed: the owner did the Play check and reported that it looks good. Code choices (not game rules):
  - `BalanceCheck` (`Destruction/`): the sums, without scene objects. A chunk counts as above a height when its middle is. "Remaining contacts" are all attachments to chunks outside the part, sideways ones too, and where it stands on the floor. Tested against a much simpler way on 300 random piles of boxes.
  - The heights go from the top down and the search stops at the first one where something tips. So the break lies at the top of the damage and the stumps under it stay.
  - A center of mass less than 1 cm outside the outline still counts as over it, so half of the base exactly (6 of 12 sides) stands and rounding does not decide.
  - It runs after the load check, in the same loop (`DestructibleStructure.GiveWay`), so what is left is checked again until it carries itself and is balanced. Only at hits, never on loading.
  - Added to the plan, approved by the owner (2026-12-25): the stones at the edge a part tips over are crushed with the pillar cracks of L2 (`Pillar Cracks`, and they count toward `Most Pillar Spots`). Reason: with the plan alone the balance check was right, but the top stayed up in 15 of 18 real cuts. It rested on slivers and on two sound stones, which are infinitely strong for Unity's physics.
  - With it 80 of 84 real cuts fell, 76 of them within 5 s. 4 jammed upright on rubble, also after 25 s. Which way: toward the cut, up to 63 degrees off with two or three tier 4 hits, usually under 30 with tier 3.
  - When cuts of tier 4 take so much that less than 40% of the base is left at once, the load check comes first. Then the readout says overload, and the top can fall any way.
  - Tuning during Play, counting from the next hit: `Balance Least Volume` (8) and `Balance Step` (0.5) in `Data/Fracture/BaselineFracture.asset`.
  - Readout: "gave way: balance", or "gave way: overload (4), balance" when both happen in one hit. The line under it counts the crushed stones too.
  - The save format did not change.
  - Not measured in Play: frame times. In tests the check takes about 1 ms for the whole tower with 180 chunks or fewer. More chunks, and the time for the cracks, are L4 (profiler marker "19 Balance").
- Tests changed by slice L3: none of the existing checks. One list of cases in the validator tests got 3 more cases.
  - New: `BalanceCheckTests`, `TipOverTests` (EditMode) and `TipOverPlayTests` (PlayMode: same stump at 4 frame rates, the top moves toward the cut). The last two allow one jammed top in a series (1 of 8 cuts, 1 of 4 runs), because of the 4 of 84 above.
  - EditMode 760 to 802, PlayMode 24 to 25.

- Slice L4 built (2026-12-25): measured, and what gives way moved to a frame of its own. Numbers: `docs/spike-results.md`.
  - The warm-up practises both checks on a tower of its own (`TowerSpawner.PractiseChecks`). `measure-breaks.ps1 -Checks` reports their time.
  - `B` made frames of 38 to 43 ms, also with the warm-up. Tried first, as the owner asked: checking only near the damage. It saved nothing, because the checks take under 2 ms of that frame, and was not kept.
  - Chosen by the owner from four options: what gives way after a hit (checks, pillar cracks, what falls then) happens in the next frame. `B` now takes 22 to 24 ms. Not chosen: fewer pillar cracks, faster code, accepting the long frame.
  - The same hits still leave the same tower at any frame rate: if another hit comes first, the hit before is finished before the new one counts. Two hits like that in one frame can still make a long frame (not measured). Saves wait for it too.
  - `DestructibleStructure.GivesWayInNextFrame` is set in Play mode. In EditMode tests everything still happens at once, unless a test asks for it. `LastHitBreak` holds the complete result of the latest hit.
  - `BaseCut` now looks at the tower itself to see whether the top fell, so `BaseCut.Report` is gone.
  - The rules, the amounts and the save format did not change.
  - Closed (2026-12-25): the owner did the Play check of `B`, hand shots, `K` and `L` and reported that it looks good, then asked to fix the worn-down tower before closing. It fell in a frame of 85 ms, now 26 to 32. Only speed changed, no rule: chunks leave the list in one pass (`LiveChunks.TakeFrom` and `Remove` for many, `ConvexPieces.RemoveWhere`), and a big body is put together while switched off, with its balance point worked out once (`DestructibleStructure.LetGo`). New: `measure-breaks.ps1 -Checks -Part worn` and the test `ManyChunksTakenOutTogetherLeaveTheSameAsOneByOne` (EditMode 805). The owner's Play check was before this last change.
- Tests and measurements changed by slice L4:
  - `SameTowerTests`: compares what stands before each hit instead of right after it, because the collapse is not complete right after. Everything else is as strict as before.
  - `TipOverPlayTests`: reads the result once the break is complete, same reason.
  - `SaveLoadTests` (base cut): reads the biggest group once the cut is over, same reason.
  - `BrokenTowerSaveTests`, `DebrisRemovalTests`, `FallingTests`, `LandingTests`: only the call to `BaseCut.Report` was removed.
  - New: `WarmUpAlsoPractisesTheLoadAndTheBalanceCheck`, `GivingWayInTheNextFrameLeavesTheSameTowerAlsoWithAHitInBetween`. EditMode 802 to 804, PlayMode 25.
  - The save measurement makes its fixed hits inside the game's own part of a frame now. Before, that part left them out.

- Draw-call plan approved by the owner (2026-12-25), slices D1 to D5, one per session. It replaces the order in the entries of 2026-12-23.
  - D1 measure. D2 one stone material. D3 one drawn mesh per fallen body. D4 merged drawn meshes for the standing tower, in sections about 2 m high. D5, only if the targets are missed: small debris casts no shadow (under 0.5 m, tune), and the owner judges the look.
  - Why fallen bodies come before the standing tower: most chunks have fallen by the time it matters (407 fallen and 81 standing after 50 shots, none standing after `B`).
  - Merged meshes are only drawn copies. Every chunk keeps its object, collider and own mesh. A hit switches the area back to single chunks at once, and it is merged again when there is room. Fracture, attachments, checks, saves and the debris cap do not change.
  - Targets: at most 100 draw calls untouched, 1,100 after `B`, 1,500 after 50 quick shots. No frame over 33 ms except loading, and the longest frame of a hit at most 2 ms longer. CPU time for drawing after 50 shots: half of D1. GPU time at most 10% worse.
  - Colour (owner): a tiny two-colour image, not vertex colours, so Unity's standard material can be used. Point filtering, no mipmaps, and each face points at the centre of its colour square, so colours can't blur at the edges.
  - If a slice saves less than half of what was expected, or makes a frame over 33 ms that can't be fixed within the slice: undo it, record the numbers, ask the owner. D2 stays if it only saves less, because D3 and D4 need it. If the targets are still missed after D5: stop and bring options.
  - `SamePiecesTests`, `SameTowerTests` and the save tests stay unchanged, apart from the material check in `SaveLoadTests` (D2). Any other changed test is listed here with the reason.
  - Step 7 gets one measurement of a built game (owner).
- Slice D1 built (2026-12-25): `tools/measure-breaks.ps1 -Draw` (one run, about a minute and a half) and `-Draw -Full` (three runs, middle values, about 4 minutes). Numbers: `docs/spike-results.md`. Only measuring code changed, not the game.
  - The setting "Frame Timing Stats", which the owner allowed, was not needed and stays off. Unity's own GPU counter sometimes reports the Editor's windows instead of the game, so the script times the camera's drawing.
  - The measuring assembly now also refers to URP's own code, to switch ambient occlusion off while measuring. No package was added.
  - Found: ambient occlusion from depth only saves no draw calls, so that idea is dropped.
  - No test changed. EditMode 805 of 805, PlayMode 25 of 25.

- Slice D2 built in two commits (2026-12-25), checked by the owner in Play mode and closed. One material, `Art/Materials/Stone.mat`, draws all stone: slabs, pieces and debris that splits before it dissolves. Numbers: `docs/spike-results.md`.
  - Every corner of a drawn mesh points at the middle of a colour square in `Art/Textures/StoneColours.png`, 2 x 1 pixels: left the outside colour, right the colour of broken faces. Point filtering, no mipmaps, not compressed (owner). The places are in `StoneColours`, and `ConvexMesher.AppendColours` picks one per face.
  - The image holds the two old colours rounded to 256 steps, at most half a step off. All other settings of the material are the old ones.
  - Drawn meshes have one part now instead of two. Colliders, chunks, saves and all rules are unchanged.
  - The dissolve particles keep their own see-through material (`DissolvingStone`).
  - Removed at closing, with the owner's approval: the unused field `interiorMaterial` in `TowerSpawner`, `StoneExterior.mat` and `StoneInterior.mat`.
- Tests changed by slice D2, the three that expected two materials:
  - `DestructibleStructureTests` (`EveryPieceHasItsNumberMaterialsAndExactCollider`): expected the outside and the interior material, or only the interior one. Now exactly one material, `Stone`, and one mesh part. Added, so nothing gets lost with the second part: every face is drawn, and has the right colour. The checks for 98% and full size are unchanged. Its setup, and the icicle test that borrowed the outside material, use `Stone`.
  - `BaselineSceneTests`: expected `StoneExterior` and `StoneInterior` in the scene. Now `Stone`, with its image, a white base colour and the image not shifted.
  - `SaveLoadTests` (the material check only): expected as many materials as mesh parts. Now exactly one part and one material, `Stone`. That is stricter.
  - New: `StoneColoursTests` (5): the image and how it is imported, and the colour of every face of whole slabs, standing and fallen pieces, pieces after loading, and splitting debris. EditMode 805 to 810, PlayMode 25.
  - `SamePiecesTests`, `SameTowerTests` and the other save tests passed unchanged.
  - At closing, only the setup: `BrokenTowerSaveTests`, `FallingTests`, `GiveWayTests` and `TipOverTests` fill in `Stone` instead of the two old materials. No check in them changed.

- Slice D3 built in two commits (2026-12-25), checked by the owner in Play mode and closed. A fallen body of several chunks is drawn as one mesh. Numbers: `docs/spike-results.md`. Code choices (not game rules):
  - `DrawnMeshMerger` puts the drawn meshes together (Unity's `CombineMeshes`). `DestructibleStructure.Merging.cs` decides when. The merged drawing is an object of its own under the body, without a collider. The chunks keep their object, collider and own mesh, and only stop drawing themselves meanwhile.
  - When: 0.5 s after the body last broke or was hit (`Merge After Seconds`, fracture file, tune), one body per frame, and never in a frame with breaking work or while a break waits.
  - Back to single chunks in the same frame: any hit on that body, even one too weak to break it, a landing that breaks it, and its removal. Other bodies stay merged.
  - A bump that breaks nothing leaves the body merged. The plan says "when something touches that body", but resting rubble touches things all the time, so nothing would ever stay merged. It looks the same either way.
  - The warm-up practises merging and switching back too (`TowerSpawner.PractiseChecks`).
  - Rules, amounts, colliders and the save format did not change.
- Tests changed by slice D3: none of the existing checks. The validator tests got 2 more cases (`mergeAfterSeconds`), and the EditMode tests now refer to the PlayMode test assembly, to share `DrawnChecks`.
  - New, EditMode: `DrawnMeshMergerTests` (4: exactly the triangles of its chunks, full size for parts of the wall and 98% for small pieces, more than 65,535 corners, and that the check itself notices mistakes) and `MergedDrawingTests` (6: a collapse with shots checked after every hit and step, also with a cap of 25; switching back; removal; nothing else changes, a save included).
  - New, PlayMode: `MergedDrawingPlayTests`: every chunk is drawn exactly once in every frame of a collapse with hits and landing splits, then after saving and loading.
  - `SamePiecesTests`, `SameTowerTests` and the save tests passed unchanged. EditMode 810 to 822, PlayMode 25 to 26.
  - `measure-breaks.ps1 -Draw` also reports merged bodies, mesh memory and the slowest merge.

- Slice D4 built (2026-12-25), checked by the owner in Play mode and closed. What stands is drawn as one mesh per section of 2 m in height. Numbers: `docs/spike-results.md`. Code choices (not game rules):
  - `DestructibleStructure.Sections.cs` decides when, and uses the merging code of D3. A chunk belongs to the section its middle is in. The height is a data value (`Merge Section Height`, fracture file, tune).
  - Every chunk keeps its object, collider and own mesh, and only stops drawing itself meanwhile. The merged drawings sit beside the `Tower` object, not under it, so the tower's children are still its chunks and nothing else.
  - Back to single chunks in the same frame: every section in which something breaks or falls, and the section that was hit, even when the hit is too weak to break anything. Sections the hit does not change stay merged.
  - Merged again 0.5 s after the last change (the same `Merge After Seconds` as for fallen bodies), one section or body per frame, never in a frame with breaking work or while a break waits. A new and a loaded tower start with single chunks and follow the same rule.
  - The warm-up practises it on the whole tower (`TowerSpawner.PractiseChecks`), because nothing stands any more after its practice collapse.
  - Rules, amounts, colliders and the save format did not change.
- Tests changed by slice D4, nothing loosened:
  - `DrawnChecks.AssertEachChunkDrawnOnce` (shared by the D3 tests) also accepts merged sections now. It compares each one with the triangles of the chunks it stands for, and still fails when a chunk is drawn twice or not at all. All checks for fallen bodies stay.
  - The validator tests got 2 more cases (`mergeSectionHeight`). `MergedDrawingPlayTests` has a second test, and the first one is unchanged.
  - New, EditMode: `MergedSectionTests` (8 cases): nothing but the drawing changes, a save included; full size and 98% compared with the exact shapes, also after loading; switching back and merging again, checked after every step of a break; the same hits leave the same tower with and without sections; no meshes left behind; the warm-up.
  - New, PlayMode: `EveryStandingChunkIsDrawnOnceInEveryFrameOfQuickShotsAndAfterLoading`.
  - By the rules every small piece comes loose and falls, so none that is drawn at 98% ever stands. The test for them marks some chunks as small in a save and loads it.
  - `SamePiecesTests`, `SameTowerTests` and the save tests passed unchanged.
  - `measure-breaks.ps1 -Draw` also reports merged sections, their memory, and how long sections are drawn piece by piece after a hit. The script also keeps Windows awake while it runs (no setting is changed) and says when the laptop is on battery.
  - EditMode 822 to 832, PlayMode 26 to 27, all passed.
- Found in D4: the draw-call targets are reached, and on mains power the CPU target after 50 shots too (2.36 ms of 2.6), with no frame over 33 ms. D5 as planned saves nothing there, because no pieces under 0.5 m are left after 50 shots.
- Draw-call plan ended by the owner (2026-12-25), after D4. D5 is not built. All targets are met on D4 on mains power: draw calls (62, 914 and 1,363), CPU for drawing (2.36 ms of 2.6), GPU, and frame times. The 36.3 ms frame seen in D1 did not repeat (longest 27.4 ms). The owner's Play check is good. The numbers: `docs/spike-results.md`, "Draw-call plan: final summary". The other ideas for less drawing work, with what they save and cost, are in the Revisit list.

- Test cleanup before Step 7 (2026-12-25): `TipOverTests.RealHitsOnOneSideTipItThatWay` rewritten, because it failed now and then by chance. Only this test changed, no game code.
  - Cause: it allowed 1 jam in 8 cuts, and sometimes 2 jam. Jams are not spread evenly: nearly all come from two of the 16 cuts (side 5, saves 1 and 5). Measured with 35 repeats: 28 jams in 560 cuts (5%), and 7 of 70 series had 2 jams, so the old rule would have failed those.
  - It is two tests now. `RealHitsOnOneSideLetGoOfWhatIsOutOfBalanceTowardThatSide` checks the decision and runs no physics, so chance plays no part. After every hit it works out in a simpler, separate way what is out of balance, and compares: exactly that part lets go, it is out of balance toward the cut, the stones at the edge it tips over are crushed, sound stones that still have a way to the floor stay, and hits before that tip nothing.
  - `RealHitsOnOneSideTipItThatWay` checks the fall. A top that comes down must set off toward the cut (under 60 degrees as before, but measured after the first 25 cm, because rubble can turn it aside later; the most seen is 45). A jammed top must not have moved away from the cut. At least 4 of 8 cuts must come down.
  - Why 4: it lies between the two cases it must tell apart. Now at most 2 of 8 jammed. With the crushing of the edge switched off (tried in a copy of the project) all 8 stay up, and both tests fail.
  - Tried and dropped: "take the rubble away, then a jammed top must fall". It failed once, which showed that rubble is often not what holds the top (Revisit list).
  - Verified: EditMode 834 of 834 and PlayMode 27 of 27, three full runs each. EditMode went from 832 to 834.

- Tipping tops no longer jam, and three more tests no longer depend on chance (2026-12-29, owner decision on both).
  - The fix: what loses its balance gets a gentle push toward the side it tips to, 0.5 m/s at its balance point, at once and then every 0.5 s while it is slower than that, at most 10 times and only until it has come down 1 m. Meanwhile it is kept awake. Code: `DestructibleStructure.Tipping.cs`; `BalanceCheck.Parts` says which way each part tips. Tune in the fracture file: `Tip Push Speed`, `Tip Push After Seconds`, `Most Tip Pushes`, `Tip Done Drop`.
  - Measured on 560 cuts each: 28 jams before, 26 when only kept awake, 0 with the push (the slowest top was 3 m down after 6.1 s). So the push does the work. The idea of 2026-12-25 that Unity's sleep was often the cause did not hold up.
  - Only what has let go already is moved, so what stands, saves and the rules for what falls did not change. It is only for parts that lose their balance, not for tops whose pillars are overloaded.
  - Frame times in Play, cut from one side (`measure-breaks.ps1 -Checks -Part side`): longest 26.3 ms, none over 33.
- Tests changed on 2026-12-29:
  - `TipOverTests.RealHitsOnOneSideTipItThatWay`: at most 1 of 8 may jam, before 4. Stricter, because of the fix.
  - `TipOverPlayTests`: the direction is measured at the start of the fall (after 25 cm), and a jammed top must not have moved back. Still at least 3 of 4 must come down.
  - `MergedDrawingPlayTests.EveryChunkIsDrawnOnceInEveryFrameOfACollapse`: drops the heaviest body again, up to 5 times, until it has seen both kinds of landing it needs. The checks did not change.
  - `FallingTests.EveryChunkIsDrawnOnceThroughACollapseWithShots`: goes on shooting until 3 shots met a merged body, instead of hoping for 3 in 6. The checks did not change.
  - New: `WhatTipsIsPushedThatWayAndKeptAwakeUntilItIsOnItsWay`, `ATopThatStaysUpIsLeftAloneAfterTenPushes`, `EachPartKnowsWhichWayItTips`, and 5 validator cases.
  - EditMode 834 to 842, PlayMode 27.
  - Closed (2026-12-29): the owner checked the push in Play mode.

- Step 7 plan approved (2026-12-29): slices 7a (measure in the Editor), 7b (measuring code in a build, and the build script), 7c (measure the built game), 7d (results and verdict).
  - Averages use the middle of three runs. "No frame over 33 ms" and the cap of 300 use the worst of all runs.
  - The built game decides the speed limits, and there the whole frame counts. The automated tests and a comparison of save files decide the exact matches.
  - Pass: everything met. Pass with listed exceptions: only speed limits missed, and the owner accepts each one. Fail: a miss the owner does not accept, or the cap, a save or the same-hits check is broken. The owner decides after a check by hand.
  - On a miss: bring options with costs, fix nothing, change no limit.
  - Accepted as known limits: loading makes one long frame; an overloaded top can sink onto its rubble, and the falling top doesn't always split; debris lands differently each time and is not saved; the same clicks can hit different debris (the same hit records give the same tower); straight slab edges can show where a part tips off; the results cover one tower on this laptop.
  - Not accepted in advance: the first strong hit, the biggest of the 50 quick shots, and the fall of a worn-down tower.
- Smart App Control is off (read from Windows on 2026-12-29, two sources agree). This replaces the entry of 2026-12-23. Whether Burst code now runs is not checked; the Burst pass comes after Step 7.
- Step 7 slice 7b built (2026-12-29): the measuring code in a build, and the build script. No game code, game values or settings changed.
  - `tools/build-game.ps1` makes a normal Windows build in `Builds/Step7/` (ignored by git). It alone passes the switch `UNASCENDED_MEASURE`, for that build only, so the measuring code is in no other build. It does nothing unless the game is started with `-measure`.
  - `tools/measure-breaks.ps1` got `-Build` (measure the built game, 2560 x 1440 full screen), `-Small` (with `-Build`: a window of 1707 x 768) and `-Try` (measures nothing, checks in a few seconds that everything reaches the game).
  - Frame time in the build: a clock from the start of one frame to the start of the next, waiting for the graphics card included. Only the measuring code's own time is taken off, because the Editor numbers never held it. Both are in the `*-frames.csv` files. It matches Unity's own "Main Thread" counter to 0.01 ms.
  - Not available in a normal build: time per part of a break and per check, `Physics.Simulate`, GPU time, CPU time for drawing, mesh memory. Draw calls, triangles, total memory and C# memory are. "Longest break frame" comes from the frames in which the tower was seen changing.
  - `-Draw` leaves out the runs without shadows and ambient occlusion in a build, because Unity leaves out shader versions no scene uses.
  - Building makes Unity rewrite five settings files (one change switched on Unity's online services setting) and add one. The script puts them back. Reason: no engine setting changes without the owner.
  - Burst: the start option of `-NoBurst` works in the build too, where Unity then reports Burst as off.
- Step 7 slice 7c measured (2026-12-29): the built game meets every limit; numbers in `docs/spike-results.md`. No code, game values or settings changed.
  - Longest frame in a break or collapse 22.4 ms (limit 33), while saving 16.4 ms, at most 300 bodies, lowest average 124 fps (weak hits without a pause). Longest loading frame 74 ms (no limit).
  - The build writes the same save files as the Editor after the same fixed hits, byte for byte, at all 7 stages in all three starts.
  - Correction to 7a: the Editor still had four frames of 33.4 to 37.4 ms on Best performance, so the Balanced power mode does not explain the six frames accepted there. The owner decides in 7d whether that matters; the build has no such frame.
  - Four Editor runs were added to the plan's build runs, as the notes from 7b asked, to compare on the same power mode.
- Baseline test PASSED, without exceptions (owner, 2026-12-29). Step 7 slice 7d and Step 7 are closed. Final table: `docs/spike-results.md`, slice 7d.
  - Every limit is met in the built game, which decides the speed limits. The tests and the file comparison are exact.
  - The Editor passed 33 ms in six frames in 7a and four in 7c. The build has no such frame, so these are not exceptions to the verdict.
  - The owner answered "seems good" and accepted. At that moment the computer showed no normal start of the build (no `Player.log`) and no save with `K` (the save was still from 25 Dec, 03:17), so the check by hand, above all `K` and `L` in the build, is not confirmed.
  - Only documents changed in 7d. Nothing was measured or tested again.

## Planned after the baseline test
Order of work, set by the owner (2026-12-25). Steps 1 to 3 finished the baseline test. Nothing from step 4 on is built, and each step still needs its own plan and approval.
1. Thin pillars (load-bearing failure), slices L1 to L4. Done (2026-12-25).
2. Draw-call plan (approved 2026-12-23, slices D1 to D5 approved 2026-12-25). Done (2026-12-25): D1 to D4, D5 is not needed.
3. Step 7: final measurements, one of them of a built game. Done (2026-12-29): the baseline test is passed.
4. Burst pass. Smart App Control is updated (owner), so rerun the Burst test first. Ask the owner before any change to Windows.
5. Falling debris damages standing structures. Its tests check rules, not exact matches, because Unity's physics does not repeat exactly. This settles the determinism problem noted in the Revisit list.
6. The Icicle as a solid object: high density, penetration and impact worked out from its mass and speed. The pieces it hits directly dissolve. See "Penetration" in `docs/design/destruction.md`.
7. Three spells: Beam, Slice and Explosion. Details: `docs/design/magic.md`, "Planned spells".
   - Beam and Slice use the existing rules after they remove matter: what is no longer connected falls as one body, and overloaded pillars fail under the load check.
   - Tests for these two: volume before = volume after + volume removed.
   - Measure the Beam early. Holding it is a performance risk, so its damage is applied a few times per second or spread over frames.
   - Prettier graphics come later.
   - Open, to settle then: what happens on release for the Slice, how flux drains for the Beam, and whether incineration leaves any tiny leftovers.
8. Full stress-based fracturing. See "Material-based stress fracturing" in `docs/design/destruction.md`.
9. City repair: last, much later, after worldbuilding.

## Revisit list
Temporary simplifications the owner wants to come back to. They are not the final design.
- Crack and dust warning before failure (owner, 2026-12-25): an overloaded pillar gives way at once. Wanted later: it cracks and sheds dust first. It puts an "about to fail" state into saves, so it needs a new save version. When: not set.
- Buildings over about 50 m (L1, calculated): `loadStrength` is far below real stone, so an untouched straight stone wall that high falls at its first hit. Taller buildings need another value or rule. When: with cities.
- Load spreads as well as it possibly can, and squeezing, pulling and sideways load count the same (L1). The full stress version replaces this.
- A top whose pillars are overloaded can still sink onto its own rubble and stay there (L1). It gets no push, because it has no side to tip to. When: not set. (Tops that tip no longer jam since 2026-12-29.)
- A tipping part comes off along the seams between chunks, so straight slab edges can show there (L3). The owner had no objection in the Play check. When: with the full stress version.
- Debris lying on a structure adds no weight, and fallen bodies never snap under their own weight (L1). Reason: how debris lands is not repeatable.
- The time for the checks grows with the number of chunks (measured in L4): load 0.5 ms and balance 1.4 ms with 180 chunks, 2.9 and 9.3 ms with about 550. Checking only near the damage did not help on this tower (tried in L4). Buildings with many more chunks need another way: with 673 chunks a collapse already takes 26 to 32 ms of the 33. When: with cities.
- Strong hits have little room left: the first one after starting Unity takes 23 to 34 ms (L4), and the biggest break of the 50 quick shots (101 pieces from 27 chunks) 33 to 36 ms in some runs (D1 and D2). Limit 33. When: Burst pass, or the owner decides.
- Falling debris damages standing structures: wanted eventually, not yet (2026-12-23). Reason: determinism. Unity physics doesn't give exactly the same result every run, so debris would land differently and the same hits could leave different towers, which fails the determinism test. It needs a way to keep results repeatable first.
- Falling top breaks up inconsistently on big drops (2026-12-24). After `B`, the top landed hard and split in only about half of the cuts (26 of 48); otherwise it sank onto its own rubble and stayed one piece. Reason for now: the owner finds it fine for the moment. When: not set.
- Debris is not saved (owner, 2026-12-24): fallen sections, even a large fallen top, are gone after loading. If it feels wrong, save large fallen sections later. When: not set.
- The debris cap is per structure (Step 5 plan, 2026-12-24). With several structures the scene needs one shared cap.
- Removing rubble under a resting top can make it sink or tip (Step 5 plan). Judged in 5b; 5e was skipped.
- Small stones never break on landing, however far they fall (Step 5 plan, from 5c on).
- Chunks inside big bodies are not capped, so draw calls can still grow (Step 5 plan). Since slice D3 each big body is one draw call while nothing hits it, so this only matters for a moment after a hit.
- Up to 300 loose pieces are still drawn one by one, also after the draw-call plan: about 1,300 draw calls (estimate). Wanted (owner, 2026-12-25): draw resting debris as one mesh per area, and piece by piece again when something in it moves or is hit. Saves up to about 1,000 draw calls and 1 ms of CPU time (estimate), with the same look. Costs one or two slices, a little mesh memory, and more switching back during quick shots. When: with several buildings that share the debris cap.
- Fallbacks if drawing is too slow on slower computers (owner, 2026-12-25). None is built. Savings are after 50 quick shots with one tower (1,363 draw calls, 2.36 ms CPU, 0.61 ms GPU), measured by switching things off for a moment in the D4 run:
  - Cheapest to try first: two shadow detail levels (cascades) instead of four. One engine setting, so ask first. Saves part of what shadows cost; not measured by itself. Shadows get blurrier near the camera.
  - No debris shadows: less than 687 draw calls, 0.97 ms CPU and 0.15 ms GPU, which is what all shadows together cost, the tower's included. A small change, but debris looks as if it floats.
  - No ambient occlusion (soft contact shadows): 339 draw calls, 0.47 ms CPU and 0.31 ms GPU, half of the GPU time. One setting, but stones look flatter everywhere.
- During quick shots, what was just hit is drawn piece by piece, so draw calls rise for a moment (fallen bodies since D3: about 0.5 s; the standing tower since D4: about 0.5 s).
- Merged copies of the drawn meshes use extra mesh memory: about 0.6 MB after `B` (D3) and 0.3 MB for the untouched tower (D4).
- One material fits stone that differs only in colour (D2). Glowing or shiny materials need their own.
- Tests that depend on Unity's physics and could still fail by chance (looked through on 2026-12-25; the three likeliest were fixed on 2026-12-29). None of these has failed.
  - Unlikely: `FallingTests.TheTopDropsInsteadOfJammingOnTheRubble` allows no jam (32 of 32 came down, the slowest in 2.0 s of 6). `LandingTests.TheTopSplitsWhereItLandsAndThenComesToRest` needs 2 parts over 20 t and fewer than 5 late landings (8 of 8 passed). `SaveLoadTests.AfterARestartHitsGoOnTheSameAndTheTopStillFalls` needs the top 0.5 m down within 1.5 s (8 of 8 passed, the drop is not logged).
  - Looked at and steady: `TheTopDoesNotHangOnTheRubbleOfItsPillars` (0.5 s of 3), `FiveOfTwelveOnOneSideTipsTowardTheMissingSide` (2.9 to 3.0 s of 8), and the tests that drop single pieces. `SameTowerTests` and the save tests compare only what stands, which does not depend on physics.
- All numbers before Step 7 slice 7c are from the Editor. The built game is faster (`docs/spike-results.md`).
- Quick shots may hit debris or the wall, depending on what has dissolved (Step 5 plan). Already so before the cap: the same hit records give the same tower, but the same clicks may not.
- Save size for cities (owner, 2026-12-24): each save writes everything again as plain text. Wanted: only damaged structures in a save (untouched buildings come from baked data), a compact format, zipping, and incremental saves (only changed structures). Reason: 1,000 towers at 1 MB each would be about 1 GB. When: with cities.
- Loading makes one long frame (2026-12-24): about 40 ms with 219 chunks, 60 ms with 405, up to 141 ms with 715. Reason for now: it only happens on `L`. It needs a loading screen or work spread over frames once more than one tower loads. When: not set.

## Work stopped here (2026-12-29, baseline test passed)

Slice 7d is closed, and with it Step 7 and the baseline test: passed without exceptions (owner). Only documents changed.
- Next, in a fresh session and when the owner says so: the Burst pass (step 4 of "Planned after the baseline test"). It needs a short plan and the owner's approval first. Nothing of it is built on `main`.
- Start it by running the Burst test again: Smart App Control is off, but whether Burst code now runs is not checked. The earlier attempt is on the local branch `burst-breaks`, unproven; do not merge it. Ask the owner before any change to Windows.
- Most to gain (Editor times): cutting and joining the pieces in strong hits, and the pillar cracks (15 to 19 ms) and load check (6 to 7 ms) when a worn-down tower falls.
- After that: falling debris damages standing structures (step 5), with its own plan. Its tests check rules, not exact matches.
- Still worth doing by hand in the build: `K`, break more, `L`, then close, start and `L` again. See the verdict entry above.
- The tests (842 EditMode, 27 PlayMode) last ran in 7b. No code has changed since.

### Before that (Step 7 slice 7c measured)

Slice 7c is measured and committed: only documents changed. The built game met every limit, so no part of the game had to be searched for a slow spot. Numbers: `docs/spike-results.md`, Step 7, slice 7c.
- The owner read the 7c results and said "it seems good" (2026-12-29). Slice 7c is closed. That was not taken as the check by hand: the save was still the one from 25 Dec, 03:17, and there was no `Player.log` from a normal start. Ask at the start of 7d whether the check was done and what it showed.
- Next, only when the owner says so: slice 7d (results and verdict). It needs the owner's check by hand in the built game first (`Builds/Step7/Unascended.exe`, closes with Alt+F4). The list is in section 6 of the plan.
- The hand check with `K` replaces the owner's save (last written 25 Dec, 03:17), which becomes the backup: the build and the Editor share that file. The 7c runs did not touch it (checked).
- For the verdict in 7d: nothing missed in the build. The verdict rules are in the Step 7 plan entry above. Tell the owner that the reason accepted in 7a (Balanced power mode) did not hold up: the Editor also passed 33 ms on Best performance.
- The automated tests (842 EditMode, 27 PlayMode) last ran in 7b. No code has changed since.
- Not covered: the first start of a brand new build (the 100 ms frame seen once in 7b did not come back in eight starts).
- Raw output: `Logs/measure/step7c/` (this machine only).
- The full approved plan is in `C:/Users/asher/.claude/plans/023a6e48-5298-4ef9-91b4-2f12e8862fdb-drafts/plan-for-review.md` (this machine only).

### Before that (Step 7 slice 7b built)

Slice 7b is built and committed: EditMode 842 of 842, PlayMode 27 of 27. The build (commit 5a0a2b5) starts, Windows did not block it, all measuring commands arrive, and the pretend mouse and keyboard work. Started without `-measure` it is the plain game and writes no measuring files. Nothing was measured.
- Next, only when the owner says so: slice 7c (measure the built game). Then 7d (results and verdict, after the owner's hand check).
- By hand before 7c (owner): plug in, set the power mode to Best performance, note what Windows Settings and Razer Synapse each show, close Unity and other programs, then leave the laptop alone.
- Power, checked 2026-12-29 after 7b: on mains, and the owner set Best performance. Windows now really reports it (power mode `ded574b5-45a0-4f42-8737-46345c09c238`). In all 7a runs it reported Balanced (`00000000-...`). `powercfg /getactivescheme` still says Balanced: that is the power plan, not the mode, so do not judge by it. Read `ActiveOverlayAcPowerScheme` in `HKLM:\SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes`, before and after every run (how 7a logged it: `Logs/measure/step7a/progress.txt`).
- So the 7a Editor times and the 7c times are not on the same power mode. To compare Editor and build fairly, repeat a few Editor runs in 7c on Best performance, also if it is the same day.
- Still open: what Razer Synapse shows (ask the owner once at the start of 7c and record it). Still open on the computer at the check: the Claude desktop app and Realtek Audio Console. The owner closes them.
- Runs for 7c, each a separate start, all with `-Build -NoBurst`: `-Checks` three times, `-Draw -Full` once, `-Save -Pattern tier1` three times, and one extra `-Checks -Small`. Do the `-Small` run before the last full-screen run: Unity may remember the last window size for a normal start.
- Copy `Logs/measure/build/` away after each run (to `Logs/measure/step7c/`), because the next run writes over it. Compare the save files with `Logs/measure/step7a/save1/saves/`.
- Seen once, not measured: the very first start of a new build had one frame of about 100 ms just after the first click. It did not come back in the next build's start. Possibly the graphics driver preparing its shaders, not proven. Look for it in 7c, and report it if it shows.
- The build was not looked at by eye. The owner's hand check is in 7d (list in the plan).
- The full approved plan is in `C:/Users/asher/.claude/plans/023a6e48-5298-4ef9-91b4-2f12e8862fdb-drafts/plan-for-review.md` (this machine only).

### Before that (Step 7 slice 7a closed)

The Editor measurements of Step 7 are done (`docs/spike-results.md`, Step 7). EditMode 842 of 842, PlayMode 27 of 27. No game code changed. `tools/measure-breaks.ps1` has a new option `-NoBurst`.
- Slice 7a is closed: the owner accepted all runs and counts it as passed. Every limit is met except six frames of 33.0 to 36.3 ms during breaks (first strong hit, biggest quick shot, fall of a worn-down tower; limit 33). The owner puts them down to the Balanced power mode (likely, not proven). This covers the Editor runs only: the built game is still judged by the approved rules.
- Next, in a fresh session: slice 7b (make the measuring code work in a build, asleep unless started with a command, and `tools/build-game.ps1`). Nothing of it is built. Then 7c (measure the built game) and 7d (verdict, after the owner's hand check).
- Power mode: Windows reported Balanced in every run, although the owner had set Best performance. Razer Synapse may manage performance itself. Before 7c, ask the owner what Windows Settings and Synapse each show, and record both.
- For 7b: `Tests/Measure/` is an Editor-only assembly, and only `BreakMeasurement.cs` uses `UnityEditor` (start, Play mode, Game view, exit). Include it in a build by a scripting define that only the build script passes, not by a project setting. Build a normal (not development) Windows build into `Builds/Step7/`, which git ignores. Frame time there is the whole frame, because the `PlayerLoop` marker may be missing in a normal build. Judge at 2560 x 1440 full screen, plus one run at 1707 x 768. Burst off if a start option allows it.
- The full approved plan for 7b to 7d is in `C:/Users/asher/.claude/plans/023a6e48-5298-4ef9-91b4-2f12e8862fdb-drafts/plan-for-review.md` (this machine only).
- For 7c: compare the build's save files with `Logs/measure/step7a/save1/saves/` (this machine only). All timing runs that are compared should be from the same day, so repeat a few Editor runs if 7c is on another day.

### Before that (jam fix and test cleanup done)

What tips over gets a gentle push, so it no longer jams, and three more tests no longer depend on chance (entry above "Planned after the baseline test"). EditMode 842 of 842, PlayMode 27 of 27, three full runs each. Checked by the owner in Play mode and closed.
- Next, in a fresh session and when the owner says so: Step 7, final measurements, one of them of a built game. It needs a short plan and the owner's approval first. It ends the baseline test: passed or failed, with numbers.
- Measure on mains power, and compare times only with runs of the same day.

### Before that (first test cleanup)

`TipOverTests.RealHitsOnOneSideTipItThatWay` was rewritten so it no longer fails by chance (2026-12-25).

### Before that (draw-call plan done)

D4 is closed after the owner's Play check, and with it the draw-call plan (D1 to D4; D5 is not built). EditMode 832 of 832, PlayMode 27 of 27, run again at closing. Next, each in a fresh session and when the owner says so:
1. Small cleanup: rewrite `TipOverTests.RealHitsOnOneSideTipItThatWay` so it checks the decision to tip and allows jams (Revisit list).
2. Step 7, final measurements, one of them of a built game. It needs a short plan and the owner's approval first. It ends the baseline test: passed or failed, with numbers.
- Now: 62 draw calls untouched, 914 after `B`, 1,363 after 50 quick shots. CPU for drawing 2.36 ms after 50 shots, longest frame of the game 27.4 ms, about 340 fps.
- Measure on mains power, and compare times only with runs of the same day: the same code took 3.17 ms on one occasion and 2.68 on another. Windows' power mode was Balanced.
- Measurements and pictures: `Logs/measure/mains-d3/`, `mains-d4/` (mains power), `d4/` (battery) and `pictures-after-d4/` (this machine only).

### Before that (draw-call slice D3 closed)

D3 (one drawn mesh per fallen body) is built, committed, checked by the owner in Play mode and closed: EditMode 822 of 822, PlayMode 26 of 26. Next, when the owner says so and in a fresh session: D4 (merged drawn meshes for the standing tower, in sections about 2 m high). Nothing of D4 is built. Plan and rules: the draw-call entries above "Planned after the baseline test".
- Now: 782 draw calls untouched, 953 after `B`, 1,591 after 50 quick shots. Targets at the end of the plan: 100, 1,100 and 1,500.
- CPU for drawing (preparing plus sending) after 50 shots: 3.17 ms, target 2.6.
- For D4: `DrawnMeshMerger` can be used as it is. `DrawnChecks.AssertEachChunkDrawnOnce` checks that every chunk is drawn exactly once, but it expects merged drawings only on fallen bodies, so it needs to learn about the standing tower.
- The biggest break of the 50 quick shots took 29 to 31 ms this time (limit 33). D3 did not make it faster, so it can go over again (Revisit list).
- Small cleanup before Step 7: rewrite `TipOverTests.RealHitsOnOneSideTipItThatWay` (Revisit list). It passed in the full runs of D3.
- Measurements and pictures: `Logs/measure/draw-after-d3.txt` and `pictures-after-d3/` (this machine only).

### Before that (draw-call slice D2 closed)

D2 (one stone material) is built, committed, checked by the owner in Play mode and closed: EditMode 810 of 810, PlayMode 25 of 25. The leftovers of the two old materials are removed. Next, when the owner says so and in a fresh session: D3 (one drawn mesh per fallen body), in two commits: the merging code with tests, then its use for falling groups. Nothing of D3 is built. Plan and rules: the draw-call entries above "Planned after the baseline test".
- Now: 782 draw calls untouched, 1,768 after `B`, 2,150 after 50 quick shots. Expected after D3: about 900 after `B` and 1,650 after 50 shots.
- CPU for drawing (preparing plus sending, as confirmed by the owner): 4.12 ms after 50 shots. The target at the end of the plan is 2.6.
- For D3: every drawn mesh has one part and one material now, so chunk meshes can be put together directly. Each chunk keeps its own mesh, object and collider.
- The biggest break of the 50 quick shots takes 33 to 36 ms in some runs. It is breaking work, not drawing (Revisit list).
- `TipOverTests.RealHitsOnOneSideTipItThatWay(5)` fails now and then by chance (Revisit list). If it does, look at its output: two jams out of 8 are this known case, anything else is not.
- Measurements and pictures: `Logs/measure/draw-before.txt` and `pictures-before-draw-plan/` (D1), `draw-after-d2.txt` and `pictures-after-d2/` (this machine only).

### Before that (draw-call slice D1 built)

D1 (measure the drawing) is built and committed: EditMode 805 of 805, PlayMode 25 of 25. The game itself did not change, so there is nothing to check in Play mode. Next, when the owner says so and in a fresh session: D2 (one stone material with a two-colour image), in two commits. Nothing of D2 is built. Plan and rules: the draw-call entry above "Planned after the baseline test".
- Before: 782 draw calls untouched, 3,322 after `B`, 4,068 after 50 quick shots. Expected after D2: about 1,700 after `B` and 2,200 after 50 shots.
- For the owner to confirm: "CPU time" in the targets is read as preparing plus sending, 5.26 ms after 50 shots, so the target is 2.6 ms. Preparing alone (1.54 ms) can't be halved, it already takes 1.28 ms untouched.
- Judge the GPU target by the 50 shots only, the other two moments vary too much between runs.
- One frame of 36.3 ms was measured during quick shots, with unchanged game code (`docs/spike-results.md`).
- For D2: `DestructibleStructureTests` and `SaveLoadTests` expect two materials per piece, and `DissolveSplitter` draws two parts too.
- Pictures from before are in `Logs/measure/pictures-before-draw-plan/`, the full output in `Logs/measure/draw-before.txt` (this machine only).

### Before that (load-bearing slice L4 closed, load-bearing failure done)

L4 (measure and close) is built and committed: EditMode 805 of 805, PlayMode 25 of 25. The owner checked it in Play mode, and with it load-bearing failure (L1 to L4) is closed. Next, in a fresh session: the draw-call plan (approved 2026-12-23), before Step 7. Nothing of it is built.
- For the draw-call plan: draw calls now are about 776 for the untouched tower, 3,300 to 3,400 after `B`, and about 4,200 after 50 quick shots (`docs/spike-results.md`, L4). The owner judges the change in looks.
- Still over 33 ms: loading (accepted for now). Little room: the first strong hit after starting Unity (23 to 34 ms).
- `measure-breaks.ps1 -Checks` now and then loses a click, because Unity resets the pretend mouse. The log then has a NOTE and that shot says "no break". Run that part again.
- Running tests faster: two halves at the same time, the second in a temporary copy of the project (without `.git`, `Logs` and `Temp`), started a few seconds after the first. The copy's `run-tests.ps1` needs its check for an open Editor switched off. EditMode about 75 s, PlayMode about 65 s.

### Before that (load-bearing slice L3 closed)

L3 (balance: a tower cut from one side tips toward the cut, and the stones at the edge it tips over are crushed) is built and committed in two parts: EditMode 802 of 802, PlayMode 25 of 25. The owner checked it in Play mode, approved crushing the edge stones, accepted the occasional jam, and it is closed. Next, in a fresh session: L4 (measure and close). Nothing of L4 is built. Plan: the load-bearing entry above "Planned after the baseline test". Limit: no frame over 33 ms.
- For L4: frame times in Play are not measured since L1. The load check, the balance check and all cracks happen in the frame of the hit (profiler markers "17 Load", "18 Pillars", "19 Balance"), and the warm-up practises none of them. `measure-breaks.ps1` has no cut from one side yet; `TipOverPlayTests` shows how to make one.
- The numbers for collapses in `docs/spike-results.md` (Steps 4 to 6) are from before L1 and must be measured again.
- If a frame is over 33 ms: first try checking only near the damage, and bring that result with the options (owner).
- Running tests faster: a temporary copy of the project (without `.git`, `Logs` and `Temp`) runs half of the test classes at the same time. All EditMode tests then take about 75 s, all PlayMode tests about 65 s.

### Before that (load-bearing slice L2 closed)

L2 (overloaded pillars crack at the overloaded spot, at most 6 spots per hit) is built and committed in two parts: EditMode 760 of 760, PlayMode 24 of 24. The owner checked it in Play mode and it is closed. Next, in a fresh session: L3 (balance: a tower cut from one side tips over). Nothing of L3 is built. Plan and the owner's answers: the load-bearing entry above "Planned after the baseline test". The order of work after that is in that section.
- For L3: `LiveChunks.LetGo` now also takes away the hold on the floor, so whatever is let go falls for certain. `DestructibleStructure.GiveWay` is where the load check repeats until the rest holds.
- For L4: frame times in Play are not measured since L1. All cracks of a hit's pillars happen in the frame of the hit (profiler marker "18 Pillars"), and the warm-up does not practise them.
- Running tests while the owner's Unity is open: use a temporary copy of the project (without `.git`, `Logs` and `Temp`) and delete `Library/EditorInstance.json` in the copy, or the CLI thinks the copy is open too.

### Before that (load-bearing slice L1 closed)

L1 (thin pillars give way, the top falls) is built and committed in two parts: EditMode 722 of 722, PlayMode 24 of 24. The owner checked it in Play mode (2026-12-25) and it is closed. Next, in a fresh session: L2 (the pillar breaks along proper cracks at the overloaded spot, at most 6 spots per hit). Nothing of L2 is built. Plan: entry above the Revisit list.
- Not measured: frame times with the load check. That is L4.
- Running tests faster: two Unity runs at once work when the second uses a temporary copy of the project (without `.git` and `Logs`) and each run gets its own list of test classes. The same class in both runs clashes, because the save tests share temporary files. All EditMode tests then take about a minute.
- For L2: `BaseCut.Report` counts chunks to see whether the top fell. With 14 or more pieces per pillar it sometimes takes a third shot.
- The way a pillar breaks into the warm-up belongs to L4, so the first collapse after starting Unity may have a longer frame.

### Before that (Step 6 slices 6e and 6f built)

Slices 6e (measuring) and 6f (saving in the background) are built and committed: EditMode 696 of 696, PlayMode 24 of 24. 6e is closed. The owner has not looked at 6f in Play mode yet; with that check Step 6 is closed. Then, in a fresh session: load-bearing failure (thin pillars), the simple version of the stress fracturing. It needs a plan and the owner's answers first. Nothing of it is built. After that the draw call plan, then Step 7.
- Watch: a save is not on the disk right after `SaveTower`. Tests call `FinishSaving` or wait for `IsSaving`.
- Watch: a change to what is in the save needs a new version (see 6d). Load-bearing failure can probably work from the areas that are saved already.
- For scripts with a pretend mouse: Unity sometimes resets it to the screen corner. `BreakMeasurement.WatchInput` shows how to put it back.
- Seen earlier, not fixed: the readout box cuts off the end of long lines. Only looks.

### Before that (Step 6 slice 6d closed)

Slice 6d (file safety and versions) is built and committed in two parts: EditMode 695 of 695, PlayMode 22 of 22. It is closed. The owner asked Claude to do the Play check, so the owner has not looked at it. Next, in a fresh session: slice 6e only (measure size, save time and load time at 0, 10, 50, 100, 200 and 500 hits, then close Step 6). Nothing of it is built.
- For scripts with a pretend mouse: Unity sometimes resets it to the screen corner, so shots miss. `BreakMeasurement.WatchInput` shows how to put it back.
- Seen in the Play check, not fixed: the readout box still cuts off the end of long "Last landing" lines. Only looks.
- Watch: saving now also reads the old save to check it, and waits for the disk. Measure that with the save time.
- If 6e zips the file, read the note about versions in the 6d entry above first.
- Then raise load-bearing failure.

### Before that (Step 6 slice 6c closed)

Slice 6c (hit log as a debug tool) is built and committed in two parts: EditMode 674 of 674, PlayMode 20 of 20. It is closed. The owner asked Claude to do the Play check, so the owner has not looked at it. Next, in a fresh session: slice 6d only (file safety and versions). Nothing of it is built.
- Build: write the save to a temporary file and swap it in, keep a backup, clear errors for missing, damaged and wrong-tower files. For a damaged save, say that a backup exists but do not load it automatically (owner). Fix the format as version 1, with a sample file that must always load.
- Watch: `HitFile` holds a fingerprint of the exact bytes of `baseline.json`, so write it after the swap. After going back to a backup the hit file no longer matches: one warning, which is fine. `StructureSnapshot.FromJson` does not check every value yet, and `BaselineCaster.LoadTower` lets its exceptions through to the Console.
- Then 6e (measure, close Step 6), then raise load-bearing failure.
- Seen in the Play check, not fixed: the readout box cuts off the end of long "Last break" lines ("14 dissolve|d"). Only looks.

### Before that (Step 6 slice 6b closed)

Slice 6b (broken towers) is built and committed in two parts: EditMode 661 of 661, PlayMode 19 of 19. The owner checked it in Play mode and it is closed. Next, in a fresh session: slice 6c only (hit log as a debug tool). Nothing of it is built.
- Build: a debug setting that writes the hit log to its own file (on in development, off by default in a shipped game), and a cap of the 4,000 most recent hits in memory (tune, in a data file). Details: "Hit log is debug-only and capped" and 6c in the Step 6 plan, both above.
- Watch: `HitLog.NextNumber` is now the first number plus the length of the list. Once old hits are dropped it must be counted separately. `BreakMeasurement` also uses the length of the list as a count.
- Tests: never more than N, oldest dropped first; numbers and seeds carry on past the cap; the tower loads identically with the hit log file, without it, and after hits were dropped; the separate determinism test (the same hit records on a fresh tower give the same chunks).
- Then 6d (file safety, format fixed), 6e (measure, close Step 6), then raise load-bearing failure.

### Before that (Step 6 slice 6a closed)

Slice 6a (thin save and load) is done: EditMode 653 of 653, PlayMode 17 of 17, checked by the owner in Play mode. Next, in a fresh session: slice 6b (broken towers) of the approved Step 6 plan above, in two commits (logic, then scene). Nothing of 6b is built.
- Build: save the attachments, the save seed and the next hit number, and use them when loading. Each chunk's marks and the next chunk number are saved already.
- Tests: about 50 mixed hits, save, load, compare every chunk, mark ("still part of the wall" included) and attachment. Load without fracture data or hit records. Attachments from the file equal those worked out from the shapes. A second save and load gives the same file. The same next hit on the original and the loaded tower gives identical pieces.
- Also test a tower of which nothing stands. The owner's save after the 6a check held 0 chunks (next chunk number 630), probably saved after everything had fallen; not confirmed. No test covers saving or loading that yet.
- Owner's Play check: break the tower, note the count, take a screenshot, `K`, stop, Play, `L`, compare. Shoot it, and press `B`: the top must fall. Save and load again: the fallen top and all rubble are gone, and the stump is right.

### Before that (slice 5f closed, Step 5 closed)

Step 5 (debris cap) is done: EditMode 645 of 645 and PlayMode 14 of 14 passed, no measured frame over 33 ms, never more than 300 bodies. The owner checked slice 5f in Play mode. Next, in a fresh session, propose a plan and wait for approval:
1. The approved draw-call plan. It was set for after Step 5 and before Step 7; ask the owner whether it comes before or after Step 6.
2. Step 6 (save and reload). When planning it, ask whether settled debris is saved. Right after it, before Step 7, ask about load-bearing failure. Nothing of Step 6 is built.

Not measured: a built game, a 3840 x 2160 view, tiers 1 to 3 in Play mode.

Earlier note (slice 5d closed, 5e skipped), kept for the record:

Slice 5d (removed debris dissolves, tiny pieces never become bodies, large chunks split first) is built and committed in three parts: EditMode 643 of 643 and PlayMode 14 of 14 passed. The owner checked all of it in Play mode and it is closed. Next, in a fresh session:
1. Slice 5f, the last of Step 5 (5e is skipped, owner decision). Propose a short plan first: measure, warm-up for removal and for the first large split, smooth, close Step 5. Known: single frames of 34.7 ms (first hit after starting Unity) and 36.6 ms (many bodies let go and removed at once, 13 ms of it `MakeRoom`), neither seen again in the last run.
2. After Step 5: the approved draw-call plan, before Step 7.

Not measured: a built game, a 3840 x 2160 view, tiers 1 to 3 in Play mode.

Earlier note (slice 5c closed), kept for the record:

Slice 5c (small rubble stays whole on landing) is built and committed in two parts: EditMode 633 of 633 and PlayMode 11 of 11 passed. The owner checked it in Play mode and it is closed. Next, in a fresh session: slice 5d (dissolve look for debris), nothing of it is built. 5d has open questions, see the Step 5 plan above the Revisit list.

Not measured: a built game, a 3840 x 2160 view, tiers 1 to 3 in Play mode.

Earlier note (slice 5b closed), kept for the record:

Slice 5b (the cap of 300 bodies) is built and committed in two parts: EditMode 624 of 624 and PlayMode 9 of 9 passed. The owner then set the rule to size only, smallest first, which is built too. The owner checked it in Play mode and it is closed. Next, in a fresh session: slice 5c (small rubble stays whole on landing), nothing of it is built. Plan: entry above the Revisit list.

Not measured: a built game, a 3840 x 2160 view, tiers 1 to 3 in Play mode.

Earlier note (slice 5a closed), kept for the record:

Slice 5a (debris counter) is built and committed in two parts: EditMode 616 of 616 and PlayMode 9 of 9 passed. The owner checked it in Play mode and it is closed. Next, in a fresh session: slice 5b (the cap with the simplest rule), nothing of it is built. Plan: entry above the Revisit list. After Step 5 comes the draw-call plan, before Step 7.

Not measured: a built game, a 3840 x 2160 view, tiers 1 to 3 in Play mode.

Earlier note (slice 4e closed), kept for the record:

Slice 4e (evaporation) is built and committed in two parts: EditMode 613 of 613 and PlayMode 7 of 7 passed. The owner checked 4d and 4e in Play mode and both are closed. Next, in a fresh session: slice 4f, nothing of it is built (measure a base cut and landing in a real window, smooth it if a frame passes 33 ms, close Step 4, and ask again about load-bearing failure).

Earlier note (slice 4d built), kept for the record:

Slice 4d (large cracks) is built and committed in two parts: EditMode 600 of 600 and PlayMode 5 of 5 passed. Nobody has seen it in a window yet. Next: the owner's Play check (the top splits into large parts; are the cracks too flat?), then close 4d, then slice 4e (evaporation), which first needs the owner's answers to the four questions under "Evaporation".

Earlier note (slice 4c closed), kept for the record:

Slice 4c (landing damage) is built and committed in two parts: EditMode 583 of 583 and PlayMode 5 of 5 passed. The owner checked it in Play mode and it is closed. Next: slice 4d (big landings split along a few large cracks). Before 4e, the owner still has to answer the four questions under "Evaporation".

Earlier note (slice 4b closed), kept for the record:

Slice 4b is built and committed in two parts: EditMode 564 of 564 passed, and one automatic run in Play mode (entry above). The owner reported that everything looks good, so it is closed. Next, in a fresh session: slice 4c (landing damage). Nothing of 4c is built. Before 4e, the owner still has to answer the four questions under "Evaporation".

Earlier note (slice 4a2 closed), kept for the record:

Slice 4a2 is built and committed: EditMode 552 of 552 passed, and one automatic run in Play mode. The owner's first look led to slippery rubble and icicle force, the second to normal friction coming back, the third to a wall that absorbs force, a speed limit and tugs (entries above). The owner checked it in Play mode and it is closed. Next, in a fresh session: slice 4b, as in the approved Step 4 plan above (falling and landed pieces can be hit by the same rules as the wall, a body splits if its connection is cut, bodies that fall off the floor are removed). Nothing of 4b is built. Today a hit on a fallen piece is recorded and shoves it, but breaks nothing, and `LiveChunks` forgets fallen chunks once their bodies are made (`ForgetFallen`).

Earlier note (slice 4a1 built), kept for the record:

Slice 4a1 (attachments and what falls, logic and tests only) is built and committed: EditMode 520 of 520 passed. Nothing visible changed, so it needs no Play check. Next, in a fresh session: slice 4a2 (cut the base, the top falls as one piece), as in the approved Step 4 plan above. It connects `Attachments` to `DestructibleStructure`. After the owner's 4a2 Play check, ask whether to add a slice for load-bearing failure before 4b (Revisit list).

Not checked: Play mode (the scene does not use the new code), and identical groups on a different computer.

Earlier note (Step 3 closed), kept for the record:

Step 3 (fracture) is done, committed and checked by the owner in Play mode: EditMode 499 of 499 passed. Next, in a fresh session: propose a plan for Step 4 (structural collapse), split into small slices, and wait for the owner's approval before building. Start from the connected-fall rule in `docs/design/destruction.md`; the `PartOfWall` mark must never keep a chunk from falling. After Step 4: the approved draw call plan, before Step 7.

Not measured yet: a built game, tier 3 in Play mode. Not checked: identical pieces on a different computer, and anything in Burst.

Earlier note (slices 3f1 and 3f2 built, before the owner's Play check), kept for the record:
The warm-up and the faster breaks are built, measured and committed: EditMode 499 of 499 passed. Every measured frame is under 33 ms. Break work in the hit frame is still over 8 ms (13 to 20 ms on undamaged wall). Next: the owner's Play check, and the owner decides whether that is good enough to close Step 3 or whether to go further (options in the slice 3f2 entry). Then Step 4. The draw call risk above must be addressed before Step 7.

Not measured yet: a built game, tier 3 in Play mode. Not checked: identical pieces on a different computer.

Earlier note (slice 3e2 closed), kept for the record:
Slice 3e2 is done, committed and checked by the owner in Play mode: EditMode 490 of 490 passed. Next, in a fresh session: slice 3f (measure), the last slice of Step 3. It must measure tier 4 break times in Play mode on undamaged and broken wall, because the owner's Play checks gave no numbers.

Not measured yet: tier 3 and 4 break time in Play mode, frame rate, memory and draw calls (3f). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3e, closed), kept for the record:
Slice 3e is done, committed and checked by the owner in Play mode: EditMode 482 of 482 passed. Next: slice 3e2 (small pieces continue into the next slab). Its plan needs the owner's approval before building. Then 3f (measure).

Not measured yet: tier 3 and 4 break time in Play mode, frame rate, memory and draw calls (3f). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3e build, before the owner's Play check), kept for the record:
Slice 3e is built and committed in two parts: EditMode 482 of 482 passed. Not checked: nothing run in Play mode. Next: the owner's Play check (hit broken stone again at each tier; many hits on one spot; no holes or stutter), then close 3e, then 3e2 (small pieces continue into the next slab), then 3f, each in a fresh session.

Not measured yet: tier 3 and 4 break time in Play mode, frame rate, memory and draw calls (3f). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3d3, closed), kept for the record:
Slice 3d3 is done, committed and checked by the owner in Play mode: EditMode 469 of 469 passed. Order now: 3e (pieces break again), 3e2 (small pieces continue into the next slab), 3f (measure).

Earlier note (end of slice 3d3 build, before the owner's Play check), kept for the record:
Slice 3d3 is built and committed in two parts: EditMode 469 of 469 passed. Not checked: nothing run in Play mode; nobody has seen the new outline. Next: the owner's Play check (one hit per tier on undamaged wall; does the break still look square?). If too many straight stretches show, propose a fix, do not add one. If it is good, close 3d3, then 3e (pieces break again) in a fresh session.

Not measured yet: tier 3 and 4 break time in Play mode, frame rate, memory and draw calls (3f). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3d2, closed), kept for the record:
Slice 3d2 is done, committed and checked by the owner in Play mode: EditMode 461 of 461 passed. Next, in a fresh session: slice 3e (pieces break again; plan above).

Not measured yet: tier 3 and 4 break time in Play mode, frame rate, memory and draw calls (3f). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3d2 build, before the owner's Play check), kept for the record:
Slice 3d2 is built and committed in two parts: EditMode 461 of 461 passed. Not checked: nothing run in Play mode; nobody has seen the joined pieces. Next: the owner's Play check (hit near a seam: no crack along the seam inside the damage, except at the inside of the tower's corners; tier 4: fewer pieces, no stutter; write down the time lines), then close 3d2, then 3e (pieces break again) in a fresh session.

Not measured yet: break time in Play mode, frame rate, memory and draw calls (3f). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3d1, closed), kept for the record:
Slice 3d1 is done, committed and checked by the owner in Play mode: EditMode 448 of 448 passed. Next, in a fresh session: slice 3d2 (join parts of one piece across a seam when the result is still convex and its volume matches; plan above). If it turns out far more complex than planned, stop and ask the owner.

Not measured yet: break time in Play mode, frame rate, memory and draw calls (3f). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3d1 build, before the owner's Play check), kept for the record:
Slice 3d1 is built and committed in two parts: EditMode 448 of 448 passed. Not checked: nothing run in Play mode; nobody has seen the spread or the new readout lines, or felt whether a tier 4 hit stutters. Next: the owner's Play check (hit near a seam; tier 4; nothing outside the reach breaks; write down the time lines), then close 3d1, then 3d2 (joining across seams) in a fresh session. If 3d2 turns out far more complex than planned, stop and ask the owner.

Not measured yet: break time in Play mode, frame rate, memory and draw calls (3f). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3c, closed), kept for the record:
Slice 3c is done and committed: EditMode 399 of 399 passed. Next, in a fresh session: slice 3d1 (breaking spreads to neighbouring slabs; plan and values above). Start 3d1 by proposing how to keep a tier 4 hit within the frame limit (for example spreading the work over several frames), because one slab alone already takes about 6 ms in Edit mode tests.

Not measured yet: break time in Play mode, frame rate, memory and draw calls (3f). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3c build, before the owner's Play check), kept for the record:
Slice 3c (stronger hits break more, smallest pieces near the hit, still one slab per hit) is built and committed in two parts: EditMode 399 of 399 passed. Not checked: nothing run in Play mode; nobody has seen the pieces. Next: the owner's Play check (one hit per tier on fresh slabs, write down the four break times), then close 3c, then build 3d1 in a fresh session.

Earlier note (end of slice 3b, closed), kept for the record:
Slice 3b (an icicle hit swaps the slab for 8 pieces) is done, committed and checked by the owner in Play mode: EditMode 357 of 357 passed. Next, in a fresh session: write the revised plan for the rest of Step 3 (3c, then a new slice for spreading to neighbouring slabs, then the old 3d and 3e), using the answers above and proposing reach distances. Get the owner's approval before building 3c.

Not measured yet: break time in Play mode (the readout shows it, no numbers written down), frame rate, memory and draw calls (3e). Not checked: identical pieces on a different computer.

Earlier note (end of slice 3a), kept for the record:
Slice 3a (fracture math) is built and committed: EditMode 334 of 334 passed. Nothing in the scene uses it yet, so the game looks and plays as before and 3a needs no Play check. Next: slice 3b (a hit breaks the slab into 8 pieces) in a fresh session. Its plan and all answers are above; no open questions.

Not measured yet: how long a break takes, frame rate, memory and draw calls (break time from 3b, the rest in 3e). Not checked: identical pieces on a different computer.

Earlier note (end of Step 2), kept for the record:
Step 2 is done: EditMode 303 of 303 passed, and the owner checked every slice in Play mode. Next: in a fresh session, propose a plan for Step 3 (fracture the slab that was hit, with Voronoi cells that get smaller near the impact, depth from the power tier), split into small slices, and wait for approval before building.

Not measured yet: frame rate, memory and draw calls (needed from Step 3 on).

Earlier note (end of slice 4b build, before the owner's Play check), kept for the record:
Step 2 slices 1 to 4a are closed. Slice 4b is built and committed in two parts: EditMode 303 of 303 passed. Not checked: nothing run in Play mode; nobody has seen the last-hit lines or the bigger readout box. Next: the owner's Play check, then close 4b and Step 2, then plan Step 3 (fracture) in a fresh session.

Earlier note (end of slice 4a build, before the owner's Play check), kept for the record:
Step 2 slices 1 to 3b are closed. Slice 4a is built and committed in two parts: EditMode 285 of 285 passed. Not checked: nothing run in Play mode; nobody has seen the markers, the icicle stopping at the tower, or the floor Console line. Next: the owner's Play check, then close 4a, then build 4b (the hit record) in a fresh session.

Earlier note (end of Step 2 slice 3b, closed), kept for the record:
Step 2 slices 1, 2a, 2b, 3a and 3b are done, committed and checked by the owner in Play mode. EditMode: 250 of 250 passed. The scene now has the full placeholder cast: scroll sets power, a click starts a timed cast that drains flux, a pale blue glowing icicle grows 2 m along the cursor line, then flies toward the cursor at 40 m/s and disappears after 3 s. It passes through the tower: nothing detects hits yet.

Next: build Step 2 slice 4a in a fresh session (plan and all its values approved, see the slice 4 entries above; no open questions). Logic and tests first, then the scene, then the owner's Play check. Then 4b.

Not measured yet: frame rate, memory and draw calls (not needed until fracture).

Earlier note (end of slice 3b build, before the owner's Play check), kept for the record:
Step 2 slices 1, 2a, 2b and 3a are done and closed. Slice 3b is built and committed in two parts: EditMode 250 of 250 passed. Not checked: nothing run in Play mode; nobody has seen the icicle grow or fly, its colour or glow, or the frame rate with several icicles flying.

Next (done since): the owner's Play check for 3b, then close 3b. Then slice 4 (impact detection and the `Hit` record).

Earlier note (end of Step 2 slice 3a, closed), kept for the record:
Step 2 slices 1, 2a, 2b and 3a are done, committed and checked by the owner in Play mode. EditMode: 192 of 192 passed. The scene now has timed casts: a click starts a cast only if the whole cost fits, flux drains smoothly over the cast time with no refill, clicks during a cast are ignored, power is fixed at the click, and the readout shows "Ready" or "Casting N%". No icicle is drawn yet.

Next (built since, see the slice 3b entries above): Step 2 slice 3b in a fresh session (plan and values approved, see the slice 3 entries above): a low-poly icicle (6 sides, base width 1/8 of the length, pointed, pale ice blue with a soft glow) grows 2 m in front of the camera during the cast with its back end fixed and its tip toward the cursor, then fires where the cursor points when `Tick` returns true, flies at 40 m/s in a straight line and disappears after 3 s. No impact detection (it passes through the tower until slice 4). The shape and spawn values go in the Icicle data file. Before building, propose 3b's slice size (it may need splitting into logic and scene parts, like 2a/2b) and wait for approval. Then slice 4 (impact and the `Hit` record).

Not measured yet: frame rate, memory and draw calls (not needed until fracture).

Earlier note (end of slice 3a build, before the owner's Play check), kept for the record:
Step 2 slices 1, 2a and 2b are closed. Slice 3a is built and committed: EditMode 192 of 192 passed (178 before). Not checked: nothing run in Play mode yet; nobody has seen the "Casting" line or the smooth drain.

Next (done since): the owner's Play check for 3a, then close 3a, then build 3b (the icicle mesh grows in front of the camera, fires toward the cursor at 40 m/s, disappears after 3 s).

Earlier note (end of slice 2b, closed), kept for the record:
Step 2 slices 1, 2a and 2b are done, committed and checked by the owner in Play mode. EditMode: 178 of 178 passed. The scene now has the flux bar, left click spending flux (no projectile), mastery keys and the power cap from mastery and flux.

Next (done since): build Step 2 slice 3a in a fresh session (plan and all its values approved, see the entries above). 3a: click starts a cast only if the whole cost fits; flux drains smoothly over the cast time; no refill and no new cast while casting; power locked at the click; readout shows cast progress; no icicle drawn. Plain C# rules with tests first, then the scene, then the owner's Play check. Then 3b.

Not measured yet: frame rate, memory and draw calls with the new GUI (not needed until fracture).

Earlier note (end of slice 2b build, before the owner's Play check), kept for the record:
Step 2 slice 2b (scene) is built and committed. EditMode: 178 of 178 passed (164 before; new: `BaselineCasterStateTests` 10, `BaselineControlsTests` +4 for the three key bindings and a fake keyboard and mouse triggering all four button actions, scene test now also checks the spell link). Also checked by hand: making a click spend nothing made 5 of the 10 state tests fail (exit 8), and restoring it made all 178 pass. Unity did not rewrite the hand-edited scene or controls file. Not checked: nothing run in Play mode yet; the bar and readout have not been seen by anyone. Next: the owner's Play check, then close slice 2b, then slice 3.

Earlier note (end of slice 2a), kept for the record:
Step 2 slice 2a (logic and tests) is done and committed. EditMode: 164 of 164 passed (120 before). No scene work: the scene still behaves exactly as after slice 1 (power 0 to 1, no flux bar), because nothing in the scene uses `FluxPool` or `PowerLimit` yet and the selector's cap still starts at 1.

Also checked by hand: turning off the cost re-check in `PowerLimit.FromFlux` made `CapacityJustUnderANotchCostRoundsDown` fail (exit 8: a 100.7999 bar allowed 2.60, which costs 100.8), and restoring it made all 164 pass again. Not checked: nothing new was run in Play mode, and the Editor's Inspector was not opened for the new data fields.

Next: Step 2 slice 2b (scene and Play check): `BaselineCaster` creates a `FluxPool` and the mastery value from the data file, sets the selector's cap to `PowerLimit.Combined(...)`, refills each frame, left click spends the Icicle's cost at the current power (nothing happens if short), draws the plain bar in the lower left, and adds the debug keys `[` / `]` (mastery) and `R` (refill). The `[` / `]` / `R` keys need bindings in `Core/BaselineControls.inputactions`. Then the owner's Play check.

Placeholders for slice 2, approved by the owner (2026-12-21), along with the 2a/2b split. All four are now in code and tests (slice 2a); the click rule is used in 2b.
- Power cap from mastery: cap = mastery (mastery 1 allows power 1, mastery 2 allows power 2). Mastery starts at 1. `[` / `]` step it by 0.25 and it cannot go below 0.
- Above power 1, length, flux cost and cast time keep the same straight line as from 0 to 1. Power 2 is a 19.8 m icicle costing 78 flux, cast in 0.75 s.
- Flux capacity 100, starting full. With these numbers the flux cap is power 2.55 (cost 98.9, a 25.2 m icicle, 0.89 s cast); 2.60 would cost 100.8, more than 100.
- A click with less flux left than the cost does nothing (no cast, no flux spent).

Slice 3 still needs: icicle speed and gravity (suggested 40 m/s, straight line), lifetime (suggested 3 s), icicle colour.

Done:
- Step 2 slice 2a (logic and tests): `FluxPool` and `PowerLimit` (new) in `Magic/`; `IcicleSpellData` continues above power 1; `PowerSelector` allows caps above 1; flux and mastery values in `BaselineCasterData` and its data file; validator checks. Tests: `FluxPoolTests` (12: starts full, real data file starts full at 100, spend, too-big spend refused and takes nothing, spending exactly everything, refill 10 per second, 60 small frames add up to 10, stops at capacity, empty bar fills in 10 s, refill to full, zero refill rate, bad input), `PowerLimitTests` (20: real data gives a flux limit of 2.55 with cost 98.9, length 25.19 m and cast 0.8875 s, and 2.60 costs 100.8; with high mastery scrolling stops at 2.55, not 2.60; a full bar pays for 2.55 once but not twice in a row; a full bar cannot pay for 2.60; starting mastery 1 allows power 1; mastery 2 allows power 2; lowering mastery pulls power down; mastery steps by 0.25, stops at 0 and has no top; cost exactly equal to the capacity is allowed; capacity just under a notch's cost rounds down; 2,001 capacities never give a limit that costs more than the capacity; flat cost never limits; capacity below the cheapest cast gives 0; combined is the lower; bad input), `PowerSelectorTests` (+4 and one renamed: stops at the starting cap of 1, a cap of 2 lets power reach exactly 2 and stop, 2.55 is still tier 4, huge or infinite cap does not overflow, negative cap is 0; real data check now includes the four new values), `SpellAndBudgetTests` (the "clamped above 1" test replaced: below 0 counts as 0, length 14.9 / 19.8 / 25.19 m at 1.5 / 2 / 2.55, power 2 gives 19.8 m, 78 flux and 0.75 s, infinite power throws), validator tests (+4). EditMode run: 164 of 164 passed. Unity did not rewrite any hand-written file.
- Step 2 slice 1 (input and power): `PowerSelector`, `BaselineCasterData`, `BaselineCaster` in `Magic/`; `Core/BaselineControls.inputactions`; `Data/Caster/BaselineCaster.asset`; validator checks; caster object in the scene. New tests (38): `PowerSelectorTests` (28: starts at 0, one notch is 0.05, notches 5/10/15/20 land exactly on 0.25/0.5/0.75/1, every notch 0-20 gets the right tier from the real table, stops at 0 and at 1, several notches in one frame, partial scroll adds up, 0.995 counts as a notch, scroll scaling, cap limits and pulls power down, cap rounds down, bad input throws, steps that do not divide 1 rejected, real data file is 0.05 and 1, readout text), `BaselineControlsTests` (4: bindings in the controls file, and a fake mouse scrolling +1, -1 and +3 moves power through the real controls file), validator tests (5), scene test (1: one caster, switched on, all three links correct). EditMode run: 120 of 120 passed. Unity did not rewrite any hand-written file on import. Checked by the owner in Play mode (see the slice 1 closed entry).
- Step 2 cleanup: template `Readme.asset` and `TutorialInfo/` deleted (own commit).
- Step 1 visual check by the owner (see the entry above), and `docs/spike-results.md` started.
- Step 1 slice 4 (spawner in the scene): `TowerSpawner` with 8 tests (earlier commit), materials in `Art/Materials/`, spawner in the scene, `BaselineSceneTests` (3 tests). Unity did not rewrite the hand-edited scene during the test run.
- Step 1 slice 3 (meshes): `SlabMesher` in `Destruction/` and `SlabMesherTests` (11 tests: one slab has 24 vertices / 24 normals / 12 triangles, whole tower has 4,320 vertices and 2,160 triangles, every index stays within its own slab, every triangle in the tower faces outward and is not collapsed, a deliberately flipped triangle is caught, stored normals are unit length and match their triangles, no vertex is shared between faces, a 1 x 2 x 3 m box gives area 22 and the six axis normals, tower mesh area equals the slab face area, same input gives a bit-identical mesh, the second slab's indices start after the first's). EditMode run: 71 of 71 passed. Also checked by hand: turning off the inward-face flip made 3 tests fail (exit 8, "Slab 0 has 6 triangle(s) facing inward"), and undoing it made all 71 pass again. Not checked: no `UnityEngine.Mesh` is made and nothing is drawn, so nobody has looked at the facets or lighting.
- Step 1 slice 2 (slab shapes): `Chunk`, `ChunkLevel`, `TowerShape`, `TowerBuilder`, `SlabGeometry` in `Destruction/`, and `TowerBuilderTests` (13 tests: 180 slabs, real data file gives 180, ids/parents/levels/corner ranges, every slab convex, volumes add up to 321.54 m³ within 0.01%, no two slabs overlap (all 16,110 pairs), only the 12 layer-0 slabs anchored, tower spans 0-20 m tall and 3 m to the flat face, same shape gives bit-identical results twice, rebuild clears old contents, impossible shape throws, plus two checks of the checks: a dented box fails the convexity check, and touching boxes pass while overlapping boxes fail the overlap check). EditMode run: 60 of 60 passed. Also checked by hand: making each slab reach 10% too far along its side made the overlap, volume and size tests fail (exit 8), and undoing it made all 60 pass again. Not checked: nothing is drawn yet, so no one has looked at the slabs.
- Step 1 slice 1 (tower data): `TowerData` type, `Data/Towers/BaselineTower.asset`, validator checks, broken-link file, 5 new tests (placeholder shape, missing link caught, no material, wall too thick, 2 sides). EditMode run: 47 of 47 passed. Unity did not rewrite any of the hand-written files on import. Not opened in the Editor's Inspector yet.
- Data slice 3 (validator): `DataValidator` and `DataValidationTests` (15 tests), two broken files in `Tests/EditMode/BrokenData/`. EditMode run: 42 of 42 passed. Also checked by hand: setting `Stone.asset` to hardness tier 9 made `RealDataFilesHaveNoProblems` fail (exit 8) with a clear message, and restoring it made all 42 pass again. (The missing-link check is now proven by `BrokenMissingLink.asset`, Step 1 slice 1.)
- Data slice 1 (materials and tiers): `DestructibleMaterial` and `PowerTierTable` types, `Data/Materials/Stone.asset`, `Data/Materials/IndestructibleFloor.asset`, `Data/Tiers/PowerTiers.asset`, and `PowerTierTests` (16 tests). EditMode run: 17 of 17 passed. Not opened in the Editor's Inspector yet.
- Data slice 2 (spell and budgets): `IcicleSpellData` and `DestructionBudgets` types, `Data/Spells/Icicle.asset`, `Data/Budgets/BaselineBudgets.asset`, and `SpellAndBudgetTests` (10 tests). EditMode run: 27 of 27 passed. Not opened in the Editor's Inspector yet. The owner approved all five values as placeholders to tune after measurement (see the entry above).
- Unity CLI 1.4.0 installed and working with Unity 6000.7.1f1.
- `tools/run-tests.ps1` runs EditMode tests and prints a summary. Checked: reports a pass (exit 0) and a deliberate failure (exit 8).
- EditMode test assembly with one smoke test in `Assets/_Project/Tests/EditMode/`.
- `BurstMathTest.cs` and SampleScene deleted. Empty `Assets/Scenes/BaselineTest.unity` (camera and light) is the only scene in the build list.
- CLAUDE.md has the test helper docs and workflow rules 10-12.
- Not yet checked: PlayMode tests (none exist yet).
- Watch: one test run logged `LicensingClient has failed validation; ignoring`. Tests still ran, and the next runs didn't show it.

Step 0 data slices (all done): (1) materials and tiers, (2) spell and budgets, (3) validator.

Step 1 slices: (1) tower data, done. (2) slab shapes, done. (3) meshes, done (materials moved, see above). (4) spawner in the scene, done and checked by the owner.

(Out of date, kept for the record: this "Next" line was written before the Step 2 plan changed; see the work-stopped note at the top of this section.) Next: Step 2 slice 1 (colliders and the `Hit` record), once the owner answers the questions above. (Older plan for slice 4, kept for the record:) A small scene script that reads `BaselineTower.asset`, builds the slabs with `TowerBuilder`, meshes them with `SlabMesher`, copies the lists into a `UnityEngine.Mesh`, and draws the tower standing on the 40 m x 40 m indestructible floor in `BaselineTest.unity`. It starts by making the placeholder exterior and interior materials (owner confirmed). Checked by opening the scene in the Editor and looking: faceted faces, no holes, no faces missing or showing their back side. Possibly a PlayMode test that the spawned mesh has 2,160 triangles. Open questions for the owner before slice 4: one mesh for the whole tower or one object per slab (one per slab is simpler for later fracture and physics, one mesh is cheaper to draw), and whether the floor size goes into a data file now (rule 9).
