/* Look at the game headless: node tools/shot.js [outdir]  — screenshots of the title, the briefing and a few
   seconds of driving, plus every console error. Exits 1 on any error. */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const { spawn } = require("child_process");
const out = process.argv[2] || path.join(__dirname, "..", "out");
require("fs").mkdirSync(out, { recursive: true });
(async () => {
  const srv = spawn(
    process.execPath,
    [path.join(__dirname, "serve.js"), "5181"],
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
  await page.goto("http://localhost:5181/");
  await page.waitForTimeout(5000);
  await page.screenshot({ path: path.join(out, "1-title.png") });
  await page.click('[data-go="pilots"]');
  await page.waitForTimeout(600);
  await page.screenshot({ path: path.join(out, "2-pilots.png") });
  await page.click('[data-go="start"]');
  await page.waitForTimeout(1500);
  await page.screenshot({ path: path.join(out, "3-brief.png") });
  await page.click('[data-go="go"]');
  await page.waitForTimeout(3600);
  await page.keyboard.down("KeyW");
  await page.waitForTimeout(2500);
  await page.screenshot({ path: path.join(out, "4-drive.png") });
  await page.keyboard.down("KeyD");
  await page.waitForTimeout(900);
  await page.keyboard.up("KeyD");
  await page.keyboard.press("ShiftLeft");
  await page.waitForTimeout(2500);
  await page.screenshot({ path: path.join(out, "5-drive.png") });
  const info = await page.evaluate(() => {
    const g = window.TO_GAME;
    return g
      ? {
          state: g.state,
          beat: g.m.beat.n,
          hull: g.m.hull,
          speed: Math.hypot(g.m.craft.v[0], g.m.craft.v[2]),
        }
      : null;
  });
  console.log(JSON.stringify(info));
  console.log(
    errors.length ? "ERRORS:\n" + errors.join("\n") : "no console errors",
  );
  await browser.close();
  srv.kill();
  process.exit(errors.length ? 1 : 0);
})();
