/* The living land lab's bars: node labs/living-land/checks/bars.js
   Each bar runs on both representations (the layered heightfield "strata" and the voxel "volume") unless it is
   about something they share. Floors are what must hold; a FAIL exits 1. "info" lines are measurements the
   findings use, with no floor. */
"use strict";
const TO = require("./load.js");
const { World, Water, Mesh, RULES } = TO.LL;
const DT = 1 / 120;
const G0 = 9.81;
let fails = 0;
const out = [];
const bar = (name, value, unit, floor, ok) => {
  const pass = ok(value);
  if (!pass) fails++;
  const v = typeof value === "number" ? +value.toPrecision(4) : value;
  out.push(`${pass ? "ok  " : "FAIL"}  ${name}: ${v}${unit} (${floor})`);
  console.log(out[out.length - 1]);
};
const info = (name, value) => console.log(`info  ${name}: ${value}`);
const xAtG = (gEarth) => {
  // where the field gives this many g (the field is log-linear in x)
  const R = RULES.gravity;
  const t =
    (Math.log10(gEarth) - Math.log10(R.pole)) /
    (Math.log10(R.rim) - Math.log10(R.pole));
  return R.from + t * (R.to - R.from);
};
const sum = (a) => a.reduce((x, y) => x + y, 0);
const pct = (a, p) => {
  const s = a.slice().sort((x, y) => x - y);
  return s[Math.min(s.length - 1, Math.floor(p * s.length))];
};
const KINDS = ["strata", "volume"];

/* ── 1. dig and fill: Space digs a 10 m trench and Mass fills it, 20 times a minute (40 casts), with 24 foes
   chasing the craft and a lake's worth of water flowing into each trench ── */
const digLogs = {};
for (const kind of KINDS) {
  const run = () => {
    const W = World.make({ kind, seed: 1, foes: 24 });
    const M = Mesh.make(W.land, RULES);
    const steps = [];
    const meshMs = [];
    const spot = [40, 52];
    const y0 = W.land.ground(spot[0], 99, spot[1]);
    let pending = null;
    W.land.dirty = null;
    Water.pour(W.water, spot[0], spot[1] - 6, 5, 120);
    for (let s = 0; s < 60 * 120; s++) {
      if (s % 180 === 0)
        World.castAt(
          W,
          (s / 180) % 2 ? "fill" : "trench",
          spot[0],
          spot[1],
          0,
          y0,
        );
      const t0 = performance.now();
      World.step(W, { throttle: 0.5, steer: 0.35 }, DT, true);
      steps.push(performance.now() - t0);
      // re-mesh what each cast changed once it is done (the view spreads this over frames; the bar times it whole)
      if (W.land.dirty) {
        const d = W.land.dirty;
        pending = pending
          ? [
              Math.min(pending[0], d[0]),
              Math.min(pending[1], d[1]),
              Math.max(pending[2], d[2]),
              Math.max(pending[3], d[3]),
            ]
          : d;
        W.land.dirty = null;
      }
      if (pending && !W.casts.length) {
        const t1 = performance.now();
        for (const c of M.dirtyChunks(pending)) M.chunk(...c);
        meshMs.push(performance.now() - t1);
        pending = null;
      }
    }
    return { W, steps, meshMs };
  };
  run(); // warm the JIT
  const { W, steps, meshMs } = run();
  const L = W.land;
  const mean = sum(steps) / steps.length;
  bar(
    `${kind} dig-and-fill: mean sim step`,
    mean,
    " ms",
    "< 0.5 ms, the prototype's step bar",
    (v) => v < 0.5,
  );
  bar(
    `${kind} dig-and-fill: 99th-percentile step`,
    pct(steps, 0.99),
    " ms",
    "< 2 ms",
    (v) => v < 2,
  );
  info(
    `${kind} dig-and-fill: worst step`,
    `${Math.max(...steps).toFixed(3)} ms`,
  );
  bar(
    `${kind} dig-and-fill: re-mesh per cast, 90th percentile`,
    pct(meshMs, 0.9),
    " ms",
    "< 16 ms, one frame",
    (v) => v < 16,
  );
  info(
    `${kind} dig-and-fill: worst re-mesh`,
    `${Math.max(...meshMs).toFixed(1)} ms`,
  );
  bar(
    `${kind} dig-and-fill: casts`,
    W.log.length,
    "",
    "20 trenches and 20 fills in the minute",
    (v) => v === 40,
  );
  bar(
    `${kind} dig-and-fill: water conserved`,
    Math.abs(W.water.volume() - W.water.poured) / W.water.poured,
    "",
    "relative error < 1e-9 with the land moving under it",
    (v) => v < 1e-9,
  );
  const drift =
    sum(L.recount()) + L.hold.total() - sum(L.start) - L.hold.conjured;
  bar(
    `${kind} material ledger (land + hold - start)`,
    drift,
    " mm·m²",
    "exactly 0",
    (v) => v === 0,
  );
  if (kind === "strata") {
    const per = L.recount().map((v, m) => v + L.hold.amt[m] - L.start[m]);
    bar(
      `strata ledger by material`,
      per.every((v) => v === 0) ? "exact" : per.join(","),
      "",
      "every material exact",
      (v) => v === "exact",
    );
    bar(`strata refused edits`, L.refused, "", "0", (v) => v === 0);
  } else {
    const per = L.recount().map((v, m) => v + L.hold.amt[m] - L.start[m]);
    info(
      `volume ledger by material (voxels keep one material each)`,
      per.map((v) => (v / 1000).toFixed(2)).join(" / ") +
        " m3 (air/rock/soil/sand/ice)",
    );
  }
  const t = W.times;
  info(
    `${kind} step share`,
    Object.entries(t)
      .map(
        ([k, v]) => `${k} ${((v / sum(Object.values(t))) * 100).toFixed(0)}%`,
      )
      .join(", ") || "untimed",
  );
  digLogs[kind] = W;
}

