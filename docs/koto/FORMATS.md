# Koto Engine: file formats

Every asset a person or Claude edits is text: JSON with a JSON Schema (draft 2020-12) in `engine/schemas/`. Each file
names its format and version in `format`, such as `koto.scene/0`; a breaking change bumps the number and ships a
migration. Files may carry a `$schema` path so editors such as VS Code and Rider check them as you type.

Everything is named by GUID (lower-case, 8-4-4-4-12). References between files use `{ "guid": "...", "path": "..." }`:
the GUID is the truth, the path is a hint for people. Public files refer to canon content by GUID or path only.

## Schemas in M0

| Extension | Schema | Holds |
|---|---|---|
| `.kotoproj` | `kotoproj.schema.json` | Project: name, version, startup scene, scripts project, content roots (`canon/` is optional), build targets, input map, sim tick rate |
| `.kscene` | `kscene.schema.json` | Scene: settings (seed, gravity field, land), entities, prefab instances with overrides |
| `.kprefab` | `kprefab.schema.json` | Prefab: root, entity tree, nested prefab instances, variant base and its overrides |
| `.kmat` | `kmat.schema.json` | Material: a WGSL shader or a `.kgraph`, never both; parameters; textures by GUID |
| `.kphys` | `kphys.schema.json` | Physics material, SI units: density, stiffness, yield, break, stretch, friction, restitution, viscosity, field response, and for the energy-field layer its give, take (per channel) and hold |
| — | `common.schema.json` | Shared: guid, asset reference, vec3, quat, transform, entity, components, override, prefab instance |

The project's `input` map names actions and lists bindings for each: `key/<name>` (`key/w`, `key/space`,
`key/left_shift`), `pad/<control>` (`pad/rt`, `pad/ls_x`, `pad/a`, `pad/dpad_up`) or `mouse/<button>`. A leading `-`
negates a binding (`-key/a` gives -1 for an axis); the strongest binding wins. An action is down at 0.5 or more.

Entities hold components by type name (`Transform`, `RigidBody`...). The schema checks the shape and the `Transform`;
each component's own fields are checked by its C# type when it exists (M1 onwards).

A prefab instance in a scene stores only what it changes: `overrides` (entity id inside the prefab, component, field
path, value), `removedEntities` and `addedEntities`. Changing the prefab changes every scene that uses it.

## Loading and saving (M1)

`Koto.Core.Scenes.KotoFiles` reads and writes `.kscene` and `.kprefab`; `SceneLoader` turns a scene into entities.

- **Saving** writes one canonical form: keys in a fixed order, two-space indent, defaults left out (`"parent": null`,
  `"active": true`, empty lists). Saving a file that was loaded is a fixed point, so diffs show only real changes.
- **Instances:** each prefab entity placed by an instance gets a GUID derived from the instance's GUID and its own,
  so the same file always loads to the same ids. The instance's `transform` fields replace the root's; its `name`
  renames the root; its `parent` hangs the root under a scene entity.
- **Overrides** name an entity by its id inside the prefab, then a component and a dot path (`mass`, `position.1`).
  `removedEntities` takes the entity and its children out; `addedEntities` hang under prefab entities by their ids.
- **Nesting and variants:** a prefab's own `prefabInstances` expand the same way; a variant starts from its base with
  `baseOverrides` applied, then adds its entities. More than 16 levels is refused (a prefab that contains itself).
- Unknown components are kept as JSON until their C# type exists; `Transform` is typed.

Test files: `game/test-scenes/` has a nested prefab (`crate-stack.kprefab`), a variant (`crate-heavy.kprefab`) and a
scene that uses both with overrides, a removal and an addition (`stacks.kscene`).

## What the renderer reads (M3)

Four components, on any entity; fields left out take the defaults shown.

| Component | Fields |
|---|---|
| `MeshRenderer` | `mesh`: `"koto:cube"`, `"koto:plane"`, `"koto:sphere"`, or an asset reference to a `.gltf`/`.glb`; `material` (one `.kmat` reference) or `materials` (one per submesh); without either, the glTF's own materials; `castShadows` (true) |
| `Light` | `type`: `point`, `spot` or `directional`; `color` ([1, 1, 1], linear); `intensity` (1); `range` (10 m, the light is zero beyond); `innerAngle`, `outerAngle` (20°, 30°, spots). It shines down the entity's -Z. A directional light replaces the environment's sun |
| `Camera` | `fov` (60°, vertical), `near` (0.1), `far` (500). Looks down the entity's -Z. The first one is the scene's camera |
| `Environment` | `preset`: `noon`, `dusk`, `storm` or `night`, then any of `sunDirection`, `sunColor`, `zenith`, `horizon`, `ground`, `sunGlow`, `fogColor`, `fogDensity`, `fogHeightFalloff`, `ambient`, `exposure`, `bloom` |

