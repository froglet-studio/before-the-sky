# Lab 1 findings, round 5 (14 December 2026)

Garrett adopted three rule changes from round 4 and asked for changes 1 to 5 of its list. This round builds them. The
next work (material strength with metals that yield, and field contraptions worked backward from the fun) moves to
Koto. Rounds 1 to 4 follow below; where they differ, this round wins.

## Rules now in force

- **Take and hold are part of the system** (`../shared/etherion.js`; values stay tunable). Hold is wider so it can be
  seen: at 15 °C half an infusion fades from reed or silk in 23 s, felt or hide in 1.9 min, timber and the metals in
  3.9 min, rock and lead in 9.6 min, glass and fired clay in 39 min.
- **A base wash keeps an infusion and an acid wash lets it out, 32 times each way** (`leakDoor` 1 to 5). A wash still
  wears off in about four minutes unless the part is glazed (`spec.glazed`), which the first lab's lane parts are, so
  the lab does not fade while it is being read.
- **The hand's grip is a force** (`handGrip`, 2500 N; `LAB.handShare`). Stretch and squeeze reach
  force / (strength × smallest section); a bend reaches 1.5 F L / (strength × w t²), a lever over the part's length.
  Half-metre blocks: felt in full, timber 5%, steel 0.3%. A thin copper rod: stretch 25%, bend in full. A crystal always
  answers the hand. Carrying strength is unchanged (it still scales with the build).
- **The cost of weight is counted from the part's lowest point above the ground under it** (`LAB.fallHeight`). On the
  ground a change of weight is free. What the true height would have billed beyond that is the land's share, kept as
  its own account (`W.work.land`) so the energy audit still closes to the joule.

## What the new rules do

- **A hill is a battery.** In the heavy-coat scene the plates are lightened at the foot, carried up 8 m and eased at
  the top. Before, easing cost the lift (103 kJ). Now it costs 12 kJ (their height above the hill under them) and the
  land carries 90 kJ. Lighten, climb, grow heavy, roll down: free speed, paid by the land. This is a consequence of the
  adopted datum, counted honestly, and worth a look before it is relied on.
- **Height is where weight costs.** Two lead blocks with the same 60 units and the same stretch: on the ground ×3.7
  with all 60 units left; 3 m up ×1.6 with 15 left. A part that overshoots pays for a weight it then cannot keep.
- **Lead drinks Mass anywhere on the ground now.** Round 4's "small beats big" is true only at height.
- **Bending is the hand's machine.** Almost nothing stiff stretches in the hand, but long thin parts bend in full, so
  the bar, the bow and the pane are the hand's parts, and blocks belong to clamps.

## Charge

