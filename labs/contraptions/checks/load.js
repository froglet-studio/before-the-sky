/* Load the lab's sim into Node exactly as the page loads it: each file in order, sharing one global LAB. */
"use strict";
const fs = require("fs");
const path = require("path");
const vm = require("vm");
const ORDER = require("../src/order.json");
for (const f of ORDER) {
  const p = path.join(__dirname, "..", "src", f);
  if (fs.existsSync(p)) vm.runInThisContext(fs.readFileSync(p, "utf8"), { filename: f });
}
module.exports = globalThis.LAB;
