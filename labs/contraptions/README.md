# Lab 1: contraptions and etherion

The first of the fundamentals labs (`/mnt/project-files/labs/LABS.md` in the project; ENGINE.md F4 and F5). It asks
whether contraptions can be built at runtime from parts joined to each other, to the land and to the vessel, and how
an exact, fictional etherion physics sits on top of the rigid bodies. The answers for the engine are in
[FINDINGS.md](FINDINGS.md).

It is a **vertical 2D slice**: bodies move in x and y and turn about z. That is enough to settle the solver questions
(joints, breaking, runtime size, per-body time, the ledger) at a fraction of the cost; the 3D port is the engine's.

## Run it

```
node labs/contraptions/checks/bars.js       # the bars (about 10 s), also part of npm run check
node labs/contraptions/tools/build.js       # labs/contraptions/dist/index.html, one file that opens from disk
node labs/contraptions/tools/pad-check.js   # a pretend gamepad plays the built page; screenshots in labs/contraptions/out
```

Or open `labs/contraptions/index.html` straight from the repository.

## Controls

| Pad | Keys and mouse | Does |
|---|---|---|
| RT / LT | D / A (Shift brakes) | drive the vessel |
| RS | mouse | move the hand |
| A | click, Space | grab or drop a part; on empty air, make the chosen part |
| X | right-click, J | join what the hand holds or points at to what it touches: a part, the vessel or the land |
| B | K | cut the joint nearest the hand |
| RB / LB | E / Q | stretch / squeeze the part (a stretched crystal infuses what it touches) |
| d-pad up / down | W / S | crank the winch nearest the hand |
| d-pad left / right | Z / C, 1 2 3 | turn what you hold; otherwise choose weld, hinge or rope |
| Y | Tab | choose the part to make |
| R3 / L3 | G / T | dig / raise the land at the hand |
| Start / View | N / R | next scene / start it again (hold View, or H, for the controls) |

A rope takes two presses of join: one end, then the other.

## Scenes

- **Toybox** (also at 0.3 g, 4 g and in a 25 m/s gale): parts, four crystals and the vessel on open land.
- **Strain battery**: crank a weight up and the stretched crystal fills the cell welded to it; at rest the cell holds;
  squeeze the crystal and it draws the charge back.
- **Tensegrity lift**: two reed struts held apart by cables. Crank the cables tight, stretch the crystal to infuse the
  struts, cut it free: squeezed, the struts shed their mass and the frame floats with a payload.
- **Strain hammer**: a Mass-infused head on a swinging arm, light at the top of the swing and heavy at the bottom.
- **Bench**: the ten-part rest contraption, a Time pendulum beside a plain one, a Space block under a load.

The Atlas's worked devices are the source of these three contraptions (the Atlas keeps their text; this lab only builds
the mechanics).

## How it works

- `src/data.js`: **every rate and rule**, marked provisional: materials, joint ratings, the etherion constants. A change
  to a law is a change here.
- `src/physics.js`: rigid bodies by extended position-based dynamics (Müller et al. 2020), 12 substeps of a 120 Hz step.
  Boxes and circles, a heightfield land, joints (weld, hinge, rope, with motors and winches) made and broken at runtime,
  each reporting its force, so it breaks at its rating. Gravity, buoyancy and wind are fields read through one function.
  Still islands sleep.
- `src/ether.js`: the etherion layer, after the five laws (Ledger, Stretch and squeeze, Downhill, Lines, Doors):
  - Each body holds an integer infusion per element. Crystals are stores. Every unit is always somewhere: a body, a
    crystal or the ambient (what leaked or was spent). The ledger bar checks the sum every step.
  - A body's **strain** σ (−1 squeezed … +1 stretched) is the load its joints and contacts put on it, along the line
    from its centre to each load point, against its section times its material's strength, plus any strain the hand
    set (the vice).
  - A crystal past a strain threshold sheds units into what it touches or is joined to (not through a rope); squeezed,
    it draws them back.
  - Infused matter shows its element by its own strain: factor = exp(k × units × σ). Mass scales mass, Space scales
    size (shape, inertia, volume), Time scales the clock, Charge sets charge (linear, signed). Unstrained, an infusion is
    held and shows nothing.
  - Every rise in the world's energy that an effect causes is paid for in units at `joulesPerUnit`; a rise it cannot
    pay for does not happen. Falls are free.
  - Infusion diffuses across welds and hinges, leaks to the ambient (faster when warm, on the body's own clock).
- `src/scenes.js`: the vessel and the scenes, each a small builder over the same sim.
- `src/ui.js`, `index.html`: the page. It calls the same functions the bars call.
- `checks/bars.js`: the bars.

## Bars (40, all passing)

Physics against the textbook (free fall at 0.3, 1 and 4 g; a pendulum's period; Coulomb's law); Time (free fall and a
pendulum at clock rate 2); joints (rope, weld and hinge hold 0.99 of their rating for 10 s and break at 1.01; at 0.3 g
a 1 t rope holds 3.3 t; a joint into soil holds 1.48 t and the land gives at 1.52 t; digging under a joint lets it
go; a beam welded to the vessel rides with it; the vessel tows on a rope); rest (a ten-part contraption with every
joint kind and the land rests 60 s with zero drift); the three worked contraptions, each with the ledger exact at every
step and no unpaid energy; Space growth (grows, lifts, never flings, shrinks when squeezed, paid for); a Time bob that
swings faster; a check that the energy bar catches a cheat; determinism (same inputs, same hash after 60 s); one
Toybox step under 1 ms.

## Not in this round

Charge arcs and magnetic channels (Lines), acid and base (Doors), the holder's mirror effect (Ledger), parts that break
as well as joints, sliders, 3D, and Terminal gadgets (F6). Mechanics here are free ideas; nothing in this folder is
canon.
