# Koto Engine: architecture

Koto is Froglet's engine for Before the Sky. It lives in this repository: the engine in `engine/`, the game on it in
`game/`. The full spec, with the reasons behind each choice, is the Koto Engine spec page (Shombith's, on claude.ai).
This file is the short version that every change has to respect. Read it before changing anything under `engine/` or
`game/`.

## The three rules

1. **The sim is deterministic and stands alone.** `Koto.Sim`, `Koto.Physics` and `Koto.Math` reference only the .NET
   base library (and each other, downward). They never touch a window, the GPU, the editor, the network or the file system. Fixed
   120 Hz step, seeded random streams split by purpose, no unseeded randomness, float maths in a fixed order with no
   fused multiply-add. Same build, same inputs, same state hash. *Bar:* `Koto.Sim.Tests/ArchitectureBars` and
   `Koto.Physics.Tests/ArchitectureBars` fail the build if any of them gains another reference.
2. **One runtime, three hosts.** The same runtime runs inside `KotoEditor.exe`, inside `Game.exe` and inside a headless
   server. The editor adds tools on top of it; it never forks it. Anything a game needs at run time belongs in the
   runtime, not in the editor.
3. **Every change is a command.** Every scene, prefab, asset or setting change goes through the command bus
   (`Koto.Commands`), whether it comes from a mouse click, a script or Claude. A command has a tool name
   (`area.verb`, such as `entity.set`), does and undoes, and is written to the journal. Its MCP tool has the same
   name and is added in the same change (see [TOOLS.md](TOOLS.md)).

And Froglet's first rule, above all three: no canon in this public repository (see the root `CLAUDE.md`).

## Layers

| Layer | Project | Depends on | Status |
|---|---|---|---|
| Maths | `engine/src/Koto.Math` | base library only | M1: `KMath` (V8's maths to the bit: fdlibm trig and exp, hypot, round), `Vec3d`, `Quatd` |
| Simulation | `engine/src/Koto.Sim` | Koto.Math | M1: `SimClock` (120 Hz fixed step), `Mulberry32` streams, `StateHasher`, `JsonHash` |
| Commands | `engine/src/Koto.Commands` | base library | M0: `ICommand`, `CommandBus` (undo, redo, journal), `CompositeCommand`, `CommandRegistry`. M2: journal authors |
| Formats | `engine/schemas` | — | M0: JSON Schemas for `.kotoproj`, `.kscene`, `.kprefab`, `.kmat`, `.kphys` |
| Core (ECS) | `engine/src/Koto.Core` | Koto.Sim, Koto.Physics | M1: `World` (entities, sparse-set components, ordered queries), scene and prefab read, write and load. M4: `Physics/` reads `.kphys`, `.gfield`, `.kland` and builds a scene's physics from its `RigidBody` components |
| Platform, GPU, renderer | `engine/src/Koto.Platform`, `engine/src/Koto.Gpu`, `Koto.Render` | base library, wgpu-native | M1: Win32 window, wgpu bindings, the triangle (`engine/samples/Triangle`). M3: renderer |
| Physics | `engine/src/Koto.Physics` | Koto.Sim, Koto.Math | M4: one XPBD solver for rigid bodies, joints, soft and plastic material; land you dig and fill; shallow water and splash particles; gravity field, clock rate, size; effects and the energy layer. See [PHYSICS.md](PHYSICS.md) |
| Net | `Koto.Net` | Core | M6 |
| Editor and MCP server | `engine/src/Koto.Editor`, `engine/editor/KotoEditor` | Commands, Core, Gpu (Platform for the window) | M2: docking editor (hierarchy, project, inspector, scene view with gizmos, console, history), prefabs, snapshot undo, MCP server, Claude panel |
| Game | `game/scripts/Game.csproj` | Koto.Sim | M1: the prototype's sim in C# (`game/scripts/Sim`), bit-exact with the JS |

Arrows only point down: a lower layer never references a higher one.

## Where things go

- `engine/` — the engine, MIT. Generic: nothing in it knows it is running Before the Sky.
- `game/` — Before the Sky on Koto, MIT. Code and non-canon assets only. `game/test-scenes/` holds the scenes tests
  and CI use, with plain names (crate, ground, rock).
- `canon/` — the Froglet Atlas, mounted as an optional private submodule. Named characters, places, story, dialogue
  and lore live there and nowhere else. The public repo must build and pass every bar without it.
- `engine/native/` — wgpu-native, fetched by `engine/tools/fetch-wgpu.ps1` (or `fetch-wgpu.sh`), never committed.
- `src/`, `checks/`, `tools/` — the JS prototype. Its sim is ported (M1) but it stays where it is for now: it writes
  the golden traces the C# port is checked against, and `npm run check` still runs it. It moves to `prototype/` in its
  own change.

## The editor

`Koto.Editor` is the editor as a library, so bars can drive it without a window; `KotoEditor.exe`
(`engine/editor/KotoEditor`) is the Win32 host. An `EditorSession` holds the project, the asset database (GUIDs from
file ids and `.meta` sidecars), the open scene as a document, and the command bus. The scene document is the file:
every command edits the `.kscene` model and the ECS world is rebuilt from it, so what is saved is always what is shown.
Edits to a prefab's entities are stored as overrides on its instance, in the scene file.

Every tool in [TOOLS.md](TOOLS.md) is one function, called by the UI (author `user`) and by the MCP server (author
`claude`) alike. The UI is Dear ImGui with docking (Hexa.NET.ImGui), drawn by a small wgpu renderer in `Koto.Gpu`.
The scene view is a wireframe preview until the renderer lands in M3.

`KotoEditor.exe` runs windowed, `--headless` (MCP only), or `--screenshot out.png` (one frame, then exit). Run it with
`--help` for the flags.

## Bars

Every system has a bar: a test that passes or fails, run by `dotnet test` and in CI. Add the bar in the same change as
the system. The prototype's 54 bars run in C# in `game/tests/BeforeTheSky.Tests`, and still in JS through
`npm run check`.

## The prototype's sim in C#

`game/scripts/Sim` is the JS sim (`src/sim/`) line for line: land, craft, missions, the expedition, the autopilot.
It is checked by **trace parity**: `tools/koto-trace.js` plays every run the bars play in JS and hashes the state
every tick (FNV-1a over the bytes of a fixed list of numbers); `game/tests/BeforeTheSky.Tests/traces/golden.json`
holds the hashes, and the C# bars must reach the same hash for every run, bit for bit. That works because Koto.Math
computes what V8 computes (V8 uses fdlibm, not the C library, so `System.Math.Sin` is not enough), and the port keeps
JS's evaluation order, `x || d` rules, stable sorts and Float32Array rounding.

When the JS sim changes, regenerate with `node tools/koto-trace.js` (about 10 minutes) and change the C# to match.
When the C# changes on purpose (the JS is frozen once the prototype moves), the trace goes with it in the same change.

The public repo holds no canon (Froglet's first rule), so the port names things by what they do: pilots are
`Charge`, `Mass`, `Space`, `Time`; foes are `Melee`, `Ranged`, `Heavy`, `Nest`, `Charger` and so on; bosses are
`BossStomp`, `BossFlyer`, `BossSerpent`, `BossRig`. Display names, lines and lore come from `canon/` by id later.
