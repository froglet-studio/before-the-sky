/* Watch the autopilot play a mission in the real page: node tools/shot-auto.js outdir [tier] [pilot] [seed]
   Screenshots every few seconds, and every console error. */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const { spawn } = require("child_process");
const out = process.argv[2];
const tier = +process.argv[3] || 2;
const pilot = process.argv[4] || "rosh";
const seed = +process.argv[5] || 7;
require("fs").mkdirSync(out, { recursive: true });
(async () => {
  const srv = spawn(
    process.execPath,
    [path.join(__dirname, "serve.js"), "5182"],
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
  await page.addInitScript(
    (o) => localStorage.setItem("overland_opts", JSON.stringify(o)),
    { tier, pilot, seed },
  );
  await page.goto("http://localhost:5182/#autopilot");
  await page.waitForTimeout(2500);
  await page.click('[data-go="pilots"]');
  await page.click('[data-go="start"]');
  await page.waitForTimeout(500);
  await page.click('[data-go="go"]');
  await page.waitForTimeout(+process.env.SKIP || 0);
  for (let i = 0; i < (+process.env.SHOTS || 8); i++) {
    await page.waitForTimeout(+process.env.EVERY || 5000);
    await page.screenshot({ path: path.join(out, `auto-${i}.png`) });
    const s = await page.evaluate(() => {
      const g = window.TO_GAME;
      return (
        g && {
          state: g.state,
          beat: g.m.beat.n,
          t: +g.m.beat.t.toFixed(1),
          hull: g.m.hull,
          lit: g.m.posts.filter((p) => p.lit).length,
          foes: g.m.foes.filter((f) => f.alive).length,
          zones: g.m.zones.length,
        }
      );
    });
    console.log(i, JSON.stringify(s));
  }
  console.log(
    errors.length ? "ERRORS:\n" + errors.join("\n") : "no console errors",
  );
  await browser.close();
  srv.kill();
})();
