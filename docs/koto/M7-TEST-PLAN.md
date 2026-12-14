# Koto Engine: the M7 multiplayer test plan

The prototype is done when this test passes. Koto's multiplayer is player hosted, as in Cosmic Shore: one player's
game hosts, the others join through a relay, and the host runs the AI players. This page says what the test is, who plays it, what M6 must log, how a
run is judged, and what is still open. The machine-readable plan is `game/nettest/m7.knettest`; the judge reads a run's
logs against it and writes the report. Everything here is ready before M6: the scene, the plan, the bots, the log
format, the judge, the report and a rehearsal that exercises them end to end.

## The eight criteria

From the spec's roadmap ("The prototype is done when this test passes"). Each has a check in `Koto.NetTest/Judge.cs`
and a number in the plan file, so a threshold changes in the plan, not in code.

| # | Criterion | How the judge decides it | Evidence (log lines) |
|---|---|---|---|
| 1 | Eight players in one session hosted by a player's game (the spec said a dedicated Linux server; changed to player hosting, see Decided): people in KotoEditor play mode and on a built Game.exe, AI players run by the host, at least four people, at least three PCs, two of them over the internet or a relay | Counts connected clients by app, person or bot, PC and link, plus the host's AI players; the host is a player's editor or Game.exe whose own player joins over loopback; every Game.exe has a build id; no PC over one editor and three copies | `hello` from each process, the host's `join` lines |
| 2 | Each player drives or walks, digs and raises; liquid fills the trench; a three-joint contraption breaks under load; a 0.4x body runs beside normal ones | Every player logged `dig`, `raise` and `drive` or `walk`; the server logged `trench_filled`, `contraption_broke` with 3 joints, and a `clock_probe` whose distance ratio is 0.4 within 2% | `act` |
| 3 | Two clients at 120 ms round trip and 2% loss; their shots at moving targets land when they looked like hits | Two clients had those conditions injected and measured them (median RTT, mean loss); each fired at least 20 shots that looked like hits; the server counted at least 95% of them | `hello.conditions`, `net`, `shot` (client), `hit` (server) |
| 4 | 30 minutes with no desync: every chunk hash matches on all eight; no client corrected more than once a second | Main session at least 30 min; every client hash equals the server's for the same tick and chunk; no client goes over 60 s without a hash (time away excused); no second with more than one correction | `hash`, `net.corrections` |
| 5 | 60 fps at 1080p on the minimum GPU for every client | Each person's client (with `peopleOnly`, any bot client is not counted): its merged frame-time histogram has p95 at most 16.7 ms, at 1920x1080, on a GPU flagged minimum spec | `frames`, `hello` |
| 6 | The host quits mid-session and reopens it from its save: the world comes back with every edit; a dropped player rejoins within 10 s, AI holding their seat meanwhile | World hash at `restart down` equals `restart up`; every player back within 10 s of `up`; at least one deliberate drop, back within 10 s | `restart`, `drop`, `join` |
| 7 | The same server then holds 64 bot clients within the bandwidth budget | 64 bots joined in the load phase, 64 connected at once, for 5 min; the busiest bot averages at most 256 kbit/s down and no second goes over 512 | `phase load`, `join`, `net.downKbps` |
| 8 | Claude started the session through MCP, collected every report and wrote the test report | The server says it was started by `mcp`; every planned player left a log; the report is the judge's output, which Claude runs | `hello.startedBy` |

A criterion is PASS, FAIL, or NO EVIDENCE (a step was skipped or not logged). Only eight PASSes pass the test.

## Who plays (the plan's roster)

The host chooses the seats on a host page: people or AI. Each person plays one copy on their own PC, either the
editor in play mode or a Game.exe the editor built (the two behave the same over the internet). AI players are owned
and run by the server, inside the game like any other character, and synced to everyone; they need no window, copy
or connection. They play `.kbot` scripts through the same `BotBrain`, hosted on the server.

| Id | App | Player | PC | Link | Notes |
|---|---|---|---|---|---|
| p1 | KotoEditor | person | A | LAN | Shombith, in play mode |
| p2 | KotoEditor | person | B | internet | a second person in the editor |
| p3 | Game.exe | person | C | internet | 120 ms, 10 ms jitter, 2% loss injected |
| p4 | Game.exe | person | D | internet | 120 ms, 10 ms jitter, 2% loss injected |
| ai1, ai2, ai4 | AI | server | | | `m7-player.kbot` |
| ai3 | AI | server | | | `m7-gunner.kbot` |
| host | p1's KotoEditor | | A | | runs the session; p1 plays on it over loopback |

Four people on four PCs, four AI players. Seats are the host's choice: eight people and no AI passes the same way.
p3 and p4 are the two lagged shooters for criterion 3. The 64-player load test (criterion 7) is the one place that
needs real connections, because it measures each connection's bandwidth: one headless program with no windows opens
all 64 bot connections.

## The scene

`game/nettest/m7-yard.kscene` (non-canon; it uses mechanical names only; it sits beside the plan rather than in `test-scenes/`, whose bars count its files). A 128 m land patch with liquid, eight
spawn points in a ring, a trench zone with a liquid source at its end, a ramp zone, a three-arm contraption
(`m7-contraption.kprefab`, three breakable hinges) under a 1.2 t weight that drops on cue, a pair of clock-probe
bodies (0.4x and 1x, same push), and three targets on a 6 m circle at 4 m/s. Components the engine doesn't have yet
(`Land`, `Liquid`, `Joint`, `Body`, `TestZone`, `ClockProbe`, `MovingTarget`, `SpawnPoint`, `NetReplicated`) are kept
as JSON until M4 and M6 type them; their fields are a first guess for those milestones to adjust.

