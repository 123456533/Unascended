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
