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
  function show(pic, w, line, at) {
    var src = "/img/widgets/" + pic + ".webp";
    win.setAttribute("data-w", w); desk.setAttribute("data-at", at || "br"); say.textContent = line || "";
    if (img.getAttribute("src") === src) return;
    if (reduce) { img.src = src; return; }
    img.classList.add("out");
    setTimeout(function () { img.src = src; img.onload = function () { img.classList.remove("out"); img.onload = null; }; }, 180);
  }
  function press(k) { document.querySelectorAll(".looks [data-l]").forEach(function (b) { if (b.getAttribute("data-l") !== "again") b.setAttribute("aria-pressed", b.getAttribute("data-l") === k ? "true" : "false"); }); }
  function play() {
    clearTimeout(timer); played = true; press("every");
    var i = 0;
    (function step() {
      if (i >= run.length) { timer = setTimeout(function () { say.textContent = ""; }, 2600); return; }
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
  if ("IntersectionObserver" in window) {
    var io = new IntersectionObserver(function (es) { if (es[0].isIntersecting && !played) { io.disconnect(); play(); } }, { threshold: 0.5 });
    io.observe(desk);
  }
})();

/* The world right now: one look at the Live service when the card comes into view - outages (IODA), the most
   targeted countries (Cloudflare Radar) and this week's commodity prices (Bank of Canada). Nothing is sent but the asks. */
(function () {
  "use strict";
  var card = document.querySelector(".wcard[data-api]");
  if (!card || !window.fetch) return;
  var API = card.getAttribute("data-api"), asked = false;
  function esc(s) { return String(s).replace(/[&<>"]/g, function (c) { return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[c]; }); }
  function get(p) { return fetch(API + p).then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); }); }
  function rows(k, list) {
    var ol = card.querySelector('[data-k="' + k + '"] ol');
    if (!list.length) { ol.innerHTML = ""; return; }
    var top = Math.max.apply(null, list.map(function (x) { return x.v; })) || 1;
    ol.innerHTML = list.map(function (x) {
      return '<li><span class="wl">' + esc(x.n) + '</span><span class="wn">' + esc(x.t) + '</span><i class="pb"><i style="width:' +
        Math.max(6, Math.round(x.v / top * 100)) + '%"></i></i></li>';
    }).join("");
  }
  function hours(m) { return m >= 1440 ? Math.round(m / 1440) + "d" : m >= 60 ? Math.round(m / 60) + "h" : Math.max(1, Math.round(m)) + "m"; }
  function outages(d) {
    var c = (d.countries && d.countries.list) || [];
    card.querySelector('[data-k="out"] .wbig b').textContent = c.length;
    rows("out", c.slice().sort(function (a, b) { return (b.sc || 0) - (a.sc || 0); }).slice(0, 3).map(function (e) {
      return { n: e.n, t: hours(e.m || 0), v: e.sc || 1 };
    }));
  }
  function attacks(d) {
    var t = (d.radar && d.radar.target) || [];
    rows("atk", t.slice(0, 3).map(function (e) { return { n: e.name, t: Math.round(e.pct) + "%", v: e.pct }; }));
  }
  var UP = '<svg viewBox="0 0 10 10" aria-hidden="true"><path d="M5 1l4 7H1z" fill="currentColor"/></svg>',
      DN = '<svg viewBox="0 0 10 10" aria-hidden="true"><path d="M5 9L1 2h8z" fill="currentColor"/></svg>';
  function commodities(d) {
    var s = (d.idx && d.idx.s) || {};
    [].forEach.call(card.querySelectorAll('[data-k="com"] li[data-c]'), function (li) {
      var v = (s[li.getAttribute("data-c")] || []).filter(function (x) { return x != null; }), b = li.querySelector(".wv");
      if (v.length < 2) { b.textContent = "-"; return; }
      var p = (v[v.length - 1] / v[v.length - 2] - 1) * 100;
      b.className = "wv " + (p >= 0 ? "up" : "dn");
      b.innerHTML = (p >= 0 ? UP : DN) + Math.abs(p).toFixed(1) + "%";
    });
  }
  function miss(k) {   /* a source that didn't answer shows a dash, not a spinner forever */
    [].forEach.call(card.querySelectorAll('[data-k="' + k + '"] .wl, [data-k="' + k + '"] .wv, [data-k="' + k + '"] .wbig b'), function (e) {
      if (e.textContent === "\u2026") e.textContent = "-";
    });
    card.setAttribute("data-s", "off");
  }
  function ask() {
    if (asked) return; asked = true;
    get("/outages").then(outages).catch(function () { miss("out"); });
    get("/threats").then(attacks).catch(function () { miss("atk"); });
    get("/markets").then(commodities).catch(function () { miss("com"); });
  }
  if ("IntersectionObserver" in window) {
    var io = new IntersectionObserver(function (es) { if (es[0].isIntersecting) { io.disconnect(); ask(); } }, { rootMargin: "200px" });
    io.observe(card);
  } else ask();
})();
