// The home page's parts (24 Dec): the gauge tile's buttons, and the corner widget on a desktop. Built by tools/home_parts.py.
(function () {
  "use strict";
  var reduce = matchMedia("(prefers-reduced-motion: reduce)").matches;

  // the tile: one button per part - the needle swings to it and its readings show
  var sim = document.getElementById("sim");
  if (sim) sim.addEventListener("click", function (e) {
    var b = e.target.closest(".ptabs [data-p]"); if (!b) return;
    var k = b.getAttribute("data-p"), ndl = sim.querySelector(".ndl");
    sim.querySelectorAll(".ptabs [data-p]").forEach(function (x) { x.setAttribute("aria-pressed", x === b ? "true" : "false"); });
    sim.querySelectorAll(".pp").forEach(function (p) {
      var on = p.getAttribute("data-k") === k; p.hidden = !on;
      if (on && ndl) ndl.style.transform = "rotate(" + p.getAttribute("data-a") + "deg)";
    });
  });

  // the corner: a look shows that widget; Everyday plays one run of what the corner turns into
  var desk = document.querySelector(".desk"); if (!desk) return;
  var img = desk.querySelector(".dwid"), win = desk.querySelector(".dwin"), say = desk.querySelector(".dsay");
  var run = []; try { run = JSON.parse(desk.getAttribute("data-run")); } catch (e) { run = []; }
  var timer = 0, played = false;
  /* what the window behind it shows - kept dim, so the corner stays the thing to look at */
  var C = { a: "#22314F", b: "#2C3D61", c: "#3B4E7A", g: "#3FA47E", r: "#C9605A", y: "#B89A45", k: "#0B1222" };
  function R(x, y, w, h, f, r) { return '<rect x="' + x + '" y="' + y + '" width="' + w + '" height="' + h + '" rx="' + (r || 3) + '" fill="' + f + '"/>'; }
  function lines(x, y, n, w, gap) { var o = ""; for (var i = 0; i < n; i++) o += R(x, y + i * gap, w[i % w.length], 6, C.b, 3); return o; }
  function person(x, y, s, f) { return '<circle cx="' + x + '" cy="' + (y - 14 * s) + '" r="' + 12 * s + '" fill="' + f + '"/><path d="M' + (x - 24 * s) + "," + (y + 22 * s) + "a" + 24 * s + "," + 22 * s + " 0 0 1 " + 48 * s + ',0z" fill="' + f + '"/>'; }
  var SCREEN = {
    web: R(0, 0, 400, 26, C.a, 0) + R(12, 8, 180, 10, C.b, 5) + R(20, 40, 360, 70, C.b, 6) + R(36, 58, 160, 12, C.c) + R(36, 78, 110, 8, C.a) +
         [0, 1, 2].map(function (i) { return R(20 + i * 124, 124, 112, 92, C.a, 6) + R(30 + i * 124, 134, 92, 40, C.b, 4) + lines(30 + i * 124, 184, 2, [80, 56], 12); }).join(""),
    call: [[0, 0], [1, 0], [0, 1], [1, 1]].map(function (q, i) { var x = 14 + q[0] * 190, y = 10 + q[1] * 104; return R(x, y, 182, 96, i ? C.a : C.b, 6) + person(x + 91, y + 52, 1, i ? C.c : "#4F74C8"); }).join("") +
          R(164, 206, 72, 18, C.a, 9) + '<circle cx="183" cy="215" r="5" fill="' + C.g + '"/><circle cx="217" cy="215" r="5" fill="' + C.r + '"/>',
    down: R(0, 0, 400, 26, C.a, 0) + R(12, 8, 180, 10, C.b, 5) +
          '<g transform="translate(200 112)" fill="none" stroke="' + C.c + '" stroke-width="7" stroke-linecap="round"><path d="M-40,-8a60,60 0 0 1 80,0M-26,8a38,38 0 0 1 52,0"/><circle cx="0" cy="24" r="4" fill="' + C.c + '" stroke="none"/><path d="M-46,-40L46,48" stroke="' + C.r + '"/></g>' +
          R(150, 178, 100, 8, C.b) + R(165, 194, 70, 8, C.a),
    dl: [0.92, 0.64, 0.31, 0.08].map(function (v, i) { var y = 16 + i * 52; return R(14, y, 372, 44, C.a, 6) + R(26, y + 10, 24, 24, C.b, 4) + R(62, y + 10, 140, 7, C.c) + R(62, y + 26, 300, 6, C.b) + R(62, y + 26, 300 * v, 6, i ? "#4F74C8" : C.g); }).join(""),
    chart: R(14, 12, 372, 206, C.a, 6) + [0, 1, 2, 3].map(function (i) { return R(26, 40 + i * 44, 348, 1, C.b, 0); }).join("") +
           [62, 70, 58, 80, 92, 86, 104, 98, 120, 112, 134, 128, 146, 140, 158].map(function (v, i) { var x = 34 + i * 23, up = i % 3 !== 1, h = 14 + (i * 7) % 22; return R(x + 5, 200 - v - 10, 2, h + 20, C.c, 0) + R(x, 200 - v, 12, h, up ? C.g : C.r, 1); }).join(""),
    video: R(0, 0, 400, 230, "#1F4A3A", 0) + '<g fill="none" stroke="#3E7A63" stroke-width="3"><rect x="20" y="20" width="360" height="190"/><path d="M200,20V210"/><circle cx="200" cy="115" r="30"/><rect x="20" y="75" width="40" height="80"/><rect x="340" y="75" width="40" height="80"/></g>' +
           R(14, 12, 120, 22, C.k, 4) + R(22, 19, 30, 8, C.c) + R(60, 19, 18, 8, "#FFFFFF") + R(86, 19, 30, 8, C.c) + '<circle cx="246" cy="98" r="5" fill="#E8EDF7"/>',
    term: R(0, 0, 400, 230, C.k, 0) + ["$ ping 1.1.1.1", "64 bytes  time=12 ms", "64 bytes  time=11 ms", "64 bytes  time=13 ms", "$ tracert example.com", "  1   2 ms  router", "  2   9 ms  provider", "$ _"].map(function (t, i) {
             return '<text x="16" y="' + (28 + i * 25) + '" fill="' + (t[0] === "$" ? "#44649A" : "#34507A") + '" font-family="ui-monospace,Consolas,monospace" font-size="15">' + t + "</text>"; }).join(""),
    wide: R(0, 0, 400, 26, C.a, 0) + (function () { var o = ""; for (var r = 0; r < 9; r++) for (var c = 0; c < 6; c++) o += R(10 + c * 64, 36 + r * 21, 60, 17, r ? (c ? C.a : C.b) : C.c, 2); return o; })()
  };
  var shown = "";
  function screen(w) { if (w === shown) return; shown = w; win.querySelector("b").innerHTML = '<svg viewBox="0 0 400 230" preserveAspectRatio="xMinYMin slice" aria-hidden="true">' + (SCREEN[w] || SCREEN.web) + "</svg>"; }
  screen(win.getAttribute("data-w"));
  function show(pic, w, line, at) {
    screen(w);
    /* a chip is the calm small widget; anything else is the big one it opens into, and folds back from */
    var src = "/img/widgets/" + pic + ".webp", chip = pic.indexOf("chip-") === 0;
    win.setAttribute("data-w", w); desk.setAttribute("data-at", at || "br"); say.textContent = line || "";
    peek = null; img.classList.remove("peek"); swap(pic);
  }
  function swap(pic) {
    var src = "/img/widgets/" + pic + ".webp", chip = pic.indexOf("chip-") === 0;
    if (img.getAttribute("src") === src) return;
    if (reduce) { img.src = src; img.classList.toggle("chip", chip); return; }
    img.classList.add("out");
    setTimeout(function () { img.classList.toggle("chip", chip); img.src = src; img.onload = function () { img.classList.remove("out"); img.onload = null; }; }, 140);
  }
  /* hover (or a tap on a phone) opens the calm chip into the full widget, as in the app; leaving folds it back */
  var peek = null;
  function pic() { return (img.getAttribute("src").match(/([^\/]+)\.webp$/) || [])[1] || ""; }
  function open_() { if (peek || !img.classList.contains("chip")) return; clearTimeout(timer); played = true; peek = pic(); img.classList.add("peek"); swap(peek.replace(/^chip-/, "")); }
  function fold() { if (!peek) return; var p = peek; peek = null; img.classList.remove("peek"); swap(p); }
  img.addEventListener("pointerenter", function (e) { if (e.pointerType === "mouse" && !drag) open_(); });
  img.addEventListener("pointerleave", function (e) { if (e.pointerType === "mouse" && !drag) fold(); });
  function press(k) { document.querySelectorAll(".looks [data-l]").forEach(function (b) { if (b.getAttribute("data-l") !== "again") b.setAttribute("aria-pressed", b.getAttribute("data-l") === k ? "true" : "false"); }); }
  function play() {
    clearTimeout(timer); played = true; press("every");
    var i = 0;
    (function step() {
      if (i >= run.length) { timer = setTimeout(function () { say.textContent = hint; }, 2600); return; }
      var s = run[i++]; show(s[0], s[1], s[2], s[3]);
      timer = setTimeout(step, 2400);
    })();
  }
  document.querySelector(".looks").addEventListener("click", function (e) {
    var b = e.target.closest("[data-l]"); if (!b) return;
    var k = b.getAttribute("data-l");
    if (k === "every" || k === "again") { play(); return; }
    clearTimeout(timer); press(k); show(b.getAttribute("data-img"), b.getAttribute("data-win"), "", "br");
  });
  /* opacity: the same choice the app gives in Settings */
  var op = document.querySelector(".dop input"), opv = document.querySelector(".dop b");
  if (op) op.addEventListener("input", function () { desk.style.setProperty("--op", op.value / 100); opv.textContent = op.value + "%"; });
  /* drag it: it follows the pointer, then glides to the nearest corner, like move mode in the app */
  var hint = (desk.querySelector(".dhint") || {}).textContent || "", drag = null;
  function corner(r, d) {
    var x = r.left + r.width / 2 - d.left, y = r.top + r.height / 2 - d.top;
    return (y < d.height / 2 ? "t" : "b") + (x < d.width / 2 ? "l" : "r");
  }
  img.addEventListener("pointerdown", function (e) {
    if (e.button) return; e.preventDefault();
    clearTimeout(timer); played = true; say.textContent = "";
    drag = { x: e.clientX, y: e.clientY, id: e.pointerId };
    try { img.setPointerCapture(e.pointerId); } catch (x) {}
    img.classList.add("held"); img.style.transition = "none";
  });
  img.addEventListener("pointermove", function (e) {
    if (!drag || e.pointerId !== drag.id) return;
    img.style.transform = "translate(" + (e.clientX - drag.x) + "px," + (e.clientY - drag.y) + "px) scale(1.04)";
  });
  function drop(e) {
    if (!drag || e.pointerId !== drag.id) return;
    var moved = Math.abs(e.clientX - drag.x) + Math.abs(e.clientY - drag.y); drag = null;
    if (moved < 6) { img.classList.remove("held"); img.style.transform = ""; img.style.transition = ""; if (e.pointerType !== "mouse") { if (peek) fold(); else open_(); } return; }
    var a = img.getBoundingClientRect(), to = corner(a, desk.getBoundingClientRect());
    img.classList.remove("held"); img.style.transform = ""; desk.setAttribute("data-at", to);
    var b = img.getBoundingClientRect();
    if (reduce) { img.style.transition = ""; return; }
    img.style.transform = "translate(" + (a.left - b.left) + "px," + (a.top - b.top) + "px)";
    img.getBoundingClientRect();
    img.style.transition = "transform .5s cubic-bezier(.23,1,.32,1)"; img.style.transform = "";
    setTimeout(function () { img.style.transition = ""; }, 520);
  }
  img.addEventListener("pointerup", drop); img.addEventListener("pointercancel", drop);
  if ("IntersectionObserver" in window) {
    var io = new IntersectionObserver(function (es) { if (es[0].isIntersecting && !played) { io.disconnect(); play(); } }, { threshold: 0.5 });
    io.observe(desk);
  }
})();

