// The 30 creature outlines curves.py uses: 3 seeds of each of the 10 body plans of the eigen body-plans corpus
// (creatures.js, from TumultTTG PR 205). Writes results/creatures.json.  node make_creatures.js
const C = require("./creatures.js");
const out = [];
for (const p of C.PLANS) for (let s = 0; s < 3; s++) out.push({ name: p + "/" + s, pts: C.outline(C.make(p, s + 100), 512) });
require("fs").writeFileSync(__dirname + "/results/creatures.json", JSON.stringify(out));
console.log(out.length, "outlines");
