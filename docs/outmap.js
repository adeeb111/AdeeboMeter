/* Live › Net: internet outages now (1.1.8). Nothing loads until "Show outages" is pressed: then one request to the Live
   service (IODA's country outages for the last 24 hours and the big services' status pages) and the world outline
   (/world-data.js, the same one the Network Lab uses). Countries with an outage are shaded; the list says how long. */
(function () {
  "use strict";
  var card = document.getElementById("c-out"), go = document.getElementById("outgo"), box = document.getElementById("outmap");
  if (!card || !go || !box) return;
  var API = "https://adeebometer-live.orkoadeeb.workers.dev", lab = (card.getAttribute("data-l") || "countries|networks|services").split("|");
  function esc(s) { return String(s).replace(/[&<>"]/g, function (c) { return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[c]; }); }
  var kept = null;   /* the outline is fetched once: a second press or a refresh uses the same one (it was loaded again each time) */
  function world() { return kept || (kept = load().catch(function (e) { kept = null; throw e; })); }
  function load() {
    return new Promise(function (ok, bad) {
      if (window.WORLD) return ok(window.WORLD);
      var s = document.createElement("script"); s.src = "/world-data.js";
      s.onload = function () { try { ok(window.WORLD || (0, eval)("WORLD")); } catch (e) { bad(e); } }; s.onerror = bad; document.head.appendChild(s);
    });
  }
  function draw(W, d) {
    var w = 1000, h = 392, k = w / 360, hit = {}, top = 1;
    ((d.countries && d.countries.list) || []).forEach(function (e) { var c = String(e.c).toUpperCase(); hit[c] = Math.max(hit[c] || 0, e.sc || 1); top = Math.max(top, e.sc || 1); });
    var sy = h / 141, paths = "";
    W.forEach(function (c) {
      if (c[0] === "Antarctica") return; var d1 = "";
      c[4].split(";").forEach(function (ring) { if (!ring) return;   /* a place with no outline */
        var x = 0, y = 0, pts = []; ring.split(" ").forEach(function (q) { var a = q.split(","); x += +a[0]; y += +a[1]; pts.push([x / 10, y / 10]); });
        var wrap = pts.some(function (p, i) { return i && Math.abs(p[0] - pts[i - 1][0]) > 180; });
        [0, wrap ? -360 : null].forEach(function (shift) {
          if (shift === null) return;
          d1 += pts.map(function (p, i) { var lo = wrap && p[0] < 0 ? p[0] + 360 : p[0]; return (i ? "L" : "M") + ((lo + 180 + shift) * k).toFixed(1) + "," + ((83 - p[1]) * sy).toFixed(1); }).join("") + "Z";
        });
      });
      var s = hit[String(c[5] || "").toUpperCase()], op = s ? (0.35 + 0.55 * Math.min(1, Math.log(1 + s) / Math.log(1 + top))).toFixed(2) : 0;
      paths += '<path d="' + d1 + '" fill="' + (s ? "var(--red)" : "var(--line)") + '"' + (s ? ' fill-opacity="' + op + '"' : "") + ' stroke="var(--card)" stroke-width=".6"><title>' + esc(c[0]) + "</title></path>";
    });
    var C = (d.countries && d.countries.list) || [], N = (d.nets && d.nets.list) || [], S = d.services || [];
    var tiles = [[C.length, lab[0]], [N.length, lab[1]], [S.length, lab[2]]].map(function (t) { return '<div style="flex:1;background:var(--tint,rgba(127,127,127,.08));border-radius:10px;padding:8px 10px"><b style="font-size:22px">' + t[0] + '</b><div class="mut" style="font-size:12px">' + esc(t[1]) + "</div></div>"; }).join("");
    var list = C.slice(0, 6).map(function (e) { return '<div class="mrow"><span style="flex:1">' + esc(e.n) + '</span><i style="display:block;width:80px;height:6px;border-radius:3px;background:var(--line)"><i style="display:block;height:100%;border-radius:3px;background:var(--red);width:' + Math.min(100, Math.round(100 * (e.m || 1) / 1440)) + '%"></i></i><span class="mut" style="min-width:56px;text-align:end">' + (e.m >= 60 ? Math.round(e.m / 60) + " h" : (e.m || 1) + " min") + "</span></div>"; }).join("");
    list += S.slice(0, 4).map(function (s) { return '<div class="mrow"><span style="flex:1">' + esc(s.n) + '</span><span class="mut">' + esc(s.d) + "</span></div>"; }).join("");
    box.innerHTML = '<svg viewBox="0 0 ' + w + " " + h + '" style="width:100%;height:auto;display:block;margin:6px 0 10px" role="img" aria-label="' + esc(card.querySelector("h2").textContent) + '">' + paths + "</svg>" +
      '<div style="display:flex;gap:8px;margin-bottom:8px">' + tiles + "</div>" + (list || '<p class="mut">' + esc(card.getAttribute("data-none") || "") + "</p>");
  }
  go.addEventListener("click", function () {
    go.disabled = true; box.innerHTML = '<p class="mut">…</p>';
    Promise.all([fetch(API + "/outages", { cache: "no-store", credentials: "omit", referrerPolicy: "no-referrer" }).then(function (r) { if (!r.ok) throw 0; return r.json(); }), world()])
      .then(function (a) { draw(a[1], a[0]); go.hidden = true; })
      .catch(function () { box.innerHTML = '<p class="mut">' + esc(card.getAttribute("data-err") || "") + "</p>"; go.disabled = false; });
  });
})();
