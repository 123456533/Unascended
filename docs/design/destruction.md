# Destruction

Source: the owner's design decisions in chat and the game idea document (2026-12-20).

## Requirements from the owner
- Destructible physics at a series of scales, from small to planetary.
- Everything is destructible, except materials and arenas explicitly flagged indestructible.
- Destruction is not pixel-by-pixel. Low-poly chunks (faceted convex pieces) fall off structures and terrain.
- Structures are not pre-fractured. Destruction happens at runtime and is stored in the save.
- Two levels of destruction (small, detailed and large, structural) unlock with player progress.
- Planetary destruction is mostly scripted. The player probably won't gain planetary destruction, except through some niche spellbooks that are out of the way, and it won't be on the same scale as the scripted events.

## Design (proposed, agreed in direction)
- Every destructible object is a hierarchy of convex chunks (slabs, medium chunks, shards, rubble). A chunk subdivides only when hit hard enough.
- Fracture is runtime Voronoi: seed points dense at the impact and sparse further out, giving angular chunks that match the low-poly style. Mesh cuts (beams, blades, craters) are applied first, and the leftovers are fractured.
- Structural integrity: chunks keep an attachment graph. Anything no longer connected to an anchor (bedrock or indestructible material) detaches and falls as physics debris.
- Progression: the spell's effective power (set by the scroll wheel and capped by mastery) is compared with the material's hardness tier. That decides whether the material is affected and how deep it fractures. Indestructible materials sit above every tier.
- Large-scale events (shattering a moon, splitting a mountain) don't simulate every chunk. A body switches to a coarse fractured state with a limited number of hero chunks, plus debris rings or particles. The sky and other systems read that state.
- Planet-scale terrain: destruction is local. Detail is generated only near the player. Events far away are stored as compact records and refined from their seeds when the player comes near.
- Budgets: a cap on live physics chunks, a minimum chunk size (set per progression stage), debris that settles into the world or dissolves, and heavy work spread across frames or run in Burst jobs.

## Persistence
- Each save holds a log of destruction events: position, spell power tier, and a deterministic random seed.
- Fracture is deterministic from the seed, so loading a save replays the events and rebuilds the same fragments.
- Long logs are compacted into compressed snapshots per area. Settled debris is saved as transforms or dissolved after a cap.
- The shared world (baked terrain and cities) is never saved per player. Only the destruction log is.

## Open
- The exact hardness tier list, and the power tier list.
- Minimum chunk sizes for each stage.
- Which scripted planetary events exist.
- Which out-of-the-way spellbooks give large-scale destruction, and how big it can get.
- How destruction interacts with enemies and large battles.
