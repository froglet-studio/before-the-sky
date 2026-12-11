/* Load the sim into Node exactly as the page loads it: each file in order, sharing one global TO. */
"use strict";
const fs = require("fs");
const path = require("path");
const vm = require("vm");
const ORDER = require("../src/sim/order.json");
for (const f of ORDER)
  vm.runInThisContext(
    fs.readFileSync(path.join(__dirname, "..", "src", "sim", f), "utf8"),
    { filename: f },
  );
module.exports = globalThis.TO;
