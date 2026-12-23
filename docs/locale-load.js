/* Loads only the words for the language this page will show (senior web review, 2 Dec: every page used to load all five
   languages - 3 MB - before anything appeared). English needs nothing. The same choice as locale.js: ?lang=, the page's
   own language, the language picked before, then the browser's. A language picked later is fetched by locale.js. */
(function () {
  "use strict";
  var known = { fr: 1, es: 1, ar: 1, bn: 1, zh: 1 }, root = document.documentElement, code = "en", v = null;
  try { v = new URLSearchParams(location.search).get("lang"); } catch (_) {}
  var page = root.dataset.languageRoute ? (root.lang || "en").split("-")[0] : "en";
  if (!(v && (known[v] || v === "en" || v === "auto"))) v = page !== "en" ? page : null;
  if (!v) { try { v = localStorage.getItem("adeebometer-language"); } catch (_) {} }
  if (!v || v === "auto" || !(known[v] || v === "en")) {
    var list = navigator.languages && navigator.languages.length ? navigator.languages : [navigator.language];
    v = "en";
    for (var i = 0; i < list.length; i++) { var c = (list[i] || "").toLowerCase().split("-")[0]; if (known[c] || c === "en") { v = c; break; } }
  }
  code = v;
  window.AdeeboMeterMessages = window.AdeeboMeterMessages || {};
  /* review r2: an English page with its own translated copy, online - locale.js moves to that copy at once, so its words
     aren't fetched here first (they were downloaded twice) */
  var variants = (root.dataset.languageVariants || "en bn").split(" ");
  if (root.dataset.languageRoute && page === "en" && variants.indexOf(code) >= 0 && navigator.onLine !== false && /^https?:$/.test(location.protocol)) return;
  /* 22 Dec (Adeeb: light and fast): a translated page already has its words in it - it needs only the few its scripts say
     (/locale/<code>-page.js, and -games.js with the quiz questions; tools/site_cache.py writes them). The phone app and English-only pages need the whole list. */
  var small = page !== "en" && page === code && root.dataset.languageRoute !== "/app.html" ? (root.dataset.languageRoute === "/games.html" ? "-games" : "-page") : "";
  if (Object.prototype.hasOwnProperty.call(known, code) && /^[a-z]{2,3}$/.test(code)) document.write('<script src="/locale/' + code + small + '.js"><\/script>');
})();