A `.kmat` drawn by the built-in lit model names `"shader": "shaders/lit.wgsl"` (or `koto:lit`) and sets `baseColor`
(linear RGBA), `roughness`, `metallic`, `emissive` and `emissiveStrength`. Textures and custom shaders come later.

glTF 2.0 meshes (`.gltf` with base64 or side-file buffers, or `.glb`) carry a `.meta` sidecar with their GUID. The
importer bakes every node of the default scene into one mesh with its transforms, one submesh per triangle primitive,
reads the metallic-roughness factors and `KHR_materials_emissive_strength`, and rebuilds flat normals when a
primitive has none. Test assets: `game/test-scenes/meshes/beacon.gltf`, `materials/*.kmat`, `lit-yard.kscene`.

## Multiplayer test files (M7)

Ready before M6 so the net layer has a target. The plan is in [M7-TEST-PLAN.md](M7-TEST-PLAN.md).

| Extension | Schema | Holds |
|---|---|---|
| `.knettest` | `knettest.schema.json` | A multiplayer test plan: who hosts (`server.mode` host or dedicated), the roster (app, person or bot, PC, link, injected latency and loss) and every criterion's numbers |
| `.kbot` | `kbot.schema.json` | An autopilot script: steps `goto`, `dig`, `raise`, `shoot`, `wander`, `wait`, optionally looping |
| `.knetlog` | `knetlog.schema.json` (one line) | A net test log: one JSON object per line, written by the server and each client |

