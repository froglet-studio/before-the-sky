# Koto's test loop: from a change to playing it

How a change to Koto or the game gets in front of someone with a pad, fastest first. The aim (Garrett, 2026-12-14) is a
tight loop driven from the Froglet Atlas: pick a change there, play it at once, say what to change, play again.

## 1. Every pull request is a build you can play

CI (`.github/workflows/koto.yml`) builds every push. A green push to the branch of an open pull request publishes
the pre-release `koto-pr-<number>`, replaced on every push; once the PR closes, the next publish deletes it. `main`
publishes `koto-latest` the same way. A branch's first push, made before its PR is opened, has no build until the next
push. Each holds:

| File | What it is |
|---|---|
| `KotoSetup.exe` | The editor and the branch's project. A PR build puts its project in `Documents\Koto\before-the-sky-pr-<number>`, beside your own, so trying a branch never touches your project. The editor is one install: the last KotoSetup you ran. `HKCU\Software\Froglet\Koto` says which (`Channel`, `Project`, `Version`). |
| `Game-win-x64.zip` | Game.exe and its cooked data: unzip and run, no install: `Game.exe --scene scenes/yard.kscene`. The scenes are `overland`, `toybox` (build, drive and smash contraptions), `yard` (lines and charge), `vessels` (vessel kits) and `land` (living land). |
| `scenes.txt` | The scenes in that build, one path a line (also inside the zip); the Hub offers them. |

Links: `https://github.com/froglet-studio/before-the-sky/releases/tag/koto-pr-<number>` (or `koto-latest`), and the
files under `.../releases/download/<tag>/<file>`.

## 2. From the Froglet Hub

The Hub's Engines tab (froglet-tools, `hub/`) lists `koto-latest` and every `koto-pr-*` build: **Play** downloads a
build's Game.exe and runs the scene you pick; **Install** runs that build's KotoSetup; **Open editor** opens the
installed build on its own project.

## 3. Inside the editor

The editor is already a live loop: saving a script recompiles it and swaps the code into the running game between
ticks; a scene file that changes on disk reloads when it has no unsaved edits; Claude (the editor's Claude panel, or
any Claude Code on the PC through MCP at `127.0.0.1:47800/mcp`) can open scenes, edit entities, hold pad controls and
take screenshots while you play (`docs/koto/TOOLS.md`). An engine change (`engine/src`) needs a new editor, so that
one goes through a build (1).

Several pieces of work at once: the Sessions list on the left opens another scene in a session of its own (`+`), with
its own Claude, history and play, and every session keeps running while you look at another. Claude can do the same
with `session.open`. Window > Developer options brings back the hierarchy, inspector and the other hand-editing panels.

## 4. Multiplayer on one PC

Open `scenes/overland.kscene` and press **Together** in the menu bar, beside Play: the editor hosts the real game with
you in seat one, a second copy driven by a bot and two AI riders, all on one map through the netcode, with the same
keys and pad as single play (click the Game panel to give it the keyboard). The copy names beside **End Together** hand
your pad to another copy.
Claude can start the same with `play.clients` (`{"copies":1,"ai":2}`) and read corrections and round trips with
`net.state`. People on other PCs join with Game.exe once it can host and join (not yet).

## What is still missing

- Starting a change from the Atlas itself: an Atlas card that opens a Claude thread on a branch, then shows its build
  in the Hub when CI is green.
- Applying a PR's game changes to an editor that is already open, without reinstalling (a `git` checkout of the
  branch the editor watches).
