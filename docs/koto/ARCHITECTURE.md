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
| Platform, GPU | `engine/src/Koto.Platform`, `engine/src/Koto.Gpu` | base library, wgpu-native | M1: Win32 window, wgpu bindings, the triangle (`engine/samples/Triangle`). M3: depth, compute, storage buffers, texture arrays |
| Renderer | `engine/src/Koto.Render` | Core, Gpu | M3 (first slice): render graph, clustered forward+ lights, PBR, sun cascades, sky and SH ambient, height fog, bloom, AgX, glTF meshes |
| Ultra tier | `engine/src/Koto.Ultra` | base library only | M8 (first slice): CPU twins of the Ultra passes: BVH build, refit and two-level scenes, ReSTIR reservoirs and reuse, meshlets and the cluster LOD hierarchy, upscaler jitter and history ([ULTRA.md](ULTRA.md)) |
| Physics | `engine/src/Koto.Physics` | Koto.Sim, Koto.Math | M4: one XPBD solver for rigid bodies, joints, soft and plastic material; land you dig and fill; shallow water and splash particles; gravity field, clock rate, size; effects and the energy layer. See [PHYSICS.md](PHYSICS.md) |
| Runtime | `engine/src/Koto.Runtime` | Core | M5: game modules (`IGameModule`, `ISystem`, `GameRegistry`), `GameRuntime` (systems stepped on a world per tick, module swaps that keep data, state hash), random streams by purpose, `data.kpak` reader and writer, session and crash reports. NativeAOT-safe (`IsAotCompatible`). Play: `Input/` (devices to actions through the project's input map, sampled once per tick so a press is seen by exactly one tick) and `View/` (`IGameView`, `ViewFrame`, `MeshBuilder`, `Hud`: what a game draws, as plain data) |
| Present | `engine/src/Koto.Present` | Runtime, Render | Draws a game's `ViewFrame` (meshes, lights, glTF assets by GUID with a fallback, day time) through the renderer, then its HUD with a baked font (Chakra Petch, OFL). Shared by the editor's Game panel, `play.screen` and Game.exe |
| Player (Game.exe's host) | `engine/src/Koto.Player` | Runtime, Platform, Present (Gpu only for its window's surface) | M5: `PlayerHost.Run`: opens `data.kpak`, runs the startup scene at 120 Hz, writes a `.kreport` on exit and on a crash (with a minidump on Windows). Now draws the game's view in its window, reads keys and XInput pads, Esc pauses, F11 shows frame stats; `--screenshot` draws one frame headless |
| Net | `engine/src/Koto.Net` | Sim | M6: connections over UDP or an in-memory network, snapshots, interest grid, prediction, lag compensation, land sync, world store, sessions; player hosting (listen server), the relay, host-owned AI players and held seats |
| Net play | `engine/src/Koto.NetPlay` | Net, NetTest | M6: the host page (seats), AI players and test bots that play `.kbot` scripts, the M7 logs, local play with up to three copies and focus-based frame pacing, and the sandbox game |
| Open world | `engine/src/Koto.World` | Koto.Math | M9 (spikes): streaming scheduler, camera-relative positions, server-region handoff. See [M9.md](M9.md) |
| Service | `engine/src/Koto.Service` | base library (and hashing) only | M10 (spikes): fleet scaling rule, server lifecycle, health rule, matchmaker, save queue, session tokens, rate limit. See [M10.md](M10.md) |
| Editor and MCP server | `engine/src/Koto.Editor`, `engine/editor/KotoEditor` | Commands, Core, Gpu, Render (Platform for the window) | AI-first editor: sessions side by side, each with its own Claude, MCP server, scene, history and play; developer panels (hierarchy, project, inspector, history, play, network) behind a switch; prefabs, snapshot undo |
| Game | `game/scripts/Game.csproj` | Koto.Sim, Koto.Runtime | M1: the prototype's sim in C# (`game/scripts/Sim`), bit-exact with the JS. M5: the game's module and its first ECS systems (`game/scripts/Play`). Playable: `Overland` plays the sim with the player's input, element powers (mass, space, time) that shape land and ore, workshops that craft, and its view and HUD |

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
The scene view is still a wireframe preview; `view.render` draws the open scene with the M3 renderer for Claude and
for golden frames, and the lit scene view comes next.

`KotoEditor.exe` runs windowed, `--headless` (MCP only), `--screenshot out.png` (one frame, then exit) or
`--build` (build the game, then exit). Run it with `--help` for the flags.

**AI first.** The window shows what working with Claude needs: the Sessions list, Claude, the Game and Scene views and
the Console. The panels for editing by hand (Hierarchy, Inspector, Project, History, Play, Network) sit behind
**Window > Developer options**, one switch for every session; every one of their actions is also a tool Claude calls.

**Sessions.** `EditorWorkspace` (`Koto.Editor/Model/Workspace.cs`) holds several `WorkSession`s on one project, each
an `EditorSession` of its own (scene, command bus and undo, play, net match, script loads) with its own MCP server and
Claude. `EditorApp` pumps every session each frame (queued tool calls, play, match) and draws the focused one; each
session keeps its own panels and game texture. A scene is open in one session at a time, so two sessions never save
over each other; prefab and asset files are shared, and the asset watcher in each session picks up the others' saves.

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

## The renderer (M3)

`Koto.Render` draws a `RenderScene` (camera, draws, local lights, environment), which `SceneExtract` builds from a
loaded world's `MeshRenderer`, `Light`, `Camera` and `Environment` components (see [FORMATS.md](FORMATS.md)). The
same runtime renderer serves the editor (`view.render`), and later `Game.exe`; the sim never sees it.

Each frame is planned by a **render graph** (`Graph/RenderGraph.cs`): passes declare what they create, read and write;
the graph drops passes whose output nothing needs (turn bloom off and its nine passes go), keeps the rest in the
order they were added, and lets transients that are never alive at once share one GPU resource. A pass that touches a
resource it did not declare throws, which is the debug check the spec asks for.

The frame today:

| Pass | What it does |
|---|---|
| `shadows` | The sun's 4 cascades (2048² each, a depth array). Each cascade fits a sphere around its slice of the view and snaps to whole texels, so edges don't swim |
| `depth-prepass` | Depth only, so the lit pass shades each pixel once |
| `light-cull` | Compute: bins up to 512 point and spot lights into a 16×9×24 cluster grid (exponential depth slices), up to 127 per cluster |
| `opaque` | PBR (GGX, height-correlated Smith, Schlick; Lambert weighted by what the gloss leaves), sun with 3×3 PCF and slope-scaled normal offset, the pixel's cluster lights, SH9 sky irradiance and split-sum sky reflections, emissive, exponential height fog; then the sky (and sun disk) where nothing was drawn |
| `bloom-down-0..4`, `bloom-up-3..0` | 13-tap downsample (Karis average on the first), tent upsample |
| `tonemap` | Exposure, bloom mix, AgX with a little more contrast and saturation (the look) |

Every piece of maths the GPU runs has a **CPU twin** in C# (`ClusterGrid`, `ShadowCascades`, `Brdf`, `SkyModel`,
`AgX`). Bars check the twins' properties without a GPU, then check the GPU against the twins: the compute pass's
cluster lists match `ClusterGrid.Build` (except where float rounding sits exactly on a box edge), and the shader's
BRDF matches `Brdf.Evaluate` to 1e-3. Frame bars draw `game/test-scenes/lit-yard.kscene` and compare two frames that
differ in one thing (shadows on and off, lights on and off, bloom on and off), so they hold on any adapter, the
software one included. Moods are presets on `EnvironmentSettings`: noon, dusk, storm and night.