A `.knetlog` line has `e` (its kind) and `t` (seconds on the server's session clock). The first line of every file is
a `hello`. Kinds:

| `e` | Written by | Fields |
|---|---|---|
| `hello` | every process | `participant`, `role` (server, client), `app` (Server, KotoEditor, Game), `human`, `machine`, `os`, `link` (local, lan, internet, relay), `dedicated`, `gpu`, `minSpecGpu`, `resolution`, `build`, `conditions`; server only: `startedBy` (mcp, editor, cli), `plan` |
| `phase` | server | `name`: main or load |
| `net` | client, each second | `rttMs`, `lossPct`, `downKbps`, `upKbps`, `corrections` (in that second) |
| `frames` | client, each second | `hist`: frame times in tenths of a ms (key) to frame counts |
| `hash` | server and clients, every 10 s | `tick`, `chunk` (a land chunk id, `liquid` or `world`), `value` (hex) |
| `act` | client: `drive`, `walk`, `dig`, `raise`, `fill` (the server writes these for its AI players, with `who`); server: `trench_filled`, `joint_broke`, `contraption_broke` (`joints`), `clock_probe` (`rate`, `distance`, `refDistance`) | `kind` and its fields |
| `shot` | client | `shot` (id per shooter), `target`, `lookedHit` |
| `hit` | server | `shot`, `shooter`, `target`, `landed` (after rewinding) |
| `join`, `drop`, `leave` | server | `who`; `join` has `rejoin`, and `ai` for an AI player the server runs; `drop` is a lost connection, `leave` a clean exit |
| `restart` | server | `stage` (down, up) and `value` (the world hash) |

The judge's outputs, written into the run folder: `report.md` and `verdict.json` (`koto.netverdict/0`: `passed` and
each criterion's `status` and `findings`). Bars: `engine/tests/Koto.NetTest.Tests` validates the plan, the bots and
every kind of line a rehearsal writes against these schemas.

## Physics files (M4)

`Koto.Core.Physics.PhysicsFiles` reads these; `PhysicsScene.Build` turns a scene's entities into a physics world.

| Extension | Schema | Holds |
|---|---|---|
| `.kphys` | `kphys.schema.json` | Read as a `PhysMaterial` (density kg/m³, stiffness and yield and break in Pa, `stretch` as the strain at break, friction, restitution, viscosity; `give` in Pa, `take` per channel and `hold` for the energy-field layer) |
| `.gfield` | `gfield.schema.json` | Gravity and wind: `uniform`, `latitude` (strength runs geometrically from `poleG` to `rimG` along z) or `grid` (one value per cell, held or `smooth`) |
| `.kland` | `kland.schema.json` | Land: column count, cell size, origin, bedrock, material layers bottom up, materials by reference, and the edit log (`dig`, `fill`, `raise`, as `box` or `ellipsoid`) replayed in order |

A `RigidBody` component holds: `shape` (`box` or `sphere`), `halfExtents` or `radius` (default: from the transform's
scale), `mass` (default: from the material's density) or `static: true`, `material` (an asset reference to a
`.kphys`), `clockRate`, `sizeScale` and `dragArea`. Test files: `earth.gfield`, `slope.gfield`, `yard.kland`,
`drop.kscene` in `game/test-scenes/`.

## Later formats

`.kgraph` (operator graphs), `.meta` (import sidecar), `.krep` (replay) and the net protocol get their schemas or
layouts in the milestone that first reads them.

## Builds (M5)

**`data.kpak`** is the cooked data a build ships beside its exe (`Koto.Runtime.PackLayout`). Little-endian:

| Offset | Size | What |
|---|---|---|
| 0 | 4 | `KPAK` |
| 4 | 4 | layout version, `1` |
| 8 | 8 | manifest offset |
| 16 | 8 | manifest length |
| 24 | ... | blobs, each 16-byte aligned |
| manifest offset | manifest length | UTF-8 JSON manifest |

The manifest: `format` (`koto.pack/1`), `project`, `version`, `startupScene`, `cooker`, `build`, `entries` (each
`path`, `guid`, `kind`, `blob`, `size`) and `blobs` (SHA-256 hex to `[offset, length]`). Blobs are named by the hash
of their bytes, so identical assets are stored once, and every read checks the bytes against the hash. The reader
loads prefabs by GUID first, like the editor. M5 cooks Koto's text formats to compact JSON without `$schema` and
copies imported files as they are; GPU-ready textures and meshes come with the renderer.

**`.kreport`** (`kreport.schema.json`, `koto.report/0`) is a session report: app, project, version, build id,
`outcome` (`ok`, `error` or `crash`), exit code, start and end times, machine, runtime (`nativeAot`, framework, and
the .NET installs found on the machine, which a clean PC has none of), scene, ticks, final state hash, the last 200 log
lines, the error with its stack, and the minidump beside it when there is one.

## Bars

`engine/tests/Koto.Formats.Tests` loads every schema, validates every Koto file under `game/` against its schema,
checks that ids are unique, and checks that each file in its `invalid/` folder is rejected. Add a schema and a
valid test file and an invalid one together.

## Network protocol and world store (M6)

Not files people edit, but formats that must stay stable between a server and its clients, and across restarts.

**Datagrams** (at most 1,200 bytes) start with `"KT"` (0x544B, little-endian), the protocol version (2), and a type:
connect request (client nonce), challenge (nonce, token), challenge response (nonce, token, player key u64; 0 is
anonymous, and the same key reclaims a held seat), accept (nonce, salt,
client id), deny (reason), data (salt, then a connection packet), disconnect (salt). A connection packet is: sequence
(u16), has-ack (u8), ack (u16), ack bits (u32), reliable records (count, then id u16, more-fragments u8, length-
prefixed bytes), then the unreliable payload: a snapshot (tick, snapshot id, own entity, input slack, removals, then
entity records of id + 1, baseline age and a delta, ending in 0) or inputs (newest tick, count, then each input
newest first: axes, buttons, aim, view time, and the shot id, 0 for none). Numbers are LEB128 varints (zigzag when signed) unless a width is given.

**Relay datagrams** start with `"KR"` (0x524B) and a kind: host (nonce u64) and hosted (nonce, room u32); join
(nonce, room) and joined, no room or full (nonce); to host (a Koto datagram) and from peer (peer u32, the datagram);
to peer (peer u32, the datagram) and from host (the datagram); keep alive; closed (the host went silent for 10 s). A
room code is the room number in six characters of `ABCDEFGHJKLMNPQRSTUVWXYZ23456789`, 5 bits each.

**World store** (a folder): `edits.log` is a run of records (edit sequence as a varint, then the edit: op u8, x, y,
z, radius, amount as zigzag varints, millimetres). `world.snap` is `"KSNP"`, the sequence of the last edit it
includes, a count, then per chunk its x and z and its bytes compressed with DEFLATE. Opening loads the snapshot, then
replays log records after its sequence; a torn record at the end is dropped.
