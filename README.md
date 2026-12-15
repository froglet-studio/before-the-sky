# Before the Sky

Tumult as a vehicular action game: drive a buggy across a living valley, light every signal post before
nightfall, and be out of the foes' marks (or in the air) when the drum falls every sixth second. Dice rolled
each beat pay for a boost and four element casts.

```
npm install            once (three.js is vendored; this installs playwright-core for the page checks)
npm run check          every bar: calibrated physics, sim cost, winnable and not trivial (node checks/all.js)
npm run build          → dist/index.html and dist/assets/ (dist/artifact.html is the claude.ai page body)
npm run dev            build and serve dist/ at http://localhost:5180
node checks/play.js 3 20 echo     the autopilot plays 20 tier 3 missions as Echo
node tools/shot.js out            headless screenshots of the title, briefing and driving; fails on console errors
node tools/shot-auto.js out 2     watch the autopilot play in the real page (#autopilot)
```

`docs/HANDOFF.md` is the place to start (state, checks, next ideas). `docs/VISION.md` is where the game is going and `docs/ENGINE.md` what Froglet's own engine needs for it. `docs/DESIGN.md` has the pillars, the bars and what was tried and dropped. `assets/README.md` says where every
picture and sound comes from.

### Koto Engine

Froglet's own engine for the game is being built in `engine/` and `game/` (C# 14, .NET 10 SDK). Its rules and docs
are in `docs/koto/`.

To use it on Windows with no setup, download
[KotoSetup.exe](https://github.com/froglet-studio/before-the-sky/releases/download/koto-latest/KotoSetup.exe) (rebuilt
from `main` by CI) and run it: it installs the editor, the project and what they need, and puts Koto Engine in the
Start menu. How it is made: `engine/installer/`. Every open pull request has its own build too, `koto-pr-<number>`
(the KotoSetup.exe and a no-install Game-win-x64.zip), so a branch can be played before it merges; the Froglet Hub's
Engines tab lists them. The whole loop: [docs/koto/TEST-LOOP.md](docs/koto/TEST-LOOP.md). To work on the engine itself:

```
pwsh engine/tools/fetch-wgpu.ps1      wgpu-native, once (engine/tools/fetch-wgpu.sh on Linux)
dotnet build           the solution, Koto.slnx
dotnet test            the engine's bars, the prototype's 54 bars in C#, and trace parity with the JS sim
dotnet format --verify-no-changes     style check, as CI runs it
dotnet run --project engine/samples/Triangle          a window with the wgpu triangle (Windows)
dotnet run --project engine/editor/KotoEditor -- --project game     the editor, KotoEditor.exe (Windows)
dotnet run --project engine/editor/KotoEditor -- --project game --screenshot editor.png     one frame to a PNG, any OS
```

The editor serves its tools over MCP at `127.0.0.1:47800/mcp`, and its Claude panel runs your own Claude Code
against them. Tools and flags are in `docs/koto/TOOLS.md`.

## Map

```
src/sim/     the deterministic sim, no DOM: core maths, the land, the craft, the mission, the autopilot
src/view/    three.js: the land drawn as a board, models, effects, camera
src/ui/      input (keys, gamepad, touch), sound, HUD, menus, the loop
checks/      the bars, run in Node
tools/       build, dev server, headless page checks
```

## Name

The game was called *Tumult: Overland* while it was a prototype (December 2026); it is now **Before the Sky**.
The browser storage keys keep their old `overland_` prefix so testers' records, goals and settings carry over.

## Copyright and License

Copyright 2026 Froglet Inc. The MIT license covers the code. The Hypersea's story, world, places, characters, names and
logos, Tumult's included, are © Froglet Inc., all rights reserved, and are not licensed by this repository. Fan art,
fiction, videos and mods are welcome: make them, share them, and don't worry. They are yours, and they are not canon;
only Froglet decides what is canon. Details:
[Froglet's canon rule](https://github.com/froglet-studio/Cosmic-Shore/blob/bleeding-edge/Docs/Canon/OWNERSHIP.md).
