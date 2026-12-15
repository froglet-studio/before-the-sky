/* Build the lab's page: node labs/vessel-kits/build.js → labs/vessel-kits/dist/index.html, one file with every
   script, style and font inlined (it fetches nothing), and dist/artifact.html, the body for a claude.ai page. */
"use strict";
const fs = require("fs");
const path = require("path");
const here = __dirname;
const root = path.join(here, "..", "..");
const order = require("./order.json");
const read = (f) => fs.readFileSync(path.join(root, f), "utf8");
const js = [...order.vendor, ...order.sim, ...order.view, ...order.ui]
  .map((f) => `/* ── ${f} ── */\n${read(f)}`)
  .join("\n;\n");
const font = fs.readFileSync(path.join(root, "assets/fonts/ChakraPetch-SemiBold.woff2")).toString("base64");
const css = order.css.map(read).join("\n").replace("FONT_CHAKRA", `data:font/woff2;base64,${font}`);
const html = fs
  .readFileSync(path.join(here, "index.html"), "utf8")
  .replace("<!--STYLE-->", () => `<style>\n${css}\n</style>`)
  .replace("<!--SCRIPTS-->", () => `<script>\n${js.replace(/<\/script/gi, "<\\/script")}\n</script>`);
const out = path.join(here, "dist");
fs.mkdirSync(out, { recursive: true });
fs.writeFileSync(path.join(out, "index.html"), html);
const body = html.match(/<body>([\s\S]*)<\/body>/)[1];
const head = html
  .match(/<head>([\s\S]*)<\/head>/)[1]
  .replace(/<meta charset[^>]*>\s*/, "")
  .replace(/<meta name="viewport"[^>]*>\s*/, "");
fs.writeFileSync(path.join(out, "artifact.html"), head + body);
for (const f of [...order.sim, ...order.view, ...order.ui]) new Function(read(f));
console.log(`labs/vessel-kits/dist/index.html ${(html.length / 1024).toFixed(0)} KB`);
