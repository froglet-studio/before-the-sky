/* A pretend gamepad plays the built lab page: grab a part and lift it, drive, crank the crystal cell and the strain hammer.
   node labs/contraptions/tools/pad-check.js [outDir] — screenshots of every scene, fails on any page error. */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const fs = require("fs");
require("./build.js");
(async () => {
  const outDir = path.resolve(process.argv[2] || path.join(__dirname, "..", "out"));
  fs.mkdirSync(outDir, { recursive: true });
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1 });
  const errors = [];
  page.on("pageerror", (e) => errors.push(e.message));
  page.on("console", (m) => m.type() === "error" && errors.push(m.text()));
  await page.addInitScript(() => {
    const pad = { connected: true, mapping: "standard", axes: [0, 0, 0, 0], buttons: Array.from({ length: 17 }, () => ({ pressed: false, value: 0 })) };
    navigator.getGamepads = () => [pad];
    window.__press = (i, on) => ((pad.buttons[i].pressed = on), (pad.buttons[i].value = on ? 1 : 0));
    window.__axis = (i, v) => (pad.axes[i] = v);
  });
  await page.goto("file://" + path.join(__dirname, "..", "dist", "index.html"));
  await page.waitForTimeout(1500);
  const tap = async (i) => {
    await page.evaluate((i) => window.__press(i, true), i);
    await page.waitForTimeout(120);
    await page.evaluate((i) => window.__press(i, false), i);
    await page.waitForTimeout(200);
  };
  const results = [];
  const check = (name, ok, detail = "") => results.push(`${ok ? "ok  " : "FAIL"}  ${name}${detail ? ": " + detail : ""}`);
  // put the hand on the first plank and grab it with A, lift it with the right stick
  const target = await page.evaluate(() => {
    const W = LAB.page.W;
    const c = LAB.page.cam;
    const p = W.bodies
      .filter((b) => b.kind === "part" && b.mat === "timber" && b.hh < 0.2)
      .sort((a, b) => Math.abs(a.x - c.x) - Math.abs(b.x - c.x))[0]; // the plank nearest the middle of the screen
    LAB.page.aim(p.x, p.y);
    return { id: p.id, y: p.y };
  });
  await tap(0);
  await page.evaluate(() => window.__axis(3, -1));
  await page.waitForTimeout(500);
  await page.evaluate(() => window.__axis(3, 0));
  await page.waitForTimeout(300);
  const lifted = await page.evaluate((id) => {
    const W = LAB.page.W;
    return { grab: !!W.grab, y: W.bodies.find((b) => b.id === id).y };
  }, target.id);
  check("A grabs a plank and the right stick lifts it", lifted.grab && lifted.y > target.y + 1.5, `${target.y.toFixed(2)} → ${lifted.y.toFixed(2)} m`);
  await tap(0);
  await page.screenshot({ path: path.join(outDir, "toybox.png") });
  // drive with RT
  const x0 = await page.evaluate(() => LAB.page.W.vessel.chassis.x);
  await page.evaluate(() => window.__press(7, true));
  await page.waitForTimeout(1500);
  await page.evaluate(() => window.__press(7, false));
  const x1 = await page.evaluate(() => LAB.page.W.vessel.chassis.x);
  check("RT drives the vessel", x1 - x0 > 2, `${(x1 - x0).toFixed(2)} m`);
  const go = (id) => page.evaluate((id) => LAB.page.load(LAB.SCENES.findIndex((s) => s.id === id)), id);
  // the crystal cell: hold d-pad up to crank
  await go("battery");
  await page.waitForTimeout(500);
  await page.evaluate(() => {
    const W = LAB.page.W;
    LAB.page.aim(W.parts.crystal.x, W.parts.crystal.y);
  });
  await page.evaluate(() => window.__press(12, true));
  await page.waitForTimeout(4500);
  await page.evaluate(() => window.__press(12, false));
  const cell = await page.evaluate(() => LAB.page.W.parts.cell.e.M);
  check("d-pad up cranks the crystal cell and fills it", cell > 100, `${cell} units`);
  await page.screenshot({ path: path.join(outDir, "battery.png") });
  // the strain hammer: d-pad up at the yoke winds the clamp and the head shows more Mass
  await go("strain-hammer");
  await page.waitForTimeout(500);
  const m0 = await page.evaluate(() => {
    const W = LAB.page.W;
    LAB.page.aim(W.parts.head.x, W.parts.head.y + 0.3);
    return W.parts.head.m;
  });
  await page.evaluate(() => window.__press(12, true));
  await page.waitForTimeout(3000);
  await page.evaluate(() => window.__press(12, false));
  const m1 = await page.evaluate(() => LAB.page.W.parts.head.m);
  check("d-pad up winds the hammer's clamp and the head grows heavy", m1 > m0 * 2, `${m0.toFixed(1)} → ${m1.toFixed(1)} kg`);
  await page.screenshot({ path: path.join(outDir, "strain-hammer-wound.png") });
  const ids = await page.evaluate(() => LAB.SCENES.map((s) => s.id));
  for (const id of ids) {
    await go(id);
    await page.waitForTimeout(2500);
    await page.screenshot({ path: path.join(outDir, `${id}.png`) });
  }
  await browser.close();
  check("no page errors", errors.length === 0, errors.join(" | "));
  console.log(results.join("\n"));
  process.exit(results.some((r) => r.startsWith("FAIL")) ? 1 : 0);
})();
