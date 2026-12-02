// knowledge/net-world.txt (the app's Outages map) from the Lab's world outline - run after make-world.cjs: node tools/world_txt.js
const fs = require("fs"), path = require("path");
const src = fs.readFileSync(path.join(__dirname, "lab", "world-data.js"), "utf8").replace("const WORLD", "global.WORLD");
eval(src);
const L = ["# Countries for the Outages map: ISO code, name, label lon, label lat, rings (tenths of a degree: first point, then steps; ; between rings). From tools/lab/world-data.js (Natural Earth, public domain) - made by tools/world_txt.js."];
for (const c of WORLD) L.push([c[5] || "", c[0], c[1], c[2], c[4]].join("\t"));
fs.writeFileSync(path.join(__dirname, "..", "knowledge", "net-world.txt"), L.join("\n") + "\n");
