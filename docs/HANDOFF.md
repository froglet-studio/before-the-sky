# Before the Sky: handoff

Written 12 December 2026, when the game moved to its own project. Read this first, then `README.md` and `docs/DESIGN.md`.

**Since 13 December 2026** the game's direction is in [`VISION.md`](VISION.md) (vessels from the Terminal with a four-ability kit, life on foot, contraptions on etherion physics, near-zero inventory, characters shared with Windrift) and what Froglet's own engine needs for it is in [`ENGINE.md`](ENGINE.md). Those two outrank this file where they differ.

**Koto Engine** (Froglet's own engine for the game, C# on .NET 10) is being built in `engine/` and `game/`, starting with milestone M0 on 13 December 2026. Its rules and docs are in [`koto/`](koto/ARCHITECTURE.md). Since M1 the prototype's sim also runs in C# (`game/scripts/Sim`), bit-exact with the JS below, which is unchanged and writes the golden traces the port is checked against. Since M2 there is an editor, `KotoEditor.exe` (`engine/editor/KotoEditor`), with an MCP server Claude drives it through and a Claude panel. M3's first slice adds the renderer (`engine/src/Koto.Render`: render graph, clustered lights, PBR, sun shadows, sky, fog, bloom, AgX, glTF), reachable from the editor as the `view.render` tool. Since M5 the editor has play mode (Ctrl+P), script hot reload, and builds: `KotoEditor --build` makes one NativeAOT `Game.exe` plus `data.kpak` that run with no .NET installed. M6's first slice adds networking (`engine/src/Koto.Net`: an authoritative server, prediction, lag compensation, a 64 m interest grid, land that syncs as edit commands checked by hash, a world store) and a bot load test, `KotoNetSandbox`. Multiplayer is player-hosted, the Cosmic Shore way: the editor's Network panel (or `net.session_start`) hosts with AI seats and up to three local copies, and people join through `KotoRelay` by room code.

**The toybox** (24 December 2026) is the contraption system to play: `game/scenes/toybox.kscene`. Open it in the editor and press Play, or run `Game.exe --scene scenes/toybox.kscene`. It has 18 things to ride, 13 that throw, 20 marvels, loose parts to build with, things to smash and ten dares. Pick up (A), stick on (X), wire (LB), copy (RB), sit in a seat (R3), open the shelves (Y), slow time (L3), undo (Back). What the physics gained for it is in [koto/PHYSICS.md](koto/PHYSICS.md). Next: saving a build to disk, and Garrett's verdict on a pad.

**The contraptions yard** (14 December 2026) is the first place to play the energy-field layer and material strength in Koto: `game/scenes/yard.kscene`. Open it in the editor and press Play, or run `Game.exe --scene scenes/yard.kscene`. Four lamps hold one channel each (weight, size, clock, charge). Pick one (d-pad left and right, or V and X), turn it (stick, or A and D), wind its clamp to stretch or squeeze (triggers, or W and S; B or 3 lets it rest), open its line (A or Space) and narrow it to a channel (RB or Shift). X or E shoves whatever lies along the lamp, Y or 1 sets a crate on the steel shelf (wood, then steel), d-pad up or F sets one on the glass shelf, Start or Enter rebuilds the yard. The code is `game/scripts/Play/Yard.cs` and `YardView.cs`, its bars `game/tests/BeforeTheSky.Tests/YardBars.cs`, and the physics under it is described in [`koto/PHYSICS.md`](koto/PHYSICS.md).

**The vessel kits and the living land** (15 December 2026) are the two browser labs ported into Koto, so every lab opens from a Koto build like the overland and the yard. `game/scenes/vessels.kscene` is the vessel kits: four vessels (Hauler, Racer, Strider, Runner) with four abilities each on X, Y, B and LB (or 2, 1, 3, 4), per-cell element fields that fade, hold under Time and react with each other, rigs and spires to try them on, and a sovereign kit whose tanks refill. A or Space swaps vessel, d-pad down or G frees the kit, Back or R rights the craft, Start or Enter gives a new seed. `game/scenes/land.kscene` is the living land: layered columns you dig and pile (Y or 1 ramp, LB or 4 fill, RB or Shift pours water, B or 3 trench, X or 2 bores a tunnel you can drive through), an exact material ledger with a hold, shallow water, foes, and gravity that falls from 10 g to 0.1 g across the map (d-pad left and right, or V and X, jump 16 m along it). Run them with `Game.exe --scene scenes/vessels.kscene` or `scenes/land.kscene`, or from the Hub's Try a build list. The code is `game/scripts/Labs/` (pure sim, no runtime or JSON) and `game/scripts/Play/Vessels*.cs` and `Ground*.cs`; bars in `VesselBars.cs` and `GroundBars.cs`. The browser labs in `labs/vessel-kits` and `labs/living-land` stay as sketchpads.

**Playing together, and an AI-first editor** (15 December 2026, Shombith). The overland game now runs on the netcode:
one mission with a rider per player, foes going for the nearest rider, land casts reaching every copy exactly, the
next mission reaching everyone, and AI riders on the sim's own autopilot. In the editor, open `scenes/overland.kscene`
and press Together in the menu bar, beside Play: you, a bot copy and two AI riders on one map
(`koto/TEST-LOOP.md` section 4). The editor itself is AI first: Claude, the game, the scene and the log by default,
the hand-editing panels behind Developer options, and several sessions at once, each on its own scene with its own
Claude, history and play (`koto/TOOLS.md`, sessions). Code: `game/scripts/Net/`, `game/scripts/Sim/Together.cs`,
`engine/src/Koto.Editor/Model/Workspace.cs`; bars `TogetherBars.cs`, `SessionBars.cs` and `NetBars.cs`.

## What it is

Before the Sky is Froglet's action game set on Tumult, the planet. It's the counterpart to Windrift, the turn-based game set there. The two Tumult games tell a pilot's life before they go to space: story, growth, adventure. Before the Sky has to stand on its own as a game.

You drive a land-craft across living, deformable country. The goal is to light signal posts before nightfall. Every sixth second a drum beat falls, and whatever the foes have marked comes down: be out of the mark, or in the air. Dice rolled on each beat pay for a boost and four element casts, which have combos and Overdrives. It's controller-first (Garrett plays with a gamepad), and every cast is a pad button.

It was prototyped as "Tumult: Overland" in an 8-hour design push on 11 December 2026, in 54 rounds. Each round is recorded in `docs/DESIGN.md`, including what was dropped. Its predecessor was the Landfall prototype (`prototypes/landfall` in froglet-studio/TumultTTG, draft PR #203). Landfall's ray-marched land was dropped for cost.

## Content

- **Vehicles:** 5, each with guns and a move (Hop, Stomp, Dash, Bound, Glide). One is the Kitewing.
- **Bosses:** 4, picked by seed: the Maw, the Stormcrown, the Coil and the Warlord. At half health they turn furious, and each opens with a one-line tell.
- **Mission kinds:** posts, salvage, hunt and boss.
- **Modes:** a 5-leg expedition with havens between legs (cards, a shards shop, a road event), a forked road, heat 0–5, convoy, Survival, Rally against 3 rival rigs, and a daily.
- **Enemies:** elite affixes and Marauder rigs.
- **The land itself:** storms, quakes, crystal spires, ember pods, sky rings, weapon crates.
- **Progression:** goals and paints, mastery, and a field guide.

## Pad

| Control | Action |
|---|---|
| RT / LT | drive / brake |
| LS | steer, and pitch in the air |
| RS | look around |
| A | hop |
| RB | boost |
| Y / X / B / LB | Upheaval / Arc / Fold / Still |
| R3 or d-pad up | Overdrive |
| L3 | focus |

Keyboard and touch also work.

## Run and check

```
npm install                  # three.js r158 is vendored; this installs playwright-core for the page checks
npm run build                # dist/index.html + dist/assets/ (~8.5 MB); dist/artifact.html is the claude.ai page body
npm run dev                  # http://localhost:5180
npm run check                # every bar (node checks/all.js, ~6 min)
node checks/play.js 3 20 echo     # the autopilot plays 20 tier 3 missions as Echo
node tools/shot.js out            # headless screenshots, fails on any console error
node tools/pad-check.js           # a fake gamepad drives the page
```

**Rules of the code.**
- Plain scripts on a global `TO`, with no bundler.
- The sim in `src/sim` is deterministic: a fixed 120 Hz step, seeded, with no `Math.random`. It never touches the DOM.
- `src/view` draws with three.js. `src/ui` handles input, sound, the HUD, menus and the loop.

**Bars** (all 54 passed at the last full check, round 52):
- Physics calibrated per vehicle.
- One sim step under 0.5 ms.
- Tier 1 won at least 80% of the time; tier 3 between 30% and 85%.
- Expedition win rate between 20% and 85% for every pilot.
- Heat 3 at least 10%, and at least 15 points under heat 0.
- Shards at a haven between 10 and 60.
- Every vehicle fair.
- Survival median wave between 4 and 30.
- The hard road at least 15%, and no easier than the usual road.
- Convoy tier 2 between 40% and 95%.
- Rally: tier 1 at least 80%, tier 3 between 25% and 85%.

**Watch:** the shard bar sits near 60, and the Bulwark is near 85%. Most content changes push one of them. Don't run two checks into the same output file.

## State

- It's playable and passes every bar, but it **hasn't had a real human playtest**. The autopilot measures difficulty, so expect tuning after people play it.
- Craft and foes are built from simple solids; there are no real models yet.
- Saves, records, goals and settings are in `localStorage` under `overland_*` keys. The keys kept their prototype names so testers' progress carries over.
- Art and audio are Froglet's own (Cosmic Shore and Tumult paintings, music and effects), with OFL fonts and MIT three.js. Sources are in `assets/README.md`.
- No backend and no online play.
- There's a private claude.ai playtest page (https://claude.ai/artifact/NWXpMRMP6dLNSFDETB9GbL), last published before the rename. Republish it from `dist/artifact.html` to show the new name.

## Next ideas (from the last round)

1. A human playtest, especially with a gamepad, then tune difficulty from it.
2. The Warlord's plough glancing off guns and rams.
3. Real vehicle models.
4. First backend features, if wanted: leaderboards for the daily and Rally, cloud saves, the shared Froglet account.

## Rules that carry over

- **Repos:** code is MIT; the repo is publicly readable, and only the team writes. Fan works are welcome. The Hypersea and Tumult canon (story, lore, characters, names) is Froglet's and reserved. No open content license goes on lore.
- **Design rule (Garrett):** be bimodal at every level. Each thing is either exact science (physics, biology, celestial mechanics) or strikingly aphysical. Never near-perfect, which falls into the uncanny valley.
- Before the Sky stands on its own as a game, with its own name, feel and heroes. Since 13 December 2026 it **shares structure** with Cosmic Shore on purpose (Garrett): the same places to play (Toybox, Arcade, Arena, Voyages, app shell), the same elements, the same domains and similar factions, and Cosmic Shore's visual cues for vessels. See `VISION.md` section 2.
- **Hosting:** backend and website work belong to Shombith. The intended path is a static copy of `dist/` into froglet.games, or R2 for the media.
