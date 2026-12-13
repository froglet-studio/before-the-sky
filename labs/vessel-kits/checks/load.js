/* Load the lab into Node exactly as its page does: the prototype's core, land and craft, then the lab's own files. */
"use strict";
const fs = require("fs");
const path = require("path");
const vm = require("vm");
const root = path.join(__dirname, "..", "..", "..");
const FILES = require("../order.json").sim;
for (const f of FILES)
  vm.runInThisContext(fs.readFileSync(path.join(root, f), "utf8"), { filename: f });
module.exports = globalThis.TO;
