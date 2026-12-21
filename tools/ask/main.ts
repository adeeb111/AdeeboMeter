/* Ask: MindBot's own Ask screen (mindbot/ui: Ask, Memory, Academy, Settings) inside AdeeboMeter's WebView2 window,
   and MindBot for AI agents through AppDoor (mindbot/agents). This file is only the host around them:
   - the bridge to AdeeboMeter (window.chrome.webview messages, named calls only);
   - askBot (ask/adeeboask.js): MindBot with AdeeboMeter as its host (measure, the checks, the app's words);
   - an offered check or a plan's steps run through the bridge's `run`: AdeeboMeter asks first, on its strip below
     the page, for anything that sends or changes;
   - AI agents: the manifest for AppDoor ('agents-manifest'), each call AppDoor let through ('agent-call') and its answer ('agent-answer');
   - the bench (AdeeboMeter.exe --askbench) driving the chat the way a person does.
   Built into ask/app.js by tools/ask/build.mjs. Never edit ask/app.js. */
import * as mindbot from './mindbot/index.js';
import { mountMindBotUI, type MindBotUI, type MindBotUITurn, type MindBotUITheme } from './mindbot/ui.js';
import type { Shell, ShellTool, AgentAnswer } from './mindbot/agents.js';
import { askBot, checksFor, parseCall, summary, shellAnswer } from '../../ask/adeeboask.js';
import { VoicePack, ENGLISH, offlineRecognizer } from './mindbot/speech.js';
import { ConnectedApps } from './mindbot/apps.js';
import { Team } from './mindbot/bots.js';

type Msg = Record<string, any>;
const wv = (window as any).chrome && (window as any).chrome.webview;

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
/* while an agent's ask runs (agentAsk: its call), Ask's shell lines go to agent_shell with that call: what an agent's
   question runs is held to what that call may run, and never asks the person on the strip */
let agentAsk = 0;
const bridge = { call: (name: string, args: Msg) => name === 'shell_run' && agentAsk ? call('agent_shell', { ...args, call: agentAsk }, 400000) : call(name, args, name === 'run' || name === 'shell_run' ? 400000 : 60000) };

/* ---------------------------------------------------------------- the theme: AdeeboMeter's look on MindBot's screen
   (mindbot/ui's theme option: its colours, its font as Settings > Text has it, its corners, light or dark) */
const FONTS: Record<string, string> = { brand: '"AM Barlow", "Segoe UI", sans-serif', reading: '"AM Reading", "Segoe UI", sans-serif', windows: '"Segoe UI Variable Text", "Segoe UI", sans-serif' };
function appTheme(reg: Msg): MindBotUITheme | undefined {
  const c: Record<string, string> = reg.colors || {}, hex = (x?: string) => /^#[0-9a-f]{6}$/i.test(x || '') ? x : undefined;
  const n = parseInt((c.bg || '#ffffff').slice(1), 16), dark = typeof reg.dark === 'boolean' ? reg.dark : (0.2126 * (n >> 16) + 0.7152 * ((n >> 8) & 255) + 0.0722 * (n & 255)) < 128;
  /* the page behind the screen and the browser's own parts (scroll bars, the caret) follow the app too: CSSOM, so the
     page's Content-Security-Policy needs no inline style for it */
  const sheet = [...document.styleSheets].find(s => /adeeboask\.css/.test(s.href || ''));
  if (sheet && hex(c.bg)) sheet.insertRule(`html, body { --am-bg: ${c.bg}; color-scheme: ${dark ? 'dark' : 'light'}; }`, sheet.cssRules.length);
  const colors: NonNullable<MindBotUITheme['colors']> = {};
  const map: [keyof NonNullable<MindBotUITheme['colors']>, string][] = [['bg', 'bg'], ['card', 'card'], ['soft', 'soft'], ['line', 'line'], ['ink', 'ink'], ['muted', 'muted'], ['accent', 'blue'], ['onAccent', 'onblue'], ['focus', 'blue'], ['ok', 'green'], ['warn', 'amber'], ['danger', 'red']];
  for (const [k, from] of map) { const v = hex(c[from]); if (v) colors[k] = v; }
  return { colors, font: FONTS[reg.font] || FONTS.brand, radius: 10, dark };
}

