/* The Wi-Fi room scanner (wifi-scanner.html, and Wi-Fi walk in the phone app): a home seen from above, the router's signal on its floor,
   and 400 places tried for it. A browser can't read signal bars, so it estimates from distance and walls, and corrects itself with small
   speed tests: one beside the router, one in each room. The example home is made up and says so. Nothing is sent except those tests. */
(function () {
  "use strict";
  var root = document.getElementById("wscan"); if (!root) return;
  var L = window.AdeeboMeterLocale, BW = 14, BD = 10, SPOTS = 400, KEY = "am-wifi-home", CF = "https://speed.cloudflare.com/__down?bytes=";
  function t(s) { return L ? L.t(s) : s; }
  function f(s, v) { return t(s).replace(/\{(\w+)\}/g, function (m, k) { return Object.prototype.hasOwnProperty.call(v, k) ? v[k] : m; }); }
  function $(id) { return document.getElementById(id); }
  var calm = window.matchMedia && matchMedia("(prefers-reduced-motion: reduce)");

  /* rooms: n name, k what stands in it, x y w d in metres */
  function R(n, k, x, y, w, d) { return { n: n, k: k, x: x, y: y, w: w, d: d }; }
  var PLANS = {
    small: function () { return { rooms: [R("Living room", "sofa", 1, 1, 4.5, 4), R("Bedroom", "bed", 5.5, 1, 3.5, 4), R("Kitchen", "desk", 1, 5, 3, 2.5), R("Bathroom", "bath", 4, 5, 2, 2.5), R("Hallway", "", 6, 5, 3, 2.5)], at: { x: 1.5, y: 1.5 } }; },
    flat: function () { return { rooms: [R("Living room", "sofa", 1, 1, 5, 5), R("Kitchen", "desk", 6, 1, 3.5, 3.5), R("Bedroom", "bed", 9.5, 1, 3.5, 5), R("Hallway", "", 6, 4.5, 3.5, 1.5), R("Office", "desk", 1, 6, 4, 3), R("Bathroom", "bath", 5, 6, 3, 3), R("Kids' room", "bed", 8, 6, 5, 3)], at: { x: 1.5, y: 1.5 } }; },
    studio: function () { return { rooms: [R("Living room", "sofa", 3, 2, 5.5, 4.5), R("Kitchen", "desk", 8.5, 2, 2.5, 2.5), R("Bathroom", "bath", 8.5, 4.5, 2.5, 2)], at: { x: 3.5, y: 2.5 } }; }
  };
  function fresh(plan, mine) { var p = PLANS[plan](); return { rooms: p.rooms, home: p.at, at: { x: p.at.x, y: p.at.y }, tests: Object.create(null), was: Object.create(null), mine: mine, best: false, tried: false }; }

  function num(v) { return typeof v === "number" && isFinite(v); }
  function load() {
    try {
      var o = JSON.parse(localStorage.getItem(KEY) || "null"); if (!o || !Array.isArray(o.rooms) || !o.rooms.length || o.rooms.length > 10) return null;
      var rooms = o.rooms.map(function (r) { if (!r || typeof r.n !== "string" || ![r.x, r.y, r.w, r.d].every(num) || r.w < 1 || r.d < 1 || r.x < 0 || r.y < 0 || r.x + r.w > BW || r.y + r.d > BD) throw 0; return R(r.n.slice(0, 24), String(r.k || "").slice(0, 8), r.x, r.y, r.w, r.d); });
      if (!o.home || !num(o.home.x) || !num(o.home.y)) return null;
      var keep = function (m) { var out = Object.create(null); if (m) for (var k in m) if (Object.prototype.hasOwnProperty.call(m, k) && m[k] && num(m[k].mbps)) out[k] = { mbps: m[k].mbps, ms: num(m[k].ms) ? m[k].ms : null }; return out; };
      return { rooms: rooms, home: { x: o.home.x, y: o.home.y }, at: { x: o.home.x, y: o.home.y }, tests: keep(o.tests), was: keep(o.was), mine: true, best: false, tried: false };
    } catch (e) { return null; }
  }
  function save() { if (!H.mine) return; try { localStorage.setItem(KEY, JSON.stringify({ rooms: H.rooms, home: H.home, tests: H.tests, was: H.was })); } catch (e) {} }

  var EX = fresh("flat", false), MY = load(), H = EX, edit = false, sel = 0, busy = "", err = "", sweep = null, segs = [], n0 = 2.8, wall = 5, note = "";

  /* ---- the estimate: distance and walls. Walls are half-metre pieces, so one shared by two rooms counts once */
  function build() {
    var seen = {}; segs = [];
    function add(v, x, y) { var k = v + "|" + x + "|" + y; if (!seen[k]) { seen[k] = 1; segs.push([v, x, y]); } }
    H.rooms.forEach(function (r) { var i; for (i = 0; i < r.w * 2; i++) { add(0, r.x + i / 2, r.y); add(0, r.x + i / 2, r.y + r.d); } for (i = 0; i < r.d * 2; i++) { add(1, r.x, r.y + i / 2); add(1, r.x + r.w, r.y + i / 2); } });
    fit();
  }
  function walls(ax, ay, bx, by) {
    var c = 0, i, s, p;
    for (i = 0; i < segs.length; i++) {
      s = segs[i];
      if (s[0]) { if ((ax - s[1]) * (bx - s[1]) < 0) { p = ay + (by - ay) * (s[1] - ax) / (bx - ax); if (p >= s[2] && p < s[2] + 0.5) c++; } }
      else if ((ay - s[2]) * (by - s[2]) < 0) { p = ax + (bx - ax) * (s[2] - ay) / (by - ay); if (p >= s[1] && p < s[1] + 0.5) c++; }
    }
    return c;
  }
  function loss(a, x, y, n, w) { var dx = a.x - x, dy = a.y - y, d = Math.max(1, Math.sqrt(dx * dx + dy * dy)); return -35 - 10 * n * Math.log(d) / Math.LN10 - w * walls(a.x + 0.003, a.y + 0.007, x, y); }
  function pct(db) { return Math.max(0, Math.min(100, Math.round(2 * (db + 100)))); }
  function lv(p) { return p >= 76 ? 0 : p > 60 ? 1 : 2; }
  var PTS = [[0.5, 0.5], [0.22, 0.22], [0.78, 0.22], [0.22, 0.78], [0.78, 0.78]];
  function roomDb(a, r, n, w) { var s = 0; PTS.forEach(function (p) { s += loss(a, r.x + r.w * p[0], r.y + r.d * p[1], n, w); }); return s / PTS.length; }
  function roomPct(a, r) { return pct(roomDb(a, r, n0, wall)); }
  function score(a) { var lo = 101, sum = 0, who = 0; H.rooms.forEach(function (r, i) { var p = roomPct(a, r); sum += p; if (p < lo) { lo = p; who = i; } }); return { lo: lo, who: who, v: lo + sum / H.rooms.length / 1000 }; }
  function inRoom(x, y) { for (var i = 0; i < H.rooms.length; i++) { var r = H.rooms[i]; if (x >= r.x && x <= r.x + r.w && y >= r.y && y <= r.y + r.d) return i; } return -1; }
  function same(a, b) { return Math.abs(a.x - b.x) < 0.13 && Math.abs(a.y - b.y) < 0.13; }

  /* the tests bend the estimate towards this home: how much of the router-side speed a room keeps says how much the walls take */
  function keepOf(db) { return Math.max(0.04, Math.min(1, (db + 85) / 25)); }
  function fit() {
    n0 = 2.8; wall = 5; var b = H.tests["@"], got = [];
    if (b && b.mbps > 0) H.rooms.forEach(function (r) { var m = H.tests[r.n]; if (m) got.push([r, Math.min(1, m.mbps / b.mbps)]); });
    if (!got.length) return;
    var top = 1e9, w, n;
    for (w = 1; w <= 14; w += 0.5) for (n = 2.2; n < 3.7; n += 0.2) {
      var e = (w - 5) * (w - 5) * 0.002 + (n - 2.8) * (n - 2.8) * 0.05;
      got.forEach(function (g) { var k = keepOf(roomDb(H.home, g[0], n, w)), q = g[1]; if (q < 0.85 || k < q) e += (k - q) * (k - q); });
      if (e < top) { top = e; wall = w; n0 = n; }
    }
  }
  function measured(r) { return H.mine && same(H.at, H.home) ? H.tests[r.n] || null : null; }
  function level(r) { var m = measured(r), b = H.tests["@"]; if (m && b && b.mbps > 0) { var q = m.mbps / b.mbps; return q >= 0.7 ? 0 : q >= 0.35 ? 1 : 2; } return lv(roomPct(H.at, r)); }

  /* ---- the drawing */
  var cv = $("ws-c"), g = cv.getContext("2d"), W = 0, HH = 0, u = 20, ox = 0, oy = 0, col = {}, WORD = ["Strong", "OK", "Weak"];
  function colours() { var s = getComputedStyle(document.documentElement), c = function (n) { return s.getPropertyValue(n).trim(); }; col = { ink: c("--ink"), sub: c("--sub"), line: c("--line"), card: c("--card"), soft: c("--soft"), blue: c("--blue"), face: c("--face"), lv: [c("--ok"), c("--warn"), c("--bad")] }; col.floor = col.lv.map(function (k) { return mix(col.card, k, 0.42); }); col.top = mix(col.card, col.ink, 0.3); col.side = mix(col.card, col.ink, 0.17); }
  function mix(a, b, k) { var h = /^#([0-9a-f]{6})$/i, x = h.exec(a), y = h.exec(b); if (!x || !y) return b || a; var p = parseInt(x[1], 16), q = parseInt(y[1], 16); return "rgb(" + [16, 8, 0].map(function (s) { var m = p >> s & 255, n = q >> s & 255; return Math.round(m + (n - m) * k); }).join(",") + ")"; }
  function size() {
    var w = Math.round(cv.parentNode.clientWidth), x0 = 99, y0 = 99, x1 = 0, y1 = 0; if (!w) return;
    H.rooms.forEach(function (r) { x0 = Math.min(x0, r.x); y0 = Math.min(y0, r.y); x1 = Math.max(x1, r.x + r.w); y1 = Math.max(y1, r.y + r.d); });
    var h = edit ? Math.round(w * BD / BW) : Math.round(Math.min(460, Math.max(230, w * (w < 500 ? 0.8 : 0.62)))), r = Math.min(2, window.devicePixelRatio || 1);
    if (edit) { u = w / BW; ox = 0; oy = 0; }
    else { u = Math.min((w - 16) / ((x1 - x0 + y1 - y0) * 0.866), (h - 62) / ((x1 - x0 + y1 - y0) * 0.5 + 1)); ox = w / 2 - ((x0 + x1) - (y0 + y1)) / 2 * u * 0.866; oy = 52 + (h - 62 - ((x1 - x0 + y1 - y0) * 0.5) * u) / 2 - (x0 + y0) * 0.5 * u; }
    if (cv.width !== Math.round(w * r) || cv.height !== Math.round(h * r)) { cv.width = Math.round(w * r); cv.height = Math.round(h * r); cv.style.height = h + "px"; }
    W = w; HH = h; g.setTransform(r, 0, 0, r, 0, 0);
  }
  function P(x, y, z) { return edit ? [x * u, y * u] : [ox + (x - y) * u * 0.866, oy + (x + y) * u * 0.5 - (z || 0) * u]; }
  function back(px, py) { if (edit) return { x: px / u, y: py / u }; var a = (px - ox) / (u * 0.866), b = (py - oy) / (u * 0.5); return { x: (a + b) / 2, y: (b - a) / 2 }; }
  function poly(p, fill, a, stroke) { g.beginPath(); p.forEach(function (q, i) { if (i) g.lineTo(q[0], q[1]); else g.moveTo(q[0], q[1]); }); g.closePath(); if (fill) { g.globalAlpha = a; g.fillStyle = fill; g.fill(); } if (stroke) { g.globalAlpha = 1; g.strokeStyle = stroke; g.stroke(); } g.globalAlpha = 1; }
  function box(b) {
    var x = b[0], y = b[1], X = x + b[2], Y = y + b[3], z = b[4]; g.lineWidth = 1;
    poly([P(x, Y), P(X, Y), P(X, Y, z), P(x, Y, z)], col.side, 1, col.card); poly([P(X, y), P(X, Y), P(X, Y, z), P(X, y, z)], col.side, 1, col.card); poly([P(x, y, z), P(X, y, z), P(X, Y, z), P(x, Y, z)], col.top, 1, col.card);
  }
  function things(r) {
    if (r.w < 2 || r.d < 2) return [];
    if (r.k === "bed") return [[r.x + r.w - 2.2, r.y + 0.3, 1.9, 1.4, 0.4], [r.x + r.w - 0.75, r.y + 0.4, 0.4, 1.2, 0.55]];
    if (r.k === "sofa") return [[r.x + 0.3, r.y + r.d / 2 - 0.9, 0.8, 1.8, 0.4], [r.x + 0.25, r.y + r.d / 2 - 0.9, 0.25, 1.8, 0.8], [r.x + 1.7, r.y + r.d / 2 - 0.4, 0.6, 0.8, 0.3]];
    if (r.k === "desk") return [[r.x + 0.25, r.y + 0.25, Math.min(2.2, r.w - 0.6), 0.6, 0.75]];
    if (r.k === "bath") return [[r.x + 0.25, r.y + 0.3, 0.75, Math.min(1.6, r.d - 0.6), 0.45]];
    return [];
  }
  function pill(x, y, a, b, c) {
    g.textBaseline = "middle"; g.font = "600 13px Barlow, 'Segoe UI', sans-serif"; var w1 = a ? g.measureText(a).width : 0; g.font = "700 13px Barlow, 'Segoe UI', sans-serif"; var w2 = b ? g.measureText(b).width : 0, w = w1 + w2 + (a && b ? 6 : 0) + 16;
    x = Math.max(w / 2 + 2, Math.min(W - w / 2 - 2, x)); y = Math.max(13, Math.min(HH - 13, y));
    g.globalAlpha = 0.92; g.fillStyle = col.card; g.beginPath(); if (g.roundRect) g.roundRect(x - w / 2, y - 12, w, 24, 12); else g.rect(x - w / 2, y - 12, w, 24); g.fill(); g.globalAlpha = 1; g.strokeStyle = c || col.line; g.lineWidth = 1; g.stroke();
    var rtl = document.documentElement.dir === "rtl", l = x - w / 2 + 8; g.textAlign = "left"; g.fillStyle = col.ink; g.font = "600 13px Barlow, 'Segoe UI', sans-serif"; if (a) g.fillText(a, rtl && b ? l + w2 + 6 : l, y + 1);
    if (b) { g.fillStyle = c || col.ink; g.font = "700 13px Barlow, 'Segoe UI', sans-serif"; g.fillText(b, rtl || !a ? l : l + w1 + 6, y + 1); }
  }
  function draw(now) {
    if (!W) return; g.clearRect(0, 0, W, HH); if (edit) { plan(); return; }
    var a = sweep ? sweep.at : H.at, i, all = []; g.lineWidth = 1;
    H.rooms.forEach(function (r) {
      var x, y, runs = [];
      for (x = 0; x < r.w * 2; x++) { var last = -1, from = 0; for (y = 0; y <= r.d * 2; y++) { var k = y < r.d * 2 ? lv(pct(loss(a, r.x + x / 2 + 0.25, r.y + y / 2 + 0.25, n0, wall))) : -2; if (k !== last) { if (last >= 0) runs.push([x / 2, from / 2, y / 2, last]); last = k; from = y; } } }
      runs.forEach(function (q) { poly([P(r.x + q[0], r.y + q[1]), P(r.x + q[0] + 0.52, r.y + q[1]), P(r.x + q[0] + 0.52, r.y + q[2]), P(r.x + q[0], r.y + q[2])], col.floor[q[3]], 1); });
      things(r).forEach(function (b) { all.push([b[0] + b[1] + (b[2] + b[3]) / 2, 0, b]); });
      [[r.x, r.y, r.x + r.w, r.y], [r.x, r.y, r.x, r.y + r.d], [r.x + r.w, r.y, r.x + r.w, r.y + r.d], [r.x, r.y + r.d, r.x + r.w, r.y + r.d]].forEach(function (s) { all.push([(s[0] + s[1] + s[2] + s[3]) / 2, 1, s]); });
    });
    all.sort(function (p, q) { return p[0] - q[0]; });
    if (sweep) { var c = P(a.x, a.y); for (i = 0; i < 3; i++) { var z = (Math.max(0, now - sweep.t0) / 1500 + i / 3) % 1, rr = z * u * 5; g.globalAlpha = (1 - z) * 0.8; g.strokeStyle = col.blue; g.lineWidth = 2; g.beginPath(); g.ellipse(c[0], c[1], rr, rr * 0.55, 0, 0, 7); g.stroke(); } g.globalAlpha = 1; }
    all.forEach(function (q) { if (q[1] === 0) box(q[2]); else { g.lineWidth = 1; poly([P(q[2][0], q[2][1]), P(q[2][2], q[2][3]), P(q[2][2], q[2][3], 0.7), P(q[2][0], q[2][1], 0.7)], col.card, 0.35, col.sub); } });
    if (sweep) for (i = 0; i < sweep.i; i++) { var d = sweep.pts[i], s = P(d.x, d.y); g.fillStyle = col.blue; g.globalAlpha = 0.85; g.beginPath(); g.arc(s[0], s[1], 1.8, 0, 7); g.fill(); g.globalAlpha = 1; }
    if (!sweep && !same(H.at, H.home)) { var h = P(H.home.x, H.home.y); g.setLineDash([3, 3]); g.strokeStyle = col.ink; g.lineWidth = 1.5; g.beginPath(); g.ellipse(h[0], h[1], 11, 6, 0, 0, 7); g.stroke(); g.setLineDash([]); }
    H.rooms.forEach(function (r) {
      var q = P(r.x + r.w / 2, r.y + r.d / 2), m = sweep ? null : measured(r), p = roomPct(a, r), k = sweep ? lv(p) : level(r), name = t(r.n); g.font = "600 13px Barlow, 'Segoe UI', sans-serif";
      var wide = (r.w + r.d) * u * 0.866 - 6 > g.measureText(name).width + 60; pill(q[0], q[1], wide ? name : "", m ? mb(m.mbps) : p + "%", col.lv[k]);
    });
    router(a);
  }
  function router(a) {
    var c = P(a.x, a.y), y = c[1] - 30, i; g.strokeStyle = col.ink; g.lineWidth = 2; g.beginPath(); g.moveTo(c[0], c[1]); g.lineTo(c[0], y); g.stroke();
    g.fillStyle = col.face; g.beginPath(); g.arc(c[0], y, 16, 0, 7); g.fill(); g.strokeStyle = "#fff"; g.lineWidth = 2; g.stroke(); g.lineCap = "round";
    for (i = 0; i < 2; i++) { g.beginPath(); g.arc(c[0], y + 6, 6 + i * 5, Math.PI * 1.25, Math.PI * 1.75); g.stroke(); } g.fillStyle = "#fff"; g.beginPath(); g.arc(c[0], y + 6, 2, 0, 7); g.fill(); g.lineCap = "butt";
  }
  function plan() {
    var i; g.strokeStyle = col.line; g.lineWidth = 1; g.beginPath(); for (i = 0; i <= BW; i++) { g.moveTo(i * u, 0); g.lineTo(i * u, HH); } for (i = 0; i <= BD; i++) { g.moveTo(0, i * u); g.lineTo(W, i * u); } g.stroke();
    H.rooms.forEach(function (r, k) { var on = k === sel; g.globalAlpha = on ? 1 : 0.9; g.fillStyle = on ? col.soft : col.card; g.fillRect(r.x * u, r.y * u, r.w * u, r.d * u); g.globalAlpha = 1; g.strokeStyle = on ? col.blue : col.sub; g.lineWidth = on ? 3 : 1.5; g.strokeRect(r.x * u, r.y * u, r.w * u, r.d * u); });
    H.rooms.forEach(function (r) { g.save(); g.beginPath(); g.rect(r.x * u, r.y * u, r.w * u, r.d * u); g.clip(); g.fillStyle = col.ink; g.textAlign = "center"; g.textBaseline = "middle"; g.font = "600 13px Barlow, 'Segoe UI', sans-serif"; var fw = g.measureText(t(r.n)).width, fs = Math.max(10, Math.min(13, 13 * (r.w * u - 6) / fw)); g.font = "600 " + fs + "px Barlow, 'Segoe UI', sans-serif"; g.fillText(t(r.n), (r.x + r.w / 2) * u, (r.y + r.d / 2) * u); g.restore(); });
    var s = H.rooms[sel]; if (s) [[s.x, s.y], [s.x + s.w, s.y], [s.x, s.y + s.d], [s.x + s.w, s.y + s.d]].forEach(function (q) { g.fillStyle = col.blue; g.strokeStyle = col.card; g.lineWidth = 2; g.beginPath(); g.arc(q[0] * u, q[1] * u, 8, 0, 7); g.fill(); g.stroke(); });
  }
  function mb(v) { return (v >= 10 ? Math.round(v) : v.toFixed(1)) + " Mbps"; }

  /* ---- the gauge and the words */
  (function () { var s = "", i, k; for (k = 0; k < 2; k++) for (i = 0; i <= 50; i++) { var an = (135 + i * 5.4) * Math.PI / 180, r = 92 - k * 9; s += '<circle data-i="' + i + '" cx="' + (100 + r * Math.cos(an)).toFixed(1) + '" cy="' + (100 + r * Math.sin(an)).toFixed(1) + '" r="' + (k ? 1.7 : 2.6) + '"/>'; } $("ws-dots").innerHTML = s; })();
  var dots = [].slice.call($("ws-dots").children), shown = -1;
  function gauge(p, k) { var key = p + "|" + k; if (key === shown) return; shown = key; var on = Math.round(p / 2); dots.forEach(function (d) { d.setAttribute("class", +d.getAttribute("data-i") <= on && p > 0 ? "on" : ""); }); $("ws-gauge").setAttribute("data-lv", k); $("ws-num").textContent = p; }
  function put(id, s) { var e = $(id); if (e.textContent !== s) e.textContent = s; }
  function weakN(a) { var c = 0; H.rooms.forEach(function (r) { if ((a ? lv(roomPct(a, r)) : level(r)) === 2) c++; }); return c; }
  function weakSay(c) { return c === 0 ? t("No weak rooms") : c === 1 ? t("1 weak room") : f("{n} weak rooms", { n: c }); }
  function where(a) { var i = inRoom(a.x, a.y); return i < 0 ? "" : t(H.rooms[i].n); }
  function words() {
    var a = sweep ? sweep.at : H.at, s = score(a), step = sweep ? 1 : H.best ? 2 : same(H.at, H.home) ? 0 : -1; gauge(s.lo, lv(s.lo));
    put("ws-top", sweep ? f("Spot {n} of {all}", { n: sweep.i, all: SPOTS }) : H.best ? t("Best spot found") : same(H.at, H.home) ? t("Where it is now") : t("Your spot"));
    put("ws-worst", f("Weakest: {room}", { room: t(H.rooms[s.who].n) })); put("ws-weak", weakSay(sweep ? weakN(a) : weakN()));
    [].forEach.call($("ws-steps").children, function (e, i) { if (i === step) e.setAttribute("aria-current", "step"); else e.removeAttribute("aria-current"); });
    var h = score(H.home); put("ws-l1", f("Now, in {room}: weakest room {n}%", { room: where(H.home), n: h.lo })); put("ws-l2", H.tried ? f("Tried {all} spots", { all: SPOTS }) : ""); put("ws-l3", H.best ? f("Best, in {room}: weakest room {n}%", { room: where(H.at), n: s.lo }) : "");
    $("ws-l2").hidden = !H.tried; $("ws-l3").hidden = !H.best;
  }
  function advice() {
    if (err) return t(err); if (note) return t(note);
    if (edit) return t("Drag a room to move it. Drag a blue corner to resize it.");
    if (sweep) return t("Looking for the spot where the weakest room gets the most signal.");
    var b = H.tests["@"], tested = H.rooms.filter(function (r) { return H.tests[r.n]; }), at = same(H.at, H.home);
    if (H.best) {
      if (score(H.at).lo <= score(H.home).lo + 2) return t("Your router is already in about the best spot.");
      return weakN() ? t("Better, but one router can't reach every room. A mesh point in a weak room would.") : t("Put it up high and in the open. If the cable doesn't reach, drag the router and compare.");
    }
    if (!H.mine) return t("An example home. Drag the router and watch the floor change.");
    if (!at) return t("If the router stands here now, press \"My router is here\".");
    if (!b) return t("Drag the router to where yours stands. Then stand beside it and test.");
    if (!tested.length) return t("Now walk to each room and test there.");
    if (tested.length > 1 && tested.every(function (r) { return H.tests[r.n].mbps >= b.mbps * 0.8; })) return t("Every room keeps the speed you get beside the router. If it still feels slow, look at your internet plan.");
    return tested.length < H.rooms.length ? t("Good. Test the other rooms too, or look for the best spot now.") : t("All rooms tested. Now find the best spot.");
  }
  function el(tag, cls, text) { var e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }
  function rowOf(name, key, k, says, was) {
    var r = el("li"), d = el("span", "ws-dot l" + k), x = el("div"), b = el("b", "", name), s = el("span", "", says); d.setAttribute("aria-hidden", "true"); x.appendChild(b); x.appendChild(s); if (was) x.appendChild(el("span", "", was)); r.appendChild(d); r.appendChild(x);
    if (H.mine) { var bt = el("button", "ws-b", busy === key ? t("Testing...") : H.tests[key] ? t("Test again") : t("Test here")); bt.type = "button"; bt.setAttribute("data-test", key); bt.setAttribute("aria-label", (H.tests[key] ? t("Test again") : t("Test here")) + ": " + name); if (busy || !same(H.at, H.home) || sweep) bt.disabled = true; r.appendChild(bt); }
    return r;
  }
  function list() {
    var ul = $("ws-rooms"), now = document.activeElement && document.activeElement.getAttribute("data-test"); ul.textContent = "";
    function got(m) { return mb(m.mbps) + (m.ms != null ? " · " + m.ms + " ms" : ""); }
    if (H.mine) ul.appendChild(rowOf(t("Beside the router"), "@", H.tests["@"] ? 0 : 3, H.tests["@"] ? got(H.tests["@"]) : t("Test here first"), H.was["@"] && H.tests["@"] ? f("was {v}", { v: got(H.was["@"]) }) : ""));
    H.rooms.forEach(function (r) { var m = measured(r), k = level(r); ul.appendChild(rowOf(t(r.n), r.n, k, t(WORD[k]) + " · " + (m ? got(m) : f("about {n}%", { n: roomPct(H.at, r) })), H.was[r.n] ? f("was {v}", { v: got(H.was[r.n]) }) : "")); });
    if (now) { var b = ul.querySelector('[data-test="' + (window.CSS && CSS.escape ? CSS.escape(now) : now) + '"]'); if (b) b.focus(); }
  }
  function show() {
    root.classList.toggle("editing", edit); root.classList.toggle("mine", H.mine); size(); draw(performance.now()); if (!edit) words();
    put("ws-say", advice()); $("ws-say").classList.toggle("bad", !!err);
    $("ws-ex").setAttribute("aria-pressed", H.mine ? "false" : "true"); $("ws-my").setAttribute("aria-pressed", H.mine ? "true" : "false");
    $("ws-go").disabled = !!sweep || !!busy; $("ws-back").hidden = same(H.at, H.home) || !!sweep; $("ws-here").hidden = !H.mine || same(H.at, H.home) || !!sweep; $("ws-edit").hidden = !H.mine || edit || !!sweep;
    if (edit) { camera(); var r = H.rooms[sel]; $("ws-ed").hidden = false; if (document.activeElement !== $("ws-name")) $("ws-name").value = r ? t(r.n) : ""; put("ws-w", r ? r.w.toFixed(1) + " m" : ""); put("ws-d", r ? r.d.toFixed(1) + " m" : ""); $("ws-del").disabled = H.rooms.length < 2; $("ws-add").disabled = H.rooms.length > 9; } else { $("ws-ed").hidden = true; list(); }
    cv.setAttribute("aria-label", edit ? t("Your rooms from above. Arrow keys move the chosen room.") : f("Home map. Router in {room}. Arrow keys move it.", { room: where(H.at) }) + " " + $("ws-weak").textContent);
  }

  /* ---- 400 spots, spread evenly over the rooms (Halton), tried one after another while the best one so far is shown */
  function halton(i, b) { var r = 0, k = 1 / b; while (i > 0) { r += k * (i % b); i = Math.floor(i / b); k /= b; } return r; }
  function find() {
    if (sweep || busy) return; var pts = [], i = 1, top = { v: -1 }, best = null; note = err = "";
    while (pts.length < SPOTS && i < 60000) { var x = halton(i, 2) * BW, y = halton(i, 3) * BD; i++; var r = H.rooms[inRoom(x, y)]; if (r && x > r.x + 0.3 && x < r.x + r.w - 0.3 && y > r.y + 0.3 && y < r.y + r.d - 0.3) pts.push({ x: x, y: y }); }
    var who = H, tr = function (p) { var s = score(p); if (s.v > top.v) { top = s; best = p; } }; tr(who.home);
    function end() { sweep = null; who.at = { x: best.x, y: best.y }; who.best = who.tried = true; if (who === H) show(); }
    if (calm && calm.matches) { pts.forEach(tr); end(); return; }
    var me = sweep = { pts: pts, i: 0, at: best, t0: performance.now() }; show();
    requestAnimationFrame(function go(now) {
      if (sweep !== me) return; var to = Math.min(pts.length, Math.floor(Math.max(0, now - me.t0) / 3600 * pts.length)); while (me.i < to) tr(pts[me.i++]); me.at = best; draw(now); words(); if (me.i >= pts.length) end(); else requestAnimationFrame(go);
    });
  }
  function halt() { sweep = null; }

  /* ---- a room's test: a few small answers for the delay, then one download that takes about a second (12 MB at most) */
  function get(n, ms) {
    var c = window.AbortController ? new AbortController() : null, tm = setTimeout(function () { if (c) c.abort(); }, ms), t0 = performance.now();
    return fetch(CF + n + "&r=" + Math.random(), { cache: "no-store", signal: c ? c.signal : undefined }).then(function (r) { if (!r.ok) throw 0; return r.arrayBuffer(); }).then(function (b) { clearTimeout(tm); if (b.byteLength < n * 0.9) throw 0; return performance.now() - t0; }, function (e) { clearTimeout(tm); throw e; });
  }
  async function test(key) {
    if (busy || sweep) return; var c = navigator.connection, who = H; err = note = "";
    if (c && c.type === "cellular") { err = "You're on mobile data. Turn on Wi-Fi first."; show(); return; }
    if (navigator.onLine === false) { err = "No internet right now. Try again closer to the router."; show(); return; }
    busy = key; show();
    try {
      var d = [], i; for (i = 0; i < 6; i++) { var m = await get(0, 5000); if (i) d.push(m); }
      d.sort(function (a, b) { return a - b; }); var ms = d[2], one = await get(1e6, 20000), v = 8 / Math.max(1, one - ms) * 1000, big = Math.round(Math.min(11e6, v * 1e6 / 8));
      if (big > 1.5e6) { var two = await get(big, 25000); v = big * 8 / 1e6 / Math.max(1, two - ms) * 1000; }
      who.tests[key] = { mbps: Math.round(v * 10) / 10, ms: Math.round(ms) }; who.best = false;
    } catch (e) { err = "The test didn't finish. Stay in the room and try again."; }
    busy = ""; if (who === H) { build(); save(); show(); }
  }

  /* ---- drawing your own home */
  function free(r, but) { return r.x >= 0 && r.y >= 0 && r.w >= 1.5 && r.d >= 1.5 && r.x + r.w <= BW && r.y + r.d <= BD && H.rooms.every(function (q, i) { return i === but || r.x >= q.x + q.w || q.x >= r.x + r.w || r.y >= q.y + q.d || q.y >= r.y + r.d; }); }
  function half(v) { return Math.round(v * 2) / 2; }
  function move(x, y, w, d) { var r = H.rooms[sel], n = { x: half(x), y: half(y), w: half(w), d: half(d) }; if (!r || !free(n, sel)) return false; if (n.x === r.x && n.y === r.y && n.w === r.w && n.d === r.d) return true; r.x = n.x; r.y = n.y; r.w = n.w; r.d = n.d; changed(); return true; }
  function changed() { H.best = H.tried = false; note = err = ""; show(); }
  function add() {
    var x, y, s, ways = [[3, 3], [2, 2], [1.5, 1.5]], best = null, i = 1, name;
    for (var k = 0; k < ways.length && !best; k++) for (y = 0; y <= BD - ways[k][1]; y += 0.5) for (x = 0; x <= BW - ways[k][0]; x += 0.5) { var r = { x: x, y: y, w: ways[k][0], d: ways[k][1] }; if (!free(r, -1)) continue; s = 0; H.rooms.forEach(function (q) { var ax = Math.min(x + r.w, q.x + q.w) - Math.max(x, q.x), ay = Math.min(y + r.d, q.y + q.d) - Math.max(y, q.y); if ((ax === 0 && ay > 0) || (ay === 0 && ax > 0)) s += ax + ay; }); if (!best || s > best[0]) best = [s, r]; }
    if (!best) { note = "No space left for another room."; show(); return; }
    do { name = f("Room {n}", { n: H.rooms.length + i++ }); } while (H.rooms.some(function (q) { return t(q.n) === name; }));
    H.rooms.push(R(name, "", best[1].x, best[1].y, best[1].w, best[1].d)); sel = H.rooms.length - 1; changed();
  }
  function rename(v) {
    var r = H.rooms[sel]; v = v.trim().slice(0, 24); if (!r || !v || v === t(r.n) || v === "@" || v === "__proto__") return; if (H.rooms.some(function (q) { return q !== r && t(q.n).toLowerCase() === v.toLowerCase(); })) { note = "Two rooms can't have the same name."; show(); return; }
    [H.tests, H.was].forEach(function (m) { if (m[r.n]) { m[v] = m[r.n]; delete m[r.n]; } }); r.n = v; note = ""; show();
  }
  /* the camera (wifi-ar.js), only where the browser has augmented reality: fetched when the drawing opens, ready before the tap */
  var ar = 0;
  function camera() {
    if (ar || !navigator.xr || !navigator.xr.isSessionSupported) return; ar = 1;
    navigator.xr.isSessionSupported("immersive-ar").then(function (yes) { if (!yes) return; var s = document.createElement("script"); s.src = "/wifi-ar.js"; s.onload = function () { $("ws-cam").hidden = !window.AmWifiAr; }; s.onerror = function () { ar = 0; }; document.head.appendChild(s); }, function () {});
  }
  function sized(w, d) {   /* the measured size goes to the nearest place it fits */
    var r = H.rooms[sel], best = null, x, y; w = Math.max(1.5, Math.min(BW, half(w))); d = Math.max(1.5, Math.min(BD, half(d)));
    for (y = 0; y <= BD - d; y += 0.5) for (x = 0; x <= BW - w; x += 0.5) if (free({ x: x, y: y, w: w, d: d }, sel)) { var k = Math.abs(x - r.x) + Math.abs(y - r.y); if (!best || k < best[0]) best = [k, x, y]; }
    if (!best) { note = "That size doesn't fit here. Make some space and try again."; show(); return; }
    r.x = best[1]; r.y = best[2]; r.w = w; r.d = d; changed(); note = "Measured. Drag the room to its place."; show();
  }
  function done() { rename($("ws-name").value); edit = false; note = err = ""; if (inRoom(H.home.x, H.home.y) < 0) { var r = H.rooms[0]; H.home = { x: r.x + 0.5, y: r.y + 0.5 }; H.tests = Object.create(null); H.was = Object.create(null); } H.at = { x: H.home.x, y: H.home.y }; build(); save(); show(); }

  /* ---- hands: mouse, finger, pen, keys */
  var hold = null;
  function pos(e) { var b = cv.getBoundingClientRect(); return { x: (e.clientX - b.left) * W / b.width, y: (e.clientY - b.top) * W / b.width }; }
  function hit(p) {
    if (sweep || busy) return null;
    if (!edit) { var c = P(H.at.x, H.at.y); return Math.abs(p.x - c[0]) < 28 && p.y > c[1] - 58 && p.y < c[1] + 14 ? { kind: "router", dx: p.x - c[0], dy: p.y - c[1] } : null; }
    var s = H.rooms[sel], q = back(p.x, p.y), i; if (s) for (i = 0; i < 4; i++) { var X = i % 2 ? s.x + s.w : s.x, Y = i > 1 ? s.y + s.d : s.y; if (Math.abs(X * u - p.x) < 20 && Math.abs(Y * u - p.y) < 20) return { kind: "corner", fx: i % 2 ? s.x : s.x + s.w, fy: i > 1 ? s.y : s.y + s.d, rx: i % 2, ry: i > 1 }; }
    i = inRoom(q.x, q.y); return i < 0 ? null : { kind: "room", i: i, dx: q.x - H.rooms[i].x, dy: q.y - H.rooms[i].y };
  }
  function place(x, y) { var i = inRoom(x, y); if (i < 0) return false; H.at = { x: x, y: y }; H.best = false; note = err = ""; return true; }
  var due = 0; function soon() { if (!due) due = requestAnimationFrame(function () { due = 0; show(); }); }
  cv.addEventListener("touchstart", function (e) { if (e.touches.length === 1 && hit(pos(e.touches[0]))) e.preventDefault(); }, { passive: false });   /* a finger on the router or a room drags it; anywhere else still scrolls the page */
  cv.addEventListener("pointerdown", function (e) { if (e.button) return; var p = pos(e); hold = hit(p); if (!hold) return; if (hold.kind === "room" && hold.i !== sel) { rename($("ws-name").value); $("ws-name").blur(); sel = hold.i; show(); } try { cv.setPointerCapture(e.pointerId); } catch (x) {} });
  cv.addEventListener("pointermove", function (e) {
    var p = pos(e); if (!hold) { if (e.pointerType === "mouse") cv.style.cursor = hit(p) ? "grab" : ""; return; } cv.style.cursor = "grabbing";
    if (hold.kind === "router") { var q = back(p.x - hold.dx, p.y - hold.dy); if (place(q.x, q.y)) soon(); return; }
    var b = back(p.x, p.y), s = H.rooms[sel]; if (hold.kind === "room") { if (!move(b.x - hold.dx, b.y - hold.dy, s.w, s.d)) { if (!move(b.x - hold.dx, s.y, s.w, s.d)) move(s.x, b.y - hold.dy, s.w, s.d); } }
    else { var x = half(b.x), y = half(b.y), w = hold.rx ? x - hold.fx : hold.fx - x, d = hold.ry ? y - hold.fy : hold.fy - y; w = Math.max(1.5, w); d = Math.max(1.5, d); move(hold.rx ? hold.fx : hold.fx - w, hold.ry ? hold.fy : hold.fy - d, w, d); }
  });
  function drop() { if (!hold) return; hold = null; cv.style.cursor = ""; if (!edit && H.mine && !H.tests["@"] && !Object.keys(H.was).length) { H.home = { x: H.at.x, y: H.at.y }; save(); } show(); }   /* before the first test, dragging says where the router stands */
  cv.addEventListener("pointerup", drop); cv.addEventListener("pointercancel", drop);
  cv.addEventListener("keydown", function (e) {
    var k = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[e.key]; if (!k || sweep || busy) return; e.preventDefault();
    if (edit) { var r = H.rooms[sel]; if (r) move(r.x + k[0] / 2, r.y + k[1] / 2, r.w, r.d); return; }
    if (place(H.at.x + k[0] / 2, H.at.y + k[1] / 2)) { if (H.mine && !H.tests["@"] && !Object.keys(H.was).length) { H.home = { x: H.at.x, y: H.at.y }; save(); } show(); }
  });
  function on(id, fn) { $(id).addEventListener("click", fn); }
  on("ws-go", find);
  on("ws-back", function () { H.at = { x: H.home.x, y: H.home.y }; H.best = false; note = err = ""; show(); });
  on("ws-here", function () { if (busy) return; if (H.tests["@"]) H.was = H.tests; H.tests = Object.create(null); H.home = { x: H.at.x, y: H.at.y }; H.best = H.tried = false; err = ""; note = "Now test beside the router, then in each room, to see before and after."; save(); show(); note = ""; });
  on("ws-ex", function () { if (busy || !H.mine) return; if (edit) done(); halt(); H = EX; build(); show(); });
  on("ws-my", function () { if (busy || H.mine) return; halt(); note = err = ""; if (MY) H = MY; else { H = MY = fresh("small", true); edit = true; sel = 0; } build(); show(); });
  on("ws-edit", function () { if (busy) return; edit = true; sel = 0; note = err = ""; H.at = { x: H.home.x, y: H.home.y }; H.best = false; show(); });
  on("ws-ar", function () { if (window.AmWifiAr) window.AmWifiAr(t, function (w, d) { if (w) sized(w, d); else { err = d; show(); } }); });
  on("ws-done", done); on("ws-add", add);
  on("ws-del", function () { if (H.rooms.length < 2) return; var r = H.rooms.splice(sel, 1)[0]; delete H.tests[r.n]; delete H.was[r.n]; sel = 0; $("ws-name").blur(); changed(); });
  [["ws-w-", "w", -1], ["ws-w+", "w", 1], ["ws-d-", "d", -1], ["ws-d+", "d", 1]].forEach(function (b) { on(b[0], function () { var r = H.rooms[sel], w = r.w + (b[1] === "w" ? b[2] / 2 : 0), d = r.d + (b[1] === "d" ? b[2] / 2 : 0); if (w < 1.5 || d < 1.5) return; if (!move(r.x, r.y, w, d) && !move(b[1] === "w" ? r.x - 0.5 : r.x, b[1] === "d" ? r.y - 0.5 : r.y, w, d)) { note = "Something is in the way. Move the next room first."; show(); note = ""; } }); });
  $("ws-name").addEventListener("change", function () { rename(this.value); });
  $("ws-plans").addEventListener("click", function (e) { var k = e.target.getAttribute && e.target.getAttribute("data-plan"); if (!k || !PLANS[k]) return; var own = Object.keys(H.tests).length; if (own && !confirm(t("Start again with this layout? Your rooms and tests are replaced."))) return; H = MY = fresh(k, true); sel = 0; $("ws-name").blur(); build(); changed(); });
  $("ws-rooms").addEventListener("click", function (e) { var k = e.target.getAttribute && e.target.getAttribute("data-test"); if (k) test(k); });

  if (window.ResizeObserver) new ResizeObserver(function () { if (Math.round(cv.parentNode.clientWidth) !== W) soon(); }).observe(cv.parentNode); else addEventListener("resize", soon);
  new MutationObserver(function () { colours(); soon(); }).observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme", "class"] });
  if (document.fonts && document.fonts.ready) document.fonts.ready.then(soon);
  document.addEventListener("adeebometerlanguagechange", soon);
  colours(); build(); if (/[?&#]mine\b/.test(location.search + location.hash)) $("ws-my").click(); else show();
})();
