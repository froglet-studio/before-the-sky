# Before the Sky: the vision

Written 13 December 2026 from Garrett's direction of that day, for everyone building the game and above all for
Shombith, who is setting the foundations of Froglet's own engine. This file says **what the game is for and what it is
made of**. [`ENGINE.md`](ENGINE.md) says what the engine has to be able to do because of it, and in what order.
[`DESIGN.md`](DESIGN.md) is the record of the browser prototype that came before (54 rounds, December 2026).

Everything here is design: rules and mechanics, which are free ideas, not canon. Where a line touches the setting
(Tumult, the Terminal, the peoples), it points at the Froglet Atlas rather than retelling it, and nothing here makes
anything canon. Froglet's first rule is in [`../CLAUDE.md`](../CLAUDE.md).

Each statement is tagged by where it comes from:

- **G**: Garrett said it (13 December 2026 unless dated otherwise).
- **S**: an older Froglet source says it (named in place, listed at the end).
- **P**: proposed here to make the pieces fit. A proposal waits for a yes or no.

## 1. In one paragraph

Before the Sky is the action game on Tumult. You cross a real, living, deformable world in vessels the Terminal built,
and you get out of them. Out of the vessel you are a person with a body and powers of your own, a pet at your heel, and
a crystal in your hand. You solve the land by building contraptions out of what is around you, under a physics that is
exact and learnable, and you break its rules only with Terminal gadgets, which are magic items. Nobody mines, nobody
grinds, and nobody manages an inventory. **G** for every part; the wording is **P**.

**It is a planetside game, constrained to Tumult's land, air and sea** **G** (Garrett, 2026-12-13). Nothing in it
goes to space: the sky is the ceiling, which is what the title says. Space travel is Cosmic Shore's.

## 2. What changed on 13 December 2026

The handoff (12 December) said Before the Sky "stands alone" and should not lean on the HyperSea games for names or
identity. Garrett's direction a day later keeps the game standing on its own as a game, and makes it **share structure
with Cosmic Shore**:

| Shared with Cosmic Shore (G) | Different in Before the Sky (G) |
|---|---|
| The ways to play: Toybox, Arcade, Arena, Voyages and an app shell | Cosmic Shore moves far faster than light; Before the Sky is a more realistic world |
| The same four elements: Mass, Charge, Space and Time | The elements "will do very different things" on land |
| The same domains, with very similar if not the same factions, here with a planetside presence on an important planet | Every flora, fauna and person is a triple hybrid; people are a third human |
| Vessels with a kit of four abilities, and Cosmic Shore's visual cues for them | Vessels are land vessels, and there is a whole game outside them |

**P:** read the old rule as "no borrowed *identity*": the game keeps its own name, its own feel and its own heroes, and
borrows *structure* (modes, domains, elements, the four-slot kit) on purpose, because a player who knows one Froglet
game should already understand the shape of the next. That reading is in `HANDOFF.md` now.

## 3. The core ways to play

Same five places as Cosmic Shore, doing different things (**G**). What each could be on land is **P**, built from what
the prototype already has:

| Place | In Cosmic Shore (S) | In Before the Sky (P) | Seed in the prototype |
|---|---|---|---|
| **Toybox** | Freestyle, nothing scored; try hulls; it is also the menu's background | The land as a sandbox: drive any vessel, get out, build contraptions, try crystals and gadgets. The title screen is a live Toybox | The first drive, sky rings, crystal spires |
| **Arcade** | One vessel, scored; each card teaches one element with that hull | One vessel, one short scored mission that teaches one ability of its kit | Mission kinds (posts, salvage, hunt, boss), Survival, the daily |
| **Arena** | Squad against squad, several hulls; where the fleet is balanced against itself | Crews against crews on the land: races, holds, convoys | Rally against three rival rigs, convoy |
| **Voyages** | The culminating experience: a squad and an Ark sail out and home; what is aboard when you dock is yours | An expedition across Tumult, by vessel and on foot, taking jobs for factions, with havens between legs; what you bring home is yours | The 5-leg expedition, havens, the forked road, heat |
| **App shell** | Home, hangar, crew, profile, store | Home on Tumult: your people, your pets, your vessels, your standing with each domain, and the door to the other Tumult and HyperSea games | Goals, paints, mastery, the field guide |

