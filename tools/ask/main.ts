/* Ask: MindBot's own screens (Chat, Memory with its map, Academy) inside AdeeboMeter's WebView2 window.
   The screens are MindBot's site/chat-view.ts, site/mind-view.ts and site/mind-map.ts at the pinned commit, unchanged;
   this file is only the host around them, as MindBot's site/main.ts is for its chat page:
   - the bridge to AdeeboMeter (window.chrome.webview messages, named calls only);
   - askBot (ask/adeeboask.js): MindBot with AdeeboMeter as its host (measure, the checks, the app's words);
   - the Run / Not now card for a call that sends packets or changes something;
   - the bench (AdeeboMeter.exe --askbench) driving the chat the way a person does.
   Built into ask/app.js by tools/ask/build.mjs. Never edit ask/app.js. */
import * as mindbot from './mindbot/index.js';
import { askBot } from '../../ask/adeeboask.js';
import { chatView, shown, type Turn } from 'mindbot-site/chat-view';
import { mindShell, chatHooks, type Shell } from 'mindbot-site/mind-view';
import { askedTwice } from 'mindbot-site/ask-twice';

type Msg = Record<string, any>;
const wv = (window as any).chrome && (window as any).chrome.webview;
const $ = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;

/* ---------------------------------------------------------------- the bridge: named calls, each answered once */
let seq = 0; const waiting = new Map<number, (m: Msg) => void>();
function call(name: string, args: Msg, ms = 60000): Promise<Msg> {
  if (!wv) return Promise.resolve({ ok: false, data: 'no bridge' });
  const id = ++seq;
  return new Promise(res => {
    const t = setTimeout(() => { waiting.delete(id); res({ ok: false, data: 'no answer in time' }); }, ms);
    waiting.set(id, v => { clearTimeout(t); res(v); });
    wv.postMessage(JSON.stringify({ t: 'call', id, name, args }));
  });
}
const tell = (m: Msg) => { if (wv) wv.postMessage(JSON.stringify(m)); };
const bridge = { call: (name: string, args: Msg) => call(name, args, name === 'run' ? 400000 : 60000) };

