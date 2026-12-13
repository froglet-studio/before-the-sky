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
| Maths | `engine/src/Koto.Math` | base library only | M0: empty project. M1: deterministic trig, vectors, quaternions |
| Simulation | `engine/src/Koto.Sim` | Koto.Math | M0: empty project and its bars. M1: tick, seeded streams, state hash, the prototype's sim |
| Commands | `engine/src/Koto.Commands` | base library | M0: `ICommand`, `CommandBus` (undo, redo, journal), `CompositeCommand`, `CommandRegistry` |
| Formats | `engine/schemas` | — | M0: JSON Schemas for `.kotoproj`, `.kscene`, `.kprefab`, `.kmat`, `.kphys` |
| Core (ECS) | `Koto.Core` | Koto.Sim | M1 |
| Platform, GPU, renderer | `Koto.Platform`, `Koto.Gpu`, `Koto.Render` | Core | M1 triangle, M3 renderer |
| Physics | `Koto.Physics` | Sim | M4 |
| Net | `Koto.Net` | Core | M6 |
| Editor and MCP server | `Koto.Editor` | everything above | M2 |
| Game | `game/scripts/Game.csproj` | the runtime | grows from M1 |

Arrows only point down: a lower layer never references a higher one.

## Where things go

- `engine/` — the engine, MIT. Generic: nothing in it knows it is running Before the Sky.
- `game/` — Before the Sky on Koto, MIT. Code and non-canon assets only. `game/test-scenes/` holds the scenes tests
  and CI use, with plain names (crate, ground, rock).
- `canon/` — the Froglet Atlas, mounted as an optional private submodule. Named characters, places, story, dialogue
  and lore live there and nowhere else. The public repo must build and pass every bar without it.
- `src/`, `checks/`, `tools/` — the JS prototype, unchanged until its sim is ported (end of M1), then moved to
  `prototype/`.

## Bars

Every system has a bar: a test that passes or fails, run by `dotnet test` and in CI. Add the bar in the same change as
the system. The prototype's 54 bars keep running through `npm run check` until the C# port matches them.
