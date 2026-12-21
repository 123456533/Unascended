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
