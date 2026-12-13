/* The vessel kits lab's bars: node labs/vessel-kits/checks/bars.js
   Each bar is a number with a floor (pass) and a stretch (better), like the prototype's checks. */
"use strict";
const TO = require("./load.js");
const { Lab, Land, KITS } = TO;
const DT = Lab.DT;
const ELS = ["C", "M", "S", "T"];
const VESSELS = Object.keys(KITS.vessels);
let fails = 0;
const bar = (name, value, floor, stretch, unit, ok) => {
  const pass = ok(value, floor);
  const best = ok(value, stretch);
  if (!pass) fails++;
  console.log(
    `${pass ? "ok  " : "FAIL"}  ${name}: ${(+value).toFixed(3)}${unit} (floor ${floor}${unit}, stretch ${stretch}${unit})${best ? " stretch met" : ""}`,
  );
};
const atLeast = (v, f) => v >= f;
const atMost = (v, f) => v <= f;
const yes = (name, ok, note) => {
  if (!ok) fails++;
  console.log(`${ok ? "ok  " : "FAIL"}  ${name}${note ? `: ${note}` : ""}`);
};
const run = (L, input, secs, each) => {
  for (let i = 0; i < Math.round(secs / DT); i++) {
    Lab.step(L, typeof input === "function" ? input(i) : input, DT);
    if (each) each(i);
  }
};
/** A lab on flat land at height 20, the vessel at (256, z) facing +z, settled. No rigs, no spires. */
const proving = (vessel, z, opts) => {
  const land = Land.flat(20, (opts && opts.deg) || 0);
  if (opts && opts.mound) {
    // a hill ahead, part of the land as it began (so cutting it counts as removing)
    const op = { x: 256, z: z + opts.mound, r: 7, h: 7 };
    for (let k = 0; k < land.hts.length; k++) {
      const i = k % land.n;
      const j = (k / land.n) | 0;
      land.hts[k] += Land.SHAPES.bump(op, i * land.cell, j * land.cell);
    }
    land.base = Float32Array.from(land.hts);
  }
  const L = Lab.make(1, { land, vessel, at: { x: 256, z, yaw: 0 }, rigs: false, spires: false });
  run(L, {}, 1);
  return L;
};
const vol = (L) => Lab.volume(L);

console.log("vessel kits lab bars (PROVISIONAL rates in labs/vessel-kits/src/kits.js)");

/* 1. Determinism: the same seed and inputs give the same lab, casts, swaps and all. */
{
  const go = () => {
    const L = Lab.make(3, { vessel: "hauler" });
    const acts = ["M", "C", "S", "T", "swap"];
    run(L, (i) => ({
      throttle: 1,
      steer: Math.sin(i * 0.004),
      handbrake: i % 900 < 30,
      act: i % 150 === 0 ? acts[(i / 150) % acts.length] : null,
    }), 30);
    return Lab.hash(L);
  };
  const a = go();
  const b = go();
  yes("determinism (30 s with every cast and swaps)", a === b, `${a} ${b}`);
}

/* 2. The step budget: the prototype's bar is one whole mission step under 0.5 ms; the lab's step must leave
      most of that for the world. Measured over 60 s of casting on rolling country, both vessels. */
{
  let worst = 0;
  for (const v of VESSELS) {
    const L = Lab.make(4, { vessel: v, free: true });
    const n = Math.round(60 / DT);
    const t0 = process.hrtime.bigint();
    run(L, (i) => ({ throttle: 1, steer: Math.sin(i * 0.003), act: i % 120 === 0 ? ELS[(i / 120) % 4] : null }), 60);
    worst = Math.max(worst, Number(process.hrtime.bigint() - t0) / 1e6 / n);
  }
  bar("lab step, mean over 60 s of casting (worst vessel)", worst, 0.15, 0.05, " ms", atMost);
}

/* 3. Two very different vessels. */
{
  const top = {};
  const mass = {};
  for (const v of VESSELS) {
    const L = proving(v, 60);
    run(L, { throttle: 1 }, 25);
    top[v] = TO.V.len(L.craft.v);
    mass[v] = L.craft.spec.mass;
  }
  const [a, b] = VESSELS;
  bar(`mass ratio ${a}/${b}`, mass[a] / mass[b], 2, 2.5, "×", atLeast);
  bar(`top speed differs (${top[a].toFixed(1)} vs ${top[b].toFixed(1)} m/s)`, Math.abs(top[a] - top[b]) / Math.max(top[a], top[b]) * 100, 10, 20, "%", atLeast);
  const ids = VESSELS.map((v) => ELS.map((e) => KITS.vessels[v].kit[e] && KITS.vessels[v].kit[e].id));
  yes("every vessel fills all four slots", ids.every((k) => k.every(Boolean)), ids.map((k) => k.join("/")).join("  "));
  yes("no ability shared between the two kits", ids[0].every((x) => !ids[1].includes(x)));
}

