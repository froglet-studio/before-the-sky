# Before the Sky — working notes for Claude Code

**Froglet's first rule (LOCKED, Garrett, 2026-12-12; outranks everything else):** the canon of the Hypersea is
Froglet's. Code is open (MIT), fan works are welcome and their makers never need to fear trouble, but the Hypersea's
story, world, characters, names and marks (Tumult, its countries, pilots, foes and every other name in the setting) are
Froglet's alone: never put them under an open license (no Creative Commons, no CC0, no MIT on lore), keep unreleased
canon out of public repos, and nothing a player, tester or session writes is canon until Froglet's final canon gate says
so. Full text, said once for every Froglet repo:
[Cosmic Shore `Docs/Canon/OWNERSHIP.md`](https://github.com/froglet-studio/Cosmic-Shore/blob/bleeding-edge/Docs/Canon/OWNERSHIP.md).
When a change would break it, stop and ask Garrett.

Start with [docs/HANDOFF.md](docs/HANDOFF.md) (state, checks, next ideas), then [docs/VISION.md](docs/VISION.md) (where the game
is going), [docs/ENGINE.md](docs/ENGINE.md) (what the engine needs), [README.md](README.md) and [docs/DESIGN.md](docs/DESIGN.md). Run `npm run check` before calling a change done.

## Koto Engine (`engine/`, `game/`)

Koto is Froglet's own engine for this game, in C# 14 on .NET 10. The browser prototype (`src/`, `checks/`, `tools/`)
stays as it is until its sim is ported.

**Engine rules**
- Read [docs/koto/ARCHITECTURE.md](docs/koto/ARCHITECTURE.md) first; never break its three rules.
- The sim and physics never touch the window, GPU, editor, network or files.
- Every scene or asset change is a command; add its MCP tool in the same change ([docs/koto/TOOLS.md](docs/koto/TOOLS.md)).
- Run `dotnet build`, `dotnet test` and `dotnet format --verify-no-changes`, and `npm run check`, before calling
  anything done. Add a bar for each new system.
- Log each decision in [docs/koto/DECISIONS.md](docs/koto/DECISIONS.md). Formats and schemas are in
  [docs/koto/FORMATS.md](docs/koto/FORMATS.md).
- Package versions live only in `Directory.Packages.props`; shared build settings only in `Directory.Build.props`.

**Canon rules**
- Froglet's first rule, at the top of this file, stays there unchanged.
- Canon names, characters, places, story and lore go only in `canon/` (the Froglet Atlas, a private submodule that may
  be absent), never in `engine/`, `game/` or `docs/` of this public repo.
- Public code refers to canon content by GUID or path, not by name; tests use non-canon scenes in `game/test-scenes/`.
- Edit scenes and prefabs through the editor's MCP tools when it runs; by hand only when it doesn't, then validate
  against the schema (`dotnet test` does it).