/* ---------------------------------------------------------------- the theme: AdeeboMeter's colours as "System" */
try { const t = localStorage.getItem('mindbot.theme'); if (t) document.documentElement.dataset.theme = t; } catch { /* the app's */ }
function appColours(c: Record<string, string> | undefined) {
  if (!c) return;
  const sheet = [...document.styleSheets].find(s => /adeeboask\.css/.test(s.href || ''));
  const v = { ink: c.ink, text: c.ink, muted: c.muted, line: c.line, bg: c.bg, card: c.card, accent: c.blue, soft: c.soft };
  const body = Object.entries(v).filter(([, x]) => /^#[0-9a-f]{6}$/i.test(x || '')).map(([k, x]) => `--${k}: ${x};`).join(' ');
  /* CSSOM, so the page's Content-Security-Policy needs no inline styles for it */
  if (sheet && body) sheet.insertRule(`:root:not([data-theme]) { ${body} }`, sheet.cssRules.length);
}

/* ---------------------------------------------------------------- a call that needs the user's OK */
const chat = $('chat');
function card(what: string, yesLabel: string): Promise<boolean> {
  return new Promise(res => {
    const c = document.createElement('div'); c.className = 'msg bot askcard';
    const p = document.createElement('p'); p.textContent = what;
    const row = document.createElement('div'); row.className = 'row';
    const yes = document.createElement('button'); yes.type = 'button'; yes.className = 'go'; yes.textContent = yesLabel;
    const no = document.createElement('button'); no.type = 'button'; no.textContent = 'Not now';
    const done = (v: boolean) => { yes.disabled = no.disabled = true; c.classList.add('done'); res(v); };
    yes.onclick = () => done(true); no.onclick = () => done(false);
    row.append(yes, no); c.append(p, row); chat.append(c); chat.scrollTop = chat.scrollHeight; yes.focus();
  });
}
/* what a check returned, in a few short lines */
function summary(text: string): string {
  let o: any = null; try { o = JSON.parse(text); } catch { o = null; }
  if (!o || typeof o !== 'object') return String(text).split('\n').filter(Boolean).slice(0, 12).join('\n');
  const out: string[] = [];
  for (const k of ['verdict', 'headline', 'title', 'done']) if (typeof o[k] === 'string' && o[k]) out.push(o[k]);
  for (const s of o.steps || []) if (s && s.step) out.push(`${s.step}: ${s.seen || ''}`.trim());
  for (const r of (o.rows || []).slice(0, 8)) if (r && r.name) out.push(`${r.name}: ${r.value}`);
  return (out.length ? out : [String(text).slice(0, 400)]).join('\n');
}
let view: ReturnType<typeof chatView> | null = null;
async function run(name: string, args: Msg, label: string): Promise<Msg | null> {
  let r = await call('run', { call: name, args }, 400000);
  if (r.ok && r.data && r.data.needOk) {
    if (!(await card(r.data.what || label, 'Run'))) { view?.note('', 'Okay, not now.'); return null; }
    r = await call('run', { call: name, args, nonce: r.data.nonce }, 400000);
  }
  const d = r.data || {};
  view?.note('', !r.ok ? (typeof r.data === 'string' ? r.data : 'That didn\'t work.') : d.done ? [d.line, d.done].filter(Boolean).join('\n\n') : summary(d.text != null ? d.text : JSON.stringify(d)));
  return r;
}
function stepCall(s: Msg): [string, Msg] | null {
  if (s.step === 'persona' || s.step === 'mood') return [s.step, { id: s.id }];
  if (s.step === 'check') return ['run_check', { id: s.id, inputs: [] }];
  return null;
}

/* ---------------------------------------------------------------- the window */
let shell: Shell | undefined;
let onTurn: ((t: Turn) => void) | null = null;
const ready = (async () => {
  const reg = await call('registry', {}, 30000);
  const registry: Msg = reg.ok ? reg.data : { pages: [], checks: [], calls: [], personas: [], moods: [] };
  appColours(registry.colors);
  const who = (registry.personas || []).find((p: Msg) => p.id === registry.persona);
  $('who').textContent = who ? who.name : '';
  const ab = askBot({ mindbot, registry, bridge });
  const q = $<HTMLTextAreaElement>('q');
  const hooks = chatHooks(() => shell, q);
  const greet = document.createElement('div'); greet.className = 'empty';
  greet.innerHTML = '<p><b></b></p><p></p>';
  greet.querySelector('b')!.textContent = registry.greeting || 'Hi. What\'s wrong?';
  greet.querySelectorAll('p')[1].textContent = registry.help || '';
  view = chatView({
    chat, form: $<HTMLFormElement>('ask'), q, bot: Promise.resolve(ab.bot as any), docs: async () => [],
    storageKey: 'adeeboask.chat', empty: greet.outerHTML,
    onBusy: hooks.onBusy,
    afterTurn: t => {
      hooks.afterTurn(t); tell({ t: 'turn' });
      /* "yes" to an offered check: its Run / Not now card at once (run() asks first for anything that sends or changes) */
      const gi: any = t.reply ? ab.info(t.reply) : null; if (gi && gi.go && gi.offer) void run(gi.offer.call, {}, gi.offer.label);
      const f = onTurn; if (f) f(t);
    },   /* 'turn': the host trims the browser's caches once Ask is quiet */
    chipsFor: t => {
      const more = hooks.chipsFor(t);
      const info = t.reply ? ab.info(t.reply) : null;
      if (info && info.offer) more.unshift({ label: info.offer.label, run: () => { void run(info.offer.call, {}, info.offer.label); } });
      const r: any = t.reply;
      if (r && r.kind === 'plan') for (const s of r.steps || []) { const c = stepCall(s); if (c) more.push({ label: s.label || s.step, run: () => { void run(c[0], c[1], s.label || s.step); } }); }
      return more;
    },
  });
  shell = mindShell({ bot: Promise.resolve(ab.bot as any), q, bar: $('bar'), chat });
  view.draw();

  $('copy').addEventListener('click', async () => {
    const s = $('copy').querySelector('span')!;
    try { await navigator.clipboard.writeText(`Ask (MindBot ${registry.mindbot || ''})\n\n` + view!.text()); s.textContent = 'Copied'; } catch { s.textContent = 'Copy failed'; }
    setTimeout(() => { s.textContent = 'Copy chat'; }, 1500);
  });
  /* no confirm() pop-up: the button asks once, in place - MindBot's own askedTwice, as its chat page does (B15) */
  $<HTMLButtonElement>('forget').addEventListener('click', async () => {
    if (!askedTwice($('forget'), 'Forget everything?')) return;
    await ab.bot.forget(); view!.clear();
  });
  q.focus();
  tell({ t: 'ready', ms: Math.round(performance.now()), checks: (registry.checks || []).length });
  /* the Toolbox checks come after the window is up: the first read of them costs the app about 0.3 s (AskWindow.Checks).
     makeHost reads registry.checks at each question, so filling it in here is enough. */
  if (!(registry.checks || []).length) void call('checks', {}, 30000).then(r => { if (r.ok && Array.isArray(r.data)) registry.checks = r.data; });
  return ab;
})();

/* ---------------------------------------------------------------- the bench: one question at a time, as typed */
async function benchAsk(m: Msg) {
  const ab = await ready;
  const t0 = performance.now();
  const turn = await new Promise<Turn>(res => {
    onTurn = t => { if (t.me === m.text) { onTurn = null; res(t); } };
    const q = $<HTMLTextAreaElement>('q'); q.value = m.text; $<HTMLFormElement>('ask').requestSubmit();
  });
  const info: Msg = (turn.reply && ab.info(turn.reply)) || {};
  const lines = turn.reply ? shown(turn.reply).text.split(/\n+/).filter(Boolean) : [];
  const res: Msg = { t: 'answered', n: m.n, q: m.text, ms: Math.round(info.ms ?? turn.ms), kind: turn.reply ? turn.reply.kind : 'none', by: info.by || 'mindbot', lines, mindbot: info.mindbot || null };
  if (m.approve && info.offer) {
    const t1 = performance.now(); const r = await run(info.offer.call, {}, info.offer.label);
    res.check = info.offer.call; res.checkMs = Math.round(performance.now() - t1); res.checkOk = !!(r && r.ok);
  }
  res.totalMs = Math.round(performance.now() - t0);
  const pm = (performance as any).memory; res.jsHeap = pm ? pm.usedJSHeapSize : -1;
  tell(res);
}

if (wv) wv.addEventListener('message', (e: MessageEvent) => {
  let m: Msg; try { m = JSON.parse(e.data); } catch { return; }
  if (m.t === 'reply') { const f = waiting.get(m.id); if (f) { waiting.delete(m.id); f(m); } return; }
  if (m.t === 'ask') void benchAsk(m);
  if (m.t === 'heap') { const pm = (performance as any).memory; let turns = -1; try { const l = JSON.parse(localStorage.getItem('adeeboask.chat') ?? '[]'); turns = Array.isArray(l) ? l.length : -1; } catch { turns = -1; } tell({ t: 'heap', jsHeap: pm ? pm.usedJSHeapSize : -1, turns }); }
  /* the bench opens a tab as a click would; on Memory it also presses Show map once the screen is drawn */
  if (m.t === 'tab' && shell) {
    shell.open(m.pane);
    if (m.map && m.pane === 'mind') setTimeout(() => $('show-map')?.click(), 800);
  }
});
