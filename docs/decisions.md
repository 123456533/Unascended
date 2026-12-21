# Decisions log

Newest at the bottom. Add the date, the decision and the reason.

## 2026-12-20
- Engine: Unity 6.7 LTS (6000.7.1f1) with URP. Reason: Burst and Jobs suit the geometry-heavy destruction work, and C# works well with Claude Code.
- Single-player. Every player gets the same world from a fixed generator and seed plus baked cities and pinned story locations. Destruction is stored in each player's own save as a log of events applied on top of the shared world.
- Planets are 100 km to 1000 km in circumference. Planet size is a data value, not hardcoded.
- Interplanetary travel is by portal only. The player can fly with a staff up to low and high orbit, and the climb from surface to orbit is seamless.
- Destruction is runtime, chunk-based and faceted (low-poly), not pre-fractured and not pixel-based. Two levels of destruction unlock with progress. Planetary destruction is mostly scripted.
- Orbital-alignment magic is NOT part of the design (it was an early assumption and is not in the owner's design document). Do not build it unless the owner decides to.
- The first milestone is the baseline test in docs/design/baseline-test.md.
- Git LFS also tracks .glb, .gltf and .obj model files. Reason: 3D model exports are large binary or bulky files that bloat normal Git history.
- Baseline test tier rules (test-only placeholder, not final design): all four power tiers affect stone, and each higher tier breaks it more. Tier 1 chips small shards, tier 2 knocks off larger pieces, tier 3 breaks the hit slab into medium chunks, tier 4 shatters the whole slab. The indestructible floor ignores all tiers. Reason: destruction.md leaves the tier lists open, and the test needs working values.
- Baseline tower starts as top-level slabs only. Medium chunks, shards and rubble are made at runtime when a chunk is hit. Reason: matches destruction.md ("not pre-fractured").
- Baseline determinism check: after save and reload, only chunks still attached to the tower must match. Falling debris does not have to match. Reason: Unity physics does not give exactly the same results every run, and the hit log rebuilds attached geometry deterministically.
- Baseline save format: readable JSON first. Move to binary only if it goes over the size budget. Reason: JSON is easy to inspect while debugging.
- Delete the throwaway `Assets/Scripts/BurstMathTest.cs`. Reason: smoke test only, not part of the project.
- Tests run through the official Unity CLI (`unity` 1.4.0, publisher Unity Technologies Inc., installed with `winget install Unity.CLI`), not raw `Unity.exe -batchmode`. Reason: CLAUDE.md prefers it, and a trial `unity test --mode EditMode` on this project with Editor 6000.7.1f1 compiled, finished and exited 0. It also has clear exit codes (0 passed, 8 tests failed, 6 no result, for example when the Editor is open). Like batch mode, it refuses to run while the project is open in the Editor.
- Empty project folders (`Core/`, `Destruction/`, `Magic/`, `World/`, `Data/`) are created when their first file is added, not ahead of time. Reason: git does not store empty folders, but Unity makes a `.meta` file for each one, which leaves stray files in other copies.
- The template SampleScene was deleted and replaced by `Assets/Scenes/BaselineTest.unity` (made by the owner in the Editor), the only scene in the build list. Reason: nothing in the template scene was ours, and it held the deleted smoke-test script.
- The remaining Step 0 data work is split into three slices (rule 10: it would touch about 10 files in one pass). Order: (1) materials and tiers, (2) spell and budgets, (3) validator. Details in the work-stopped note below.

## Work stopped here (2026-12-20)
Baseline test, Step 0 (setup), partly done.

Done:
- Unity CLI 1.4.0 installed and working with Unity 6000.7.1f1.
- `tools/run-tests.ps1` runs EditMode tests and prints a summary. Checked: reports a pass (exit 0) and a deliberate failure (exit 8).
- EditMode test assembly with one smoke test in `Assets/_Project/Tests/EditMode/`.
- `BurstMathTest.cs` and SampleScene deleted. Empty `Assets/Scenes/BaselineTest.unity` (camera and light) is the only scene in the build list.
- CLAUDE.md has the test helper docs and workflow rules 10-12.
- Not yet checked: PlayMode tests (none exist yet).
- Watch: one test run logged `LicensingClient has failed validation; ignoring`. Tests still ran, and the next runs didn't show it.

Next: the Step 0 data files, one slice per session:
1. Materials and tiers: data types for a material (hardness tier, indestructible flag) and the power tier list (4 tiers: 0-0.25, 0.25-0.5, 0.5-0.75, 0.75-1). Stone and indestructible floor data files. A test that power maps to the right tier.
2. Spell and budgets: Icicle data (size about 0.2 m to 10 m, flux cost and cast time against power) and a budgets file (about 300 live physics chunks, minimum chunk size).
3. Validator: a test that every data file's references point at things that exist, plus a deliberately broken case to prove it catches problems.

After these three slices, Step 0 is done and Step 1 (build the tower from slabs and render it) starts.