/* ── 2. determinism and the network ── */
for (const kind of KINDS) {
  const once = () => {
    const W = World.make({ kind, seed: 3, foes: 24 });
    for (let s = 0; s < 20 * 120; s++) {
      if (s === 100) World.cast(W, "ramp");
      if (s === 700) World.cast(W, "trench");
      if (s === 900) World.cast(W, "pour");
      if (s === 1300) World.cast(W, "bore");
      if (s === 1800) World.cast(W, "fill");
      World.step(W, { throttle: 0.7, steer: Math.sin(s / 300) * 0.5 }, DT);
    }
    return W;
  };
  const a = once();
  const b = once();
  bar(
    `${kind} same casts and inputs, same world`,
    World.hash(a) === World.hash(b) ? "equal" : "differ",
    "",
    "equal hashes after 20 s",
    (v) => v === "equal",
  );
  const land = World.replay(kind, RULES, 3, a.log, a.steps, DT);
  bar(
    `${kind} the cast log alone rebuilds the land`,
    land.hash() === a.land.hash() ? "equal" : "differ",
    "",
    "equal land hash",
    (v) => v === "equal",
  );
}
bar(
  "a cast on the wire",
  World.pack({ s: 1, k: "ramp", x: 1, z: 2, yaw: 0, y: 3 }).byteLength,
  " bytes",
  "<= 32",
  (v) => v <= 32,
);
{
  // what sending the land instead would cost: the spans the dig-and-fill minute changed
  const W = digLogs.strata;
  info(
    "dig-and-fill minute on the wire",
    `${W.log.length * 21} bytes of casts`,
  );
}

/* ── 3. a tunnel you can drive through ── */
for (const kind of KINDS)
  for (const gE of [1, 0.3]) {
    const x = xAtG(gE);
    const W = World.make({ kind, seed: 1, foes: 0, start: [x, 0, 72] });
    // settle, then bore through the ridge and drive it
    for (let s = 0; s < 120; s++) World.step(W, {}, DT);
    World.cast(W, "bore");
    for (let s = 0; s < 240; s++) World.step(W, {}, DT);
    let maxY = -1;
    let ok = true;
    const ridgeTop = W.land.ground(x, 99, 96);
    for (let s = 0; s < 14 * 120 && W.craft.p[2] < 118; s++) {
      const c = W.craft;
      const f = TO.Q.rot(c.q, [0, 0, 1]);
      const yaw = Math.atan2(f[0], f[2]);
      const steer = TO.clamp((c.p[0] - x) * 0.25 + yaw * 2.5, -1, 1);
      World.step(W, { throttle: 0.55, steer }, DT);
      if (c.p[2] > 88 && c.p[2] < 104) maxY = Math.max(maxY, c.p[1]);
      if (c.flipped) ok = false;
    }
    const through = W.craft.p[2] >= 116 && ok && maxY < ridgeTop - 3;
    bar(
      `${kind} drive through a bored tunnel at ${gE} g`,
      through
        ? "through"
        : `stopped at z ${W.craft.p[2].toFixed(1)}, highest ${maxY.toFixed(1)} m under a ${ridgeTop.toFixed(1)} m ridge`,
      "",
      "in one end, out the other, under the ridge",
      (v) => v === "through",
    );
  }

