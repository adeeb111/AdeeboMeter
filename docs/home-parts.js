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
