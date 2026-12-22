/* The simulated AdeeboMeter on the home page. Loaded on the first click. Nothing here reads the visitor's device
   or calls the network: every number below is made up. No timer runs unless a check is walking the five dots. */
(function () {
  "use strict";
  /* the words come in the page's language (locale-messages.js, keyed by the English) */
  var L = window.AdeeboMeterLocale;
  function t(k, v) { var s = L ? L.t(k) : k; return v ? s.replace(/\{(\w+)\}/g, function (x, n) { return v[n]; }) : s; }
  function esc(s) { return String(s).replace(/[&<>"]/g, function (c) { return "&#" + c.charCodeAt(0) + ";"; }); }
  function sig(n) { return t("signal {n}%", { n: n }); }
  function full(n) { return t("{n}% full", { n: n }); }
  var NAMES = ["PC", "Wi-Fi", t("Provider"), "DNS", t("Internet")];
  var M = [
    { ask: t("The call keeps freezing."), bad: 1, tone: "wa",
      read: ["CPU 14%", sig(31), "", "", ""],
      say: t("Your Wi-Fi signal is weak ({n}%).", { n: 31 }), why: t("Move closer to the router or use a cable."),
      fix: t("Move closer to the router"), good: ["CPU 14%", sig(88), "9 ms", "12 ms", "18 ms"], done: t("The call is clear again.") },
    { ask: t("No website opens."), bad: 3, tone: "no",
      read: ["CPU 9%", sig(86), "9 ms", t("no answer"), ""],
      say: t("Your PC is fine. Names aren't answering."), why: t("Your line works. The service that finds website addresses doesn't."),
      fix: t("Use another DNS server"), good: ["CPU 9%", sig(86), "9 ms", "11 ms", "18 ms"], done: t("Websites open again.") },
    { ask: t("Everything on this PC is slow."), bad: 0, tone: "no",
      read: [full(98), sig(90), "8 ms", "12 ms", "17 ms"],
      say: t("Your drive is nearly full."), why: t("Windows needs free space to work. The internet is fine."),
      fix: t("Clear the old downloads"), good: [full(64), sig(90), "8 ms", "12 ms", "17 ms"], done: t("The PC is quick again.") }
  ];
  var CSS = ".run{flex:1;display:flex;flex-direction:column}" +
    ".scene{flex:1;min-height:196px;border-radius:12px;background:var(--card);color:var(--ink);overflow:hidden;display:flex;flex-direction:column}" +
    ".scene .bar{display:flex;align-items:center;gap:8px;height:36px;padding:0 12px;border-bottom:1px solid var(--line);font-size:15px;color:var(--sub);flex:none}" +
    ".scene .bar i{width:9px;height:9px;border-radius:50%;background:var(--line)}.scene .bar i:last-of-type{margin-inline-end:6px}" +
    ".scene .in{position:relative;flex:1}.scene .in>div{position:absolute;inset:0;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:10px;padding:12px 24px;text-align:center;transition:opacity .2s ease}" +
    ".scene .after{opacity:0}.fixed .scene .after{opacity:1}.fixed .scene .before{opacity:0}" +
    ".scene svg.big{width:64px;height:64px;fill:none;stroke:currentColor;stroke-width:1.6;stroke-linecap:round;stroke-linejoin:round;color:var(--muted)}.scene .after svg.big{color:var(--ok)}" +
    ".scene .cap{font-size:16px;color:var(--sub)}.meterbar{width:min(260px,100%);height:10px;border-radius:99px;background:var(--soft);overflow:hidden}.meterbar b{display:block;height:100%;border-radius:99px;background:var(--bad)}.after .meterbar b{background:var(--ok)}" +
    ".dots{list-style:none;position:relative;display:grid;grid-template-columns:repeat(5,minmax(0,1fr));margin:18px 0 0;padding:0}" +
    ".dots:before{content:'';position:absolute;top:21px;left:10%;right:10%;height:2px;background:rgba(255,255,255,.28)}" +
    ".sim .dots button{position:relative;width:100%;min-height:78px;border:0;background:none;color:#fff;padding:10px 0 4px;font:600 16px 'Barlow SC',sans-serif;border-radius:12px;display:flex;flex-direction:column;align-items:center}" +
    ".dots button:disabled{cursor:default;color:#fff}.dots .d{width:24px;height:24px;border-radius:50%;background:var(--face);box-shadow:inset 0 0 0 2.5px rgba(255,255,255,.75);margin-bottom:7px;transition:background-color .2s ease,box-shadow .2s ease,transform .2s var(--ease-out);display:grid;place-items:center}" +
    ".dots svg{width:15px;height:15px;fill:none;stroke:#0A2A66;stroke-width:3.4;stroke-linecap:round;stroke-linejoin:round;opacity:0;transition:opacity .15s ease}" +
    ".dots .ok .d{background:#5EF2B0}.dots .wa .d{background:#FCD34D}.dots .no .d{background:#FF7A6B}.dots .ok .d,.dots .wa .d,.dots .no .d{box-shadow:inset 0 0 0 0 transparent}.dots .ok svg,.dots .wa svg,.dots .no svg{opacity:1}.dots .now .d{transform:scale(1.18)}" +
    ".dots small{font:500 14px/1.25 'Barlow',sans-serif;color:var(--face-sub);min-height:18px;font-variant-numeric:tabular-nums}.dots .me{box-shadow:inset 0 0 0 1.5px rgba(255,255,255,.55)}" +
    ".talk{margin-top:14px;text-align:center;min-height:92px;transition:opacity .18s ease,transform .18s var(--ease-out)}.talk.swap{opacity:0;transform:translateY(4px);transition-duration:0s}" +
    ".talk h2{font-size:27px;line-height:1.1;margin:0 0 6px;outline:none}.talk p{margin:0;color:var(--face-sub);font-size:17px}" +
    ".sacts{display:flex;gap:10px;justify-content:center;flex-wrap:wrap;margin-top:auto;padding-top:12px;min-height:62px}" +
    ".sim .sacts button,.sim .sacts a{min-height:50px;padding:0 20px;border-radius:12px;border:0;background:#fff;color:#0B3FA8;font-size:17px;font-weight:600;text-decoration:none;display:inline-flex;align-items:center}" +
    ".sim .sacts .q{background:rgba(255,255,255,.13);color:#fff}" +
    ".sim button:focus-visible,.sim a:focus-visible{outline:2px solid #fff;outline-offset:2px}" +
    "@media (max-width:420px){.dots small{font-size:12.5px}.scene{min-height:172px}.talk h2{font-size:24px}}" +
    "@media (prefers-reduced-motion:reduce){.dots .now .d{transform:none}.talk,.talk.swap{transform:none}}";
  var OK = '<path d="M5 12.5l4.5 4.5L19 7.5"/>', BAD = '<path d="M12 5v8M12 18.5v.01"/>';
  function svg(p) { return '<svg class="big" viewBox="0 0 48 48" aria-hidden="true">' + p + "</svg>"; }
  var FACE = '<circle cx="24" cy="17" r="8"/><path d="M8 42c1-10 7-15 16-15s15 5 16 15"/>';
  var SCENES = [
    [t("Video call"), svg(FACE + '<path d="M4 10h8M36 8h9M2 22h9M38 21h7M5 33h6"/>') + '<div class="cap">' + esc(t("Reconnecting...")) + '</div>',
      svg(FACE) + '<div class="cap">' + esc(t("I can hear you now.")) + "</div>"],
    [t("Browser"), svg('<circle cx="24" cy="24" r="17"/><path d="M18 18l12 12M30 18L18 30"/>') + '<div class="cap">' + esc(t("This site can't be reached")) + "</div>",
      svg('<rect x="6" y="8" width="36" height="32" rx="4"/><path d="M6 17h36M13 25h22M13 32h14"/>') + '<div class="cap">' + esc(t("The page is open")) + "</div>"],
    [t("Saving {file}", { file: "holiday-video.mp4" }), '<div class="meterbar"><b style="width:98%"></b></div><div class="cap">' + esc(t("Drive C: {a} GB free of {b} GB", { a: 5, b: 256 })) + "<br>" + esc(t("Not responding")) + "</div>",
      '<div class="meterbar"><b style="width:64%"></b></div><div class="cap">' + esc(t("Drive C: {a} GB free of {b} GB", { a: 92, b: 256 })) + "<br>" + esc(t("Saved")) + "</div>"]
  ];
  var timer = 0, won = {}, right = 0, cur = 0, sim, home;
  function q(s) { return sim.querySelector(s); }
  function talk(h, p, focus) {
    var t = q(".talk"); t.classList.add("swap");
    q(".talk h2").textContent = h; q(".talk p").textContent = p;
    void t.offsetWidth; t.classList.remove("swap");
    if (focus) q(".talk h2").focus({ preventScroll: true });
  }
  function acts(html) { q(".sacts").innerHTML = html; }
  function dot(i, cls, text) {
    var b = sim.querySelectorAll(".dots button")[i];
    ["ok", "wa", "no", "now"].forEach(function (c) { b.classList.remove(c); });
    if (cls) b.classList.add(cls);
    b.querySelector("svg").innerHTML = cls === "ok" ? OK : BAD;
    b.querySelector("small").textContent = text || "";
    b.setAttribute("aria-label", NAMES[i] + (text ? ", " + text : ""));
  }
  function open(m) {
    clearTimeout(timer); cur = m;
    var x = M[m], s = SCENES[m];
    sim.innerHTML = home.bar + '<div class="run"><div class="scene"><div class="bar"><i></i><i></i><i></i>' + esc(s[0]) + '</div><div class="in"><div class="before">' + s[1] + '</div><div class="after" aria-hidden="true">' + s[2] + "</div></div></div>" +
      '<ol class="dots">' + NAMES.map(function (n, i) { return '<li><button type="button" data-g="' + i + '"><span class="d"><svg viewBox="0 0 24 24" aria-hidden="true"></svg></span>' + esc(n) + "<small></small></button></li>"; }).join("") +
      '</ol><div class="talk" aria-live="polite"><h2 tabindex="-1"></h2><p></p></div><div class="sacts"></div></div>';
    q(".sbar span").textContent = (m + 1) + " / " + M.length;
    talk(x.ask, t("Where is the trouble? Tap your guess."), true);
    acts('<button type="button" class="q" data-a="skip">' + esc(t("Just check it")) + "</button>");
  }
  function check(guess) {
    var x = M[cur], bs = sim.querySelectorAll(".dots button"), i = 0;
    bs.forEach(function (b) { b.disabled = true; });
    if (guess >= 0) bs[guess].classList.add("me");
    acts(""); talk(t("Checking..."), t("One dot at a time, from the PC out."), true);
    (function step() {
      if (i > 0) bs[i - 1].classList.remove("now");
      if (i === 5 || x.read[i] === "") { end(guess); return; }
      dot(i, i === x.bad ? x.tone : "ok", x.read[i]); bs[i].classList.add("now");
      i++; timer = setTimeout(step, 380);
    })();
  }
  function end(guess) {
    var x = M[cur], hit = guess === x.bad;
    if (hit && !won[cur]) right++;
    won[cur] = won[cur] || hit;
    talk(x.say, (guess < 0 ? "" : t(hit ? "You found it." : "Good guess, but no.") + " ") + x.why);
    acts('<button type="button" data-a="fix">' + esc(x.fix) + "</button>");
  }
  function fix() {
    var x = M[cur], last = cur === M.length - 1;
    q(".run").classList.add("fixed"); q(".before").setAttribute("aria-hidden", "true"); q(".after").removeAttribute("aria-hidden");
    var me = q(".me"); if (me) me.classList.remove("me");
    for (var i = 0; i < 5; i++) dot(i, "ok", x.good[i]);
    talk(t("All quiet."), x.done + (last ? " " + t("You guessed {a} of {b}.", { a: right, b: M.length }) : ""), true);
    acts(last ? '<a href="#get">' + esc(t("Get it for your PC")) + '</a><button type="button" class="q" data-a="again">' + esc(t("Play again")) + "</button>" : '<button type="button" data-a="next">' + esc(t("Next problem")) + "</button>");
  }
  window.AmTry = function (el, m) {
    if (!home) {
      sim = el; home = { bar: el.querySelector(".sbar").outerHTML };
      var st = document.createElement("style"); st.textContent = CSS; document.head.appendChild(st);
      el.addEventListener("click", function (e) {
        var g = e.target.closest("[data-g]"), a = e.target.closest("[data-a]");
        if (g && !g.disabled) check(+g.getAttribute("data-g"));
        if (!a) return;
        a = a.getAttribute("data-a");
        if (a === "skip") check(-1);
        if (a === "fix") fix();
        if (a === "next") open(cur + 1);
        if (a === "again") { won = {}; right = 0; open(0); }
      });
    }
    open(m);
  };
})();
