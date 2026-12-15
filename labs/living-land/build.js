/* Build the lab's page as one file: node labs/living-land/build.js → labs/living-land/dist/index.html and
   dist/artifact.html (the claude.ai page body). */
"use strict";
const fs = require("fs");
const path = require("path");
const here = __dirname;
let html = fs.readFileSync(path.join(here, "index.html"), "utf8");
html = html.replace(/<script src="([^"]+)"><\/script>\n?/g, (m, src) => {
  const js = fs.readFileSync(path.join(here, src), "utf8");
  return `<script>\n/* ── ${src} ── */\n${js.replace(/<\/script/gi, "<\\/script")}\n</script>\n`;
});
html = html.replace("    <!--SCRIPTS-->\n", "");
const out = path.join(here, "dist");
fs.mkdirSync(out, { recursive: true });
fs.writeFileSync(path.join(out, "index.html"), html);
const body = html.match(/<body>([\s\S]*)<\/body>/)[1];
const head = html
  .match(/<head>([\s\S]*)<\/head>/)[1]
  .replace(/<meta charset[^>]*>\s*/, "")
  .replace(/<meta name="viewport"[^>]*>\s*/, "");
fs.writeFileSync(path.join(out, "artifact.html"), head + body);
console.log(
  `labs/living-land/dist/index.html ${(html.length / 1024).toFixed(0)} KB`,
);