Arcade and Arena never change a vessel's kit; a mode changes the world, the track and the AI only (Cosmic Shore's
LOCKED rule, `law:sovereign-kit` in the Atlas). **P:** keep that rule here from the first day.

## 4. Who you are

- **Triple hybrids.** Every flora, fauna and person on Tumult is a triple hybrid. A person is one third human and two
  other lineages. **G** (and **S**: Windrift's pilots are "human plus two other bloodlines").
- **Pets** are triple hybrids with no human: three non-human lineages. They follow the player and have their own
  physical and ethereal abilities, from the same system as people. **G** (Windrift already has them: `docs/reference/PETS.md` there.)
- **Abilities are biological.** The spell system is the one Windrift plays: each trait a lineage gives is a card with a
  **Physical** face (the body: hits harder as you train it) and an **Ethereal** face (spends an etherion to do what a
  body cannot). **G** for the system, **S** for the detail.
- **You draft your abilities**, and have a set of basics available to everyone, "by the same rules as Windrift" **G**.
  Windrift's draft today: pick one of four, six times, across your three lineage pools **S**.
- **One character, many games.** A character can be carried between Windrift and Before the Sky **G**. Cosmic Shore
  already takes pilots made in Windrift into its crew **S**, so this is the same link with a third game on it.
- **In the vessel, the vessel's kit. Out of it, your own.** When a player gets out of a vehicle, their physical and
  ethereal abilities become available **G**. **P:** inside, the body's abilities are asleep and the vessel's four are
  awake, so the two kits never stack and a player always reads one kit of four at a time.

## 5. Three kinds of power, kept apart on purpose

Garrett's bimodal rule says each thing is either exact science or strikingly aphysical, never near-perfect. Before the
Sky's systems fall cleanly on the two sides (**G** for the systems, **P** for laying them out this way):

| Power | Side | Rules it obeys | Fuel |
|---|---|---|---|
| **Contraptions** | Exact | Rigid bodies, joints, friction, buoyancy, material strength, gravity that changes with where you are on Tumult | Nothing but work: you push, you build |
| **Raw etherion** | Exact (a fictional physics, but exact and learnable) | Etherion physics (the Atlas's laws): crystals and energized matter, stimulus and response | The crystal itself, and the work you put into it |
| **Biology** | Exact (black box, strict limits) | Windrift's two-faced traits; the body is the circuit | Etherions for an Ethereal face; nothing for a Physical one |
| **Terminal gadgets and vessels** | Strikingly aphysical | "They do not follow the same rules as the contraption physics" **G**. They are magic items | Etherion crystals: they "take in" crystals **G** |

### 5.1 Contraptions

The core system is **crafting contraptions**, with mechanics like Zelda's (attach, lift, rotate, join things in the
world) but with Froglet's own **etherion physics** as a second layer under the rigid-body one **G**. An older Notion
page for a Tumult video game (2025) already put "deformable environments" and "material strength and forces are a big
mechanic" among the ideas not to change **S**.

**P**, how the layers meet:

1. The world is made of **materials** (rock, soil, timber, metal, water, flesh, crystal). Each has real density,
   strength and friction.
2. A contraption is **things joined**: parts from the world, held by joints (fixed, hinged, sliding, roped). No recipe
   makes it; the joints and the parts do.
3. **Etherion is what makes a contraption more than a cart.** Matter near a stimulated crystal becomes energized and
   changes one property (heavier or lighter, charged, larger or smaller, faster or slower). A bent beam of energized
   timber is a spring, a battery or a lift. The Atlas's worked examples (tensegrity airships, bent-frame windbreaks,
   strain batteries, heavy-coats, slow-glass clocks) are exactly the kind of contraption the game is for.

### 5.2 Raw etherion in the hand