/* The parts: one button per part shows its question and its pages; a page button opens that page in the demo below */
(function () {
  "use strict";
  var bs = document.querySelectorAll(".ptabs2 button"), ps = document.querySelectorAll(".parts-s .part"), fr = document.querySelector(".pframe iframe");
  if (!fr) return;
  function open(pg) {
    var u = fr.getAttribute("src").split("#")[0] + "#" + pg;
    try { if (fr.contentWindow && fr.contentWindow.location.pathname === "/demo.html") { fr.contentWindow.location.replace(u); return; } } catch (e) {}   /* replace: the page's Back button stays the page's */
    fr.setAttribute("src", u);
  }
  function pick(part, go) {
    [].forEach.call(part.querySelectorAll("[data-go]"), function (x) { x.setAttribute("aria-pressed", x === go ? "true" : "false"); });
    open(go.getAttribute("data-go"));
  }
  [].forEach.call(bs, function (b) {
    b.addEventListener("click", function () {
      var k = b.getAttribute("data-p"), now = null;
      [].forEach.call(bs, function (x) { x.setAttribute("aria-pressed", x === b ? "true" : "false"); });
      [].forEach.call(ps, function (p) { p.hidden = p.getAttribute("data-p") !== k; if (!p.hidden) now = p; });
      if (now) pick(now, now.querySelector("[data-go]"));
    });
  });
  [].forEach.call(ps, function (p) {
    p.addEventListener("click", function (e) { var g = e.target.closest("[data-go]"); if (g) pick(p, g); });
  });
})();