/* ---------------------------------------------------------------- a call that sends or changes something
   AdeeboMeter asks first, on a strip it draws below this page (Run / Not now): the page can't answer for the user. */
type Ran = { ok: boolean; summary: string };   /* what a press ran, said (MindBot's ActionRunnerResult, always with both) */
async function run(name: string, args: Msg): Promise<Ran> {
  const r = await call('run', { call: name, args }, 400000);
  if (!r.ok && r.data === 'Okay, not now.') return { ok: false, summary: 'Okay, not now.' };
  if (!r.ok) return { ok: false, summary: typeof r.data === 'string' ? r.data : 'That didn\'t work.' };
  const d = r.data || {};
  return { ok: true, summary: d.done ? [d.line, d.done].filter(Boolean).join('\n\n') : summary(d.text != null ? shellAnswer(r).out : JSON.stringify(d)) };
}
async function approvePlan(plan: unknown): Promise<Ran> {
  const said: string[] = []; let ok = true;
  for (const s of (plan as any).steps || []) {
    const c = stepCall(s); if (!c) continue;
    const r = await run(c[0], c[1]); said.push(`${s.label || s.step}: ${r.summary}`);
    if (!r.ok) { ok = false; break; }
  }
  return { ok, summary: said.join('\n') || 'Nothing here runs that.' };
}
/* an offer: AdeeboMeter's own call (from its measurement), or one of its checks (proposeAction: "run_check:<id>") */
/* (with what it is run on: "run_check:dig|{"inputs":["example.com"]}", "open_page|{"page":"storage"}") */
const runOffer = (o: { call: string }) => { const [name, args] = parseCall(o.call); return run(name, args); };
function stepCall(s: Msg): [string, Msg] | null {
  if (s.step === 'persona' || s.step === 'mood') return [s.step, { id: s.id }];
  if (s.step === 'call' && typeof s.id === 'string') return [s.id, s.args && typeof s.args === 'object' ? s.args : {}];
  if (s.step === 'check') return ['run_check', { id: s.id, inputs: Array.isArray(s.inputs) ? s.inputs.map(String) : [] }];
  return null;
}

/* ---------------------------------------------------------------- voice (mindbot/speech, offline; 20 Dec 2026, as VeraXfer)
   Off until turned on in Ask's Settings. AdeeboMeter hears it ('voice') and starts this page's browser with WebAssembly,
   which the speech engine needs (the lean browser, used otherwise, has none), and lets the microphone in for this page
   only. The pack (40 MB, once) is fetched by AdeeboMeter when Mic is first pressed, from MindBot's fixed address, checked
   by its SHA-256 there, and checked again here before it is kept. Page errors go to AdeeboMeter's log ('error'). */
const oops = (x: unknown) => tell({ t: 'error', text: String(x instanceof Error ? x.message : x).slice(0, 300) });
window.addEventListener('error', e => oops(e.message));
window.addEventListener('unhandledrejection', e => oops(e.reason));
const voicePack = new VoicePack(ENGLISH, { fetch: (async (url: string, init?: RequestInit) => {
  if (url !== ENGLISH.url) throw new Error('Only the voice pack.');
  ui?.note('', 'Getting the voice pack (40 MB, once). It stays on this PC.');
  const r = await call('voicePack', {}, 31 * 60000);
  if (!r.ok) throw new Error(typeof r.data === 'string' ? r.data : 'The voice pack could not be fetched.');
  return fetch(r.data.url, { ...init, credentials: 'omit' });
}) as typeof fetch });
const ears = offlineRecognizer({ worker: new URL('speech.worker.js', location.href), pack: voicePack });
const voiceRecognizer = {
  name: ears.name,
  /* AdeeboMeter hears while the microphone listens ('mic'), so Ask doesn't rest in the middle of it */
  async start(o: any) {
    const mic = (on: boolean) => tell({ t: 'mic', on });
    mic(true); o.signal?.addEventListener?.('abort', () => mic(false), { once: true });
    try {
      if (!await voicePack.have()) await voicePack.get({ signal: o.signal });
      const s = await ears.start(o);
      return { stop: async () => { try { return await s.stop(); } finally { mic(false); } }, cancel: () => { mic(false); s.cancel(); } };
    } catch (x) { mic(false); oops('voice: ' + (x instanceof Error ? x.message : String(x))); throw x; }
  },
};

