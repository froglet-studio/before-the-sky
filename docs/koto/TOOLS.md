# Koto Engine: commands and MCP tools

Every change is a command (rule 3 in [ARCHITECTURE.md](ARCHITECTURE.md)). The editor's MCP server (at
`127.0.0.1:47800/mcp`) lists each registered command as a tool of the same name, so Claude, the editor's own UI and
scripts make changes the same way, with the same undo.

## The contract

- **Name:** `area.verb` in lower case, such as `entity.set` or `prefab.apply`. Checked by `CommandRegistry`.
- **Arguments:** one JSON object. The command's factory reads it; bad arguments throw before anything changes.
- **Do and undo:** `Do` applies the change and, if it throws, leaves everything as it was. `Undo` reverts exactly
  what `Do` applied. Several commands that belong together run as one `CompositeCommand`, which rolls back its done
  children if a later one fails.
- **Journal:** every do, undo and redo is appended with a sequence number. The journal is what Claude reads to see
  what happened, and what a session report quotes.
- **Threading:** the bus runs on the editor's main thread; the MCP server queues tool calls onto it.

## Wire names

MCP clients see each tool with its dots turned into underscores (`entity.set` is `entity_set`, `view.camera.set` is
`view_camera_set`), because the Claude API allows only letters, digits, `_` and `-` in tool names. Claude Code shows
them as `mcp__koto__entity_set`. The editor's UI, the journal and these docs use the dotted names.

## Kinds

- **Command:** changes the scene or project files, runs on the bus, is undoable and goes in the journal. Undo is
  snapshot based: the bus records the open scene's text and the bytes of every file the command touched, before and
  after, so undo and redo put them back exactly. A command that fails puts everything back and changes nothing.
- **Query:** reads only.
- **Action:** an editor action that is not a scene change: opening or saving, undo itself, the log, the view.

The journal records who made each change: `user` for the editor's UI, `claude` for MCP calls.

## The server

`KotoEditor.exe` serves MCP over streamable HTTP at `http://127.0.0.1:47800/mcp` (loopback only; `--port` changes
it). Every request needs `Authorization: Bearer <token>`, a random token per run (or `--token`); the Claude panel
passes it to Claude Code through its MCP config. `KotoEditor.exe --headless --mcp stdio` serves the same tools over
stdio with no window, for CI and scripts. Tool calls are queued onto the editor's main thread, so a call from Claude
and a click never race.

