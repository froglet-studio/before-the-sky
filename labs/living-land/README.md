# Lab 2: living land

Round 1, 13 December 2026. Part of the fundamentals labs (the plan lives in the project's `labs/LABS.md`). This lab
tests ENGINE.md's **F2** (a gravity field everything reads) and **F3** (land you can add to and take from, liquids), and
answers ENGINE.md section 4, question 2: **layered heightfield or volume?**

The feeling to keep is the one from the first playtest: raising the land into a ramp in front of you and flying off it.

## Run it

```
npm run lab:land          # the bars (about 15 s)
npm run lab:land:build    # labs/living-land/dist/index.html, one file; open it in a browser
node labs/living-land/checks/shot.js out   # headless screenshots, fails on any console error
```

Or serve the repository root and open `labs/living-land/index.html` (it loads the scripts one by one).

| Pad | Keys | Does |
|---|---|---|
| RT / LT, LS | W/S, A/D | drive, brake, steer (and pitch in the air) |
| A | Space | hop (the same launch speed at every g, so it rises v²/2g) |
| **Y** | 1 | **Mass: raise a ramp ahead** (further ahead the faster you go) |
| LB | 2 | Mass: fill ahead, level with where you stand |
| RB | 3 | Mass: pour 60 m³ of liquid ahead |
| B | 4 | Space: dig a 10 m trench ahead |
| X | 5 | Space: bore a 40 m tunnel ahead, level with where you stand |
| d-pad ◀ ▶ | [ ] | move 16 m toward heavier or lighter g |
| d-pad ▼ | Tab | switch layered heightfield / voxel volume (the casts so far are replayed onto the other) |
| View | C | put the craft back on its wheels where it is (as in the game; it also happens after 2 s stuck) |
| Start | R | reset everything (land, water, craft); also the Reset button, top right |

The arena is 128 m square. Gravity runs from 10 g on the warm, dark side (low x) to 0.1 g on the pale side (high x);
you start at 1 g in the middle, facing the open plain and the sand basin. A ridge behind you is there to tunnel through.
The HUD shows g where you are, the hold, whether the material ledger is exact, water laid against water present, the
step cost and how many bytes the casts would take on a network.

## What is in it

- `rules.js`: every rule and rate as data, marked provisional (VISION 9.3). The bimodal line for each is written there.
- `land.js`: the two representations behind one interface, the shapes the kit casts, and the gravity field.
  - **strata** (layered heightfield): each 1 m column is a list of solid spans `[lo, hi, material]` in integer
    millimetres, at most 8 a column. An edit that would need more is refused and counted.
  - **volume** (voxel grid): 1 m voxels, each holding how many mm of it are solid and of what material. No span cap,
    but two surfaces inside one voxel merge (it keeps the amount, not the shape).
  - Both edit columns with the same span algebra, so the comparison is about storage, cost and fidelity, not about
    two different sets of shapes.
- `water.js`: shallow water on the land's top surface, one signed flow per face between cells. The flow across a face
  grows with the local g times the depth there times the head, so small waves run at √(g h).
- `world.js`: the land, the water, the field, **the prototype's own craft (`src/sim/craft.js`, unchanged)**, 24 foes
  that chase and hop, the five casts, a cast log and replay.
- `mesh.js`: surface nets over the columns, in 16 m chunks, with no three.js in it so the bars can time it.
- `page.js`, `index.html`, `build.js`: the playable page. `checks/`: the bars, a loader and the screenshot script.

Material is conserved (`rules.ledger.conserve`): Space puts what it cuts into the hold, Mass lays from the hold, and a
ramp the hold cannot pay for borrows its earth from two shallow troughs beside it. Set `conserve: false` and Mass
conjures earth instead (the aphysical choice); the ledger then logs what was conjured.

## Bars

47 bars, all passing, run on both representations where it matters. Numbers below are from a quiet machine (Node 22).

| Bar | Floor | Strata | Volume |
|---|---|---|---|
| Dig a 10 m trench and fill it, 20 times a minute, 24 foes, a lake flowing in: mean step | < 0.5 ms | 0.11 ms | 0.12 ms |
| Same, 99th-percentile step | < 2 ms | 0.30 ms | 0.26 ms |
| Re-mesh what a cast changed (90th percentile; worst about 11 ms) | < 16 ms | 1.5 ms | 1.7 ms |
| Material ledger, land + hold against the start | exactly 0 | 0 | 0 |
| Refused edits (span cap) | 0 | 0 | n/a |
| Same casts and inputs give the same world | equal hash | equal | equal |
| The cast log alone rebuilds the land | equal hash | equal | equal |
| A cast on the wire | ≤ 32 bytes | 21 bytes | 21 bytes |
| Drive through a bored tunnel, at 1 g and 0.3 g | through, under the ridge | through | through |
| Three stacked tunnels in one column | 3 voids | 3 (4 spans) | 3 |
| Ramp at 15 m/s, 1 g: air time, lands on its wheels | ≥ 0.6 s, upright | 1.5 s, upright | 1.5 s, upright |
| A ramp paid for by its borrow troughs | ledger 0 | 0 | 0 |
| Craft free fall at 10, 1, 0.1 g | within 1% of g t²/2 | 0.02 to 0.2% | (one field) |
| Foe hop height at 10, 1, 0.1 g | within 2% of v²/2g | under 0.3% | |
| Water wave speed at 0.1 to 10 g, 1 and 4 m deep | within 5% of √(g h) | under 2% | |
| Water conserved over 90 s, and with land moving under it | relative error < 1e-9 | about 1e-15 | about 1e-15 |
| Water poured on a slope runs off | < 5% left after 20 s | 0.002% | 0.002% |
| A lake settles level | within 2 cm after 90 s | 1.0 cm | 1.0 cm |

Memory for the 128 m arena: strata 1.1 MB; volume 3.0 MB of voxels plus 2.3 MB of collision columns.

## Findings for the engine

1. **Use layered columns (strata) for the land; keep the span cap as a live guard.** Both met the step bar with a
   wide margin (about a quarter of it, with a lake flowing), so cost does not decide it. What does:
   - A vehicle's collision wants columns. The volume could only be driven on through a column cache decoded from its
     voxels: the same data as strata, on top of the voxels (5.3 MB against 1.1 MB).
   - Strata is exact to the millimetre and keeps one material per span, so the material ledger is exact per material
     by construction. The volume keeps one material per voxel; its ledger was exact per material in every run here,
     but that is luck of the shapes, not a guarantee, and two surfaces closer than a voxel merge.
   - Three stacked tunnels needed 4 spans; 8 leaves room. The volume earns its place only for cave systems with many
     voids in one column, or free 3D sculpting. Contraption parts made of earth (F4) are bodies, not land, so they
     do not need it.
2. **Send casts, not land.** A cast is 21 bytes, and the cast log alone rebuilt the land to an equal hash on both
   representations. A minute of hard digging was 840 bytes. This depends on the shapes being computed identically on
   every machine: JavaScript's floats are, but a native engine must not trust `sin`, `cos` and `sqrt` to match across
   platforms. Quantize the cast's numbers and make the shape maths integer or table-driven.
3. **Mesh from the columns, not from raw voxel fill.** Surface nets over a 1 m voxel's fill share draws every slope as
   terraces. Meshing the columns' signed vertical distance is smooth and draws exactly what the physics reads. Re-mesh
   is a few ms per cast in 16 m chunks; the page spreads it at 6 ms a frame. The engine should do it off the main
   thread or under a per-frame budget.
4. **Water belongs in the land's columns too.** The shallow-water layer is exact (conserved to rounding, waves at
   √(g h) within 2% from 0.1 to 10 g, lakes settle level), and it was the largest cost when a lake was active (about
   70% of a step that is still about a tenth of a millisecond). But it lies on the top surface only, so **tunnels stay dry**.
   With strata, each void's floor can carry its own depth: that is round 2.