/* ---------------------------------------------------------------- other apps (Connect mode, mindbot/apps; 20 Dec 2026)
   The apps the person chose in AdeeboMeter's own "Apps Ask can use" window (the link under the screen); the page can't
   name a program. AdeeboMeter starts each one, carries its lines ('appLine', 'appClose') and checks every line to it
   (AppGate): a tool the app marks read-only runs at once; a change runs only after a yes on AdeeboMeter's strip, one
   change per yes ('appYes'). The apps end with this page. */
const links = new Map<string, { lines: ((l: string) => void)[]; closes: ((why?: string) => void)[] }>();
if (wv) wv.addEventListener('message', (e: MessageEvent) => {
  let m: Msg; try { m = JSON.parse(e.data); } catch { return; }
  if (m.t === 'appLine') for (const f of links.get(m.id)?.lines ?? []) f(String(m.line));
  else if (m.t === 'appClose') { const h = links.get(m.id); links.delete(m.id); for (const f of h?.closes ?? []) f(m.why); }
});
async function openApp(id: string) {
  const r = await call('appOpen', { id }, 30000);
  if (!r.ok) throw new Error(typeof r.data === 'string' ? r.data : 'It did not start.');
  const h = { lines: [] as ((l: string) => void)[], closes: [] as ((why?: string) => void)[] };
  links.set(id, h);
  return {
    send: (line: string) => tell({ t: 'appLine', id, line }),
    onLine: (f: (l: string) => void) => { h.lines.push(f); },
    onClose: (f: (why?: string) => void) => { h.closes.push(f); },
    close: () => { if (links.get(id) === h) { links.delete(id); tell({ t: 'appClose', id }); } },
  };
}
const apps = new ConnectedApps();
const runApp = apps.run.bind(apps);
/* a change is asked on AdeeboMeter's strip first; its yes lets exactly one change through the app's gate */
(apps as any).run = async (a: any, args: Record<string, unknown>, o: { approved?: boolean } = {}) => {
  if (o.approved) {
    const r = await call('appYes', { id: a.app, label: a.title }, 5 * 60000);
    if (!r.ok) return { app: a.app, tool: a.tool, ok: false, lead: typeof r.data === 'string' && r.data ? r.data : 'Okay, not now.', rows: [], worst: null };
  }
  return runApp(a, args, o);
};
async function connectApps(list: Msg[]) {
  for (const x of apps.list()) await apps.disconnect(x.id);
  for (const x of list || []) await apps.connect({ id: String(x.id), name: String(x.name), access: x.access === 'act' ? 'act' : 'look', open: () => openApp(String(x.id)) as any });
}
const appsReady = call('appList', {}, 30000).then(r => connectApps(r.ok && Array.isArray(r.data) ? r.data : []), () => undefined);
const team = new Team({ apps, store: localStorage, key: 'adeeboask.bots', showsWho: true } as any);
async function connectTurn(text: string): Promise<any> {
  if (!ui) return null;
  if (!ui.permissions.isAllowed('externalAgents')) return { kind: 'say', text: 'Turn on External agents in Settings to let Ask use your other apps.' };
  if (!apps.list().length) return { kind: 'say', text: 'No apps yet. Press "Apps Ask can use" below to add one.' };
  const r = await team.turn(text);
  return r ? { kind: 'say', text: r.text, offers: r.offers } : null;
}
/* an offer from another app (Team's "team:..."): Team runs it, through the yes above */
const appOffer = (o: { call: string }) => o.call.startsWith('team:') ? team.yes(o.call) : null;

