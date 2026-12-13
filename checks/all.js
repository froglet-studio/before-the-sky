/* Every bar: node checks/all.js */
"use strict";
const { execFileSync } = require("child_process");
const fs = require("fs");
const path = require("path");
let bad = 0;
// the prototype's bars, then every lab's sim bars (labs/<name>/checks/bars.js)
const labs = path.join(__dirname, "..", "labs");
const files = [
  ...["physics.check.js", "game.check.js"].map((f) => path.join(__dirname, f)),
  ...(fs.existsSync(labs) ? fs.readdirSync(labs) : [])
    .map((d) => path.join(labs, d, "checks", "bars.js"))
    .filter((f) => fs.existsSync(f)),
];
for (const f of files) {
  try {
    process.stdout.write(
      execFileSync(process.execPath, [f], {
        encoding: "utf8",
      }),
    );
  } catch (e) {
    process.stdout.write(e.stdout || "");
    bad++;
  }
}
process.exit(bad ? 1 : 0);