5. **Gravity as a field works, and the prototype's craft is not ready for it.** Everything here reads one field, and
   free fall, hops and waves follow it exactly. The craft had to be handed `TO.G` before each step (ENGINE F2's
   warning, confirmed: any `g = 9.81` constant must go). At the extremes the stock buggy breaks down, because physics
   is exact:
   - At 10 g its springs sit 0.77 of 0.97 m compressed, the chassis 2 cm off the ground, and it reaches 4 m/s in
     1.5 s (11 m/s at 1 g).
   - At 0.1 g its tyres grip a tenth as hard: 1.5 m/s in 1.5 s. A ramp taken at 16 m/s throws it for 13 s and it does
     not land on its wheels.
   - So vessels need to be built for their gravity band, or carry what the band demands (stiffer springs toward the
     poles; thrust, Time manoeuvring or something other than tyre grip toward the rim). That is a design question for
     Lab 3 (vessel kits), and it gives the kit's Time slot a clear job at low g.
6. **The ramp is still the best feeling in the lab.** Raised 9 m ahead of a craft at 15 m/s, it rises in 0.6 s, as the
   wheels arrive, and gives 1.5 s of air at 1 g. With conservation on, the ramp leaves two furrows beside it where its
   earth came from. Whether that look is wanted, or Mass should conjure (`conserve: false`), is Garrett's call.
7. **The prototype's craft knows only floors.** The lab gives it the floor under itself (so it can drive into a tunnel)
   and clamps it under a roof. A real engine's vehicle needs the land's full shape: floors, roofs and walls.

## Questions for Garrett

- Should Mass conserve (lay only what Space cut, or borrow beside the ramp) or conjure? The lab defaults to conserve.
- Should a vessel work at every g, or belong to a band of the field?

## Next round

Water in tunnels (a depth per void); loose material that slumps to its angle of repose (sand and soil, exact and
cheap in columns); per-material friction under the tyres; a gravity-aware suspension to test finding 5; and a pad
playtest of the ramp at 0.3 g and 3 g.
