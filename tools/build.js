/* Build: node tools/build.js → dist/index.html (every script and style inlined) and dist/assets/.
   The page fetches only its own assets/ folder, by relative path. */
"use strict";
const fs = require("fs");
const path = require("path");
const root = path.join(__dirname, "..");
const order = JSON.parse(
  fs.readFileSync(path.join(root, "src/order.json"), "utf8"),
);
const read = (f) => fs.readFileSync(path.join(root, f), "utf8");
const js = [...order.vendor, ...order.sim, ...order.view, ...order.ui]
  .map((f) => `/* ── ${f} ── */\n${read(f)}`)
  .join("\n;\n");
const css = order.css.map(read).join("\n");
let html = read("src/index.html");
// a function replacer, so a $ in the code is never read as a pattern
html = html
  .replace("<!--STYLE-->", () => `<style>\n${css}\n</style>`)
  .replace(
    "<!--SCRIPTS-->",
    () => `<script>\n${js.replace(/<\/script/gi, "<\\/script")}\n</script>`,
  );
const out = path.join(root, "dist");
fs.rmSync(out, { recursive: true, force: true });
fs.mkdirSync(out, { recursive: true });
fs.writeFileSync(path.join(out, "index.html"), html);
fs.cpSync(path.join(root, "assets"), path.join(out, "assets"), {
  recursive: true,
});
// the claude.ai page: the same body without the document skeleton, which the host wraps it in
const body = html.match(/<body>([\s\S]*)<\/body>/)[1];
const head = html
  .match(/<head>([\s\S]*)<\/head>/)[1]
  .replace(/<meta charset[^>]*>\s*/, "")
  .replace(/<meta name="viewport"[^>]*>\s*/, "");
const search =
  '<meta name="claude:search" content="A 3D off-road driving game in the browser: race a buggy across a living valley, light signal posts before nightfall, and dodge the circles foes mark on the ground, which land on every sixth-second drumbeat. Dice rolled each beat pay for boosts and element casts that raise ramps, throw lightning, fold space or stop time. A vehicular action game, like an arcade rally crossed with a tabletop RPG.">';
fs.writeFileSync(
  path.join(out, "artifact.html"),
  head.replace(
    "</title>",
    "</title>\n    " +
      search +
      '\n    <meta name="claude:viewport-fit-sides" content="cover">',
  ) + body,
);
// a syntax check of the sim, view and ui (the vendored library is trusted)
for (const f of [...order.sim, ...order.view, ...order.ui])
  new Function(read(f));
console.log(
  `dist/index.html ${(html.length / 1024).toFixed(0)} KB, assets copied`,
);
