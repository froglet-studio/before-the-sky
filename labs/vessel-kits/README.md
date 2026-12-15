# Lab 3: vessel kits

Round 2, 13 December 2026. Part of the fundamentals labs (the plan is in the project's `labs/LABS.md`). It tests
ENGINE.md's **F7 vessels**: does a four-slot kit (Mass adds, Time manoeuvres, Space subtracts, Charge attacks)
work on land, on very different vessels? It's built on the current prototype, so it's playable now.

Round 1 had two vessels and eight abilities. Garrett called it an OK start that could be much better, and picked
"all three, balanced" for round 2:
- **Etherion interplay.** Every cast leaves the land it touches energized in its element, and elements that meet
  on the land react.
- **More vessels.** There are four now, with sixteen abilities.
- **A look-and-feel pass.** Glowing fields on the ground, light trails, new models, sound and rumble.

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
| A | Tab or Q | next vessel (Hauler, Racer, Strider, Runner) |
| View | R | flip back over (it also rights itself after 1.5 s on its roof) |
| d-pad ↓ | F | free crystals on or off |
| Start | Backspace | a new lab (the next seed) |

The four face and shoulder buttons are the prototype's (Y Upheaval, X Arc, B Fold, LB Still), so your hands already
know them. The HUD shows the slots in Cosmic Shore's order: Charge, Mass, Space, Time.

## The four vessels

Each vessel's body drives on the prototype's exact craft physics (`src/sim/craft.js`, unchanged). Its four abilities
are Terminal magic: aphysical, sealed, and paid for in crystals.

| Slot | **Hauler** (the Bulwark's body: 2.6 t, 37 m/s) | **Racer** (the Nightwing's hover body: 0.76 t, 47 m/s, skims water) |
|---|---|---|
| **Mass** adds | **Causeway**: a raised road ahead, a ramp up and then level, filled to 2.4 m above the ground you stand on. Bridges dips and water. | **Kicker**: the prototype's Upheaval ramp, short and steep. A jump. |
| **Time** manoeuvres | **Clamp**: for 3 s the wheels lock to the land. Triple grip, half again the pull, pinned along its own down. Climbs 48° slopes. | **Surge**: for 1.6 s the Racer runs on its own clock, two steps for every world step. |
| **Space** subtracts | **Bore**: cuts everything ahead down to just below your level. A road through any hill. | **Scoop**: a round bite 14 m ahead. Anything above your level within 9 m is gone. |
| **Charge** attacks | **Lance**: a 35° cone of lightning, 6 damage to every rig within 28 m, and a hard shove. | **Bolt**: hits the nearest rig ahead within 60 m for 5, then jumps to one more within 20 m for 3. |

| Slot | **Strider** (the Tidestrider's body: 1.5 t, tall springs, paddles water) | **Runner** (the Stormrunner's buggy body: 1.2 t) |
|---|---|---|
| **Mass** adds | **Walls**: for 2.5 s, berms rise on both sides of your track as you drive. You build your own half-pipe. | **Pillar**: a column of rock shoots up under you and pops you into the air. The tower stays. |
| **Time** manoeuvres | **Rewind**: back to where you were 3 s ago, moving as you were then. | **Pivot**: turn 90° the way you steer (180° with the stick centred), keeping every bit of speed. |
| **Space** subtracts | **Sinkhole**: a pit opens under the nearest rig ahead and traps it for 4 s. | **Blink**: fold 25 m ahead through anything. The space you leave is taken out of the land, and you land in a pocket if you come out inside a hill. |
| **Charge** attacks | **Overload**: a pulse all round you, 5 damage within 16 m, throwing rigs outward. | **Harpoon**: spears the nearest rig ahead and drags it to you for 3 s, shocking it. |

## Etherion in the land (new in round 2)

Every cast pours its element into the land it touched:
- A Causeway's road is Mass ground.
- A Lance's cone and a Bolt's strike points are Charge ground.
- A Bore's or Blink's cut is Space ground.
- A Clamp or Surge leaves a trail of Time behind you.

Each cell of the land holds all four fields, from 0 to 1.5. On the page they glow on the ground in their element's
colour. A field fades to 1/e of its strength in its life (Charge 10 s, Mass 25 s, Space 14 s, Time 12 s), and the
fade is exact.

**What a field does to whatever stands in it** (strength 1):

| Field | Effect |
|---|---|
| **Charge** | Shocks rigs on it, 3 damage a second. |
| **Mass** | Drags at rigs: 60% slower. |
| **Space** | Thins the space: the vessel weighs 65% less near the ground, so it floats and jumps far. This is exact: a vessel falls at 0.35 g. |
| **Time** | Rigs crawl at 30% speed, and other fields under it fade 90% slower. |
| **Mass and Space together** | A spring pad: a vessel that rolls onto it is thrown up at 11 m/s. |

**Reactions.** When a cast pours one element onto ground that already holds another, they react. A conversion moves units one for one (Garrett, 13 Dec 2026: effects convert, and the Ledger still balances), up to what a cell can hold; a bar checks the sum. The "Reactions
found" list on the page lights each one the first time you set it off.

| Pour | Onto | Reaction | What happens |
|---|---|---|---|
| Charge | Mass | **Live rock** | Mass-laid matter becomes charged ground. Lance your own Causeway and it becomes a shock road. |
| Space | Mass | **Hollow** | Mass-laid matter becomes thinned space you float over. |
| Mass | Charge | **Grounding** | The charge goes off in one blast: 6 damage within 14 m, rigs thrown outward. |
| Space | Charge | **Spark rift** | The charge rips open: 5 damage within 20 m, and rigs are dragged *in*. |
| Charge | Space | **Arc lens** | The charge leaps to every rig standing over thinned space, wherever it is. |
| Time | Charge, Mass or Space | **Held storm, stone or hollow** | Time holds the field there, so it lasts. |

Each vessel can set off a reaction with its own kit alone, and a bar checks it:
- Hauler: Causeway then Lance makes a charged road.
- Racer: Kicker then Scoop leaves a hollow.
- Strider: Overload then Walls grounds the charge.
- Runner: Pillar then Blink leaves the pillar hollow.

Mixing vessels (swap with A) gives the rest, and the spring pads.

**The Ledger.** Every cast costs one crystal of its element. The tanks are the pilot's, so they carry over when you swap vessels, up to 3 of each. Crystal spires of
each element grow on the land; drive to one to take its crystal, and it grows another 12 s later. With no crystal
the cast is refused and nothing happens.

**Practice rigs.** Eight dummies circle the start for Charge to hit. They have 10 health each and come back 8 s
after they go down.

## Bars

```
node labs/vessel-kits/checks/bars.js   # under a second; also run by npm run check
node labs/vessel-kits/checks/page.js   # builds, then a pretend gamepad drives the page in Chromium
```

Every bar passed in round 2. These are the round 1 bars, now run for all four vessels:

| Bar | Floor | Round 1 |
|---|---|---|
| Determinism (30 s of every cast and swaps, run twice) | equal | equal |
| Lab step, mean over 60 s of casting | ≤ 0.15 ms | 0.005 ms |
| Lab step, mean over 60 s of casting, with fields and reactions (round 2) | ≤ 0.15 ms | 0.019 ms |
| Mass ratio, Hauler to Racer | ≥ 2× | 3.4× |
| Top speeds differ | ≥ 10% | 21% (37 vs 47 m/s) |
| All four slots filled; no ability shared among the four kits | yes | yes |
| Mass adds (each vessel) | ≥ 100 m³ | Causeway 177, Kicker 217, Walls 227, Pillar 252 |
| Space removes (each vessel, a hill ahead) | ≥ 100 m³ | Bore 587, Scoop 619, Sinkhole 333, Blink 317 |
| Charge hurts a rig 16 m ahead, in 1.5 s | ≥ 4 | Lance 10, Bolt 9, Overload 5, Harpoon 5 (with what the charged ground adds) |
| Only Mass adds, only Space removes, only Charge hurts; no Mass or Charge cast moves the vessel | yes | yes, all four kits |
| Clamp: metres climbed up a 48° slope in 3 s | ≥ 8 m (−9 m without) | 15.4 m |
| Surge: distance in 1.5 s, against the same without | ≥ 1.8× | 2.23× |
| Space cuts what Mass built, on level ground (share left) | ≤ 10% | Causeway 4.8%, Kicker 0% |
| The Racer's Scoop, from 14 m back, clears the Walls and the Pillar (cross-kit) | ≤ 10% | 0%, 0% |
| On rolling country, built material left on the way ahead (10 seeds) | ≤ 0.3 m | 0 m, all four |
| Kicker at 25 m/s: seconds in the air | ≥ 1 s | 2.5 s |
| Hauler drives up its Causeway, all wheels down | ≥ 2 m | 2.4 m |
| Ledger: one crystal per cast; an empty tank refuses; a refused cast changes nothing; spires give and regrow | yes | yes |
| A kit follows its vessel across swaps (law:sovereign-kit) | yes | yes |
| On its roof: seconds until it's back on its wheels by itself | ≤ 3 s | 2.2 s, all four; View (R) rights it at once |
| Page: RT drives; d-pad down frees crystals; Y X B LB fire all four slots on all four vessels; A swaps; no console errors | yes | yes |

And the etherion bars, new in round 2:

| Bar | Floor | Round 2 |
|---|---|---|
| All 16 abilities leave their own element in the land, and only it | yes | yes |
| A field after its life, against 1/e of how it began | within 5% | 0.3% off |
| Charge held under Time, against Charge alone, after Charge's life | ≥ 1.6× | 1.85× |
| A vessel's fall over thinned space, against (1 − lift) g | within 2% | 0.7% off |
| A rig's speed in slowed time, against its own | ≤ 0.4× | 0.31× |
| Damage a second on charged ground | ≥ 2 | 2 |
| Live rock and Hollow convert; Grounding and Spark rift spend the charge in a blast that pushes out or drags in; Arc lens reaches every rig over thinned space | yes | yes, each alone |
| Spring: upward speed on ground holding Mass and Space | ≥ 8 m/s | 11 m/s |
| Each vessel sets off a reaction with its own kit | yes | yes, all four |

## Findings, round 1

These are still true after round 2.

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

## Findings, round 2

7. **Etherion as a field layer on the land costs almost nothing (F5, F3).** Four floats a cell, a list of the live
   cells, and fading in 0.1 s ticks rather than every step. With all four vessels casting, the lab step went from
   0.005 to 0.019 ms. The engine can afford a field per element on every cell of the world, and fields should be
   stored beside the height, not in a separate system, because every reshape also has to pour.
8. **Reactions are a table, not code (F5).** A reaction is "pour X onto ground holding Y": convert, spend in a
   blast, or hold. That's eight rows of data in `kits.js`, and one small function runs all of them. Lab 1's
   contraption etherion should use the same table, so a crystal in a contraption and a vessel's cast react by the
   same rules. **The two labs should share one etherion data file before either goes further.**
9. **Exact inside the magic.** The bimodal rule holds even inside the aphysical half. Vessel abilities are magic,
   but what they leave in the land behaves by exact numbers: fade to 1/e, a 0.35 g fall. Those are bars, so a player
   can learn them.
10. **A cast acts through a narrow interface.** Round 1's interface (reshape, hurt or shove, the vessel's own clock
    or body) grew by only two verbs for sixteen abilities: pour a field, and hold a rig. Teleport (Blink, Rewind)
    and turning on the spot (Pivot) were just writes to the vessel's own state.

## Open questions for Garrett

- Should a Mass cast cost by volume built (a long Causeway costs more), or stay a flat crystal?
- Should Space give something back (matter cut away becomes a crystal), or does that break "no mining loop"?
- Which of the sixteen feel like keepers, and which slot needs a different idea? Time has the most varied readings:
  Clamp, Surge, Rewind and Pivot.
- Should reactions cost anything, or is setting one off the reward for knowing the table?
- Should the Lab 1 thread and this one move to one shared etherion rules file now?

## Files

- `src/kits.js`: the data (vessels, kits, ledger, limits). Provisional.
- `src/lab.js`: the sim. It reads the prototype's `core.js`, `terrain.js` and `craft.js` and never changes them.
- `src/ether.js`: etherion in the land. Fields, fading, their effects and the reactions.
- `src/view.js`, `src/page.js`, `src/style.css`, `index.html`: the page. It reuses the prototype's land view, and
  adds the glowing field overlay, light trails, models, effects, synthesized sound and rumble.
- `checks/bars.js`, `checks/page.js`: the bars. `checks/load.js` loads the sim into Node.
- `order.json`: the load order, shared by the build and the checks.

Names in this lab are plain working labels, not canon (CLAUDE.md, Froglet's first rule).