/* ── 4. stacked tunnels: three voids in one column ── */
for (const kind of KINDS) {
  const W = World.make({ kind, seed: 1, foes: 0 });
  const base = W.land.ground(30, 99, 72);
  RULES.kit.bore.h = 2.8; // a low bore for this bar only
  for (const dy of [0.3, 3.8, 7.3])
    World.castAt(W, "bore", 30, 72, 0, base + dy);
  for (let s = 0; s < 240; s++) World.step(W, {}, DT);
  RULES.kit.bore.h = 4.6;
  const c = 96 * W.land.n + 30;
  const sp = W.land.columnSpans(c);
  // count the solid pieces (touching spans of two materials are one piece)
  let pieces = 0;
  for (let q = 0; q < sp.length; q += 3)
    if (q === 0 || sp[q] !== sp[q - 2]) pieces++;
  bar(
    `${kind} three stacked tunnels in one column`,
    pieces - 1,
    " voids",
    "3",
    (v) => v === 3,
  );
  info(
    `${kind} spans that column needs`,
    `${sp.length / 3} (rock and soil count apart); cap ${kind === "strata" ? RULES.strata.spans : "none"}`,
  );
}

/* ── 5. the ramp: raised under a moving craft, it throws it; the craft lands on its wheels ── */
for (const kind of KINDS)
  for (const gE of [1, 0.1]) {
    const x = xAtG(gE);
    // down the open plain toward the basin (yaw pi faces -z), clear of the ridge
    const W = World.make({
      kind,
      seed: 1,
      foes: 0,
      start: [x, 0, 78],
      yaw: Math.PI,
    });
    for (let s = 0; s < 120 * 2.2; s++) World.step(W, { throttle: 1 }, DT);
    // at 0.1 g the tyres grip a tenth as hard and the craft cannot get going: give it the 1 g run-up's speed
    if (gE < 1) W.craft.v = [0, 0, -16];
    const speed = Math.hypot(W.craft.v[0], W.craft.v[2]);
    World.cast(W, "ramp");
    let air = 0;
    let up = -1;
    let flipped = false;
    for (let s = 0; s < 120 * 14; s++) {
      World.step(W, { throttle: 0.3 }, DT);
      air = Math.max(air, W.craft.air);
      if (W.craft.flipped) flipped = true;
      if (W.craft.air === 0 && air > 0.3) {
        // landed: watch a second more
        for (let q = 0; q < 120; q++) World.step(W, {}, DT);
        up = TO.Q.rot(W.craft.q, [0, 1, 0])[1];
        break;
      }
    }
    if (flipped) up = Math.min(up, -1);
    if (gE === 1) {
      bar(
        `${kind} ramp at ${speed.toFixed(0)} m/s, 1 g: air time`,
        air,
        " s",
        ">= 0.6 s",
        (v) => v >= 0.6,
      );
      bar(
        `${kind} ramp at 1 g: lands on its wheels`,
        up,
        "",
        "up > 0.8 a second after landing, never flipped",
        (v) => v > 0.8,
      );
    } else
      info(
        `${kind} ramp at ${speed.toFixed(0)} m/s, 0.1 g: air time`,
        `${air.toFixed(2)} s, ${up > 0.8 ? "lands on its wheels" : "does not land upright"}`,
      );
    const L = W.land;
    const drift =
      sum(L.recount()) + L.hold.total() - sum(L.start) - L.hold.conjured;
    if (gE === 1)
      bar(
        `${kind} ramp paid for by its borrow troughs`,
        drift,
        " mm·m²",
        "ledger exactly 0",
        (v) => v === 0,
      );
  }

