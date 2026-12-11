/* Meet a Marauder in the real page and photograph it: node tools/shot-rig.js outdir */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const { spawn } = require("child_process");
const out = process.argv[2];
require("fs").mkdirSync(out, { recursive: true });
(async () => {
  const srv = spawn(
    process.execPath,
    [path.join(__dirname, "serve.js"), "5188"],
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
  await page.addInitScript(() =>
    localStorage.setItem(
      "overland_opts",
      JSON.stringify({ tier: 3, pilot: "rosh", seed: 4 }),
    ),
  );
  await page.goto("http://localhost:5188/");
  await page.waitForTimeout(2500);
  await page.click('[data-go="pilots"]');
  await page.click('[data-go="start"]');
  await page.waitForTimeout(500);
  await page.click('[data-go="go"]');
  await page.waitForTimeout(4500);
  const info = await page.evaluate(() => {
    const m = window.TO_GAME.m;
    const r = m.foes.find((f) => f.type === "marauder"); const p = { x: r.x, z: r.z, yaw: 0.6 }; r.x += 0; const g = [r];
    const c = m.craft;
    const fx = Math.sin(p.yaw);
    const fz = Math.cos(p.yaw);
    const x = p.x - fx * 16;
    const z = p.z - fz * 16;
    c.p = [x, m.land.h(x, z) + 1.2, z];
    c.v = [0, 0, 0]; r.yaw = p.yaw + 2.2; r.vx = 0; r.vz = 0;
    c.q = [0, Math.sin(p.yaw / 2), 0, Math.cos(p.yaw / 2)];
    return { rigs: m.foes.filter((f) => f.type === "marauder").length };
  });
  console.log(info);
  // held still: the rig comes to the craft
  for (let i = 0; i < 7; i++) {
    await page.waitForTimeout(600);
    await page.screenshot({ path: path.join(out, `rig-${i}.png`) });
  }
  console.log(
    errors.length ? "ERRORS:\n" + errors.join("\n") : "no console errors",
  );
  await browser.close();
  srv.kill();
})();
