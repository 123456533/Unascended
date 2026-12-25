# Magic and combat system

Source: the owner's game idea document (2026-12-20). This file records what the owner decided. Items under "Open" are undecided: do not invent rules for them. Ask the owner.

## Flux
- Flux is the player's raw magic power. It is shown as a bar in the lower left of the screen.
- Flux capacity increases through the game.
- The bar does not change size as the player grows more powerful. Instead, spells appear to consume less of it, because the player's total is greater. (The exact cost formula is open.)

## Spellbooks and staffs
- Spells come from spellbooks. Each spellbook contains 2-4 spells.
- The player wields up to 3 spellbooks at once, plus a staff. In some cases the "staff" is a sword. Some staffs are swords or other weapons.
- Books are found and collected, and kept forever in the player's library. Only 3 can be equipped at a time.
- Extra books can be carried in the inventory or stored in the library, but cannot be used in combat slots.
- The inventory cannot be opened or switched in the middle of a battle.
- Spellbooks are their own hand-made models, not generated (they are flipped through in animation).

## Casting and power
- The scroll wheel sets how powerful a cast is. A higher maximum power needs more spell mastery.
- Example: an icicle spell starts as a hand-sized icicle and grows, with mastery, to a house-sized icicle.
- More power uses more flux.
- Each spell reacts to extra power in its own way. One might speed up the projectile, another increase its size, another increase the explosion size.
- More power can bring drawbacks, such as a longer casting time.
- Spell mastery increases by using the spell.

## Evaporation (owner decision 2026-12-24, built for the Icicle)
- Most spells evaporate some of the matter they destroy: those pieces crumble and dissolve. How it looks differs per spell too (owner, 2026-12-24): the Icicle's pieces break into particles that shrink and fade, bright beams will just remove the matter.
- The amount varies per spell and is stored in each spell's data.
- Icicle (test spell): the pieces it hits directly dissolve.
- What happens to the structure is in `destruction.md`. How it will be built is in `docs/decisions.md` (Step 4 slice 4e).

## Held (repeating) spells
- Some spells can be held with the mouse button and repeat. Example: a beam spell fires multiple times.
- Lower power can mean a higher fire rate, and higher power a lower fire rate, but this depends on the spell.

## Planned spells (owner decision 2026-12-25, not built)
Built after the baseline test. The order of work and the tests are in `docs/decisions.md`, "Planned after the baseline test". Basic graphics are fine at first; prettier ones come later.

Beam:
- Click and hold to cast.
- Power scales its size and its destruction power.
- It only incinerates what it touches: that matter is removed. It makes no cracks and no fragments.
- Damage is applied a few times per second, or spread over frames.

Slice:
- Click to start the cast. Moving the mouse while holding rotates the slice.
- Power scales its depth and penetration.
- It cuts along a thin physical plane. It makes no cracks, and the cut faces are flat and clean.

Explosion:
- Shoots a slow impact ball that flies in an arc, pulled down by gravity.
- Power scales its speed slightly, and the size of the explosion more.

After the Beam or the Slice removed matter, the existing rules apply: what is no longer connected falls as one body, and overloaded pillars fail under the load check (`destruction.md`).

Open: what happens on release for the Slice, how flux drains for the Beam, and whether incineration leaves any tiny leftovers.

## Toggle spells
- Some spells stay active until turned off. While active, a portion of the flux bar is shaded and unusable.
- The player can switch to other spells and books while a toggle spell is active.
- They are mainly defensive but can serve a variety of purposes.

## Controls (as described so far)
- Left click: cast the selected spell.
- Right click: the staff's special. Some staffs have none. Specials are unique to the staff. Example: a sword's special is a simple slice, possibly different by movement direction.
- E and Q: rotate through spells in the current spellbook (animated as flipping through the book).
- Consumables: bound to 3 combat slots, keys 1, 2 and 3 (separate from book slots).

## Presentation
- Spell circles or mana circles are not part of the casting animation (a possible exception, if it seems cool or necessary).
- Animations are undecided and can be tuned later.
- Spells that deal with physical matter (for example, summoned physical projectiles) must fit the low-poly aesthetic.

## Travel magic
- Without any spellbook, the player can fly with just a staff. Speed accelerates. Flying does not use flux.
- Some spellbooks may contain travel spells.
- See world.md for portals and interplanetary travel.

## Open (undecided; do not invent)
- What consumables are.
- The exact formula for how flux cost scales with capacity, power and mastery.
- The list of spells, spellbooks and staffs.
- The cap on flight speed.
- Whether a spell-circle exception exists.
- Combat details: enemy types, how large-scale battles work, how 1v1 mage duels work.
