/* Every bar: node checks/all.js */
"use strict";
const { execFileSync } = require("child_process");
let bad = 0;
for (const f of [
  "physics.check.js",
  "game.check.js",
  "../labs/contraptions/checks/bars.js",
]) {
  try {
    process.stdout.write(
      execFileSync(process.execPath, [require("path").join(__dirname, f)], {
        encoding: "utf8",
      }),
    );
  } catch (e) {
    process.stdout.write(e.stdout || "");
    bad++;
  }
}
process.exit(bad ? 1 : 0);
