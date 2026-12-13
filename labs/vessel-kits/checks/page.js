/* The page bar: a pretend gamepad drives the built lab page. node labs/vessel-kits/checks/page.js [shots dir]
   Every slot fires from its pad button on both vessels, A swaps the vessel, and the page logs no errors. */
"use strict";
const path = require("path");
const fs = require("fs");
const { chromium } = require("playwright");
require("../build.js");
const shots = process.argv[2];
(async () => {
  const browser = await chromium.launch({ args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1 });
  const errors = [];
  page.on("pageerror", (e) => errors.push(e.message));
  page.on("console", (m) => m.type() === "error" && errors.push(m.text()));
  await page.addInitScript(() => {
    const pad = {
      connected: true,
      mapping: "standard",
      axes: [0, 0, 0, 0],
      buttons: Array.from({ length: 17 }, () => ({ pressed: false, value: 0 })),
    };
    navigator.getGamepads = () => [pad];
    window.__press = (i, on) => {
      pad.buttons[i].pressed = on;
      pad.buttons[i].value = on ? 1 : 0;
    };
  });
  await page.goto("file://" + path.join(__dirname, "..", "dist", "index.html"));
  await page.waitForTimeout(1500);
  const tap = async (i) => {
    await page.evaluate((i) => window.__press(i, true), i);
    await page.waitForTimeout(150);
    await page.evaluate((i) => window.__press(i, false), i);
    await page.waitForTimeout(450);
  };
  const shot = async (name) => shots && (fs.mkdirSync(shots, { recursive: true }), await page.screenshot({ path: path.join(shots, name + ".png") }));
  let fails = 0;
  const yes = (name, ok, note) => {
    if (!ok) fails++;
    console.log(`${ok ? "ok  " : "FAIL"}  ${name}${note ? `: ${note}` : ""}`);
  };
  await page.evaluate(() => window.__press(7, true)); // RT
  await page.waitForTimeout(1500);
  await page.evaluate(() => window.__press(7, false));
  const moved = await page.evaluate(() => Math.hypot(...window.__lab.L.craft.v));
  yes("RT drives", moved > 3, `${moved.toFixed(1)} m/s`);
  await page.waitForTimeout(800);
  // the tanks are the pilot's, shared across vessels: four vessels' casts need more than three of each, so free them
  await tap(13);
  yes("d-pad down frees the crystals", await page.evaluate(() => window.__lab.L.free));
  const want = { hauler: ["causeway", "lance", "bore", "clamp"], racer: ["kicker", "bolt", "scoop", "surge"], strider: ["walls", "overload", "sinkhole", "rewind"], runner: ["pillar", "harpoon", "blink", "pivot"] };
  for (const v of ["hauler", "racer", "strider", "runner"]) {
    const now = await page.evaluate(() => window.__lab.L.vessel);
    yes(`A swapped to the ${v}`, now === v, now);
    await page.evaluate(() => (window.__lab.casts.length = 0));
    for (const [b, name] of [[3, "Y"], [2, "X"], [1, "B"], [4, "LB"]]) {
      await tap(b);
      if (b === 3) await page.waitForTimeout(400), await shot(`${v}-mass`);
      if (b === 1) await page.waitForTimeout(300), await shot(`${v}-space`);
    }
    const casts = await page.evaluate(() => window.__lab.casts.slice());
    yes(`${v}: Y X B LB cast ${want[v].join(" ")}`, casts.join() === want[v].join(), casts.join(" "));
    await tap(0);
    await page.waitForTimeout(300);
  }
  await shot("after");
  yes("no page errors", !errors.length, errors.slice(0, 3).join(" | "));
  await browser.close();
  console.log(fails ? `${fails} page bars failed` : "all vessel kits page bars passed");
  process.exit(fails ? 1 : 0);
})();
