// How it works and Feedback: the parts that open on request (the feedback form, the slides).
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

(function () {
  // carousel: arrows, keys, swipe (native scroll-snap), counter, full screen
  var stage = document.querySelector('.stage'); if (!stage) return;
  var frames = stage.querySelectorAll('.frame'), n = frames.length;
  var prev = document.querySelector('.arrow.prev'), next = document.querySelector('.arrow.next');
  var counter = document.querySelector('.counter'), bar = document.querySelector('.progress i');
  function cur() { return Math.round(stage.scrollLeft / Math.max(1, stage.clientWidth)); }
  function go(i) { i = Math.max(0, Math.min(n - 1, i)); stage.scrollTo({ left: i * stage.clientWidth, behavior: 'smooth' }); }
  // phones: the stage is as tall as the slide on screen, not the tallest one
  function fit() { if (innerWidth > 860 || document.fullscreenElement) { stage.style.height = ''; return; } var f = stage.children[cur()]; if (f) stage.style.height = (f.scrollHeight + 4) + 'px'; }
  // slide footers numbered from the real order
  document.querySelectorAll('.stage .frame').forEach(function (f, k) { var ft = f.querySelector('.foot span:last-child'); if (ft && /^\d+$/.test(ft.textContent.trim())) ft.textContent = (k + 1 < 10 ? '0' : '') + (k + 1); });
  function upd() { fit(); var i = cur(); counter.textContent = (i + 1) + ' / ' + n; bar.style.width = ((i + 1) / n * 100) + '%'; prev.disabled = i === 0; next.disabled = i === n - 1; }
  prev.addEventListener('click', function () { go(cur() - 1); });
  next.addEventListener('click', function () { go(cur() + 1); });
  var t; stage.addEventListener('scroll', function () { clearTimeout(t); t = setTimeout(upd, 60); }, { passive: true });
  document.addEventListener('keydown', function (e) {
    // only when the deck has focus (or is full screen): PageUp / PageDown and the arrows keep scrolling the page otherwise
    if (!document.fullscreenElement && !stage.contains(document.activeElement)) return;
    if (e.key === 'ArrowRight' || e.key === 'PageDown') { go(cur() + 1); e.preventDefault(); }
    if (e.key === 'ArrowLeft' || e.key === 'PageUp') { go(cur() - 1); e.preventDefault(); }
  });
  document.querySelector('.full').addEventListener('click', function () {
    var i = cur();
    if (stage.requestFullscreen) stage.requestFullscreen().then(function () { setTimeout(function () { stage.scrollLeft = i * stage.clientWidth; upd(); }, 80); }).catch(function () {});
  });
  document.addEventListener('fullscreenchange', function () { var i = cur(); setTimeout(function () { stage.scrollLeft = i * stage.clientWidth; }, 80); });
  addEventListener('resize', function () { var i = cur(); stage.scrollLeft = i * stage.clientWidth; upd(); });   /* also re-measures once the folded deck opens */
  upd();
})();

(function () {
  // suggestion box: sent to AdeeboMeter's relay (a small Cloudflare Worker that files it for Adeeb) - no account needed.
  // A free Cloudflare Turnstile check shows the relay a person is here; only the box's own words are sent.
  if (!document.getElementById('fb-form')) return;
  var box = document.querySelector('.box'), kind = 'idea', RELAY = 'https://adeebometer-relay.orkoadeeb.workers.dev/send', human = '';
  var title = document.getElementById('fb-title'), body = document.getElementById('fb-body'), env = document.getElementById('fb-env'), send = document.getElementById('fb-send'), note = document.getElementById('fb-note');
  var hints = {
    idea: ['Show the Wi-Fi channel in the corner widget', 'What would you like it to do, and why would it help?', 'Tell us more'],
    problem: ['The widget disappears after sleep', 'What happened? What did you expect? Steps to make it happen again help a lot.', 'What happened'],
    question: ['What does "retransmits" mean?', 'Ask anything - how it works, what a number means, whether it fits your setup.', 'Your question'] };
  function feedbackText(key) {
    return window.AdeeboMeterLocale ? window.AdeeboMeterLocale.t(key) : key;
  }
  function updateFeedbackHints() {
    title.placeholder = feedbackText(hints[kind][0]);
    body.placeholder = feedbackText(hints[kind][1]);
    document.getElementById('fb-body-label').textContent = feedbackText(hints[kind][2]);
  }
  document.addEventListener('DOMContentLoaded', updateFeedbackHints);
  document.addEventListener('adeebometerlanguagechange', updateFeedbackHints);
  box.querySelectorAll('.seg button').forEach(function (b) {
    b.addEventListener('click', function () {
      kind = b.getAttribute('data-k'); box.setAttribute('data-kind', kind);
      box.querySelectorAll('.seg button').forEach(function (x) { x.setAttribute('aria-pressed', x === b ? 'true' : 'false'); });
      updateFeedbackHints();
    });
  });
  function ready() { send.disabled = !(title.value.trim() && body.value.trim() && human); }
  window.fbHuman = function (t) { human = t; ready(); };
  title.addEventListener('input', ready); body.addEventListener('input', ready);
  // Cloudflare's check script comes in only when the form is used: a visitor who just reads the page (or donates) never loads it
  var tsLoaded = false;
  function loadTurnstile() { if (tsLoaded) return; tsLoaded = true; var sc = document.createElement('script'); sc.src = 'https://challenges.cloudflare.com/turnstile/v0/api.js'; sc.async = true; sc.defer = true; document.head.appendChild(sc); }
  [title, body, env].forEach(function (el) { if (el) { el.addEventListener('focus', loadTurnstile, { once: true }); el.addEventListener('input', loadTurnstile, { once: true }); } });
  send.addEventListener('click', function () {
    var t = title.value.trim().slice(0, 100), b = body.value.trim().slice(0, 4000);
    if (kind === 'problem') b += '\n\nWindows / AdeeboMeter version: ' + (env.value.trim() || '(not given)');
    else if (kind === 'question') t = 'Question: ' + t;
    send.disabled = true; note.textContent = feedbackText('Sending…');
    fetch(RELAY, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ kind: kind === 'problem' ? 'bug' : 'feedback', from: 'site', title: t, body: b, turnstile: human }) })
      .then(function (r) { return r.json().catch(function () { return { ok: false, why: 'no answer' }; }); })
      .then(function (j) {
        if (j.ok) { note.textContent = feedbackText('Sent — thank you! Adeeb reads every one.'); title.value = ''; body.value = ''; env.value = ''; }
        else note.textContent = feedbackText('Couldn’t send: ') + (j.why || feedbackText('try again in a minute')) + '.';
        fresh();   /* round 6: every try uses a new human check - Send waits for it */
      })
      .catch(function () { note.textContent = feedbackText('Couldn’t reach the server — check your connection and try again.'); fresh(); });
  function fresh() { human = ''; send.disabled = true; try { turnstile.reset(); } catch (e) {} if (typeof ready === 'function') ready(); }
  });
})();
