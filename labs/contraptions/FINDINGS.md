# Lab 1 findings, round 1 (13 December 2026)

What the contraptions lab says the engine should do, and which ENGINE.md questions it answers. Every claim here is
backed by a bar in `checks/bars.js` unless it says otherwise. The etherion rules are provisional (VISION 9.3); the
numbers are in `src/data.js`.

## Answers to ENGINE.md

**F4, can runtime joints include the land and the vessel? Yes, cheaply, if a joint's second body may be "the world".**
A joint is two bodies and two anchors; when the second body is absent the anchor is a point in the world, and if that
point is in the land the joint takes the land's material as its rating (soil 1.5 t, stone 6 t) and lets go when the
land under it is dug away (bars: soil holds 1.48 t, gives at 1.52 t; dig and it lets go). The vessel is an ordinary
body in its own collision group, so a beam welded to it rides with it and a rope tows from it (bars). For the engine:
the joint API takes "a point in the land", and **land edits (Lab 2) must notify the joints anchored in them**.

**F4, joints that break at their rating.** XPBD gives each joint's force directly (λ/h²), so a 1 t rope holds 0.99 t
and breaks at 1.01 t on the first step, and the rating follows the gravity field (a 1 t rope holds 3.3 t at 0.3 g).
Two things were needed and the engine needs them too: **ropes must stretch** (1 mm per kN here; a rigid rope snapping
taut parts at any speed), and **a winch must reel a substep at a time and spin up** (reeling a whole step at once
jerked its load at twelve times its speed and broke it).

**F5, is Time per-body sub-stepping or a scale? A scale.** A body with clock rate r feels every *field* r² as hard
(gravity, buoyancy, wind) and ages r times as fast; forces *between* bodies (contacts, joints, charge) are untouched, so
momentum is kept and one solver serves every body. Bars: free fall at rate 2 covers g(2t)²/2 and a pendulum swings
twice as fast, both within 0.1%. Per-body sub-stepping would need a solver per clock and would break the coupling at
every joint between two clocks. One visible consequence, which fits the bimodal rule as strikingly aphysical: a body on
a fast clock weighs more on a scale (it presses r² m g on what holds it).

**F5, how does runtime size change behave? Well, with three solver rules.** Shapes, inertia and volume (so buoyancy)
change every step; growth is capped at 0.6 of a size per second and clamped to ×0.25 … ×4. The rules that made it
stable, each found by a failing bar:

1. The velocity pass sets the closing speed at every contact to its restitution value, so the solver's push out of a
   penetration never becomes speed. Without it a growing body pops and slides.
2. Contacts are solved in an order that flips every substep, and each contact measures its depth as it is then and
   anchors itself when first solved. A one-way sweep tips a growing box and sets stacks creeping.
3. Dynamic friction runs after the normals have settled, with a per-contact budget over three sweeps. Friction that
   reads the spin a single corner's impulse leaves turns growth into sliding.

The energy a growing body puts into what it lifts is measured as the step's unexplained energy rise and billed to the
body that changed (bar: it grows ×1.76, lifts the plank 0.67 m, nothing faster than 0.34 m/s, all paid).

**F4 bar, a ten-part contraption rests 60 s: yes, with sleeping.** Awake, a welded loop (two posts welded into the
land and a beam welded across them) shivers by microns under a one-pass solver, about 1 mm/s, and a block resting on
it creeps. Islands that stay still for half a second sleep, and wake when something moving comes near, a joint is made
or cut, the hand grabs, a crank turns or an etherion property changes. The engine needs sleeping anyway; for welds it
should also consider **treating a welded group as one rigid compound** (this lab did not, because a weld then cannot
report its load).

**F5, the ledger and no free energy.** Units are integers and only move, so the ledger is exact at every step of every
scene (bars). Every rise in the world's energy that an effect causes is paid in units; the no-free-energy bar compares
the world's energy with the work of cranks, motors, wind and what was paid, and a control bar proves it catches an
unpaid mass rise.

## What the five laws did once they were running

- **Every etherion machine starts as a bow, and it falls out of the maths.** Because infusion shows only under strain,
  nothing in the code knows about hammers or lifts. The strain hammer's head is light at the top of its swing (its
  weight squeezes it against the arm) and over five times heavier at the bottom (the swing stretches it); it drives a stake
  3.8× as fast as the same head uninfused, and pays for the extra kinetic energy. The tensegrity lift floats because its
  cables squeeze its struts; cut a cable and it falls.
- **Mass in tension under its own weight runs away.** An infused part hanging below its joint is stretched by its own
  weight, grows heavier, is stretched more. The battery's cell therefore rides on top of its crystal, where its weight
  squeezes it. Designers will meet this: it is a real rule, and a tension pile could be built on it.
- **A crystal needs a threshold to hold.** Hanging by its own weight a crystal is slightly stretched; without a strain
  threshold (0.15 here) a battery at rest drains itself.
- **A lift has a ceiling.** Making something heavier costs the energy of the new mass where it is, and that grows with
  height. As a floating lift's infusion leaks, its struts regain mass, and high up the cost of that outruns what
  they hold: this lift climbs to about 55 m, stalls and comes down. That is a learnable, exact rule; it needs Garrett's call (below).
- **Soft materials matter.** How strongly a part shows its element depends on its section and strength, so felt and reed
  respond to loads that timber and rock barely feel. Material choice is a design lever, not only a look.

## Calls for Garrett

1. **Where is height measured from when mass is made?** This round charges new mass m g h above sea level (y = 0), so
   the same change costs more on a mountain. It is consistent (no free energy for any datum) and physically defensible
   (making mass higher in a well costs more), but it gives lifts a ceiling and makes valleys cheaper. The alternative is
   to charge only the change in kinetic energy, which would need another rule to stop a free-energy cycle.
2. **One exchange rate for every element** (200 J a unit here), or one per element (the Atlas's open call 3).
3. **The holder's mirror effect** (Ledger), **acid and base** (Doors) and **magnetic channels and arcs** (Lines) are not
   in this round. They are the next round's etherion work if the first three feel right.

## Cost

One Toybox step (18 bodies, 12 substeps) takes about 0.35 ms in a browser-class JavaScript engine with an all-pairs
broad phase. Large contraptions in the engine will want a real broad phase and the island sleep this lab already has.
