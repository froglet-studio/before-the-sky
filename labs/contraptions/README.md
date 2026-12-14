# Lab 1: contraptions and etherion

The first of the fundamentals labs (`/mnt/project-files/labs/LABS.md` in the project; ENGINE.md F4 and F5). It asks
whether contraptions can be built at runtime from parts joined to each other, to the land and to the vessel, and how
an exact, fictional etherion physics sits on top of the rigid bodies. The answers for the engine are in
[FINDINGS.md](FINDINGS.md).

Since round 3 it is **3D**: its own rigid-body solver (boxes and balls, turning freely), a three.js view (the game's
vendored copy), a free-flying eye and a hand that is a ray through the middle of the screen. Everything the player can
do is a plain function in `src/tools.js`, and the bars build with those same functions.

Since round 4 the page opens on the **First lab**: eight materials in a row, each met by each of the four elements,
one crank an element, with signs in the world and eight experiments on the scene card, one at a time. Each material
now has a character of its own (what it takes of each element, how long it holds it), in the shared rules file.

## Run it

```
node labs/contraptions/checks/bars.js       # the bars (about 50 s), also part of npm run check
node labs/contraptions/tools/build.js       # labs/contraptions/dist/index.html, one file that opens from disk
node labs/contraptions/tools/pad-check.js   # a pretend gamepad plays the built page; screenshots in labs/contraptions/out
node labs/contraptions/tools/matrix.js      # every material against every element, measured on the running sim
```

Or open `labs/contraptions/index.html` straight from the repository.

## Controls

| Pad | Keys and mouse | Does |
|---|---|---|
| LS, RS | W A S D, right-drag | move the eye, look |
| LT / RT | Shift / Space, wheel | down / up; holding a part, pull it in or push it out |
| A | click | grab or let go (let go over a chest stores the part); on a lamp, a switch or a chest, use it |
| X | F (1 to 6 choose the joint) | join what you hold, or point at, to what it touches: a part, the vessel or the land. Hold X for the joint strip |
| B | X (Delete unmakes) | cut the joint nearest the hand; held, unmake the part |
| Y | Tab | the part palette (shape, material, size, infused or plain); holding a part, change the axis it turns about |
| d-pad left / right | R, T, B | turn what you hold by 15° (B stands it square); empty-handed, choose the joint |
| d-pad up / down | arrow up / down | crank the winch or clamp nearest the hand, and every clamp ganged with it; at the wheel, every clamp aboard |
| RB / LB | C / Z | stretch / squeeze what you hold or point at (both together bend it); on the land, raise / dig |
| LB tap | E | use: light a lamp, take from a chest, wash a part with the pot in your hand |
| R3 | V | sing (reeds hum, hum pumps run) |
| L3 | G | take the vessel's wheel, or step off |
| View | P | stop time (build in peace, then start it) |
| Menu | Esc | scenes, actions, the controls and the five laws |

A rope or a wire takes two presses of join: one end, then the other. A crystal held against a part and stretched
infuses it. Backspace starts the scene again.

## Scenes

**First lab** (the opening scene). Lead, iron, copper, rock, glass, timber, felt and fired clay stand in a row. Four
lanes cross them, one an element, and pointing at any part of a lane and cranking turns that lane's eight clamps
together:

| Lane | Each part is | What you see |
|---|---|---|
| Mass | a 40 kg block on a balance against a plain twin | the balance tips: lead 40°, timber 36°, copper 25°, glass 18°, felt 14° |
| Space | a block in a clamp | it swells: felt ×1.98, timber ×1.64, lead ×1.15 |
| Time | a pendulum's bob | the swing quickens from 2.8 s: glass and fired clay to 1.3 s, lead to 2.3 s |
| Charge | a bar in a bend clamp | volts across its faces: copper 19.7 kV, iron 15.8, timber 3.0; the last bar has a lamp and a switch: the lamp glows while the bend changes, and with the switch opened first the stored charge goes in one flash when it closes |

A Hold row (reed, felt, timber, fired clay, each started at twice its size) shows how long each keeps an infusion. A
crystal bench and five plain blocks are there for infusing by hand. The scene card gives one experiment at a time and
the sim ticks it when it really happens.

The hand's grip is a force (since round 5): soft or thin parts answer it, stiff blocks need a clamp, and long thin
parts bend in it. The inspector says how far the hand reaches on the part you point at.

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

Also: the **Workshop** for free building (rows of parts in every material, a plinth of crystals, a Space cell in a
clamp, a Mass seesaw, a winch gantry, lamps, panes, lodestones, reeds, a chest, washes and a forge; at 1 g, 0.3 g, 4 g
and in a gale), **Crystal cell** and **Bench** (a ten-part rest contraption).

## How it works

- `../shared/etherion.js`: **the etherion rules shared by every lab**: elements, colours, which door each passes,
  what each shows, rates, handles, the conversion table, and what each material is to each element: `take` (how
  strongly a unit shows, 0 to 1; lead takes Mass at 1.25) and `hold` (how long an infusion stays). The law for all
  matter is factor = exp(k × take × units × strain). The vessel kits lab loads the same file.
- `src/data.js`: materials (with heat tables), joints, parts and this lab's etherion constants, all provisional.
- `src/physics.js`: rigid bodies in 3D by extended position-based dynamics (Müller et al. 2020), 12 substeps of a
  120 Hz step; boxes and balls, a heightfield land, weld, hinge, rope, wire and the two clamps, made and broken at
  runtime; contact patches, sleeping islands.
- `src/ether.js`: the ledger, faces and strain, tensioners and the mirror, the strain store that pays, crystals,
  conversion, diffusion, leaks, doors and what each element shows.
- `src/fields.js`: everything between parts: circuits (solved implicitly), lines and rails, the space slide, wind
  through lattices, acid and base, rhythm and pumps, light and panes, heat, and containers.
- `src/tools.js`: the player's hand: aim, grab, make, turn, join, cut, unmake, crank, grip, use, dig.
- `src/scenes.js`, `src/devices.js`: the vessel, the Workshop and the sixteen devices.
- `src/view.js`: the three.js view: materials, strain and bend you can see, auras, field beams, particles, scenery.
- `src/ui.js`, `index.html`: the page (input, sound, the HUD). It calls the same functions the bars call.
- `checks/bars.js`, `checks/devices.js`, `checks/round3.js`, `checks/round4.js`, `checks/round5.js`: the bars.

## Bars (151, all passing)

The round-1 bars (textbook physics, Time, joints, rest, Space growth, the crystal cell, determinism, cost); for each of
the sixteen devices, what it should do, measured against the law it uses, with the ledger exact at every step and no
unpaid energy rise; and round 3's: the 3D solver (stacks rest, a tumbling frame gains no energy, friction holds and
slides at the right slopes, the vessel holds on a hill and steers, overlapping parts come apart gently) and the hand
(make, weld, lift, cut, unmake, rope and crank, infuse by crystal, grip, build with time stopped); and round 4's: the
first lab's four lanes against the law (weights and sizes within 5%, balance angles within 4°, volts in proportion to
take), the switch and the lamp, ganged cranks, the experiments, and take and hold as rules; and round 5's: the
force-limited hand, weight billed from the ground, hold's half-lives and the washes, the jar and the Hold row.

`tools/pad-check.js` plays the built page with a pretend gamepad (12 checks) and loads all 23 scenes.

## Not in this round

The Time door (a washed part's fluidity), parts that break as well as joints, sliders, saving a build, and Terminal
gadgets (F6). Trees, grass and stones are looks only. Mechanics here are free ideas; nothing in this folder is canon.
