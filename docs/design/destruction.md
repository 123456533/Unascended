# Destruction

Source: the owner's design decisions in chat and the game idea document (2026-12-20).

## Requirements from the owner
- Destructible physics at a series of scales, from small to planetary.
- Everything is destructible, except materials and arenas explicitly flagged indestructible.
- Destruction is not pixel-by-pixel. Low-poly chunks (faceted convex pieces) fall off structures and terrain.
- Structures are not pre-fractured. Destruction happens at runtime and is stored in the save.
- Destruction should act like real life. Parts made of one material behave as one body, so a hit also affects the neighbouring slabs, not only the one it lands on. Damage reaches a distance from the impact that grows with power, and cracks run straight across the seams between slabs (owner decisions 2026-12-23; spreading and joining across seams are built, but a seam can still show at the inside of the tower's corners, because pieces must stay convex; placeholder reach 0.4, 0.8, 1.5 and 2.5 m for depths 1 to 4, where depth is power tier - hardness tier + 1). Where the damage stops, it ends in an irregular crack just before the next slab, not in a straight slab edge.
- Connected fall (owner decision 2026-12-23, not built): when part of a structure loses its support, each connected group of chunks falls together as a single rigid body (one solid object that moves and turns as a whole), keeping its jagged shape. A group only breaks apart if impact energy (from landing or being hit) exceeds what the material can take. Small drops don't shatter it. Cutting the base of the tower must drop the top.
- Nothing broken looks boxy (owner decision 2026-12-23): neither what is left standing nor the pieces that fall. This covers single pieces, whole falling groups and what they break into on landing. A group must not come apart along straight slab edges.
- Leftovers are ordinary pieces (owner decision 2026-12-23): the large pieces left at the edge of a break are in the attachment graph like every other chunk, and fall if nothing supports them. The "still part of the wall" mark is only for drawing and never holds anything up.
- Small rubble stays whole when it lands (owner decision 2026-12-24, built in Step 5 slice 5c): a body under 1 m³ (tune) never breaks by landing, however far it falls. Anything bigger, such as slabs, groups and the falling top, breaks when it lands too hard. Spells still break small pieces.
- What holds (owner decisions 2026-12-23): the small pieces a hit makes come loose and fall one by one. Everything else, large leftovers included, is attached to whatever it touches over at least 0.05 m² (tune). Slab seams count as solid stone.
- Evaporation (owner decision 2026-12-24, built for the Icicle): most spells evaporate some of the matter they destroy. Those pieces crumble and dissolve instead of staying as rubble. How much varies per spell and is stored in the spell's data (see `magic.md`). For the Icicle test spell, the pieces it hits directly dissolve. They break into many small particles that shrink and fade in 0.4 s. All of this is a placeholder: every spell will dissolve stone in its own way (bright beams will just remove it).
- At most 300 bodies of debris exist at once, resting ones included (owner decision 2026-12-24, built in Step 5 slice 5b). The smallest go first, so big parts go last; age does not count.
- Extra debris is removed with the same evaporation animation, with fewer particles (owner decision 2026-12-24, built in Step 5 slice 5d). The particles keep the speed of the piece.
- Single pieces under 0.25 m (tune) dissolve as they break off and never become debris (owner decision 2026-12-24, built in Step 5 slice 5d).
- Larger chunks that are removed don't dissolve in one go (owner decision 2026-12-24, built in Step 5 slice 5d; mainly for later in the game, when larger things dissolve). Chunks over 2 m (tune) split into several smaller chunks, and those split again if needed, until the pieces are small enough to dissolve or it has happened 3 times. The limit of 3 keeps the number of pieces from growing too far.
- Two levels of destruction (small, detailed and large, structural) unlock with player progress.
- Planetary destruction is mostly scripted. The player probably won't gain planetary destruction, except through some niche spellbooks that are out of the way, and it won't be on the same scale as the scripted events.

## Design (proposed, agreed in direction)
- Every destructible object is a hierarchy of convex chunks (slabs, medium chunks, shards, rubble). A chunk subdivides only when hit hard enough.
- Fracture is runtime Voronoi: seed points dense at the impact and sparse further out, giving angular chunks that match the low-poly style. Mesh cuts (beams, blades, craters) are applied first, and the leftovers are fractured.
- Structural integrity: chunks keep an attachment graph. Anything no longer connected to an anchor (bedrock or indestructible material) detaches and falls, each connected group as one rigid body (see "Connected fall" above).
- Progression: the spell's effective power (set by the scroll wheel and capped by mastery) is compared with the material's hardness tier. That decides whether the material is affected and how deep it fractures. Indestructible materials sit above every tier.
- Large-scale events (shattering a moon, splitting a mountain) don't simulate every chunk. A body switches to a coarse fractured state with a limited number of hero chunks, plus debris rings or particles. The sky and other systems read that state.
- Planet-scale terrain: destruction is local. Detail is generated only near the player. Events far away are stored as compact records and refined from their seeds when the player comes near.
- Budgets: a cap on live physics chunks, a minimum chunk size (set per progression stage), debris that settles into the world or dissolves, and heavy work spread across frames or run in Burst jobs.
- Draw-call risk: draw calls grow with damage, because every chunk is drawn on its own (numbers: `docs/spike-results.md`, draw-call plan). The approved plan (slices D1 to D5 in `docs/decisions.md`): one material, one mesh per fallen body, merged meshes for the standing tower, and cheaper shadows only if needed. Merged meshes are only drawn copies. The chunks, their colliders and all rules stay as they are. Done: D1 to D4. Cheaper shadows (D5) are not built. A fallen body, and each 2 m (tune) of height of what stands, is drawn as one mesh from 0.5 s (tune) after it last broke or was hit, and piece by piece again as soon as it is hit or breaks.

## Material-based stress fracturing (simple version begun)
Owner requirement (2026-12-24). Structures should break under stress, not only where they are hit, and how they do depends on the material. It comes in two versions:

1. Simple, load-bearing (built, slices L1 to L4 in `docs/decisions.md`). Each connection between chunks, and between a chunk and the floor, carries at most its contact area x the material's `loadStrength`. All weight must find a way to the floor. What cannot be carried falls, and the overloaded pillars break into pieces.
   - Built (L1): with damage spread around the base, the top falls when about 60% of the base is gone (owner, tune). Pillars break at once, without a warning.
   - Built (L2): an overloaded pillar cracks like from a hit, starting where the weight was too much, in the smaller of the two chunks there. At most 6 spots crack per hit (tune); other overloaded pillars come loose in one piece. The cracks run on into the part that falls, never into sound wall.
   - Built (L3): balance. At heights 0.5 m apart (tune), a connected part of at least 8 m³ (tune) whose center of mass is not over the outline around what still holds it lets go, and physics tips it over. A tower cut from one side falls toward the cut when just over half of its base is gone. Exactly half still stands. The stones at the edge it tips over are crushed, because all the weight comes down on them. They count toward the 6 spots per hit.
   - It is checked at each hit, never when loading. What gives way follows in the next frame, because together with the hit it is too much for one (L4).
2. Full: later, after the baseline test. Stress concentrates and spreads through a structure, and cracks form along the lines of stress.

Mechanical properties are defined once per material, in its data file. The same ones should drive penetration energy, landing damage and load-bearing failure.

- Exist already: hardness tier, indestructible flag, density, `loadStrength` (weight per square metre of contact), landing strength (`strength`: the energy per cubic metre a body takes unharmed when it lands), and the least area over which two chunks hold on to each other (`leastHoldingArea`).
- Candidates to add: strength under compression (being squeezed), strength under tension (being pulled), toughness (energy needed to break it), and brittle or ductile behaviour (snaps suddenly, or bends first).
- Open: the exact list, and how the existing landing strength relates to toughness, since both are about energy.

## Penetration (planned, not built)
Large-mass projectiles can penetrate: the front shatters on impact and the remaining mass continues into the structure, losing energy as it breaks material, until it stops or exits. This will be a simplified deterministic energy model, not a full physics simulation. Debris from shattering is visual physics.

## Persistence
Snapshot-first (owner decision 2026-12-23): a save stores the result of the destruction, not the steps that led to it.

- Each save holds a snapshot of every modified structure: its remaining chunks, with their shapes, positions and attachments (which chunks are joined to each other and to the anchor). Structures the player never changed are not saved.
- Loading reads the snapshot and builds the chunks directly. Nothing is re-simulated: no fracture, no collapse, no replayed hits.
- Debris is not saved, neither settled nor moving (owner decision 2026-12-24). Loading clears any debris there is and never restores any. So fallen sections, a fallen top included, do not exist after loading: only what still stands does. Large fallen sections could be saved later if this feels wrong.
- Every hit still makes a hit record with a deterministic random seed. The seed gives fracture its variety, and the records are used for debugging and for a determinism test (same hits and seeds on a fresh structure give the same chunks). A save must load correctly without them. The hit log is a development and testing tool, not part of normal saves: writing it to a file is a debug setting (off by default in a shipped game), and only the most recent hits are kept in memory. The snapshot keeps only the save seed and the next hit number (owner decision 2026-12-24, built in Step 6 slice 6c).
- Exception, planet-scale events far away: these are stored as parametric event records (a short description of the event: what, where, how big, and its seed). Their detail is regenerated on demand when the player comes near. This is the only case where a save relies on regeneration.
- Saving happens in the background (built in Step 6 slice 6f): the game copies the chunks within one frame and goes on, while another thread makes the text and writes the file. The tower can go on breaking meanwhile. The save holds it as it was when the copy was made.
- For cities, not built (owner decision 2026-12-24): saves hold damaged structures only, because untouched buildings come from the baked data. Size matters there: 1,000 badly damaged towers at 1 MB each would be about 1 GB. A more compact format, zipping, and saving only the structures that changed since the last save (incremental saves) wait until there are cities.
- The shared world (baked terrain and cities) is never saved per player. Only the player's destruction is.
- A damaged save is never loaded, and the tower that stands stays (built in Step 6 slice 6d). The save before is kept as a backup. The game says that it exists but does not load it by itself (owner decision 2026-12-24), so an older state never appears unnoticed.
- Old saves keep working when the format changes: they are upgraded version by version. A save from a newer game is refused with a message.

Reasons for not replaying an event log:
- Load time: replaying redoes every fracture and collapse, so loading gets slower with every hit ever made. Loading a snapshot depends only on what is left.
- Fragility: a replay only matches if the code and the CPU's arithmetic give exactly the same results. A change to the fracture code, or a different computer, could change or break old saves.
- Compounding bugs: each replayed hit builds on the one before, so one small difference early on grows into a very different structure.

## Temporary simplifications
Not the final design. Reasons are in the "Revisit list" in `docs/decisions.md`.
- An overloaded pillar gives way at once, without cracks or dust as a warning.
- Load spreads as well as it possibly can, and squeezing, pulling and sideways load count the same.
- A tipping part lets go along the seams between chunks (only the crushed edge stones crack), so a straight slab edge can show where it came off. This goes against "nothing broken looks boxy".
- What tips over gets a gentle push toward that side, because in Unity's physics a heavy top sometimes stayed up though nothing sound held it.
- Falling debris does not damage structures that are still standing.
- Large cracks through a body that lands hard are flat planes.
- Fallen sections are gone after loading, even large ones.
- The falling top breaks up inconsistently on big drops: sometimes it sinks onto its own rubble and stays one piece.

## Open
- The exact hardness tier list, and the power tier list.
- Minimum chunk sizes for each stage.
- Which scripted planetary events exist.
- Which out-of-the-way spellbooks give large-scale destruction, and how big it can get.
- How local terrain destruction (craters, not structures) is divided up for snapshots.
- How destruction interacts with enemies and large battles.
- Penetration: how energy cost is computed from hardness and chunk volume.
- Penetration: how wide a channel a projectile carves.
