# Lab 1: contraptions and etherion

The first of the fundamentals labs (`/mnt/project-files/labs/LABS.md` in the project; ENGINE.md F4 and F5). It asks
whether contraptions can be built at runtime from parts joined to each other, to the land and to the vessel, and how
an exact, fictional etherion physics sits on top of the rigid bodies. The answers for the engine are in
[FINDINGS.md](FINDINGS.md).

Since round 3 it is **3D**: its own rigid-body solver (boxes and balls, turning freely), a three.js view (the game's
vendored copy), a free-flying eye and a hand that is a ray through the middle of the screen. Everything the player can
do is a plain function in `src/tools.js`, and the bars build with those same functions.

## Run it

```
node labs/contraptions/checks/bars.js       # the bars (about 50 s), also part of npm run check
node labs/contraptions/tools/build.js       # labs/contraptions/dist/index.html, one file that opens from disk
node labs/contraptions/tools/pad-check.js   # a pretend gamepad plays the built page; screenshots in labs/contraptions/out
```

Or open `labs/contraptions/index.html` straight from the repository.

## Controls

| Pad | Keys and mouse | Does |
|---|---|---|
| LS, RS | W A S D, right-drag | move the eye, look |
| LT / RT | Shift / Space, wheel | down / up; holding a part, pull it in or push it out |
| A | click | grab or let go (let go over a chest stores the part); on a lamp or a chest, use it |
| X | F (1 to 6 choose the joint) | join what you hold, or point at, to what it touches: a part, the vessel or the land. Hold X for the joint strip |
| B | X (Delete unmakes) | cut the joint nearest the hand; held, unmake the part |
| Y | Tab | the part palette (shape, material, size, infused or plain); holding a part, change the axis it turns about |
| d-pad left / right | R, T, B | turn what you hold by 15° (B stands it square); empty-handed, choose the joint |
| d-pad up / down | arrow up / down | crank the winch or clamp nearest the hand; at the wheel, every clamp aboard |
| RB / LB | C / Z | stretch / squeeze what you hold or point at (both together bend it); on the land, raise / dig |
| LB tap | E | use: light a lamp, take from a chest, wash a part with the pot in your hand |
| R3 | V | sing (reeds hum, hum pumps run) |
| L3 | G | take the vessel's wheel, or step off |
| View | P | stop time (build in peace, then start it) |
| Menu | Esc | scenes, actions, the controls and the five laws |

A rope or a wire takes two presses of join: one end, then the other. A crystal held against a part and stretched
infuses it. Backspace starts the scene again.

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

Also: the **Workshop** for free building (rows of parts in every material, a plinth of crystals, a Space cell in a
clamp, a Mass seesaw, a winch gantry, lamps, panes, lodestones, reeds, a chest, washes and a forge; at 1 g, 0.3 g, 4 g
and in a gale), **Crystal cell** and **Bench** (a ten-part rest contraption).

## How it works

- `../shared/etherion.js`: **the etherion rules shared by every lab**: elements, colours, which door each passes,
  what each shows, rates, handles and the conversion table. The vessel kits lab loads the same file.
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
- `checks/bars.js`, `checks/devices.js`, `checks/round3.js`: the bars.

## Bars (120, all passing)

The round-1 bars (textbook physics, Time, joints, rest, Space growth, the crystal cell, determinism, cost); for each of
the sixteen devices, what it should do, measured against the law it uses, with the ledger exact at every step and no
unpaid energy rise; and round 3's: the 3D solver (stacks rest, a tumbling frame gains no energy, friction holds and
slides at the right slopes, the vessel holds on a hill and steers, overlapping parts come apart gently) and the hand
(make, weld, lift, cut, unmake, rope and crank, infuse by crystal, grip, build with time stopped).

`tools/pad-check.js` plays the built page with a pretend gamepad (10 checks) and loads all 22 scenes.

## Not in this round

The Time door (a washed part's fluidity), parts that break as well as joints, sliders, saving a build, and Terminal
gadgets (F6). Trees, grass and stones are looks only. Mechanics here are free ideas; nothing in this folder is canon.
