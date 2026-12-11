/* The physics bars (docs/DESIGN.md): each measured against what the textbook says it should be. */
"use strict";
const TO = require("./load.js");
const { Craft, Land, V } = TO;
const DT = 1 / 120;
let fails = 0;
const bar = (name, value, floor, stretch, unit, ok) => {
  const pass = ok(value, floor);
  const best = ok(value, stretch);
  if (!pass) fails++;
  console.log(
    `${pass ? "ok  " : "FAIL"}  ${name}: ${value.toFixed(4)}${unit} (floor ${floor}${unit}, stretch ${stretch}${unit})${best ? " stretch met" : ""}`,
  );
};
const run = (c, land, input, secs, each) => {
  for (let i = 0; i < Math.round(secs / DT); i++) {
    Craft.step(c, land, input, DT);
    if (each) each(i);
  }
};

// free fall: no land in reach, one second
{
  const land = Land.flat(-1000);
  const c = Craft.make({}, [256, 100, 256], 0);
  run(c, land, {}, 1);
  const err = Math.abs(100 - c.p[1] - 0.5 * TO.G) / (0.5 * TO.G);
  bar("free fall error", err * 100, 1, 0.1, "%", (v, f) => v <= f);
}
for (const [vk, spec] of Object.entries(Craft.VEHICLES)) {
  // rest sag: parked on flat land for 6 s
  {
    const land = Land.flat(0);
    const c = Craft.make(spec, [256, 1.0, 256], 0);
    run(c, land, {}, 6);
    const s = c.spec;
    const want = (s.mass * TO.G) / (4 * s.k);
    const got = c.wheels.reduce((a, w) => a + w.comp, 0) / 4;
    bar(
      `${vk} rest sag error`,
      (Math.abs(got - want) / want) * 100,
      3,
      1,
      "%",
      (v, f) => v <= f,
    );
  }
  // top speed: full throttle on flat land for 60 s, against the power/drag equilibrium
  {
    const land = Land.flat(0);
    const c = Craft.make(spec, [256, 1.0, 20], 0);
    run(c, land, { throttle: 1 }, 1);
    run(c, land, { throttle: 1 }, 40);
    const s = c.spec;
    // P / v = cd v^2 + crr m g, solved by bisection
    let a = 1;
    let b = 200;
    for (let i = 0; i < 60; i++) {
      const m = (a + b) / 2;
      if (s.power / m > s.cd * m * m + s.crr * s.mass * TO.G) a = m;
      else b = m;
    }
    const got = V.len(c.v);
    bar(
      `${vk} top speed error (got ${got.toFixed(2)} m/s, want ${a.toFixed(2)})`,
      (Math.abs(got - a) / a) * 100,
      5,
      2,
      "%",
      (v, f) => v <= f,
    );
  }
  // brake hold: on a 15 degree slope, settled, then 10 s with the brake held
  {
    const land = Land.flat(0, 15);
    const c = Craft.make(spec, [256, 2.5, 256], 0);
    run(c, land, { throttle: 0 }, 2);
    const p0 = c.p.slice();
    run(c, land, { throttle: 0 }, 10);
    bar(
      `${vk} brake hold slide`,
      Math.hypot(c.p[0] - p0[0], c.p[2] - p0[2]),
      0.25,
      0.05,
      " m",
      (v, f) => v <= f,
    );
  }
  // no free energy: dropped 2 m with a spin, engine off, 20 s
  {
    const land = Land.flat(0);
    const c = Craft.make(spec, [256, 3, 256], 0.3);
    c.w = [0.6, 0.4, 0.8];
    c.v = [1.5, 0, 2.5];
    const e0 = Craft.energy(c, land);
    let worst = 0;
    let prev = e0;
    run(c, land, { throttle: 0 }, 20, () => {
      const e = Craft.energy(c, land);
      worst = Math.max(worst, (e - prev) / e0);
      prev = Math.min(prev, e);
    });
    bar(
      `${vk} energy rise over the lowest so far`,
      worst * 100,
      1,
      0.1,
      "%",
      (v, f) => v <= f,
    );
  }
}
// determinism: the same inputs twice, a minute of weaving at speed over real country
{
  const go = () => {
    const land = Land.make(5);
    const c = Craft.make({}, [256, land.h(256, 256) + 1.5, 256], 0);
    for (let i = 0; i < 60 / DT; i++)
      Craft.step(
        c,
        land,
        { throttle: 1, steer: Math.sin(i * 0.01), handbrake: i % 600 < 40 },
        DT,
      );
    return TO.hash({ p: c.p, v: c.v, q: c.q });
  };
  const a = go();
  const b = go();
  if (a !== b) fails++;
  console.log(`${a === b ? "ok  " : "FAIL"}  determinism: ${a} ${b}`);
}
console.log(fails ? `${fails} bars failed` : "all physics bars passed");
process.exit(fails ? 1 : 0);