/* The world right now: a world map drawn like the Live page's outage map. When the card comes into view it asks the
   Live service once - outages (IODA), attacks (Cloudflare Radar), commodities (Bank of Canada) - and loads the outline
   (/world-data.js). The two buttons only recolour the countries already drawn. */
(function () {
  "use strict";
  var card = document.querySelector(".wcard[data-api]");
  if (!card || !window.fetch) return;
  var API = card.getAttribute("data-api"), map = card.querySelector(".wmap"), top = card.querySelector(".wtop"),
      tabs = card.querySelectorAll(".wtabs button"), asked = false, L = { con: null, out: null, atk: null }, cur = "con";
  function esc(s) { return String(s).replace(/[&<>"]/g, function (c) { return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[c]; }); }
  function get(p) { return fetch(API + p, { credentials: "omit", referrerPolicy: "no-referrer" }).then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); }); }
  function outline() {
    return new Promise(function (ok, bad) {
      if (window.WORLD) return ok(window.WORLD);
      var s = document.createElement("script"); s.src = "/world-data.js";
      s.onload = function () { try { ok(window.WORLD || (0, eval)("WORLD")); } catch (e) { bad(e); } }; s.onerror = bad; document.head.appendChild(s);
    });
  }
  function draw(W) {   /* the same projection as outmap.js; each country carries its code for recolouring */
    var w = 1000, h = 392, k = w / 360, sy = h / 141, out = "";
    W.forEach(function (c) {
      if (c[0] === "Antarctica") return; var d = "";
      c[4].split(";").forEach(function (ring) { if (!ring) return;   /* a place with no outline */
        var x = 0, y = 0, pts = []; ring.split(" ").forEach(function (q) { var a = q.split(","); x += +a[0]; y += +a[1]; pts.push([x / 10, y / 10]); });
        var wrap = pts.some(function (p, i) { return i && Math.abs(p[0] - pts[i - 1][0]) > 180; });
        [0, wrap ? -360 : null].forEach(function (sh) {
          if (sh === null) return;
          d += pts.map(function (p, i) { var lo = wrap && p[0] < 0 ? p[0] + 360 : p[0]; return (i ? "L" : "M") + ((lo + 180 + sh) * k).toFixed(1) + "," + ((83 - p[1]) * sy).toFixed(1); }).join("") + "Z";
        });
      });
      var lp = xy(c[1], c[2]);
      out += '<path data-c="' + esc(String(c[5] || "").toUpperCase()) + '" data-at="' + lp[0] + "," + lp[1] + '" data-ll="' + c[1] + "," + c[2] + '" d="' + d + '"><title>' + esc(c[0]) + "</title></path>";
    });
    map.innerHTML = '<svg viewBox="0 0 ' + w + " " + h + '" role="img" aria-label="' + esc(card.querySelector("h2").textContent) + '">' + out + "</svg>";
  }
  /* Cloudflare's bigger data centres by airport code: lon, lat (a server not listed just isn't drawn) */
  var COLO = { YYZ: [-79.6, 43.7], YUL: [-73.7, 45.5], YVR: [-123.2, 49.2], YYC: [-114, 51.1], ORD: [-87.9, 42], IAD: [-77.5, 38.9], EWR: [-74.2, 40.7],
    JFK: [-73.8, 40.6], BOS: [-71, 42.4], ATL: [-84.4, 33.6], MIA: [-80.3, 25.8], DFW: [-97, 32.9], IAH: [-95.3, 30], DEN: [-104.7, 39.9],
    PHX: [-112, 33.4], LAX: [-118.4, 33.9], SJC: [-121.9, 37.4], SFO: [-122.4, 37.6], SEA: [-122.3, 47.4], MSP: [-93.2, 44.9], MEX: [-99.1, 19.4],
    GRU: [-46.5, -23.4], EZE: [-58.5, -34.8], SCL: [-70.8, -33.4], BOG: [-74.1, 4.7], LIM: [-77.1, -12], LHR: [-0.5, 51.5], MAN: [-2.3, 53.4],
    DUB: [-6.3, 53.4], CDG: [2.5, 49], AMS: [4.8, 52.3], BRU: [4.5, 50.9], FRA: [8.6, 50], MUC: [11.8, 48.4], ZRH: [8.5, 47.5], MAD: [-3.6, 40.5],
    LIS: [-9.1, 38.8], MXP: [8.7, 45.6], FCO: [12.2, 41.8], VIE: [16.6, 48.1], WAW: [21, 52.2], PRG: [14.3, 50.1], CPH: [12.6, 55.6], ARN: [17.9, 59.7],
    OSL: [11.1, 60.2], HEL: [25, 60.3], IST: [28.8, 41.3], ATH: [23.9, 37.9], DXB: [55.4, 25.3], DOH: [51.6, 25.3], RUH: [46.7, 24.9], CAI: [31.4, 30.1],
    JNB: [28.2, -26.1], CPT: [18.6, -33.9], LOS: [3.3, 6.6], NBO: [36.9, -1.3], BOM: [72.9, 19.1], DEL: [77.1, 28.6], BLR: [77.7, 13.2], MAA: [80.2, 13],
    CCU: [88.4, 22.7], DAC: [90.4, 23.8], KHI: [67.2, 24.9], CMB: [79.9, 7.2], SIN: [104, 1.4], KUL: [101.7, 2.7], BKK: [100.7, 13.7], SGN: [106.7, 10.8],
    HAN: [105.8, 21.2], CGK: [106.7, -6.1], MNL: [121, 14.5], HKG: [113.9, 22.3], TPE: [121.2, 25.1], ICN: [126.4, 37.5], NRT: [140.4, 35.8],
    KIX: [135.2, 34.4], SYD: [151.2, -33.9], MEL: [144.8, -37.7], BNE: [153.1, -27.4], PER: [115.9, -31.9], AKL: [174.8, -37] };
  function xy(lon, lat) { return [((lon + 180) * 1000 / 360).toFixed(1), ((83 - lat) * 392 / 141).toFixed(1)]; }
  var anim = 0, dest = null;
  var ARROW = '<svg class="war" viewBox="0 0 10 10" aria-hidden="true"><path d="M2 5h6M5.5 2.5L8 5 5.5 7.5" fill="none" stroke="currentColor" stroke-width="1.4"/></svg>';
  function km(a, b) {   /* great-circle distance, lon/lat in degrees */
    var r = Math.PI / 180, x = Math.sin((b[1] - a[1]) * r / 2), y = Math.sin((b[0] - a[0]) * r / 2),
        h = x * x + Math.cos(a[1] * r) * Math.cos(b[1] * r) * y * y;
    return 12742 * Math.asin(Math.min(1, Math.sqrt(h)));
  }
  function arc(a, b) {   /* a gentle curve from a to b, lifted by its length */
    var dx = b[0] - a[0], dy = b[1] - a[1], len = Math.sqrt(dx * dx + dy * dy);
    return "Q" + ((a[0] + b[0]) / 2).toFixed(1) + "," + ((a[1] + b[1]) / 2 - Math.min(90, len * 0.25)).toFixed(1) + " " + b[0] + "," + b[1];
  }
  function hops(list) {
    top.innerHTML = list.map(function (r, i) { return (i ? "<li>" + ARROW + "</li>" : "") + '<li><i style="background:var(--blue)"></i>' + esc(r[0]) + (r[1] ? " <span>" + esc(r[1]) + "</span>" : "") + "</li>"; }).join("");
  }
  function paintCon(d) {
    var me = d.country, at = null, col = "var(--blue)", svg = map.querySelector("svg"), old = svg.querySelector(".wlink");
    if (old) old.parentNode.removeChild(old);
    cancelAnimationFrame(anim);
    [].forEach.call(map.querySelectorAll("path[data-c]"), function (p) {
      var c = p.getAttribute("data-c"), on = c === me, to = dest && p === dest;
      p.style.fill = on || to ? col : ""; p.style.fillOpacity = on ? ".75" : to ? ".45" : "";
      if (on) at = p.getAttribute("data-at");
    });
    var sv = COLO[d.colo], route = [[d.org, ""]];
    if (d.colo) route.push([d.colo, d.ms ? d.ms + " ms" : "Cloudflare"]);
    if (!sv) { hops(route); return; }
    var b = xy(sv[0], sv[1]).map(Number), a = at ? at.split(",").map(Number) : b, line = "M" + a[0] + "," + a[1] + (at ? arc(a, b) : "");
    if (dest) {
      var c = dest.getAttribute("data-at").split(",").map(Number), ll = dest.getAttribute("data-ll").split(",").map(Number);
      /* light in fibre is about 200,000 km/s and real paths are rarely straight: a round trip is roughly 1.5 x d/100 ms */
      var more = Math.round(km(sv, ll) / 100 * 1.5), est = card.querySelector(".west");
      line += arc(b, c);
      route.push([dest.querySelector("title").textContent, "\u2248 " + ((d.ms || 0) + more) + " ms " + (est ? est.textContent : "")]);
    }
    svg.insertAdjacentHTML("beforeend", '<g class="wlink"><path class="wln" d="' + line + '"/><circle class="wsv" cx="' + b[0] + '" cy="' + b[1] + '" r="6"/><circle class="wpk" r="5" cx="' + a[0] + '" cy="' + a[1] + '"/></g>');
    hops(route);
    var ln = svg.querySelector(".wln"), pk = svg.querySelector(".wpk"), L0 = ln.getTotalLength();
    if (!dest || !L0) { pk.style.display = "none"; return; }
    /* the packet: one trip, drawing its path behind it (explains the route; no loop) */
    ln.style.strokeDasharray = L0; ln.style.strokeDashoffset = L0;
    var dur = 900 + Math.min(1400, L0 * 1.6), t0 = 0, still = window.matchMedia && matchMedia("(prefers-reduced-motion: reduce)").matches;
    function step(t) {
      if (!t0) t0 = t;
      var q = still ? 1 : Math.min(1, (t - t0) / dur), e = 1 - Math.pow(1 - q, 3), pt = ln.getPointAtLength(L0 * e);
      pk.setAttribute("cx", pt.x.toFixed(1)); pk.setAttribute("cy", pt.y.toFixed(1)); ln.style.strokeDashoffset = (L0 * (1 - e)).toFixed(1);
      if (q < 1) anim = requestAnimationFrame(step); else { ln.style.strokeDasharray = "5 4"; ln.style.strokeDashoffset = ""; }
    }
    anim = requestAnimationFrame(step);
  }
  map.addEventListener("click", function (ev) {
    var p = ev.target.closest && ev.target.closest("path[data-c]");
    if (!p || cur !== "con" || !L.con) return;
    stopTour(); dest = p.getAttribute("data-c") === L.con.country ? null : p; paintCon(L.con);
  });
  /* motion on the map, only while the card is on screen: outages ripple where they are, attacks fly from where they
     start to where they land (picked by each side's share - Radar gives the two lists, not the pairs), and the
     connection view sends a few packets on its own until the visitor taps a country */
  var still = window.matchMedia && matchMedia("(prefers-reduced-motion: reduce)").matches, seen = false, spawn = 0, tourT = [], toured = false;   /* toured: the visitor has tapped, or the tour is up */
  function fx() {
    var svg = map.querySelector("svg"); if (!svg) return null;
    var g = svg.querySelector(".wfx"); if (!g) { svg.insertAdjacentHTML("beforeend", '<g class="wfx"></g>'); g = svg.querySelector(".wfx"); }
    return g;
  }
  function pt(c) { var p = map.querySelector('path[data-c="' + c + '"]'); return p ? p.getAttribute("data-at").split(",").map(Number) : null; }
  function pickW(list) { var sum = 0, r; list.forEach(function (e) { sum += e.v; }); r = Math.random() * sum; for (var i = 0; i < list.length; i++) { r -= list[i].v; if (r <= 0) return list[i]; } return list[0]; }
  function fly() {
    var g = fx(), o = pickW(L.atkO || []), t = pickW(L.atk || []); if (!g || !o || !t || o.c === t.c) return;
    var a = pt(o.c), b = pt(t.c); if (!a || !b) return;
    var el = document.createElementNS("http://www.w3.org/2000/svg", "g");
    el.innerHTML = '<path class="warc" pathLength="100" d="M' + a[0] + "," + a[1] + arc(a, b) + '"/><circle class="whit" cx="' + b[0] + '" cy="' + b[1] + '" r="7"/>';
    g.appendChild(el); setTimeout(function () { if (el.parentNode) el.parentNode.removeChild(el); }, 2600);
  }
  function effects() {
    clearInterval(spawn); spawn = 0;
    var g = fx(); if (!g) return; g.innerHTML = "";
    if (cur === "out" && L.out) {
      L.out.slice(0, 8).forEach(function (e, i) {
        var a = pt(e.c); if (!a) return;
        g.insertAdjacentHTML("beforeend", '<circle class="wring" cx="' + a[0] + '" cy="' + a[1] + '" r="9" style="animation-delay:' + (i * 0.3).toFixed(1) + 's"/><circle class="wcore" cx="' + a[0] + '" cy="' + a[1] + '" r="3.5"/>');
      });
    }
    if (cur === "atk" && L.atk && L.atkO) {
      L.atkO.slice(0, 6).forEach(function (e) { var a = pt(e.c); if (a) g.insertAdjacentHTML("beforeend", '<circle class="worg" cx="' + a[0] + '" cy="' + a[1] + '" r="4"/>'); });
      if (!still && seen) { fly(); spawn = setInterval(fly, 300); }
    }
    if (cur === "con") tour();
  }
  function stopTour() { toured = true; tourT.forEach(clearTimeout); tourT = []; var g = map.querySelector(".wfx"); if (g) g.innerHTML = ""; }
  /* before any tap: packets keep going from the visitor's server to several countries at once */
  function tour() {
    if (toured || !seen || !L.con || !map.firstChild) return;
    var sv = COLO[L.con.colo], g = fx(); if (!sv || !g) return;
    dest = null; paintCon(L.con); g.innerHTML = "";
    var b = xy(sv[0], sv[1]).map(Number), list = [];
    ["GB", "IN", "BR", "JP", "ZA", "AU", "DE"].filter(function (c) { return c !== L.con.country; }).slice(0, 6).forEach(function (c, i) {
      var p = map.querySelector('path[data-c="' + c + '"]'); if (!p) return;
      var a = p.getAttribute("data-at").split(",").map(Number), ll = p.getAttribute("data-ll").split(",").map(Number), d = "M" + b[0] + "," + b[1] + arc(b, a);
      p.style.fill = "var(--blue)"; p.style.fillOpacity = ".35";
      g.insertAdjacentHTML("beforeend", '<path class="wln2" d="' + d + '"/><circle class="wend" cx="' + a[0] + '" cy="' + a[1] + '" r="3.5"/>' +
        (still ? "" : '<circle class="wpk2" r="4"><animateMotion dur="2.4s" begin="' + (i * 0.4).toFixed(1) + 's" repeatCount="indefinite" path="' + d + '"/></circle>'));
      list.push([p.querySelector("title").textContent, "\u2248 " + ((L.con.ms || 0) + Math.round(km(sv, ll) / 100 * 1.5)) + " ms"]);
    });
    hops([[L.con.org, ""], [L.con.colo, L.con.ms ? L.con.ms + " ms" : "Cloudflare"]]);
    top.insertAdjacentHTML("beforeend", "<li>" + ARROW + "</li>" + list.map(function (r) { return '<li><i style="background:var(--blue);opacity:.6"></i>' + esc(r[0]) + " <span>" + esc(r[1]) + "</span></li>"; }).join(""));
  }
  function paint() {
    if (cur === "con") { if (L.con && map.firstChild) { paintCon(L.con); effects(); } return; }
    var old = map.querySelector(".wlink"); if (old) old.parentNode.removeChild(old);
    var d = L[cur], col = cur === "out" ? "var(--red)" : "var(--amber)", hit = {};
    if (!d || !map.firstChild) return;
    /* shaded by rank, not by raw size: the worst few stand out and a small regional outage stays faint (one huge
       outage used to make every other country look the same) */
    d.forEach(function (e, r) { if (!hit[e.c]) hit[e.c] = 0.14 + 0.82 * Math.pow(1 - r / d.length, 3); });
    [].forEach.call(map.querySelectorAll("path[data-c]"), function (p) {
      var v = hit[p.getAttribute("data-c")];
      if (v) { p.style.fill = col; p.style.fillOpacity = (cur === "atk" ? v * 0.55 : v).toFixed(2); }   /* attacks: countries dimmer, so the flights show */
      else { p.style.fill = ""; p.style.fillOpacity = ""; }
    });
    top.innerHTML = d.slice(0, 5).map(function (e) { return '<li><i style="background:' + col + '"></i>' + esc(e.n) + " <span>" + esc(e.t) + "</span></li>"; }).join("");
    effects();
  }
  function age(m) { return m >= 1440 ? Math.round(m / 1440) + "d" : m >= 60 ? Math.round(m / 60) + "h" : Math.max(1, Math.round(m)) + "m"; }
  var UP = '<svg viewBox="0 0 10 10" aria-hidden="true"><path d="M5 1l4 7H1z" fill="currentColor"/></svg>',
      DN = '<svg viewBox="0 0 10 10" aria-hidden="true"><path d="M5 9L1 2h8z" fill="currentColor"/></svg>';
  function commodities(d) {
    var s = (d.idx && d.idx.s) || {};
    [].forEach.call(card.querySelectorAll(".wcom li[data-c]"), function (li) {
      var v = (s[li.getAttribute("data-c")] || []).filter(function (x) { return x != null; }), b = li.querySelector(".wv");
      if (v.length < 2) { b.textContent = "-"; return; }
      var p = (v[v.length - 1] / v[v.length - 2] - 1) * 100;
      b.className = "wv " + (p >= 0 ? "up" : "dn"); b.innerHTML = (p >= 0 ? UP : DN) + Math.abs(p).toFixed(1) + "%";
    });
  }
  function off() { card.setAttribute("data-s", "off"); }
  [].forEach.call(tabs, function (b) {
    b.addEventListener("click", function () {
      cur = b.getAttribute("data-k"); card.setAttribute("data-v", cur);
      [].forEach.call(tabs, function (x) { x.setAttribute("aria-pressed", x === b ? "true" : "false"); });
      paint();
    });
  });
  function ask() {
    if (asked) return; asked = true;
    var w = outline().then(draw).catch(off);
    get("/outages").then(function (d) {
      var c = ((d.countries && d.countries.list) || []).slice().sort(function (a, b) { return (b.sc || 0) - (a.sc || 0); });
      card.querySelector(".wc").textContent = c.length;
      L.out = c.map(function (e) { return { c: String(e.c).toUpperCase(), n: e.n, t: age(e.m || 0), v: e.sc || 1 }; });
    }).catch(function () { card.querySelector(".wc").textContent = "-"; off(); }).then(function () { return w; }).then(paint);
    get("/threats").then(function (d) {
      L.atk = ((d.radar && d.radar.target) || []).map(function (e) { return { c: String(e.cc).toUpperCase(), n: e.name, t: Math.round(e.pct) + "%", v: e.pct }; });
      L.atkO = ((d.radar && d.radar.origin) || []).map(function (e) { return { c: String(e.cc).toUpperCase(), v: e.pct }; });
    }).catch(off).then(function () { return w; }).then(paint);
    get("/me").then(function (d) {   /* this visitor only, never kept by the service; then a short timing to that server */
      L.con = { country: String(d.country || "").toUpperCase(), colo: d.colo || "", org: d.org || "" };
      var t = [], n = 0;
      function one() {
        var a = performance.now();
        return get("/ping?" + (n++) + "-" + Date.now()).then(function () { t.push(performance.now() - a); });
      }
      return one().then(one).then(one).then(one).then(function () {
        t.shift(); t.sort(function (x, y) { return x - y; }); L.con.ms = Math.round(t[1]);
      }, function () {});
    }).catch(off).then(function () { return w; }).then(paint);
    get("/markets").then(commodities).catch(function () { [].forEach.call(card.querySelectorAll(".wv"), function (b) { b.textContent = "-"; }); off(); });
  }
  if ("IntersectionObserver" in window) {
    var io = new IntersectionObserver(function (es) { if (es[0].isIntersecting) { io.disconnect(); ask(); } }, { rootMargin: "300px" });
    io.observe(card);
    new IntersectionObserver(function (es) {   /* motion runs only while the map is on screen */
      seen = es[0].isIntersecting; card.classList.toggle("on", seen);
      var sv = map.querySelector("svg"); if (sv && sv.pauseAnimations) { if (seen) sv.unpauseAnimations(); else sv.pauseAnimations(); }
      if (seen) effects(); else clearInterval(spawn);
    }, { threshold: 0.3 }).observe(card);
  } else { seen = true; ask(); }
})();
