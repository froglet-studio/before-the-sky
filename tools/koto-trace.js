/* Koto trace: the JS sim's golden record, for trace parity with the C# port in game/scripts/Sim.

     node tools/koto-trace.js            write game/tests/BeforeTheSky.Tests/traces/golden.json
     node tools/koto-trace.js mission <seed> <tier> <pilot> [kind] [vehicle]   print one mission's tick hashes

   Every run the bars play (checks/physics.check.js, checks/game.check.js) is replayed here, and its state is hashed
   every tick: FNV-1a 32 over the IEEE-754 bytes of a fixed list of numbers (stateWords below, mirrored in C# by
   TraceHash). The C# bars replay the same runs and must reach the same hashes bit for bit.

   The public repo holds no canon names (CLAUDE.md), so this file writes neutral ids: pilots and foes by what
   they do, never by name. */
"use strict";
const fs = require("fs");
const path = require("path");
const TO = require("../checks/load.js");
const DT = 1 / 120;

// prototype key -> neutral id (the C# enums' names)
const PILOT = { rosh: "Charge", nedira: "Mass", echo: "Space", ekora: "Time" };
const JS_PILOT = Object.fromEntries(Object.entries(PILOT).map(([k, v]) => [v, k]));

/* ── the hash ── */
const f64 = new Float64Array(1);
const u8 = new Uint8Array(f64.buffer);
function add(h, x) {
  f64[0] = x;
  for (let i = 0; i < 8; i++) {
    h ^= u8[i];
    h = Math.imul(h, 16777619);
  }
  return h >>> 0;
}
const FNV0 = 2166136261;
function craftWords(h, c) {
  for (const v of [c.p, c.v, c.q, c.w]) for (const x of v) h = add(h, x);
  h = add(h, c.boost || 0);
  h = add(h, c.air || 0);
  return h;
}
function missionWords(h, m) {
  h = craftWords(h, m.craft);
  for (const x of [m.t, m.hull, m.score, m.shards, m.od, m.beat.t, m.beat.n, m.clock, m.hops])
    h = add(h, x);
  h = add(h, m.held.length);
  h = add(h, m.zones.length);
  h = add(h, m.uid);
  for (const k of ["place", "dice", "foes", "stunt", "weather", "spire", "relic", "rig", "pod"])
    h = add(h, (m.rngs[k] || 0) >>> 0);
  for (const f of m.foes) {
    h = add(h, f.id);
    h = add(h, f.x);
    h = add(h, f.z);
    h = add(h, f.hp);
    h = add(h, f.alive ? 1 : 0);
  }
  return h;
}
const card = (k) => (k.startsWith("ally_") ? "ally" + PILOT[k.slice(5)] : k);
const hex = (h) => (h >>> 0).toString(16).padStart(8, "0");

/* ── runners: each returns the chained hash over every tick, and what the bars read ── */
function craftRun(spec, pos, yaw, land, input, secs, h, setup) {
  const c = TO.Craft.make(spec, pos, yaw);
  if (setup) setup(c);
  for (let i = 0; i < Math.round(secs / DT); i++) {
    TO.Craft.step(c, land, typeof input === "function" ? input(i) : input, DT);
    h = craftWords(h, c);
  }
  return { c, h };
}
function physics() {
  const out = [];
  const rec = (name, r) => out.push({ name, hash: hex(r.h) });
  rec("fall", craftRun({}, [256, 100, 256], 0, TO.Land.flat(-1000), {}, 1, FNV0));
  for (const [vk, spec] of Object.entries(TO.Craft.VEHICLES)) {
    rec(`${vk}.sag`, craftRun(spec, [256, 1, 256], 0, TO.Land.flat(0), {}, 6, FNV0));
    rec(`${vk}.top`, craftRun(spec, [256, 1, 20], 0, TO.Land.flat(0), { throttle: 1 }, 41, FNV0));
    rec(`${vk}.brake`, craftRun(spec, [256, 2.5, 256], 0, TO.Land.flat(0, 15), { throttle: 0 }, 12, FNV0));
    rec(
      `${vk}.energy`,
      craftRun(spec, [256, 3, 256], 0.3, TO.Land.flat(0), { throttle: 0 }, 20, FNV0, (c) => {
        c.w = [0.6, 0.4, 0.8];
        c.v = [1.5, 0, 2.5];
      }),
    );
  }
  const land = TO.Land.make(5);
  const weave = craftRun({}, [256, land.h(256, 256) + 1.5, 256], 0, land,
    (i) => ({ throttle: 1, steer: Math.sin(i * 0.01), handbrake: i % 600 < 40 }), 60, FNV0);
  rec("weave", weave);
  return { runs: out, weaveHash: TO.hash({ p: weave.c.p, v: weave.c.v, q: weave.c.q }), landSum: land.sum ? land.sum() : null };
}

