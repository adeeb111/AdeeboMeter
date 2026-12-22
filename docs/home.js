// The home page: the demo's first click, old links to parts that moved, and the update notice.
(function () {
  "use strict";
  var m = /^\/(fr|es|ar|bn|zh)\//.exec(location.pathname), pre = m ? "/" + m[1] : "";
  // the app, old links and search results still open /#feedback, /#donate, /#theory...
  function moved() {
    var to = { theory: "/how-it-works.html", policy: "/how-it-works.html#policy", feedback: "/feedback.html#feedback", donate: "/feedback.html#donate", phone: "/app.html" }[location.hash.slice(1)];
    if (to) { location.replace(pre + to); return; }
    if (location.hash === "#install") { var g = document.getElementById("get"); if (g) g.scrollIntoView(); }
  }
  addEventListener("hashchange", moved); moved();

  // the demo is fetched on the first click, not with the page
  var sim = document.getElementById("sim"), loading = false;
  function T(k) { return window.AdeeboMeterLocale ? AdeeboMeterLocale.t(k) : k; }
  function start(n) {
    if (window.AmTry) { window.AmTry(sim, n); return; }
    if (loading) return; loading = true;
    var s = document.createElement("script"); s.src = "/try.js";
    s.onload = function () { loading = false; window.AmTry(sim, n); };
    s.onerror = function () { loading = false; s.remove(); sim.querySelector(".idle h2").textContent = T("The demo didn't load. Check your connection and try again."); };
    document.head.appendChild(s);
  }
  sim.addEventListener("click", function (e) { var b = e.target.closest(".idle [data-m]"); if (b) start(+b.getAttribute("data-m")); });
  document.getElementById("try").addEventListener("click", function () { start(0); if (innerWidth <= 920) sim.scrollIntoView({ block: "start" }); });

  // the download button always points at the newest release (falls back to the link built into the page)
  try {
    fetch('https://api.github.com/repos/adeeb111/AdeeboMeter/releases/latest', { headers: { Accept: 'application/vnd.github+json' } })
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (rel) {
        if (!rel || !rel.assets) { cantCheck(); return; }
        var a = rel.assets.filter(function (x) { return /-win64\.zip$/.test(x.name); })[0];
        if (!a) return;
        document.querySelectorAll('a.dl').forEach(function (el) { el.href = a.browser_download_url; });
        var v = (rel.tag_name || '').replace(/^v/, '');
        if (v) document.querySelectorAll('.ver').forEach(function (el) { el.textContent = el.textContent.replace(/\d+(\.\d+){1,3}/, v); });   /* keeps the word in the page's language */
        // "Check for updates" from inside the app opens this page with ?v=<your version>
        var mine = (new URLSearchParams(location.search)).get('v');
        if (mine && !/^\d{1,3}(\.\d{1,4}){1,3}$/.test(mine)) mine = null;   /* only a version number is ever shown back */
        if (mine && v) {
          var newer = v.split('.').map(Number).some(function (n, i, a) { var m = mine.split('.').map(Number); for (var j = 0; j < Math.max(a.length, m.length); j++) { var x = a[j] || 0, y = m[j] || 0; if (x !== y) return x > y; } return false; });
          var b = document.getElementById('update');
          var ahead = mine.split('.').map(Number).some(function (x, i, m) { var a = v.split('.').map(Number); for (var j = 0; j < Math.max(a.length, m.length); j++) { var p = m[j] || 0, q = a[j] || 0; if (p !== q) return p > q; } return false; });
          var vals = { v: v, mine: mine }, F = window.AdeeboMeterLocale ? AdeeboMeterLocale.format : function (k, o) { return k.replace(/\{(\w+)\}/g, function (t, n) { return o[n]; }); };   /* in the page's language */
          b.textContent = F(newer ? 'AdeeboMeter {v} is out - you have {mine}. Download it below and choose Update.' : ahead ? 'You\u2019re ahead - {mine} is newer than the latest release ({v}).' : 'You\u2019re up to date - {mine} is the latest version.', vals);
          b.className = 'upd ' + (newer ? 'new' : 'ok'); b.hidden = false;
          if (location.hash === '#update') window.scrollTo(0, 0);
        }
      }).catch(function () { cantCheck(); });
  } catch (e) { cantCheck(); }
  // GitHub didn't answer (rate limit, blocker, company proxy): an app user who pressed Check for updates still gets an answer
  function cantCheck() {
    var mine = (new URLSearchParams(location.search)).get('v'); if (!mine || !/^\d{1,3}(\.\d{1,4}){1,3}$/.test(mine)) return;
    var b = document.getElementById('update'); if (!b || !b.hidden) return;
    b.textContent = window.AdeeboMeterLocale ? AdeeboMeterLocale.format('Couldn\u2019t check for a newer version right now - try again in a few minutes, or download the newest from the button above (you have {mine}).', { mine: mine }) : 'Couldn\u2019t check for a newer version right now (you have ' + mine + ').';
    b.className = 'upd ok'; b.hidden = false;
  }
})();
