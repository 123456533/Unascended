# Baseline test: one spell, one tower

Purpose: prove the riskiest technology (runtime fracture, structural collapse, capped debris, reliable saves) before building anything else. Do this in one empty test scene. Everything here is a test parameter, not final design. Values marked (tune) are starting guesses.

## The spell: Icicle (placeholder)
Taken from the owner's own example in magic.md. Not a final spell.
- Left click fires an icicle projectile. The scroll wheel sets power, starting from 0.
- Power scales size: about 0.2 m long at power 0 (hand-sized) to about 10 m long at power 1 (house-sized) (tune). Power can go above 1 (owner decision 2026-12-21), and size keeps growing past house-sized.
- Higher power uses more flux and has a slightly longer cast time (tune).
- Casting takes the cast time (owner decision 2026-12-21): the icicle does not fire at the click. During the cast time a placeholder animation grows the icicle until it reaches its full size, then it fires. Flux is spent gradually while it grows, not all at the click. The player cannot start another cast while one is growing. A cast starts only if the bar holds the whole cost at the click, and the bar does not refill while a cast is growing (owner decisions 2026-12-21).
- The icicle flies at 40 m/s in a straight line with no drop, and disappears after 3 seconds if it hits nothing (owner decision, tune).
- The flux bar can be a simple placeholder: plain bar in the lower left, refills at 10 flux per second (owner decision, tune).
- Mastery is a plain variable for the test, set from debug keys. It has no upper limit (owner decision): higher mastery lets power go higher, with no fixed top.
- Power is also limited by the flux bar's capacity (owner decision): the player cannot scroll power higher than the power whose flux cost would be more than the maximum flux.
- On impact, the icicle shatters and delivers a hit: position, direction, power tier and a random seed.
- Power tiers for the test: 4 tiers, mapping power 0-0.25, 0.25-0.5, 0.5-0.75, 0.75 and above. Power above 1 is still tier 4 (owner decision): bigger icicles do not break stone more than tier 4 does.

## The tower
- A stone tower about 20 m tall and 6 m wide, built as a hierarchy of convex chunks: top-level slabs, which split into medium chunks, then shards, then rubble.
- It stands on a flat indestructible floor (an arena base) with the tower's base anchored to it.
- Stone has a hardness tier. The indestructible floor sits above every tier.
- Fracture depth is decided by comparing the hit's power tier with the material's hardness tier (see destruction.md).
- Low-poly and flat-shaded. Interior faces created by fracture use a separate interior material.

## Steps (in order; finish and measure each)
1. Build the chunk hierarchy and render the tower.
2. Fire the icicle at it and detect impacts.
3. Fracture the chunk that was hit and the neighbouring ones the damage reaches (owner decision 2026-12-23), with Voronoi cells that get smaller near the impact. Depth depends on power tier.
4. Build the attachment graph. Chunks no longer connected to the anchor detach and fall as physics debris.
5. Cap live debris. Debris below the minimum size dissolves.
6. Save a snapshot of the tower to disk: its remaining chunks, with shapes, positions and attachments. Reload by building the tower directly from the snapshot, with no re-simulation (see Persistence in destruction.md).
   - Debris is not saved, and loading clears it (owner decision 2026-12-24, see Persistence in destruction.md).
   - Keep the hit records and seeds for fracture variety, debugging and the determinism test. Loading must work without them.
7. Write down the measurements. At least one is of a built game, not the Editor (owner, 2026-12-25).

## Pass/fail (starting numbers; tune and record changes)
- Frame rate: average 60 fps or better during and after a collapse, on the dev laptop. No single frame longer than about 33 ms during fracture (tune).
- Live physics chunks: capped at about 300 (tune). The cap is enforced, not exceeded.
- Save and reload: the loaded tower matches the saved one (same attached chunks, same shapes, positions and attachments, within a small tolerance), with no hit records available and no fracture or collapse code run. This must be an automated test.
- Determinism (separate from saving): applying the same hit records and seeds to a fresh tower gives the same attached chunks (same count, same positions within a small tolerance). This must be an automated test.
- Load time: measured (Step 6): 54 ms for a tower with 50 tier 1 hits (405 chunks), 108 ms with 715 chunks. No limit set. Loading makes one long frame, which is accepted for now.
- Save size (owner, 2026-12-24, from the Step 6 measurements): at most 1.5 KB per standing chunk, and at most 1.5 MB for this tower, both unzipped. These are limits for this test, not for cities. Measured worst: 1.39 KB per chunk and 1.06 MB. They replace the old guess of 100 KB with 50 hits, which was made for an event log.
- Saving: no frame over 33 ms. Only copying the chunks happens in the frame, the rest in the background (Step 6 slice 6f).
- Unit tests (no rendering needed): fracture conserves volume within tolerance, the connectivity check finds disconnected pieces, and tier comparison picks the right depth.

## Results
Record measured results in docs/spike-results.md: frame times, memory, save size, what failed, and what was changed.

## Out of scope for this test
Terrain, planets, cities, flight, portals, the full flux system, spellbooks, enemies, and any other spell.