## The run sheet

1. Build: `KotoEditor --build` for win-x64. Copy Game.exe to PCs C and D. Start the relay if the PCs can't reach A
   directly.
2. Start: Claude calls `net.session_start` with `game/nettest/m7.knettest` (criterion 8). p1's editor hosts; it writes
   `phase main` and adds the four AI players from the plan; p1 starts play mode in the editor on A.
3. People join: p2 in the editor on B, p3 on C, p4 on D. Claude applies p3's and p4's conditions
   (`net.conditions`).
4. Minutes 0 to 10: everyone drives or walks, digs the trench and raises the ramp. When the trench is dug, the liquid
   source opens. Drop the weight on the contraption. The clock probes are pushed at the start.
5. Minutes 10 to 20: p3 and p4 shoot at the targets (at least 20 hits each that look right on screen).
6. Minute ~16: pull p3's network for a few seconds (drop and rejoin).
7. Minute ~23: the host quits and reopens the session from its save (Claude can do it with a `net.*` tool);
   everyone reconnects.
8. Play on to minute 31. Everyone leaves; the server writes `phase load`; Claude starts the headless load program with 64
   bot connections for 5 minutes.
9. Claude collects every `.knetlog` into one run folder and runs `nettest judge game/nettest/m7.knettest <run>`, then
   reads `report.md` back to the team.

## What M6 must provide

The kit has no transport; M6's net layer plugs into it at three points.

- **Logs:** the server and every client open a `NetLogWriter` (`Koto.NetTest`) on `<run>/<participant>.knetlog`
  (the server's file may be split by restart, as `server-1`, `server-2`) and write the lines in FORMATS.md: `hello`
  first; `net` and `frames` each second; `hash` every 10 s for each chunk the client holds plus `liquid`; `act` when a
  player starts driving or walking, digs, raises or fills; `shot` per shot and the server's `hit` verdict; the server's
  `join`, `drop`, `leave`, `restart` and `phase` lines; and the server's `trench_filled`, `joint_broke`,
  `contraption_broke` and `clock_probe` lines. `t` is the server's session clock.
- **AI players:** the server owns them. For each, it implements `IBotHost` over the server's world (`Observe`, then
  `Apply` as that player's input) and calls `BotRunner.Tick` once per tick; it logs `join` with `ai: true` and the
  player's `act` lines with `who`. The host page chooses how many seats are AI.
- **Load bots:** a headless program (no window, no rendering) opens many client connections, each running a `.kbot`
  through `IBotHost` over its own predicted world, and writes one `.knetlog` per connection.
- **Tools:** `net.session_start` (with a plan), `net.client_spawn` (bots by script), `net.conditions`, a server restart,
  and a way to gather the logs into one folder. A `nettest.judge` MCP tool can then wrap the judge.

## Try it now

```
dotnet run --project engine/tools/KotoNetTest -- rehearse game/nettest/m7.knettest /tmp/m7-run
dotnet run --project engine/tools/KotoNetTest -- judge game/nettest/m7.knettest /tmp/m7-run
dotnet run --project engine/tools/KotoNetTest -- rehearse game/nettest/m7.knettest /tmp/m7-bad desync
```

A rehearsal is synthetic: it writes the logs a passing (or deliberately broken) run would write, so the format, the
judge and the report are tested before M6 exists. Its report says so at the top. `nettest faults` lists the faults.

## Decided

- **Peer to peer, player hosted (Shombith, Dec 13):** as in Cosmic Shore, one player's game (editor or Game.exe)
  hosts the session and everyone else joins it, through a relay so nobody opens ports, and there are no servers to
  rent. The host's own player joins its session over loopback. There is no host migration: when the host leaves, the
  others return to the menu and the party stays together. When a player drops, AI takes their seat until they
  reclaim it by player id. The same session code can still run headless as a dedicated server later (the plan's
  `server.mode: dedicated`), but nothing in M7 needs one.
- **Relay (Shombith, Dec 13):** a free cloud machine if one fits. Oracle Cloud's Always Free Ampere A1 (2 ARM cores,
  12 GB, 10 TB of outbound data a month) does; Google's free e2-micro allows only 1 GB a month. Oracle may reclaim an
  Always Free machine that sits idle for a week. Without a relay, players on the same LAN or with an open port join
  directly.
- **Playing with people vs testing on one PC (Shombith, Dec 13):** playing with others needs no extra copies: each
  person runs one editor or one built Game.exe, and anyone with the game joins a server by its address. Testing a
  multiplayer feature alone is different: like Unity's Multiplayer Play Mode, the editor starts you plus up to three
  more copies on your PC (`play.clients`, M6; at most one editor and three copies), to see what each player sees.
  The copy you control gets the GPU at 60 fps; background copies drop to about 30 fps or stop drawing; switching
  to a copy hands it the 60 fps and hands the one you left to a bot.
- **AI players (Shombith, Dec 13):** as in Cosmic Shore, the host owns the AI players; the server runs them in the
  game and syncs them like any other character. They are not separate copies or connections.

## Open questions

- **Which PCs and networks:** the plan needs three client PCs, two of them reaching the server over the internet.
  Who plays on B and C?
- **"Corrected more than once a second":** the judge reads it as "no one-second window has more than one correction".
  A looser reading is "at most one per second on average".
- **Minimum GPU:** criterion 5 needs it named (the spec suggests RTX 2060 or RX 6600 class).
