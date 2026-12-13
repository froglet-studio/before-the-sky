/* Load the lab's sim into Node exactly as its page does: each file in order, sharing one global TO. */
"use strict";
const fs = require("fs");
const path = require("path");
const vm = require("vm");
const root = path.join(__dirname, "..", "..", "..");
const ORDER = require("../order.json");
for (const f of [...ORDER.sim, ...ORDER.view])
  if (fs.existsSync(path.join(root, f)))
    vm.runInThisContext(fs.readFileSync(path.join(root, f), "utf8"), {
      filename: f,
    });
module.exports = globalThis.TO;
