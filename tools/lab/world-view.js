/* "My internet" (1.1.8, plan section L): the world map view of the Network Lab. The app traces, places and looks up;
   this only draws what it was handed (AM_VIEWS.world) - the page never fetches anything (connect-src 'none').
   One canvas, redrawn only when something moves (pan, zoom, a layer switched) - nothing runs while you just look.
   Built into lab.html by tools/lab/build.py with world-data.js (countries) and world-cables.js (main undersea cables). */
const AMWorld = (function () {
  "use strict";
  const $ = s => document.querySelector(s);
  let data = null, shapes = null, cv, ctx, view = {cx: 0, cy: 20, z: 1}, dirty = false, hover = null, pins = [], layers = {countries: true, cables: true, sats: true, path: true, path2: true, provider: true, apps: true}, hideIps = false, sample = false;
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
        if (i === 1 && data.sat) continue;   /* the space part is drawn as dish, satellite and far end, never as a line on the ground */
        const est = b.h.conf === "est" || b.h.conf === "country" || a.h.conf === "est" || a.h.conf === "country";
        const st = b.h.st === "bad" ? k.red : b.h.st === "warn" ? k.amber : col;
        seg(c, a.at, b.at, {col: st, w: (st === col ? 2.2 : 3) * dpr, dash: est ? [7 * dpr, 6 * dpr] : null}); }
      pts.forEach((q, i) => { const [px, py] = toScreen(q.at[0], q.at[1]), last = i === pts.length - 1, r = (q.me || last ? 6 : 4.5) * dpr;
        c.beginPath(); c.arc(px, py, r, 0, 7); c.fillStyle = q.me ? k.ink : last ? col : k.bar; c.fill(); c.lineWidth = 2 * dpr; c.strokeStyle = q.h.st === "bad" ? k.red : q.h.st === "warn" ? k.amber : col; c.stroke();
        const lab = q.me ? (data.vpn ? "VPN exit" : data.sat ? "" : "You") : last ? p.target : (q.h.city || ""); if (lab && view.z >= (last || q.me ? 1 : 2.2)) { c.font = "700 " + Math.round(12 * dpr) + "px Barlow, 'Segoe UI', system-ui, sans-serif"; c.textAlign = "left"; c.fillStyle = k.ink; c.fillText(lab, px + r + 4 * dpr, py - r - 2 * dpr); }
        pins.push({x: px, y: py, r: r + 3 * dpr, tip: tipOf(q, p)}); }); });
    /* satellite (L9): your dish, the satellite above, the far end - two beams, no ground line */
    if (data.sat && layers.path) { const p0 = (data.paths || [])[0], pts = p0 ? pathPoints(p0) : []; const far = pts.length > 1 ? pts[1] : pts[0];
      if (far) { const [fx, fy] = toScreen(far.at[0], far.at[1]), dx = fx - 70 * dpr, dy = fy + 6 * dpr, sx = fx - 35 * dpr, sy = fy - 80 * dpr;
        [[dx, dy - 8 * dpr, sx, sy + 10 * dpr], [sx, sy + 10 * dpr, fx, fy - 7 * dpr]].forEach(([a, b, cx2, cy2]) => { c.beginPath(); c.moveTo(a, b); c.lineTo(cx2, cy2); c.strokeStyle = k.blue; c.setLineDash([3 * dpr, 4 * dpr]); c.lineWidth = 1.8 * dpr; c.stroke(); c.setLineDash([]); });
        glyph(c, "dish", dx, dy, 22 * dpr, k.ink); glyph(c, "sat", sx, sy, 26 * dpr, k.blue);
        c.font = "600 " + Math.round(11 * dpr) + "px Barlow, 'Segoe UI', system-ui, sans-serif"; c.textAlign = "center"; c.fillStyle = k.sub; c.fillText(data.sat.name + " · " + data.sat.label, sx, sy - 22 * dpr); c.fillText("Your dish", dx, dy + 22 * dpr);
        pins.push({x: sx, y: sy, r: 16 * dpr, tip: data.sat.name + "\n" + data.sat.label + "\nA symbol - nobody outside the provider can see which satellite or ground station carried your traffic."}); } }
    /* hover card */
    if (hover) { const lines = hover.tip.split("\n"); c.font = "600 " + Math.round(12 * dpr) + "px Barlow, 'Segoe UI', system-ui, sans-serif"; const pad = 8 * dpr, lh = 16 * dpr;
      const w = Math.max(...lines.map(l => c.measureText(l).width)) + pad * 2, h = lines.length * lh + pad * 1.4; let x = hover.x + 14 * dpr, y = hover.y + 10 * dpr; if (x + w > W) x = hover.x - w - 14 * dpr; if (y + h > H) y = H - h - 4;
      c.fillStyle = k.bar; c.strokeStyle = k.line; c.lineWidth = dpr; c.beginPath(); c.roundRect ? c.roundRect(x, y, w, h, 8 * dpr) : c.rect(x, y, w, h); c.fill(); c.stroke();
      c.textAlign = "left"; c.textBaseline = "top"; lines.forEach((l, i) => { c.fillStyle = i ? k.sub : k.ink; c.fillText(l, x + pad, y + pad * 0.7 + i * lh); }); c.textBaseline = "middle"; }
  }
  function tipOf(q, p){ if (q.me) return (data.me.label || "You") + (data.me.city ? "\n" + data.me.city : "") + "\nPlaced from where your public address is registered - a guess, not your street.";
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
    if (!data.online && !sample) h += "<p class=\"wNote\">Online lookups were off, so hops are placed from router names only. Turn them on (Settings, or <b>lab world &lt;address&gt; --online</b>) for networks, exchanges and peers.</p>";
    P.forEach((p, i) => { h += "<h3><i class=\"wDot\" style=\"background:" + (i ? "var(--purple)" : "var(--blue)") + "\"></i>To " + esc(p.target) + "</h3>";
      if (p.change) h += "<p class=\"wWarn\">" + esc(p.change) + "</p>";
      if (p.worst) h += "<p>" + esc(p.worst) + "</p>";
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
      h += "<p class=\"wFine\">Seen in public routing data - private peering often isn't, so this is the least it has, not all.</p>"; }
    const cn = data.conns; if (cn) h += "<h3>Where your PC is talking</h3><p>" + (cn.state === "off" ? "Off. Switch on the registries' country lists in Settings (about 15 MB a month, nothing about your PC is sent) to see the countries your apps talk to." : cn.state === "downloading" ? "Getting the country lists - open the map again in a minute." : !cn.list.length ? "No outside connections right now." : "Green circles: " + cn.list.length + " countries, sized by connections. Hover one for the apps.") + "</p>";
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
    cv.addEventListener("wheel", e => { e.preventDefault(); const [x, y] = pos(e); zoomAt(e.deltaY < 0 ? 1.25 : 0.8, x, y); }, {passive: false});
    cv.addEventListener("pointerdown", e => { cv.setPointerCapture(e.pointerId); ptr.set(e.pointerId, pos(e)); last = pos(e); if (ptr.size === 2) { const [a, b] = [...ptr.values()]; pinch = Math.hypot(a[0] - b[0], a[1] - b[1]); } });
    cv.addEventListener("pointermove", e => { const p = pos(e);
      if (ptr.has(e.pointerId)) { ptr.set(e.pointerId, p);
        if (ptr.size === 2) { const [a, b] = [...ptr.values()], d = Math.hypot(a[0] - b[0], a[1] - b[1]); if (pinch) zoomAt(d / pinch, (a[0] + b[0]) / 2, (a[1] + b[1]) / 2); pinch = d; return; }
        const s = scale(); view.cx -= (p[0] - last[0]) / s; view.cy += (p[1] - last[1]) / s; clamp(); last = p; hover = null; redraw(); return; }
      const hit = pins.find(q => Math.hypot(q.x - p[0], q.y - p[1]) <= q.r) || null; if (hit !== hover) { hover = hit ? {x: hit.x, y: hit.y, tip: hit.tip} : null; cv.style.cursor = hit ? "pointer" : "grab"; redraw(); } });
    const up = e => { ptr.delete(e.pointerId); if (ptr.size < 2) pinch = 0; }; cv.addEventListener("pointerup", up); cv.addEventListener("pointercancel", up);
    cv.addEventListener("pointerleave", () => { if (hover) { hover = null; redraw(); } });
    $("#wIn").onclick = () => zoomAt(1.5, cv.width / 2, cv.height / 2); $("#wOut").onclick = () => zoomAt(1 / 1.5, cv.width / 2, cv.height / 2);
    $("#wFit").onclick = () => { fit(); redraw(); }; $("#wWorld").onclick = () => { view = {cx: 0, cy: 20, z: 1}; redraw(); };
    $("#wClose").onclick = close; $("#wPng").onclick = png; $("#wCopy").onclick = copy;
    $("#wHide").onchange = e => { hideIps = e.target.checked; redraw(); };
    document.querySelectorAll("#wLayers input").forEach(i => i.onchange = () => { layers[i.dataset.l] = i.checked; redraw(); });
    addEventListener("resize", () => { if (document.body.classList.contains("world")) size(); });
    addEventListener("keydown", e => { if (!document.body.classList.contains("world")) return; if (e.key === "Escape") close(); else if (e.key === "+" || e.key === "=") zoomAt(1.5, cv.width / 2, cv.height / 2); else if (e.key === "-") zoomAt(1 / 1.5, cv.width / 2, cv.height / 2); });
  }
  let onClose = null;
  function open(d, isSample, back){
    data = d; sample = !!isSample; onClose = back; decode(); cv = $("#wCanvas"); ctx = cv.getContext("2d"); wire();
    document.body.classList.add("world"); $("#wTitle").textContent = sample ? "My internet (sample)" : "My internet" + (d.at ? " · " + d.at : "");
    $("#wL2").parentNode.hidden = !(d.paths && d.paths.length > 1); $("#wLp").parentNode.hidden = !d.provider; $("#wLa").parentNode.hidden = !(d.conns && d.conns.list);
    side(); requestAnimationFrame(() => { size(); fit(); redraw(); });
  }
  function close(){ document.body.classList.remove("world"); data = null; hover = null; if (onClose) onClose(); }
  /* L8 share: a picture (addresses hidden unless you untick it) and a short text summary - nothing is uploaded */
  function png(){ const was = hideIps; hideIps = $("#wHide").checked; hover = null; paint();
    const k = C(), c = ctx, d = window.devicePixelRatio || 1; c.font = "600 " + Math.round(12 * d) + "px Barlow, 'Segoe UI', system-ui, sans-serif"; c.textAlign = "left"; c.fillStyle = k.sub;
    c.fillText("AdeeboMeter · My internet" + (data.at ? " · " + data.at : "") + " · places are estimates", 12 * d, cv.height - 14 * d);
    cv.toBlob(b => { if (!b) return; const a = document.createElement("a"); a.href = URL.createObjectURL(b); a.download = "my-internet.png"; a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 4000); hideIps = was; redraw(); }, "image/png"); }
  function copy(){ const hide = $("#wHide").checked, L = [];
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
    conns: {state: "off"}};
  return {open, close, SAMPLE};
})();