"A player walking with an etherion crystal may do some basic things related to that element" **G**, and raw etherion
"can be used to do some fundamentally interesting things working on the same contraption physics" **G**. **P:** what
a crystal in hand does is always a *physical* act on the world around the player, never a spell from nowhere. A Mass
crystal makes what you touch heavier or lighter; a Space crystal makes it larger or smaller; a Charge crystal lets
what you touch hold or throw charge; a Time crystal makes what you touch run faster or slower. Put the crystal *in* a
contraption and the contraption does it for you.

### 5.3 Terminal gadgets

Terminal technology is "like magic items": it does not follow the contraption physics and runs on etherion crystals
**G**. Vessels are the first example. **P:** a gadget is a sealed effect with a fixed, readable cost in crystals, made
by a mind a hundred thousand years ahead, so it is allowed to look and act like nothing else in the world. That makes
gadgets the "strikingly aphysical" half of the game and keeps the physics honest: the moment something cannot be
explained by the contraption rules, it should be obvious it is a Terminal thing.

## 6. Vessels

- **A large variety of vessels**, each with **its own kit** **G**.
- **Built by the Terminal**, which the setting places about a hundred thousand years in the future **G**; see the Atlas
  for who the Terminal is. They use **Cosmic Shore's visual cues** to look far cooler than the prototype's carts **G**.
- **A kit of four abilities, one per element** **G**:

