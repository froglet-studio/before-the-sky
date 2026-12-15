/* Headless screenshots of the lab page; fails on any console error.
   node labs/living-land/checks/shot.js [outdir]   (build first: node labs/living-land/build.js) */
"use strict";
const path = require("path");
const fs = require("fs");
const { chromium } = require("playwright");
(async () => {
  const out = process.argv[2] || path.join(__dirname, "..", "dist", "shots");
  fs.mkdirSync(out, { recursive: true });
  const browser = await chromium.launch({
    args: ["--use-gl=swiftshader", "--enable-unsafe-swiftshader"],
  });
  const page = await browser.newPage({
    viewport: { width: 1280, height: 720 },
  });
  const errors = [];
  page.on("console", (m) => m.type() === "error" && errors.push(m.text()));
  page.on("pageerror", (e) => errors.push(String(e)));
  await page.goto("file://" + path.join(__dirname, "..", "dist", "index.html"));
  await page.waitForTimeout(1500);
  await page.screenshot({ path: path.join(out, "1-start.png") });
  await page.keyboard.down("KeyW");
  await page.waitForTimeout(1200);
  await page.keyboard.press("Digit1"); // a ramp ahead
  await page.waitForTimeout(250);
  await page.screenshot({ path: path.join(out, "2-ramp.png") });
  await page.waitForTimeout(900);
  await page.screenshot({ path: path.join(out, "3-air.png") });
  await page.keyboard.up("KeyW");
  await page.waitForTimeout(1500);
  await page.keyboard.press("Digit5"); // bore
  await page.keyboard.press("Digit3"); // pour
  await page.waitForTimeout(1500);
  await page.screenshot({ path: path.join(out, "4-bore-pour.png") });
  await page.keyboard.press("Tab");
  await page.waitForTimeout(1500);
  await page.screenshot({ path: path.join(out, "5-volume.png") });
  await browser.close();
  if (errors.length) {
    console.log("console errors:\n" + errors.join("\n"));
    process.exit(1);
  }
  console.log(`shots in ${out}`);
})();
