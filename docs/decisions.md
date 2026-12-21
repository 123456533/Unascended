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
- Game data files are Unity ScriptableObjects (text YAML `.asset` files), not JSON. Reason: the owner can view and edit them in the Inspector, and references between them are asset links that a validator can check. (Save files stay JSON, see above.)
- Power tier boundaries: a power exactly on a boundary belongs to the higher tier (0.25 is tier 2, 0.5 is tier 3, 0.75 is tier 4). Power 1 is tier 4. Power outside 0-1 is clamped, and NaN throws an error because it means a bug. Reason: baseline-test.md lists the ranges ("0-0.25, 0.25-0.5, ...") without saying which side owns the boundary. Test-only placeholder; the owner can change it.
- Baseline stone has hardness tier 1, meaning every power tier from 1 up affects it. A hit affects a material when its power tier is at least the hardness tier. The indestructible floor uses the indestructible flag, and its hardness tier is ignored. Reason: follows the placeholder tier rule above ("all four power tiers affect stone").
- Material and power tier types live in `Assets/_Project/Destruction/` (assembly `Unascended.Destruction`). Data files live in `Assets/_Project/Data/`. Reason: destruction is what compares power with hardness.
- The owner confirmed the three placeholders above (ScriptableObject data files, boundary goes to the higher tier, hardness meaning "affected when power tier is at least hardness tier"). They are still test placeholders, not final design.
- Icicle spell data (`IcicleSpellData`, `Data/Spells/Icicle.asset`) stores each value at power 0 and at power 1, blended in a straight line between. Placeholder values: length 0.2 m to 10 m (from baseline-test.md), flux cost 2 to 40 (against an assumed placeholder bar of 100), cast time 0.25 s to 0.5 s. Power outside 0-1 is clamped and NaN throws, same as the tier table. Reason: baseline-test.md says only "more flux" and "slightly longer cast time (tune)", and magic.md leaves the flux formula open. Test-only placeholder, not waiting on owner confirmation yet.
- The Icicle type is Icicle-specific, in its own `Magic/` folder and assembly `Unascended.Magic`, not a general spell type. Reason: magic.md says each spell reacts to power in its own way, and the spell system is out of scope for the baseline test.
- Destruction budgets (`DestructionBudgets`, `Data/Budgets/BaselineBudgets.asset`) live in the `Destruction` assembly: at most 300 live physics chunks, minimum chunk size 0.25 m, measured as the longest side of the chunk's bounding box. Reason: 300 comes from CLAUDE.md. destruction.md leaves per-stage minimum sizes open, so the baseline test uses one value. Test-only placeholder, not waiting on owner confirmation yet.

## Work stopped here (2026-12-20)
Baseline test, Step 0 (setup), partly done.

Done:
- Data slice 1 (materials and tiers): `DestructibleMaterial` and `PowerTierTable` types, `Data/Materials/Stone.asset`, `Data/Materials/IndestructibleFloor.asset`, `Data/Tiers/PowerTiers.asset`, and `PowerTierTests` (16 tests). EditMode run: 17 of 17 passed. Not opened in the Editor's Inspector yet.
- Data slice 2 (spell and budgets): `IcicleSpellData` and `DestructionBudgets` types, `Data/Spells/Icicle.asset`, `Data/Budgets/BaselineBudgets.asset`, and `SpellAndBudgetTests` (10 tests). EditMode run: 27 of 27 passed. Not opened in the Editor's Inspector yet. The owner has not yet confirmed the flux, cast time and minimum size placeholders.
- Unity CLI 1.4.0 installed and working with Unity 6000.7.1f1.
- `tools/run-tests.ps1` runs EditMode tests and prints a summary. Checked: reports a pass (exit 0) and a deliberate failure (exit 8).
- EditMode test assembly with one smoke test in `Assets/_Project/Tests/EditMode/`.
- `BurstMathTest.cs` and SampleScene deleted. Empty `Assets/Scenes/BaselineTest.unity` (camera and light) is the only scene in the build list.
- CLAUDE.md has the test helper docs and workflow rules 10-12.
- Not yet checked: PlayMode tests (none exist yet).
- Watch: one test run logged `LicensingClient has failed validation; ignoring`. Tests still ran, and the next runs didn't show it.

Next: the Step 0 data files, one slice per session. Slices 1 and 2 are done; start at slice 3.
1. (Done) Materials and tiers: data types for a material (hardness tier, indestructible flag) and the power tier list (4 tiers: 0-0.25, 0.25-0.5, 0.5-0.75, 0.75-1). Stone and indestructible floor data files. A test that power maps to the right tier.
2. (Done) Spell and budgets: Icicle data (size about 0.2 m to 10 m, flux cost and cast time against power) and a budgets file (about 300 live physics chunks, minimum chunk size).
3. Validator: a test that every data file's references point at things that exist, and that values make sense (for example the tier list rises and ends at 1, the chunk cap is above 0, the minimum chunk size is above 0), plus a deliberately broken case to prove it catches problems.

After these three slices, Step 0 is done and Step 1 (build the tower from slabs and render it) starts.
