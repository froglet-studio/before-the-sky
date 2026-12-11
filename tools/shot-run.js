/* Walk an expedition's screens in the real page: node tools/shot-run.js outdir
   Starts an expedition, wins the first leg by placing the craft at the last post, photographs the haven,
   takes a card with the keyboard, and photographs the next briefing. Fails on console errors. */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const { spawn } = require("child_process");
const out = process.argv[2];
require("fs").mkdirSync(out, { recursive: true });
(async () => {
  const srv = spawn(
    process.execPath,
    [path.join(__dirname, "serve.js"), "5184"],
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
      JSON.stringify({ tier: 1, pilot: "ekora", seed: 4 }),
    ),
  );
  await page.goto("http://localhost:5184/");
  await page.waitForTimeout(2500);
  await page.click('[data-go="pilots"]');
  await page.screenshot({ path: path.join(out, "pilots.png") });
  await page.click('[data-go="expedition"]');
  await page.waitForTimeout(600);
  await page.screenshot({ path: path.join(out, "brief-1.png") });
  await page.click('[data-go="go"]');
  await page.waitForTimeout(4200);
  await page.evaluate(() => {
    const m = window.TO_GAME.m;
    m.posts.forEach((p, i) => (p.lit = i > 0));
    const p = m.posts[0];
    m.craft.p = [p.x, m.land.h(p.x, p.z) + 1.5, p.z];
    m.craft.v = [0, 0, 0];
    m.beat.t = 5.9;
    m.shards = 48;
    m.hull -= 10;
  });
  await page.waitForFunction(
    () => document.querySelector(".menu.haven"),
    null,
    { timeout: 40000 },
  );
  await page.waitForTimeout(500);
  await page.screenshot({ path: path.join(out, "haven.png") });
  await page.click('[data-go="event"]:not([disabled])');
  await page.waitForTimeout(300);
  for (const k of ["mend", "second"]) {
    const b = await page.$(`[data-go="buy"][data-arg="${k}"]:not([disabled])`);
    if (b) await b.click();
    await page.waitForTimeout(200);
  }
  await page.screenshot({ path: path.join(out, "haven-2.png") });
  await page.keyboard.press("1");
  await page.waitForTimeout(400);
  await page.keyboard.press("2");
  await page.waitForTimeout(800);
  await page.screenshot({ path: path.join(out, "brief-2.png") });
  const run = await page.evaluate(() => localStorage.getItem("overland_run"));
  console.log("run", run && JSON.parse(run).leg, run && JSON.parse(run).taken);
  console.log(
    errors.length ? "ERRORS:\n" + errors.join("\n") : "no console errors",
  );
  await browser.close();
  srv.kill();
})();