/* ── 5b. nothing leaves the arena: hops and ramps at 0.1 g clear any rim of earth, so the edge is a wall of force ── */
{
  const x = xAtG(0.1);
  const W = World.make({
    kind: "strata",
    seed: 1,
    foes: 24,
    start: [x, 0, 64],
    yaw: Math.PI / 2,
  });
  let out = 0;
  let under = 0;
  const lo = World.EDGE - 0.01;
  const hi = W.land.n - 1 - World.EDGE + 0.01;
  for (let s = 0; s < 120 * 40; s++) {
    if (s % 600 === 300) World.cast(W, "ramp");
    World.step(
      W,
      { throttle: 1, steer: Math.sin(s / 500) * 0.4, hop: s % 240 === 0 },
      DT,
    );
    for (const p of [W.craft.p, ...W.foes.map((f) => f.p)])
      if (p[0] < lo || p[0] > hi || p[2] < lo || p[2] > hi) out++;
    const c = W.craft;
    if (c.p[1] < W.land.ground(c.p[0], c.p[1] + 1, c.p[2]) - 1.5) under++;
  }
  bar(
    "40 s of hops and ramps at 0.1 g: steps anything spent outside the arena",
    out,
    "",
    "0",
    (v) => v === 0,
  );
  bar(
    "same: steps the craft spent deep inside the land",
    under,
    "",
    "0",
    (v) => v === 0,
  );
}

/* ── 6. gravity: one field, read by the craft, the foes and the water ── */
for (const gE of [10, 1, 0.1]) {
  const x = xAtG(gE);
  const W = World.make({ kind: "strata", seed: 1, foes: 0, start: [x, 0, 64] });
  W.craft.p[1] = 50;
  const g = W.field.g(x);
  const t = Math.min(1, 10 / g);
  const n = Math.round(t / DT);
  for (let s = 0; s < n; s++) World.step(W, {}, DT);
  const drop = 50 - W.craft.p[1];
  const want = 0.5 * g * (n * DT) ** 2;
  bar(
    `craft free fall at ${gE} g`,
    (Math.abs(drop - want) / want) * 100,
    "%",
    "within 1% of g t^2 / 2",
    (v) => v < 1,
  );
}
for (const gE of [10, 1, 0.1]) {
  const x = xAtG(gE);
  const W = World.make({ kind: "strata", seed: 1, foes: 1, start: [x, 0, 64] });
  const f = W.foes[0];
  f.p = [x, W.land.ground(x, 99, 50) + RULES.foes.r, 50];
  f.hopT = 0;
  W.craft.p = [x, 40, 50]; // straight above: the foe has nowhere to run to, and hops in place
  const g = W.field.g(x);
  let apex = 0;
  for (let s = 0; s < 120 * 12 && !apex; s++) {
    World.step(W, {}, DT);
    if (f.v[1] < 0 && f.apex > f.y0) apex = f.apex - f.y0;
  }
  const want = RULES.foes.hop ** 2 / (2 * g);
  bar(
    `foe hop height at ${gE} g`,
    (Math.abs(apex - want) / want) * 100,
    "%",
    "within 2% of v^2 / 2g",
    (v) => v < 2,
  );
}
{
  // the speed of a small wave on still water: sqrt(g h), at three g and two depths
  const speedAt = (gm, h) => {
    const N = 128;
    const w = Water.make({ n: N, top: () => 0 }, { g: () => gm }, RULES);
    w.damp = 0;
    for (let j = 1; j < N - 1; j++)
      for (let i = 1; i < N - 1; i++)
        w.d[j * N + i] = h * (1 + 0.01 * Math.exp(-(((i - 20) / 3) ** 2)));
    w.box = [1, 1, N - 2, N - 2];
    const dt = Math.min(DT, 0.1 / Math.sqrt(gm * h));
    let t = 0;
    let best = 0;
    let tBest = 0;
    // the time the crest passes 40 m on: when the depth there is greatest
    while (t < 300 / Math.sqrt(gm * h)) {
      Water.step(w, dt);
      t += dt;
      const d = w.d[64 * N + 60];
      if (d > best) {
        best = d;
        tBest = t;
      }
      if (best > h * 1.001 && d < best - h * 0.0005) break;
    }
    return 40 / tBest;
  };
  for (const [gE, h] of [
    [1, 1],
    [1, 4],
    [10, 1],
    [0.1, 1],
  ]) {
    const s = speedAt(gE * G0, h);
    const want = Math.sqrt(gE * G0 * h);
    bar(
      `water wave speed at ${gE} g, ${h} m deep`,
      (Math.abs(s - want) / want) * 100,
      "% off sqrt(g h)",
      "within 5%",
      (v) => v < 5,
    );
  }
}