/* ---------------------------------------------------------------- the window */
const KEPT = 'adeeboask.chat';
let ui: MindBotUI | null = null;
const plain = (r: any) => [r && r.lead ? r.lead : '', r ? mindbot.replyText(r) : ''].filter(Boolean).join('\n');
const ready = (async () => {
  const reg = await call('registry', {}, 30000);
  const registry: Msg = reg.ok ? reg.data : { pages: [], checks: [], calls: [], personas: [], moods: [] };
  const theme = appTheme(registry);
  /* the bench (AdeeboMeter.exe --askbench) talks to a MindBot of its own: what it says ("remember my favourite game is
     valorant") never lands in the person's memory (pilot 2) */
  const ab = askBot({ mindbot, registry, bridge, space: registry.bench ? 'adeebometer-bench' : 'adeebometer' });
  /* The chat lives through a rest (the window closes its browser after 3 min in the background and opens it again
     with #wake); a new Ask window (no hash) starts empty, as keepConversation: false says. Opened hidden for the
     AI agents (#door), what is kept stays as it is. */
  let kept: { me: string; text: string }[] = [];
  try {
    if (location.hash === '#wake') kept = JSON.parse(localStorage.getItem(KEPT) || '[]');
    else if (!location.hash) localStorage.removeItem(KEPT);
  } catch { kept = []; }
  await appsReady;   /* Connect is offered only with an app chosen */
  ui = mountMindBotUI({
    target: document.getElementById('app')!,
    bot: ab.bot as any,
    /* the window is Ask in AdeeboMeter: its mark and name; the persona only changes how lines are said (pilot 2: its
       name, "Nature documentary", was the subtitle) */
    title: 'Ask',
    subtitle: 'AdeeboMeter · on this PC',
    name: 'Ask',
    logo: 'logo.svg',
    /* no lessons of AdeeboMeter's own: the Academy shows only what Ask learned, not MindBot's English course */
    lessons: false,
    ...(theme ? { theme } : {}),
    /* Auto, Chat and Do; Connect too once an app is chosen in "Apps Ask can use" */
    modes: apps.list().length ? ['auto', 'chat', 'do', 'connect'] : ['auto', 'chat', 'do'],
    /* one of its own actions as the @Do example, and questions people ask (capabilities batch) */
    doExample: 'flush DNS',
    starters: ['Is my Wi-Fi OK?', 'What is jitter?', 'Ping example.com', 'How do I move the widget?'],
    fine: 'No AI model, on this PC. Changes run only after your yes; test checks ask after two an hour. English only.',
    /* the styles are ask/mindbot.css: the page's Content-Security-Policy takes no <style> */
    injectStyles: false,
    storageKey: registry.bench ? 'adeeboask.bench.chat' : KEPT,
    settingsKey: 'adeeboask.settings',
    priorityKey: 'adeeboask.priorities',
    autoStudyOnIdle: false,
    words: { empty: [registry.greeting || 'Hi. What\'s wrong?', registry.help || ''].filter(Boolean).join(' ') },
    respond: (text, o) => ab.respond(text, o),
    /* Do: AdeeboMeter's checks that fit, when MindBot offered none; never in Auto, where every reply would carry some */
    proposeAction: text => ui && ui.mode() === 'do' ? checksFor(registry, text, 3) : [],
    onOffer: offer => appOffer(offer) ?? runOffer(offer),
    /* voice and Connect (their sections above) */
    speechRecognizer: voiceRecognizer as any,
    onSettingsChange: st => tell({ t: 'voice', on: !!(st as any).voice }),
    hostCapabilities: { externalAgents: true },
    connect: text => connectTurn(text),
    onApprovePlan: plan => approvePlan(plan),
  });
  for (const k of kept) if (k && typeof k.text === 'string') ui.note(String(k.me || ''), k.text);
  ui.root.querySelector<HTMLElement>('textarea')?.focus();
  tell({ t: 'ready', ms: Math.round(performance.now()), checks: (registry.checks || []).length });
  /* the Toolbox checks come after the window is up: the first read of them costs the app about 0.3 s (AskWindow.Checks).
     makeHost reads registry.checks at each question, so filling it in here is enough. */
  if (!(registry.checks || []).length) void call('checks', {}, 30000).then(r => { if (r.ok && Array.isArray(r.data)) registry.checks = r.data; });
  return { ab, registry };
})();

/* one question, as typed or from the bench: MindBot's screen asks it; a yes to an offer starts that offer's Approve
   at once (AdeeboMeter's own strip still asks before it runs); the chat is kept for a #wake; the host hears 'turn' */
