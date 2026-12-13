# Koto Engine: commands and MCP tools

Every change is a command (rule 3 in [ARCHITECTURE.md](ARCHITECTURE.md)). The editor's MCP server (M2, at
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

## Status

M0 ships the bus, the registry and their bars, with no real commands yet. The tool areas planned in the spec:

| Area | Tools | Milestone |
|---|---|---|
| `project.*` | open, info, search, settings.get / set | M2 |
| `scene.*` | open, save, query, hash | M2 |
| `entity.*` | create, delete, get, set, reparent, find | M2 |
| `prefab.*` | create, instantiate, apply, revert, overrides | M2 |
| `asset.*` | import, move, rename, refs, validate | M2 |
| `undo.*` | undo, redo, journal | M2 |
| `view.*`, `log.*` | screenshot, golden_diff, camera.set; read, clear | M2 |
| `graph.*` | get, edit_node, connect, render | M3 |
| `physics.*` | get, set, step, debug_draw, bars | M4 |
| `play.*`, `build.*`, `test.*`, `profile.*` | play and builds | M5 |
| `net.*` | session_start, client_spawn, conditions, stats, hashes | M6 |

Add a row's tools here as they land, with one line each on what they do.
