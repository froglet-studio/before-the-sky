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
- 2026-12-13 · M1 · Koto.Math matches V8 to the bit, not the C library: sin, cos, tan, atan, atan2, acos, exp, expm1 and tanh are ported from fdlibm (as V8 ships it, Sun's permissive notice kept), hypot follows V8's algorithm, round is JS's. `System.Math` is used only where it is exact (sqrt, floor, abs). Checked against Node over 300,000 inputs, and in `MathBars`.
- 2026-12-13 · M1 · The prototype's sim is ported into `game/scripts/Sim` (game code, not engine), keeping the JS's structure so the two can be compared line by line. It is checked by trace parity: every run the 54 bars play (about 1,100 missions and expeditions) reaches the JS sim's state hash on every tick.
- 2026-12-13 · M1 · No canon in the port: pilots, foes, bosses and ally cards get mechanical ids (`Pilot.Charge`, `FoeType.Heavy`, `allyMass`...). The trace tool maps the prototype's keys to them, so no setting name reaches `engine/`, `game/` or the golden files.
- 2026-12-13 · M1 · The JS prototype stays in `src/`, `checks/`, `tools/` after the port: it writes the golden traces, and moving it is a rename best done in its own change.
- 2026-12-13 · M1 · ECS: a `World` of generation-checked handles and sparse-set stores. Queries visit entities in ascending slot order and freed slots are reused lowest first, so the same operations always give the same order (rule 1).
- 2026-12-13 · M1 · Components that no C# type claims yet are kept as their JSON (`DataComponents`), so loading and saving lose nothing while systems arrive. `Transform` is typed.
- 2026-12-13 · M1 · A prefab's entity placed by an instance gets a GUID derived from the instance's GUID and its own (FNV-1a, shaped as a version 8 GUID), so a scene always loads to the same ids and overrides can name prefab entities.
- 2026-12-13 · M1 · Saving writes one canonical form (fixed key order, two-space indent, defaults left out): saving a loaded file is a fixed point.
- 2026-12-13 · M1 · wgpu-native v29.0.0.0, through our own bindings for the slice of `webgpu.h` Koto uses (`Koto.Gpu/Native.cs`), not Silk.NET: Silk.NET's WebGPU bindings follow an older header. `fetch-wgpu.ps1` pins the release and checks SHA-256 hashes taken when it was first fetched (the release publishes none).
- 2026-12-13 · M1 · The window is plain Win32 (`Koto.Platform`), no GLFW or SDL: Koto ships on Windows, and other hosts run headless.
- 2026-12-13 · M1 · The triangle bar draws off screen and reads the pixels back. CI sets `KOTO_REQUIRE_GPU=1` so it cannot skip there; elsewhere a machine with no wgpu-native or adapter skips it. A machine with no GPU can use Mesa's software Vulkan (`mesa-vulkan-drivers`) on Linux, or WARP on Windows.
- 2026-12-13 · M1 · The base library's pure parts (System.Runtime, Collections, Memory, Linq) count as "base library" for rule 1's bars; I/O, network, threads and console do not.