| Element | What it does on land (G) | In the prototype today | Needs |
|---|---|---|---|
| **Mass** | Adds material to the landscape: a ramp, some liquid, or the terrain itself deformed into a ramp | Upheaval raises a ramp; Quake throws foes | Liquids, and material that stays |
| **Time** | Enhances the vessel's own maneuvering | Still freezes foes; Rewind returns you | Still has to become a manoeuvre; Rewind already is one |
| **Space** | Subtracts material from the environment (in Cosmic Shore Space also reduces an enemy's mass) | Fold jumps you 30 m ahead; Blink Strike rams | A rework: digging, cutting and removing |
| **Charge** | Attacks other vehicles and lifeforms | Arc, Overload | Fits |

**P:** the prototype's casts were chosen before this kit existed, so two of the four (Time's Still and Space's Fold)
need to be rethought, and the engine has to be able to *take material away*, not only pile it up (see `ENGINE.md`).

**P**, kits that would make each vessel distinct inside the four slots: a digger whose Space bores tunnels and a
skimmer whose Space cuts a channel for water; a hauler whose Mass lays bridges and a rig whose Mass pours mud behind
it; a racer whose Time drifts and a crawler whose Time locks its wheels to a wall. The slot says what kind of thing an
ability does; the vessel says how.

## 7. No inventory, no grind

"A system that requires near zero inventory management, is not built around grinding, or typical crafting and mining
monotony" **G**. **P**, the rules that would hold it:

1. **The world is the inventory.** Contraption parts are never stored. You build from what is here, and what you build
   stays here (or rides with you, as a contraption).
2. **What you carry, you can see.** A crystal in hand, a few gadgets on the body, a pet at your heel. A small fixed
   number of slots, no stacks, no weight to manage.
3. **No recipes.** A contraption is joints and parts, not a list of ingredients. Two players build the same thing two
   ways.
4. **No mining loop.** Crystals are found as features of the land (spires, pods, deposits that the land itself grows)
   and are spent, not hoarded. Nothing is worth doing a thousand times.
5. **Progress is knowledge and people.** You get stronger by learning what the physics does, drafting abilities and
   meeting pets and vessels, not by piling up materials.

The prototype already leans this way (shards are spent at the next haven, cards and crystals are run-scoped), and
Windrift's rule that "it is all inventory" for pets and vehicles **S** is the opposite pull worth discussing (section 9).

## 8. The world: more realistic than space

Cosmic Shore is faster than light; Before the Sky is "a more realistic world" **G**, played on Tumult's land, in its
air and on its sea, never above it **G**. The Atlas's Tumult world model
**S** gives the numbers that make it real, and the ones a physics engine feels:

- **Gravity changes with latitude**, from about 10 g at the poles to 0.1 g at the rim; about 1 g near latitude 22.
- **A one-hour day**: night comes every half hour.
- **High winds everywhere**, with windbreaks.
- **Deformable, living land** (the prototype's storms, quakes and spires are a start).

One physics covers both games (Law VI, the Tide, Garrett 2026-12-19): an etherion-stretched body carries its own,
faster light, and every etherion effect runs forward in one shared time. On Tumult's ground the stretch is 1, so
physics is exact ordinary relativity; faster than light belongs only to expanded travellers in the open sea, above
this game's sky.

**P:** a vessel or contraption that works at 1 g should behave differently at 0.3 g and at 4 g, by the same equations.
That alone gives the game regions that play differently without a single new rule.

## 9. Where the new direction meets older decisions

Garrett answered all of these on 2026-12-13 ("this all looks good. we will refine the etherion physics as we use it.
do what feels right and consistent for now"). Each is also a finding in the Froglet Atlas.

1. **"Stands alone" and shared structure. Decided.** The game keeps its own identity (name, feel, heroes) and shares
   Cosmic Shore's structure (places, elements, domains, factions, vessel cues), as section 2 says.
2. **Space on land subtracts. Decided.** In Cosmic Shore, Space is reach (further, wider, longer range) and is also
   tied to the player's ability to reduce an enemy's mass. Subtracting material on land is that same meaning, so all
   four elements agree with Cosmic Shore: Mass is substance, Time is tempo, Charge is the strike, and Space is reach
   and taking matter away.
3. **Which etherion physics. Provisional, to be refined in use.** Notion's Codex v4 (April 2026) has heat lock an
   energized state and keeps cells like inertial memory and microstate shift; the Atlas's Etherion Laws (November
   2026) drop those and have heat shake infusions loose. Before the Sky builds on **the five laws** (Ledger, Stretch
   and squeeze, Downhill, Lines, Doors), which are smaller and checkable, and keeps the Codex's wilder cells (luck,
   temporal drift, inertial memory) as **Terminal-gadget effects**, where breaking the physics is the point. Expect
   the laws to change as contraptions are built and played; the engine keeps them as data and bars (ENGINE F5), so a
   change is a tuning pass, not a rewrite. **Law VI, the Tide, was added on 2026-12-19 (Garrett):** the world keeps
   one now, so Time energization changes a rate and never a direction, and no gadget reaches an earlier tick (ENGINE
   F5, F6; the Atlas's `Docs/Lore/HyperSea/THE_TIDE.md`).
4. **Terminal gadgets and the Ledger. Decided.** Gadgets ignore the contraption rules but always pay in crystals, so
   the one law they keep is that nothing is free.
5. **Inventory. Decided.** A pet or a vessel is a companion you have, not an item you carry.
6. **Who owns a character that moves between games. Direction set.** One place has to be the truth: Froglet's shared
   account, with each game reading and writing through it (ENGINE F8). How Windrift moves to it is Shombith's call.

## 10. Sources

- Garrett's direction, project thread "Write the vision and roadmap docs for the engine foundations", 2026-12-13.
- The Froglet Atlas lives in `froglet-studio/froglet-tools` (`atlas/`, private), and reads this game through its
  `games.yaml`. The canon and lore it draws are kept in the Cosmic Shore repository for now: `Docs/Lore/HyperSea/`
  (the Tumult World Model and the Etherion Laws, both from the claude.ai project "Galactic maps hypersea explorer",
  November 2026), `Docs/Lore/world.yaml`, and the canon laws and findings in `Docs/Canon/` (element grammar, sovereign
  kit, three domains, the HUD promise; Before the Sky's own page is `Docs/BeforeTheSky/README.md`).
- Cosmic Shore's loop model (`Docs/LoopAtlas/model/loops/`): Toybox, Arcade, Arena, Voyages.
- Windrift (`froglet-studio/Windrift`): `README.md`, `docs/reference/PETS.md`, `docs/reference/OVERVIEW.md`.
- Notion: Tumult Video Game (core ideas, 2025-11), Etherion Codex v4 (2026-04), The Etherion Magic System (2026-07),
  Environmental Features (2026-06).
