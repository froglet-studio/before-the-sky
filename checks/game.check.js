/* The game bars (docs/DESIGN.md): the sim's cost with a crowd, and whether missions are winnable but not trivial,
   as played by the autopilot over 20 seeds for each pilot. */
"use strict";
const TO = require("./load.js");
const { run } = require("./play.js");
const DT = 1 / TO.Mission.HZ;
let fails = 0;
const say = (pass, text) => {
  if (!pass) fails++;
  console.log(`${pass ? "ok  " : "FAIL"}  ${text}`);
};

// cost: one step with 24 foes about
{
  const m = TO.Mission.make({ seed: 3, tier: 3, pilot: "rosh" });
  let k = 0;
  while (m.foes.filter((f) => f.alive).length < 24)
    TO.Mission.addFoe(
      m,
      ["biter", "stinger", "brute"][k++ % 3],
      100 + (k % 12) * 25,
      120 + Math.floor(k / 12) * 30,
    );
  const bot = TO.Bot.make();
  for (let i = 0; i < 240; i++)
    TO.Mission.step(m, TO.Bot.input(bot, m, DT), DT);
  const n = 2400;
  const t0 = process.hrtime.bigint();
  for (let i = 0; i < n && !m.over; i++)
    TO.Mission.step(m, TO.Bot.input(bot, m, DT), DT);
  const ms = Number(process.hrtime.bigint() - t0) / 1e6 / n;
  say(
    ms < 0.5,
    `sim step with 24 foes: ${ms.toFixed(3)} ms (floor 0.5, stretch 0.2)${ms < 0.2 ? " stretch met" : ""}`,
  );
}

const SEEDS = +process.argv[2] || 20;
for (const pilot of Object.keys(TO.Mission.PILOTS)) {
  const rate = (tier) => {
    let w = 0;
    for (let s = 1; s <= SEEDS; s++) if (run(s, tier, pilot).won) w++;
    return w / SEEDS;
  };
  const t1 = rate(1);
  const t3 = rate(3);
  say(
    t1 >= 0.8,
    `${pilot} tier 1 winnable: ${Math.round(t1 * 100)}% (floor 80%, stretch 95%)${t1 >= 0.95 ? " stretch met" : ""}`,
  );
  say(
    t3 >= 0.3 && t3 <= 0.85,
    `${pilot} tier 3 not trivial: ${Math.round(t3 * 100)}% (floor 30–85%, stretch 50–70%)${t3 >= 0.5 && t3 <= 0.7 ? " stretch met" : ""}`,
  );
}
// the expedition: five legs (posts, salvage, hunt, posts, a boss). At each haven the autopilot takes the event's
// first side if it can, mends while under 60% hull, buys a second card when it can, and takes the first card(s).
function haven(r, hard) {
  if (hard) TO.Run.road(r, 1);
  if (!TO.Run.resolve(r, 0)) TO.Run.resolve(r, 1);
  while (r.hull < 0.6 * TO.Run.maxHull(r) && TO.Run.buy(r, "mend"));
  TO.Run.buy(r, "second");
  while (r.offer) TO.Run.choose(r, 0);
}
let shards = 0,
  havens = 0;
