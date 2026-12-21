/* Ask: MindBot's own Ask screen (mindbot/ui: Ask, Memory, Academy, Settings) inside AdeeboMeter's WebView2 window,
   and MindBot's door for AI agents (mindbot/door). This file is only the host around them:
   - the bridge to AdeeboMeter (window.chrome.webview messages, named calls only);
   - askBot (ask/adeeboask.js): MindBot with AdeeboMeter as its host (measure, the checks, the app's words);
   - an offered check or a plan's steps run through the bridge's `run`: AdeeboMeter asks first, on its strip below
     the page, for anything that sends or changes;
   - the door: an agent's lines come from AdeeboMeter ('door'), the answers go back ('door-out');
   - the bench (AdeeboMeter.exe --askbench) driving the chat the way a person does.
   Built into ask/app.js by tools/ask/build.mjs. Never edit ask/app.js. */
import * as mindbot from './mindbot/index.js';
import { mountMindBotUI, type MindBotUI, type MindBotUITurn, type MindBotUITheme } from './mindbot/ui.js';
import type { Door, DoorTool, DoorPrompt, DoorAccess, Shell } from './mindbot/door.js';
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
const bridge = { call: (name: string, args: Msg) => call(name, args, name === 'run' || name === 'shell_run' ? 400000 : 60000) };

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
     door (#door), what is kept stays as it is. */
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

/* ---------------------------------------------------------------- the door for AI agents
   AdeeboMeter carries each agent's line here and the answer back; it says the level the person chose (door_get, read
   again for every line), lists its tools and runs them (door_tools, door_tool), and asks the person on its own strip
   before a tool that acts (door_allow: no answer is a no). Off: nothing answers. */
type Level = DoorAccess;
let level: Level = 'off';
const agents = new Set<number>();
/* AdeeboMeter's own words for agents: what it is, which tool for what, its levels and limits */
const INSTRUCTIONS = 'AdeeboMeter is a Windows network and PC monitor on this person\'s PC. It answers "is it this PC, the Wi-Fi, the router, the internet provider or the far end?" from live measurements and its own history. ' +
  'Start with status (instant, sends nothing). For a complaint ("slow", "drops", "lag", "calls freeze") run whats_wrong, or run_checkup with the matching checkup; for one site or server, check_destination; for the PC, pc_report. For anything more specific, list_checks then run_check. For what happened earlier, recent_events (up to 72 h), history_day or week. ' +
  'Checks send test traffic from this PC (pings, DNS lookups, connections to the target); nothing changes on the PC. Levels in every result: 0 fine, 1 worth a look, 2 problem, 3 not measured. Say whose fault it is in plain words and quote the evidence. ' +
  'Limits: 30 calls a minute, one check at a time, at most 6 measuring runs (whats_wrong, where_is_the_break, check_destination, pc_report) and 3 heavy checks (speed test, MTR, disk or memory tests) per 10 minutes. Don\'t loop. ' +
  'Tools that change something wait for the person\'s yes on this PC; a no, or no answer, means nothing changed. Don\'t ask again after a no. ' +
  'AdeeboMeter never restarts routers, changes DNS servers or stops programs: say so, and where Windows does it.';
const ASK_WORDS = 'Ask AdeeboMeter\'s built-in assistant in plain English. Good for: a person\'s complaint in their own words ("netflix keeps stopping", "wifi slow??") answered with live readings and whose fault it is; what a page, setting or check in AdeeboMeter does and where to find it; what a term means (jitter, DNS, MTU). It runs on this PC with no AI model and runs no check itself: when it suggests a check, run it with run_check or run_checkup. English only. For raw numbers use status.';
/* ready-made asks an agent can offer the person, each naming the tools to use in order */
const PROMPTS: { uses: string[]; prompt: DoorPrompt }[] = [
  { uses: ['status', 'whats_wrong'], prompt: { name: 'diagnose-connection', title: 'Diagnose my connection', description: 'Find whose fault a connection problem is: this PC, the Wi-Fi, the router, the provider or the far end.', arguments: [{ name: 'complaint', description: 'what feels wrong, in the person\'s words' }],
    get: a => ({ text: `Diagnose this connection problem${a.complaint ? `: "${a.complaint}"` : ''}. Call status first, then whats_wrong; if it names a layer, run the matching checkup with run_checkup (slow-net, no-net, calls, game, site). Answer whose fault it is in plain words, quoting the evidence rows.` }) } },
  { uses: ['status', 'pc_report'], prompt: { name: 'slow-pc', title: 'Why is my PC slow?', description: 'Find what slows this PC down.',
    get: () => ({ text: 'Find out why this PC is slow. Call status, then pc_report, then run_checkup with id "slow-pc". Say the main cause first, with its numbers, and what the person can do.' }) } },
  { uses: ['run_checkup'], prompt: { name: 'before-a-call', title: 'Before a call', description: 'Check call quality, Wi-Fi and this PC before a call or meeting.',
    get: () => ({ text: 'Before a call: run_checkup with id "before-call". Say in one line whether the call should go well, then anything worth fixing first.' }) } },
  { uses: ['run_checkup'], prompt: { name: 'game-lag', title: 'Game lag', description: 'Find where game lag comes from.', arguments: [{ name: 'game', description: 'the game, e.g. valorant' }],
    get: a => ({ text: `Find where the game lag comes from. run_checkup with id "game"${a.game ? ` and input "${a.game}"` : ''}. Say whose fault it is: this PC, the Wi-Fi, the provider or the game's servers.` }) } },
  { uses: ['check_destination'], prompt: { name: 'site-wont-open', title: 'A site won\'t open', description: 'Find why one site or server can\'t be reached.', arguments: [{ name: 'site', description: 'the site or server, e.g. example.com', required: true }],
    get: a => ({ text: `The site "${a.site || ''}" won't open. Call check_destination with target "${a.site || ''}", then run_checkup with id "site" and input "${a.site || ''}" if the first doesn't settle it. Say which step fails: the name, the route, the connection, the lock or the answer.` }) } },
  { uses: ['recent_events', 'history_day'], prompt: { name: 'isp-evidence', title: 'Evidence for my provider', description: 'A short report of outages and slow times to send to the internet provider.',
    get: () => ({ text: 'Make a short report the person can send to their internet provider. Call recent_events with hours 72, then history_day for any bad day, then run_check with id "ispreport". List each outage or slow time with its date, length and evidence that it was past the router. Leave out the person\'s addresses unless they ask.' }) } },
];
/* one door per agent: its shell keeps its own folder and variables (AdeeboMeter knows the agent by its number) */
const doors = new Map<number, Promise<Door>>();
async function makeDoor(agent: number): Promise<Door> {
  const { createDoor } = await import('./mindbot/door.js');
  const r = await call('door_tools', {}, 30000);
  const list: Msg[] = r.ok && Array.isArray(r.data) ? r.data : [];
  if (!r.ok) doors.delete(agent);   /* the list is asked for again with the next line */
  const tools: DoorTool[] = list.filter(x => x && typeof x.name === 'string').map(x => ({
    name: x.name, title: String(x.title || x.name), description: String(x.description || ''),
    input: x.inputSchema && typeof x.inputSchema === 'object' ? x.inputSchema : { type: 'object', properties: {} },
    needs: x.needs === 'look' ? 'look' : 'act',
    ...(x.annotations && typeof x.annotations === 'object' ? { annotations: x.annotations } : {}),
    output: { type: 'object', additionalProperties: true },
    describe: (args: Record<string, unknown>) => [String(x.title || x.name), ...['target', 'id', 'page', 'input', 'period'].map(k => typeof args[k] === 'string' && args[k] ? String(args[k]) : '').filter(Boolean)].join(': '),
    run: async (args: Record<string, unknown>) => {
      const t = await call('door_tool', { name: x.name, args, agent }, 16 * 60000);
      if (t.ok && t.data && typeof t.data === 'object') {
        const text = String(t.data.text ?? '');
        /* the shell's answer is JSON ({exit, out, cwd, truncated, data}): handed over as data too */
        let data: unknown; try { const o = JSON.parse(text); if (o && typeof o === 'object' && !Array.isArray(o)) data = o; else if (Array.isArray(o)) data = { items: o }; } catch { data = undefined; }
        return { ok: t.data.ok !== false, text, ...(data !== undefined ? { data } : {}) };
      }
      return { ok: false, text: typeof t.data === 'string' ? t.data : 'AdeeboMeter did not answer.' };
    },
  }));
  const { registry } = await ready;
  const has = (n: string) => tools.some(t => t.name === n);
  /* the planner (investigate) runs this agent's own shell: its folder, its classes, AdeeboMeter's yes for an act on the
     exact line (the shell tool asks it), its traffic allowance */
  const shell: Shell = {
    run: async (command: string, o: { signal: AbortSignal }) => {
      if (o && o.signal && o.signal.aborted) return { exit: 130, out: 'Stopped.' };
      const t = await call('door_tool', { name: 'shell', args: { command, timeout_s: 300 }, agent }, 16 * 60000);
      return shellAnswer(t.ok && t.data && t.data.ok === false ? { ok: false, data: String(t.data.text || '') } : t);
    },
    catalog: async () => { const c = await call('shell_catalog', {}, 30000); return c.ok && Array.isArray(c.data) ? c.data : []; },
    needsOf: async (command: string) => { const c = await call('shell_needs', { command }, 30000); return c.ok && (c.data === 'look' || c.data === 'traffic') ? c.data : 'act'; },
  };
  return createDoor({
    shell,
    name: 'adeebometer', title: 'AdeeboMeter', version: String(registry.version || '1'), access: () => level, tools, timeoutMs: 16 * 60000,
    where: 'Settings, General, AI assistants', from: 'this PC\'s network and AdeeboMeter\'s measurements',
    /* its checks send test traffic, so it is never said to be offline */
    instructions: ({ level: lv }) => INSTRUCTIONS + (has('shell') ? ' The shell tool runs all of it as commands: `help`, `tools <word>`, `man <command>`; `am help` asks the history (incidents, what changed, compare, seen before).' : '') + (lv === 'act' ? '' : ' Tools that change something are not listed at Look; the person can allow them in Settings, General, AI assistants.'),
    askDescription: ASK_WORDS,
    perMinute: 30,
    status: async () => ({ ready: true, note: `${(registry.checks || []).length} checks, ${(registry.checkups || []).length} checkups, ${(registry.pages || []).length} pages` }),
    prompts: [...PROMPTS.filter(p => p.uses.every(has)).map(p => p.prompt), ...(has('shell') ? [{ name: 'shell_help', title: 'What can AdeeboMeter do?', description: 'Start with the shell: help, then tools <word> and man <command>.',
      get: () => ({ text: 'Use the shell tool with `help` to see everything AdeeboMeter can do, then `tools <word>` to find a tool and `man <command>` for one in detail.' }) },
      { name: 'what_happened', title: 'What happened to my connection?', description: 'What AdeeboMeter recorded in a time: its event log, incidents and what changed.', arguments: [{ name: 'when', description: 'last 2h, yesterday, last night, 2026-12-19', required: true }],
        get: (a: Record<string, string>) => ({ text: `What happened to my connection ${a.when || 'today'}? Use the shell tool: \`am incidents days=2\`, \`am differences hours=24\` (or range=from..to), \`am compare metric=internet a=today b=week\`, and \`am events_since after=0 severity=major\`; then say what went wrong, when, and how it compares with the usual. (\`am help\` lists the questions.)` }) }] : [])],
    notify: line => { for (const a of agents) tell({ t: 'door-out', agent: a, line }); },
    ask: async q => (await ready).ab.answer(q) as any,
    /* an act the planner chose (a command line given): the shell tool itself asks the person for that exact line, so the
       yes is asked once, by AdeeboMeter */
    /* a step the planner chose is a shell line (args.command): the shell tool asks the person for that exact line, so the yes
       is asked once, by AdeeboMeter. Any other act: AdeeboMeter's card, with the door's own sentence (line). */
    confirm: async (tool: any, args: any, _said?: string, line?: string) => {
      if (args && typeof args.command === 'string' && args.command) return true;
      const a = await call('door_allow', { title: tool.title, args, ...(typeof line === 'string' && line ? { line } : {}) }, 5 * 60000 + 10000); return !!(a.ok && a.data && a.data.yes === true); },
    resources: {
      list: async () => [
        { uri: 'adeebometer://catalog', name: 'catalog', title: 'What AdeeboMeter can run', description: 'Every tool and shell command: group, what it answers, typed inputs, needs, time, fields, related tools', mimeType: 'application/json' },
        { uri: 'adeebometer://checks', name: 'checks', title: 'The checks an agent may run', description: 'Every check run_check takes: id, group, title, what it answers, heavy, inputs.', mimeType: 'application/json' },
        { uri: 'adeebometer://guide', name: 'guide', title: 'AdeeboMeter, page by page', description: 'What each page, setting and how-to in AdeeboMeter is, and where it is.', mimeType: 'text/plain' }],
      templates: [
        { uriTemplate: 'adeebometer://history/events?after={after}', name: 'history-events', title: 'The event log after an id', description: 'events_since: id, time, level, major or minor, kind, incident, what (0: from the start)', mimeType: 'application/json' },
        { uriTemplate: 'adeebometer://history/incidents?days={days}', name: 'history-incidents', title: 'Incidents', description: 'problems grouped into incidents, with what was tried and what followed', mimeType: 'application/json' },
        { uriTemplate: 'adeebometer://history/differences?hours={hours}', name: 'history-differences', title: 'What changed', description: 'network, Wi-Fi, DNS, gateway, VPN, updates and restarts in the last hours', mimeType: 'application/json' },
        { uriTemplate: 'adeebometer://history/daily?days={days}', name: 'history-daily', title: 'The daily check', description: 'its dated lines, newest first', mimeType: 'application/json' }],
      read: async (uri: string) => {
        if (uri === 'adeebometer://catalog') { const c = await call('catalog', {}, 30000); return c.ok ? { text: JSON.stringify(c.data), mimeType: 'application/json' } : null; }
        if (uri === 'adeebometer://checks') return { text: JSON.stringify(registry.checks || []), mimeType: 'application/json' };
        if (uri === 'adeebometer://guide') return { text: [...(registry.pages || []), ...(registry.topics || [])].filter((x: Msg) => x.what).map((x: Msg) => `${x.names[0]}: ${x.what}${x.how ? ` How: ${x.how}` : ''}${x.where ? ` Where: ${x.where}.` : ''}`).join('\n'), mimeType: 'text/plain' };
        /* the past: AdeeboMeter's event log through the shell's am (the same answers as an agent's tools and Ask's) */
        const m = /^adeebometer:\/\/history\/(events|incidents|differences|daily)\?(\w+)=(\d{1,6})$/.exec(uri);
        const q = m ? ({ events: 'events_since', incidents: 'incidents', differences: 'differences', daily: 'daily_summary' } as Record<string, string>)[m[1]] : '';
        const cmd = m ? `am ${q} ${m[2]}=${m[3]}` : '';
        if (!cmd) return null;
        const r = await call('shell_run', { command: cmd, timeout_s: 60 }, 70000);
        if (!r.ok || !r.data) return null;
        let o: any = null; try { o = JSON.parse(String(r.data.text)); } catch { o = null; }
        return { text: o && typeof o.out === 'string' ? o.out : String(r.data.text), mimeType: 'application/json' };
      },
    },
  } as any);
}
async function doorLine(agent: number, line: string) {
  agents.add(agent);
  const g = await call('door_get', {}, 10000);
  const m = g.ok && g.data ? g.data.mode : 'off', was = level;
  level = m === 'look' || m === 'act' ? m : 'off';
  /* the person moved Look and Act: agents are told the tool list changed */
  if (was !== 'off' && level !== 'off' && was !== level) for (const d of doors.values()) void d.then(x => x.toolsChanged()).catch(() => undefined);
  let out: string | null;
  let d = doors.get(agent); if (!d) { d = makeDoor(agent); doors.set(agent, d); }
  try { out = await d.then(x => x.handle(line)); }
  catch (err) { doors.delete(agent); out = JSON.stringify({ jsonrpc: '2.0', id: null, error: { code: -32603, message: String(err).slice(0, 200) } }); }
  if (out) tell({ t: 'door-out', agent, line: out });
}

/* listened to from the first moment, also when AdeeboMeter opens the page without showing it (#door) */
if (wv) wv.addEventListener('message', (e: MessageEvent) => {
  let m: Msg; try { m = JSON.parse(e.data); } catch { return; }
  if (m.t === 'reply') { const f = waiting.get(m.id); if (f) { waiting.delete(m.id); f(m); } return; }
  if (m.t === 'door' && typeof m.line === 'string') { void doorLine(Number(m.agent), m.line); return; }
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
