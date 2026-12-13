# Lab 1: contraptions and etherion

The first of the fundamentals labs (`/mnt/project-files/labs/LABS.md` in the project; ENGINE.md F4 and F5). It asks
whether contraptions can be built at runtime from parts joined to each other, to the land and to the vessel, and how
an exact, fictional etherion physics sits on top of the rigid bodies. The answers for the engine are in
[FINDINGS.md](FINDINGS.md).

It is a **vertical 2D slice**: bodies move in x and y and turn about z. That is enough to settle the solver questions
(joints, breaking, runtime size, per-body time, the ledger) at a fraction of the cost; the 3D port is the engine's.

## Run it

```
node labs/contraptions/checks/bars.js       # the bars (about 20 s), also part of npm run check
node labs/contraptions/tools/build.js       # labs/contraptions/dist/index.html, one file that opens from disk
node labs/contraptions/tools/pad-check.js   # a pretend gamepad plays the built page; screenshots in labs/contraptions/out
```

Or open `labs/contraptions/index.html` straight from the repository.

## Controls

| Pad | Keys and mouse | Does |
|---|---|---|
| RT / LT | D / A (Shift brakes) | drive the vessel |
| RS | mouse | move the hand |
| A | click, Space | grab or drop a part (drop it on a chest to store it); on empty air, make the chosen part |
| X | right-click, J | join what the hand holds or points at to what it touches: a part, the vessel or the land |
| B | K | cut the joint nearest the hand |
| RB / LB (holding a part) | E / Q | stretch / squeeze the part (a stretched crystal infuses what it touches) |
| LB (empty hand) | U | use: light or douse a lamp, take a part out of a chest |
| RB (empty hand, hold) | V (hold) | sing: reeds hum and hum pumps run |
| d-pad up / down | W / S | crank the winch or the tensioner clamp nearest the hand |
| d-pad left / right | Z / C, 1 to 6 | turn what you hold; otherwise choose weld, hinge, rope, wire, tension clamp or bending clamp |
| Y | Tab | choose the part to make |
| R3 / L3 | G / T | dig / raise the land at the hand |
| Start / View | N / R | next scene / start it again (hold View, or H, for the controls) |

A rope or a wire takes two presses of join: one end, then the other. A device scene looks at its device until you
drive off.

## Scenes

Every worked etherion device in the Atlas is a scene (the Atlas keeps their text; this lab builds only the mechanics,
and the names here are plain mechanical names). Each has bars in `checks/devices.js`.

| Scene | Laws | What it shows |
|---|---|---|
| Strain hammer | Mass, stretch, ledger | crank the clamp: the head weighs 8× and the lift is paid by the crank; it lands with 7× the blow |
| Tensegrity airship | Mass, squeeze | clamped struts shed 95% of their weight; the hull climbs, tilts when one end eases, sinks when all ease |
| Weight lamp | Mass, lines | a bent Charge bar drives a Mass bob's field: the block below weighs more and the lamp is pushed back as hard; a lodestone collar narrows the beam |
| Heavy-coat | Mass, squeeze | squeezed lead plates let the vessel climb a hill it otherwise cannot; easing them at the top pays the weight back |
| Tension pile | Charge, stretch | one windlass stretches the strings (+) and squeezes the frame (−) by the mirror; the lamp between them lights |
| Strain battery | Charge, bend | a bent copper bar holds charge across its faces; base seals it, a wire to a lamp runs it down |
| Lodestone rail | Mass, lines | the rail carries a weight lamp's field round a corner 16 m to a far block; the same block in the open feels nothing |
| Roomy chest | Space, doors | clamped hoops make the inside 3× the outside; cut the last hoop and the room crushes what does not fit |
| Skip bow | Space, bend, downhill | draw the bow and the courier slides across a ravine without pushing on the ground, paid by the draw |
| Bent-frame windbreak | Space, bend, downhill | bent one way the lattice turns the gale over a flag; bent the other way it funnels it |
| Hum pump | Space, rhythm | sing at the bladder's note and it pumps water uphill; off its note almost nothing moves |
| Heat rod | Space, doors, lines | acid-washed rods pipe a forge's heat; lodestones stop the side loss; base-sealed rods insulate |
| Press-cellar and quick-cask | Time, stretch | one crank squeezes the jar (ages ×0.1) and stretches the frame (ages ×9.7) |
| Memory lantern | Time, squeeze | a squeezed pane holds the light it saw; loosen it and it replays the pattern, fast |
| Slow-glass clock | Time, squeeze | the squeezed bob swings at exactly its clock rate, steady through the swing |
| Acid sluice | Charge, Space, doors | one valve, washed with acid or base, lets heat and current through or stops both |

Also: **Crystal cell** (crank a weight, the crystal fills the cell), **Bench** (a ten-part rest contraption) and the
**Toybox** (at 1 g, 0.3 g, 4 g and in a gale).

## How it works

- `../shared/etherion.js`: **the etherion rules shared by every lab**: elements, colours, which door each passes,
  what each shows, rates, handles and the conversion table. The vessel kits lab loads the same file.
- `src/data.js`: materials (with heat tables), joints, parts and this lab's etherion constants, all provisional.
- `src/physics.js`: rigid bodies by extended position-based dynamics (Müller et al. 2020), 12 substeps of a 120 Hz
  step; boxes and circles, a heightfield land, weld, hinge, rope, wire and the two clamps, made and broken at runtime.
- `src/ether.js`: the ledger, faces and strain, tensioners and the mirror, the strain store that pays, crystals,
  conversion, diffusion, leaks, doors and what each element shows.
- `src/fields.js`: everything between parts: circuits (solved implicitly), lines and rails, the space slide, wind
  through lattices, acid and base, rhythm and pumps, light and panes, heat, and containers.
- `src/scenes.js`, `src/devices.js`: the vessel, the general scenes and the sixteen devices.
- `src/ui.js`, `index.html`: the page. It calls the same functions the bars call.
- `checks/bars.js`, `checks/devices.js`: the bars.

## Bars (101, all passing)

The round-1 bars (textbook physics, Time, joints, rest, Space growth, the crystal cell, determinism, cost) plus, for
each of the sixteen devices, what it should do, measured against the law it uses, with the ledger exact at every step
and no unpaid energy rise. Conversion has its own bar: Charge shed into Mass-laid matter converts it one for one and
the ledger still balances.

## Not in this round

The Time door (a washed part's fluidity), parts that break as well as joints, sliders, 3D, and Terminal gadgets (F6).
Mechanics here are free ideas; nothing in this folder is canon.
