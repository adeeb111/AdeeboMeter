/* Ask: MindBot's own screens (Chat, Memory with its map) inside AdeeboMeter's WebView2 window.
   The screens are MindBot's site/chat-view.ts, site/mind-view.ts and site/mind-map.ts at the pinned commit,
   without their Academy (tools/ask/build.mjs); this file is only the host around them, as MindBot's site/main.ts is for its chat page:
   - the bridge to AdeeboMeter (window.chrome.webview messages, named calls only);
   - askBot (ask/adeeboask.js): MindBot with AdeeboMeter as its host (measure, the checks, the app's words);
   - runs the app's checks (AdeeboMeter asks first, below the page, for anything that sends or changes);
   - the bench (AdeeboMeter.exe --askbench) driving the chat the way a person does.
   - Journey (MindBot's journey/) in the place of its Memory screen (Adeeb, 1 Jan 2027): each answer step by step, what was
     learned, what is kept, and who answered. The records live as long as the chat does: a new window starts without them.
   Built into ask/app.js by tools/ask/build.mjs. Never edit ask/app.js. */
import * as mindbot from './mindbot/index.js';
import { askBot } from '../../ask/adeeboask.js';
import { chatView, shown, type Turn } from 'mindbot-site/chat-view';
import { mindShell, chatHooks, type Shell } from 'mindbot-site/mind-view';
import { askedTwice } from 'mindbot-site/ask-twice';
import { journeyOf } from 'mindbot-journey/mindbot';
import { journeyPane, type JourneyPane } from 'mindbot-journey/ui/journey';
import { showJourney } from 'mindbot-journey/ui/button';
import type { To } from 'mindbot-journey/ui/parts';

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
const JOURNEY = 'adeeboask.journey';
const clearJourney = (all: boolean) => { try { for (const k of all ? ['records', 'told'] : ['records']) localStorage.removeItem(`${JOURNEY}.${k}`); } catch { /* nothing kept */ } };
const bridge = {
  call: (name: string, args: Msg) => call(name, args, name === 'run' || name === 'model' ? 400000 : 60000),
  /* something was forgotten: the copy of MindBot's memory made before an update goes, and after "forget everything" Journey's records too */
  forgot: (all: boolean) => { void call('forgot', {}); if (all) clearJourney(true); },
};

