# Koto Engine: architecture

Koto is Froglet's engine for Before the Sky. It lives in this repository: the engine in `engine/`, the game on it in
`game/`. The full spec, with the reasons behind each choice, is the Koto Engine spec page (Shombith's, on claude.ai).
This file is the short version that every change has to respect. Read it before changing anything under `engine/` or
`game/`.

## The three rules

1. **The sim is deterministic and stands alone.** `Koto.Sim` and `Koto.Math` reference only the .NET base library
   (and the sim, Koto.Math). They never touch a window, the GPU, the editor, the network or the file system. Fixed
   120 Hz step, seeded random streams split by purpose, no unseeded randomness, float maths in a fixed order with no
   fused multiply-add. Same build, same inputs, same state hash. *Bar:* `Koto.Sim.Tests/ArchitectureBars` fails the
   build if either assembly gains another reference.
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
| Core (ECS) | `engine/src/Koto.Core` | Koto.Sim | M1: `World` (entities, sparse-set components, ordered queries), scene and prefab read, write and load |
| Platform, GPU, renderer | `engine/src/Koto.Platform`, `engine/src/Koto.Gpu`, `Koto.Render` | base library, wgpu-native | M1: Win32 window, wgpu bindings, the triangle (`engine/samples/Triangle`). M3: renderer |
| Physics | `Koto.Physics` | Sim | M4 |
| Runtime | `engine/src/Koto.Runtime` | Core | M5: game modules (`IGameModule`, `ISystem`, `GameRegistry`), `GameRuntime` (systems stepped on a world per tick, module swaps that keep data, state hash), random streams by purpose, `data.kpak` reader and writer, session and crash reports. NativeAOT-safe (`IsAotCompatible`) |
| Player (Game.exe's host) | `engine/src/Koto.Player` | Runtime, Platform | M5: `PlayerHost.Run`: opens `data.kpak`, runs the startup scene at 120 Hz, writes a `.kreport` on exit and on a crash (with a minidump on Windows) |
| Net | `Koto.Net` | Core | M6 |
| Editor and MCP server | `engine/src/Koto.Editor`, `engine/editor/KotoEditor` | Commands, Core, Gpu (Platform for the window) | M2: docking editor (hierarchy, project, inspector, scene view with gizmos, console, history), prefabs, snapshot undo, MCP server, Claude panel |
| Game | `game/scripts/Game.csproj` | Koto.Sim, Koto.Runtime | M1: the prototype's sim in C# (`game/scripts/Sim`), bit-exact with the JS. M5: the game's module and its first ECS systems (`game/scripts/Play`) |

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

`KotoEditor.exe` runs windowed, `--headless` (MCP only), `--screenshot out.png` (one frame, then exit) or
`--build` (build the game, then exit). Run it with `--help` for the flags.

## Play, scripts and builds (M5)

- **Game code** is a module: one type in the scripts assembly, named by `[assembly: KotoGameModule(typeof(...))]`,
  that registers systems (run in order, once per 120 Hz tick) and component types (with their JSON read and write).
  Systems keep no state of their own; state lives in components, so code can be swapped and the data stays.
- **Play** (`Koto.Editor/Play`) loads the open scene into a new world and runs a `GameRuntime` on it. The scene the
  editor edits is never touched; scene commands and undo are refused until Stop. Stop throws the copy away and checks
  that the scene's hash is what it was before Play (bar E7); values kept with `play.keep` are then written back as
  ordinary `entity.set` commands, so one undo takes each back. Game code that throws pauses play and logs the tick.
- **Scripts** (`Koto.Editor/Scripts`) are compiled in the editor by Roslyn (C# 14, the SDK's implicit usings, against
  the base library and Koto.Math, Sim, Core and Runtime only) and loaded into a collectible `AssemblyLoadContext`.
  Every Play loads a fresh context, so statics start clean; a reload while playing swaps the module between ticks
  (typed components go back to JSON and come back as the new types) and unloads the old context. The editor counts
  live contexts; more than the one in use means something holds old code (an event, a static cache, a delegate).
- **Cook** (`Koto.Editor/Build/Cooker`) turns each asset into its shipped form and packs it into `data.kpak`, content
  addressed (see [FORMATS.md](FORMATS.md)). Each cooked asset is cached under a hash of its bytes, its `.meta`, its
  kind and the cooker's version, so only what changed re-cooks.
- **Build** (`Koto.Editor/Build/BuildRunner`) compiles the scripts, cooks, writes a generated project whose Program is
  `return Koto.Player.PlayerHost.Run(args, new TheModule());`, publishes it with NativeAOT (AOT warnings are errors)
  into one exe, copies the exe and the pack to `Builds/<target>-<rid>/`, and smoke-runs it headless with no .NET on
  its PATH. NativeAOT does not cross-compile between OSes: Windows builds are made on Windows.
- **Reports:** Game.exe writes a session report (`.kreport`) in `reports/` beside it on every exit, and on a crash
  the report plus a minidump. `report.last` reads the newest.

`game/Library/` (cook cache, generated build projects) and `game/Builds/` are ignored by git.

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
