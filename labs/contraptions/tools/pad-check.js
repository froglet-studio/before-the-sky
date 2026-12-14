/* A pretend gamepad plays the built lab page (round 3, the 3D page): grab and lift, make a part from the palette, join
   it and cut it, crank the Space cell, drive, stop time; then every scene is loaded and photographed.
   node labs/contraptions/tools/pad-check.js [outDir] — fails on any page error or any step that does not do its job. */
"use strict";
const { chromium } = require("playwright");
const path = require("path");
const fs = require("fs");
require("./build.js");
(async () => {
  const outDir = path.resolve(process.argv[2] || path.join(__dirname, "..", "out"));
  fs.mkdirSync(outDir, { recursive: true });
  const browser = await chromium.launch({ args: ["--use-gl=swiftshader", "--enable-unsafe-swiftshader", "--ignore-gpu-blocklist"] });
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1 });
  const errors = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await page.addInitScript(() => {
    const pad = { connected: true, mapping: "standard", axes: [0, 0, 0, 0], buttons: Array.from({ length: 17 }, () => ({ pressed: false, value: 0 })) };
    navigator.getGamepads = () => [pad];
    window.__press = (i, on) => ((pad.buttons[i].pressed = on), (pad.buttons[i].value = on ? 1 : 0));
    window.__axis = (i, v) => (pad.axes[i] = v);
  });
  await page.goto("file://" + path.join(__dirname, "..", "dist", "index.html"));
  await page.waitForFunction(() => window.LAB && LAB.page && LAB.page.W && LAB.page.W.t > 1.5, null, { timeout: 120000 });
  const opened = await page.evaluate(() => ({ tasks: (LAB.page.W.tasks || []).length, signs: document.querySelectorAll("#labels .sign").length, card: document.getElementById("scene").innerText }));
  // wait in the sim's own time (a software renderer runs the page slowly)
  const simWait = async (s) => {
    const t0 = await page.evaluate(() => LAB.page.W.t);
    await page.waitForFunction((t) => LAB.page.W.t >= t, t0 + s, { timeout: 120000 });
  };
  const frames = (n) => page.evaluate((n) => new Promise((r) => { const f = () => (--n > 0 ? requestAnimationFrame(f) : r()); requestAnimationFrame(f); }), n);
  const press = (i, on) => page.evaluate(([i, on]) => window.__press(i, on), [i, on]);
  const tap = async (i) => {
    await press(i, true);
    await frames(3);
    await press(i, false);
    await frames(3);
  };
  const axis = (i, v) => page.evaluate(([i, v]) => window.__axis(i, v), [i, v]);
  const A = 0, B = 1, X = 2, Y = 3, RT = 7, VIEW = 8, L3 = 10, UP = 12;
  const results = [];
  const check = (name, ok, detail = "") => results.push(`${ok ? "ok  " : "FAIL"}  ${name}${detail ? ": " + detail : ""}`);

  // 0. the page opens on the first lab: point at the lead block on its balance, hold d-pad up, and the first experiment ticks
  check("the page opens on the first lab, with its signs and an experiment to try", opened.tasks === 10 && opened.signs >= 8 && /Try/i.test(opened.card), `${opened.signs} signs, ${opened.tasks} experiments`);
  await page.evaluate(() => {
    const q = LAB.page.W.parts.lanes.M[5].part; // the timber block on its balance (any part of the lane turns the lane)
    LAB.page.aim(q.x, q.y, q.z, [q.x + 0.5, 2.4, q.z + 4]);
  });
  await frames(3);
  const onMass = await page.evaluate(() => LAB.page.hand.crank && LAB.page.hand.crank.gang);
  await page.screenshot({ path: path.join(outDir, "first-lab.png") });
  await press(UP, true);
  await simWait(1.8);
  await press(UP, false);
  await simWait(5);
  const exp0 = await page.evaluate(() => ({ ok: LAB.page.W.tasks[0].ok, tilt: LAB.page.W.tilt(LAB.page.W.parts.lanes.M[0]), space: LAB.page.W.parts.lanes.S[0].j.set, card: document.getElementById("scene").innerText }));
  check("d-pad up on a Mass block strains the whole Mass lane, no other, and ticks the first experiment", onMass === "M" && exp0.ok && exp0.tilt > 30 && exp0.space === 0 && /1 of 10/.test(exp0.card), `lead's balance at ${exp0.tilt.toFixed(0)}°, Space clamps at ${exp0.space}`);
  await page.screenshot({ path: path.join(outDir, "first-lab-mass.png") });
  await page.evaluate(() => LAB.page.load("toybox"));
  await simWait(1.5);

  // 1. grab a block with A, look up with the right stick: it rises with the hand
  const t1 = await page.evaluate(() => {
    const W = LAB.page.W;
    const b = W.bodies.find((o) => o.mat === "timber" && o.spec.label === "timber block");
    LAB.page.aim(b.x, b.y, b.z, [b.x, 2.2, b.z + 6]);
    return { id: b.id, y: b.y };
  });
  await frames(3);
  await tap(A);
  await axis(3, -1);
  await simWait(0.5);
  await axis(3, 0);
  await simWait(0.8);
  const lifted = await page.evaluate((id) => ({ grab: !!LAB.page.W.grab, y: LAB.page.W.bodies.find((b) => b.id === id).y }), t1.id);
  check("A grabs a block and looking up lifts it", lifted.grab && lifted.y > t1.y + 0.8, `${t1.y.toFixed(2)} → ${lifted.y.toFixed(2)} m`);
  await tap(A);
  await simWait(1);
  check("A again lets it go", !(await page.evaluate(() => !!LAB.page.W.grab)));

  // 2. Y opens the part palette, A makes the part and puts it in the hand
  await page.evaluate(() => LAB.page.aim(0, 0, 4, [0, 3, 10]));
  await frames(3);
  const n0 = await page.evaluate(() => LAB.page.W.bodies.length);
  await tap(Y);
  const open = await page.evaluate(() => !document.getElementById("palette").classList.contains("hide"));
  await tap(A);
  await frames(4);
  const made = await page.evaluate(() => ({ n: LAB.page.W.bodies.length, grab: !!LAB.page.W.grab, id: LAB.page.W.grab && LAB.page.W.grab.b.id }));
  check("Y opens the palette and A makes a part into the hand", open && made.n === n0 + 1 && made.grab, `${n0} → ${made.n} parts`);
  await page.screenshot({ path: path.join(outDir, "workshop-holding.png") });

  // 3. X joins what is held to what it rests on (here the floor); B cuts the joint again
  await simWait(0.8);
  const j0 = await page.evaluate(() => LAB.page.W.joints.length);
  await tap(X);
  const j1 = await page.evaluate(() => LAB.page.W.joints.length);
  check("X joins the held part to what it touches", j1 === j0 + 1, `${j0} → ${j1} joints`);
  await tap(A);
  await simWait(0.3);
  await page.evaluate((id) => {
    const b = LAB.page.W.bodies.find((o) => o.id === id);
    LAB.page.aim(b.x, b.y - 0.05, b.z);
  }, made.id);
  await frames(3);
  await tap(B);
  const j2 = await page.evaluate(() => LAB.page.W.joints.length);
  check("B cuts the joint nearest the hand", j2 === j0, `${j1} → ${j2} joints`);

  // 4. the d-pad cranks the clamp the hand points at: the Space cell swells
  const s0 = await page.evaluate(() => {
    const c = LAB.page.W.parts.cell;
    LAB.page.aim(c.x, c.y, c.z, [c.x, 2.5, c.z + 5]);
    return c.s;
  });
  await frames(3);
  await press(UP, true);
  await simWait(1.5);
  await press(UP, false);
  await simWait(0.5);
  const s1 = await page.evaluate(() => LAB.page.W.parts.cell.s);
  check("d-pad up cranks the Space cell's clamp and it swells", s1 > s0 * 1.3, `×${(s1 / s0).toFixed(2)}`);
  await page.screenshot({ path: path.join(outDir, "workshop-cell.png") });

  // 5. L3 takes the wheel, RT drives, L3 steps off
  await tap(L3);
  const x0 = await page.evaluate(() => [LAB.page.mode, LAB.page.W.vessel.chassis.x, LAB.page.W.vessel.chassis.z]);
  await press(RT, true);
  await simWait(2);
  await press(RT, false);
  const x1 = await page.evaluate(() => [LAB.page.W.vessel.chassis.x, LAB.page.W.vessel.chassis.z]);
  const went = Math.hypot(x1[0] - x0[1], x1[1] - x0[2]);
  check("L3 takes the wheel and RT drives the vessel", x0[0] === "drive" && went > 2, `${went.toFixed(2)} m`);
  await page.screenshot({ path: path.join(outDir, "workshop-drive.png") });
  await tap(L3);
  check("L3 again steps off", (await page.evaluate(() => LAB.page.mode)) === "build");

  // 6. View stops time and starts it
  await tap(VIEW);
  const fr = await page.evaluate(() => LAB.page.frozen);
  const tA = await page.evaluate(() => LAB.page.W.t);
  await frames(10);
  const tB = await page.evaluate(() => LAB.page.W.t);
  await tap(VIEW);
  check("View stops time", fr && tA === tB && !(await page.evaluate(() => LAB.page.frozen)));

  // 7. every scene loads, runs a second and is photographed
  const ids = await page.evaluate(() => LAB.SCENES.map((s) => s.id));
  for (const id of ids) {
    await page.evaluate((id) => LAB.page.load(id), id);
    await simWait(1);
    await page.screenshot({ path: path.join(outDir, `${id}.png`) });
  }
  check(`all ${ids.length} scenes load and run`, errors.length === 0, errors.slice(0, 3).join(" | "));
  await browser.close();
  console.log(results.join("\n"));
  const failed = results.filter((r) => r.startsWith("FAIL")).length;
  console.log(`\n${results.length - failed}/${results.length} pad checks pass`);
  process.exit(failed || errors.length ? 1 : 0);
})();
