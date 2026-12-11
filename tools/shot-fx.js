/* Stage the spells and guns in the real page and photograph them: node tools/shot-fx.js outdir [pilot]
   Places foes in front of the craft, then casts each spell and lets the gun fire. Fails on console errors. */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const { spawn } = require("child_process");
const out = process.argv[2];
const pilot = process.argv[3] || "rosh";
require("fs").mkdirSync(out, { recursive: true });
(async () => {
  const srv = spawn(
    process.execPath,
    [path.join(__dirname, "serve.js"), "5183"],
    { stdio: "pipe" },
  );
  await new Promise((r) => srv.stdout.on("data", (d) => /http/.test(d) && r()));
  const browser = await chromium.launch({
    args: [
      "--use-angle=swiftshader",
      "--enable-unsafe-swiftshader",
      "--ignore-gpu-blocklist",
    ],
  });
  const page = await browser.newPage({
    viewport: { width: 1280, height: 720 },
  });
  const errors = [];
  page.on("console", (m) => m.type() === "error" && errors.push(m.text()));
  page.on("pageerror", (e) => errors.push("uncaught: " + e.message));
  await page.addInitScript((d) => (window.__dist = d), process.env.DIST || 45);
  await page.addInitScript((d) => (window.__newfoes = d), !!process.env.NEWFOES);
  await page.addInitScript(
    (o) => localStorage.setItem("overland_opts", JSON.stringify(o)),
    {
      tier: process.env.KIND ? +(process.env.TIER || 3) : 1,
      pilot,
      seed: 4,
      kind: process.env.KIND,
      bossType: process.env.BOSS,
      weather: process.env.WEATHER,
      leg: process.env.LEG ? +process.env.LEG : undefined,
    },
  );
  await page.goto("http://localhost:5183/");
  await page.waitForTimeout(2500);
  await page.click('[data-go="pilots"]');
  await page.click('[data-go="start"]');
  await page.waitForTimeout(500);
  await page.click('[data-go="go"]');
  await page.waitForTimeout(4500);
  if (process.env.KIND) {
    // look at the mission's goal: the craft 45 m from the first goal (the Maw for a boss), facing it
    if (!process.env.STAY)
      await page.evaluate(() => {
        const m = window.TO_GAME.m;
        const g = m.posts.find((p) => p.kind === "boss") || m.posts[0];
        const c = m.craft;
        const x = g.x - +(window.__dist || 45);
        c.p = [x, m.land.h(x, g.z) + 1.5, g.z];
        c.v = [0, 0, 0];
        c.q = [0, Math.sin(Math.PI / 4), 0, Math.cos(Math.PI / 4)];
      });
    if (process.env.STAY) await page.keyboard.down("w");
    if (process.env.UNTIL) {
      await page.waitForFunction((t) => window.TO_GAME.m.t > t, +process.env.UNTIL, { timeout: 60000 });
      await page.screenshot({ path: path.join(out, "until.png") });
    }
    for (let i = 0; i < 4; i++) {
      await page.waitForTimeout(+(process.env.WAIT || 1500));
      await page.screenshot({ path: path.join(out, `goal-${i}.png`) });
    }
    console.log(
      errors.length ? "ERRORS:\n" + errors.join("\n") : "no console errors",
    );
    await browser.close();
    srv.kill();
    return;
  }
  // a ring of foes ahead, and every die we need
  await page.evaluate(() => {
    const m = window.TO_GAME.m;
    const c = m.craft;
    const f = TO.Q.rot(c.q, [0, 0, 1]);
    for (let i = 0; i < 6; i++) {
      const d = 14 + i * 5;
      const s = (i % 2 ? 1 : -1) * (2 + i);
      const ef = TO.Mission.addFoe(
        m,
        window.__newfoes ? (i % 2 ? "lancer" : "burrower") : i === 3 ? "brute" : "biter",
        c.p[0] + f[0] * d + f[2] * s,
        c.p[2] + f[2] * d - f[0] * s,
      );
      if (i === 1 || i === 3) ef.elite = i === 1 ? "swift" : "warded";
    }
    m.held = m.held.concat(["O", "O", "O", "O", "O"]);
    m.pool -= 5;
  });
  const shot = async (name, ms) => {
    await page.waitForTimeout(ms);
    await page.screenshot({ path: path.join(out, name + ".png") });
  };
  await shot("gun", 600);
  for (const [a, name, wait] of [
    ["C", "arc", 250],
    ["T", "still", 350],
    ["S", "fold", 400],
    ["M", "upheaval", 300],
  ]) {
    await page.evaluate((a) => TO.Mission.act(window.TO_GAME.m, a), a);
    await shot(name, wait);
  }
  await page.evaluate(() => {
    const m = window.TO_GAME.m;
    m.od = 1;
    TO.Mission.act(m, "od");
  });
  await shot("overdrive", 300);
  await shot("overdrive-2", 900);
  console.log(
    errors.length ? "ERRORS:\n" + errors.join("\n") : "no console errors",
  );
  await browser.close();
  srv.kill();
})();
