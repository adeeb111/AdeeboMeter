// Homepage: the parts that open on request (the feedback form, the folded slides).
(function () {
  "use strict";
  // Feedback: three buttons open the form with the kind already picked; the form's own switch stays in sync.
  var form = document.getElementById("fb-form");
  var opens = document.querySelectorAll("[data-fb]");
  opens.forEach(function (b) {
    b.addEventListener("click", function () {
      var k = b.getAttribute("data-fb");
      // the open kind's button closes the form again (review 24 Nov: it could not be closed)
      if (!form.hidden && b.getAttribute("aria-expanded") === "true") {
        form.hidden = true;
        opens.forEach(function (x, i) { x.setAttribute("aria-expanded", "false"); x.classList.toggle("line", i > 0); });   /* back to how the page opened */
        return;
      }
      var first = form.hidden;
      form.hidden = false;
      var seg = form.querySelector('.seg button[data-k="' + k + '"]');
      if (seg) seg.click();
      opens.forEach(function (x) {
        var on = x === b;
        x.setAttribute("aria-expanded", on ? "true" : "false");
        x.classList.toggle("line", !on);
      });
      if (first) { var t = document.getElementById("fb-title"); if (t) t.focus({ preventScroll: false }); }
    });
  });
  // Slides: the deck measures itself; tell it once it is visible.
  var fold = document.querySelector("details.tfold");
  if (fold) fold.addEventListener("toggle", function () {
    if (fold.open) requestAnimationFrame(function () { window.dispatchEvent(new Event("resize")); });
  });
  // review 24 Nov: "How it works" goes to the explanation (#theory) and opens it, instead of landing on the install steps
  function openTheory() { if (fold && location.hash === "#theory" && !fold.open) fold.open = true; }
  window.addEventListener("hashchange", openTheory); openTheory();
})();

/* hu (1.1.8): the "Check something now" block - your week from the phone app's own record on this device (nothing
   leaves it), the day's lesson, and two numbers from Live, kept 6 hours so a visit isn't a request each time */
(function () {
  "use strict";
  var lang = document.documentElement.lang || "en";
  function rd(k) { try { return localStorage.getItem(k); } catch (e) { return null; } }
  function p2(n) { return (n < 10 ? "0" : "") + n; }
  function med(v) { if (!v.length) return null; v = v.slice().sort(function (a, b) { return a - b; }); return v[Math.floor(v.length / 2)]; }
  var wk = document.getElementById("hu-week");
  if (wk) {
    var W = {}; try { W = (JSON.parse(rd("am-week") || "null") || {}).d || {}; } catch (e) { W = {}; }
    var days = [], n = new Date();
    for (var i = 6; i >= 0; i--) {
      var d = new Date(n.getFullYear(), n.getMonth(), n.getDate() - i), x = W[d.getFullYear() + "-" + p2(d.getMonth() + 1) + "-" + p2(d.getDate())];
      var name; try { name = new Intl.DateTimeFormat(lang, { weekday: "narrow" }).format(d); } catch (e) { name = "SMTWTFS"[d.getDay()]; }
      days.push({ name: name, med: x && Array.isArray(x.s) ? med(x.s.map(function (s) { return s[1]; })) : null, bad: x ? x.bad || 0 : 0 });
    }
    var got = days.filter(function (d) { return d.med != null; }), mx = Math.max.apply(null, got.map(function (d) { return d.med; }).concat([1]));
    wk.querySelector(".hu-wk").innerHTML = days.map(function (d, k) { return '<i class="' + (d.med == null ? "no" : d.bad ? "wa" : k === 6 ? "now" : "") + '" style="height:' + (d.med == null ? 4 : Math.max(10, Math.round(100 * d.med / mx))) + '%"></i>'; }).join("");
    wk.querySelector(".hu-wkd").innerHTML = days.map(function (d) { return "<span>" + d.name + "</span>"; }).join("");
    var m = med(got.map(function (d) { return d.med; }));
    wk.querySelector(".hu-wks").textContent = m == null ? wk.getAttribute("data-none") : wk.getAttribute("data-typ").replace("{ms}", m);
  }
  var ln = document.getElementById("hu-learn"), ls = document.getElementById("hu-lesson");
  if (ln && ls) {
    var L = []; try { L = JSON.parse(ln.getAttribute("data-lessons") || "[]"); } catch (e) { L = []; }
    if (L.length) { var t = L[Math.floor(Date.now() / 864e5) % L.length]; ls.href = ls.href.replace(/\?w=.*$/, "?w=" + encodeURIComponent(t[0])); ls.querySelector("b").textContent = t[1]; }
  }
  var td = document.getElementById("hu-today");
  if (td && window.fetch) {
    var show = function (ix) {
      if (!ix || !ix.s) return;
      [].forEach.call(td.querySelectorAll("[data-k]"), function (r) {
        var v = (ix.s[r.getAttribute("data-k")] || []).filter(function (x) { return x != null; }); if (v.length < 2) return;
        var c = (v[v.length - 1] - v[v.length - 2]) / v[v.length - 2] * 100, b = r.querySelector("b");
        b.className = c > 0.05 ? "up" : c < -0.05 ? "dn" : ""; b.textContent = (c > 0.05 ? "▲ " : c < -0.05 ? "▼ " : "") + Math.abs(c).toFixed(1) + "%";
        r.querySelector(".hu-bar i").style.width = Math.min(100, Math.round(Math.abs(c) * 20)) + "%"; r.hidden = false;
      });
    };
    var kept = null; try { kept = JSON.parse(rd("am-hu-ix") || "null"); } catch (e) { kept = null; }
    var age = kept ? Date.now() - kept.at : -1;
    if (kept && age >= -3e5 && age < 216e5) show(kept.ix); /* a copy dated ahead (clock moved) is fetched again (T20-6) */
    else fetch("https://adeebometer-live.orkoadeeb.workers.dev/markets", { cache: "no-store", credentials: "omit", referrerPolicy: "no-referrer" })
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (d) { var ix = d && d.idx ? { s: { ENER: (d.idx.s || {}).ENER, BCPI: (d.idx.s || {}).BCPI } } : null; if (!ix) return; try { localStorage.setItem("am-hu-ix", JSON.stringify({ at: Date.now(), ix: ix })); } catch (e) {} show(ix); })
      .catch(function () {});
  }
})();
