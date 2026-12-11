/* Play missions with the autopilot and print what happened.
     node checks/play.js [tier] [seeds] [pilot]       a win table
   Exports run(seed, tier, pilot) for the bars. */
"use strict";
const TO = require("./load.js");
const DT = 1 / TO.Mission.HZ;
function run(seed, tier, pilot, limit) {
  const m = TO.Mission.make({ seed, tier, pilot });
  const b = TO.Bot.make();
  const max = (limit || 400) / DT;
  for (let i = 0; i < max && !m.over; i++)
    TO.Mission.step(m, TO.Bot.input(b, m, DT), DT);
  return m;
}
module.exports = { run };
if (require.main === module) {
  const tier = +process.argv[2] || 1;
  const n = +process.argv[3] || 10;
  const pilot = process.argv[4] || "rosh";
  let wins = 0;
  const t0 = Date.now();
  for (let s = 1; s <= n; s++) {
    const m = run(s, tier, pilot);
    if (m.won) wins++;
    const lit = m.posts.filter((p) => p.lit).length;
    console.log(
      `seed ${String(s).padStart(2)} ${m.won ? "WON " : "lost"} beat ${String(m.beat.n).padStart(2)} posts ${lit}/${m.posts.length} hull ${String(m.hull).padStart(2)}/${m.maxHull} kills ${m.stats.kills} rams ${m.stats.rams} casts ${m.stats.casts} dodged ${m.stats.dodged} air ${m.stats.air.toFixed(1)}s  ${m.won ? "" : m.why}`,
    );
  }
  console.log(
    `tier ${tier} ${pilot}: ${wins}/${n} won (${((Date.now() - t0) / n / 1000).toFixed(2)} s a mission)`,
  );
}