/* ── 7. liquids: laid liquid flows, settles, and is never made or lost ── */
for (const kind of KINDS) {
  const W = World.make({ kind, seed: 1, foes: 0, start: [64, 0, 64] });
  Water.pour(W.water, 64, 84, 4, 150); // on the ridge's flank: it must run off
  Water.pour(W.water, 64, 30, 4, 300); // into the basin
  let ridge = 0;
  for (let s = 0; s < 120 * 90; s++) {
    World.step(W, {}, DT);
    if (s === 120 * 20) {
      ridge = 0;
      const N = W.water.n;
      for (let j = 83; j <= 89; j++)
        for (let i = 1; i < N - 1; i++) ridge += W.water.d[j * N + i];
    }
  }
  const v = W.water.volume();
  bar(
    `${kind} water conserved over 90 s`,
    Math.abs(v - W.water.poured) / W.water.poured,
    "",
    "relative error < 1e-9",
    (x) => x < 1e-9,
  );
  bar(
    `${kind} water poured on the ridge's flank runs off`,
    (ridge / 150) * 100,
    "% left on the flank after 20 s",
    "< 5%",
    (x) => x < 5,
  );
  // settled: the lake the basin pour made is level (its connected cells deeper than 5 cm)
  const N = W.water.n;
  let lo = Infinity;
  let hi = -Infinity;
  const seen = new Uint8Array(N * N);
  const stack = [30 * N + 64];
  while (stack.length) {
    const c = stack.pop();
    if (seen[c] || W.water.d[c] <= 0.05) continue;
    seen[c] = 1;
    const s = W.water.b[c] + W.water.d[c];
    lo = Math.min(lo, s);
    hi = Math.max(hi, s);
    stack.push(c - 1, c + 1, c - N, c + N);
  }
  bar(
    `${kind} the lake settles level`,
    (hi - lo) * 100,
    " cm",
    "surface within 2 cm after 90 s",
    (x) => x < 2,
  );
}

/* ── 8. what the prototype's craft does at the poles: its springs were tuned for 1 g ── */
for (const gE of [10, 3, 1, 0.1]) {
  const x = xAtG(gE);
  const W = World.make({ kind: "strata", seed: 1, foes: 0, start: [x, 0, 64] });
  for (let s = 0; s < 120 * 4; s++) World.step(W, {}, DT);
  const c = W.craft;
  const comp = c.wheels.reduce((a, w) => a + w.comp, 0) / 4;
  const clear =
    c.p[1] - c.spec.half[1] - W.land.ground(c.p[0], c.p[1] + 1, c.p[2]);
  info(
    `craft parked at ${gE} g`,
    `spring compressed ${comp.toFixed(2)} of ${(c.spec.rest + c.spec.radius).toFixed(2)} m, chassis ${clear.toFixed(2)} m off the ground`,
  );
}
{
  // speed after 1.5 s of full throttle from rest, down the open plain: grip is mu m g, so low g cannot put the
  // engine's power down
  const tops = [10, 3, 1, 0.3, 0.1].map((gE) => {
    const x = xAtG(gE);
    const W = World.make({
      kind: "strata",
      seed: 1,
      foes: 0,
      start: [x, 0, 78],
      yaw: Math.PI,
    });
    for (let s = 0; s < 60; s++) World.step(W, {}, DT);
    for (let s = 0; s < 180; s++) World.step(W, { throttle: 1 }, DT);
    return `${gE} g ${Math.hypot(W.craft.v[0], W.craft.v[2]).toFixed(1)} m/s`;
  });
  info("speed after 1.5 s of full throttle", tops.join(", "));
}

/* ── 9. memory ── */
{
  const s = World.make({ kind: "strata", seed: 1, foes: 0 }).land;
  const v = World.make({ kind: "volume", seed: 1, foes: 0 }).land;
  info(
    "memory, 128 x 128 m arena",
    `strata ${(s.bytes() / 1048576).toFixed(2)} MB (${RULES.strata.spans} spans a column); volume ${(v.bytes() / 1048576).toFixed(2)} MB of voxels + ${(v.cacheBytes() / 1048576).toFixed(2)} MB of collision columns`,
  );
}

console.log(fails ? `\n${fails} bar(s) failed` : "\nevery bar passed");
process.exit(fails ? 1 : 0);