async function askTurn(text: string): Promise<MindBotUITurn> {
  const { ab } = await ready;
  const turn = await ui!.ask(text);
  const info: Msg | null = turn.reply ? ab.info(turn.reply) : null;
  const offer = (turn.proposedOffers || [])[0];
  if (info && info.go && offer && turn.allowExecution) void ui!.actions.approve({ key: `${turn.id}:offer:0`, label: offer.label, run: () => runOffer(offer) });
  /* a plan that only looks ("open home", "show my week": level 1 every step) runs at once: no yes is asked for a look */
  const p0 = turn.reply as any;
  if (turn.allowExecution && p0 && p0.kind === 'plan' && Array.isArray(p0.steps) && p0.steps.length && p0.steps.every((s: Msg) => s && s.level === 1)) void ui!.actions.approve({ key: `${turn.id}:plan`, label: String(p0.name || ''), run: () => approvePlan(p0) });
  try { localStorage.setItem(KEPT, JSON.stringify(ui!.turns().slice(-40).map(t => ({ me: t.me, text: plain(t.reply) })))); } catch { /* full: not kept */ }
  tell({ t: 'turn' });   /* the host trims the browser's caches once Ask is quiet */
  return turn;
}
/* the screen's own Send goes through askTurn (caught on the way down, before MindBot's form handler) */
document.getElementById('app')!.addEventListener('submit', e => {
  const form = e.target as HTMLFormElement;
  if (!form.matches('[data-role="ask-form"]')) return;
  e.preventDefault(); e.stopPropagation();
  const q = form.querySelector<HTMLTextAreaElement>('textarea'); const text = (q?.value || '').trim();
  if (!text || !q) return;
  q.value = '';
  void askTurn(text);
}, true);

/* ---------------------------------------------------------------- the bench: one question at a time, as typed */
async function benchAsk(m: Msg) {
  const { ab } = await ready;
  const t0 = performance.now();
  const turn = await askTurn(String(m.text || ''));
  const info: Msg = (turn.reply && ab.info(turn.reply)) || {};
  const lines = turn.reply ? plain(turn.reply).split(/\n+/).filter(Boolean) : [];
  const res: Msg = { t: 'answered', n: m.n, q: m.text, ms: Math.round(info.ms ?? turn.ms), kind: turn.reply ? turn.reply.kind : 'none', by: info.by || 'mindbot', lines, mindbot: null };
  const offer = (turn.proposedOffers || [])[0];
  if (m.approve && offer && !info.go) {
    const t1 = performance.now(); const r = await runOffer(offer);
    res.check = offer.call; res.checkMs = Math.round(performance.now() - t1); res.checkOk = r.ok;
  }
  res.totalMs = Math.round(performance.now() - t0);
  const pm = (performance as any).memory; res.jsHeap = pm ? pm.usedJSHeapSize : -1;
  tell(res);
}

/* ---------------------------------------------------------------- AI agents, through AppDoor (21 December 2026, Adeeb: one door)
   AdeeboMeter's AppDoor (appdoor.dll) carries the agents on this PC and the remote ones, their settings, its one yes card
   and the record. This page gives it what agents may do, from MindBot (mindbot/agents): the manifest (abilitiesOf over
   AdeeboMeter's shell catalog, sent once the page is up: 'agents-manifest') and each call AppDoor let through
   ('agent-call' -> agentCalls -> 'agent-answer'). Every line a call runs goes to agent_shell with its call's id, where
   AdeeboMeter runs an act only inside the call of that act's ability (AppDoor asked the person already). */
