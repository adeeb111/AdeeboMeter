/* Measure a room with the camera (the Wi-Fi scanner, Android phones whose browser has augmented reality). Three floor corners: the first
   wall is the width, the next one the length. The browser does the looking and hands over only positions - this page never gets a picture. */
(function () {
  "use strict";
  var busy = false;
  function dist(a, b) { var x = a.x - b.x, z = a.z - b.z; return Math.sqrt(x * x + z * z); }
  function el(tag, cls, text) { var e = document.createElement(tag); if (cls) e.className = cls; if (text) e.textContent = text; return e; }
  /* t: the page's translator; done(w, d) with metres, or done(null, problem) - problem is "" when the person closed it */
  window.AmWifiAr = function (t, done) {
    if (busy) return; busy = true;
    var ui = el("div", "ws-ar"), say = el("p", "say"), size = el("strong"), aim = el("i", "aim"), bar = el("div", "bar"), mark = el("button", "go", t("Mark this corner")), use = el("button", "go", t("Use this size")), again = el("button", "", t("Measure again")), quit = el("button", "", t("Cancel"));
    [mark, use, again, quit].forEach(function (b) { b.type = "button"; bar.appendChild(b); }); [aim, say, size, bar].forEach(function (e) { ui.appendChild(e); }); say.setAttribute("role", "status"); document.body.appendChild(ui);
    var pts = [], pins = [], hit = null, ses = null, src = null, over = false, out = null, bad = "";
    var STEP = ["Aim at a corner of the room, where the walls meet the floor.", "Follow one wall to the next corner.", "Follow the next wall to its corner."];
    function words() {
      var n = pts.length, end = n === 3; mark.hidden = end; use.hidden = again.hidden = !end; aim.hidden = end; aim.className = hit ? "aim on" : "aim"; mark.disabled = !hit;
      var s = end ? t("Check the size, then use it.") : hit ? t(STEP[n]) : t("Point at the floor and move the phone slowly."); if (say.textContent !== s) say.textContent = s;
      var v = end ? dist(pts[0], pts[1]).toFixed(1) + " × " + dist(pts[1], pts[2]).toFixed(1) + " m" : n && hit ? dist(pts[n - 1], hit).toFixed(1) + " m" : ""; if (size.textContent !== v) size.textContent = v;
    }
    function finish() { if (over) return; over = true; busy = false; if (src) try { src.cancel(); } catch (e) {} ui.remove(); if (out) done(out[0], out[1]); else done(null, bad); }
    function fail() { bad = "The camera couldn't start. You can still drag the rooms."; if (ses) ses.end().then(finish, finish); else finish(); }
    mark.onclick = function () { if (!hit || pts.length > 2) return; if (pts.length && dist(pts[pts.length - 1], hit) < 0.5) return; pts.push(hit); var p = el("i", "pin"); pins.push(p); ui.appendChild(p); words(); };
    again.onclick = function () { pts = []; pins.forEach(function (p) { p.remove(); }); pins = []; words(); };
    use.onclick = function () { out = [dist(pts[0], pts[1]), dist(pts[1], pts[2])]; ses.end().catch(finish); };
    quit.onclick = function () { if (ses) ses.end().catch(finish); else finish(); };
    function pin(p, e, view) {   /* where a marked corner is on the screen now */
      var a = view.transform.inverse.matrix, m = view.projectionMatrix, q = [0, 1, 2, 3].map(function (i) { return a[i] * p.x + a[4 + i] * p.y + a[8 + i] * p.z + a[12 + i]; }), c = [0, 1, 3].map(function (i) { return m[i] * q[0] + m[4 + i] * q[1] + m[8 + i] * q[2] + m[12 + i] * q[3]; });
      e.hidden = c[2] <= 0; if (c[2] > 0) e.style.transform = "translate(" + ((c[0] / c[2] + 1) / 2 * ui.clientWidth).toFixed(1) + "px," + ((1 - c[1] / c[2]) / 2 * ui.clientHeight).toFixed(1) + "px)";
    }
    words();
    navigator.xr.requestSession("immersive-ar", { requiredFeatures: ["hit-test", "dom-overlay"], domOverlay: { root: ui } }).then(async function (s) {
      ses = s; s.addEventListener("end", finish); if (over) { s.end(); return; }
      var gl = document.createElement("canvas").getContext("webgl", { xrCompatible: true, alpha: true, antialias: false }); if (!gl) throw 0;
      await gl.makeXRCompatible(); s.updateRenderState({ baseLayer: new XRWebGLLayer(s, gl) });
      var room = await s.requestReferenceSpace("local"), eye = await s.requestReferenceSpace("viewer"); src = await s.requestHitTestSource({ space: eye });
      s.requestAnimationFrame(function tick(now, f) {
        if (over) return; s.requestAnimationFrame(tick); gl.bindFramebuffer(gl.FRAMEBUFFER, s.renderState.baseLayer.framebuffer); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT);
        var pose = f.getViewerPose(room), found = null;
        /* flat, level with the first corner: a bed or a table isn't the floor */
        if (pose && pts.length < 3) f.getHitTestResults(src).some(function (r) { var p = r.getPose(room); if (!p) return false; var m = p.transform.matrix, q = p.transform.position; if (m[5] < 0.9 || (pts.length && Math.abs(q.y - pts[0].y) > 0.3)) return false; found = { x: q.x, y: q.y, z: q.z }; return true; });
        hit = found; words(); if (pose) pts.forEach(function (p, i) { pin(p, pins[i], pose.views[0]); });
      });
    }).catch(function (e) { if (!ses && e && e.name === "NotAllowedError") { bad = "The camera wasn't allowed. You can still drag the rooms."; finish(); } else fail(); });
  };
})();