/* 4. Each slot does its element's job, and only its job.
      Mass adds, Space subtracts, Charge hurts, Time makes the vessel's own motion better. */
for (const v of VESSELS) {
  const kit = KITS.vessels[v].kit;
  const effect = {};
  for (const el of ELS) {
    // a hill 24 m ahead (for Space to bite), a still rig 16 m ahead (for Charge), flat ground otherwise
    const L = proving(v, 120, { mound: 24 });
    const rig = Lab.rig(L, 256, 136);
    const before = vol(L);
    const p0 = L.craft.p.slice();
    Lab.cast(L, el);
    run(L, {}, 1.5);
    const after = vol(L);
    effect[el] = {
      added: after.added - before.added,
      removed: after.removed - before.removed,
      dmg: 10 - rig.hp,
      moved: Math.hypot(L.craft.p[0] - p0[0], L.craft.p[2] - p0[2]),
    };
  }
  const e = effect;
  bar(`${v} Mass (${kit.M.name}) adds material`, e.M.added, 100, 200, " m³", atLeast);
  bar(`${v} Space (${kit.S.name}) removes material`, e.S.removed, 100, 200, " m³", atLeast);
  bar(`${v} Charge (${kit.C.name}) hurts a rig 16 m ahead`, e.C.dmg, 5, 6, "", atLeast);
  yes(
    `${v}: only Mass adds, only Space removes, only Charge hurts, nothing moves the vessel by itself`,
    ELS.every((el) => (el === "M") === e[el].added > 1 && (el === "S") === e[el].removed > 1 && (el === "C") === e[el].dmg > 0 && e[el].moved < 0.5),
    ELS.map((el) => `${el}: +${e[el].added.toFixed(0)}/-${e[el].removed.toFixed(0)} m³ dmg ${e[el].dmg} moved ${e[el].moved.toFixed(2)}`).join(" · "),
  );
}

/* 4b. Time makes the vessel's own manoeuvring better. */
{
  // the Hauler's Clamp: full throttle up a 48° slope for 3 s, from rest
  const climb = (useT) => {
    const land = Land.flat(20, 48);
    const L = Lab.make(1, { land, vessel: "hauler", at: { x: 256, z: 230, yaw: 0 }, rigs: false, spires: false });
    const a = (-48 * Math.PI) / 180;
    L.craft.q = [Math.sin(a / 2), 0, 0, Math.cos(a / 2)];
    L.craft.p[1] = land.h(256, 230) + 1.2;
    if (useT) Lab.cast(L, "T");
    const y0 = L.craft.p[1];
    run(L, { throttle: 1 }, 3);
    return L.craft.p[1] - y0;
  };
  const without = climb(false);
  const withT = climb(true);
  bar(`hauler Clamp: metres climbed up a 48° slope in 3 s (${without.toFixed(1)} m without)`, withT, 8, 12, " m", atLeast);
  yes("hauler cannot climb that slope without the Clamp", without < 0, `${without.toFixed(2)} m`);
  // the Racer's Surge: distance covered in 1.5 s from 20 m/s
  const run15 = (useT) => {
    const L = proving("racer", 100);
    L.craft.v = [0, 0, 20];
    run(L, { throttle: 1 }, 0.25);
    const z0 = L.craft.p[2];
    if (useT) Lab.cast(L, "T");
    run(L, { throttle: 1 }, 1.5);
    return L.craft.p[2] - z0;
  };
  bar("racer Surge: distance in 1.5 s against the same without", run15(true) / run15(false), 1.8, 2, "×", atLeast);
}

/* 5. Space cuts what Mass built. On level ground, from where the Mass was cast. */
for (const v of VESSELS) {
  const L = proving(v, 120);
  Lab.cast(L, "M");
  run(L, {}, 1);
  const built = vol(L).added;
  Lab.cast(L, "S");
  run(L, {}, 1);
  const left = vol(L).added;
  bar(`${v}: ${KITS.vessels[v].kit.M.name} left standing after ${KITS.vessels[v].kit.S.name}`, (left / built) * 100, 10, 2, "%", atMost);
}

/* 5b. On rolling country Space cuts to the vessel's own level, so fill laid in a dip below that level stays (a
       finding, not a failure). The bar is the one that matters: the way ahead is clear again, on ten seeds. */
for (const v of VESSELS) {
  let worst = 0;
  for (let seed = 1; seed <= 10; seed++) {
    const L = Lab.make(seed, { vessel: v, rigs: false, spires: false });
    run(L, {}, 1);
    const c = L.craft;
    const yaw = TO.Craft.yawOf(c);
    const h0 = L.land.h(c.p[0], c.p[2]);
    Lab.cast(L, "M");
    run(L, {}, 1);
    Lab.cast(L, "S");
    run(L, {}, 1);
    // the strip the vessel would drive, 4 to 18 m ahead: how far it stands above the vessel's level
    for (let a = 4; a <= 18; a += 1)
      for (const s of [-1.2, 0, 1.2]) {
        const x = c.p[0] + Math.sin(yaw) * a + Math.cos(yaw) * s;
        const z = c.p[2] + Math.cos(yaw) * a - Math.sin(yaw) * s;
        // only what Mass built counts: bare hills that were there before are the land's own
        const k = Math.round(z / L.land.cell) * L.land.n + Math.round(x / L.land.cell);
        if (L.land.hts[k] > L.land.base[k] + 0.05) worst = Math.max(worst, L.land.h(x, z) - h0);
      }
  }
  bar(`${v}: built material left above the vessel's level on the way ahead (10 seeds)`, worst, 0.3, 0.1, " m", atMost);
}

