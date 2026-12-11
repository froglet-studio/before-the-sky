/* A pretend gamepad drives the real page: menus by d-pad and A, then RT to drive and every face button.
   node tools/pad-check.js — prints what each button did. */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const { spawn } = require("child_process");
(async () => {
  const srv = spawn(
    process.execPath,
    [path.join(__dirname, "serve.js"), "5184"],
    { stdio: "pipe" },
  );
  await new Promise((r) => srv.stdout.on("data", (d) => /http/.test(d) && r()));
  const browser = await chromium.launch({
    args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader"],
  });
  const page = await browser.newPage({
    viewport: { width: 1280, height: 720 },
  });
  const errors = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await page.addInitScript(() => {
    const pad = {
      connected: true,
      mapping: "standard",
      vibrationActuator: {
        playEffect: (k, o) => (
          (window.__rumbles = (window.__rumbles || 0) + 1),
          Promise.resolve("complete")
        ),
      },
      axes: [0, 0, 0, 0],
      buttons: Array.from({ length: 17 }, () => ({ pressed: false, value: 0 })),
    };
    window.__pad = pad;
    navigator.getGamepads = () => [pad];
    window.__press = (i, on) => {
      pad.buttons[i].pressed = on;
      pad.buttons[i].value = on ? 1 : 0;
    };
  });
  await page.goto("http://localhost:5184/");
  await page.waitForTimeout(2500);
  const tap = async (i) => {
    await page.evaluate((i) => window.__press(i, true), i);
    await page.waitForTimeout(250);
    await page.evaluate((i) => window.__press(i, false), i);
    await page.waitForTimeout(400);
  };
  await tap(13); // d-pad: focus the big button
  await tap(0); // A: Drive → pilots
  await tap(0); // A: Set out
  await page.waitForTimeout(500);
  await tap(0); // A: Drive (brief)
  await page.waitForTimeout(3800);
  await page.evaluate(() => window.__press(7, true)); // RT
  await page.waitForTimeout(2000);
  const log = [];
  const names = { 0: "A", 2: "X", 3: "Y", 1: "B", 4: "LB", 5: "RB" };
  await page.evaluate(() => {
    window.__no = [];
    const s = TO.Mission.step;
    TO.Mission.step = (m, i, dt) => {
      const r = s(m, i, dt);
      m.events.forEach((e) => e.t === "no" && window.__no.push(e.why));
      return r;
    };
  });
  for (const i of [0, 5, 3, 2, 1, 4]) {
    const before = await page.evaluate(() => ({
      casts: TO_GAME.m.stats.casts,
      hops: TO_GAME.m.stats.hops,
      boost: TO_GAME.m.craft.boost,
    }));
    await tap(i);
    const after = await page.evaluate(() => ({
      casts: TO_GAME.m.stats.casts,
      hops: TO_GAME.m.stats.hops,
      boost: TO_GAME.m.craft.boost,
      held: TO_GAME.m.held.join(""),
    }));
    log.push(
      `${names[i]}: casts ${before.casts}→${after.casts} hops ${before.hops}→${after.hops} boost ${after.boost.toFixed(1)} held ${after.held}`,
    );
    await page.waitForTimeout(600);
  }
  await page.waitForFunction(() => TO_GAME.m.beat.n >= 3, null, {
    timeout: 60000,
  }); // two downbeats: the drum should be felt
  const st = await page.evaluate(() => ({
    state: TO_GAME.state,
    speed: Math.hypot(TO_GAME.m.craft.v[0], TO_GAME.m.craft.v[2]).toFixed(1),
    pad: document.getElementById("hud").classList.contains("pad"),
    label: document.querySelector('.cast[data-a="C"] .pb').textContent,
  }));
  console.log(log.join("\n"));
  console.log(
    await page.evaluate(() =>
      JSON.stringify({
        no: window.__no,
        hops: TO_GAME.m.hops,
        rumbles: window.__rumbles || 0,
      }),
    ),
  );
  console.log(JSON.stringify(st), errors.length ? errors : "no errors");
  await browser.close();
  srv.kill();
})();