const FROM = 'this PC\'s network and AdeeboMeter\'s measurements';
let catalogOf: Promise<ShellTool[]> | null = null;
const shellCatalog = () => (catalogOf ??= call('shell_catalog', {}, 30000).then(c => { if (!c.ok || !Array.isArray(c.data)) { catalogOf = null; return []; } return c.data as ShellTool[]; }));
const agentShell = (id: number): Shell => ({
  run: async (command: string, o?: { signal?: AbortSignal }) => {
    if (o && o.signal && o.signal.aborted) return { exit: 130, out: 'Stopped.' };
    return shellAnswer(await call('agent_shell', { call: id, command, timeout_s: 300 }, 400000));
  },
  catalog: shellCatalog,
  needsOf: async (command: string) => { const c = await call('shell_needs', { command }, 30000); return c.ok && (c.data === 'look' || c.data === 'traffic') ? c.data : 'act'; },
} as Shell);
void ready.then(async ({ registry }) => {
  const { abilitiesOf } = await import('./mindbot/agents.js');
  /* (page brings up AdeeboMeter's window: never from another PC, and on this one only with AppDoor's yes) */
  const catalog = (await shellCatalog()).map(t => t.name === 'page' ? { ...t, needs: 'act' as const, changes: 'system' as const, idempotent: true } : t);
  if (!catalog.length) return;
  const manifest = abilitiesOf({ app: 'adeebometer', version: String(registry.version || '1'), title: 'AdeeboMeter', catalog, ask: true, status: true, investigate: true, from: FROM, dataClass: 'general', brand: { name: 'AdeeboMeter', accent: '#1155E0', icon: 'exe', theme: 'auto' } });
  tell({ t: 'agents-manifest', json: JSON.stringify(manifest) });
});
/* an agent's questions one at a time: agentAsk names the one whose lines run */
let asks: Promise<unknown> = Promise.resolve();
async function agentCall(m: Msg) {
  const id = Number(m.id);
  let out: AgentAnswer;
  try {
    const { ab, registry } = await ready;
    const { agentCalls } = await import('./mindbot/agents.js');
    const calls = agentCalls({
      title: 'AdeeboMeter', shell: agentShell(id),
      ask: (q: string) => { const turn = asks.then(async () => { agentAsk = id; try { return await ab.answer(q); } finally { agentAsk = 0; } }); asks = turn.catch(() => undefined); return turn as any; },
      status: async () => ({ ready: true, note: `${(registry.checks || []).length} checks, ${(registry.checkups || []).length} checkups, ${(await shellCatalog()).length} commands` }),
    });
    out = await calls({ tool: String(m.tool || ''), args: m.args && typeof m.args === 'object' ? m.args : {}, preview: !!m.preview });
  } catch (err) { out = { ok: false, result: String((err as Error)?.message ?? err).slice(0, 300) }; }
  tell({ t: 'agent-answer', id, ok: out.ok, result: typeof out.result === 'string' ? out.result : JSON.stringify(out.result) });
}

/* listened to from the first moment, also when AdeeboMeter opens the page without showing it (#door) */
if (wv) wv.addEventListener('message', (e: MessageEvent) => {
  let m: Msg; try { m = JSON.parse(e.data); } catch { return; }
  if (m.t === 'reply') { const f = waiting.get(m.id); if (f) { waiting.delete(m.id); f(m); } return; }
  if (m.t === 'agent-call') { void agentCall(m); return; }
  if (m.t === 'ask') void benchAsk(m);
  if (m.t === 'heap') { const pm = (performance as any).memory; tell({ t: 'heap', jsHeap: pm ? pm.usedJSHeapSize : -1, turns: ui ? ui.turns().length : -1 }); }
  /* the bench opens a tab as a click would (its old names: chat, mind) */
  if (m.t === 'tab' && ui) { const p = String(m.pane || ''); ui.open((({ chat: 'ask', mind: 'memory' } as Record<string, string>)[p] || p) as any); }
});

/* ---------------------------------------------------------------- voice and Connect, once the screen is up
   AdeeboMeter hears whether voice is on (its browser starts again the way voice needs, once, if it changed); the link
   under the screen opens AdeeboMeter's own "Apps Ask can use" window. When the first app is added, or the last removed,
   the screen starts again with the chat kept (#wake), so Connect shows beside the message box or goes. */
void ready.then(({ registry }) => {
  if (!ui) return;
  tell({ t: 'voice', on: !!(ui.settings() as any).voice });
  const c: Record<string, string> = registry.colors || {}, hex = (x?: string) => /^#[0-9a-f]{6}$/i.test(x || '');
  const sheet = [...document.styleSheets].find(s => /adeeboask\.css/.test(s.href || ''));
  if (sheet && hex(c.muted) && hex(c.blue)) { sheet.insertRule(`.am-apps { color: ${c.muted}; }`, sheet.cssRules.length); sheet.insertRule(`.am-link { --am-link: ${c.blue}; }`, sheet.cssRules.length); }
  document.getElementById('apps')?.addEventListener('click', async () => {
    const before = apps.list().length;
    const r = await call('apps', {}, 30 * 60000);
    if (!r.ok || !Array.isArray(r.data)) return;
    await connectApps(r.data);
    if (!before !== !apps.list().length) { location.hash = 'wake'; location.reload(); }
  });
});