/* 6. The ramp Garrett liked still launches, and the Causeway carries the Hauler up. */
{
  const L = proving("racer", 100);
  L.craft.v = [0, 0, 25];
  run(L, { throttle: 1 }, 0.25);
  Lab.cast(L, "M");
  let air = 0;
  run(L, { throttle: 1 }, 5, () => (air = Math.max(air, L.craft.air)));
  bar("racer Kicker at 25 m/s: seconds in the air", air, 1, 1.5, " s", atLeast);
  const H = proving("hauler", 100);
  Lab.cast(H, "M");
  run(H, {}, 0.6);
  let up = 0;
  const c = H.craft;
  run(H, { throttle: 0.7 }, 6, () => (up = Math.max(up, c.wheels.every((w) => w.contact) ? H.land.h(c.p[0], c.p[2]) - 20 : 0)));
  bar("hauler drives up its Causeway: ground under it, all wheels down, above the land", up, 2, 2.3, " m", atLeast);
}

/* 7. The Ledger: nothing is free. */
{
  const L = Lab.make(2, { vessel: "racer", rigs: false });
  run(L, {}, 0.5);
  let ok = true;
  const start = Object.assign({}, L.tanks);
  for (const el of ELS)
    for (let n = 0; n < KITS.ledger.tank + 1; n++) {
      Lab.cast(L, el);
      run(L, {}, KITS.ledger.gap + 0.05);
    }
  for (const el of ELS) {
    if (L.tanks[el] !== 0) ok = false;
    if (L.ledger.casts[el] !== start[el]) ok = false;
    if (L.ledger.spent[el] !== start[el] * KITS.ledger.cost) ok = false;
  }
  yes("every cast spends one crystal; an empty tank refuses", ok && L.ledger.refused === 4, `refused ${L.ledger.refused}, tanks ${JSON.stringify(L.tanks)}`);
  const v0 = Lab.volume(L);
  Lab.cast(L, "M");
  run(L, {}, 1);
  yes("a refused cast changes nothing", Lab.volume(L).added === v0.added);
  // drive to a spire: it fills one crystal of its element and regrows later
  const s = L.spires[0];
  L.craft.p = [s.x, L.land.h(s.x, s.z) + 1.3, s.z];
  L.craft.v = [0, 0, 0];
  run(L, {}, 0.2);
  yes("a spire gives one crystal of its element", L.tanks[s.el] === 1 && !s.ready, `${s.el} tank ${L.tanks[s.el]}`);
  run(L, {}, KITS.ledger.regrow + 0.5);
  yes("and regrows", L.tanks[s.el] === 2 || s.ready, `tank ${L.tanks[s.el]}`);
}

/* 8. A kit is the vessel's own (law:sovereign-kit): swapping vessels swaps kits, and nothing else rewrites one. */
{
  const L = Lab.make(2, { vessel: "hauler", free: true, rigs: false, spires: false });
  run(L, {}, 0.5);
  const ids = [];
  for (let n = 0; n < 4; n++) {
    Lab.cast(L, "M");
    ids.push(L.events.filter((e) => e.t === "cast").pop().id);
    Lab.step(L, { act: "swap" }, DT);
    run(L, {}, 0.5);
  }
  yes("Mass follows the vessel across swaps", ids.join(",") === "causeway,kicker,causeway,kicker", ids.join(","));
}

/* 9. A vessel left on its roof rights itself, and the View button rights it at once. */
for (const v of VESSELS) {
  const L = proving(v, 120);
  L.craft.q = [0, 0, 1, 0];
  L.craft.p[1] = 22.5;
  let t = null;
  run(L, {}, 6, (i) => t === null && !L.craft.flipped && (t = i * DT));
  bar(`${v} on its roof: seconds until it is back on its wheels`, t === null ? 99 : t, 3, 2, " s", atMost);
  const R = proving(v, 120);
  R.craft.q = [0, 0, 1, 0];
  R.craft.p[1] = 22.5;
  run(R, {}, 0.5);
  Lab.step(R, { act: "right" }, DT);
  run(R, {}, 0.5);
  yes(`${v}: the right button puts it back on its wheels`, !R.craft.flipped);
}

console.log(fails ? `${fails} lab bars failed` : "all vessel kits lab bars passed");
process.exit(fails ? 1 : 0);