- **A lamp lights while you bend** (14 December, from Garrett's play: "when i flexed the bow in either direction it
  did not light up"). Two things were wrong. The first lab's switch started open, so the natural thing to do, crank
  the bar, did nothing. And the lamp was a 500 Ω filament on a source of kilovolts across nanofarads: with the switch
  closed the charge ran off faster than any bend could build it and a full stroke passed 0.013 J, and a stored flash
  was over in one step of the solver. `lampR` is now 3e7 Ω, a glow lamp matched to these sources (a bar and a lamp
  settle in about a third of a second). The switch starts closed. Cranked by hand the lamp gives about 0.25 W of light
  for the whole stroke, either way, and fades within half a second of the crank stopping.
- **A switch** (`PARTS.switch`): open it holds two halves of a circuit apart, closed its faces are one. Opened, the
  bar keeps 18 kV through a stroke and passes 0.02 J; closed again, 1.9 J goes through the lamp in a flash that
  is about 3 W of light in its first frames and fades in about half a second. The switch turns a long glow into a short bright one.
- **A lit lamp has to read in daylight.** An added glow vanishes against pale ground. The lamp's glass now goes
  amber, its core is drawn over the glass, and its halo is laid over the scene instead of added to it.
- **Fittings are small** (`capX` 0.1 on lamps and switches): wiring one in no longer shares the bar's charge away,
  which is what muddied copper's reading in round 4. The tension pile's lamp now passes 69% of the strings' charge.
- **A jar** (`PARTS.jar`, fired clay): wired to a bent bar holding 1.87 J it takes 0.50 J, keeps all of it for 30 s
  with the wires cut, and gives 0.46 J to a lamp it is carried to. It carries about a quarter: the rest is lost in the
  sharing, as with any two stores.

## What is shown

Motes leave a part as units fade (one a unit) or are spent on its own rise; a toast says why and how high it stands;
the inspector gives the hand's reach on the part ("stretch 5% · bend in full"), what it has spent rising, and how long
it keeps ("half fades in 23 s"). The energy panel lists what was paid in units and what the land carried. The first
lab has a Hold row (reed, felt, timber, fired clay, each started at twice its size) and ten experiments.

## Bars

151 (was 138): the hand's reach on felt, timber and a copper rod; the switch on the bend and on the release; weight
on the ground against 3 m up, with the land's share audited; hold's half-lives and the base wash; the jar; the Hold
row; the lanes keeping while read.

# Lab 1 findings, round 4 (14 December 2026)

Round 4 asks whether the etherion rules make a system a player can read and enjoy, not only one that is correct. It
adds a first lab (every material against every element, side by side) and gives materials a character. Rounds 1 to 3
follow below and still hold.

## What changed in the rules (a proposal, as data)

Before this round a material was a density, a strength and a few flags: sixty units of Mass did the same to glass as
to lead, so there was no reason to choose one material over another. Now each material is four things:

- **give**: how easily it strains under load (its strength; unchanged)
- **take**: how strongly it shows a unit of each element (`ETHERION.take`, 0 to 1; lead takes Mass at 1.25)
- **hold**: how long an infusion stays (`ETHERION.hold`, a multiplier on the leak)
- **pass**: what crosses it (conduction, heat, light, field lines; unchanged)

The law is the same for all matter: factor = exp(k × take × units × strain). One line each: lead drinks Mass; copper
carries Charge; soft and fibrous things swell with Space; glass, fired clay and oak keep Time; timber takes anything
but Charge; lodestone takes nothing.

## Measured in the first lab (60 units, 200 for Charge, clamps at full stretch)

| Material | Mass: weight | Balance | Space: size | Time: clock | Charge: bent bar | Half-life |
|---|---|---|---|---|---|---|
| lead | ×9.45 | 40° | ×1.15 | ×1.24 | 6.0 kV | 7.7 min |
| steel | ×5.86 | 35° | ×1.24 | ×1.23 | 15.8 kV | 3.9 min |
| copper | ×2.89 | 25° | ×1.33 | ×1.32 | 19.7 kV | 3.9 min |
| rock | ×6.04 | 36° | ×1.24 | ×1.42 | 4.0 kV | 7.7 min |
| glass | ×2.05 | 18° | ×1.33 | ×2.04 | 10.0 kV | 15.4 min |
| timber | ×5.86 | 36° | ×1.64 | ×1.63 | 3.0 kV | 3.9 min |
| felt | ×1.67 | 14° | ×1.98 | ×1.50 | 5.8 kV | 1.9 min |
| terracotta | ×2.94 | 26° | ×1.43 | ×2.04 | 4.0 kV | 15.4 min |

The Time lane's pendulums swing every 2.82 s plain; stretched, glass and terracotta swing every 1.33 s and lead every
2.29 s, so the row drifts out of step. `tools/matrix.js` measures plain blocks of every material by hand.

## What building it found

- **The hand is a universal clamp.** A grip strains any part to the full, so give never shows in the hand and clamps
  have no job the hand cannot do. Proposed: limit the grip by force.
- **Weight is billed by the kilogram, in units when nothing else pays.** A 0.5 m lead block (1043 kg at rest) gripped
  to full stretch spends 36 of its 60 units and reaches only ×2.46; a 0.16 m one (41 kg) keeps 58 and reaches ×8.80.
  Small and dense takes Mass far better than big. Nothing on screen says why, and the bill depends on height above a
  fixed zero (the open datum question). Proposed: measure from the ground under the part and show the bill.
- **A soft heavy part squeezes itself.** Standing on the ground, big lead reads about a quarter lighter than it is.
- **Charge needs a switch.** A bar bent slowly while wired to a lamp passes 8 mJ; bent first and wired after, 1.18 J.
  Anything wired to a bar shares its charge, which hid copper's signature until the lamp had its own bar.
- **Hold shows only over minutes** (half-lives 1.3 to 15.4 min). Proposed: a visible fade and a wider range.
- **Heavy on light gains energy.** A lead end 150 times its beam's mass, landing, added about 25 kJ unpaid. The Mass
  lane uses hanging balances that never land; the solver limit remains for free building.
- **About 2.8 kJ is unaccounted for while a scene settles at load** (the vessel landing on its wheels). Not traced.
- **Cost.** A step with all four lanes awake (111 parts) is about 5.7 ms here, against 8.3 ms at 120 Hz.

## What it needed (for the engine)

- **Ganged clamps** (`j.gang`): cranking one turns all of its gang. Built for teaching, and a shaft in its own right.
- **Pin drag on a hinge** (`j.drag`) that slows the hinged body and everything welded to it as one, so a balance
  settles instead of swinging for ever.
- **Scene data for teaching**: `W.signs` (labels in the world), `W.tasks` (experiments with a `done()` the sim
  answers), shown one at a time by the page.

## Calls for Garrett

1. Adopt take and hold as rules, and the values (lead's 1.25 above all)?
2. Limit the hand's grip by force, so soft things answer the hand and stiff things need a clamp?
3. Where is height measured from (proposed: the ground under the part)?

Next, if agreed: the force-limited grip, a switch and a jar for Charge, a visible fade, a conversion lane, a clear
look and sound for every join, and scenery that is physical.

# Lab 1 findings, round 3 (13 December 2026)

Round 3 moves the lab to 3D and to free building: its own 3D solver, a three.js view, a hand that does everything a
player can do (`src/tools.js`), a Workshop with every material, and the sixteen devices rebuilt with real depth. The
etherion laws did not change; what follows is what 3D asked of the solver. Rounds 1 and 2 follow below and still hold.

## What 3D needed (for the engine)

- **Contact as patches, not points.** A face on a face is one patch: its normal is solved at the patch's middle first,
  then at the points; static friction and twist are solved once per patch. Point by point, a resting box reads its own
  rocking as sliding and walks.
- **Speculative corners.** A face a milliradian askew touches at two corners only, and a stack of three planks rocks
  on that edge for ever. Keeping every corner of the face within 2 cm in the patch fixed it: six planks sleep.
- **Friction's budget is an impulse.** Counted as a change of the body's speed, friction came out a third too weak (a
  block slid on 15°, the vessel could not climb). Counted in newton-seconds at the contact, a block holds at 15°,
  slides at 42°, and the vessel climbs.
- **Joint damping needs the exact 3×3.** Damping a weld's relative spin along the spin's own direction fed energy
  into a thin rod's long axis: a tumbling frame went from 1 kJ to 15 MJ in two seconds. Solving the pair's inverse
  inertia as a 3×3 makes damping only ever take energy.
- **Overlap comes out slowly.** Parts made, let go or cut apart inside each other pass through one another until
  clear (a "ghost" pair) when the overlap is deep, and are pushed apart at 3 m/s at most otherwise. Resolved in one
  step, an overlap is a launch.
- **A taut rope wins over contact; a slack one does not.** Roped parts collide only while the rope is slack.
- **A parking brake is a position lock.** A brake that only stops wheel speed creeps down a hill.
- **Joints break under a load they carry, not a spike.** Judged on one step's force, a weld broke when a build was set
  down firmly. Judged on the load carried over 0.15 s, the same build survives being set down and breaks when dropped
  from a height. Static ratings are unchanged (1.01× the rating still parts).
- **The hand is as strong as the build is heavy.** It lifts with 2.5 times the weight of everything rigidly joined to
  what it holds, presses down with a quarter of that, and turns with a limited wrist. An unlimited hand breaks welds.
- **A face resting on a face is carried across it.** Counted at its corners, a beam lying on the floor read as fully
  bowed. Counted at the patch's middle, it reads flat, and a beam across two trestles still bows.
- **Law 2 in the hand.** A part in the hand's grip reads the grip alone, as a clamped part reads its clamp. Without
  that, a crystal pressed hard onto a block was squeezed by the pressing and would not shed.

## What 3D gave the devices

Bend has an axis and two real faces; lines and rails turn corners in space (the rail now runs down, along and across);
containers hold by volume; the airship tilts on two axes; wheels are balls with a steering axis. The heavy-coat's hill
is a real traction test: bare, the vessel stalls under half way; squeezed, it climbs.

## Calls for Garrett

1. **Is the hand's strength right?** It now scales with what it holds. A fixed, limited strength (so heavy things need
   a winch or the vessel) would make Mass matter more to building.
2. **How tough should joints be?** A build survives a firm set-down and breaks when dropped from a couple of metres.
3. Round 2's calls stand: where height is measured from, which element pairs convert, and the unused Time door.

## Cost

The Workshop (77 parts) costs about 0.6 ms a step at rest and 3 to 6 ms with everything awake, in one thread of plain
JavaScript. 120 bars take about 50 s in Node.

# Lab 1 findings, round 2 (13 December 2026)

Round 2 runs all five etherion laws in full, lets elements convert, and builds every worked device in the Atlas (16
scenes, each with bars). The rules are shared with the vessel kits lab in `labs/shared/etherion.js`. Round 1's findings
follow below and still hold.

## What the full laws needed

- **Faces, not one strain per part.** Each part has two faces. Tension stretches both; bending stretches one and
  squeezes the other. A part shows the mean of its faces, and the difference between them is a gradient that drives
  the space slide, a bar's voltage and the direction of a line. Bending had to be its own handle: the strain battery,
  skip bow, windbreak and sluice all run on one face against the other.
- **Clamps are the handle, and every clamp has a mirror.** A tension or bending clamp sets the strain on the part it
  holds and puts the opposite strain on what holds it, scaled by their sections. One crank therefore makes two products
  (the press-cellar's jar ages ×0.1 while its frame ages ×9.7; the tension pile's strings go + while its frame goes −).
  This is the Ledger law's mirror, and it was the single most useful mechanic in the round.
- **A clamped part ignores its load.** Without this, a hung Mass part is stretched by its own weight and runs away
  (round 1's warning). With it, what a clamp sets is what the part shows, which makes devices predictable.
- **Strain is a store, and the store pays.** Winding a clamp stores elastic energy (½Kσ² per face). A rise in what a
  part shows is paid from that store first, then by the crank while it turns, and only then in units. Easing the clamp
  gives the energy back. This closes the energy account exactly (the hammer's crank work equals its lift within 1%)
  and means devices run on work, not on burning infusion.
- **Lines need a single rule for Mass.** Mass projected along a line adds weight *downward* on the target and the
  same force upward on the projector, whatever the beam's angle, so momentum is kept and the weight lamp is pushed
  back exactly as hard as its block is pressed. Lodestones narrow a beam into a channel; joined lodestones carry it
  round corners as a rail.
- **Doors are exponential.** A washed part's door opens heat or charge by 2¹² to 2¹⁶, so acid and base read as on and
  off in play (the heat rod passes ≥ 1000× in acid vs base) while staying one continuous number.
- **Circuits must be solved implicitly.** Face charges at game capacitances are tiny and stiff; an explicit step
  misallocated energy. A backward-Euler solve of the face network (4 substeps) is exact enough to balance the books.
- **Heat needs a ceiling on leaks.** Infusion leaks faster when hot; uncapped, a forge's rods emptied in seconds.
  Leak is capped at 4× and doubled by an open door.

## Conversion

Elements convert, one unit for one, by a tunable table in the shared rules (Charge shed into Mass-laid matter turns its
Mass into Charge; Space shed into Mass turns it into Space). The ledger balances by total units and tracks net
conversion per element. This is provisional: the vessel kits lab is putting the same question to Garrett.

## Calls for Garrett

1. **The heavy-coat pays when you ease it, not as you climb.** Squeezed plates shed weight going up; easing them at the
   top costs the weight's potential energy at that height. That follows round 1's open call on where height is
   measured from, and is the clearest place to feel the answer.
2. **Conversion**: is one-for-one between any two elements right, and which pairs should convert at all?
3. **The Time door** (a washed part's fluidity) is not yet used by any device.

## Cost

Sixteen device scenes run in real time in the browser; the whole bar set (101) takes about 20 s in Node.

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
