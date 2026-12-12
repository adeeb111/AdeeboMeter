/* AdeeboAsk pilot: the window's page. Talks to AdeeboMeter only through window.chrome.webview messages. */
import * as mindbot from './mindbot/index.js';
import { startAsk } from './adeeboask.js';

const wv = window.chrome && window.chrome.webview;
const log = document.getElementById('log'), form = document.getElementById('ask'), input = document.getElementById('q');
let seq = 0; const waiting = new Map();

/* the bridge: named calls, each answered once */
function call(name, args, ms = 60000) {
  if (!wv) return Promise.resolve({ ok: false, data: 'no bridge' });
  const id = ++seq;
  return new Promise(res => {
    const t = setTimeout(() => { waiting.delete(id); res({ ok: false, data: 'no answer in time' }); }, ms);
    waiting.set(id, v => { clearTimeout(t); res(v); });
    wv.postMessage(JSON.stringify({ t: 'call', id, name, args }));
  });
}
const tell = m => { if (wv) wv.postMessage(JSON.stringify(m)); };
const bridge = { call: (name, args) => call(name, args, name === 'run' ? 400000 : 60000) };

function add(cls, lines, lead) {
  const d = document.createElement('div'); d.className = 'msg ' + cls;
  if (lead) { const l = document.createElement('div'); l.className = 'lead'; l.textContent = lead; d.appendChild(l); }
  const t = document.createElement('div'); t.textContent = lines.join('\n'); d.appendChild(t);
  log.appendChild(d); log.scrollTop = log.scrollHeight; return d;
}
function busy(text) { const d = document.createElement('div'); d.className = 'busy'; d.textContent = text; log.appendChild(d); log.scrollTop = log.scrollHeight; return d; }

/* what a check returned, in a few short lines */
function summary(text) {
  let o = null; try { o = JSON.parse(text); } catch (e) { o = null; }
  if (!o || typeof o !== 'object') return String(text).split('\n').filter(Boolean).slice(0, 12);
  const out = [];
  for (const k of ['verdict', 'headline', 'title', 'done']) if (typeof o[k] === 'string' && o[k]) out.push(o[k]);
  for (const s of o.steps || []) if (s && s.step) out.push(`${s.step}: ${s.seen || ''}`.trim());
  for (const r of (o.rows || []).slice(0, 8)) if (r && r.name) out.push(`${r.name}: ${r.value}`);
  return out.length ? out : [String(text).slice(0, 400)];
}

/* runs a named call; a call that needs the user's OK shows a card first. auto: the bench, which C# answers itself */
async function run(callName, args, label) {
  const r = await call('run', { call: callName, args }, 400000);
  if (r.ok && r.data && r.data.needOk) {
    const ok = await askOk(r.data.what || label);
    if (!ok) { add('bot', ['Okay, not now.']); return null; }
    const w = busy('Working on it...');
    const r2 = await call('run', { call: callName, args, nonce: r.data.nonce }, 400000); w.remove();
    return show(r2);
  }
  return show(r);
}
function show(r) {
  if (!r.ok) { add('bot', [typeof r.data === 'string' ? r.data : 'That didn\'t work.']); return r; }
  const d = r.data || {};
  if (d.done) add('bot', [d.done], d.line || '');
  else add('bot', summary(d.text != null ? d.text : JSON.stringify(d)));
  return r;
}
function askOk(what) {
  return new Promise(res => {
    const c = document.createElement('div'); c.className = 'card';
    const p = document.createElement('p'); p.textContent = what; c.appendChild(p);
    const row = document.createElement('div'); row.className = 'row';
    const yes = document.createElement('button'); yes.className = 'go'; yes.textContent = 'Run';
    const no = document.createElement('button'); no.textContent = 'Not now';
    const done = v => { yes.disabled = no.disabled = true; res(v); };
    yes.onclick = () => done(true); no.onclick = () => done(false);
    row.append(yes, no); c.appendChild(row); log.appendChild(c); log.scrollTop = log.scrollHeight; yes.focus();
  });
}
function offer(label, go) {
  const c = document.createElement('div'); c.className = 'card';
  const b = document.createElement('button'); b.className = 'go'; b.textContent = label;
  b.onclick = () => { b.disabled = true; go(); }; c.appendChild(b); log.appendChild(c); log.scrollTop = log.scrollHeight;
}
function stepCall(s) {
  if (s.step === 'persona' || s.step === 'mood') return [s.step, { id: s.id }];
  if (s.step === 'check') return ['run_check', { id: s.id, inputs: [] }];
  return null;
}

let ask = null;
async function answer(text) {
  add('me', [text]);
  const w = busy('Thinking...');
  const out = await ask.turn(text); w.remove();
  if (!out) return null;
  add('bot', out.lines);
  if (out.card && out.card.call) offer(out.card.label, () => run(out.card.call, {}, out.card.label));
  if (out.card && out.card.steps) for (const s of out.card.steps) { const c = stepCall(s); if (c) offer(s.label || s.step, () => run(c[0], c[1], s.label)); }
  return out;
}

form.addEventListener('submit', e => { e.preventDefault(); const t = input.value.trim(); if (!t || !ask) return; input.value = ''; answer(t); });

/* the bench (AdeeboMeter.exe --askbench): asks one question at a time and reports what came back */
async function benchAsk(m) {
  const t0 = performance.now();
  const out = await answer(m.text);
  const res = { t: 'answered', n: m.n, q: m.text, ms: out ? Math.round(out.ms) : -1, kind: out ? (out.raw ? out.raw.kind : out.kind) : 'none', by: out ? out.by : '', lines: out ? out.lines : [], mindbot: out && out.mindbot ? out.mindbot : null };
  if (m.approve && out && out.card && out.card.call) {
    const t1 = performance.now(); const r = await run(out.card.call, {}, out.card.label);
    res.check = out.card.call; res.checkMs = Math.round(performance.now() - t1); res.checkOk = !!(r && r.ok);
  }
  res.totalMs = Math.round(performance.now() - t0);
  res.jsHeap = performance.memory ? performance.memory.usedJSHeapSize : -1;
  tell(res);
}

if (wv) wv.addEventListener('message', e => {
  let m; try { m = JSON.parse(e.data); } catch (x) { return; }
  if (m.t === 'reply') { const f = waiting.get(m.id); if (f) { waiting.delete(m.id); f(m); } return; }
  if (m.t === 'ask' && ask) benchAsk(m);
  if (m.t === 'heap') tell({ t: 'heap', jsHeap: performance.memory ? performance.memory.usedJSHeapSize : -1 });
});

(async () => {
  const reg = await call('registry', {}, 30000);
  const registry = reg.ok ? reg.data : { pages: [], checks: [], calls: [], personas: [], moods: [] };
  for (const [k, v] of Object.entries(registry.colors || {})) document.documentElement.style.setProperty('--' + k, v);
  const who = registry.personas && registry.personas.find(p => p.id === registry.persona);
  document.getElementById('who').textContent = who ? who.name : 'Your network buddy';
  ask = await startAsk({ mindbot, registry, bridge });
  add('bot', [registry.greeting || 'Hi. What\'s wrong?']);
  input.focus();
  tell({ t: 'ready', ms: Math.round(performance.now()), checks: (registry.checks || []).length });
})();
