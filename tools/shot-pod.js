/* Ram an ember pod with foes beside it in the real page and photograph the burst: node tools/shot-pod.js outdir */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const { spawn } = require("child_process");
const out = process.argv[2];
require("fs").mkdirSync(out, { recursive: true });
(async () => {
  const srv = spawn(
    process.execPath,
    [path.join(__dirname, "serve.js"), "5193"],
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
      JSON.stringify({ tier: 1, pilot: "rosh", seed: 4 }),
    ),
  );
  await page.goto("http://localhost:5193/");
  await page.waitForTimeout(2500);
  await page.click('[data-go="pilots"]');
  await page.click('[data-go="start"]');
  await page.waitForTimeout(500);
  await page.click('[data-go="go"]');
  await page.waitForTimeout(4500);
  const info = await page.evaluate(() => {
    const m = window.TO_GAME.m;
    const g = m.pods; const a = g[0]; const p = { x: a.x, z: a.z, yaw: 0.6 }; for (let k = 0; k < 3; k++) { const f = m.foes.find((f) => f.alive && f.type === "biter" && !f._moved); if (f) { f._moved = 1; f.x = a.x + (k - 1) * 3; f.z = a.z + 2; } }
    const c = m.craft;
    const fx = Math.sin(p.yaw);
    const fz = Math.cos(p.yaw);
    const x = p.x - fx * 22;
    const z = p.z - fz * 22;
    c.p = [x, m.land.h(x, z) + 1.2, z];
    c.v = [fx * 22, 0, fz * 22];
    c.q = [0, Math.sin(p.yaw / 2), 0, Math.cos(p.yaw / 2)];
    return { pods: g.length };
  });
  console.log(info);
  await page.keyboard.down("w");
  for (let i = 0; i < 7; i++) {
    await page.waitForTimeout(600);
    await page.screenshot({ path: path.join(out, `pod-${i}.png`) });
  }
  console.log(
    errors.length ? "ERRORS:\n" + errors.join("\n") : "no console errors",
  );
  await browser.close();
  srv.kill();
})();