function playMission(opts, limitTicks, marks) {
  const m = TO.Mission.make(opts);
  const b = TO.Bot.make();
  let h = FNV0;
  const at = [];
  let n = 0;
  while (!m.over && n < limitTicks) {
    TO.Mission.step(m, TO.Bot.input(b, m, DT), DT);
    n++;
    h = missionWords(h, m);
    if (marks && n % marks === 0) at.push(hex(h));
  }
  return { m, n, h, at };
}
const rec = (r) => ({ hash: hex(r.h), ticks: r.n, won: r.m.won, beat: r.m.beat.n, wave: r.m.wave || 0 });
const neutral = (o) => Object.assign({}, o, { pilot: PILOT[o.pilot] });

function missions(SEEDS) {
  const suites = {};
  const pilots = Object.keys(TO.Mission.PILOTS);
  const suite = (name, list, limit) =>
    (suites[name] = list.map((o) => Object.assign(neutral(o), rec(playMission(o, limit)))));
  const L400 = 120 * 400;
  const L240 = 120 * 60 * 4;
  for (const tier of [1, 3])
    suite(`tier${tier}`, pilots.flatMap((pilot) => range(SEEDS).map((s) => ({ seed: s, tier, pilot }))), L400);
  const N = Math.max(2, Math.round(SEEDS / 2));
  suite("convoy", pilots.flatMap((pilot) => range(N).map((s) => ({ seed: s * 7 + 1, tier: 2, pilot, kind: "convoy" }))), L240);
  for (const tier of [1, 3])
    suite(`rally${tier}`, pilots.flatMap((pilot) => range(N).map((s) => ({ seed: s * 5 + 2, tier, pilot, kind: "rally" }))), L400);
  suite("vehicles", Object.keys(TO.Craft.VEHICLES).flatMap((vehicle) =>
    range(16).map((s) => ({ seed: s, tier: 3, pilot: "rosh", vehicle }))), L400);
  suite("survive", pilots.flatMap((pilot) => range(5).map((s) => ({ seed: s, tier: 2, pilot, kind: "survive" }))), 120 * 900);
  return suites;
}
const range = (n) => Array.from({ length: n }, (_, i) => i + 1);

// the expedition, as the bars play it (checks/game.check.js haven())
function haven(r, hard) {
  if (hard) TO.Run.road(r, 1);
  if (!TO.Run.resolve(r, 0)) TO.Run.resolve(r, 1);
  while (r.hull < 0.6 * TO.Run.maxHull(r) && TO.Run.buy(r, "mend"));
  TO.Run.buy(r, "second");
  while (r.offer) TO.Run.choose(r, 0);
}
function expedition(pilot, seed, heat, hard) {
  const r = TO.Run.make({ pilot, seed, heat });
  const legs = [];
  const havens = [];
  while (!r.over) {
    const m = TO.Mission.make(TO.Run.missionOpts(r));
    const b = TO.Bot.make();
    let h = FNV0;
    let n = 0;
    while (!m.over && n++ < 120 * 60 * 4) {
      TO.Mission.step(m, TO.Bot.input(b, m, DT), DT);
      h = missionWords(h, m);
    }
    legs.push(hex(h));
    TO.Run.finish(r, m);
    if (!r.over) {
      havens.push({ shards: r.shards, hull: r.hull, offer: (r.offer || []).map(card), event: r.event ? r.event.k : null });
      haven(r, hard);
    }
  }
  return { pilot: PILOT[pilot], seed, heat, hard: !!hard, won: r.won, legs, havens, hull: r.hull, shards: r.shards, taken: r.taken.map(card) };
}
function expeditions(SEEDS) {
  const EXP = Math.max(4, Math.round(SEEDS * 0.8));
  const H = Math.max(2, Math.round(EXP / 2));
  const pilots = Object.keys(TO.Mission.PILOTS);
  return {
    base: pilots.flatMap((p) => range(EXP).map((s) => expedition(p, s, 0))),
    hard: pilots.flatMap((p) => range(H).map((s) => expedition(p, s, 0, true))),
    hot: pilots.flatMap((p) => range(H).map((s) => expedition(p, s, 3))),
  };
}

module.exports = { missionWords, craftWords, playMission, PILOT, JS_PILOT, hex, FNV0 };

if (require.main === module) {
  const [mode, ...a] = process.argv.slice(2);
  if (mode === "mission") {
    const opts = { seed: +a[0], tier: +a[1], pilot: JS_PILOT[a[2]] || a[2], kind: a[3] || undefined, vehicle: a[4] || undefined };
    const r = playMission(opts, 120 * 900, +process.env.MARKS || 120);
    console.log(JSON.stringify(Object.assign(rec(r), { at: r.at })));
  } else {
    const SEEDS = 20;
    const t0 = Date.now();
    const golden = { seeds: SEEDS, physics: physics(), missions: missions(SEEDS), expeditions: expeditions(SEEDS) };
    const file = path.join(__dirname, "..", "game", "tests", "BeforeTheSky.Tests", "traces", "golden.json");
    fs.mkdirSync(path.dirname(file), { recursive: true });
    fs.writeFileSync(file, JSON.stringify(golden, null, 1) + "\n");
    console.log(`wrote ${path.relative(process.cwd(), file)} in ${((Date.now() - t0) / 1000).toFixed(0)} s`);
  }
}