Resources: `koto://scene/active` (the open scene's text), `koto://log/recent`, `koto://undo/journal`.
`koto://report/last` (M5) is the newest session or crash report from the last build. `koto://schema/components` from
the spec comes later.

## Tools (M2)

| Tool | Kind | What it does |
|---|---|---|
| `project.info` | query | The project: name, folder, content roots, startup scene, asset counts, open scene |
| `project.search` | query | Find assets by part of their path, optionally of one kind |
| `project.settings.get` | query | Read the `.kotoproj`, whole or one field by dot path |
| `project.settings.set` | command | Set a `.kotoproj` field by dot path; null removes it |
| `scene.new` | action | New empty unsaved scene (clears undo) |
| `scene.open` | action | Open a `.kscene` (clears undo); refuses unsaved edits unless `discard` |
| `scene.save` | action | Save the open scene, or save as to a new path (which gets a new scene id) |
| `scene.query` | query | The entity tree: ids, names, prefab instances; optional components and depth |
| `scene.hash` | query | Hash of the loaded world and of the saved text |
| `scene.set` | command | Set a scene setting (seed, sky...) by dot path |
| `entity.create` | command | Make an entity, at the top or under a parent, with optional position and components |
| `entity.delete` | command | Delete an entity and its children (a prefab's part is removed from that instance) |
| `entity.set` | command | Name, active, a component field, a whole component, or remove a component; on prefab entities, stored as overrides |
| `entity.reparent` | command | Move an entity under another, or to the top |
| `entity.get` | query | One entity with its components, overrides applied and marked |
| `entity.find` | query | Find entities by name, component or prefab |
| `prefab.instantiate` | command | Place a prefab, optionally under a parent with a position |
| `prefab.create` | command | Turn a scene entity and its children into a `.kprefab`, replaced by an instance |
| `prefab.apply` | command | Write an instance's overrides, removed and added entities into the prefab file |
| `prefab.revert` | command | Drop an instance's overrides: all, or one entity's, component's or field's |
| `prefab.overrides` | query | What an instance changes on its prefab |
| `asset.import` | command | Copy a file in; imported sources get a `.meta` with a new GUID |
| `asset.move` | command | Move an asset and its `.meta`; references keep their GUID, path hints are updated |
| `asset.rename` | command | Rename in place (asset.move with a new file name) |
| `asset.set` | command | Set a field in a text asset (`.kmat`, `.kphys`...) by dot path |
| `asset.get` | query | Read a text asset or a `.meta` as JSON |
| `asset.refs` | query | Which files and the open scene refer to an asset |
| `asset.validate` | query | Schemas, references and loading, for one asset or all |
| `undo.undo`, `undo.redo` | action | Undo or redo the last change, whoever made it |
| `undo.journal` | query | Every change done, undone and redone, with its author |
| `log.read`, `log.clear` | query, action | The editor's log |
| `view.screenshot` | query | A PNG of the editor now (needs a GPU, or the software adapter) |
| `view.golden_diff` | query | Compare a screenshot with a golden PNG, or update the golden |
| `view.render` | query | Draw the open scene with the M3 renderer (scene-view or scene camera, optional mood, shadows and bloom switches): a PNG plus passes run and culled, draws, lights, memory and timings |
| `view.camera.set` | action | Move the scene view's camera, or frame an entity |
| `view.select` | action | Select an entity or asset so the person sees it in the inspector |
| `claude_approve` | (panel) | Claude Code's `--permission-prompt-tool`: waits for Allow or Deny in the Claude panel |

`project.open` is not a tool: an editor runs one project, chosen with `--project`.

## Tools (M5)

While playing, scene commands, `undo.*`, `scene.new` and `scene.open` are refused: the scene is what Stop goes back to.

| Tool | Kind | What it does |
|---|---|---|
| `play.start` | action | Play the open scene on a copy of its world (compiles changed scripts, loads them fresh); `paused` to step by hand |
| `play.stop` | action | Throw the copy away, unload the scripts, write back kept values; reports the scene's hash before Play and after Stop (E7) |
| `play.pause` | action | Pause or resume (play.step still runs ticks) |
| `play.step` | action | Run N ticks now; stops and pauses if game code throws |
| `play.state` | query | Playing or not, tick, state hash, systems, component types, scripts generation, the error that paused it |
| `play.get` | query | One entity's components in the running copy |
| `play.set` | action | Poke a component (a field or the whole of it) in the running copy only |
| `play.input` | action | Hold keys (`["w","g"]`) and set pad controls (`{"rt":1,"ls_x":-0.5}`) for the next ticks, as a player would; replaces what was held; reports the actions they map to through the project's `input` map |
| `play.screen` | query | Draw the running game's view (3D frame and HUD) at `width`x`height` and return it as a PNG |
| `play.keep` | action | Keep a component's running value: written to the scene on Stop as an undoable `entity.set` by whoever kept it |
| `scripts.reload` | action | Compile the scripts with Roslyn; while playing, swap the code in between ticks. A failed compile keeps the running code |
| `scripts.status` | query | The last compile's errors and warnings, the generation, and how many script load contexts are alive |
| `build.cook` | action | Cook the project into `data.kpak` (content addressed; only changed assets re-cook) |
| `build.run` | action | Build the game: scripts, cook, NativeAOT exe, copy to `Builds/`, smoke run with no .NET on PATH. Background; `wait` to block |
| `build.status` | query | The running or last build: step, log tail, exe, smoke run report, or why it failed |
| `report.last` | query | The newest `.kreport` from the last build (or a folder) |

Saving a script while the editor runs recompiles it at once; while playing, the new code swaps in.

## Tools (M6: multiplayer)

The editor hosts a listen server (the host's game is the server, as in Cosmic Shore). Its own player is copy 0; up to
three extra local copies test multiplayer on one PC; AI players run inside the host; people over the internet join
through a relay by room code. None of these change the scene, so they are not commands.

| Tool | Kind | What it does |
|---|---|---|
| `net.session_start` | action | Host: people and AI seats (or a `.knettest` plan's roster), extra copies, a relay or LAN port, logs; `game` picks the scene's own net game (`auto`, the default) or the `sandbox` |
| `play.clients` | action | Test alone: the editor's player plus 0 to 3 bot-driven copies and AI seats, in the scene's own net game (Overland in `overland.kscene`) or the sandbox; focused copy 60 fps, others `background_fps` (0: no drawing). The menu bar's **Together** button runs it with 1 copy and 2 AI seats |
| `net.session_stop` | action | The host quits: everyone is told, the match ends, logs close |
| `net.state` | query | Seats, players (AI and held seats marked), copies (phase, driver, fps, round trip, corrections), room code, run folder |
| `net.step` | action | Run session ticks now, without waiting on real time |
| `net.focus` | action | Hand the pad and 60 fps to another copy; the copy left behind gets a bot |
| `net.client_spawn` | action | Add bot-driven copies playing a `.kbot` (3 copies at most) |
| `net.ai_add`, `net.ai_remove` | action | Fill or close an AI seat |
| `net.conditions` | action | Latency, jitter and loss on a copy's link |
| `net.server_restart` | action | The host quits and reopens from its save; copies rejoin their seats (M7 recovery) |
| `net.logs_collect` | action | List the run's `.knetlog` files, or copy them to a folder |
| `nettest.judge` | action | Judge a run against its plan; writes `report.md` and `verdict.json` |

While a match runs, `play.input` holds keys and pad controls for the focused copy, as it does in play.

A game offers a net game with `[assembly: KotoNetGame(typeof(Kit), "Component")]`: when the open scene has an entity
with that component, `net.session_start` and `play.clients` host that kit (built from the component's JSON) instead
of the sandbox. The kit may also give AI pilots (`CreateAi`), map the person's input (`Pad`), drive bot copies
(`IClientBot`) and draw a copy (`CreateView`, an `INetView`).

## Tools (sessions)

The editor runs several sessions at once on one project. Each has its own scene, undo history, play, multiplayer test,
Claude and MCP server (the first on the usual port, later ones on free ports), and every session runs every frame;
the focused one is drawn and gets the keyboard and pad. A scene is open in one session at a time: `scene.open`,
`scene.save` and `session.open` refuse a scene another session has. At most 8 sessions.

| Tool | Kind | What it does |
|---|---|---|
| `session.list` | query | Every session: number, scene, unsaved changes, playing, the net game it hosts, MCP endpoint, whether it has a Claude |
| `session.open` | action | Open a new session on a scene (or a new empty scene) and give it focus |
| `session.focus` | action | Draw a session and give it the keyboard and pad; the others keep running |
| `session.close` | action | Close another session (its Claude, play and match stop); refuses unsaved changes unless `discard`, refuses itself, and the last one stays |

## Later

| Area | Tools | Milestone |
|---|---|---|
| `graph.*` | get, edit_node, connect, render | M3 (Krieger graphs to WGSL, after the renderer's first slice) |
| `physics.*` | get, set, step, debug_draw, bars | M4 |
| `test.*`, `profile.*` | run bars from the editor, frame and tick profiles | after M5 |
| `net.*` on the game's other scenes | the yard and the labs as net games (Overland is one already) | after the prototype |

The judge is also a command-line tool, `engine/tools/KotoNetTest` (`nettest judge`, `nettest rehearse`).

Add tools here as they land, with one line each on what they do.
