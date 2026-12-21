# World, planets and travel

Source: the owner's game idea document and chat decisions (2026-12-20). Items under "Open" are undecided: do not invent them.

## Structure
- One sun and 9 planets (the story takes the player to each of the 9 planets), with many moons. Earlier target: 50-100+ moons, most of them light on content (lore and tags, not full playable locations).
- Planet size: 100 km to 1000 km in circumference (radius roughly 16 km to 160 km). Planet size is a data value, never hardcoded, so it can be tuned.
- Single-player. Every player gets the same world. Each player's destruction is stored in their own save.

## Planets as playable surfaces
- The entire surface of a planet is reachable (flying, no invisible walls), though most of it may be empty or wilderness.
- Terrain: a fixed generator and seed gives the same land for every player. The master map of each planet (shape, biomes, mountains, rivers, city sites) is generated once and baked as permanent data. Fine detail is generated on top deterministically, near the player.
- Cities and story locations: generated in the editor, reviewed and hand-finished, then baked and pinned as permanent data. Minor towns may be generated on demand.
- Chunked streaming with level of detail. Gravity points toward the planet's center. The world recenters around the player to avoid precision problems.
- Because the planets are small, the horizon is close on the ground (roughly 250 m on the smallest, 800 m on the largest). Tall landmarks and altitude are the main sense of scale.

## Travel
- Flying: the player can fly with only a staff. Speed accelerates, and flying costs no flux.
- Up to low and high orbit: the player can fly up to low or high orbit, but not further.
  - Technical requirement: the climb from surface to orbit is seamless (no scene change), and a planet must look correct from orbit.
- Interplanetary travel is possible only through portals. A portal stone is used at an existing portal. The player adds a portal key (name in progress) to the portal stone, which lets them travel to the pre-existing portal that key links to. A player can have unlimited keys. Each key adds more usable portals to their map. The portal stone only works at a portal that already exists.
- The portal system is introduced very early in the story, right after or during the tutorial (which is story-driven and teaches how to play).
- Because interplanetary travel is by portal, each planet can be its own world and scene, loaded on arrival.

## Sky
- Other planets, moons and the sun are visible from every surface, drawn as sky objects from an on-rails orbital clock (no physics): correct direction and angular size, lit by the sun for phases, dimmed near the horizon, and tiny bodies shown as points of light.
- This is a visual feature. No gameplay system is tied to orbital alignment unless the owner decides so.

## Open (undecided; do not invent)
- Names, climates and features of the planets and moons ("Planet/Moon/Place Ideas" is empty in the source).
- Whether the game is chapters or more open world.
- The flight speed cap and the fine details of acceleration.
- The name for portal keys.
- Which planets have cities, and how many.
- Whether the orbit height is the same on every planet.
