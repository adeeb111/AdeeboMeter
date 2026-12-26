/* "My internet" (1.1.8, plan section L): the world map view of the Network Lab. The app traces, places and looks up;
   this only draws what it was handed (AM_VIEWS.world) - the page never fetches anything (connect-src 'none').
   One canvas, redrawn only when something moves (pan, zoom, a layer switched) - nothing runs while you just look.
   Built into lab.html by tools/lab/build.py with world-data.js (countries) and world-cables.js (main undersea cables). */
const AMWorld = (function () {
  "use strict";
  const $ = s => document.querySelector(s);
  let data = null, shapes = null, cv, ctx, view = {cx: 0, cy: 20, z: 1}, dirty = false, hover = null, pins = [], layers = {countries: true, cables: true, sats: true, path: true, path2: true, provider: true, apps: true}, hideIps = false, sample = false, mode = "chain";
  const css = n => getComputedStyle(document.documentElement).getPropertyValue(n).trim();
  const C = () => ({page: css("--page"), card: css("--card"), line: css("--line"), ink: css("--ink"), sub: css("--sub"), mute: css("--mute"), blue: css("--blue"), red: css("--red"), amber: css("--amber"), green: css("--green"), purple: css("--purple"), dot: css("--dot"), bar: css("--bar")});
  const num = v => typeof v === "number" && isFinite(v);
  const esc = s => String(s == null ? "" : s).replace(/[&<>"]/g, c => ({"&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;"})[c]);

  /* ---------- the world, decoded once */
  function decode(){
    if (shapes) return; shapes = [];
    WORLD.forEach(([name, lx, ly, size, rings, cc]) => {
      const p = new Path2D();
      (rings ? rings.split(";") : []).forEach(r => { let x = 0, y = 0, prev = null; const pts = [];
        r.split(" ").forEach(pt => { const [dx, dy] = pt.split(","); x += +dx; y += +dy; let X = x / 10; if (prev != null) { while (X - prev > 180) X -= 360; while (prev - X > 180) X += 360; } prev = X; pts.push([X, -y / 10]); });
        /* a ring across the date line (Russia's far east, Fiji) is kept whole, and drawn again on the other side of the map */
        const lo = Math.min(...pts.map(q => q[0])), hi = Math.max(...pts.map(q => q[0])), shifts = [0].concat(hi > 180 ? [-360] : [], lo < -180 ? [360] : []);
        shifts.forEach(sx => { pts.forEach(([X, Y], i) => i ? p.lineTo(X + sx, Y) : p.moveTo(X + sx, Y)); p.closePath(); }); });
      shapes.push({name, lx, ly: -ly, size, cc, path: rings ? p : null}); });
  }
  const byCc = cc => shapes.find(s => s.cc && s.cc === cc);

  /* ---------- projection: plain longitude / latitude, zoomed and panned */
  function scale(){ return Math.min(cv.width / 360, cv.height / 170) * view.z; }
  function toScreen(lon, lat){ const s = scale(); return [cv.width / 2 + (lon - view.cx) * s, cv.height / 2 + (-lat - (-view.cy)) * s]; }
  function toWorld(x, y){ const s = scale(); return [view.cx + (x - cv.width / 2) / s, -((y - cv.height / 2) / s - view.cy)]; }
  function redraw(){ if (dirty) return; dirty = true; requestAnimationFrame(() => { dirty = false; paint(); }); }

  /* a line that crosses the Pacific goes the short way round (split at the map's edge), never across the whole map */
  function seg(c, a, b, style){
    let [x1, y1] = a, [x2, y2] = b; if (Math.abs(x2 - x1) <= 180) { line(c, [[x1, y1], [x2, y2]], style); return; }
    const w = x2 > x1 ? x2 - 360 : x2 + 360, t = ((x1 > 0 ? 180 : -180) - x1) / (w - x1), ym = y1 + (y2 - y1) * t;
    line(c, [[x1, y1], [x1 > 0 ? 180 : -180, ym]], style); line(c, [[x1 > 0 ? -180 : 180, ym], [x2, y2]], style);
  }
  function line(c, pts, st){ c.beginPath(); pts.forEach(([lo, la], i) => { const [x, y] = toScreen(lo, la); if (i) c.lineTo(x, y); else c.moveTo(x, y); });
    c.strokeStyle = st.col; c.lineWidth = st.w || 2; c.setLineDash(st.dash || []); c.globalAlpha = st.a == null ? 1 : st.a; c.stroke(); c.globalAlpha = 1; c.setLineDash([]); }

  /* ---------- where things are */
  function placeOf(h){ if (num(h.lat) && num(h.lon)) return [h.lon, h.lat]; if (h.cc) { const s = byCc(h.cc); if (s) return [s.lx, -s.ly]; } return null; }
  function mePlace(){ const m = data.me; if (m && num(m.lat)) return [m.lon, m.lat]; if (m && m.cc) { const s = byCc(m.cc); if (s) return [s.lx, -s.ly]; } return null; }
  function pathPoints(p){ const me = mePlace(), out = [];
    if (me) out.push({at: me, h: {city: data.me.label || "You", conf: "me"}, me: true});
    p.hops.forEach(h => { if (h.conf === "near" || !h.ip) return; const at = placeOf(h); if (!at) return;
      const last = out[out.length - 1]; if (last && Math.abs(last.at[0] - at[0]) < 0.01 && Math.abs(last.at[1] - at[1]) < 0.01) { last.more = (last.more || []).concat([h]); return; }
      out.push({at, h}); });
    return out; }

  /* ---------- drawing */
  function paint(){
    const k = C(), c = ctx, W = cv.width, H = cv.height, s = scale(), dpr = window.devicePixelRatio || 1; pins = [];
    c.setTransform(1, 0, 0, 1, 0, 0); c.fillStyle = k.page; c.fillRect(0, 0, W, H);
    if (mode === "chain") { chain(c, k, W, H, dpr); c.setTransform(1, 0, 0, 1, 0, 0); } else {
    /* countries */
    c.save(); c.setTransform(s, 0, 0, s, W / 2 - view.cx * s, H / 2 + view.cy * s);
    shapes.forEach(sh => { if (!sh.path) return; c.fillStyle = k.card; c.fill(sh.path); c.lineWidth = 0.7 * dpr / s; c.strokeStyle = k.line; c.stroke(sh.path); });
    c.restore();
    /* cables: faint, dotted, behind everything */
    if (layers.cables) CABLES.forEach(([, pts]) => { for (let i = 1; i < pts.length; i++) seg(c, pts[i - 1], pts[i], {col: k.mute, w: 1.2 * dpr, dash: [2 * dpr, 4 * dpr], a: 0.55}); });
    /* country names: big countries first, small ones as you zoom in, never on top of each other */
    if (layers.countries) { const taken = []; c.textAlign = "center"; c.textBaseline = "middle";
      shapes.forEach(sh => { const need = sh.size > 0 ? 400 / (view.z * view.z) : 0, show = sh.size > 0 ? sh.size >= need : view.z >= 5; if (!show) return;
        const [x, y] = toScreen(sh.lx, -sh.ly); if (x < -50 || y < -20 || x > W + 50 || y > H + 20) return;
        const fs = Math.round((sh.size > 2000 ? 12.5 : 11) * dpr); c.font = "600 " + fs + "px Barlow, 'Segoe UI', system-ui, sans-serif"; const tw = c.measureText(sh.name).width;
        const r = [x - tw / 2 - 3, y - fs / 2 - 2, x + tw / 2 + 3, y + fs / 2 + 2]; if (taken.some(t => r[0] < t[2] && r[2] > t[0] && r[1] < t[3] && r[3] > t[1])) return; taken.push(r);
        c.fillStyle = k.mute; c.fillText(sh.name, x, y); }); }
    /* satellite internet (1 Dec): geostationary satellites over the equator, Starlink's main entry cities - background, like the cables */
    if (layers.sats) {
      c.save(); c.setLineDash([2 * dpr, 6 * dpr]); c.strokeStyle = k.mute; c.globalAlpha = 0.5; c.lineWidth = dpr; const [, ey] = toScreen(0, 0); c.beginPath(); c.moveTo(0, ey); c.lineTo(W, ey); c.stroke(); c.restore();
      SAT_GEO.forEach(([n, lon, op]) => { const [px, py] = toScreen(lon, 0); glyph(c, "sat", px, py, 18 * dpr, k.sub);
        if (view.z >= 2) { c.font = "600 " + Math.round(10.5 * dpr) + "px Barlow, 'Segoe UI', system-ui, sans-serif"; c.textAlign = "center"; c.fillStyle = k.mute; c.fillText(n, px, py - 14 * dpr); }
        pins.push({x: px, y: py, r: 10 * dpr, tip: n + " · " + op + "\nGeostationary: 36,000 km above the equator at " + Math.abs(lon) + "° W - ~600 ms round trip"}); });
      SAT_POPS.forEach(([n, la, lo]) => { const [px, py] = toScreen(lo, la); c.beginPath(); c.arc(px, py, 3.5 * dpr, 0, 7); c.lineWidth = 1.3 * dpr; c.strokeStyle = k.sub; c.stroke();
        pins.push({x: px, y: py, r: 7 * dpr, tip: "Starlink · " + n + "\nA main city where Starlink's traffic joins the internet (low-orbit satellites, ~30 ms)"}); });
    }
    /* your apps' countries (L5) */
    const cn = data.conns; if (layers.apps && cn && cn.list) cn.list.forEach(x => { const sh = byCc(x.cc); if (!sh) return; const [px, py] = toScreen(sh.lx, -sh.ly), r = (4 + Math.sqrt(x.n) * 3) * dpr;
      c.beginPath(); c.arc(px, py, r, 0, 7); c.fillStyle = k.green; c.globalAlpha = 0.22; c.fill(); c.globalAlpha = 1; c.lineWidth = 1.2 * dpr; c.strokeStyle = k.green; c.stroke();
      pins.push({x: px, y: py, r, tip: sh.name + "\n" + x.n + (x.n === 1 ? " connection" : " connections") + " now\n" + x.apps.join(", ")}); });
    /* your provider's exchanges (L10) */
    const pr = data.provider, me = mePlace();
    if (layers.provider && pr && pr.ix) pr.ix.forEach(x => { const at = num(x.lat) ? [x.lon, x.lat] : (byCc(x.cc) ? [byCc(x.cc).lx, -byCc(x.cc).ly] : null); if (!at) return;
      if (me) seg(c, me, at, {col: k.purple, w: 1.2 * dpr, a: 0.6}); const [px, py] = toScreen(at[0], at[1]);
      c.beginPath(); c.rect(px - 4 * dpr, py - 4 * dpr, 8 * dpr, 8 * dpr); c.fillStyle = k.purple; c.fill();
      pins.push({x: px, y: py, r: 7 * dpr, tip: x.name + "\nInternet exchange" + (x.city ? " · " + x.city : "") + "\n" + pr.name + " connects here" + (x.mbps ? " at " + (x.mbps >= 1000 ? Math.round(x.mbps / 1000) + " Gb/s" : x.mbps + " Mb/s") : "")}); });
    /* the paths */
    (data.paths || []).forEach((p, pi) => { if (pi === 0 ? !layers.path : !layers.path2) return; const col = pi === 0 ? k.blue : k.purple;
      if (p.old && p.old.length > 1) for (let i = 1; i < p.old.length; i++) seg(c, [p.old[i - 1][1], p.old[i - 1][0]], [p.old[i][1], p.old[i][0]], {col: k.mute, w: 1.5 * dpr, dash: [6 * dpr, 5 * dpr], a: 0.6});
      const pts = pathPoints(p);
      for (let i = 1; i < pts.length; i++) { const a = pts[i - 1], b = pts[i];
        if (i === 1 && data.sat && a.me) continue;   /* the space part is drawn as dish, satellite and far end, never as a line on the ground */
        const est = b.h.conf === "est" || b.h.conf === "country" || a.h.conf === "est" || a.h.conf === "country";
        const st = b.h.st === "bad" ? k.red : b.h.st === "warn" ? k.amber : col;
        seg(c, a.at, b.at, {col: st, w: (st === col ? 2.2 : 3) * dpr, dash: est ? [7 * dpr, 6 * dpr] : null}); }
      pts.forEach((q, i) => { const [px, py] = toScreen(q.at[0], q.at[1]), last = i === pts.length - 1, r = (q.me || last ? 6 : 4.5) * dpr;
        c.beginPath(); c.arc(px, py, r, 0, 7); c.fillStyle = q.me ? k.ink : last ? col : k.bar; c.fill(); c.lineWidth = 2 * dpr; c.strokeStyle = q.h.st === "bad" ? k.red : q.h.st === "warn" ? k.amber : col; c.stroke();
        const lab = q.me ? (data.vpn ? "VPN exit" : data.sat ? "" : "You") : last ? (hideIps && /^[\d.:]+$/.test(p.target) ? "Destination" : p.target) : (q.h.city || ""); if (lab && view.z >= (last || q.me ? 1 : 2.2)) { c.font = "700 " + Math.round(12 * dpr) + "px Barlow, 'Segoe UI', system-ui, sans-serif"; c.textAlign = "left"; c.fillStyle = k.ink; c.fillText(lab, px + r + 4 * dpr, py - r - 2 * dpr); }
        pins.push({x: px, y: py, r: r + 3 * dpr, tip: tipOf(q, p)}); }); });
    /* satellite (L9): your dish, the satellite above, the far end - two beams, no ground line */
    if (data.sat && layers.path) { const p0 = (data.paths || [])[0], pts = p0 ? pathPoints(p0) : []; const far = pts.length > 1 ? pts[1] : pts[0];
      if (far) { const [fx, fy] = toScreen(far.at[0], far.at[1]), dx = fx - 70 * dpr, dy = fy + 6 * dpr, sx = fx - 35 * dpr, sy = fy - 80 * dpr;
        [[dx, dy - 8 * dpr, sx, sy + 10 * dpr], [sx, sy + 10 * dpr, fx, fy - 7 * dpr]].forEach(([a, b, cx2, cy2]) => { c.beginPath(); c.moveTo(a, b); c.lineTo(cx2, cy2); c.strokeStyle = k.blue; c.setLineDash([3 * dpr, 4 * dpr]); c.lineWidth = 1.8 * dpr; c.stroke(); c.setLineDash([]); });
        glyph(c, "dish", dx, dy, 22 * dpr, k.ink); glyph(c, "sat", sx, sy, 26 * dpr, k.blue);
        c.font = "600 " + Math.round(11 * dpr) + "px Barlow, 'Segoe UI', system-ui, sans-serif"; c.textAlign = "center"; c.fillStyle = k.sub; c.fillText(data.sat.name + " · " + data.sat.label, sx, sy - 22 * dpr); c.fillText("Your dish", dx, dy + 22 * dpr);
        pins.push({x: sx, y: sy, r: 16 * dpr, tip: data.sat.name + "\n" + data.sat.label + "\nA symbol - nobody outside the provider can see which satellite or ground station carried your traffic."}); } }
    }
    /* hover card */
    if (hover) { const lines = hover.tip.split("\n"); c.font = "600 " + Math.round(12 * dpr) + "px Barlow, 'Segoe UI', system-ui, sans-serif"; const pad = 8 * dpr, lh = 16 * dpr;
      const w = Math.max(...lines.map(l => c.measureText(l).width)) + pad * 2, h = lines.length * lh + pad * 1.4; let x = hover.x + 14 * dpr, y = hover.y + 10 * dpr; if (x + w > W) x = hover.x - w - 14 * dpr; if (y + h > H) y = H - h - 4;
      c.fillStyle = k.bar; c.strokeStyle = k.line; c.lineWidth = dpr; c.beginPath(); c.roundRect ? c.roundRect(x, y, w, h, 8 * dpr) : c.rect(x, y, w, h); c.fill(); c.stroke();
      c.textAlign = "left"; c.textBaseline = "top"; lines.forEach((l, i) => { c.fillStyle = i ? k.sub : k.ink; c.fillText(l, x + pad, y + pad * 0.7 + i * lh); }); c.textBaseline = "middle"; }
  }
  /* ---------- the chain (Adeeb, 1 Dec): who carries your traffic - your home, your router, your provider, its upstreams, theirs.
     Laid out at a fixed size and scaled to the canvas; boxes are hover / tap targets like the map's pins. */
  const FONT = (w, s) => w + " " + s + "px Barlow, 'Segoe UI', system-ui, sans-serif";
  function fitText(c, s, w){ s = String(s || ""); if (c.measureText(s).width <= w) return s; while (s.length > 1 && c.measureText(s + "…").width > w) s = s.slice(0, -1); return s + "…"; }
  function chain(c, k, W, H, dpr){
    const ch = data.chain;
    if (!ch) { c.font = FONT(600, Math.round(15 * dpr)); c.fillStyle = k.sub; c.textAlign = "center"; c.textBaseline = "middle";
      c.fillText(data.pending ? "Finding who carries your traffic (10-30 s)..." : "This drawing has no chain - Redraw it from AdeeboMeter's Network Lab page.", W / 2, H / 2); return; }
    const VW = 1160, X = {home: 12, router: 236, isp: 432, up: 712, up2: 962}, BW = {home: 180, router: 150, isp: 236, up: 206, up2: 190}, top = 40;
    const ups = ch.up || [], devs = (ch.home && ch.home.devices) || [], mx = Math.max(1, ...ups.map(u => u.power || 0));
    const rowH = ups.map(u => Math.max(76, (u.top ? 1 : Math.max(1, (u.up || []).length)) * 46 + ((u.upAll || 0) > (u.up || []).length && !u.top ? 18 : 0)));
    const upH = rowH.reduce((a, b) => a + b + 14, 0) + ((ch.upAll || 0) > ups.length ? 24 : 0), homeH = 74 + devs.length * 40 + (ch.home && ch.home.more ? 22 : 0);
    const bodyH = Math.max(upH, homeH, 260), CH = top + bodyH + 64, sc = Math.min(W / VW, H / CH, 1.6 * dpr), ox = Math.max(0, (W - VW * sc) / 2), oy = 6 * dpr, mid = top + bodyH / 2;
    c.setTransform(sc, 0, 0, sc, ox, oy); c.textBaseline = "alphabetic"; c.textAlign = "left";
    const box = (x, y, w, h, title, lines, o) => { o = o || {};
      c.beginPath(); c.roundRect ? c.roundRect(x, y, w, h, 9) : c.rect(x, y, w, h); c.fillStyle = k.card; c.fill(); c.lineWidth = o.strong ? 2 : 1; c.strokeStyle = o.col || k.line; c.stroke();
      if (o.dot) { c.beginPath(); c.arc(x + 12, y + h / 2, 4, 0, 7); c.fillStyle = o.dot; c.fill(); }
      const tx = x + (o.dot ? 22 : 12); c.font = FONT(700, o.small ? 12.5 : 14); c.fillStyle = k.ink; c.fillText(fitText(c, title, w - (tx - x) - 10), tx, y + (o.small ? (h + 9) / 2 - (lines.length ? 7 : 0) : 22));
      c.font = FONT(500, 11.5); c.fillStyle = k.sub; lines.filter(Boolean).forEach((l, i) => c.fillText(fitText(c, l, w - (tx - x) - 10), tx, y + (o.small ? (h + 9) / 2 + 8 : 40) + i * 15));
      if (o.bar != null) { c.fillStyle = k.line; c.fillRect(x + 12, y + h - 12, w - 24, 4); c.fillStyle = k.blue; c.fillRect(x + 12, y + h - 12, Math.max(3, (w - 24) * o.bar), 4); }
      if (o.tip) pins.push({rect: [ox + x * sc, oy + y * sc, ox + (x + w) * sc, oy + (y + h) * sc], x: ox + (x + w) * sc, y: oy + y * sc, tip: o.tip}); };
    const link = (ax, ay, bx, by, col, dash) => { c.beginPath(); c.moveTo(ax, ay); const m = (ax + bx) / 2; c.bezierCurveTo(m, ay, m, by, bx, by); c.strokeStyle = col; c.lineWidth = 1.6; c.setLineDash(dash || []); c.stroke(); c.setLineDash([]); };
    const note = (s, x, y, w, col) => { c.font = FONT(500, 11.5); c.fillStyle = col || k.mute; c.fillText(fitText(c, s, w), x, y); };
    /* column heads */
    c.font = FONT(700, 11); c.fillStyle = k.mute; [["YOUR HOME", X.home], ["ROUTER", X.router], ["YOUR PROVIDER", X.isp], ["ITS UPSTREAMS", X.up], ["THEIR UPSTREAMS", X.up2]].forEach(([t, x]) => c.fillText(t, x, top - 14));
    /* home: this PC, the devices the network has seen, the router */
    const hm = ch.home || {}, pc = hm.pc || {}, rt = hm.router || {}, ry = mid - 32;
    const linkName = {wifi: "Wi-Fi", cell: "SIM", eth: "cable", cable: "cable"}[pc.link] || pc.link || "";
    box(X.home, top, BW.home, 60, "This PC", [(pc.kind === "laptop" ? "laptop" : "computer") + (linkName ? " · " + linkName : ""), hideIps ? "" : pc.ip], {strong: true, col: k.blue, tip: "This PC" + (linkName ? "\nConnected by " + linkName : "") + (hideIps || !pc.ip ? "" : "\n" + pc.ip)});
    link(X.home + BW.home, top + 30, X.router, ry + 32, k.blue);
    devs.forEach((d, i) => { const y = top + 74 + i * 40; link(X.home + BW.home, y + 17, X.router, ry + 32, k.line);
      box(X.home + 14, y, BW.home - 14, 34, d.name, d.kind && d.kind.toLowerCase() !== String(d.name).toLowerCase() ? [d.kind] : [], {small: true, dot: d.here ? k.green : k.mute, tip: d.name + "\n" + d.kind + "\n" + (d.here ? "on the network now" : "seen before, not now")}); });
    if (hm.more) note("+" + hm.more + " more on this network (LAN view)", X.home + 14, top + 74 + devs.length * 40 + 12, BW.home);
    box(X.router, ry, BW.router, 64, rt.name || "Your router", [hideIps ? "" : rt.ip, num(rt.ms) ? rt.ms + " ms" : ""], {tip: (rt.name || "Your router") + (hideIps ? "" : "\n" + (rt.ip || "")) + (num(rt.ms) ? "\n" + rt.ms + " ms from this PC" : "")});
    /* your provider */
    const isp = ch.isp || {}, iy = mid - 48, ixs = (data.provider && data.provider.ix) || [];
    link(X.router + BW.router, ry + 32, X.isp, iy + 48, k.blue);
    const ispLines = ch.state === "offline" ? ["Online lookups are off -", "turn them on in Settings"] : [isp.asn ? "AS" + isp.asn + (isp.rpki ? " · RPKI " + isp.rpki : "") : "network not known",
      hideIps ? (isp.host || "") : (isp.hop || ""), num(isp.ms) ? "first hop outside: " + isp.ms + " ms" : ""];
    box(X.isp, iy, BW.isp, 96, isp.name || "Your provider", ispLines, {strong: true, col: k.blue, tip: (isp.name || "Your provider") + (isp.asn ? "\nAS" + isp.asn : "") + (isp.prefix ? "\nYour address block " + isp.prefix : "") + (isp.rpki ? "\nRPKI " + isp.rpki : "") + (isp.top ? "\nA tier-1 network: it buys from nobody" : "")});
    if (ixs.length) { note("Peers at:", X.isp, iy + 114, BW.isp, k.sub); ixs.slice(0, 3).forEach((x, i) => note(x.name + (x.city ? " · " + x.city : ""), X.isp + 8, iy + 130 + i * 15, BW.isp - 8)); if (ixs.length > 3) note("+" + (ixs.length - 3) + " more exchanges", X.isp + 8, iy + 130 + 3 * 15, BW.isp - 8); }
    /* its upstreams, and theirs */
    let y = top;
    ups.forEach((u, i) => { const h = rowH[i], by = y + (h - 64) / 2;
      link(X.isp + BW.isp, iy + 48, X.up, by + 32, k.blue);
      box(X.up, by, BW.up, 64, u.name || "AS" + u.asn, ["AS" + u.asn + (u.top ? " · tier 1" : "")], {bar: (u.power || 0) / mx,
        tip: (u.name || "") + "\nAS" + u.asn + "\nSeen by " + (u.power || 0) + " of RIPE's route-collector peers" + (u.top ? "\nA tier-1 network: it buys from nobody" : "")});
      if (u.top) { const py = by + 18; link(X.up + BW.up, by + 32, X.up2, py + 14, k.green, [5, 4]);
        c.beginPath(); c.roundRect ? c.roundRect(X.up2, py, BW.up2, 28, 14) : c.rect(X.up2, py, BW.up2, 28); c.fillStyle = k.green; c.globalAlpha = 0.14; c.fill(); c.globalAlpha = 1; c.strokeStyle = k.green; c.lineWidth = 1; c.stroke();
        c.font = FONT(700, 12); c.fillStyle = k.green; c.fillText("top of the internet", X.up2 + 14, py + 18); }
      else { const sub = u.up || [];
        if (!sub.length) note("no upstream seen", X.up2, by + 36, BW.up2);
        sub.forEach((s, j) => { const sy = y + j * 46 + (h - sub.length * 46 - ((u.upAll || 0) > sub.length ? 18 : 0)) / 2 + 4; link(X.up + BW.up, by + 32, X.up2, sy + 19, s.top ? k.green : k.line);
          box(X.up2, sy, BW.up2, 38, s.name || "AS" + s.asn, ["AS" + s.asn + (s.top ? " · tier 1" : "")], {small: true, dot: s.top ? k.green : null, tip: (s.name || "") + "\nAS" + s.asn + "\nAn upstream of " + (u.name || "AS" + u.asn) + (s.top ? "\nA tier-1 network: it buys from nobody" : "")}); });
        if ((u.upAll || 0) > sub.length) note("+" + (u.upAll - sub.length) + " more", X.up2 + 8, y + h - 6, BW.up2); }
      y += h + 14; });
    if (!ups.length) { const t = ch.state === "offline" ? ["Turn on online lookups to see", "who your provider buys from."] : isp.top ? ["Your provider is a tier-1 network:", "the top of the internet."] : ch.state === "noasn" ? ["Your provider's network", "couldn't be found."] : ["No upstreams seen in", "public routing data."];
      t.forEach((s, i) => note(s, X.up, mid - 6 + i * 16, BW.up + BW.up2 + 40, k.sub)); }
    else if ((ch.upAll || 0) > ups.length) note("+" + (ch.upAll - ups.length) + " more upstreams (the strongest 3 are drawn)", X.up, y + 4, BW.up + 250);
    /* the honest small print */
    const fy = top + bodyH + 28;
    note("Seen in public routing data (RIPE, PeeringDB). Upstreams are inferred from routes, like bgp.he.net; private peering often doesn't show.", X.home, fy, VW - 24);
    if (sample) note("A sample (documentation networks). Open My internet from AdeeboMeter's Network Lab to draw yours.", X.home, fy + 17, VW - 24, k.sub);
    if (data.cached) note("Drawn " + (data.at || "") + " for this network and kept a week - Redraw it from AdeeboMeter's Network Lab page.", X.home, fy + 17, VW - 24, k.sub);
  }
  function tipOf(q, p){ if (q.me) return (data.me.label || "You") + (data.me.city ? "\n" + data.me.city : "") + (data.listed ? "\nYour internet address is listed in " + ((byCc(data.listed) || {}).name || data.listed) + ", so only your country is shown." : data.me.city ? "\nFrom where your internet address is listed - a guess, not your street." : "\nFrom this PC's clock and country setting.");
    const all = [q.h].concat(q.more || []), h = all[all.length - 1], ms = num(h.ms) ? Math.round(h.ms) + " ms" : "no answer";
    const conf = {city: "place from the router's name", ix: "place from the exchange's city", est: "place estimated", country: "only the country is known"}[h.conf] || "";
    return ["Hop " + all.map(x => x.n).join(", ") + (h.city ? " · " + h.city : h.cc ? " · " + h.cc : ""), hideIps ? "" : (h.ip + (h.host ? "  " + h.host : "")), h.as ? "AS" + h.asn + " " + h.as + (h.ix ? " · at " + h.ix : "") : "",
      ms + (num(h.add) && h.add >= 1 ? " (+" + Math.round(h.add) + " ms here)" : "") + (num(h.loss) && h.loss >= 1 ? " · " + Math.round(h.loss) + "% loss" : ""), conf].filter(Boolean).join("\n"); }
  const GL = {dish: "M5 19h14M8 19l4-6M7 9a6 6 0 0 0 8 6M10 7l4 4M15 6a4 4 0 0 1 3 3", sat: "M9 15l-4 4M13 11l-2-2 3-3 2 2zM8 6l3 3M5 3l3 3-2 2-3-3zM16 13l3 3-2 2-3-3zM13 16l3 3"};
  function glyph(c, k, x, y, size, col){ c.save(); c.translate(x - size / 2, y - size / 2); c.scale(size / 24, size / 24); c.lineWidth = 1.8; c.lineCap = c.lineJoin = "round"; c.strokeStyle = col; c.stroke(new Path2D(GL[k])); c.restore(); }

  /* ---------- the side panel: the path as networks, what changed, your provider */
  function side(){
    const box = $("#wSide"), P = data.paths || [], pr = data.provider; let h = "";
    if (sample) h += "<p class=\"wNote\">A sample path (Ottawa to London). Open the Lab from AdeeboMeter, or type <b>lab world 8.8.8.8</b> in its Terminal, to draw yours.</p>";
    if (data.pending) h += "<p class=\"wNote\">" + (Date.now() - (data.t || 0) < 120000 ? "Tracing the path to " + esc((data.targets || []).join(" and ")) + " - the map fills in by itself when it's done (10-30 s)." : "The path didn't arrive - open My internet again from AdeeboMeter.") + "</p>";
    if (data.note) h += "<p class=\"wNote wWarn\">" + esc(data.note) + "</p>";
    if (data.cached) h += "<p class=\"wNote\">Drawn " + esc(data.at || "") + " for this network and kept a week, so it opens at once and nothing is traced or looked up. To draw it again: <b>redraw</b> on the My internet tile in AdeeboMeter's Network Lab page. A new network is drawn by itself.</p>";
    if (!data.online && !sample && data.pending == null) h +="<p class=\"wNote\">Online lookups were off, so hops are placed from router names only. Turn them on (Settings, or <b>lab world &lt;address&gt; --online</b>) for networks, exchanges and peers.</p>";
    if (data.vs) h += "<p class=\"wNote\"><b>IPv4 vs IPv6</b> · " + esc(data.vs) + "</p>";
    P.forEach((p, i) => { h += "<h3><i class=\"wDot\" style=\"background:" + (i ? "var(--purple)" : "var(--blue)") + "\"></i>To " + esc(p.target) + "</h3>";
      if (p.change) h += "<p class=\"wWarn\">" + esc(p.change) + "</p>";
      if (p.worst) h += "<p>" + esc(p.worst) + "</p>";
      /* the route over time (1.1.8): one bar per drawing of this path from this network, its height the delay; a purple mark where the route changed */
      const R = (p.hist || []).filter(r => num(r.ms)); if (R.length >= 2) { const mx = Math.max(1, ...R.map(r => r.ms));
        h += "<p class=\"wSub\">This path over time · " + R.length + " drawings</p><div style=\"display:flex;align-items:flex-end;gap:3px;height:44px;margin:4px 0 2px\">" + R.map(r => "<i title=\"" + esc(r.t + " · " + Math.round(r.ms) + " ms" + (r.ch ? " · route changed" : "")) + "\" style=\"flex:1;min-width:4px;border-radius:2px 2px 0 0;height:" + Math.max(8, Math.round(100 * r.ms / mx)) + "%;background:" + (r.ch ? "var(--purple)" : "color-mix(in srgb,var(--blue) 45%,transparent)") + "\"></i>").join("") + "</div>" +
          "<p class=\"wFine\">" + esc(R[0].t) + " to " + esc(R[R.length - 1].t) + " · " + Math.round(Math.min(...R.map(r => r.ms))) + "-" + Math.round(mx) + " ms" + (R.some(r => r.ch) ? " · purple: the route changed" : " · the same route each time") + "</p>"; }
      const max = Math.max(1, ...p.nets.map(n => n.hops));
      if (p.nets.length) h += "<ol class=\"wNets\">" + p.nets.map(n => "<li><b>" + esc(n.name || "AS" + n.asn) + "</b><span>AS" + esc(n.asn) + " · " + n.hops + (n.hops === 1 ? " hop" : " hops") + (n.ix ? " · " + esc(n.ix) : "") + "</span><i style=\"width:" + Math.round(100 * n.hops / max) + "%\"></i></li>").join("") + "</ol>";
      if (p.rpki) h += "<p>Destination route " + esc(p.prefix) + ": RPKI <b class=\"" + (p.rpki === "valid" ? "ok" : p.rpki === "invalid" ? "bad" : "") + "\">" + esc(p.rpki) + "</b></p>"; });
    if (data.vpn) h += "<h3>VPN</h3><p>" + esc(data.vpn.name) + (data.vpn.full ? " - full tunnel: everything leaves from the VPN's exit" : " - only some traffic goes through it") + ". The part inside the tunnel can't be traced, so the map starts at the exit.</p>";
    if (data.sat) h += "<h3>Satellite</h3><p>" + esc(data.sat.name) + ", " + esc(data.sat.label) + ". Delay and jitter on that part are normal for the link - not a fault.</p>";
    if (pr && pr.name) { h += "<h3>Your provider: " + esc(pr.name) + "</h3>";
      if (pr.updates >= 0) h += "<p class=\"" + (pr.updates > 50 ? "wWarn" : "") + "\">" + pr.updates + " route changes in the last hour" + (pr.updates > 50 ? " - something is moving right now" : " - quiet") + "</p>";
      const ups = pr.nb.filter(n => n.type === "left"), peers = pr.nb.filter(n => n.type === "uncertain"), cust = pr.nb.filter(n => n.type === "right"), mx = Math.max(1, ...pr.nb.map(n => n.power));
      const list = (t, l) => l.length ? "<p class=\"wSub\">" + t + "</p><ul class=\"wBars\">" + l.map(n => "<li><span>" + esc(n.name || "AS" + n.asn) + "</span><i style=\"width:" + Math.round(100 * n.power / mx) + "%\"></i></li>").join("") + "</ul>" : "";
      h += list("Upstreams", ups) + list("Peers", peers) + list("Customers", cust);
      if (pr.ix.length) h += "<p class=\"wSub\">Exchanges (purple squares)</p><ul class=\"wPlain\">" + pr.ix.map(x => "<li>" + esc(x.name) + (x.city ? " · " + esc(x.city) : "") + "</li>").join("") + "</ul>";
      h += "<p class=\"wFine\">Seen in public routing data - private peering often isn't, so this is the least it has, not all. To look inside any of these networks: AdeeboMeter's Toolbox › <b>Explore a network</b>.</p>"; }
    const cn = data.conns; if (cn) h += "<h3>Where your PC is talking</h3><p>" + (cn.state === "off" ? "Off. Choose \"show countries\" on the Lab's My internet card, or Yes on the My Internet page, to see the countries your apps talk to (the registries' lists, about 15 MB a month; nothing about your PC is sent)." : cn.state === "downloading" ? "Getting the country lists - open the map again in a minute." : !cn.list.length ? "No outside connections right now." : "Green circles: " + cn.list.length + " countries, sized by connections. Hover one for the apps.") + "</p>";
    h += "<p class=\"wFine\">Solid = place from the router's name or an exchange. Dashed = estimated (checked against the speed of light). Grey dotted lines: main undersea cables - not the one your traffic used. Satellite icons on the equator: geostationary internet satellites; small rings: main cities where Starlink joins the internet (not all). Anycast addresses (1.1.1.1, 8.8.8.8) show the nearest copy. The map shows the way out; the way back can differ.</p>";
    box.innerHTML = h;
  }

  /* ---------- open, fit, interact */
  function fit(){ const pts = []; (data.paths || []).forEach(p => pathPoints(p).forEach(q => pts.push(q.at)));
    if (!pts.length) { view = {cx: 0, cy: 20, z: 1}; return; }
    let x0 = Math.min(...pts.map(p => p[0])), x1 = Math.max(...pts.map(p => p[0])), y0 = Math.min(...pts.map(p => p[1])), y1 = Math.max(...pts.map(p => p[1]));
    if (x1 - x0 > 180) { view = {cx: 0, cy: 20, z: 1}; return; }
    const w = Math.max(8, x1 - x0) * 1.5, h = Math.max(6, y1 - y0) * 1.6; view = {cx: (x0 + x1) / 2, cy: (y0 + y1) / 2, z: Math.max(1, Math.min(12, Math.min(360 / w, 170 / h)))}; }
  function size(){ const r = cv.getBoundingClientRect(), d = window.devicePixelRatio || 1; cv.width = Math.max(1, Math.round(r.width * d)); cv.height = Math.max(1, Math.round(r.height * d)); redraw(); }
  function zoomAt(f, x, y){ const [wx, wy] = toWorld(x, y); view.z = Math.max(1, Math.min(40, view.z * f)); const [nx, ny] = toWorld(x, y); view.cx += wx - nx; view.cy += wy - ny; clamp(); redraw(); }
  function clamp(){ view.cx = Math.max(-180, Math.min(180, view.cx)); view.cy = Math.max(-75, Math.min(85, view.cy)); }
  let wired = false;
  function wire(){
    if (wired) return; wired = true; const ptr = new Map(); let last = null, pinch = 0;
    const pos = e => { const r = cv.getBoundingClientRect(), d = window.devicePixelRatio || 1; return [(e.clientX - r.left) * d, (e.clientY - r.top) * d]; };
    const hitAt = p => pins.find(q => q.rect ? p[0] >= q.rect[0] && p[0] <= q.rect[2] && p[1] >= q.rect[1] && p[1] <= q.rect[3] : Math.hypot(q.x - p[0], q.y - p[1]) <= q.r) || null;
    cv.addEventListener("wheel", e => { if (mode === "chain") return; e.preventDefault(); const [x, y] = pos(e); zoomAt(e.deltaY < 0 ? 1.25 : 0.8, x, y); }, {passive: false});
    cv.addEventListener("pointerdown", e => { if (mode === "chain") { const h = hitAt(pos(e)); hover = h ? {x: h.x, y: h.y, tip: h.tip} : null; redraw(); return; }   /* a tap opens a box's card (touch has no hover) */
      cv.setPointerCapture(e.pointerId); ptr.set(e.pointerId, pos(e)); last = pos(e); if (ptr.size === 2) { const [a, b] = [...ptr.values()]; pinch = Math.hypot(a[0] - b[0], a[1] - b[1]); } });
    cv.addEventListener("pointermove", e => { const p = pos(e);
      if (ptr.has(e.pointerId)) { ptr.set(e.pointerId, p);
        if (ptr.size === 2) { const [a, b] = [...ptr.values()], d = Math.hypot(a[0] - b[0], a[1] - b[1]); if (pinch) zoomAt(d / pinch, (a[0] + b[0]) / 2, (a[1] + b[1]) / 2); pinch = d; return; }
        const s = scale(); view.cx -= (p[0] - last[0]) / s; view.cy += (p[1] - last[1]) / s; clamp(); last = p; hover = null; redraw(); return; }
      const hit = hitAt(p); if (hit ? !hover || hover.tip !== hit.tip : hover) { hover = hit ? {x: hit.x, y: hit.y, tip: hit.tip} : null; cv.style.cursor = hit ? "pointer" : "grab"; redraw(); } });
    const up = e => { ptr.delete(e.pointerId); if (ptr.size < 2) pinch = 0; }; cv.addEventListener("pointerup", up); cv.addEventListener("pointercancel", up);
    cv.addEventListener("pointerleave", () => { if (hover) { hover = null; redraw(); } });
    $("#wIn").onclick = () => zoomAt(1.5, cv.width / 2, cv.height / 2); $("#wOut").onclick = () => zoomAt(1 / 1.5, cv.width / 2, cv.height / 2);
    $("#wFit").onclick = () => { fit(); redraw(); }; $("#wWorld").onclick = () => { view = {cx: 0, cy: 20, z: 1}; redraw(); };
    $("#wClose").onclick = close; $("#wPng").onclick = png; $("#wCopy").onclick = copy;
    $("#wModeChain").onclick = () => setMode("chain"); $("#wModeMap").onclick = () => setMode("map");
    $("#wHide").onchange = e => { hideIps = e.target.checked; redraw(); };
    document.querySelectorAll("#wLayers input").forEach(i => i.onchange = () => { layers[i.dataset.l] = i.checked; redraw(); });
    addEventListener("resize", () => { if (document.body.classList.contains("world")) size(); });
    addEventListener("keydown", e => { if (!document.body.classList.contains("world")) return; if (e.key === "Escape") close(); else if (e.key === "+" || e.key === "=") zoomAt(1.5, cv.width / 2, cv.height / 2); else if (e.key === "-") zoomAt(1 / 1.5, cv.width / 2, cv.height / 2); });
  }
  let onClose = null;
  /* Chain (who carries your traffic) or Map (where it goes) - one canvas; layers and zoom belong to the map */
  function setMode(m){ mode = m; document.body.classList.toggle("wchain", m === "chain"); hover = null; if (cv) requestAnimationFrame(size);   /* the side panel comes and goes: the canvas changes size */
    $("#wModeChain").setAttribute("aria-pressed", m === "chain"); $("#wModeMap").setAttribute("aria-pressed", m === "map"); if (cv) redraw(); }
  function open(d, isSample, back){
    setMode(d.chain || d.pending || isSample ? "chain" : "map");
    data = d; sample = !!isSample; onClose = back; decode(); cv = $("#wCanvas"); ctx = cv.getContext("2d"); wire(); hideIps = $("#wHide").checked;   /* the box starts ticked: hover cards hide addresses too, not only the picture and the text */
    document.body.classList.add("world"); $("#wTitle").textContent = sample ? "My internet (sample)" : "My internet" + (d.at ? " · " + d.at : "");
    $("#wL2").parentNode.hidden = !(d.paths && d.paths.length > 1); $("#wLp").parentNode.hidden = !d.provider; $("#wLa").parentNode.hidden = !(d.conns && d.conns.list);
    side(); requestAnimationFrame(() => { size(); fit(); redraw(); });
    /* the map came up before the path (the app is still tracing): look again every 2.5 s - the app rewrites this page when it's
       done. Only while this view is open, and for 2 minutes at most (an app closed meanwhile never writes it). */
    if (d.pending && Date.now() - (d.t || 0) < 120000) setTimeout(() => { if (data === d && document.body.classList.contains("world")) location.reload(); }, 2500);
  }
  function close(){ document.body.classList.remove("world"); data = null; hover = null; if (onClose) onClose(); }
  /* L8 share: a picture (addresses hidden unless you untick it) and a short text summary - nothing is uploaded */
  function png(){ const was = hideIps; hideIps = $("#wHide").checked; hover = null; paint();
    const k = C(), c = ctx, d = window.devicePixelRatio || 1; c.font = "600 " + Math.round(12 * d) + "px Barlow, 'Segoe UI', system-ui, sans-serif"; c.textAlign = "left"; c.fillStyle = k.sub;
    c.fillText("AdeeboMeter · My internet" + (data.at ? " · " + data.at : "") + (mode === "chain" ? " · from public routing data" : " · places are estimates"), 12 * d, cv.height - 14 * d);
    cv.toBlob(b => { if (!b) return; const a = document.createElement("a"); a.href = URL.createObjectURL(b); a.download = "my-internet.png"; a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 4000); hideIps = was; redraw(); }, "image/png"); }
  function copy(){ const hide = $("#wHide").checked, L = [], ch = data.chain;
    if (ch) { const isp = ch.isp || {}, rt = (ch.home && ch.home.router) || {}, nm = n => (n.name || "AS" + n.asn) + " AS" + n.asn;
      L.push("Who carries my traffic" + (data.at ? " (" + data.at + ")" : ""));
      L.push("  This PC -> " + (rt.name || "router") + (rt.ip && !hide ? " " + rt.ip : "") + (num(rt.ms) ? " " + rt.ms + " ms" : ""));
      L.push("  Provider: " + (isp.name || "?") + (isp.asn ? " AS" + isp.asn : "") + (isp.rpki ? " (RPKI " + isp.rpki + ")" : "") + (isp.hop && !hide ? ", first hop " + isp.hop : "") + (num(isp.ms) ? " " + isp.ms + " ms" : ""));
      (ch.up || []).forEach(u => L.push("  Upstream: " + nm(u) + (u.top ? " - top of the internet" : (u.up || []).length ? " -> " + u.up.map(nm).join(", ") : "")));
      if ((ch.upAll || 0) > (ch.up || []).length) L.push("  (+" + (ch.upAll - ch.up.length) + " more upstreams)");
      L.push("  Seen in public routing data (RIPE, PeeringDB)."); L.push(""); }
    if (data.vs) { L.push(data.vs); L.push(""); }
    (data.paths || []).forEach(p => { L.push("Path to " + p.target + (data.at ? " (" + data.at + ")" : ""));
      p.hops.forEach(h => L.push("  " + h.n + "  " + (h.ip && !hide ? h.ip + "  " : "") + (h.city || h.cc || "") + (h.as ? "  AS" + h.asn + " " + h.as : "") + (num(h.ms) ? "  " + Math.round(h.ms) + " ms" : "  *")));
      if (p.worst) L.push("  " + p.worst); if (p.change) L.push("  " + p.change); });
    const t = L.join("\n"); (navigator.clipboard ? navigator.clipboard.writeText(t) : Promise.reject()).then(() => { $("#wCopy").textContent = "Copied"; setTimeout(() => $("#wCopy").textContent = "Copy as text", 1500); }, () => {}); }

  /* a sample for the website (no app, no lookups): documentation addresses and networks only */
  const SAMPLE = {kind: "world", at: "", online: true, me: {city: "Ottawa", cc: "CA", lat: 45.42, lon: -75.7, label: "You"}, isp: {asn: "64500", name: "Example ISP"},
    paths: [{target: "example.org", worst: "Most delay is added between New York and London (+68 ms)", change: "", old: [], nets: [{asn: "64500", name: "Example ISP", hops: 3, ix: ""}, {asn: "64501", name: "Example Transit", hops: 4, ix: "an exchange in Toronto"}, {asn: "64502", name: "Example Host", hops: 2, ix: ""}], rpki: "valid", prefix: "203.0.113.0/24",
      hops: [{n: 1, ip: "192.168.1.1", conf: "near", ms: 1}, {n: 2, ip: "198.51.100.1", city: "Ottawa", cc: "CA", lat: 45.42, lon: -75.7, conf: "city", ms: 4, add: 3, asn: "64500", as: "Example ISP"},
        {n: 3, ip: "198.51.100.9", city: "Toronto", cc: "CA", lat: 43.65, lon: -79.38, conf: "ix", ms: 9, add: 5, asn: "64501", as: "Example Transit", ix: "an exchange in Toronto"}, {n: 4, ip: "198.51.100.17", city: "New York", cc: "US", lat: 40.71, lon: -74.01, conf: "city", ms: 19, add: 10, asn: "64501", as: "Example Transit"},
        {n: 5, ip: "", conf: ""}, {n: 6, ip: "198.51.100.33", city: "London", cc: "GB", lat: 51.51, lon: -0.13, conf: "city", ms: 87, add: 68, asn: "64501", as: "Example Transit"}, {n: 7, ip: "203.0.113.10", city: "London", cc: "GB", lat: 51.51, lon: -0.13, conf: "est", ms: 88, add: 1, asn: "64502", as: "Example Host"}]}],
    provider: {asn: "64500", name: "Example ISP", updates: 3, nb: [{asn: "64501", name: "Example Transit", type: "left", power: 40}, {asn: "64503", name: "Another Transit", type: "left", power: 22}, {asn: "64504", name: "A peer", type: "uncertain", power: 8}], ix: [{name: "Toronto exchange", city: "Toronto", cc: "CA", lat: 43.65, lon: -79.38}, {name: "Ottawa exchange", city: "Ottawa", cc: "CA", lat: 45.42, lon: -75.7}]},
    conns: {state: "off"},
    chain: {state: "ok", home: {pc: {kind: "laptop", ip: "192.168.1.20", link: "wifi"}, router: {ip: "192.168.1.1", name: "Your router", ms: 1}, devices: [{name: "Phone", kind: "phone", here: true}, {name: "TV", kind: "tv", here: false}], more: 0},
      isp: {asn: "64500", name: "Example ISP", prefix: "198.51.100.0/24", rpki: "valid", hop: "198.51.100.1", host: "", ms: 4, top: false},
      up: [{asn: "64501", name: "Example Transit", power: 40, top: false, up: [{asn: "64510", name: "Example Tier 1", power: 90, top: true}, {asn: "64511", name: "Another Tier 1", power: 70, top: true}], upAll: 2},
           {asn: "64503", name: "Another Transit", power: 22, top: false, up: [{asn: "64510", name: "Example Tier 1", power: 90, top: true}], upAll: 1}], upAll: 2}};
  return {open, close, SAMPLE};
})();
