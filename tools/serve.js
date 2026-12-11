/* A static server for dist/: node tools/serve.js [port] (builds first). */
"use strict";
const http = require("http");
const fs = require("fs");
const path = require("path");
require("./build.js");
const dist = path.join(__dirname, "..", "dist");
const TYPES = {
  ".html": "text/html",
  ".js": "text/javascript",
  ".css": "text/css",
  ".mp3": "audio/mpeg",
  ".webp": "image/webp",
  ".jpg": "image/jpeg",
  ".woff2": "font/woff2",
  ".md": "text/plain",
  ".txt": "text/plain",
};
const port = +process.argv[2] || 5180;
http
  .createServer((req, res) => {
    const u = decodeURIComponent(req.url.split("?")[0]);
    const f = path.join(dist, u === "/" ? "index.html" : u);
    if (!f.startsWith(dist) || !fs.existsSync(f)) {
      res.writeHead(404);
      return res.end();
    }
    res.writeHead(200, {
      "Content-Type": TYPES[path.extname(f)] || "application/octet-stream",
    });
    fs.createReadStream(f).pipe(res);
  })
  .listen(port, () => console.log(`http://localhost:${port}`));