/* ---------------------------------------------------------------- the theme: AdeeboMeter's colours as "System" */
try { const t = localStorage.getItem('mindbot.theme'); if (t) document.documentElement.dataset.theme = t; } catch { /* the app's */ }
/* the app's accent, moved towards white or black only as far as it takes to be read on a card (4.5 to 1): buttons, links and lines use it */
const light = (h: string) => [1, 3, 5].reduce((s, i, k) => { const c = parseInt(h.slice(i, i + 2), 16) / 255; return s + [0.2126, 0.7152, 0.0722][k] * (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4); }, 0);
const contrast = (a: string, b: string) => { const x = light(a), y = light(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };
function readable(accent: string, card: string): string {
  if (![accent, card].every(x => /^#[0-9a-f]{6}$/i.test(x || ''))) return accent;
  const to = light(card) < 0.18 ? 255 : 0;
  for (let k = 0; k <= 20; k++) { const h = '#' + [1, 3, 5].map(i => { const c = parseInt(accent.slice(i, i + 2), 16); return Math.round(c + (to - c) * k / 20).toString(16).padStart(2, '0'); }).join(''); if (contrast(h, card) >= 4.5) return h; }
  return accent;
}
function appColours(c: Record<string, string> | undefined) {
  if (!c) return;
  const sheet = [...document.styleSheets].find(s => /adeeboask\.css/.test(s.href || ''));
  const v = { ink: c.ink, text: c.ink, muted: c.muted, line: c.line, bg: c.bg, card: c.card, accent: readable(c.blue, c.card), soft: c.soft };
  const body = Object.entries(v).filter(([, x]) => /^#[0-9a-f]{6}$/i.test(x || '')).map(([k, x]) => `--${k}: ${x};`).join(' ');
  /* CSSOM, so the page's Content-Security-Policy needs no inline styles for it */
  /* the browser's own parts (scroll bars, the text box's caret and selection) follow a dark app theme too */
  const n = parseInt((c.bg || '#ffffff').slice(1), 16), dark = (0.2126 * (n >> 16) + 0.7152 * ((n >> 8) & 255) + 0.0722 * (n & 255)) < 128;
  if (sheet && body) sheet.insertRule(`:root:not([data-theme]) { ${body} color-scheme: ${dark ? 'dark' : 'light'}; }`, sheet.cssRules.length);
}

/* ---------------------------------------------------------------- a call that sends or changes something
   AdeeboMeter asks first, on a strip it draws below this page (Run / Not now): the page can't answer for the user. */
const chat = $('chat');
/* what a check returned, in a few short lines */
function summary(text: string): string {
  let o: any = null; try { o = JSON.parse(text); } catch { o = null; }
  if (!o || typeof o !== 'object') return String(text).split('\n').filter(Boolean).slice(0, 12).join('\n');
  const out: string[] = [];
  for (const k of ['verdict', 'headline', 'title', 'done', 'note']) if (typeof o[k] === 'string' && o[k]) out.push(o[k]);
  for (const s of o.steps || []) if (s && s.step) out.push(`${s.step}: ${s.seen || ''}`.trim());
  for (const r of (o.rows || []).slice(0, 8)) if (r && r.name) out.push(`${r.name}: ${r.value}`);
  return (out.length ? out : [String(text).slice(0, 400)]).join('\n');
}
/* who words the answers (AdeeboMeter's AskModel): its name on the button, and what leaves this PC under the question box */
let registryNow: Msg = {};
function showBrain(b: Msg | undefined) {
  if (!b) return; registryNow.brain = b;
  const who = b.id === 'local' && b.model ? b.model : b.name, at = $('brain');
  at.querySelector('span')!.textContent = b.ready === false ? `${b.name}: set up` : who; at.classList.toggle('unset', b.ready === false);
  at.setAttribute('aria-label', `Who answers: ${b.ready === false ? `${b.name}, not set up yet` : who}. Change`); at.title = b.ready === false ? `${b.name} isn't set up yet, so MindBot answers` : `${who} answers. Choose another`;
  document.querySelector('.fine')!.textContent = b.foot; $<HTMLTextAreaElement>('q').placeholder = b.id === 'mindbot' ? 'What\'s wrong? Ask in English' : 'What\'s wrong?';
}
let view: ReturnType<typeof chatView> | null = null;
async function run(name: string, args: Msg, label: string): Promise<Msg | null> {
  const r = await call('run', { call: name, args }, 400000);
  if (!r.ok && r.data === 'Okay, not now.') { view?.note('', 'Okay, not now.'); return null; }
  const d = r.data || {};
  if (d.stopped) return { ok: false, stopped: true };   /* cancelled: the answer to "cancel" says it, nothing is added here */
  view?.note('', !r.ok ? (typeof r.data === 'string' ? r.data : 'That didn\'t work.') : d.done ? [d.line, d.done].filter(Boolean).join('\n\n') : summary(d.text != null ? d.text : JSON.stringify(d)));
  return r;
}
function stepCall(s: Msg): [string, Msg] | null {
  if (s.step === 'persona' || s.step === 'mood') return [s.step, { id: s.id }];
  if (s.step === 'check') return ['run_check', { id: s.id, inputs: [] }];
  return null;
}

/* ---------------------------------------------------------------- read ahead
   A first question reads over a hundred of MindBot's small files, one leading to the next: most of its wait (measured
   21 Dec 2026). They are read once the page is up, a few at a time, only while nobody is typing and nothing is being
   answered. Read and compiled, not run: what a question needs of them still starts with the question. */
declare const READ_AHEAD: string[];
let busy = false, typed = 0;
async function readAhead() {
  const rest = READ_AHEAD.slice();
  while (rest.length) {
    await new Promise<void>(r => { requestIdleCallback(() => r(), { timeout: 2000 }); });
    if (busy || performance.now() - typed < 600) { await new Promise(r => setTimeout(r, 300)); continue; }
    await Promise.all(rest.splice(0, 6).map(path => new Promise<void>(r => {
      const l = document.createElement('link'); l.rel = 'modulepreload'; l.href = path; l.onload = l.onerror = () => { l.remove(); r(); };
      document.head.append(l);
    })));
  }
}

/* ---------------------------------------------------------------- the window */
let shell: Shell | undefined;
let onTurn: ((t: Turn) => void) | null = null;
const ready = (async () => {
  const reg = await call('registry', {}, 30000);
  const registry: Msg = reg.ok ? reg.data : { pages: [], checks: [], calls: [], personas: [], moods: [] };
  appColours(registry.colors); registryNow = registry; showBrain(registry.brain);
  const ab = askBot({ mindbot, registry, bridge });
  const q = $<HTMLTextAreaElement>('q');
  /* Journey writes each answer down as it is made, and draws nothing until it is opened */
  const journey = journeyOf({ bot: Promise.resolve(ab.bot as any), docs: async () => [], key: JOURNEY }), answering = journey.wrap(ab.bot as any);
  let pane: JourneyPane | undefined, next: To | undefined;
  const journeyTo = (t?: To) => { next = t; shell?.open('mind'); };
  const hooks = chatHooks(() => shell && { ...shell, open: (p: any) => (p === 'mind' ? journeyTo({ tab: 'memory' }) : shell?.open(p)) }, q);
  const greet = document.createElement('div'); greet.className = 'empty';
  greet.innerHTML = '<p><b></b></p><p></p>';
  greet.querySelector('b')!.textContent = registry.greeting || 'Hi. What\'s wrong?';
  greet.querySelectorAll('p')[1].textContent = registry.help || '';
  /* The chat lives through a rest (the window closes its browser after 3 min in the background and opens it again
     with #wake); a new Ask window starts empty, as keepConversation: false says. MindBot's own 'unset' would follow
     keepConversation and drop it at every wake. */
  const waking = location.hash === '#wake';
  if (!waking) { clearJourney(false); try { localStorage.removeItem('adeeboask.chat'); } catch { /* nothing kept */ } }
  view = chatView({
    chat, form: $<HTMLFormElement>('ask'), q, bot: Promise.resolve(answering as any), docs: async () => [],
    recordOf: journey.of, under: showJourney,
    storageKey: 'adeeboask.chat', keep: 'local', empty: greet.outerHTML,
    mode: () => shell?.mode?.() ?? 'auto',   /* MindBot's mode picker (Auto, Chat, Do), as on its own page */
    onBusy: b => { busy = b; hooks.onBusy(b); },
    afterTurn: t => {
      hooks.afterTurn(t); { const w: any = t.reply ? ab.info(t.reply) : null; tell({ t: 'turn', by: w?.by || 'mindbot', mind: w?.mind || 'not asked', ms: Math.round(w?.ms ?? t.ms) }); }   /* who answered, for the log: never the words */
      /* "yes" to an offered check: its Run / Not now card at once (run() asks first for anything that sends or changes) */
      const gi: any = t.reply ? ab.info(t.reply) : null; if (gi && gi.go && gi.offer) void run(gi.offer.call, gi.offer.args || {}, gi.offer.label);
      const f = onTurn; if (f) f(t);
    },   /* 'turn': the host trims the browser's caches once Ask is quiet */
    /* 21 Dec PC bench: MindBot's chat now draws its own Approve box for an offered check and for a plan - and with no
       runner given it says "Completed" without running anything. Its buttons run here (run() still shows the window's
       Run / Not now strip for anything that sends or changes), and this page's own chips for them only where MindBot
       shows no box (Chat mode) - before, both showed, one of them doing nothing */
    onOffer: async of => { const r = await run(of.call, (of as any).args || {}, of.label); return r === null ? { ok: false, summary: 'Okay, not now.' } : r.stopped ? { ok: false, summary: 'Stopped.' } : { ok: !!r.ok }; },
    onApprovePlan: async plan => {
      for (const s of (plan as any).steps || []) { const c = stepCall(s); if (!c) continue; const r = await run(c[0], c[1], s.label || s.step); if (!r || !r.ok) return { ok: false }; }
      return { ok: true };
    },
    chipsFor: t => {
      const more = hooks.chipsFor(t);
      const info = t.reply ? ab.info(t.reply) : null;
      /* AdeeboMeter's own chips (a question about the app, or "keep evidence next time" under a why answer): MindBot draws no
         box for them, so they show in every mode */
      const own: Msg[] = info && Array.isArray(info.chips) ? info.chips : [];
      for (const c of own) more.push({ label: c.label, run: () => { void run(c.call, c.args || {}, c.label); } });
      if ((t.mode ?? 'auto') !== 'chat') return more;   /* MindBot's Approve box has them (modeAllowsExecution) */
      if (info && info.offer && info.by !== 'app') more.unshift({ label: info.offer.label, run: () => { void run(info.offer.call, info.offer.args || {}, info.offer.label); } });
      const r: any = t.reply;
      if (r && r.kind === 'plan') for (const s of r.steps || []) { const c = stepCall(s); if (c) more.push({ label: s.label || s.step, run: () => { void run(c[0], c[1], s.label || s.step); } }); }
      return more;
    },
  });
  shell = mindShell({
    bot: Promise.resolve(ab.bot as any), q, bar: $('bar'), chat,
    onOpen: p => {
      if (p !== 'mind') { pane?.close(); return; }   /* closed: nothing of it is kept or moves */
      pane ??= journeyPane({ el: $('mind'), source: journey.source });
      const t = next; next = undefined; void pane.open(t);
    },
  });
  chat.addEventListener('click', e => { const b = (e.target as HTMLElement).closest<HTMLElement>('[data-journey]'); if (b) journeyTo({ tab: 'execution', record: b.dataset.journey! }); });
  view.draw();

  /* AdeeboMeter's own menu, over this page: nothing in the page can choose */
  $('brain').addEventListener('click', () => { const r = $('brain').getBoundingClientRect(), k = devicePixelRatio; void call('modelmenu', { x: Math.round(r.right * k), y: Math.round(r.bottom * k) }); });
  $('copy').addEventListener('click', async () => {
    const s = $('copy').querySelector('span')!;
    try { await navigator.clipboard.writeText(`Ask (MindBot ${registry.mindbot || ''})\n\n` + view!.text()); s.textContent = 'Copied'; } catch { s.textContent = 'Copy failed'; }
    setTimeout(() => { s.textContent = 'Copy chat'; }, 1500);
  });
  /* no confirm() pop-up: the button asks once, in place - MindBot's own askedTwice, as its chat page does (B15) */
  $<HTMLButtonElement>('forget').addEventListener('click', async () => {
    if (!askedTwice($('forget'), 'Forget everything?')) return;
    await ab.bot.forget(); await journey.settled(); clearJourney(true); view!.clear();
  });
  q.addEventListener('input', () => { typed = performance.now(); });
  q.focus();
  void readAhead();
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
  const res: Msg = { t: 'answered', n: m.n, q: m.text, ms: Math.round(info.ms ?? turn.ms), kind: turn.reply ? turn.reply.kind : 'none', by: info.by || 'mindbot', mind: info.mind || 'not asked', lines, chips: (info.chips || []).map((c: Msg) => c.label) };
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
  if (m.t === 'brain') { showBrain(m.brain); if (m.brain && m.brain.ready !== false) $<HTMLTextAreaElement>('q').focus(); }   /* chosen: straight back to typing */
  if (m.t === 'ask') void benchAsk(m);
  /* Ctrl+K in AdeeboMeter: a problem typed in its search, asked here as if typed and sent */
  if (m.t === 'type' && typeof m.text === 'string' && m.text.trim()) { const q = $<HTMLTextAreaElement>('q'); q.value = m.text.slice(0, 2000); $<HTMLFormElement>('ask').requestSubmit(); }
  if (m.t === 'heap') { const pm = (performance as any).memory; let turns = -1; try { const l = JSON.parse(localStorage.getItem('adeeboask.chat') ?? '[]'); turns = Array.isArray(l) ? l.length : -1; } catch { turns = -1; } tell({ t: 'heap', jsHeap: pm ? pm.usedJSHeapSize : -1, turns }); }
  /* the bench opens a tab as a click would; on Journey it also opens Memory's map once the screen is drawn */
  if (m.t === 'tab' && shell) {
    shell.open(m.pane === 'mind' ? 'mind' : 'chat');   /* any other name is the chat, never an empty page */
    if (m.map && m.pane === 'mind') { setTimeout(() => $('mind').querySelector<HTMLElement>('[data-tab="memory"]')?.click(), 400); setTimeout(() => $('mind').querySelector<HTMLElement>('[data-map="1"]')?.click(), 900); }
  }
});
