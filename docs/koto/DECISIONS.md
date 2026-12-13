# Koto Engine: decisions

One line per decision, newest last. Who decided, and why when it isn't obvious.

- 2026-12-13 · Shombith · The engine is Koto Engine, a standalone Windows editor (`KotoEditor.exe`) with Claude built in. Unity and Unreal are out.
- 2026-12-13 · Shombith · Koto lives in this public repo as `engine/` and `game/`. Canon stays in the Froglet Atlas's private repo, mounted at `canon/` when present. No code from Amoebius or Cosmic Shore. Garrett is OK with the layout.
- 2026-12-13 · Shombith · Prototype is done when an 8-player multiplayer test runs in the editor or from a build it made.
- 2026-12-13 · M0 · C# 14 on .NET 10 LTS. `global.json` pins SDK 10.0.100 with `latestFeature` roll-forward, so any 10.0.1xx SDK builds it.
- 2026-12-13 · M0 · Tests use xunit v3 on Microsoft.Testing.Platform (`global.json` opts in): the .NET 10 SDK no longer runs xunit v3 through VSTest, so Microsoft.NET.Test.Sdk and xunit.runner.visualstudio are not used.
- 2026-12-13 · M0 · The command bus is its own project, `Koto.Commands`, not part of `Koto.Sim`: it serves the editor and tools, and rule 1 keeps the sim free of them.
- 2026-12-13 · M0 · Schemas are validated with JsonSchema.Net in `Koto.Formats.Tests`, a test project the day-one tree didn't list. Schema `$id`s use `https://froglet-studio.github.io/before-the-sky/schemas/` as a base; nothing is served there yet.
- 2026-12-13 · M0 · Setting names stay out of formats: the physics field for the game's energy layer is `fieldResponse`, not its in-world name.
- 2026-12-13 · M0 · Git LFS rules cover `.glb .png .exr .wav .bank` under `game/` and `engine/` only, so the prototype's existing `assets/` stay plain git files.
- 2026-12-13 · M0 · `engine/tools/fetch-wgpu.ps1` and the wgpu step in CI wait for the triangle in M1, which is the first thing that needs wgpu-native.
- 2026-12-13 · M0 · CI actions are pinned by commit: actions/checkout v7.0.1, actions/setup-dotnet v6.1.0.
