/* Makes tools/lab/world-data.js (the "My internet" map's world) from world-atlas (Natural Earth, public domain;
   world-atlas ISC). Run once: node tools/lab/make-world.cjs <world-atlas dir> <topojson-client dir> <iso.json>
   110m shapes keep it small; countries only in 50m (Singapore, Bahrain, Malta, island nations...) get a label point,
   so every country still has its name. Coordinates are kept to 0.1 degree, delta-encoded. */
const fs = require("fs"), path = require("path");
const [wa, tc, isoFile] = process.argv.slice(2);
const ISO = JSON.parse(fs.readFileSync(isoFile, "utf8"));   /* ISO 3166 numeric -> alpha-2 (Debian iso-codes) */
const cc = f => ISO.num[String(f.id).padStart(3, "0")] || ISO.names[f.properties.name] || "";
const topo = require(path.resolve(tc, "dist/topojson-client.js"));
const read = f => JSON.parse(fs.readFileSync(path.join(wa, f), "utf8"));
const t110 = read("countries-110m.json"), t50 = read("countries-50m.json");
const f110 = topo.feature(t110, t110.objects.countries).features, f50 = topo.feature(t50, t50.objects.countries).features;
const polys = g => g.type === "Polygon" ? [g.coordinates] : g.type === "MultiPolygon" ? g.coordinates : [];
function ringArea(r){ let a = 0; for (let i = 0, j = r.length - 1; i < r.length; j = i++) a += (r[j][0] + r[i][0]) * (r[j][1] - r[i][1]); return Math.abs(a / 2); }
function centroid(r){ let x = 0, y = 0, a = 0; for (let i = 0, j = r.length - 1; i < r.length; j = i++) { const f = r[j][0] * r[i][1] - r[i][0] * r[j][1]; a += f; x += (r[j][0] + r[i][0]) * f; y += (r[j][1] + r[i][1]) * f; } a *= 3; return a ? [x / a, y / a] : r[0]; }
function label(f){ let best = null, ba = -1, tot = 0; polys(f.geometry).forEach(p => { const a = ringArea(p[0]); tot += a; if (a > ba) { ba = a; best = p[0]; } }); return { at: best ? centroid(best) : [0, 0], area: tot }; }
const fix = { "United States of America": [-98.5, 39.5], "Canada": [-100, 58], "Norway": [9, 61.5], "France": [2.4, 46.6], "Russia": [97, 62], "Chile": [-71, -33], "Indonesia": [114, -1], "Malaysia": [102, 4.2], "Vietnam": [106, 14], "Croatia": [16, 45.3], "Greece": [22, 39.5], "Italy": [12.5, 43], "Japan": [138.5, 36.5], "Denmark": [9.3, 56], "Fiji": [178, -17.8], "Philippines": [122.5, 12], "Mozambique": [35.5, -17], "Israel": [34.9, 31.3] };
function enc(ring){ /* 0.1 degree ints, delta, as a compact string: numbers joined by , and rings by ; */
  let px = 0, py = 0; const out = [];
  ring.forEach(([x, y]) => { const qx = Math.round(x * 10), qy = Math.round(y * 10); if (out.length && qx === px && qy === py) return; out.push((qx - px) + "," + (qy - py)); px = qx; py = qy; });
  return out.length >= 3 ? out.join(" ") : null; }
const names = new Set(), C = [];
f110.forEach(f => { const n = f.properties.name; if (!n) return; names.add(n); const L = label(f), rings = [];
  polys(f.geometry).forEach(p => p.forEach(r => { const e = enc(r); if (e) rings.push(e); }));
  const at = fix[n] || L.at; C.push([n, Math.round(at[0] * 10) / 10, Math.round(at[1] * 10) / 10, Math.round(L.area), rings.join(";"), cc(f)]); });
f50.forEach(f => { const n = f.properties.name; if (!n || names.has(n)) return; names.add(n); const L = label(f); C.push([n, Math.round(L.at[0] * 10) / 10, Math.round(L.at[1] * 10) / 10, 0, "", cc(f)]); });
C.sort((a, b) => b[3] - a[3]);
const js = "/* World for the \"My internet\" map: Natural Earth (public domain) via world-atlas (ISC). Made by make-world.cjs - don't edit. [name, label lon, label lat, size, rings, ISO code] */\nconst WORLD = " + JSON.stringify(C) + ";\n";
fs.writeFileSync(path.join(__dirname, "world-data.js"), js);
console.log("countries:", C.length, "with shapes:", C.filter(c => c[4]).length, "bytes:", js.length);
