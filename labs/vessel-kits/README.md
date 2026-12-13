# Lab 3: vessel kits

Round 1, 13 December 2026. Part of the fundamentals labs (the plan is in the project's `labs/LABS.md`). It tests
ENGINE.md's **F7 vessels**: does a four-slot kit (Mass adds, Time manoeuvres, Space subtracts, Charge attacks)
work on land, on two very different vessels? It's built on the current prototype, so it's playable now.

Rates, costs and sizes are **provisional** (VISION 9.3). They all live in one file,
[`src/kits.js`](src/kits.js), so a change to them is a tuning pass.

## Play it

```
node labs/vessel-kits/build.js        # → labs/vessel-kits/dist/index.html (one file, opens from disk)
```

| Pad | Keyboard | Does |
|---|---|---|
| RT / LT | W S, ↑ ↓ | drive / brake |
| LS | A D, ← → | steer (and pitch in the air) |
| RS | | look around |
| **Y** | I | **Mass** |
| **X** | J | **Charge** |
| **B** | L | **Space** |
| **LB** | U | **Time** |
| RB | Space | handbrake |
| A | Tab or Q | swap vessel |
| View | R | flip back over (it also rights itself after 1.5 s on its roof) |
| d-pad ↓ | F | free crystals on or off |
| Start | Backspace | a new lab (the next seed) |

The four face and shoulder buttons are the prototype's (Y Upheaval, X Arc, B Fold, LB Still), so your hands already
know them. The HUD shows the slots in Cosmic Shore's order: Charge, Mass, Space, Time.

## The two vessels

Each vessel's body drives on the prototype's exact craft physics (`src/sim/craft.js`, unchanged). Its four abilities
are Terminal magic: aphysical, sealed, and paid for in crystals.

| Slot | **Hauler** (the Bulwark's body: 2.6 t, 37 m/s) | **Racer** (the Nightwing's hover body: 0.76 t, 47 m/s, skims water) |
|---|---|---|
| **Mass** adds | **Causeway**: a raised road ahead, a ramp up and then level, filled to 2.4 m above the ground you stand on. Bridges dips and water. | **Kicker**: the prototype's Upheaval ramp, short and steep. A jump. |
| **Time** manoeuvres | **Clamp**: for 3 s the wheels lock to the land. Triple grip, half again the pull, pinned along its own down. Climbs 48° slopes. | **Surge**: for 1.6 s the Racer runs on its own clock, two steps for every world step. |
| **Space** subtracts | **Bore**: cuts everything ahead down to just below your level. A road through any hill. | **Scoop**: a round bite 14 m ahead. Anything above your level within 9 m is gone. |
| **Charge** attacks | **Lance**: a 35° cone of lightning, 6 damage to every rig within 28 m, and a hard shove. | **Bolt**: hits the nearest rig ahead within 60 m for 5, then jumps to one more within 20 m for 3. |

**The Ledger.** Every cast costs one crystal of its element. Each vessel carries up to 3 of each. Crystal spires of
each element grow on the land; drive to one to take its crystal, and it grows another 12 s later. With no crystal
the cast is refused and nothing happens.

**Practice rigs.** Eight dummies circle the start for Charge to hit. They have 10 health each and come back 8 s
after they go down.

## Bars

```
node labs/vessel-kits/checks/bars.js   # under a second; also run by npm run check
node labs/vessel-kits/checks/page.js   # builds, then a pretend gamepad drives the page in Chromium
```

Every bar passed in round 1:

| Bar | Floor | Round 1 |
|---|---|---|
| Determinism (30 s of every cast and swaps, run twice) | equal | equal |
| Lab step, mean over 60 s of casting | ≤ 0.15 ms | 0.005 ms |
| Mass ratio, Hauler to Racer | ≥ 2× | 3.4× |
| Top speeds differ | ≥ 10% | 21% (37 vs 47 m/s) |
| All four slots filled; no ability shared | yes | yes |
| Mass adds (each vessel) | ≥ 100 m³ | Causeway 177, Kicker 217 |
| Space removes (each vessel, a hill ahead) | ≥ 100 m³ | Bore 587, Scoop 619 |
| Charge hurts a rig 16 m ahead | ≥ 5 | Lance 6, Bolt 5 |
| Only Mass adds, only Space removes, only Charge hurts, no cast moves the vessel | yes | yes, both kits |
| Clamp: metres climbed up a 48° slope in 3 s | ≥ 8 m (−9 m without) | 15.4 m |
| Surge: distance in 1.5 s, against the same without | ≥ 1.8× | 2.23× |
| Space cuts what Mass built, on level ground (share left) | ≤ 10% | Causeway 4.8%, Kicker 0% |
| On rolling country, built material left on the way ahead (10 seeds) | ≤ 0.3 m | 0 m, both |
| Kicker at 25 m/s: seconds in the air | ≥ 1 s | 2.5 s |
| Hauler drives up its Causeway, all wheels down | ≥ 2 m | 2.4 m |
| Ledger: one crystal per cast; an empty tank refuses; a refused cast changes nothing; spires give and regrow | yes | yes |
| A kit follows its vessel across swaps (law:sovereign-kit) | yes | yes |
| On its roof: seconds until it's back on its wheels by itself | ≤ 3 s | 2.2 s; View (R) rights it at once |
| Page: RT drives; Y X B LB fire all four slots on both vessels; A swaps; no console errors | yes | yes |

## Findings, round 1

What the engine should do, and which ENGINE.md question each finding answers.

1. **The kit is data plus one function per ability id (F7).** A slot is `{ id, name, text, ...numbers }` on the
   vessel. Each id maps to one function, and the function's only way to act on the world is a small set of verbs:
   reshape the land, hurt or shove an actor, or change the vessel's own clock or body. That set was enough for all
   eight abilities. It's also what makes "only Mass adds, only Space removes" checkable as a bar. The engine should
   give abilities that narrow interface rather than open access to the world.
2. **The land needs "reshape toward a surface", not only "add a shape" (F3).** The prototype adds bumps and ramps
   on top of the land. A Space ability that subtracts a bump can't reliably undo a Mass ability's different bump.
   Both kits work because Mass *fills up to* a surface and Space *cuts down to* one, each set relative to the
   vessel (its level, its heading). Fill-to and cut-to are one operation with a sign, and the engine should
   offer it as one. A Space cut to your own level leaves the fill that Mass put *below* your level, in a dip.
   That reads well in play (the road is clear) but isn't a perfect undo. The bar measures "the way ahead is clear",
   not "the land is restored".
3. **Volume is the unit of material.** Every reshape reports m³ added and removed. That gives the Ledger a measure
   if Mass's cost should ever scale with what it builds. Today a cast costs a flat crystal.
4. **Time as per-body sub-stepping works and is cheap (F5, and Lab 1's Time question).** The Surge steps one body
   twice per world step and stays deterministic. The whole lab step is 0.005 ms, about 1% of the prototype's
   budget. Integer rates are trivial; slower-than-world and fractional rates need an accumulator per body. Lab 1
   should settle that for contraption parts. Time as a body swap (the Clamp: same craft, multiplied grip) also
   works, and it's the cheaper kind when the effect is "handles better" rather than "lives faster".
5. **Land limits must be per effect, not global.** The prototype can dig 2.2 m and raise 8 m. A Space cut through
   a hill needed 14 m, so the lab has its own limits. A heightfield still can't tunnel; that's Lab 2's question
   (layered heightfield or volume).
6. **One crystal tank per element, three deep, with spires on the land, plays without inventory (VISION 7).** It
   needs a human playtest before the numbers mean anything.

## Open questions for Garrett

- Should a Mass cast cost by volume built (a long Causeway costs more), or stay a flat crystal?
- Should Space give something back (matter cut away becomes a crystal), or does that break "no mining loop"?
- Which of these eight feels like a keeper, and which slot needs a different idea? The Hauler's Clamp and the
  Racer's Surge are two quite different readings of "Time enhances manoeuvring".

## Files

- `src/kits.js`: the data (vessels, kits, ledger, limits). Provisional.
- `src/lab.js`: the sim. It reads the prototype's `core.js`, `terrain.js` and `craft.js` and never changes them.
- `src/view.js`, `src/page.js`, `src/style.css`, `index.html`: the page. It reuses the prototype's land view.
- `checks/bars.js`, `checks/page.js`: the bars. `checks/load.js` loads the sim into Node.
- `order.json`: the load order, shared by the build and the checks.

Names in this lab are plain working labels, not canon (CLAUDE.md, Froglet's first rule).