Not in this slice (the rest of M3): GTAO, SSR, froxel fog and light shafts, TAA, shadowed local lights, prefiltered
specular from a real sky cubemap, textures, custom WGSL and Krieger graph materials, skinning, skin and fur, liquid
and deforming-mesh drawing, the lit scene view in the editor, the pipeline disk cache and hot reload, GPU timestamps,
and the week-18 gate frame.

## Networking (M6)

`Koto.Net` is the server-authoritative layer: clients send inputs, never state; the server runs the game and sends
each client what matters to it. It is built bottom up, each piece with bars:

| Piece | What it does |
|---|---|
| `Transport/` | `IDatagramTransport` moves datagrams only. `SimNetwork` is an in-memory network on a virtual clock that injects round trip, jitter and loss from a seeded stream (every bar runs on it, so sessions replay exactly); `UdpTransport` is plain UDP. `Connection` adds sequence numbers, acks (latest + 32 bits in every packet), a round-trip estimate, and an ordered reliable stream that fragments and resends. Inputs and snapshots are unreliable and never resent |
| `Replication/` | `EntityState` is the quantized truth (mm, mm/s, smallest-three rotation, two game fields). `DeltaCodec` writes a state against a baseline the client has *acknowledged*, as a field mask and zigzag varints |
| `Interest/` | `InterestGrid`: 64 m cells; a query visits only the cells a circle touches |
| `Prediction/` | `PlayerInput` (axes, buttons, aim, and the view time for lag comp), `Predictor` (predict with the game's own step, compare with the server's state for that tick, replay on a mismatch, smooth small corrections), `InputBuffer` (the server's per-client queue), `Interpolator` (others drawn 100 ms in the past) |
| `LagComp/` | `HitboxHistory`: 250 ms of hit spheres; the rewind time is the server's estimate from its own measured round trip, and the client's claim is used only within a tolerance of it |
| `Land/` | `IChunkWorld` (land the game implements: deterministic edits, chunk hashes, save and load), `EditCommand`, `ChunkCodec` (DEFLATE), `WorldStore` (edit log plus snapshots on disk) |
| `Session/` | `ServerSession` and `ClientSession` put it together; the game plugs in through `IServerGame` and `IClientGame` |

Each server tick: read packets, take each client's input for this tick (repeat its last one if it did not arrive),
step the game, record hitboxes, then send each client whose turn it is (30 a second, staggered) a snapshot: removals
first, then the client's own entity, then relevant things by priority accumulator until the client's share of
256 kbit/s is used. Reliable data (land edits, chunk fixes, the join sync) rides along, and in extra packets up to
the 512 kbit/s peak.

A client runs one round trip plus a few ticks ahead of the server, so its input for tick T arrives before the server
runs T. Each snapshot says how early the client's newest input arrived; the client runs an extra tick when it is too
close and holds one when too far. Its controlled entity's state for tick T is compared with what it predicted for T:
equal is the normal case, and a difference (a gust, a hit) means take the server's state and replay.

Land edits are requests: the server checks them (`IServerGame.AllowEdit`), applies them, appends them to the world
store, and sends them to every client as commands in the reliable stream, so every copy applies the same edits in the
same order. Once a second each client gets hashes for recently edited chunks plus a few others in turn; a mismatch
gets that one chunk, compressed. A joining client gets every chunk that differs from fresh land, then plays.

`Koto.NetPlay/Sandbox` is a small non-canon game on the layer (hover vessels, a diggable
heightfield, hitscan) with autopilot bots, and the load test: `KotoNetSandbox --bots 64 --drones 400 --seconds 60
--rtt 120 --loss 2 --fire-every 60` prints a JSON report (bandwidth p95 and peak, starvation, corrections a second,
hits with and without lag compensation, desynced chunks, join time, server tick time). `--udp` runs it on loopback.
`engine/samples/NetSandbox` (`KotoNetSandbox`) is the load test program.

### Player hosting (the Cosmic Shore way)

There is no dedicated server to run: one player's game, the editor or Game.exe, hosts. `ListenHost` runs the
`ServerSession` and the host's own player in one process; the host's player is an ordinary client on an in-process
port (`HostTransport`), so it predicts and sends inputs like anyone, with no delay. Everyone else joins through a
relay (`Relay/`): the host asks a `RelayServer` for a room and gets a six-letter code, players join with the code, and
the relay passes datagrams between them without reading them, so nobody opens a port and the host stays the
authority. `KotoRelay` (engine/tools) is the relay program for a small VM. On a LAN a host can take players straight
on a UDP port.

- **AI players** belong to the host: `ServerSession.AddAi` gives one a negative player id and the server asks its
  `IAiPilot` for an input each tick, running it through the same game code as a person's input, so its character is
  replicated to everyone like any other. No extra copies or connections.
- **Seats:** the host page (`HostSettings`) makes each seat a person, an AI or open. `PersonSeats` turns away extra
  people as full.
- **Drops:** a person whose connection drops (no goodbye) keeps their seat: `SeatHolder` puts an AI on their
  character under their own player id until they connect again with the same `PlayerKey`, and then steps aside. A
  person who leaves on purpose frees the seat.
- **No host migration:** when the host leaves, every client is told goodbye (`ClientSession.HostClosed`) and the match
  ends; the game takes everyone back to the menu.

`Koto.NetPlay` puts it together for the editor and tools. `NetMatch` hosts the page's seats: AI seats play `.kbot`
scripts (`ScriptedAi`, `BotBrain` behind `IBotHost` over the server's world), and up to three extra local copies test
multiplayer on one PC. One copy has focus: the person's pad drives it and it draws at 60 fps; bots drive the others
(`ScriptedClient`, over their own connections) and they draw at 30 fps or not at all (`FramePacer`); every copy still
runs all 120 ticks. Switching focus hands the pad over and puts a bot on the copy left behind. With a log folder the
host writes the server log (role server, not dedicated) and each copy a client log with link local (FORMATS.md).
`ConditionedTransport` puts latency and loss on a copy's link. Each game supplies an `INetGameKit` (its server and
client halves and `IBotControls`, which turn a bot's intent into pad input); the sandbox's is `SandboxKit`.

The real game is a kit too: `OverlandKit` (`game/scripts/Net`), named by `[assembly: KotoNetGame]` for scenes with
the `Overland` component, so Together in the overland scene hosts the game itself. The host runs one mission with a
rider per player (`Mission.Together`: each rider's craft, hull, hops and dice, swapped in so the single-player rules
run unchanged) and AI riders driven by the sim's own autopilot. Land casts go to every copy as edits (`NetCast`,
rounded on the host before they take effect, so every copy lays in the same heights); a chunk with a cast under way is
`Busy` and skipped by hash checks. A copy predicts only its own craft, with the game's own step, and corrects when the
host's state differs by more than 0.3 m, 1 m/s or 6 degrees; other craft, foes and posts are interpolated, and the
view leads the craft by the frame's fraction of a tick so motion is smooth at any frame rate.

The 64-connection load test is the only place bot *connections* are used: `KotoNetSandbox --load RELAY:PORT/CODE --bots
64` opens them all from one headless process. `KotoNetSandbox --host` hosts headless and `--relay-serve` runs a relay.

Not yet: GameNetworkingSockets (encryption, congestion control) behind `IDatagramTransport` (relay traffic is not
encrypted yet); `Game.exe --host`, `--join CODE` and `--bot` for the real game (the editor hosts it today); a host-page screen in the game's own UI; line-of-sight in relevance; liquid height deltas
(M4's liquid); rollback for melee; splitting the world across servers.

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
