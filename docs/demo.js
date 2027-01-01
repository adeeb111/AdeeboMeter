/* The app demo: AdeeboMeter 2.0 on a simulated PC. Every number is made up; nothing reads the visitor's device and nothing
   is sent anywhere. The menu, words and tools come from the app (tools/demo_data.py). One small timer moves the live
   numbers while the page is visible; everything else is drawn only when it is opened. No comments after code. */
(function () {
  "use strict";
  var W = {}, LANG = "en", D = document, KIT = null, ROWS = {}, root = D.documentElement;
  var EMBED = /[?&]embed=1(&|$)/.test(location.search);
  if (EMBED) root.classList.add("embed");
  var LANGS = [["en", "English"], ["fr", "Français"], ["es", "Español"], ["ar", "العربية"], ["bn", "বাংলা"], ["zh", "简体中文"]];
  function T(s) { var a = arguments, r = W[s] || s; return a.length < 2 ? r : r.replace(/\{(\d)\}/g, function (x, n) { return LANG === "ar" ? "\u2066" + a[+n + 1] + "\u2069" : a[+n + 1]; }); }
  function $(s, e) { return (e || D).querySelector(s); }
  function esc(s) { return String(s).replace(/[&<>"]/g, function (c) { return "&#" + c.charCodeAt(0) + ";"; }); }
  function store(k, v) { try { if (v === undefined) return localStorage.getItem(k); localStorage.setItem(k, v); } catch (e) { return null; } }

  /* the app's own line icons (src/Ui/Kit.cs), on a 24 grid */
  var I = {
    cpe: "M3 13h18v6H3zM6.5 16h.01M10 16h.01M17 16h1.5M8 13l-2-6M16 13l2-6", warn: "M12 3L2 20h20zM12 10v4M12 17h.01", more: "M5 12h.01M12 12h.01M19 12h.01",
    home: "M4 11l8-7 8 7M6 9.5V20h12V9.5M10 14h4v6h-4z", tool: "M5 19l9-9M15.7 11.9A4.5 4.5 0 1 1 20.4 9.8", lab: "M3 3h6v5H3zM15 16h6v5h-6zM6 8v10h9M6 12h12v4",
    shell: "M3 5h18v14H3zM7 9.5l3 2.5-3 2.5M12 15h5", game: "M12 7a9 5.5 0 1 0 0 11a9 5.5 0 0 0 0-11zM8 10.5v4M6 12.5h4M16 11v.01M18 14v.01", outlook: "M3 7.5a4.5 4.5 0 1 1 9 0a4.5 4.5 0 1 1-9 0M9 20h10M13 15.5a4 4.5 0 0 1 8 0a4 4.5 0 0 1-2 4.4M9 20a3.6 3.6 0 0 1 0-7",
    world: "M3 12a9 9 0 1 0 18 0a9 9 0 1 0-18 0M12 3a4 9 0 0 0 0 18a4 9 0 0 0 0-18M3 12h18", time: "M4 12a8 8 0 1 0 16 0a8 8 0 1 0-16 0M12 8v4l3 2", learn: "M2 9l10-4 10 4-10 4zM6 11v2a6 5 0 0 0 12 0v-2",
    search: "M4 10a6 6 0 1 0 12 0a6 6 0 1 0-12 0M14.5 14.5L20 20", back: "M5 12h14M11 6l-6 6 6 6", go: "M9 6l6 6-6 6", down: "M6 9l6 6 6-6", wifi: "M3 9.5a13 13 0 0 1 18 0M6 13a8.5 8.5 0 0 1 12 0M9 16.3a4.3 4.3 0 0 1 6 0M12 19.5v.01", wifioff: "M3 9.5a13 13 0 0 1 18 0M6 13a8.5 8.5 0 0 1 12 0M9 16.3a4.3 4.3 0 0 1 6 0M12 19.5v.01M4 4l16 16",
    shield: "M12 3l8 3-1 7-7 8-7-8-1-7zM8.5 12l2.5 2.5 4.5-5", story: "M3 17.5a2.5 2.5 0 1 0 5 0a2.5 2.5 0 1 0-5 0M16 6.5a2.5 2.5 0 1 0 5 0a2.5 2.5 0 1 0-5 0M7 16c5-4 3-7 9-8.5", dest: "M4 12a8 8 0 1 0 16 0a8 8 0 1 0-16 0M9 12a3 3 0 1 0 6 0a3 3 0 1 0-6 0",
    calc: "M5 3h14v18H5zM8 7h8M9 12v.01M15 12v.01M9 15.5v.01M15 15.5v.01M9 18.8v.01M15 18.8v.01", report: "M14 3H6v18h12V7zM9 12h6M9 16h6", speed: "M3 15a9 9 0 0 1 18 0M12 15l5-5", route: "M4 18a2 2 0 1 0 4 0a2 2 0 1 0-4 0M16 6a2 2 0 1 0 4 0a2 2 0 1 0-4 0M6 16v-5h12V8",
    link: "M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1", lock: "M5 11h14v10H5zM8 11V8a4 4 0 0 1 8 0v3", key: "M3 12.5a3.5 3.5 0 1 0 7 0a3.5 3.5 0 1 0-7 0M10 12.5h11M18 12.5V16", devices: "M3 5h13v9H3zM7 18h5M17 9h4v10h-4z",
    windows: "M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z", traffic: "M4 8h14M15 5l3 3-3 3M20 16H6M9 13l-3 3 3 3", cpu: "M6 6h12v12H6zM9 3v3M12 3v3M15 3v3M9 18v3M12 18v3M15 18v3", ai: "M5 5h14v14H5zM10 2v3M14 2v3M10 19v3M14 19v3M2 10h3M2 14h3M19 10h3M19 14h3M12 9l1 2 2 1-2 1-1 2-1-2-2-1 2-1z",
    question: "M9 8a3 3 0 1 1 3.5 3c-.5.2-.5 1-.5 3M12 18v.01", phone: "M8 3h8v18H8zM11 18h2", call: "M6 4c-3 8 6 17 14 14l-4-3-2 1.5c-2-1-4-3-5-5.5l1-2z", app: "M3 5h18v14H3zM3 9h18", disk: "M3 7h18v10H3zM3 12.5h18M17 15v.01", pin: "M8 7a4 4 0 1 0 8 0a4 4 0 1 0-8 0M12 11v10", plus: "M12 5v14M5 12h14", check: "M5 12.5l5 4.5 9-10",
    star: "M12 3l2.6 6 6.4.5-5 4.2 1.6 6.3-5.6-3.4L6.4 20 8 13.7 3 9.5 9.4 9z", mood: "M3 12a9 9 0 1 0 18 0a9 9 0 1 0-18 0M9 9.5v.01M15 9.5v.01M8 14.5a5 5 0 0 0 8 0", gear: "M8.5 12a3.5 3.5 0 1 0 7 0a3.5 3.5 0 1 0-7 0M12 2.5v3M12 18.5v3M2.5 12h3M18.5 12h3M5.3 5.3l2.1 2.1M16.6 16.6l2.1 2.1M5.3 18.7l2.1-2.1M16.6 7.4l2.1-2.1",
    pc: "M3 4h18v12H3zM9 20h6M12 16v4", mail: "M3 5h18v14H3zM3 6l9 7 9-7", bolt: "M13 3L5 14h6l-1 7 8-11h-6z", play: "M3 5h18v14H3zM10 9l5 3-5 3z", server: "M4 4h16v7H4zM4 13h16v7H4zM8 7.5v.01M8 16.5v.01", chart: "M4 19h16M5 15l5-5 4 3 6-7", flask: "M9 3h6M10 3v6l-6 11h16L14 9V3", fan: "M12 12c0-5 2-8 5-7s1 6-5 7c5 0 8 2 7 5s-6 1-7-5c0 5-2 8-5 7s-1-6 5-7c-5 0-8-2-7-5s6-1 7 5",
    menu: "M4 7h16M4 12h16M4 17h16", x: "M5 5l14 14M19 5L5 19", min: "M4 12h16", max: "M5 5h14v14H5z", dots: "M6 12v.01M12 12v.01M18 12v.01", sun: "M8 12a4 4 0 1 0 8 0a4 4 0 1 0-8 0M12 3v2M12 19v2M3 12h2M19 12h2M5.6 5.6l1.4 1.4M17 17l1.4 1.4M5.6 18.4L7 17M17 7l1.4-1.4", moon: "M19 14.5A8 8 0 0 1 9.5 5a8 8 0 1 0 9.5 9.5z", cam: "M3 7h12v10H3zM15 11l6-3v8l-6-3", mic: "M9 4h6v9H9zM5 11a7 7 0 0 0 14 0M12 18v3", money: "M3 6h18v12H3zM9.5 12a2.5 2.5 0 1 0 5 0a2.5 2.5 0 1 0-5 0"
  };
  function ic(n, c) { return '<svg class="i' + (c ? " " + c : "") + '" viewBox="0 0 24 24" aria-hidden="true"><path d="' + (I[n] || I.dest) + '"/></svg>'; }
  function box(n, c) { return '<span class="ic"' + (c ? ' style="--c:' + c + '"' : "") + ">" + ic(n) + "</span>"; }
  var C = { teal: "#16967A", amber: "#B7791F", red: "#E0484A", blue: "#3A86D8", violet: "#7A6FD8", pink: "#CF4F7C", green: "#2E8B3E", grey: "#6B7785", coral: "#D0582E", ai: "#5B6BD8", sea: "#0E95A2", purple: "#8250DF" };

  /* pieces */
  function dot(l) { return '<i class="d ' + ["ok", "wa", "no", "", "bl"][l] + '"></i>'; }
  function btn(s, act, cls) { return '<button type="button" class="b ' + (cls || "") + '" data-' + act + ">" + esc(s) + "</button>"; }
  function lnk(s, act) { return '<button type="button" class="lk" data-' + act + ">" + esc(s) + " ›</button>"; }
  function chip(s, act, on) { return '<button type="button" class="ch' + (on ? " on" : "") + '" data-' + act + (on === undefined ? "" : ' aria-pressed="' + !!on + '"') + ">" + esc(s) + "</button>"; }
  function chips(list, act, cur) { return list.map(function (x, n) { return chip(x, act + '="' + n + '"', n === cur); }).join(""); }
  function card(h, body, cls, right) { return '<div class="c ' + (cls || "") + '">' + (h ? "<h3>" + h + (right ? '<span class="r">' + right + "</span>" : "") + "</h3>" : "") + body + "</div>"; }
  function grid(n, a, cls) { return '<div class="g g' + n + " " + (cls || "") + '">' + a.join("") + "</div>"; }
  function title(i, c, h, sub, right) { return '<div class="ttl">' + box(i, c) + "<div><h2>" + esc(h) + "</h2>" + (sub ? "<p>" + esc(sub) + "</p>" : "") + '</div><div class="r">' + (right || "") + "</div></div>"; }
  function again() { return '<span class="mu">' + esc(T("Read {0}", T("just now"))) + "</span>" + btn(T("Check again"), "again", "p"); }
  function tile(i, c, h, sub, act, cls, end) { return '<button type="button" class="tl ' + (cls || "") + '" data-' + act + ">" + box(i, c) + "<span><b>" + esc(h) + "</b>" + (sub ? "<span>" + esc(sub) + "</span>" : "") + "</span>" + (end || "") + "</button>"; }
  function bar(p, c) { return '<span class="bar2"><i style="width:' + p + "%" + (c ? ";background:" + c : "") + '"></i></span>'; }
  function kv(k, v, p, c) { return '<div class="kv' + (p === undefined ? " l" : "") + '"><span>' + esc(k) + "</span>" + (p === undefined ? "" : bar(p, c)) + '<b class="num">' + v + "</b></div>"; }
  function num(h, v, sub, l) { return card("", '<p class="mu">' + esc(h) + '</p><p class="big num ' + ["", "wa-t", "no-t"][l || 0] + '">' + v + "</p>" + (sub ? '<p class="mu">' + esc(sub) + "</p>" : ""), "f"); }
  function pill(l, s, i) { return '<span class="pill ' + ["ok", "wa", "no", ""][l] + '">' + dot(l) + (i ? ic(i) : "") + esc(s) + "</span>"; }
  function rows(a) {
    return '<div class="rs">' + a.map(function (r) {
      return r[0] < 0 ? '<div class="hh">' + esc(r[1]) + "</div>" : '<div class="rr">' + dot(r[0] > 2 ? 3 : r[0]) + "<b>" + esc(r[1]) + "</b><p>" + esc(r[2] || "") + "</p>" + (r[3] ? "<small>" + esc(r[3]) + "</small>" : "") + "</div>";
    }).join("") + "</div>";
  }
  function line(sets, w, h, top, extra) {
    return '<svg class="ln" viewBox="0 0 ' + w + " " + h + '" aria-hidden="true"><path d="M0 ' + (h - 1) + "H" + w + '" stroke="var(--line)" fill="none"/>' + (extra || "") + sets.map(function (s) {
      var d = s[0].map(function (v, i) { return (i ? "L" : "M") + (i * w / (s[0].length - 1)).toFixed(1) + " " + (h - 2 - Math.min(1, v / top) * (h - 8)).toFixed(1); }).join("");
      return (s[2] ? '<path d="' + d + "L" + w + " " + h + "L0 " + h + 'Z" fill="' + s[1] + '" opacity=".16"/>' : "") + '<path d="' + d + '" fill="none" stroke="' + s[1] + '" stroke-width="1.7" stroke-linejoin="round" vector-effect="non-scaling-stroke"/>';
    }).join("") + "</svg>";
  }
  /* the same wavy numbers every time */
  function wave(n, base, amp, seed) { var a = [], i; for (i = 0; i < n; i++) a.push(Math.max(0, base + amp * (Math.sin(i * .61 + seed) * .5 + Math.sin(i * 1.73 + seed * 3) * .32 + Math.sin(i * 4.1 + seed) * .18))); return a; }
  function clock(m) { return new Date(2026, 0, 1, Math.floor(m / 60), m % 60).toLocaleTimeString(LANG, { hour: "numeric", minute: "2-digit" }); }
  function day(back, o) { var d = new Date(); d.setDate(d.getDate() - back); return d.toLocaleDateString(LANG, o || { weekday: "short", day: "numeric" }); }

  /* the made-up PC */
  var L = { cpu: 16, mem: 58, gw: 2, net: 18, dns: 9, down: 3.4, up: .6 }, H = { d: wave(40, 9, 8, 2), u: wave(40, 2.5, 2, 5) };
  function live(k) { return '<span data-live="' + k + '">' + show(k) + "</span>"; }
  function show(k) { return k === "down" || k === "up" ? L[k].toFixed(1) : String(Math.round(L[k])); }

  /* sections and pages, in the app's order */
  var SECS = [
    ["home", "home", ["overview", "guide"]], ["check", "world", ["sumnet", "mynet", "break", "outages", "dest"]],
    ["pc", "cpu", ["sumpc", "care", "storage", "hw", "procs", "link"]], ["myapps", "app", ["sumapps", "apps", "startup"]], ["sec", "shield", ["sumsec", "security", "conn", "privacy", "world"]],
    ["time", "time", ["sumtime", "changes", "replay", "doctor"]], ["toolbox", "tool", ["toolbox", "flows"]],
    ["gamer", "game", ["sumgamer", "gamer"]], ["stream", "play", ["sumstream", "strcheck", "stream", "sports"]], ["trade", "traffic", ["sumtrade", "trline", "trade"]], ["ai", "ai", ["sumai", "ai"]],
    ["shell", "shell", ["shell"]], ["lab", "lab", ["lab"]], ["learn", "learn", ["learn", "windows"]], ["calc", "calc", ["calc"]]
  ];
  /* pages with no tab of their own: they open from another page and lead back to it, as in the app */
  var UNDER = { gpu: "hw", health: "care", live: "conn", passport: "apps", secview: "security" };
  /* the side bar, as the app has it: the sections, what the PC is good for, and More, which opens in place */
  var MORE = ["shell", "lab", "learn", "calc"];
  function sideBtn(id) { var x = SECS.filter(function (z) { return z[0] === id; })[0]; return '<button type="button" data-sec="' + id + '">' + ic(x[1]) + esc(secName(id)) + "</button>"; }
  function sideBar() {
    return '<div class="brand" dir="ltr"><img src="/img/logo.svg" alt="">Adeebo<i>Meter</i></div>' + ["home", "check", "pc", "myapps", "sec", "time", "toolbox"].map(sideBtn).join("") + "<small>" + esc(T("Good for")) + "</small>" + ["gamer", "stream", "trade", "ai"].map(sideBtn).join("") +
      '<button type="button" id="mo" data-more aria-expanded="' + !!S.nav + '">' + ic("more") + esc(T("More")) + ic("down", "e") + '</button><div id="ml"' + (S.nav ? "" : " hidden") + ">" + MORE.map(sideBtn).join("") + "</div>";
  }
  function secName(id) { return { home: T("Home"), toolbox: T("Toolbox"), check: T("My Internet"), pc: T("My PC"), myapps: T("My Apps"), sec: T("My Security"), shell: T("Terminal"), lab: T("Lab"), ai: T("AI & Agents"), stream: T("Streaming"), sports: T("Sports"), trade: T("Trading"), gamer: T("Gaming"), time: T("History"), learn: T("Learn"), calc: T("Calculators") }[id]; }
  function pageName(id) {
    if (id.slice(0, 3) === "sum") return T("Summary");
    return { overview: T("Today"), guide: T("What's wrong?"), toolbox: T("Toolbox"), flows: T("My checks"), mynet: T("Internet traffic"), "break": T("Where's the break?"), outages: T("World outages"), dest: T("Check a destination"), care: T("Health"), storage: T("My storage"), health: T("More checks"), gpu: T("Graphics card"), hw: T("Hardware"), doctor: T("Network Doctor"), procs: T("What's running"), link: T("Your Wi-Fi"), live: T("Live capture"),
      apps: T("All apps"), passport: T("Passport"), startup: T("Start-up"), secview: T("What changed"), conn: T("Connections"), privacy: T("Privacy"), security: T("Checkup"), world: T("World"), shell: T("Terminal"), lab: T("Network Lab"), ai: T("Agents"), strcheck: T("Stream check"), stream: T("Your streams"), sports: T("Scores"), trline: T("Your line"), trade: T("Prices"), gamer: T("Your games"), outlook: T("Outlook"), changes: T("What's happened"), replay: T("Replay"), learn: T("Lessons"), windows: T("Inside Windows"), phone: T("Your phone"), settings: T("Settings"), calc: T("Calculators") }[id];
  }
  function secOf(p) { p = UNDER[p] || p; for (var i = 0; i < SECS.length; i++) if (SECS[i][2].indexOf(p) >= 0) return SECS[i]; return null; }
  var cur = "overview", arg = "", S = {}, timers = [];
  function has(p) { return Object.prototype.hasOwnProperty.call(P, p); }
  function later(f, ms) { timers.push(setTimeout(f, ms)); }

  /* apps on the made-up PC: name, letter, colour, size GB, days since used, data MB, publisher */
  var APPS = [["Photo Studio", "P", "#7A6FD8", 21.4, 1, 210, "Example Software"], ["Microsoft Edge", "E", "#0E95A2", 6.1, 0, 5200, "Microsoft"], ["Space Drift", "S", "#D0582E", 48.2, 64, 0, "Example Games"], ["Microsoft Teams", "T", "#5B6BD8", 3.2, 0, 2100, "Microsoft"], ["Video Editor", "V", "#CF4F7C", 11.8, 131, 0, "Example Media"], ["Ollama", "O", "#6B7785", 38.5, 0, 40, "Ollama"], ["Music Player", "M", "#2E8B3E", 2.4, 0, 890, "Example Audio"], ["OneDrive", "O", "#3A86D8", .4, 0, 1400, "Microsoft"]];
  function av(a) { return '<span class="av" style="--c:' + a[2] + '">' + a[1] + "</span>"; }
  function used(d) { return d === 0 ? T("today") : T("{0} days ago", d); }

  /* what the problem tiles run: icon, colour, the tool whose example answers it, or a page */
  function problems() {
    return [
      ["world", C.red, T("No internet"), T("Nothing opens"), "@break"], ["bolt", C.amber, T("Internet is slow"), T("Pages take ages"), "feltslow"], ["story", C.red, T("Stops and starts"), T("Works, then doesn't"), "timeline"],
      ["play", C.amber, T("Videos buffer"), T("They stop and spin"), "@stream"], ["wifi", C.red, T("Can't find my Wi-Fi"), T("Not in the list"), "join"], ["server", C.pink, T("One website is broken"), T("Everything else works"), "http"],
      ["phone", C.violet, T("Calls are choppy"), T("Teams, Zoom, WhatsApp"), "teams"], ["game", C.violet, T("My game lags"), T("Ping jumps"), "lag"], ["pc", C.teal, T("My PC is slow"), T("Everything takes long"), "pcwhy"],
      ["disk", C.teal, T("Out of space"), pageName("storage"), "@storage"], ["fan", C.green, T("Loud or hot"), pageName("hw"), "cpuheld"], ["time", C.blue, T("Fine yesterday"), pageName("changes"), "changed"]
    ];
  }

  /* run something: a short progress line, then the rows, one after another */
  function run(host, id, done) {
    var list = null; result(id, function (r) { list = r; });
    host.innerHTML = '<div class="c f mt" role="status"><b>' + esc(T("Checking...")) + '</b><div class="prog"><i style="transform:scaleX(.05)"></i></div></div>';
    var bar = $(".prog i", host), n = 0;
    (function step() {
      if (!host.isConnected) return;
      n++; bar.style.transform = "scaleX(" + Math.min(1, n / 4) + ")";
      if (n < 5 || !list) { if (n > 40) { host.innerHTML = '<p class="su mt">' + esc(T("The demo didn't load. Check your connection and try again.")) + "</p>"; return; } return later(step, 260); }
      host.innerHTML = '<div class="mt">' + rows(list) + "</div>"; if (done) done(host);
    })();
  }

  var P = {};
  /* ---- Home */
  P.overview = function () {
    var on = S.ask, stops = [["pc", T("This PC"), T("Fine")], ["wifi", "Wi-Fi", T("Strong")], ["cpe", T("Router"), T("Fine")], ["world", T("Internet"), T("Fine")]],
      sums = [["world", 0, T("Your internet is working well."), T("My Internet") + "  ·  " + T("It answers quickly and nothing gets lost."), "sumnet"], ["cpu", 1, T("Your PC is fine. One thing is worth a look."), T("My PC") + "  ·  " + pageName("storage"), "sumpc"], ["app", 1, T("{0} apps are worth a look.", 2), T("My Apps"), "sumapps"], ["shield", 1, T("One thing to fix on this PC."), T("My Security"), "sumsec"], ["time", 0, T("A quiet day."), T("History") + "  ·  " + T("No problems seen so far today."), "sumtime"]];
    return '<section class="plate">' + dial(-50) + "<div><h2>" + esc(T("The connection's quiet - but your PC has something for you below.")) + '</h2><div class="way">' + stops.map(function (x) { return '<div><span class="st4">' + ic(x[0]) + "</span><small>" + esc(x[1]) + "</small><b>" + esc(x[2]) + "</b></div>"; }).join("") + "</div></div></section>" +
      '<div class="askr"><button type="button" class="ask" data-ask aria-expanded="' + !!on + '">' + ic("warn") + esc(on ? T("What do you see?") : T("Something feels wrong?")) + ic("down", on ? "arrup" : "") + '</button><button type="button" class="full" data-do="mypc">' + esc(T("Full checkup")) + '</button></div><div id="out"></div>' +
      (on ? grid(3, problems().map(function (x) { return tile(x[0], "", x[2], x[3], x[4][0] === "@" ? 'go="' + x[4].slice(1) + '"' : 'do="' + x[4] + '"'); }), "mt") :
        '<div class="c sums mt">' + sums.map(function (x) { return '<button type="button" class="li" data-go="' + x[4] + '"><span class="ic" style="--c:' + (x[1] ? C.amber : C.green) + '">' + ic(x[0]) + "</span><span><b>" + esc(x[2]) + "</b><small>" + esc(x[3]) + "</small></span>" + ic("go", "e flip") + "</button>"; }).join("") + "</div>") +
      '<button type="button" class="lk det" data-details aria-expanded="' + !!S.det + '">' + esc(S.det ? T("Fewer details") : T("More details")) + ic("down", S.det ? "arrup" : "") + "</button>" + (S.det ? details() : "");
  };
  function details() {
    return '<div class="g g3">' + card(ic("world") + esc(T("My Internet")), '<p class="big num">↓' + live("down") + " ↑" + live("up") + "<small>Mb/s</small></p>" + line([[H.d, "var(--bline)", 1], [H.u, "var(--muted)"]], 300, 60, 20)) +
      card(ic("cpu") + esc(T("My PC")), kv(T("Processor"), live("cpu") + "%", L.cpu) + kv(T("Memory"), live("mem") + "%", L.mem) + kv(T("Disk"), "4%", 4)) +
      card(ic("shield") + esc(T("My Security")), '<p class="big">' + esc(T("{0} to fix", 1)) + "</p>" + lnk(T("Open the checkup"), 'go="security"')) + "</div>" +
      '<div class="mt">' + grid(3, [tile("speed", "", T("Internet speed"), T("Only when you press the button"), 'go="toolbox:speedtest"'), tile("time", "", T("Replay"), T("yesterday") + " · " + clock(1272), 'go="replay"'), tile("outlook", "", T("Outlook"), "", 'go="outlook"')]) + "</div>";
  }
  function dial(a) { return '<svg class="dial" viewBox="0 0 120 76" fill="none" stroke-linecap="round" aria-hidden="true"><g stroke-width="8"><path d="M14 62A46 46 0 0 1 29 31" stroke="#5EF2B0"/><path d="M42 22A46 46 0 0 1 78 22" stroke="#FCD34D"/><path d="M91 31A46 46 0 0 1 106 62" stroke="#FF7A6B"/></g><path d="M60 64V32" stroke="var(--ink)" stroke-width="3.5" transform="rotate(' + a + ' 60 64)"/><circle cx="60" cy="64" r="5.5" fill="var(--ink)"/></svg>'; }
  P.guide = function () {
    var a = [["cpu", C.grey, T("My PC is slow"), T("memory, disk, start-up, crashes"), "pcwhy"], ["shield", C.grey, T("Is my PC healthy and safe?"), T("security, Windows fixes, drive, battery"), "pcsecure"], ["speed", C.amber, T("The internet is slow"), T("Wi-Fi, router, provider, DNS, under load"), "feltslow"], ["wifioff", C.red, T("No internet"), T("link, router, names, the way out"), "@break"], ["call", C.violet, T("Calls freeze"), T("jitter, upload, Wi-Fi, VPN, under load"), "teams"], ["game", C.coral, T("Game lag"), T("game servers, route, Wi-Fi, this PC"), "lag"], ["dest", C.teal, T("A site won't open"), T("name, route, door, lock, answer"), "http"], ["ai", C.ai, T("My AI model is slow"), T("where it runs, and how fast"), "aiwhy"], ["windows", C.grey, T("It broke after an update"), T("updates, drivers, crashes"), "changed"], ["wifioff", C.red, T("I keep disconnecting"), T("Today's drops and what came just before"), "timeline"], ["lock", C.green, T("Works at home, not on VPN or at work"), T("Overlaps, proxy, VPN names, MTU"), "overlap"], ["check", C.blue, T("Everything"), T("all of the above, once (no speed test)"), "mypc"]];
    return title("question", "", T("What's wrong?"), T("Pick what it feels like - I check it step by step.")) + '<div id="out" class="mb"></div>' + grid(3, a.map(function (x) { return tile(x[0], x[1], x[2], x[3], x[4][0] === "@" ? 'go="' + x[4].slice(1) + '"' : 'do="' + x[4] + '"'); }));
  };

  /* ---- Toolbox: the app's whole tool list, each with the app's own example result */
  /* the tool names, and one question's results, are fetched the first time they are needed */
  var wait = null;
  function kit(then) {
    if (KIT) return then(); if (wait) { wait.push(then); return; } wait = [then];
    function done() { KIT = window.DEMO_TOOLS; var w = wait; wait = null; if (KIT) w.forEach(function (f) { f(); }); }
    script("/demo/tools.js", function () { if (LANG === "en") done(); else more(done); }, function () { wait = null; });
  }
  function more(then) { script("/demo/" + LANG + "-tools.js", function () { var k, n = window.DEMO_WORDS; for (k in n) W[k] = n[k]; then(); }, then); }
  function result(id, then) { kit(function () { var q = qOf(id)[0]; if (ROWS[q]) return then(ROWS[q][id]); script("/demo/r-" + q + ".js", function () { ROWS[q] = window.DEMO_ROWS; then(ROWS[q][id]); }); }); }
  function results(ids, then) { var out = [], n = ids.length; ids.forEach(function (id, i) { result(id, function (r) { out[i] = r; if (!--n) then(out); }); }); }
  var QC = { reach: ["dest", C.teal], slow: ["speed", C.amber], path: ["route", C.red], lan: ["devices", C.blue], join: ["wifi", C.violet], keys: ["key", C.pink], cert: ["lock", C.green], win: ["windows", C.grey], lab: ["traffic", C.coral], pc: ["pc", C.blue], hw: ["cpu", C.purple], calc: ["calc", C.coral], game: ["game", C.red], time: ["time", C.teal], report: ["report", C.grey], fun: ["mood", C.pink] };
  function qOf(id) { return KIT.q.filter(function (q) { return q[2].indexOf(id) >= 0; })[0]; }
  function toolTile(id) { var q = qOf(id), l = QC[q[0]], t = KIT.t[id]; return tile(l[0], l[1], T0(t[0]), TD(t[1]), 'go="toolbox:' + id + '"'); }
  function T0(s) { return W[s] || s; }
  /* a description the app has only in English is left out of the other languages */
  function TD(s) { return W[s] || (LANG === "en" ? s : ""); }
  P.toolbox = function (a) {
    if (KIT.t[a]) return toolPage(a);
    var qs = a && a[0] === "=" ? a.slice(1) : "", all = Object.keys(KIT.t).length;
    return title("tool", "", T("Toolbox"), T("{0} tools", all)) + '<div class="row mb"><input class="in" id="tq" placeholder="' + esc(T("Go to a tool - type ping, DNS, certificate, port, Wi-Fi...")) + '" aria-label="' + esc(T("Toolbox")) + '" style="max-width:none"></div><div class="side2"><nav aria-label="' + esc(T("By question")) + '"><button type="button" class="' + (qs ? "" : "on") + '" data-go="toolbox">' + esc(T("All tools")) + "<i>" + all + "</i></button>" +
      KIT.q.map(function (q) { return '<button type="button" class="' + (qs === q[0] ? "on" : "") + '" data-go="toolbox:=' + q[0] + '">' + esc(T0(q[1])) + "<i>" + q[2].length + "</i></button>"; }).join("") + '</nav><div id="tl">' + toolList(qs, "", 2) + "</div></div>";
  };
  function toolList(qs, find, only) {
    var f = find.toLowerCase(), out = "", n = 0;
    KIT.q.forEach(function (q) {
      if (qs && q[0] !== qs || only && n >= only) return;
      var ids = q[2].filter(function (id) { var t = KIT.t[id]; return !f || (id + " " + t[0] + " " + t[1] + " " + T0(t[0]) + " " + T0(t[1])).toLowerCase().indexOf(f) >= 0; });
      if (ids.length && ++n) out += '<p class="mb mt"><b>' + esc(T0(q[1])) + '</b> <span class="mu">' + ids.length + "</span></p>" + grid(2, ids.map(toolTile));
    });
    if (only && !qs && n >= only && n < KIT.q.length) out += '<div id="rest" data-n="' + n + '"></div>';
    return out || '<p class="su">' + esc(T("Nothing found")) + "</p>";
  }
  function toolPage(id) {
    var t = KIT.t[id], q = qOf(id), l = QC[q[0]], inp = t[2] ? t[2].split("|") : [], val = t[3].split("|");
    return '<div class="row mb">' + '<button type="button" class="b" data-go="toolbox:=' + q[0] + '">' + ic("back", "flip") + esc(T0(q[1])) + "</button></div>" + title(l[0], l[1], T0(t[0]), TD(t[1])) + '<form id="tf" class="row" style="align-items:end">' + inp.map(function (x, n) { return '<label style="flex:1 1 160px;max-width:300px"><span class="mu">' + esc(T0(x)) + '</span><input class="in" value="' + esc(val[n] || "") + '"></label>'; }).join("") + '<button class="b p">' + esc(T("Run")) + '</button></form><div id="out"></div><p class="mu mt">' + esc(T("Made-up data - nothing is sent.")) + "</p>";
  }
  P.calc = function () { return title("calc", C.coral, T("Calculators"), "") + '<div id="tl">' + toolList("calc", "") + "</div>"; };
  P.flows = function () {
    var on = S.flow || (S.flow = { 0: 1 }), a = [["time", T("Morning health"), T("Internet, PC, storage and security in one report."), T("Every day at {0}", clock(480))], ["report", T("Weekly provider report"), T("Your provider's week: dropouts, delay and speed."), T("Every week")], ["game", T("Game ready"), T("Delay, loss and what runs in the background."), T("When a game starts")], ["call", T("Call ready"), T("Internet, Teams' path and your headset before a call."), T("When a call starts")], ["disk", T("Storage guard"), T("Free space, and what grew since yesterday."), T("Every day at {0}", clock(1200))], ["lock", T("VPN before and after"), T("Delay and loss with the VPN, and whether it's the slow part."), T("When a VPN connects")], ["route", T("Lag spike"), T("Right after a lag spike: the path, the delay and what else is busy."), T("When a game lags")], ["world", T("Why did it drop?"), T("Router, internet and names right after a dropout."), T("When the internet drops")]];
    return title("check", "", T("My checks"), T("Use one as it is, or open it and change it. Assistants can run them too."), '<span class="mu">' + esc(T("{0} on", Object.keys(on).length)) + "</span>") + grid(4, a.map(function (x, n) { return card(ic(x[0]) + esc(x[1]), '<p class="su" style="min-height:38px">' + esc(x[2]) + '</p><div class="row mt"><span class="mu">' + esc(x[3]) + '</span><button type="button" class="lk e" data-flow="' + n + '">' + esc(on[n] ? T("On") : T("Use it")) + "</button></div>", on[n] ? "sel" : ""); }));
  };

  /* ---- the Summary each section opens with, as in the app: one sentence, cards, then a line for each thing behind them.
     cards: icon, name, word, line, figure, level, page, bar. rows: icon, level, sentence, line, page */
  function say(lv, h, sub, b, act, cards, list) {
    function deck(a) { return grid(a.length, a.map(function (x) { return '<button type="button" class="c sc" data-go="' + x[6] + '"><span class="sh">' + ic(x[0]) + "<b>" + esc(x[1]) + "</b><i dir=\"ltr\">" + esc(x[4]) + '</i></span><strong class="' + ["", "wa-t", "no-t", "mu"][x[5]] + '">' + esc(x[2]) + "</strong><small><bdi>" + esc(x[3]) + "</bdi></small>" + (x[7] === undefined ? "" : bar(x[7], "var(--ink)")) + "</button>"; }), "k mt"); }
    return '<section class="plate sp">' + dial([-50, 0, 50][lv]) + "<div><h2>" + esc(h) + "</h2>" + (sub ? "<p>" + esc(sub) + "</p>" : "") + "</div>" + (b ? '<button type="button" class="pb" data-' + act + ">" + esc(b) + "</button>" : "") + "</section>" +
      (cards.length > 4 ? '<p class="gn">' + esc(T("Your internet")) + "</p>" + deck(cards.slice(0, 3)) + '<p class="gn">' + esc(T("Your PC")) + "</p>" + deck(cards.slice(3)) : deck(cards)) +
      '<div class="c sums mt">' + list.map(function (x) { return '<button type="button" class="li" data-go="' + x[4] + '"><span class="ic" style="--c:' + [C.green, C.amber, C.red, C.grey][x[1]] + '">' + ic(x[0]) + "</span><span><b>" + esc(x[2]) + "</b><small><bdi>" + esc(x[3]) + "</bdi></small></span>" + ic("go", "e flip") + "</button>"; }).join("") + "</div>";
  }
  function pcCards(third) { return [["cpu", T("Processor"), T("Plenty of room"), T("It's barely working."), "16%", 0, "procs", 16], ["chart", T("Memory"), T("Plenty free"), T("{0} holds the most.", "Ollama"), "58%", 0, "procs", 58], third]; }
  function gpuCard() { return ["cpu", T("Graphics card"), T("Plenty of room"), "Example RTX 12 GB", "34%", 0, "gpu", 34]; }
  P.sumnet = function () {
    return say(0, T("Your internet is working well."), T("It answers quickly and nothing gets lost."), T("Speed test"), 'go="toolbox:speedtest"',
      [["traffic", T("Speed"), T("Fast"), T("From your last speed test."), "180 Mb/s", 0, "toolbox:speedtest"], ["time", T("Answers in"), T("Quick"), T("Pages start right away."), "18 ms", 0, "break"], ["chart", T("Steady"), T("Nothing lost"), T("Everything sent arrives."), "0%", 0, "break"], ["wifi", T("Your Wi-Fi"), T("Strong"), T("You're close enough to the router."), "86%", 0, "link", 86]],
      [["call", 0, T("Video calls"), T("They should stay smooth."), "break"], ["game", 0, T("Online games"), T("Quick enough for fast games."), "break"], ["play", 0, T("Films in 4K"), T("About {0} at the same time.", 7), "toolbox:speedtest"], ["disk", 0, T("Big downloads"), T("A 50 GB game takes about {0}.", T("{0} minutes", 37)), "toolbox:speedtest"], ["chart", 3, T("{0} used the most internet this week", "Microsoft Edge"), "5.2 GB", "mynet"], ["world", 3, T("A website won't open?"), T("See if it's you or the site."), "dest"]]);
  };
  P.sumpc = function () {
    return say(1, T("Your PC is fine. One thing is worth a look."), T("Storage") + ": " + T("{0} free", "64 GB"), T("Show me"), 'go="storage"',
      [["cpu", T("Speed"), T("Plenty of room"), T("It's barely working."), "16%", 0, "procs", 16], ["chart", T("Memory"), T("Plenty free"), T("{0} holds the most.", "Ollama"), "58%", 0, "hw", 58], ["disk", T("Space"), T("Getting full"), T("The drive Windows is on."), "88%", 1, "storage", 88], ["bolt", T("Battery"), T("Charging"), "", "80%", 0, "care", 80]],
      [["disk", 1, T("Storage"), T("{0} free", "64 GB"), "storage"], ["cpu", 0, T("The rest is fine"), [T("Speed"), T("Battery and sleep"), T("Devices"), "Windows", T("Stability"), T("Start-up")].join(", "), "care"], ["report", 3, T("Check my PC"), T("Speed, disk, battery, stability - one report"), "health"]]);
  };
  P.sumapps = function () {
    return say(1, T("{0} apps are worth a look.", 2), "Video Editor, Space Drift", T("Show me"), 'go="passport:4"',
      [["app", T("Installed"), T("{0} apps", 64), T("{0} used this week", 21), "", 0, "apps"], ["disk", T("Room"), "132 GB", T("{0} takes the most room.", "Space Drift"), "", 0, "apps"], ["time", T("Start with Windows"), T("{0} apps", 5), T("Fewer means a quicker start."), "", 0, "startup"], ["shield", T("Worth a look"), T("{0} apps", 2), "Video Editor", "", 1, "apps"]],
      [["disk", 3, T("{0} takes the most room", "Space Drift"), "48 GB", "passport:2"], ["time", 3, T("{0} apps start with Windows", 5), "Microsoft Teams, OneDrive, Music Player, AdeeboMeter, Photo Studio Helper", "startup"], ["learn", 3, T("Every app on this PC"), T("Its size, what it does and who made it."), "apps"]]);
  };
  P.sumsec = function () {
    return say(1, T("One thing to fix on this PC."), T("Start with: {0}", "BitLocker"), T("Open the checkup"), 'go="security"',
      [["lock", T("Windows' locks"), T("One is open"), T("Antivirus, firewall, updates and more."), "11/12", 1, "security", 92], ["cam", T("Camera"), T("Not in use"), T("Used today by {0}", "Teams"), "", 0, "privacy"], ["mic", T("Microphone"), T("Not in use"), T("Used today by {0}", "Teams"), "", 0, "privacy"], ["time", T("Last 24 hours"), T("{0} changes", 3), T("One is worth a look"), "", 1, "secview"]],
      [["lock", 1, "BitLocker", T("Open the checkup"), "security"], ["lock", 0, T("{0} of Windows' locks are fine", 11), [T("Antivirus"), T("Firewall"), T("Updates"), T("Secure Boot")].join(", "), "security"], ["world", 3, T("Who your PC is talking to"), T("Every app that is online now."), "conn"]]);
  };
  P.sumtime = function () {
    return say(0, T("A quiet day."), T("No problems seen so far today."), "", "",
      [["world", T("Internet drops"), T("None today"), T("None seen while AdeeboMeter was running."), "", 0, "changes"], ["warn", T("Problems"), T("None today"), "", "", 0, "changes"], ["question", T("Worth a look"), T("None today"), "", "", 0, "changes"], ["traffic", T("Internet used"), "2.4 GB", T("Today, on this network."), "", 0, "mynet"]],
      [["time", 2, T("Yesterday"), T("One problem."), "changes"], ["play", 3, T("Replay any minute of today"), T("See what your internet and PC were doing then."), "replay"]]);
  };
  P.sumgamer = function () {
    return say(0, T("Ready to play."), T("Your internet answers fast and steady.") + "  ·  " + T("Your PC is ready."), T("Get ready to play"), 'go="toolbox:prematch"',
      [["time", T("Delay"), T("Quick"), T("How long a move takes to arrive."), "18 ms", 0, "gamer"], ["chart", T("Steady"), T("Steady"), T("Jumps feel like lag."), "2 ms", 0, "gamer"], ["bolt", T("Lag spikes"), T("None today"), "", "", 0, "gamer"]].concat(pcCards(gpuCard())),
      [["game", 0, "Valorant", T("Quick enough for fast games."), "gamer"], ["traffic", 3, T("Does a download make you lag?"), T("Tests your line while it is busy."), "toolbox:bloat"], ["cpu", 3, T("Is it the graphics card?"), T("Its heat, memory and how hard it works."), "gpu"], ["question", 3, T("Did it feel slow?"), T("Find out if it was the PC, the internet or the app."), "toolbox:feltslow"]]);
  };
  P.sumstream = function () {
    return say(0, T("Your internet is ready for 4K."), T("Your evenings run smoothly.") + "  ·  " + T("Your PC is ready."), T("Check a stream"), 'go="toolbox:stream"',
      [["play", T("Picture"), "4K", T("The best your internet can carry."), "180 Mb/s", 0, "toolbox:speedtest"], ["time", T("Evenings"), T("Smooth"), T("6 to 11 pm, the last week."), "", 0, "replay"], ["world", T("Your stream link"), T("Not tested"), T("Paste a link to test it."), "", 3, "strcheck"]].concat(pcCards(gpuCard())),
      [["world", 3, T("Test a stream link"), T("Which quality will play, and how to make it better."), "toolbox:stream"], ["play", 0, "Example TV 4K", T("No dips."), "stream"], ["star", 0, "North FC 2 - 1 South FC", T("Live") + "  ·  78'", "sports"], ["question", 3, T("Did it feel slow?"), T("Find out if it was the PC, the internet or the app."), "toolbox:feltslow"]]);
  };
  P.sumtrade = function () {
    return say(0, T("Your broker answers quickly."), "broker.example.com  ·  24 ms  ·  " + T("Your PC is ready."), T("Show me"), 'go="trline"',
      [["chart", T("Your line"), T("Quick"), T("Between you and your broker."), "24 ms", 0, "trline"], ["chart", T("Steady"), T("Nothing lost"), T("A lost piece holds an order up."), "", 0, "link"], ["time", T("This week"), T("One dip"), "", "", 1, "trline"]].concat(pcCards(["time", T("Restart"), T("None waiting"), T("Windows restarts to finish updates."), "", 0, "care"])),
      [["traffic", 3, T("Does a download slow your orders?"), T("Tests your line while it is busy."), "toolbox:bloat"], ["chart", 3, T("Prices"), T("Your companies, currencies and the world's markets."), "trade"], ["question", 3, T("Did it feel slow?"), T("Find out if it was the PC, the internet or the app."), "toolbox:feltslow"]]);
  };
  P.sumai = function () {
    return say(0, T("{0} AI agents are running.", 3), T("Free for heavy work"), T("Show me"), 'go="ai:1"',
      [["server", T("Working now"), T("{0} agents", 2), "", "", 0, "ai:1"], ["cpu", T("Processor"), T("Barely used"), T("What agents use of it."), "13%", 0, "ai", 13], ["chart", T("Memory"), "7.1 GB", T("Held by agents."), "", 0, "ai"], ["bolt", T("Room for more"), T("Yes"), "", "", 0, "ai:4"]],
      [["ai", 3, "Claude Code", T("Working"), "ai:1"], ["ai", 3, "Ollama", T("Working"), "ai:1"], ["ai", 3, "Codex", T("Waiting"), "ai:1"], ["time", 3, T("What they did today"), T("Each agent's hours and events."), "ai:2"], ["calc", 3, T("What they cost"), T("Your plans and the power they use."), "ai:3"], ["bolt", 3, T("Can this PC run more?"), T("Which models fit, and how fast."), "ai:4"]]);
  };

  /* ---- My Internet */
  P.mynet = function () {
    var a = [["Microsoft Edge", 5.2], ["Microsoft Teams", 2.1], ["OneDrive", 1.4], ["Music Player", .9], ["Photo Studio", .2]], p = S.span === undefined ? 1 : S.span, k = [.2, 1, 4.1][p];
    return title("world", C.sea, T("Internet traffic"), T("Snapshot at {0}", clock(nowMin()))) + card(esc(T("Data by app")), a.map(function (x) { return kv(x[0], (x[1] * k).toFixed(1) + " GB", x[1] / 5.2 * 100); }).join(""), "", [T("Today"), T("7 days"), T("30 days")].map(function (s, n) { return chip(s, 'span="' + n + '"', n === p); }).join(" ")) +
      '<div class="g g21 mt"><div class="c">' + map() + '<p class="mu">' + esc(T("Country = where the address is registered, not where the server stands.")) + "</p></div><div>" + grid(2, [num(T("Open now"), "31", ""), num(T("Countries"), "6", ""), num(T("Secure web"), "97%", ""), num("IPv6", "38%", "")], "k") + card(esc(T("Busiest addresses")), kv("198.51.1.24", "14", 100) + kv("203.0.113.8", "9", 64) + kv("192.0.2.61", "6", 42), "mt") + "</div></div>";
  };
  function map(kind) { return '<svg class="map" data-map="' + (kind || "me") + '" viewBox="0 0 1000 392" role="img" aria-label="' + esc(T("World")) + '"></svg>'; }
  function drawMap(el) {
    if (!window.DEMO_WORLD) { if (!drawMap.on) { drawMap.on = 1; script("/world-data.js", function () { try { window.DEMO_WORLD = WORLD; } catch (e) { return; } D.querySelectorAll("[data-map]").forEach(drawMap); }); } return; }
    var kind = el.getAttribute("data-map"), to = { US: 9, IE: 5, NL: 4, DE: 3, SG: 2, CA: 12 }, bad = { VE: 1, TD: 1 }, aim = { US: 9, GB: 5, IN: 4, DE: 4, BR: 3, FR: 3, JP: 3, CA: 3, AU: 2, ES: 2 }, s = "";
    window.DEMO_WORLD.forEach(function (c) {
      if (c[0] === "Antarctica") return; var d = "", k = kind === "out" ? bad : kind === "aim" ? aim : to, v = k[c[5]];
      c[4].split(";").forEach(function (ring) { if (!ring) return;   /* a place with no outline */
        var x = 0, y = 0, pts = [], wrap = false; ring.split(" ").forEach(function (q, i) { var a = q.split(","); x += +a[0]; y += +a[1]; if (i && Math.abs(x / 10 - pts[i - 1][0]) > 180) wrap = true; pts.push([x / 10, y / 10]); });
        d += pts.map(function (p, i) { var lo = wrap && p[0] < 0 ? p[0] + 360 : p[0]; return (i ? "L" : "M") + ((lo + 180) * 2.7778).toFixed(1) + " " + ((83 - p[1]) * 2.780).toFixed(1); }).join("") + "Z";
      });
      s += '<path d="' + d + '"' + (v ? ' style="fill:' + (kind === "out" ? "var(--no)" : "var(--bline)") + ";fill-opacity:" + (kind === "out" ? .8 : .3 + v / 18) + '"' : "") + "/>";
    });
    el.innerHTML = s + '<circle cx="290" cy="105" r="7" fill="none" stroke="var(--bline)" stroke-width="3"/>';
  }
  P["break"] = function () {
    var a = [["wifi", T("Link"), "L1"], ["devices", T("Local network"), "L2"], ["route", T("Addressing"), "L3"], ["traffic", T("Path"), "L3"], ["app", "MTU", "L3"], ["bolt", T("Transport"), "L4"], ["server", T("Names"), "L7"], ["world", T("Web"), "L7"]];
    return title("route", C.sea, T("Where's the break?"), T("One press finds where your connection breaks, then checks every layer from the link to the web.")) + card("", '<div class="row"><span style="flex:1 1 300px"><b>' + esc(T("Find where your connection breaks")) + '</b></span><button type="button" class="b p" data-brk>' + esc(T("Find the break")) + '</button></div><div class="hopl mt" id="hops">' + [T("This PC"), T("Your router"), T("Your provider"), T("Name lookups"), T("The internet"), T("Your apps")].map(function (x, n) { return hop(n + 1, x, "", ""); }).join("") + "</div>", "f") + '<div id="out"></div><div class="mt">' + grid(4, a.map(function (x) { return card(ic(x[0]) + esc(x[1]), '<p class="mu lay">' + esc(T("not checked")) + "</p>", "", x[2]); })) + "</div>";
  };
  function hop(n, h, s, c) { return '<div class="hop ' + (c || "") + '"><span class="n">' + n + "</span><b>" + esc(h) + "</b>" + esc(s) + "</div>"; }
  function findBreak() {
    var h = D.querySelectorAll("#hops .hop"), v = ["CPU 14%", "2 ms", "9 ms", "9 ms", "18 ms", "5 / 5"], i = 0, b = $("[data-brk]"); b.disabled = true;
    D.querySelectorAll(".lay").forEach(function (x) { x.textContent = T("not checked"); }); $("#out").innerHTML = "";
    h.forEach(function (x, n) { x.className = "hop"; if (x.lastChild.nodeType === 3) x.lastChild.remove(); });
    (function step() {
      if (!b.isConnected) return;
      if (i) { h[i - 1].className = "hop ok"; $(".n", h[i - 1]).innerHTML = ic("check"); h[i - 1].append(v[i - 1]); }
      if (i < 6) { h[i++].classList.add("go"); return later(step, 430); }
      $("#out").innerHTML = '<div class="c mt" role="status" style="border-color:var(--ok)"><b class="ok-t">' + esc(T("Nothing is broken right now.")) + '</b><p class="su">' + esc(T("Yesterday at {0} it broke after your router. See it in Replay.", clock(1272))) + " " + lnk(T("Replay"), 'go="replay"') + "</p></div>";
      D.querySelectorAll(".lay").forEach(function (x, n) { later(function () { x.innerHTML = '<span class="ok-t">' + esc(T("fine")) + "</span>"; }, 120 * n); }); b.disabled = false;
    })();
  }
  P.outages = function () { return title("world", C.blue, T("World outages"), T("What this PC saw, next to what was reported publicly - kept apart, so you know which is which.")) + '<div class="g g21"><div class="c">' + map("out") + '<p class="mu row">' + dot(2) + esc(T("an outage in that country")) + " " + dot(4) + esc(T("you")) + "</p></div><div>" + card("", '<div class="li">' + dot(0) + "<span><b>" + esc(T("This PC")) + "</b><small>" + esc(T("fine right now")) + '</small></span></div><div class="li">' + dot(1) + "<span><b>" + esc(T("yesterday")) + " · " + clock(1272) + "</b><small>" + esc(T("{0} min", 6)) + "</small></span></div>") + "</div></div>"; };
  P.dest = function () {
    var a = ["DNS", T("Route"), "Ping", "TCP", "TLS", "HTTP", T("Path MTU"), T("Path")];
    return '<form id="df" class="row mb"><input class="in" id="dq" value="example.com" aria-label="' + esc(T("Check a destination")) + '"><button class="b p">' + esc(T("Check")) + "</button>" + btn("MTR", 'go="toolbox:mtr"') + btn(T("The way back"), 'go="toolbox:ret"') + btn(T("Who carries it"), 'go="toolbox:owners"') + '</form><div class="c f" id="dsay"><b>' + esc(T("Ready")) + '</b><p class="su">' + esc(T("Give me a host, an IP or a URL and press Check. Nothing runs until you do.")) + '</p></div><div class="hopl mt" id="hops">' + a.map(function (x, n) { return hop(n + 1, x, "", ""); }).join("") + '</div><div id="out"></div><div class="mt">' + trip() + "</div>";
  };
  function checkDest() {
    var h = D.querySelectorAll("#hops .hop"), v = ["9 ms", "Wi-Fi", "18 ms", "443", "TLS 1.3", "200 OK", "1500", "8"], i = 0;
    h.forEach(function (x, n) { x.className = "hop"; $(".n", x).textContent = n + 1; if (x.lastChild.nodeType === 3) x.lastChild.remove(); }); $("#dsay").innerHTML = "<b>" + esc(T("Checking...")) + "</b>"; $("#out").innerHTML = "";
    (function step() {
      if (!h[0].isConnected) return;
      if (i) { h[i - 1].className = "hop ok"; $(".n", h[i - 1]).innerHTML = ic("check"); h[i - 1].append(v[i - 1]); }
      if (i < 8) { h[i++].classList.add("go"); return later(step, 260); }
      $("#dsay").innerHTML = '<b class="ok-t">' + esc(T("The site answers. Nothing on the way is broken.")) + "</b>"; results(["http", "mtr"], function (r) { var o = $("#out"); if (o && h[0].isConnected) o.innerHTML = '<div class="mt">' + rows(r[0].concat(r[1])) + "</div>"; });
    })();
  }
  function trip() {
    var apps = ["Microsoft Teams", "Microsoft Edge", "OneDrive", "Music Player"], n = S.trip || 0, srv = ["198.51.1.24:443", "203.0.113.8:443", "192.0.2.61:443", "198.51.1.77:4070"][n], st = [[T("App"), apps[n], 3], ["Windows", "TCP", 3], ["Wi-Fi", "866 Mb/s", 0], [T("Router"), "2 ms", 0], [T("Provider"), "+7 ms", 0], [T("Internet"), "18 ms", 0], [T("Server"), srv, 0]];
    return card(esc(T("Follow an app")), '<div class="row">' + chips(apps, "trip", n) + "</div>") + card(esc(T("The way to {0}", apps[n])), '<div class="hopl">' + st.map(function (x, i) { return hop(i + 1, x[0], x[1], x[2] ? "" : "ok"); }).join("") + "</div>");
  }

  /* ---- My PC */
  P.care = function () {
    var a = [["disk", C.blue, T("Storage"), T("{0} free", "64 GB"), 1, "storage"], ["pc", C.teal, T("Speed"), T("Nothing to do"), 0, "hw"], ["bolt", C.amber, T("Battery and sleep"), T("Battery holds {0}% of its first charge", 86), 0, "health"], ["devices", C.violet, T("Devices"), T("Nothing to do"), 0, "hw"], ["windows", C.blue, "Windows", T("Nothing to do"), 0, "security"], ["chart", C.red, T("Stability"), T("Nothing to do"), 0, "changes"], ["time", C.grey, T("Start-up"), T("{0} start with Windows", 5), 0, "startup"], ["shield", C.pink, T("My Security"), T("{0} to fix", 1), 1, "secview"]];
    return title("cpu", "", T("Health"), T("Got ready quietly once a day. Check again runs it in front of you."), btn(T("More checks"), 'go="health"') + again()) + grid(4, a.map(function (x) { return tile(x[0], x[1], x[2], x[3], 'go="' + x[5] + '"', "", '<span class="e ' + ["ok", "wa"][x[4]] + '">' + esc(x[4] ? T("Look") : T("Fine")) + "</span>"); })) + '<p class="mt mb"><b>' + esc(T("Tools")) + "</b></p>" + grid(2, ["pcwhy", "feltslow", "mypc", "camuse", "diskspeed", "bsod"].map(toolTile));
  };
  P.storage = function () {
    var deep = S.disk, top = [["Windows", 41, C.blue], [T("My apps"), 132, C.violet, "apps"], [T("Videos"), 96, C.pink, "vid"], [T("Pictures"), 54, C.teal, "pic"], [T("Downloads"), 48, C.amber, "dl"], [T("Documents"), 19, C.green], ["AppData", 38, C.grey], [T("Other"), 20, "#8B6A4F"]], kids = { apps: [["Space Drift", 48, C.coral], ["Ollama", 38, C.grey], ["Photo Studio", 21, C.violet], ["Video Editor", 12, C.pink], [T("Other"), 13, C.blue]], vid: [["holiday-2024", 52, C.pink], ["screen-recordings", 31, C.violet], [T("Other"), 13, C.grey]], pic: [["camera", 38, C.teal], ["edited", 12, C.blue], [T("Other"), 4, C.grey]], dl: [["old-installers", 26, C.amber], ["archives", 15, C.coral], [T("Other"), 7, C.grey]] };
    return title("disk", "", T("My storage"), "", again()) + '<div class="c"><p class="big num">' + esc(T("{0} used of {1} · {2} free", "448 GB", "512 GB", "64 GB")) + '</p><div class="mt">' + bar(87.5, "var(--wa)") + '</div></div><div class="c">' + '<h3>' + (deep ? '<button type="button" class="lk" data-disk="">‹ C:</button>' : "C:") + '</h3><div class="tree">' + tree(deep ? kids[deep] : top) + "</div></div>" +
      '<div class="g g2 mt">' + card(esc(T("Where space can come back")), [["disk", C.amber, T("Downloads"), T("the whole folder - check what you still need"), "48 GB"], ["app", C.violet, T("Apps you don't use"), "Space Drift, Video Editor", "60 GB"], ["time", C.grey, T("Recycle Bin"), T("deleted files still taking space"), "7.2 GB"], ["windows", C.blue, T("Windows clean-up"), T("update leftovers, thumbnails, old Windows files - Windows' own Storage settings"), "11 GB"]].map(function (x) { return '<div class="li">' + box(x[0], x[1]) + "<span><b>" + esc(x[2]) + "</b><small>" + esc(x[3]) + '</small></span><b class="e num">' + x[4] + "</b></div>"; }).join("")) + "<div>" + card(esc(T("Big files not changed for 6 months")), [["holiday-video.mp4", "14.2 GB", 26], ["old-laptop-backup.zip", "11.8 GB", 19], ["windows-setup.iso", "6.1 GB", 14]].map(function (x) { return '<div class="li"><span><b>' + x[0] + "</b><small>" + esc(T("changed {0} ago", T("{0} months", x[2]))) + '</small></span><b class="e num">' + x[1] + "</b></div>"; }).join("")) + card(esc(T("How old your files are")), kv(T("This month"), "31 GB", 24) + kv(T("This year"), "88 GB", 68) + kv(T("Older"), "129 GB", 100)) + "</div></div>";
  };
  function tree(a) {
    var sum = 0, out = "", x = 0, i, col, ch; a = a.slice().sort(function (p, q) { return q[1] - p[1]; }); a.forEach(function (n) { sum += n[1]; });
    for (i = 0; i < a.length; i += 2) { col = a.slice(i, i + 2); ch = col.reduce(function (s, n) { return s + n[1]; }, 0); var y = 0, w = ch / sum * 100; col.forEach(function (n) { var h = n[1] / ch * 100, tag = n[3] ? "button" : "div"; out += "<" + tag + (n[3] ? ' type="button" data-disk="' + n[3] + '"' : "") + ' style="left:' + x + "%;top:" + y + "%;width:" + w + "%;height:" + h + "%;background:color-mix(in srgb," + n[2] + ' 82%,#000)">' + esc(n[0]) + "<small>" + n[1] + " GB</small></" + tag + ">"; y += h; }); x += w; }
    return out;
  }
  P.health = function () { return title("cpu", "", T("More checks"), "", btn(T("Run health check"), 'do="mypc"', "p")) + '<div id="out"></div><p class="mu mb mt">' + esc(T("Look deeper")) + "</p>" + grid(4, [["pc", C.teal, T("Memory, disk, heat"), T("pressure right now"), "pressure"], ["disk", C.blue, T("Disk"), T("who uses it, health, space"), "disk"], ["report", C.amber, T("Where did my space go?"), T("the usual suspects"), "space"], ["time", C.violet, T("Background jobs"), T("updates, sync, indexing"), "bg"], ["shield", C.red, T("Crashes and hangs"), T("the last 7 days"), "crash"], ["chart", C.pink, T("Slow leaks"), T("memory that only grows"), "leaks"], ["devices", C.teal, T("Graphics per app"), T("who draws the most"), "gpu"], ["bolt", C.amber, T("Battery"), T("health and charge cycles"), "battery"]].map(function (x) { return tile(x[0], x[1], x[2], x[3], 'do="' + x[4] + '"'); })); };
  P.gpu = function () {
    var n = S.gspan || 0, a = wave(60, [34, 28, 22, 19][n], 30, n + 1), m = wave(60, 61, 6, n + 3), t = wave(60, 52, 9, n + 2);
    return title("cpu", C.purple, "Example RTX 12 GB", T("Graphics card"), '<span class="seg">' + [T("Now"), "1 h", "24 h", T("7 days")].map(function (s, i) { return '<button type="button" data-gspan="' + i + '" class="' + (i === n ? "on" : "") + '" aria-pressed="' + (i === n) + '">' + esc(s) + "</button>"; }).join("") + "</span>") + grid(4, [num(T("GPU busy"), "34%", ""), num(T("Graphics memory"), "7.4<small>/ 12 GB</small>", ""), num(T("Temperature"), "54<small>°C</small>", ""), num(T("Power"), "86<small>W</small>", "")]) + '<div class="g g3 mt">' + [[T("GPU busy"), a, "var(--bline)", 100], [T("Graphics memory"), m, C.violet, 100], [T("Temperature"), t, "#E36209", 100]].map(function (x) { return card(esc(x[0]), line([[x[1], x[2], 1]], 300, 90, x[3])); }).join("") + "</div>" + card(esc(T("Who holds the graphics memory")), kv("Ollama", "4.9 GB", 66) + kv("Photo Studio", "1.3 GB", 18) + kv("Microsoft Edge", "0.6 GB", 8) + kv(T("Windows and others"), "0.6 GB", 8), "mt");
  };
  P.hw = function () { return '<div class="c"><div class="ttl" style="margin:0">' + box("check", C.teal) + "<div><h2>" + esc(T("Nothing is holding this PC back right now")) + "</h2><p>" + esc(T("No heat slowdown, no hardware errors in 30 days.")) + '</p></div><div class="r">' + btn(T("Graphics card"), 'go="gpu"') + again() + '</div></div></div><div class="g g2 mt">' + card(ic("cpu") + esc(T("Processor")), kv(T("Speed now"), "4.10 GHz", 86) + kv(T("Busy"), live("cpu") + "%", 14) + kv(T("Resting (C-states)"), "82%", 82) + kv(T("Driver time (DPC)"), "0.3%", 3) + kv(T("Heat / power limit"), esc(T("not used")), 0), "", "8 / 16") + card(ic("server") + esc(T("Memory")), kv(T("Busy"), live("mem") + "%", 58) + kv(T("Committed"), "22 / 40 GB", 55) + kv(T("Hard page reads"), "0 /s", 0) + kv(T("Speed"), "6000 MT/s", 100), "", "32 GB") + card(ic("disk") + esc(T("Storage")), '<div class="li">' + dot(0) + "<span><b>Example SSD 512 GB</b><small>NVMe</small></span><span class='e ok-t'>" + esc(T("healthy")) + "</span></div>" + '<div class="li">' + dot(0) + "<span><b>Example HDD 2 TB</b><small>SATA</small></span><span class='e ok-t'>" + esc(T("healthy")) + "</span></div>") + card(ic("windows") + esc(T("Board & power")), kv(T("Motherboard"), "Example B-650") + kv("BIOS", "1.42 · UEFI") + kv(T("Secure Boot"), esc(T("on"))) + kv(T("Power plan"), "Balanced") + kv(T("Up since"), day(3))) + "</div>"; };
  P.doctor = function () {
    var v = [18, 17, 19, 18, 18, 17, 34, 36, 35, 33, 35, 34, 36, 34];
    return title("story", C.blue, T("Network Doctor"), T("What changed on this PC (updates, drivers, apps, settings), next to how each day went. It names a suspect and shows why."), again()) + card("", "<b>" + esc(T("Your connection got worse the day after {0} installed ({1}) and stayed that way", "Example VPN 5.2", day(8))) + "</b>", "f") + card(esc(T("The last two weeks")), '<svg class="ln" viewBox="0 0 700 150" aria-hidden="true">' + v.map(function (y, i) { var h = y * 2.8, x = i * 50 + 8; return '<rect x="' + x + '" y="' + (120 - h) + '" width="34" height="' + h + '" rx="4" fill="' + (y > 30 ? "var(--wa)" : "var(--bline)") + '"/>' + (i === 5 ? '<circle cx="' + (x + 17) + '" cy="' + (108 - h) + '" r="5" fill="var(--no)"/>' : "") + '<text x="' + (x + 17) + '" y="140" text-anchor="middle">' + esc(day(13 - i, { day: "numeric" })) + "</text>"; }).join("") + "</svg>") + card(esc(T("What changed")), [[2, day(8), "Example VPN 5.2"], [3, day(8), "KB0000000"], [3, day(3), "Photo Studio 9.1"]].map(function (x) { return '<div class="li">' + dot(x[0]) + "<span><b>" + x[2] + "</b><small>" + esc(x[1]) + "</small></span></div>"; }).join(""));
  };
  var PROC = [["Microsoft Edge", "msedge", 1840, 3.1, 0, 0], ["Microsoft Teams", "ms-teams", 960, 1.8, 0, 0], ["Photo Studio", "photostudio", 1310, .4, 0, 0], ["Ollama", "ollama", 5120, 6.2, 0, 0], ["AdeeboMeter", "AdeeboMeter", 51, 0, 0, 0], ["Microsoft Defender Antivirus", "MsMpEng", 214, .6, 1, 2], ["Service Host", "svchost", 234, .2, 2, 2], ["Windows Explorer", "explorer", 188, .3, 2, 1], ["Local Security Authority", "lsass", 24, 0, 1, 2]];
  P.procs = function () {
    var n = S.proc === undefined ? 6 : S.proc, p = PROC[n], g = [T("Your apps"), T("Security"), T("Windows helpers")];
    return '<div class="g g2"><div>' + g.map(function (h, k) { return '<p class="mu mt">' + esc(h) + "</p>" + PROC.map(function (x, i) { return x[4] !== k ? "" : '<button type="button" class="li" data-proc="' + i + '"' + (i === n ? ' style="background:var(--sel)"' : "") + ">" + dot(x[5] === 2 ? 1 : 0) + "<span><b>" + x[0] + "</b><small>" + x[1] + '.exe</small></span><span class="e num">' + x[2] + " MB</span><span class='num su'>" + x[3].toFixed(1) + "%</span></button>"; }).join(""); }).join("") + '</div><div class="c"><h2 style="font-size:17px">' + p[0] + '</h2><p class="mu">' + p[2] + " MB · " + p[3].toFixed(1) + '% CPU</p><h3 class="mt">' + esc(T("Can I close it?")) + '</h3><p class="' + ["ok-t", "wa-t", "no-t"][p[5]] + '">' + esc([T("Yes. Save your work first."), T("It restarts by itself."), T("Don't close it. Windows needs it - closing it can sign you out or crash the PC.")][p[5]]) + '</p><h3 class="mt">' + esc(T("On this PC")) + "</h3>" + kv(T("Program file"), "C:\\...\\" + p[1] + ".exe") + kv(T("Publisher"), n < 5 ? "Example" : "Microsoft") + "</div></div>";
  };
  P.link = function () { return '<div class="ttl"><div class="r">' + again() + '</div></div><div class="c" style="background:var(--oks);border-color:var(--oks)"><p class="ok-t mu">Home-5G · Wi-Fi 6</p><b class="ok-t">' + esc(T("Your Wi-Fi is strong.")) + '</b></div><div class="g g2 mt">' + card("Wi-Fi", kv(T("Signal"), "86%", 86) + kv(T("Link speed"), "866 Mb/s", 72) + kv(T("Channel"), "44 · 5 GHz") + kv(T("Security"), "WPA3")) + card(esc(T("Link to your router")), kv(T("Router answers in"), "2 ms") + kv(T("Jitter"), "0.6 ms") + kv(T("Loss"), "0%")) + card(esc(T("Addresses")), kv(T("IPv4 address"), "192.168.1.34") + kv(T("Gateway (router)"), "192.168.1.1") + kv(T("DNS servers"), "192.168.1.1") + kv(T("Packet size (MTU)"), "1500")) + card(esc(T("Wi-Fi around you")), [["Home-5G", 44, 86], ["Neighbour-A", 44, 41], ["Neighbour-B", 36, 33], ["Cafe-Guest", 149, 18]].map(function (x) { return kv(x[0] + " · " + x[1], x[2] + "%", x[2], x[0] === "Home-5G" ? "" : "var(--rail)"); }).join("")) + "</div>"; };
  P.live = function () { return '<div class="row mb">' + btn(S.cap ? T("Stop") : T("Start live capture"), "cap", "p") + '<span class="mu">' + esc(T("Stays on this PC - nothing is uploaded")) + "</span></div>" + (S.cap ? '<div class="g g2">' + card(esc(T("Which apps and conversations use the most traffic")), kv("Microsoft Teams", "1.9 Mb/s", 100) + kv("Microsoft Edge", "1.1 Mb/s", 58) + kv("Music Player", "0.3 Mb/s", 16)) + card(esc(T("Call quality")), kv(T("Loss"), "0.1%") + kv(T("Jitter"), "4 ms") + kv("MOS", "4.3 / 5")) + "</div>" : card("", '<div class="ttl" style="margin:0">' + box("traffic") + "<div><h2>" + esc(T("See your traffic, live")) + "</h2><p>" + esc(T("Press Start and I'll put Wireshark's brain on your traffic. Nothing runs until you do.")) + "</p></div></div>")); };

  /* ---- My Apps */
  P.apps = function () {
    var by = S.sort || 0, a = APPS.map(function (x, i) { return [x, i]; }).sort(function (p, q) { return by === 1 ? q[0][4] - p[0][4] : by === 2 ? q[0][5] - p[0][5] : q[0][3] - p[0][3]; }), top = Math.max.apply(0, a.map(function (x) { return by === 1 ? x[0][4] : by === 2 ? x[0][5] : x[0][3]; }));
    return title("app", C.grey, T("My apps"), T("What each app takes on the disk, and what it's doing. Nothing is changed for you."), again()) + grid(4, [num(T("Installed"), "64", ""), num(T("On disk"), "132<small>GB</small>", ""), num(T("Not used for 60 days"), "9", ""), num(T("Worth a look"), "2", "", 1)]) + '<div class="row mt mb">' + chips([T("Size"), T("Last used"), T("Internet use")], "sort", by) + '</div><div class="c">' + a.map(function (x) { var v = by === 1 ? x[0][4] : by === 2 ? x[0][5] : x[0][3]; return '<button type="button" class="li" data-go="passport:' + x[1] + '">' + av(x[0]) + "<span><b>" + x[0][0] + "</b><small>" + x[0][6] + "</small></span>" + bar(v / top * 100) + '<b class="num">' + (by === 1 ? esc(used(v)) : by === 2 ? (v / 1000).toFixed(1) + " GB" : v + " GB") + "</b></button>"; }).join("") + "</div>";
  };
  P.passport = function (a) {
    if (a === "" || !APPS[a]) return '<p class="su mb">' + esc(T("Pick an app below, or open one in All apps.")) + "</p>" + grid(4, APPS.map(function (x, i) { return '<button type="button" class="tl" data-go="passport:' + i + '">' + av(x) + "<span><b>" + x[0] + "</b><span>" + esc(T("{0} on disk", x[3] + " GB")) + "</span></span></button>"; }));
    var x = APPS[a];
    return '<div class="row mb"><button type="button" class="b" data-go="passport">' + ic("back", "flip") + esc(T("All apps")) + '</button></div><div class="ttl">' + av(x) + "<div><h2>" + x[0] + "</h2><p>" + x[6] + '</p></div><div class="r">' + pill(x[4] > 60 ? 1 : 0, x[4] > 60 ? T("Worth a look") : T("Fine")) + '</div></div><div class="g g3">' + card(esc(T("On disk")), kv(T("Install"), (x[3] * .7).toFixed(1) + " GB", 70) + kv(T("Data"), (x[3] * .2).toFixed(1) + " GB", 20) + kv(T("Cache"), (x[3] * .1).toFixed(1) + " GB", 10)) + card(esc(T("Online")), kv(T("Last 7 days"), (x[5] / 1000).toFixed(1) + " GB") + kv(T("Connections"), x[5] ? "4" : "0") + kv(T("Secure web"), x[5] ? "100%" : "-")) + card(esc(T("Used")), kv(T("Last used"), esc(used(x[4]))) + kv(T("Starts with Windows"), esc(x[5] > 800 ? T("yes") : T("no"))) + kv(T("Signed by"), x[6])) + card(esc(T("Camera")), esc(x[1] === "T" ? T("today") : T("never"))) + card(esc(T("Microphone")), esc(x[1] === "T" ? T("today") : T("never"))) + card(esc(T("Location")), esc(T("never"))) + "</div>";
  };
  P.startup = function () { var a = [["Microsoft Teams", "ms-teams.exe", 1.9, 1], ["OneDrive", "OneDrive.exe", .8, 1], ["Music Player", "musicplayer.exe", 1.2, 1], ["AdeeboMeter", "AdeeboMeter.exe", .1, 1], ["Photo Studio Helper", "pshelper.exe", 3.4, 1], ["Space Drift Launcher", "driftlaunch.exe", 0, 0]]; return title("time", "", T("Start-up"), "", pill(3, T("{0} start with Windows", 5)) + again()) + card(esc(T("What starts with Windows")), a.map(function (x) { return '<div class="li">' + dot(x[3] ? x[2] > 3 ? 1 : 0 : 3) + "<span><b>" + x[0] + "</b><small>" + x[1] + '</small></span><span class="e su">' + (x[3] ? "+" + x[2].toFixed(1) + " s" : esc(T("turned off"))) + "</span></div>"; }).join("")); };

  /* ---- My Security */
  function locks(big) { return [[T("Antivirus"), 0], [T("Definitions"), 0], [T("Firewall"), 0], [T("Updates"), 0], [T("Secure Boot"), 0], ["BitLocker", 1], [T("Admin prompt"), 0], [T("Remote Desktop"), 0], [T("Old file sharing"), 0], [T("Old TLS"), 0], [T("Guest account"), 0], ["PowerShell 2", 0]].map(function (x) { return '<span class="pill ' + (x[1] ? "wa" : "") + '" style="border-radius:7px">' + dot(x[1]) + esc(x[0]) + "</span>"; }); }
  P.secview = function () { return title("shield", "", T("What changed"), "", pill(1, T("{0} to fix", 1))) + card(esc(T("Windows' locks")), grid(4, locks(), "k"), "", again()) + '<div class="g g21 mt">' + card(esc(T("What changed in 24 hours")), [[1, "Photo Studio Helper", T("Starts with Windows"), 610], [3, "Microsoft Teams", T("Camera"), 595], [3, "Windows Update", "KB0000000", 190]].map(function (x) { return '<div class="li">' + dot(x[0]) + "<span><b>" + x[1] + "</b><small>" + esc(x[2]) + '</small></span><span class="e mu">' + clock(x[3]) + "</span></div>"; }).join("") + lnk(T("All in History"), 'go="changes"')) + "<div>" + card(esc(T("Today on this PC")), kv(T("Apps online"), "11", 55) + kv(T("Waiting for connections"), "18", 60) + kv(T("Changes today"), "3", 15, "var(--wa)")) + card(esc(T("Camera and microphone today")), kv(T("Camera"), "Teams", 22) + kv(T("Microphone"), "Teams", 22)) + "</div></div>"; };
  P.conn = function () {
    var a = [["Teams", "#5B6BD8", 9], ["Edge", "#0E95A2", 14], ["OneDrive", "#3A86D8", 4], ["Music Player", "#2E8B3E", 3], ["Ollama", "#6B7785", 1]], f = S.conn || 0, ip = ["198.51.1.24", "203.0.113.8", "192.0.2.61", "198.51.1.77", "203.0.113.40"];
    return title("shield", "", T("Connections"), "") + '<div class="row mb">' + chips([T("All")].concat(a.map(function (x) { return x[0]; })), "conn", f) + "</div>" + card(esc(T("Where this PC talks to")), '<span class="bar2" style="height:7px;gap:2px">' + a.map(function (x) { return '<i style="width:' + x[2] / .31 + "%;background:" + x[1] + '"></i>'; }).join("") + '</span><p class="row mt mu">' + a.map(function (x) { return '<i class="d" style="background:' + x[1] + '"></i>' + x[0] + " " + x[2]; }).join(" ") + "</p>") + '<div class="c">' + a.map(function (x, i) { if (f && f !== i + 1) return ""; var o = ""; for (var k = 0; k < Math.min(3, x[2]); k++) o += '<div class="li"><span class="av" style="--c:' + x[1] + '">' + x[0][0] + "</span><span><b>" + x[0] + "</b><small>TCP</small></span><span><b>" + ip[(i + k) % 5] + '</b><small>:443</small></span><span class="pill ok t e">ESTABLISHED</span></div>'; return o; }).join("") + "</div>";
  };
  P.privacy = function () {
    function strip(a) { return '<svg class="ln" viewBox="0 0 700 34" aria-hidden="true"><rect width="700" height="16" rx="4" fill="var(--track)"/>' + a.map(function (x) { return '<rect x="' + x[0] / 1440 * 700 + '" width="' + x[1] / 1440 * 700 + '" height="16" rx="3" fill="var(--bline)"/>'; }).join("") + "<text y='31'>00</text><text x='350' y='31' text-anchor='middle'>12</text><text x='700' y='31' text-anchor='end'>24</text></svg>"; }
    return title("shield", "", T("Privacy"), "", pill(0, T("Not in use"))) + card(ic("cam") + esc(T("Camera")), strip([[540, 30], [595, 55]]) + "<p class=su>Teams · 85 min</p>") + card(ic("mic") + esc(T("Microphone")), strip([[540, 30], [595, 55], [780, 12]]) + "<p class=su>Teams · 97 min</p>") + card(ic("pin") + esc(T("Location")), '<p class="su">' + esc(T("No app used it in the last 7 days")) + "</p>");
  };
  P.security = function () { return title("shield", "", T("Checkup"), "", btn(T("What changed"), 'go="secview"') + again()) + '<div class="g g21"><div class="c"><h2>' + esc(T("{0} thing to fix on this PC.", 1)) + '</h2><p class="mu">' + esc(T("34 checks · nothing was changed · each fix opens the Windows screen where you change it.")) + '</p></div><div class="g g3">' + [["1", T("to fix"), "wa-t"], ["32", T("fine"), "ok-t"], ["1", T("couldn't check"), "su"]].map(function (x) { return '<div class="c f"><p class="big ' + x[2] + '">' + x[0] + '</p><p class="mu">' + esc(x[1]) + "</p></div>"; }).join("") + '</div></div><div class="c mt">' + grid(4, locks(), "k") + '</div><div class="mt" id="sr"></div>'; };
  P.world = function () { return title("shield", "", T("World"), "", btn(T("Refresh"), "again", "p")) + '<div class="g g21"><div class="c"><h3>' + esc(T("Where web attacks are aimed")) + "</h3>" + map("aim") + "</div>" + card(esc(T("Most attacks are aimed at")), [["US", 31], ["GB", 14], ["IN", 11], ["DE", 9], ["CA", 6]].map(function (x) { return kv(region(x[0]), x[1] + "%", x[1] / .31); }).join("")) + "</div>"; };
  function region(c) { try { return new Intl.DisplayNames([LANG], { type: "region" }).of(c); } catch (e) { return c; } }

  /* ---- Lab: a small drawing you can break */
  P.lab = function () {
    var n = [T("This PC"), T("Router"), T("Provider"), "DNS", "example.com"], x = [70, 235, 400, 565, 730], cut = S.cut;
    return title("flask", C.violet, T("Network Lab"), T("Draw your network, see the path a packet takes, then break one thing and watch where it fails. A drawing opens in its own window; everything stays on your PC.")) + '<div class="c"><h3>' + esc(T("Break it")) + '<span class="r">' + esc(T("Click a line to cut it.")) + '</span></h3><svg class="wire" viewBox="0 0 800 170">' + [0, 1, 2, 3].map(function (i) { return '<g class="w' + (cut === i ? " cut" : "") + '"><line x1="' + x[i] + '" y1="70" x2="' + x[i + 1] + '" y2="70"/><line class="hit" data-cut="' + i + '" role="button" tabindex="0" aria-label="' + esc(n[i] + " - " + n[i + 1]) + '" x1="' + (x[i] + 30) + '" y1="70" x2="' + (x[i + 1] - 30) + '" y2="70"/></g>'; }).join("") + n.map(function (s, i) { return '<circle class="n" cx="' + x[i] + '" cy="70" r="28"/><g transform="translate(' + (x[i] - 11) + ' 59) scale(.92)" fill="none" stroke="var(--link)" stroke-width="1.8" stroke-linejoin="round"><path d="' + I[["pc", "wifi", "server", "search", "world"][i]] + '"/></g><text x="' + x[i] + '" y="122">' + esc(s) + "</text>"; }).join("") + '<circle class="pk" r="7" cx="70" cy="70" style="opacity:0"/></svg><div class="row"><button type="button" class="b p" data-send>' + esc(T("Send a packet")) + "</button>" + (cut === undefined ? "" : btn(T("Repair it"), "mend")) + '<span id="lsay" role="status" class="su"></span></div></div><div class="mt">' + grid(3, [tile("pc", C.violet, T("New diagram"), T("An empty page - pick devices and click to place them"), 'open="/lab.html"'), tile("mood", C.violet, T("Challenges"), T("8 broken networks. Find the fault with as few tools as you can."), 'open="/lab.html"'), tile("home", C.violet, T("Walk my home"), T("Which rooms have bad Wi-Fi, and why - carry the laptop from room to room"), "home")]) + '</div><div id="out"></div>';
  };
  function send() {
    var x = [70, 235, 400, 565, 730], p = $(".pk"), end = S.cut === undefined ? 4 : S.cut, i = 0, say = $("#lsay"), n = [T("This PC"), T("Router"), T("Provider"), "DNS", "example.com"]; say.textContent = ""; p.style.opacity = 1; p.style.transform = "translate(0,0)";
    (function step() { if (!p.isConnected) return; if (i < end) { i++; p.style.transform = "translate(" + (x[i] - 70) + "px,0)"; return later(step, 540); } say.innerHTML = end === 4 ? '<b class="ok-t">' + esc(T("It arrived.")) + "</b>" : '<b class="no-t">' + esc(T("It stops after {0}.", n[end])) + "</b>"; })();
  }
  function walk() {
    var a = [[T("Living room"), 88, 4, 4, 330, 150], [T("Kitchen"), 61, 334, 4, 220, 150], [T("Bedroom"), 34, 4, 154, 270, 130], [T("Office"), 72, 274, 154, 280, 130]];
    return '<div class="c mt"><h3>' + esc(T("Walk my home")) + '</h3><svg class="wire" viewBox="0 0 560 290" style="max-width:640px">' + a.map(function (r) { var c = r[1] > 70 ? "var(--ok)" : r[1] > 50 ? "var(--wa)" : "var(--no)"; return '<rect x="' + r[2] + '" y="' + r[3] + '" width="' + r[4] + '" height="' + r[5] + '" fill="' + c + '" fill-opacity=".2" stroke="var(--rail)" stroke-width="3"/><text x="' + (r[2] + r[4] / 2) + '" y="' + (r[3] + r[5] / 2) + '">' + esc(r[0]) + '</text><text class="s" x="' + (r[2] + r[4] / 2) + '" y="' + (r[3] + r[5] / 2 + 20) + '">' + r[1] + "%</text>"; }).join("") + '</svg><p class="su">' + esc(T("The bedroom is weak: move the router, or add a mesh point near the door.")) + "</p></div>";
  }

  /* ---- AI & Agents */
  P.ai = function (a) {
    var n = +a || 0, tabs = [T("Overview"), T("Agents"), T("Activity"), T("Cost"), T("Can I run more?")];
    var ag = [["Claude Code", "C", C.coral, T("working"), "7%", "1.4 GB", 142, .9], ["Codex", "C", C.teal, T("idle"), "0%", ".6 GB", 38, .3], ["Ollama", "O", C.grey, T("working"), "6%", "5.1 GB", 96, .2]];
    var body = [
      function () { return grid(4, [num(T("Agents running"), "3", T("{0} working, {1} idle", 2, 1)), num(T("Cost today"), "$1.44", T("plans") + " · " + T("power") + " 210 Wh"), num(T("What they use"), "13%<small>CPU</small>", T("{0} of memory", "7.1 GB")), num(T("Room for more"), esc(T("Yes")), T("Free for heavy work"))]) + '<div class="g g21 mt"><div>' + card(esc(T("Worth a look")), '<div class="li">' + dot(1) + "<span><b>Codex</b><small>" + esc(T("Still running after the agent closed")) + " · node.exe</small></span>" + lnk(T("Look into it"), 'go="ai:2"').replace("lk", "lk e") + "</div>") + card(esc(T("Who's using this PC")), who("CPU", 13, 3) + who(T("Memory"), 22, 36) + who(T("GPU memory"), 41, 20) + '<p class="mu row">' + '<i class="d" style="background:' + C.ai + '"></i>' + esc(T("agents")) + ' <i class="d"></i>' + esc(T("you and the rest")) + "</p>") + "</div>" + card(esc(T("Today")), '<p class="mu">CPU</p>' + line([[wave(48, 14, 14, 4), C.ai, 1], [wave(48, 26, 20, 6), "var(--grey)"]], 300, 80, 60) + '<p class="mu mt">' + esc(T("Memory")) + "</p>" + line([[wave(48, 20, 8, 9), C.ai, 1], [wave(48, 56, 8, 2), "var(--grey)"]], 300, 80, 100)) + "</div>"; },
      function () { return '<div class="c">' + ag.map(function (x) { return '<div class="li">' + av(x) + "<span><b>" + x[0] + "</b><small>" + esc(x[3]) + " · " + x[4] + " · " + x[5].replace(/^\./, "0.") + '</small></span><span class="e su">' + esc(T("{0} min", x[6])) + "</span></div>"; }).join("") + "</div>" + card(esc(T("What started what")), '<div class="su" style="line-height:1.9">Windows Terminal<br>&nbsp;└ Claude Code<br>&nbsp;&nbsp;&nbsp;├ node.exe<br>&nbsp;&nbsp;&nbsp;└ git.exe</div>') + card(esc(T("Speed tests")), kv("example-8b · 4-bit", "41 tokens/s", 78) + kv("example-14b · 4-bit", "22 tokens/s", 42)); },
      function () { return card(esc(T("Agents and this PC over time")), line([[wave(72, 14, 16, 4), C.ai, 1], [wave(72, 28, 22, 7), "var(--grey)"]], 700, 130, 70)) + card(esc(T("Events in this time")), [[1, 612, "Codex", T("Still running after the agent closed")], [3, 575, "Ollama", "example-8b"], [3, 541, "Claude Code", T("working")]].map(function (x) { return '<div class="li">' + dot(x[0]) + '<span class="mu num">' + clock(x[1]) + "</span><span><b>" + x[2] + "</b><small>" + esc(x[3]) + "</small></span></div>"; }).join("")); },
      function () { return grid(3, [num(T("Today"), "$1.44", ""), num(T("This month"), "$31.60", ""), num(T("per agent hour"), "$0.41", "")]) + '<div class="g g2 mt">' + card(esc(T("My plans")), '<div class="li"><span><b>Claude</b></span><b class="e">$20</b></div><div class="li"><span><b>ChatGPT</b></span><b class="e">$20</b></div>') + card(esc(T("Each agent's share")), kv("Claude Code", "$0.79", 100) + kv("Codex", "$0.53", 67) + kv("Ollama · " + T("power"), "$0.12", 15)) + '</div><p class="mu mt">' + esc(T("Plans: monthly price × 12 ÷ 365 a day, all plans added.")) + "</p>"; },
      function () { return card(esc(T("What fits right now")), [["example-3b · 4-bit", "2.3 GB", 0], ["example-7b · 4-bit", "4.4 GB", 1], ["example-14b · 4-bit", "9.7 GB", 2], ["example-32b · 4-bit", "21 GB", 2]].map(function (x) { return '<div class="li">' + dot(x[2]) + "<span><b>" + x[0] + "</b><small>" + x[1] + '</small></span><b class="e ' + ["ok-t", "wa-t", "no-t"][x[2]] + '">' + esc([T("Fits"), T("Tight"), T("Not now")][x[2]]) + "</b></div>"; }).join(""), "", T("{0} free", "4.6 GB")) + card(esc(T("One more agent or worker")), '<b class="ok-t">' + esc(T("Yes")) + '</b> <span class="su">' + esc(T("Free for heavy work")) + "</span>") + '<p class="mu mt">' + esc(T("Weights + context memory + the runtime, roughly. A real model file's size wins over this.")) + "</p>"; }
    ];
    function who(k, x, y) { return '<div class="kv"><span>' + esc(k) + '</span><span class="bar2" style="height:7px"><i style="width:' + x + "%;background:" + C.ai + '"></i><i style="width:' + y + '%;background:var(--grey)"></i></span><b class="num">' + esc(T("{0} free", 100 - x - y + "%")) + "</b></div>"; }
    return title("ai", C.ai, T("AI agents"), "", pill(0, T("Free for heavy work"))) + '<div class="row mb">' + tabs.map(function (s, i) { return chip(s, 'go="ai:' + i + '"', i === n); }).join("") + "</div>" + (body[n] || body[0])();
  };

  /* ---- Streaming, Sports, Markets, Gamer, Outlook */
  P.strcheck = function () { return title("play", C.green, T("Stream check"), T("Which quality will play, and how to make it better."), btn(T("Can I stream 4K right now?"), 'do="stream"', "p")) + '<div id="out"></div>'; };
  P.stream = function () { return title("play", C.green, T("Your streams"), T("Your streams, and what spoils them")) + '<div class="c"><div class="ttl" style="margin:0">' + box("play", C.green) + "<div><h2>" + esc(T("Playing now")) + " · Example TV 4K</h2><p>" + esc(T("smooth so far")) + '</p></div><div class="r">' + btn(T("Stream check"), 'go="strcheck"') + '</div></div>' + line([[wave(80, 24, 14, 3), "var(--ok)", 1]], 700, 110, 45) + '<p class="mu">' + esc(T("Download")) + " · 24 Mb/s</p></div>" + card(esc(T("What you watched")), [["Example TV", 0, 118, 0], ["Example Live", 1, 94, 2], ["Example Movies", 2, 131, 0]].map(function (x) { return '<div class="li">' + dot(x[3] ? 1 : 0) + "<span><b>" + x[0] + "</b><small>" + esc(day(x[1]) + " · " + T("{0} min", x[2])) + '</small></span><span class="e ' + (x[3] ? "wa-t" : "ok-t") + '">' + esc(x[3] ? T("{0} dips", x[3]) : T("smooth")) + "</span></div>"; }).join("")); };
  P.sports = function () { return title("star", C.coral, T("Scores"), T("Is your stream ready?")) + '<div class="g g21"><div class="c"><h3>' + esc(T("Live scores")) + '<span class="r">' + esc(T("made-up teams")) + "</span></h3>" + [["North FC", 2, "South FC", 1, "78'"], ["River City", 0, "Lakeside", 0, "31'"], ["East United", 3, "West Rovers", 3, "FT"]].map(function (x) { return '<div class="li"><span style="flex:1;text-align:end"><b>' + x[0] + '</b></span><b class="big num">' + x[1] + " - " + x[3] + '</b><span style="flex:1"><b>' + x[2] + '</b></span><span class="mu">' + x[4] + "</span></div>"; }).join("") + "</div>" + card(esc(T("Will the match play smoothly?")), '<p class="ok-t"><b>' + esc(T("Yes")) + "</b></p>" + kv(T("Latency:"), "18 ms") + kv(T("Jitter:"), "2 ms") + kv(T("Packet loss:"), "0%")) + "</div>"; };
  P.trline = function () { return title("traffic", C.sea, T("Your line"), T("Your broker lags at the open? Check the line to it before the bell.")) + '<div class="g g21"><div class="c"><h3>' + esc(T("Watch your line to your broker")) + '<span class="r">broker.example.com</span></h3>' + line([[wave(90, 24, 9, 5).map(function (v, i) { return i === 52 || i === 53 ? 112 : v; }), "var(--bline)", 1]], 700, 150, 130, '<path d="M0 37H700" stroke="var(--wa)" stroke-dasharray="6 6" fill="none"/>') + '<p class="mu">' + esc(T("Slow moments today: ")) + "1 · " + clock(622) + "</p></div><div>" + card(esc(T("Ready for the open?")), '<div class="row">' + pill(0, T("Internet") + " 18 ms") + pill(0, "DNS 9 ms") + pill(0, T("clock") + " +4 ms") + "</div>") + "</div></div>"; };
  P.trade = function () { return title("chart", C.sea, T("Prices"), T("Your companies, currencies and the world's markets.")) + '<div class="g g2">' + card(esc(T("Companies")), [["Example Motors", "100.00", 1.2], ["Example Foods", "50.00", -.4], ["Example Software", "200.00", .3]].map(function (x) { return '<div class="li"><b>' + x[0] + '</b><span class="e num">' + x[1] + ' <span class="' + (x[2] < 0 ? "no-t" : "ok-t") + '">' + (x[2] > 0 ? "+" : "") + x[2].toFixed(1) + "%</span></span></div>"; }).join("")) + card(esc(T("Currencies")), kv("USD / CAD", "1.0000") + kv("EUR / CAD", "1.0000") + '<p class="mu">' + esc(T("Made-up data - nothing is sent.")) + "</p>") + "</div>"; };
  P.gamer = function () {
    var g = [["Valorant", "V", "#E0484A", 31], ["League of Legends", "L", "#3A86D8", 34], ["Counter-Strike 2", "C", "#B7791F", 27], ["Fortnite", "F", "#7A6FD8", 29], ["Rocket League", "R", "#2563EB", 42], ["Roblox", "R", "#6B7785", 58]], n = S.game || 0;
    return title("game", C.red, T("Gaming"), T("Your games, their servers, and your ping")) + '<div class="c">' + '<div class="five" style="border:0;margin:0;padding:0">' + [[T("Your ping right now"), live("net") + "<small>ms</small>"], [T("Jitter"), "1.8<small>ms</small>"], [T("Lost"), "0%"], [T("Link"), "Wi-Fi"], [T("Background"), esc(T("quiet"))]].map(function (x) { return "<div><p>" + esc(x[0]) + '</p><p class="big num">' + x[1] + "</p></div>"; }).join("") + '</div></div><div class="g g21 mt"><div class="c"><h3>' + g[n][0] + '<span class="r">' + esc(T("exact")) + "</span></h3>" + line([[wave(90, g[n][3], 9, n + 2), "var(--ok)", 1]], 700, 130, 90) + '<div class="row mt">' + btn(T("Ready to play?"), 'do="prematch"', "p") + btn(T("Why is my game lagging?"), 'do="lag"') + '</div><div id="out"></div></div><div class="c">' + g.map(function (x, i) { return '<button type="button" class="li" data-game="' + i + '"' + (i === n ? ' style="background:var(--sel)"' : "") + ">" + av(x) + "<span><b>" + x[0] + '</b></span><b class="e num">' + x[3] + " ms</b></button>"; }).join("") + "</div></div>";
  };
  P.outlook = function () { return title("outlook", C.blue, T("Outlook"), T("The weather, your network and this PC: how things are now, and what the last few days say about the next one.")) + '<div class="g g3">' + card(esc(T("Weather")), '<p class="big">-4°</p><p class="su">' + esc(T("Snow")) + "</p>" + kv(day(-1), "-2° / -9°") + kv(day(-2), "1° / -5°")) + card(esc(T("Your network")), kv(T("Router"), "2 ms") + kv(T("Internet"), "18 ms") + kv(T("Loss, recent"), "0.0%") + kv(T("Drops this week"), "1"), "", pill(0, T("Steady"))) + card(esc(T("This PC")), kv("CPU", live("cpu") + "%", 14) + kv(T("Memory"), live("mem") + "%", 58) + kv(T("Disk"), esc(T("{0} free", "64 GB")), 87, "var(--wa)"), "", pill(1, T("Look"))) + "</div>" + card(esc(T("When your internet is slowest")), line([[[14, 13, 13, 13, 14, 15, 17, 18, 18, 18, 18, 19, 18, 18, 19, 20, 22, 25, 31, 38, 44, 41, 28, 17], "var(--wa)", 1]], 700, 110, 50) + '<p class="mu">20:00 · 44 ms</p>', "mt"); };

  /* ---- History */
  P.changes = function () {
    var a = [[1, T("yesterday"), 1272, T("The internet went quiet"), T("{0} min", 6), "replay"], [0, T("yesterday"), 1278, T("The internet is back"), "", "replay"], [3, T("yesterday"), 1100, "Windows Update", "KB0000000", ""], [1, day(2), 610, "Photo Studio Helper", T("Starts with Windows"), "startup"], [3, day(3), 495, T("Windows started"), "", ""]], h = "";
    for (var d = 6; d >= 0; d--) { h += "<span>" + esc(day(d)) + "</span>"; for (var k = 0; k < 24; k++) { var v = d === 1 && k === 21 ? "no" : k > 18 && k < 22 && d % 2 ? "wa" : k > 6 && k < 23 && !(d === 0 && k > new Date().getHours()) ? "ok" : ""; h += v === "no" ? '<button type="button" data-go="replay" aria-label="' + esc(T("Replay")) + '"></button>' : '<i class="' + v + '"></i>'; } }
    return title("time", C.teal, T("What's happened"), T("Everything on this PC and network in the last 7 days")) + '<div class="c">' + a.map(function (x) { return "<" + (x[5] ? 'button type="button" data-go="' + x[5] + '"' : "div") + ' class="li"><span class="mu num" style="flex:0 0 128px">' + esc(x[1]) + " " + clock(x[2]) + "</span>" + dot(x[0]) + "<span><b>" + esc(x[3]) + "</b><small>" + esc(x[4]) + "</small></span></" + (x[5] ? "button" : "div") + ">"; }).join("") + "</div>" + card(esc(T("When were there problems?")), '<div class="heat">' + h + '</div><p class="mu row mt">' + dot(0) + esc(T("all good")) + " " + dot(1) + esc(T("busy / slow")) + " " + dot(2) + esc(T("problem")) + "</p>") + card(esc(T("Data usage and what's normal · counted on this PC, never sent")), kv(T("Today"), "2.0 GB", 24) + kv(T("This month"), "31 GB", 62));
  };
  var DAY = wave(289, 18, 5, 3).map(function (v, i) { return i >= 254 && i < 256 ? 0 : i > 228 && i < 254 ? v + 16 : v; });
  P.replay = function () { return title("time", C.teal, T("Replay"), T("yesterday") + " · " + day(1)) + '<div class="c">' + line([[DAY, "var(--bline)", 1]], 1000, 130, 60, '<rect x="' + 254 / 288 * 1000 + '" y="0" width="9" height="130" fill="var(--no)" opacity=".6"/>') + '<input type="range" id="rp" min="0" max="1435" step="1" value="1273" aria-label="' + esc(T("Replay")) + '"><div class="row">' + [[-10, "-10 min"], [-1, "-1 min"], [1, "+1 min"], [10, "+10 min"]].map(function (x) { return btn(x[1], 'mv="' + x[0] + '"'); }).join("") + btn(T("Next problem"), "np") + '<b class="e num big" id="rt"></b></div></div><div class="c mt" id="rv" role="status"></div>'; };
  function replay() {
    var m = +$("#rp").value, bad = m >= 1272 && m < 1278, slow = m >= 1145 && m < 1272, v = DAY[Math.min(288, Math.floor(m / 5))];
    $("#rt").textContent = clock(m);
    $("#rv").innerHTML = "<h2>" + esc(bad ? T("Your router answers, but the internet beyond it doesn't.") : slow ? T("Your provider was slow. Your Wi-Fi was fine.") : T("Nothing looked wrong.")) + '</h2><div class="five">' + [[0, T("This PC"), 9 + m % 7 + "<small>% CPU</small>"], [0, T("Your router"), "2<small>ms</small>"], [bad ? 2 : slow ? 1 : 0, T("The internet"), bad ? esc(T("no answer")) : Math.round(v) + "<small>ms</small>"], [bad ? 2 : 0, T("Lost replies"), (bad ? 100 : 0) + "<small>%</small>"], [0, T("Wi-Fi signal"), "86<small>%</small>"]].map(function (x) { return "<div><p>" + dot(x[0]) + esc(x[1]) + '</p><p class="big num">' + x[2] + "</p></div>"; }).join("") + "</div>";
  }

  /* ---- Learn, phone, settings */
  P.learn = function () { return title("learn", C.violet, T("Learn"), T("Pick a goal. New to networking? Start here. Want to play? Games and Labs. Search above shows everything at once.")) + grid(4, [["home", T("Using AdeeboMeter"), 4, 4], ["star", T("Start here"), 6, 8], ["app", T("How your packets talk"), 5, 17], ["server", T("Inside the internet"), 0, 7], ["call", T("Inside the mobile network"), 0, 7], ["lock", T("Locks and keys"), 3, 9], ["windows", T("Inside Windows"), 2, 18], ["pc", T("Teams and office apps"), 0, 4], ["play", T("Streaming"), 1, 9], ["money", T("Money & investing"), 0, 31], ["flask", T("Labs"), 0, 13], ["game", T("Games"), 7, 40]].map(function (x) { return '<button type="button" class="tl" data-open="/learn/">' + box(x[0], C.violet) + "<span><b>" + esc(x[1]) + "</b>" + bar(x[2] / x[3] * 100) + '</span><span class="e num">' + x[2] + "/" + x[3] + "</span></button>"; })); };
  P.windows = function () { return title("windows", C.violet, T("Inside Windows"), T("What all those processes and services are for.")) + card(esc(T("Who started whom")), '<div style="line-height:2" dir="ltr">' + [[0, "System"], [1, "smss.exe"], [0, "wininit.exe"], [1, "services.exe"], [2, "svchost.exe"], [2, "MsMpEng.exe"], [1, "lsass.exe"], [0, "winlogon.exe"], [1, "explorer.exe"], [2, "msedge.exe"], [2, "ms-teams.exe"], [2, "AdeeboMeter.exe"]].map(function (x) { return '<div style="padding-left:' + x[0] * 24 + 'px">' + (x[0] ? "└ " : "") + (x[0] === 2 || x[0] === 0 ? "<b>" + x[1] + "</b>" : x[1]) + "</div>"; }).join("") + "</div>"); };
  P.phone = function () { return title("link", "", T("Your phone"), T("Everything this PC does with your phone, in one place. Sealed end to end: the relay passes on messages it can't read.")) + '<div class="g g2">' + card(esc(T("Link your phone")), '<p class="su mb">' + esc(T("See this PC and run its checks from your phone - on mobile data or any Wi-Fi. No account. One phone at a time, 30 minutes, and nothing happens until you press Allow here.")) + "</p>" + btn(T("See the phone app"), 'open="/app.html"', "p")) + card(esc(T("Checks that need both")), ["phonevs", "phoneweek", "phspeed", "phvpn"].map(function (i) { return '<button type="button" class="li" data-go="toolbox:' + i + '"><b>' + esc(T0(KIT.t[i][0])) + '</b><span class="e">' + ic("go", "flip") + "</span></button>"; }).join("")) + "</div>"; };
  P.settings = function () {
    var on = S.set || (S.set = { 0: 1, 1: 1, 2: 0, 3: 1, 4: 0 }), a = [T("Start with Windows"), T("Watch the internet"), T("Outage map"), T("History"), T("Watch AI agents")];
    return title("gear", "", T("Settings"), "") + '<div class="g g2">' + card(esc(T("How should the app look and start?")), '<p class="mu mb">' + esc(T("Language")) + '</p><div class="row">' + LANGS.map(function (l) { return chip(l[1], 'lang="' + l[0] + '"', l[0] === LANG); }).join("") + '</div><p class="mu mt mb">' + esc(T("Colours")) + '</p><div class="row">' + chip(T("Light"), 'look="light"', root.dataset.look === "light") + chip(T("Dark"), 'look="dark"', root.dataset.look === "dark") + "</div>") + card(esc(T("How much should it watch?")), a.map(function (s, i) { return '<div class="li"><b>' + esc(s) + '</b><button type="button" class="ch e' + (on[i] ? " on" : "") + '" data-set="' + i + '" aria-pressed="' + !!on[i] + '">' + esc(on[i] ? T("On") : T("Off")) + "</button></div>"; }).join("")) + "</div>";
  };

  /* ---- Terminal: a few commands, and every tool by its name */
  P.shell = function () { return ""; };
  function terminal(host) {
    host.innerHTML = '<div class="term" id="tm"><div class="logo">AdeeboMeter</div><span class="d1">Terminal · 2.0.0 · every tool is a command, every page is a folder</span>\n\n<span class="b1">Ready-made scripts</span>\n  <span class="g1">./network-check.sh</span>   your connection, step by step\n  <span class="g1">./system-check.sh</span>    what is slowing this PC down\n\n<span class="d1">Try: help · status · ls pages · mtr example.com · df -h · top</span>\n<div id="to"></div><form id="tc"><span class="g1">you@demo-pc:/$</span><input id="ti" autocomplete="off" autocapitalize="off" spellcheck="false" aria-label="' + esc(T("Terminal")) + '"></form></div>';
    if (matchMedia("(min-width:861px)").matches) $("#ti").focus({ preventScroll: true });
  }
  var hist = [], hi = 0;
  function cmd(s) {
    if (!KIT) return kit(function () { cmd(s); });
    function put(o) { if (!$("#to")) return; $("#to").insertAdjacentHTML("beforeend", '<span class="g1">you@demo-pc:/$</span> ' + esc(s) + "\n" + (o ? o + "\n" : "") + "\n"); $("#tm").scrollTop = 1e6; }
    var a = s.trim().split(/\s+/), c = a[0] || "", o = "", k = { 0: "g1", 1: "y1", 2: "r1", 3: "d1" };
    function res(l) { return l.map(function (r) { return r[0] < 0 ? '\n<span class="b1">' + esc(r[1]) + "</span>" : '<span class="' + k[r[0]] + '">●</span> ' + esc(r[1]) + "  " + esc(r[2]) + (r[3] ? '\n  <span class="d1">' + esc(r[3]) + "</span>" : ""); }).join("\n"); }
    var pages = []; SECS.forEach(function (x) { pages = pages.concat(x[2]); });
    if (!c) o = "";
    else if (c === "help") o = 'status  ls  cd  open &lt;page&gt;  df -h  top  ping &lt;host&gt;  clear\n<span class="d1">and every tool by its short name: ' + Object.keys(KIT.t).slice(0, 26).join(" ") + " ... (" + Object.keys(KIT.t).length + ")  ls tools shows them all</span>";
    else if (c === "status") o = '<span class="g1">All quiet.</span> CPU ' + show("cpu") + "% · router " + show("gw") + " ms · internet " + show("net") + " ms · names " + show("dns") + " ms";
    else if (c === "ls") o = /tools/.test(s) ? '<span class="b1">' + Object.keys(KIT.t).join("  ") + "</span>" : /pages/.test(s) ? '<span class="b1">' + pages.join("  ") + "</span>" : '<span class="b1">data/  pages/  tools/</span>';
    else if (c === "cd" || c === "open") { var p = (a[1] || "").replace(/^.*\//, ""); if (has(p)) return go(p); o = c === "cd" ? "" : '<span class="r1">open: no such page</span>'; }
    else if (c === "df") o = "Drive   Size    Used   Free  Use%\nC:      512G    448G    64G   88%\nD:      2.0T    610G   1.4T   30%";
    else if (c === "top") o = PROC.slice().sort(function (x, y) { return y[3] - x[3]; }).slice(0, 6).map(function (x) { return (x[3].toFixed(1) + "%").padEnd(8) + (x[2] + " MB").padEnd(10) + x[1]; }).join("\n");
    else if (c === "ping") { var h = esc(a[1] || "example.com"); o = [18, 17, 19, 18].map(function (v) { return "Reply from 203.0.113.10 (" + h + "): time=" + v + "ms"; }).join("\n") + '\n<span class="g1">4 sent, 4 received, 0% lost</span>'; }
    else if (/network-check/.test(c)) return results(["gateway", "dnscmp", "mtr"], function (r) { put(r.map(res).join("\n")); });
    else if (/system-check/.test(c)) return result("mypc", function (r) { put(res(r)); });
    else if (Object.prototype.hasOwnProperty.call(KIT.t, c)) return result(c, function (r) { put('<span class="d1">' + esc(T0(KIT.t[c][0])) + "</span>\n" + res(r)); });
    else if (c === "clear") { $("#to").innerHTML = ""; return; }
    else o = '<span class="r1">' + esc(c) + ": not a command here</span> - type help";
    put(o);
  }

  /* ---- the frame */
  function draw() {
    D.title = T("AdeeboMeter, the app demo"); root.lang = LANG; var ar = LANG === "ar"; D.body.dir = ar ? "rtl" : "ltr";
    $("#home").innerHTML = ic("back", "flip") + esc(T("Back to website")); $("#note").textContent = T("Simulated PC. Nothing on your device is scanned."); $("#get").textContent = T("Download");
    $("#home").href = LANG === "en" ? "/" : "/" + LANG + "/"; $("#get").href = $("#home").getAttribute("href") + "#get"; time();
    var chev = ic("down");
    $("#win").innerHTML = '<div class="tb"><img src="/img/logo.svg" alt=""><span dir="ltr" style="text-align:start">AdeeboMeter - Your PC. Your network. Human-readable. Agent-ready.</span><button type="button" data-corner aria-label="' + esc(T("Minimise")) + '">' + ic("min") + '</button><button type="button" data-max aria-label="' + esc(T("Maximise")) + '">' + ic("max") + '</button><button type="button" class="x" data-corner aria-label="' + esc(T("Close")) + '">' + ic("x") + "</button></div>" +
      '<nav class="side" id="side" aria-label="' + esc(T("Sections")) + '">' + sideBar() + '<span class="sp"></span><button type="button" data-sec="phone">' + ic("link") + esc(T("Your phone")) + '</button><button type="button" data-sec="settings">' + ic("gear") + esc(T("Settings")) + '</button><div class="st"><p style="justify-content:flex-start;gap:8px;align-items:center">' + dot(0) + "<b>" + esc(T("All quiet")) + "</b></p><p><span>CPU</span><span class='num'>" + live("cpu") + "%</span></p><p><span>RAM</span><span class='num'>" + live("mem") + "%</span></p></div></nav>" +
      '<div class="main"><header class="hd"><button type="button" class="menu" data-menu aria-label="' + esc(T("Sections")) + '">' + ic("menu") + '</button><span class="nm" id="nm"></span><button type="button" class="fld v" data-pop="view">' + ic("mood") + "<i>" + esc(T("View")) + "</i> " + esc(T("My setup")) + chev + '</button><button type="button" class="fld s" data-find>' + ic("search") + "<span>" + esc(T("Search tools, pages, problems")) + '</span><kbd>Ctrl K</kbd></button><button type="button" class="fld lg2" data-pop="lang">' + ic("world") + "<span>" + LANGS.filter(function (l) { return l[0] === LANG; })[0][1] + "</span>" + chev + '</button><button type="button" class="sw" data-flip aria-label="' + esc(T("Light or dark")) + '"><i>' + ic(root.dataset.look === "dark" ? "moon" : "sun") + '</i></button><button type="button" class="fld bk" data-corner>' + esc(T("Back to corner")) + "</button></header>" +
      '<div class="page"><div class="tabs" role="tablist" id="tabs"></div><div class="body" id="body" tabindex="-1"></div></div><footer class="ft"><b>' + esc(T("AdeeboMeter itself")) + "</b><span>0.0% CPU</span><span>51 MB</span><span>" + esc(T("Esc takes you back to the corner")) + "</span><span>2.0.0</span></footer></div>";
    page(); widget();
  }
  function page() {
    timers.forEach(clearTimeout); timers = []; pop();
    var s = secOf(cur), b = $("#body"), t = $("#tabs"); $("#nm").textContent = s ? secName(s[0]) : pageName(cur); $("#mo").classList.toggle("on", !S.nav && !!s && MORE.indexOf(s[0]) >= 0);
    D.querySelectorAll("#side [data-sec]").forEach(function (x) { var on = x.dataset.sec === (s ? s[0] : cur); x.classList.toggle("on", on); if (on) x.setAttribute("aria-current", "page"); else x.removeAttribute("aria-current"); });
    t.hidden = !s || s[2].length < 2;
    if (!t.hidden) { t.innerHTML = s[2].map(function (p) { var on = p === (UNDER[cur] || cur); return '<button type="button" role="tab" aria-selected="' + on + '" class="' + (on ? "on" : "") + '" data-go="' + p + '">' + esc(pageName(p)) + ({ procs: "<i>142</i>", conn: "<i>31</i>" }[p] || "") + "</button>"; }).join(""); var o = $(".on", t); t.scrollLeft = Math.max(0, o.offsetLeft - t.clientWidth / 2); }
    var term = $("#tm"); if (term) term.remove(); b.hidden = cur === "shell";
    if (cur === "shell") { var h = D.createElement("div"); h.style.display = "contents"; b.after(h); var old = b.parentNode.querySelectorAll("[data-t]"); old.forEach(function (x) { x.remove(); }); h.setAttribute("data-t", ""); terminal(h); return; }
    if (/^(toolbox|calc|care|phone)$/.test(cur) && !KIT) { var at = cur + arg; b.innerHTML = '<p class="su" role="status">' + esc(T("Checking...")) + "</p>"; kit(function () { if (cur + arg === at) page(); }); return; }
    b.innerHTML = (UNDER[cur] && cur !== "passport" ? '<div class="row mb"><button type="button" class="b" data-go="' + UNDER[cur] + '">' + ic("back", "flip") + esc(pageName(UNDER[cur])) + "</button></div>" : "") + P[cur](arg); b.scrollTop = 0; fill(); if (cur === "security") result("pcsecure", function (r) { var o = $("#sr"); if (o) o.innerHTML = rows([[1, "Drive encryption - BitLocker OFF for C:", "A lost or stolen laptop gives away everything on it."]].concat(r.slice(2).filter(function (x) { return x[1] !== "Updates paused"; }))); }); b.querySelectorAll("[data-map]").forEach(drawMap); if (cur === "replay") replay();
  }
  /* the long tool list grows as it is scrolled */
  function fill() {
    var r = $("#rest"); if (!r) return;
    new IntersectionObserver(function (e, o) { if (!e[0].isIntersecting) return; o.disconnect(); if (!r.isConnected) return; var n = +r.dataset.n, q = KIT.q[n]; r.insertAdjacentHTML("beforebegin", toolList(q[0], "")); r.dataset.n = n + 1; if (n + 1 < KIT.q.length) fill(); else r.remove(); }, { root: $("#body"), rootMargin: "300px" }).observe(r);
  }
  function redraw() { var b = $("#body"), y = b.scrollTop; page(); b.scrollTop = y; }
  function go(to, keep) {
    var a = to.split(":"); cur = has(a[0]) ? a[0] : "overview"; arg = a[1] || ""; if (cur === "storage") S.disk = undefined;
    $("#side").classList.remove("open"); show_(true); page(); if (!keep && !EMBED) { var u = "#" + to; if (location.hash !== u) try { history.pushState(null, "", u); } catch (e) { return; } }
  }
  function show_(on) { $("#win").hidden = !on; $("#wid").hidden = on; $("#say").hidden = true; $("#task").classList.toggle("on", on); }
  function widget() {
    var w = 240, h = 38; function p(a, t) { return a.map(function (v, i) { return (i ? "L" : "M") + (i * w / (a.length - 1)).toFixed(1) + " " + (h - v / t * h).toFixed(1); }).join(""); }
    $("#wid").innerHTML = '<header><img src="/img/logo.svg" alt="">AdeeboMeter <span class="pill ok t" style="padding:0 9px">OK</span></header><h2>' + esc(T("All quiet. Nothing to fix - go get coffee.")) + "</h2><ul>" + [[0, T("This PC"), live("cpu") + "% CPU"], [0, T("Router"), live("gw") + " ms"], [0, T("Internet"), live("net") + " ms"], [3, T("Traffic"), "↓ " + live("down") + "  ↑ " + live("up") + " Mb/s"]].map(function (x) { return "<li>" + dot(x[0]) + esc(x[1]) + '<b class="num">' + x[2] + "</b></li>"; }).join("") + '</ul><svg class="g" viewBox="0 0 240 38" preserveAspectRatio="none" aria-hidden="true"><path id="wd" fill="none" stroke="var(--bline)" stroke-width="1.5" d="' + p(H.d, 20) + '"/><path id="wu" fill="none" stroke="#E36209" stroke-width="1.5" d="' + p(H.u, 20) + '"/></svg>';
    widget.p = p;
  }
  function tick() {
    function near(k, base, amp) { L[k] = Math.max(.1, base + (Math.random() - .5) * amp); }
    near("cpu", 16, 6); near("mem", 58, 2); near("gw", 2, 1.4); near("net", 18, 4); near("dns", 9, 4); near("down", 3.4, 4); near("up", .6, .7);
    D.querySelectorAll("[data-live]").forEach(function (e) { var v = show(e.dataset.live); if (e.textContent !== v) e.textContent = v; });
    if (!$("#wid").hidden) { H.d.shift(); H.d.push(L.down * 2.6); H.u.shift(); H.u.push(L.up * 4); $("#wd").setAttribute("d", widget.p(H.d, 20)); $("#wu").setAttribute("d", widget.p(H.u, 20)); }
    time();
  }
  /* one timer, and none at all while the page is hidden */
  var pulse = 0;
  function beat() { clearInterval(pulse); pulse = D.hidden ? 0 : setInterval(tick, 2000); }
  D.addEventListener("visibilitychange", beat);
  function nowMin() { var d = new Date(); return d.getHours() * 60 + d.getMinutes(); }
  function time() { var s = clock(nowMin()); if ($("#ck").textContent !== s) $("#ck").textContent = s; }

  /* search, as Ctrl+K in the app */
  var pick = 0, before = null;
  function find() {
    if ($("#pal")) return; before = D.activeElement;
    var d = D.createElement("div"); d.className = "pal"; d.id = "pal"; d.innerHTML = '<div role="dialog" aria-modal="true" aria-label="' + esc(T("Search anything")) + '"><input id="pq" autocomplete="off" role="combobox" aria-expanded="true" aria-controls="pl" placeholder="' + esc(T("Search tools, pages, problems")) + '" aria-label="' + esc(T("Search tools, pages, problems")) + '"><ul id="pl" role="listbox"></ul><p class="k">↑↓ · Enter · Esc</p></div>';
    $("#win").append(d); hits(""); $("#pq").focus();
  }
  function shut() { var p = $("#pal"); if (p) { p.remove(); if (before && before.isConnected) before.focus(); } }
  function hits(q) {
    if (!KIT) { kit(function () { var i = $("#pq"); if (i) hits(i.value); }); return; }
    var f = q.trim().toLowerCase().split(/\s+/), out = "", n = 0;
    function ok(s) { s = s.toLowerCase(); return f.every(function (w) { return s.indexOf(w) >= 0; }); }
    function part(h, a) { if (a.length) out += '<li class="h" role="presentation">' + esc(h) + "</li>" + a.map(function (x) { return '<li role="presentation"><button type="button" role="option" id="ph' + n + '" aria-selected="false" data-hit="' + x[3] + '">' + box(x[0]) + "<span><b>" + esc(x[1]) + "</b><small>" + esc(x[2]) + "</small></span></button></li>" + (n++, ""); }).join(""); }
    var pr = problems().filter(function (x) { return ok(x[2] + " " + x[3]); }).map(function (x) { return [x[0], x[2], x[3], x[4][0] === "@" ? x[4].slice(1) : "toolbox:" + x[4]]; });
    var pg = []; SECS.forEach(function (s) { s[2].forEach(function (p) { if (ok(pageName(p) + " " + secName(s[0]) + " " + p)) pg.push([s[1], pageName(p), secName(s[0]), p]); }); });
    var tl = Object.keys(KIT.t).filter(function (i) { var t = KIT.t[i]; return ok(i + " " + t[0] + " " + t[1] + " " + T0(t[0]) + " " + T0(t[1])); }).map(function (i) { return [QC[qOf(i)[0]][0], T0(KIT.t[i][0]), TD(KIT.t[i][1]), "toolbox:" + i]; });
    if (!q.trim()) { pg = pg.filter(function (x) { return /^(break|storage|ai|replay)$/.test(x[3]); }); pr = pr.slice(0, 3); tl = tl.slice(0, 2); }
    part(T("Fix a problem"), pr.slice(0, 5)); part(T("Pages"), pg.slice(0, 6)); part(T("Tools"), tl.slice(0, 12));
    $("#pl").innerHTML = out || '<li class="h">' + esc(T("Nothing found")) + "</li>"; pick = 0; mark(0);
  }
  function mark(by) { var a = D.querySelectorAll("#pl [data-hit]"); if (!a.length) return; if (a[pick]) { a[pick].classList.remove("on"); a[pick].setAttribute("aria-selected", "false"); } pick = (pick + by + a.length) % a.length; a[pick].classList.add("on"); a[pick].setAttribute("aria-selected", "true"); $("#pq").setAttribute("aria-activedescendant", a[pick].id); if (by) a[pick].scrollIntoView({ block: "nearest" }); }
  function pop(el, kind) {
    var o = $(".pop"), was = o && o.dataset.k; if (o) o.remove(); if (!el || was === kind) return;
    var p = D.createElement("div"), r = el.getBoundingClientRect(), w = $("#win").getBoundingClientRect(); p.className = "pop"; p.dataset.k = kind;
    p.innerHTML = kind === "lang" ? LANGS.map(function (l) { return '<button type="button" data-lang="' + l[0] + '" lang="' + l[0] + '" class="' + (l[0] === LANG ? "on" : "") + '">' + l[1] + "</button>"; }).join("") : [["mood", T("My setup"), "overview"], ["game", T("Gamer"), "gamer"], ["ai", T("AI & Agents"), "ai"], ["play", T("Streaming"), "stream"], ["traffic", T("Markets"), "trade"]].map(function (x) { return '<button type="button" data-go="' + x[2] + '">' + ic(x[0]) + esc(x[1]) + "</button>"; }).join("");
    $("#win").append(p); p.style.top = r.bottom - w.top + 4 + "px"; p.style.left = Math.max(6, Math.min(r.left - w.left, w.width - p.offsetWidth - 6)) + "px"; $("button", p).focus();
  }
  function script(src, then, bad) { var s = D.createElement("script"); s.src = src; s.onload = then; s.onerror = bad || null; D.head.append(s); }
  function speak(code, then) { if (!LANGS.some(function (l) { return l[0] === code; })) code = "en"; function set() { LANG = code; store("am-demo-lang", code); then(); } if (code === "en") { W = {}; return set(); } script("/demo/" + code + ".js", function () { W = window.DEMO_WORDS; LANG = code; if (KIT) more(set); else set(); }, function () { W = {}; code = "en"; set(); }); }
  function look(v) { root.dataset.look = v; store("am-demo-look", v); var i = $(".sw i"); if (i) i.innerHTML = ic(v === "dark" ? "moon" : "sun"); if (cur === "settings") redraw(); }
  function corner() { shut(); pop(); show_(false); $("#tray").focus({ preventScroll: true }); }

  var keep = { span: 1, gspan: 1, trip: 1, sort: 1, conn: 1, game: 1, proc: 1 };
  D.addEventListener("click", function (e) {
    var b = e.target.closest("button,[data-cut],#wid"); if (e.target.id === "pal") return shut();
    if (!b) { if (!e.target.closest(".pop")) pop(); if (!e.target.closest("#side")) $("#side").classList.remove("open"); return; }
    var d = b.dataset;
    if (b.id === "wid" && EMBED) { go(cur, true); return; }
    if (b.id === "wid") { $("#say").hidden = false; $("#say").textContent = T("The corner widget lets your clicks through. Open the app from its icon by the clock."); return; }
    if (d.pop) return pop(b, d.pop); pop();
    if (d.hit) { shut(); return go(d.hit); }
    if (d.go) return go(d.go);
    if (d.sec) { var s = SECS.filter(function (x) { return x[0] === d.sec; })[0]; return go(s ? s[2][0] : d.sec); }
    if (d.lang) return speak(d.lang, function () { draw(); });
    if (d.look) return look(d.look);
    if (d.open) { location.href = d.open; return; }
    if ("flip" in d) return look(root.dataset.look === "dark" ? "light" : "dark");
    if ("corner" in d) return corner();
    if ("max" in d && EMBED) { try { top.location.href = "/demo.html?lang=" + LANG + "#" + cur + (arg ? ":" + arg : ""); } catch (x) { open("/demo.html#" + cur); } return; }
    if ("max" in d) return $("#win").classList.toggle("max");
    if ("menu" in d) { $("#side").classList.toggle("open"); e.stopPropagation(); return; }
    if ("find" in d) return find();
    if ("ask" in d) { S.ask = !S.ask; return redraw(); }
    if ("details" in d) { S.det = !S.det; return redraw(); }
    if ("more" in d) { S.nav = !S.nav; b.setAttribute("aria-expanded", S.nav); $("#ml").hidden = !S.nav; var in4 = secOf(cur); b.classList.toggle("on", !S.nav && !!in4 && MORE.indexOf(in4[0]) >= 0); e.stopPropagation(); return; }
    if ("app" in d) { if ($("#win").hidden) { show_(true); } else if (b.id === "task") corner(); return; }
    for (var k in keep) if (k in d) { S[k] = +d[k]; return redraw(); }
    if ("disk" in d) { S.disk = d.disk || undefined; return redraw(); }
    if ("cap" in d) { S.cap = !S.cap; return redraw(); }
    if (d.flow) { if (S.flow[d.flow]) delete S.flow[d.flow]; else S.flow[d.flow] = 1; return redraw(); }
    if (d.set) { S.set[d.set] = S.set[d.set] ? 0 : 1; return redraw(); }
    if (d.cut) { S.cut = +d.cut; redraw(); return send(); }
    if ("mend" in d) { S.cut = undefined; redraw(); return send(); }
    if ("send" in d) return send();
    if ("home" in d) { var o = $("#out"); o.innerHTML = walk(); return o.scrollIntoView({ block: "nearest" }); }
    if ("brk" in d) return findBreak();
    if ("mv" in d || "np" in d) { var r = $("#rp"); r.value = "np" in d ? 1273 : +r.value + +d.mv; return replay(); }
    if (d["do"]) { var t = $("#out"), id = d["do"]; run(t, id, function () { t.firstChild.insertAdjacentHTML("afterbegin", '<p class="row mb"><b>' + esc(T0(KIT.t[id][0])) + "</b>" + lnk(T("Toolbox"), 'go="toolbox:' + id + '"') + "</p>"); }); t.scrollIntoView({ block: "nearest" }); return; }
    if ("again" in d) { b.disabled = true; b.textContent = T("Checking..."); later(function () { if (b.isConnected) { b.disabled = false; b.textContent = T("Check again"); } }, 1200); }
  });
  D.addEventListener("submit", function (e) {
    e.preventDefault(); var f = e.target;
    if (f.id === "tf") run($("#out"), arg); else if (f.id === "df") checkDest(); else if (f.id === "tc") { var i = $("#ti"), v = i.value; i.value = ""; if (v) { hist.push(v); hi = hist.length; } cmd(v); }
  });
  D.addEventListener("input", function (e) {
    var t = e.target; if (t.id === "pq") hits(t.value); else if (t.id === "tq") $("#tl").innerHTML = toolList(arg[0] === "=" ? arg.slice(1) : "", t.value, t.value ? 0 : 2), fill(); else if (t.id === "rp") replay();
  });
  D.addEventListener("keydown", function (e) {
    var typing = /INPUT|SELECT/.test(e.target.tagName), open = !$("#win").hidden;
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") { e.preventDefault(); show_(true); return $("#pal") ? shut() : find(); }
    if ($("#pal")) { if (e.key === "Escape") { e.preventDefault(); shut(); } else if (e.key === "ArrowDown" || e.key === "ArrowUp") { e.preventDefault(); mark(e.key === "ArrowDown" ? 1 : -1); } else if (e.key === "Enter") { e.preventDefault(); var h = $("#pl .on"); if (h) h.click(); } else if (e.key === "Tab") { e.preventDefault(); $("#pq").focus(); } return; }
    if (e.target.id === "ti" && (e.key === "ArrowUp" || e.key === "ArrowDown")) { e.preventDefault(); hi = Math.max(0, Math.min(hist.length, hi + (e.key === "ArrowUp" ? -1 : 1))); e.target.value = hist[hi] || ""; return; }
    if ((e.key === "Enter" || e.key === " ") && e.target.dataset && e.target.dataset.cut) { e.preventDefault(); e.target.dispatchEvent(new MouseEvent("click", { bubbles: true })); return; }
    if (e.key === "Escape" && open) { if ($(".pop")) return pop(); if ($("#side").classList.contains("open")) return $("#side").classList.remove("open"); return corner(); }
    if (e.key === "/" && !typing && open) { e.preventDefault(); find(); }
  });
  var popped = null;   /* a new page in the address tells both: drawn once */
  addEventListener("popstate", function () { popped = location.hash; setTimeout(function () { popped = null; }, 50); go(location.hash.slice(1) || "overview", true); });
  addEventListener("hashchange", function () { if (location.hash === popped) return; go(location.hash.slice(1) || "overview", true); });

  var want = new URLSearchParams(location.search).get("lang") || store("am-demo-lang") || "en";
  root.dataset.look = store("am-demo-look") === "light" ? "light" : "dark";
  speak(want, function () { var h = location.hash.slice(1).split(":"); if (has(h[0])) { cur = h[0]; arg = h[1] || ""; } draw(); show_(true); time(); D.body.classList.add("up"); beat(); });
})();
