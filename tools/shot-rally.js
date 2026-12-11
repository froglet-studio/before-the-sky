/* Start a rally in the real page and photograph the grid and the first gates: node tools/shot-rally.js outdir */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const { spawn } = require("child_process");
const out = process.argv[2];
require("fs").mkdirSync(out, { recursive: true });
(async () => {
  const srv = spawn(
    process.execPath,
    [path.join(__dirname, "serve.js"), "5195"],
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
      JSON.stringify({ tier: 2, pilot: "rosh", seed: 4, kind: "rally" }),
    ),
  );
  await page.goto("http://localhost:5195/");
  await page.waitForTimeout(2500);
  await page.click('[data-go="pilots"]');
  await page.click('[data-go="start"]');
  await page.waitForTimeout(500);
  await page.click('[data-go="go"]');
  await page.waitForTimeout(4500);
  const info = await page.evaluate(() => {
    const m = window.TO_GAME.m;
    const g = m.posts; const p = { yaw: 0 };
    void p;
    return { gates: g.length };
  });
  console.log(info);
  await page.keyboard.down("w");
  for (let i = 0; i < 6; i++) {
    await page.waitForTimeout(1500);
    await page.screenshot({ path: path.join(out, `rally-${i}.png`) });
  }
  console.log(
    errors.length ? "ERRORS:\n" + errors.join("\n") : "no console errors",
  );
  await browser.close();
  srv.kill();
})();
