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
  if (known[code]) document.write('<script src="/locale/' + code + '.js"><\/script>');
})();
