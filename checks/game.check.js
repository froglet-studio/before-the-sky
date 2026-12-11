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
// the expedition: five legs (posts, salvage, hunt, posts, the Maw) with the autopilot taking the first card each haven
const EXP = Math.max(4, Math.round(SEEDS * 0.8));
for (const pilot of Object.keys(TO.Mission.PILOTS)) {
  let won = 0;
  for (let s = 1; s <= EXP; s++) {
    const r = TO.Run.make({ pilot, seed: s });
    while (!r.over) {
      const m = TO.Mission.make(TO.Run.missionOpts(r));
      const bot = TO.Bot.make();
      let n = 0;
      while (!m.over && n++ < 120 * 60 * 4)
        TO.Mission.step(m, TO.Bot.input(bot, m, DT), DT);
      TO.Run.finish(r, m);
      if (!r.over) TO.Run.choose(r, 0);
    }
    if (r.won) won++;
  }
  const w = won / EXP;
  say(
    w >= 0.2 && w <= 0.85,
    `${pilot} expedition: ${Math.round(w * 100)}% won (floor 20–85%, stretch 35–65%)${w >= 0.35 && w <= 0.65 ? " stretch met" : ""}`,
  );
}
console.log(fails ? `${fails} game bars failed` : "all game bars passed");
process.exit(fails ? 1 : 0);
