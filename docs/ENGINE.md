# Before the Sky: engine foundations and roadmap

Written 13 December 2026 for Shombith, who is setting the foundations of Froglet's own engine. Read
[`VISION.md`](VISION.md) first: it says what the game is. This file says what the engine has to be able to grow into
because of that, which choices are hard to undo, and an order to build in.

It does not choose a language, a renderer or a physics library. Those are Shombith's calls. It says what any choice has
to make possible, and what the browser prototype in this repository already proved.

## 1. What the prototype already proved (keep these)

The prototype (`src/`, 54 rounds of design in `DESIGN.md`) is small, but four of its habits are the right foundations:

1. **A deterministic sim.** Fixed 120 Hz step, seeded, no unseeded randomness, never touches the screen. The same seed
   and inputs give the same state hash after 60 s (a bar). This is what makes replays, the daily, an autopilot and
   later lockstep or rollback networking possible. **Make it the first law of the engine.**
2. **The sim and the view are separate.** `src/sim` knows nothing of `src/view` or `src/ui`. The engine should keep
   that line, so the same sim runs headless in tests, on a server and behind any renderer.
3. **Bars before building.** Every system has a measurable floor (free fall within 1% of g t²/2, energy never rises
   with the engine off, one step under 0.5 ms with 24 foes, win rates in a band). `npm run check` runs all 54. Carry
   the idea and the physics bars over as the engine's first test suite.
4. **An autopilot that plays.** `checks/play.js` plays hundreds of missions headless to measure difficulty. A
   contraption game needs this even more, because players will find what designers did not.

What did not carry: the ray-marched land of Landfall (too expensive per frame), and a heightfield alone (it cannot be
dug under; see F3).

## 2. The fundamentals

Each fundamental says what the engine must do, why (the vision section it serves), and what is hard to change later.

### F1. One deterministic simulation

- Fixed step, integer or carefully controlled float maths, seeded random streams split by purpose (the prototype and
  Windrift both do this: a new stream for a new system leaves the old ones' draws unchanged).
- A state hash every N steps, checked in tests.
- **Hard to change later:** almost everything. If the sim is not deterministic from day one, it never will be.

### F2. A world with real units and a gravity field

- SI units everywhere. Gravity is **a field that depends on where you are**, not a constant: Tumult runs from about
  10 g at the poles to 0.1 g at the rim (Atlas, Tumult World Model). Vessels, contraptions, jumps, water and creatures
  all read the same field. (VISION 8.)
- A **wind field** (high winds everywhere, with windbreaks), and a **day clock** (a one-hour day).
- **Land, air and sea, and nothing above.** The game is constrained to Tumult's surface, its air and its sea (Garrett,
  2026-12-13): water and flight are first-class from the start, and there is no orbit or space layer to build.
- **Hard to change later:** any code that assumes `g = 9.81` downward.

### F3. Land you can add to and take from

The vessel kit needs both directions (VISION 6): **Mass adds** material (a ramp, a liquid, terrain raised into a ramp)
and **Space subtracts** it (cut, dig, remove). Contraptions need materials with strength (VISION 5.1).

- **Material, not just height.** Each piece of land knows what it is made of (rock, soil, sand, timber, ice, crystal),
  with density, strength and friction. The prototype's land is a heightfield with "scars" clamped so no pit is too deep
  to drive out of; that clamp is a design rule worth keeping, but a heightfield cannot hold a tunnel, an overhang or a
  bridge of earth.
- **Liquids.** Mass can lay "some liquid". A shallow-water model on top of the land is cheap, exact enough to be the
  rigorous kind of fidelity, and gives floods, channels and mud.
- **Edits persist and are cheap.** Every ability edits the land, many times a minute, in multiplayer. Edits must be
  local (re-mesh and re-collide only what changed), deterministic and small enough to send over a network.
- **The physics reads the same land the renderer draws.** Landfall's lesson.
- **The decision to make early:** a layered heightfield (height plus material layers, with a few "voids" for tunnels),
  or a volume (voxels or signed-distance chunks) with a mesher. The first is cheaper and enough if digging stays near
  the surface; the second is what true subtraction wants. Prototype both against one bar: a Space ability digs a 10 m
  trench and a Mass ability fills it, 20 times a minute with 24 foes, under the step budget.

### F4. Rigid bodies and joints (contraptions)

- Rigid bodies with **runtime joining**: fixed, hinge, slider, rope and motor joints made and broken while playing,
  between any two bodies, including pieces of the land and the player's vessel. (VISION 5.1.)
- **Material strength:** joints and bodies break under load. "Material strength and forces are a big mechanic" (Notion,
  2025).
- Stability under large mass ratios (a pebble jammed against a vessel), buoyancy (water from F3) and wind drag (F2).
- **Bars** carried from the prototype: free fall, rest sag, brake hold on a slope, no free energy. Add: a ten-part
  contraption at rest stays at rest for 60 s; a joint rated for 1 t holds 0.99 t and breaks at 1.01 t.
