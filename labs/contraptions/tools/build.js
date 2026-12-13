/* Build the lab into one file: node labs/contraptions/tools/build.js → labs/contraptions/dist/index.html (every script
   inlined; opens from disk) and dist/artifact.html (the same page body, for a claude.ai playtest page). */
"use strict";
const fs = require("fs");
const path = require("path");
const root = path.join(__dirname, "..");
const order = ["../../../vendor/three.min.js", ...require("../src/order.json"), "view.js", "ui.js"];
const js = order.map((f) => `/* ── ${path.basename(f)} ── */\n${fs.readFileSync(path.join(root, "src", f), "utf8")}`).join("\n;\n");
for (const f of order.slice(1)) new Function(fs.readFileSync(path.join(root, "src", f), "utf8")); // a syntax check
let html = fs.readFileSync(path.join(root, "index.html"), "utf8");
html = html
  .replace(/\s*<script src="[^"]+"><\/script>/g, "")
  .replace("<!--SCRIPTS-->", () => `<script>\n${js.replace(/<\/script/gi, "<\\/script")}\n</script>`);
const out = path.join(root, "dist");
fs.mkdirSync(out, { recursive: true });
fs.writeFileSync(path.join(out, "index.html"), html);
const head = html
  .match(/<head>([\s\S]*)<\/head>/)[1]
  .replace(/<meta charset[^>]*>\s*/, "")
  .replace(/<meta name="viewport"[^>]*>\s*/, "");
const body = html.match(/<body>([\s\S]*)<\/body>/)[1];
fs.writeFileSync(path.join(out, "artifact.html"), head + body);
console.log(`labs/contraptions/dist/index.html ${(html.length / 1024).toFixed(0)} KB`);