const EXP = Math.max(4, Math.round(SEEDS * 0.8));
function expedition(pilot, seeds, heat, hard) {
  let won = 0;
  for (let s = 1; s <= seeds; s++) {
    const r = TO.Run.make({ pilot, seed: s, heat });
    while (!r.over) {
      const m = TO.Mission.make(TO.Run.missionOpts(r));
      const bot = TO.Bot.make();
      let n = 0;
      while (!m.over && n++ < 120 * 60 * 4)
        TO.Mission.step(m, TO.Bot.input(bot, m, DT), DT);
      TO.Run.finish(r, m);
      if (!r.over) {
        if (!hard) {
          // the usual road's economy: the hard road's bonus shards are its own reward
          shards += r.shards;
          havens++;
        }
        // the run stays plain data through a haven
        if (JSON.stringify(JSON.parse(JSON.stringify(r))) !== JSON.stringify(r))
          say(false, "run is not plain data");
        haven(r, hard);
      }
    }
    if (r.won) won++;
  }
  return won / seeds;
}
let base = 0;
for (const pilot of Object.keys(TO.Mission.PILOTS)) {
  const w = expedition(pilot, EXP, 0);
  base += w / 4;
  say(
    w >= 0.2 && w <= 0.85,
    `${pilot} expedition: ${Math.round(w * 100)}% won (floor 20–85%, stretch 35–65%)${w >= 0.35 && w <= 0.65 ? " stretch met" : ""}`,
  );
}
// the hard road at every fork: still winnable, and no easier than the usual way
{
  const H = Math.max(2, Math.round(EXP / 2));
  let hard = 0;
  for (const pilot of Object.keys(TO.Mission.PILOTS))
    hard += expedition(pilot, H, 0, true) / 4;
  say(
    hard >= 0.15 && hard <= base + 0.05,
    `hard road expedition: ${Math.round(hard * 100)}% won vs ${Math.round(base * 100)}% the usual way (floor: 15% or more, and no more than 5 points over)`,
  );
}
// heat 3: tougher foes, three elites a leg, a shorter day. It should be clearly harder, and still winnable
{
  const H = Math.max(2, Math.round(EXP / 2));
  let hot = 0;
  for (const pilot of Object.keys(TO.Mission.PILOTS))
    hot += expedition(pilot, H, 3) / 4;
  say(
    hot >= 0.1 && hot <= base - 0.15,
    `heat 3 expedition: ${Math.round(hot * 100)}% won vs ${Math.round(base * 100)}% at heat 0 (floor: 10% or more, and 15 points under heat 0)`,
  );
}
// every second spell works: cast beside a foe, it does what its card says
for (const a of ["M", "C", "S", "T"]) {
  const m = TO.Mission.make({
    seed: 3,
    tier: 2,
    pilot: "rosh",
    build: { variant: { [a]: 1 } },
  });
  for (let i = 0; i < 1200; i++) TO.Mission.step(m, { throttle: 1 }, DT);
  m.held.push("O");
  const f = m.foes.find((x) => x.alive && x.type !== "nest");
  f.x = m.craft.p[0] + 6;
  f.z = m.craft.p[2] + 6;
  const hp = f.hp;
  const p0 = m.craft.p.slice();
  const ok = TO.Mission.act(m, a);
  const did =
    a === "C"
      ? m.overload > 0
      : a === "T"
        ? Math.hypot(m.craft.p[0] - p0[0], m.craft.p[2] - p0[2]) > 1
        : f.hp < hp;
  say(ok && did, `${TO.Mission.VARIANTS[a].name} works`);
}
// the convoy at tier 2: the autopilot rides with it and fells foes whose marks lie on its road
{
  let won = 0;
  const N = Math.max(2, Math.round(SEEDS / 2));
  for (const pilot of Object.keys(TO.Mission.PILOTS))
    for (let s = 1; s <= N; s++) {
      const m = TO.Mission.make({
        seed: s * 7 + 1,
        tier: 2,
        pilot,
        kind: "convoy",
      });
      const bot = TO.Bot.make();
      let n = 0;
      while (!m.over && n++ < 120 * 60 * 4)
        TO.Mission.step(m, TO.Bot.input(bot, m, DT), DT);
      if (m.won) won++;
    }
  const w = won / (4 * N);
  say(
    w >= 0.4 && w <= 0.95,
    `convoy tier 2: ${Math.round(w * 100)}% won (floor 40–95%)`,
  );
}
// the rally: winnable at tier 1, a real race at tier 3 (every pilot, the autopilot driving)
{
  const N = Math.max(2, Math.round(SEEDS / 2));
  const rate = (tier) => {
    let won = 0;
    for (const pilot of Object.keys(TO.Mission.PILOTS))
      for (let s = 1; s <= N; s++) {
        const m = TO.Mission.make({ seed: s * 5 + 2, tier, pilot, kind: "rally" });
        const bot = TO.Bot.make();
        let n = 0;
        while (!m.over && n++ < 120 * 400) TO.Mission.step(m, TO.Bot.input(bot, m, DT), DT);
        if (m.won) won++;
      }
    return won / (4 * N);
  };
  const r1 = rate(1);
  const r3 = rate(3);
  say(r1 >= 0.8, `rally tier 1: ${Math.round(r1 * 100)}% won (floor 80%)`);
  say(r3 >= 0.25 && r3 <= 0.85, `rally tier 3: ${Math.round(r3 * 100)}% won (floor 25–85%)`);
}
say(
  havens > 0 && shards / havens >= 10 && shards / havens <= 60,
  `shards at a haven: ${(shards / Math.max(1, havens)).toFixed(1)} on average (floor 10–60: enough to buy something, not everything)`,
);
// every vehicle is a fair pick: Rosh at tier 3 in each, so a vehicle is never the strongest or weakest by far
{
  const DT = 1 / TO.Mission.HZ;
  for (const v of Object.keys(TO.Craft.VEHICLES)) {
    let won = 0;
    const N = 16;
    for (let s = 1; s <= N; s++) {
      const m = TO.Mission.make({ seed: s, tier: 3, pilot: "rosh", vehicle: v });
      const bot = TO.Bot.make();
      let n = 0;
      while (!m.over && n++ < 120 * 400) TO.Mission.step(m, TO.Bot.input(bot, m, DT), DT);
      if (m.won) won++;
    }
    const w = won / N;
    say(w >= 0.25 && w <= 0.85, `Rosh in the ${TO.Craft.VEHICLES[v].name}, tier 3: ${Math.round(w * 100)}% won (floor 25–85%)`);
  }
}
// survival lasts a while but never forever: the median wave per pilot is 4 to 30
{
  const DT = 1 / TO.Mission.HZ;
  for (const pilot of Object.keys(TO.Mission.PILOTS)) {
    const waves = [];
    for (let s = 1; s <= 5; s++) {
      const m = TO.Mission.make({ seed: s, tier: 2, pilot, kind: "survive" });
      const bot = TO.Bot.make();
      let n = 0;
      while (!m.over && n++ < 120 * 900) TO.Mission.step(m, TO.Bot.input(bot, m, DT), DT);
      waves.push(m.over ? m.wave : 99);
    }
    waves.sort((a, b) => a - b);
    const med = waves[2];
    say(med >= 4 && med <= 30, `${pilot} survival: median wave ${med} (${waves.join(" ")}; floor 4–30)`);
  }
}
console.log(fails ? `${fails} game bars failed` : "all game bars passed");
process.exit(fails ? 1 : 0);