- **Hard to change later:** whether joints can include the vessel and the land. If they cannot, Zelda-style building
  is a separate toy, not the core.

### F5. The etherion layer

Under the rigid-body physics, a second, exact, fictional physics (VISION 5.1, 5.2). The Atlas's Etherion Laws are the
rules Before the Sky builds on, **provisionally** (Garrett, 2026-12-13: "we will refine the etherion physics as we
use it"; VISION 9.3). Keep every law and rate as data behind a bar, so refining them is tuning, not a rewrite. In engine
terms:

- **Energization is state on a body.** Each body (or piece of material) carries how energized it is in each of the four
  elements, M C S T, and that state leaks back toward zero over time (every infusion leaks).
- **Crystals are sources.** A stimulated crystal energizes matter near it, along field lines.
- **Stimuli in, property changes out.** Stretch and squeeze (strain from the joints of F4), electric and magnetic
  fields, heat, acid and base. The responses change real physical properties:
  - Mass: the body's mass (and so its weight in the gravity field of F2).
  - Charge: its charge (forces between charged bodies, arcs).
  - Space: **its size**. Collision shapes, inertia and joint anchors scale at runtime.
  - Time: **its clock rate**. The body moves, ages and acts faster or slower than its neighbours.
- **One clock (Law VI, the Tide; Garrett, 2026-12-19).** The world has one now: the sim's global tick. A body's Time
  energization is a rate against that tick, never a clock of its own, so it runs faster or slower and never backward,
  and no effect writes into an earlier tick. Lines may act within a tick (instantly, as far as the sim can tell):
  that is causal precisely because every body shares the one tick. On Tumult's ground the stretch is 1, so the game
  needs no relativity code. `Body.ClockRate` (a share of each substep, floored above 0 by `EnergyLayer.LeastLog`)
  already obeys this; keep it so. Source: the Atlas's `Docs/Lore/HyperSea/THE_TIDE.md` and `ETHERION_LAWS.md`.
- **A ledger.** Nothing is made or destroyed, only moved; every effect is paid for. Make it a bar: the sum of etherion
  across the world changes only by what crystals and leaks account for.
- **Hard to change later:** runtime size change and per-body clock rate. Most off-the-shelf physics engines assume
  neither. Decide early whether Time is true per-body sub-stepping or a scale on the forces and velocities a body
  feels; both are defensible, and the bars should pin whichever is chosen.

### F6. Terminal gadgets: a door out of the physics

Gadgets and vessels are magic items that do not follow the contraption rules (VISION 5.3).

- One **effect API** through which every aphysical thing happens (teleport, hold a body still, rewind a body, create a
  field from nothing). The physics never special-cases a gadget; the gadget asks the effect API, which writes the sim
  state directly and records that it did.
- Every effect has a **cost in crystals** and is **logged**, so bars like "no free energy" can exclude exactly the
  gadget effects and still catch real bugs.
- **A rewind restores one body, never the world.** `Effects.Rewind` puts a tracked body back to an earlier state and
  pays for it; the world's tick keeps going and nothing is sent to an earlier tick. Gadgets break the contraption
  rules, never the one clock (Law VI; the Atlas's `finding:gadget-rewind-vs-tide`). The same holds for the netcode's
  lag compensation, which judges a hit against recorded history and changes no past tick.
- **Hard to change later:** letting gadget code reach into physics internals. Keep the door narrow.

### F7. Actors: people, pets, creatures, vessels

One actor model for every living thing (VISION 4):

- **Three lineages** per actor. People: human plus two. Pets and wild fauna: three non-human. Flora too.
- **Traits as two-faced abilities**, the Windrift way: each trait has a Physical face (grows with P) and an Ethereal
  face (costs an etherion, grows with E, must be awakened). Use **Windrift's card data and verb recipes** as the source,
  so a trait means the same thing in both games. Windrift's engine (`froglet-studio/Windrift`, `src/data/`,
  `src/engine/`) is the reference implementation.
- **A draft** for abilities, plus **basics** everyone has (Windrift's rules).
- **Mount and dismount** as a first-class state: in a vessel the vessel's four abilities are live and the body's
  abilities are asleep; out of it, the reverse. A pet on its person's spot rides along (Windrift's rule).
- **Vessels** are actors with a **four-slot kit** (Mass, Time, Space, Charge), fuelled by crystals, defined only on the
  vessel (no mode or pilot rewrites a kit; Cosmic Shore's `law:sovereign-kit`). Show the four in Cosmic Shore's order on
  the HUD (Charge, Mass, Space, Time) unless Garrett says otherwise.
- **AI** reads only what an actor could see (Cosmic Shore's `law:fundamentals-decide`), so the autopilot and every foe
  are players of the same game.

### F8. One portable character

A character moves between Windrift and Before the Sky (VISION 4), and Windrift's pilots already reach Cosmic Shore's
crew.

- **A versioned character record**, game-neutral: id, name, three lineages, drafted traits with their P and E levels,
  awakened faces, pets, the painting or look. Windrift's made-pilot record (`T.madeFrom`, `docs/reference/PILOT_SHEET.md`
  there) is the starting shape.
- **One owner of the truth.** Today Windrift owns the pilots it makes and Cosmic Shore keeps a copy. With three games
  the truth belongs in Froglet's shared account (Shombith's backend), and each game reads and writes through it.
- **Translation, not conversion.** A trait is one id in every game; each game says how that id plays in its own time
  (a turn in Windrift, seconds in Before the Sky). Never fork a trait per game.
- **Hard to change later:** ids. Use Windrift's trait and lineage ids from the start.

### F9. Modes are shells over one sim

Toybox, Arcade, Arena, Voyages and the app shell (VISION 3) configure the **world, the track and the AI**, never an
actor's kit. A mode is data plus a small script around the same sim, so a new mode costs a file, not a fork. The
prototype's expedition, Rally, Survival, convoy and daily are already five modes of one sim.

### F10. Near-zero inventory, enforced by the data model

VISION 7 is easier to keep if the engine cannot express a bag:

- A person has a **small fixed set of carry slots** (a crystal in hand, a few gadgets), each holding one thing.
- Contraption parts are **world objects**, never items.
- Vessels and pets are **companions** the account has, not items.

### F11. Domains and factions, shared with Cosmic Shore

The same three domains (Jade, Ruby, Gold; Blue is no one) and the same or similar factions, with a planetside
presence (VISION 2). Use **Cosmic Shore's ids** (`FactionCatalog` there) so standing earned in one game can mean
something in another.

### F12. Measure everything headless

Every system gets bars, and the autopilot plays it headless. The prototype's `checks/` and Windrift's simulators are
the pattern: a change that moves a win rate out of its band fails before a person ever plays it.

## 3. Roadmap

Each phase ends when its bars pass. Earlier phases are the ones that are hard to change later.

| Phase | Builds | Exit bars |
|---|---|---|
| **0. Decide** | The land representation (F3); how Time works per body (F5); language and platform | Written down in this file |
| **1. Core sim and land** | F1, F2, F3; one vessel driving on land that can be added to and taken from; the prototype's physics bars ported | Determinism hash; free fall; rest sag; top speed; brake hold; no free energy; the dig-and-fill budget |
| **2. A vessel kit** | F7's four-slot kit on two very different vessels; crystals as fuel; Cosmic Shore-style looks | Each slot does its element's job on land (VISION 6); a Space ability can cut what a Mass ability built |
| **3. On foot** | Getting out; a person with basics and Physical faces; carrying a crystal; one pet that follows and rides | Mount and dismount in under a second; the pet never gets lost (an autopilot bar) |
| **4. Contraptions** | F4's joints with the land and the vessel; F5's etherion layer, Mass and Space first, then Charge, then Time | Contraption rest bar; joint break bar; the ledger bar; three worked contraptions from the Atlas built in play |
| **5. Gadgets and the draft** | F6's effect API; Ethereal faces; the draft and basics from Windrift's data; F8's character record read from Windrift | A Windrift pilot plays in Before the Sky with the same traits; gadget effects excluded from the energy bar and nothing else |
| **6. The places** | F9: Toybox and Arcade first (they teach), then Arena, then Voyages; the app shell; F11 domains and factions | The prototype's difficulty bars, re-set for each mode |
| **7. Together** | Online play on the deterministic sim; the shared account; leaderboards for the daily | Two clients hash-equal after 10 minutes of play |

## 4. Questions for Shombith

1. Does the engine own physics, or wrap a library that can do runtime scaling and per-body time (F5)?
2. Layered heightfield or volume for the land (F3)?
3. Where does the character record live, and how does Windrift move from owning its pilots to the shared account (F8)?
4. Is the first target a browser, desktop, or both? The prototype and Windrift are browser games; Cosmic Shore is Unity.

## 5. Where things are

- This repository: `src/sim` (the deterministic sim), `checks/` (the bars), `docs/DESIGN.md` (the prototype's record).
- Windrift: `src/data` (lineages, traits, pets), `src/engine` (rules, draft, verbs), `docs/reference/PETS.md`,
  `docs/reference/PILOT_SHEET.md`.
- The Froglet Atlas: `froglet-studio/froglet-tools` (`atlas/`; `games.yaml` lists this repository). It reads its canon
  and lore from Cosmic Shore for now: `Docs/Lore/HyperSea/` (Tumult World Model, Etherion Laws), `Docs/Canon/laws.yaml`,
  `Docs/Canon/findings.yaml` (where things disagree), `Docs/BeforeTheSky/README.md`, and Cosmic Shore's own
  `Docs/LoopAtlas/model/loops/` (the places).
