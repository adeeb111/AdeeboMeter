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
import type { Door, DoorTool } from './mindbot/door.js';
import { askBot, checksFor, shellAnswer } from '../../ask/adeeboask.js';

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
type Ran = { ok: boolean; summary: string };
async function run(name: string, args: Msg): Promise<Ran> {
  const r = await call('run', { call: name, args }, 400000);
  if (!r.ok && r.data === 'Okay, not now.') return { ok: false, summary: 'Okay, not now.' };
  if (!r.ok) return { ok: false, summary: typeof r.data === 'string' ? r.data : 'That didn\'t work.' };
  const d = r.data || {};
  return { ok: true, summary: d.done ? [d.line, d.done].filter(Boolean).join('\n\n') : summary(d.text != null ? d.text : JSON.stringify(d)) };
}
/* an offer: AdeeboMeter's own call (from its measurement), or one of its checks (proposeAction: "run_check:<id>") */
const runOffer = (o: { call: string }) => o.call.startsWith('run_check:') ? run('run_check', { id: o.call.slice(10), inputs: [] }) : run(o.call, {});
function stepCall(s: Msg): [string, Msg] | null {
  if (s.step === 'persona' || s.step === 'mood') return [s.step, { id: s.id }];
  if (s.step === 'call' && typeof s.id === 'string') return [s.id, {}];
  if (s.step === 'check') return ['run_check', { id: s.id, inputs: [] }];
  return null;
}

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
    /* Auto, Chat and Do: AdeeboMeter has no connected apps */
    modes: ['auto', 'chat', 'do'],
    fine: 'No AI model, on this PC. Checks run only after your yes. English only.',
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
    onOffer: offer => runOffer(offer),
    onApprovePlan: async plan => {
      const said: string[] = []; let ok = true;
      for (const s of (plan as any).steps || []) {
        const c = stepCall(s); if (!c) continue;
        const r = await run(c[0], c[1]); said.push(`${s.label || s.step}: ${r.summary}`);
        if (!r.ok) { ok = false; break; }
      }
      return { ok, summary: said.join('\n') || 'Nothing here runs that.' };
    },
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
type Level = 'off' | 'look' | 'act';
let level: Level = 'off';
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
    run: async (args: Record<string, unknown>) => {
      const t = await call('door_tool', { name: x.name, args, agent }, 16 * 60000);
      if (t.ok && t.data && typeof t.data === 'object') {
        const text = String(t.data.text ?? '');
        /* the shell's answer is JSON ({exit, out, cwd, truncated, data}): handed over as data too */
        let data: unknown; if (x.name === 'shell' || x.name === 'catalog') { try { data = JSON.parse(text); } catch { data = undefined; } }
        return { ok: t.data.ok !== false, text, ...(data !== undefined ? { data } : {}) };
      }
      return { ok: false, text: typeof t.data === 'string' ? t.data : 'AdeeboMeter did not answer.' };
    },
  }));
  const { registry } = await ready;
  /* the planner (investigate) runs this agent's own shell: its folder, its classes, AdeeboMeter's yes for an act on the
     exact line (the shell tool asks it), its traffic allowance */
  const shell = {
    run: async (command: string, o: { signal: AbortSignal }) => {
      if (o && o.signal && o.signal.aborted) return { exit: 130, out: 'Stopped.' };
      const t = await call('door_tool', { name: 'shell', args: { command, timeout_s: 300 }, agent }, 16 * 60000);
      return shellAnswer(t.ok && t.data && t.data.ok === false ? { ok: false, data: String(t.data.text || '') } : t);
    },
    catalog: async () => { const c = await call('shell_catalog', {}, 30000); return c.ok && Array.isArray(c.data) ? c.data : []; },
  };
  return createDoor({
    shell,
    name: 'adeebometer', title: 'AdeeboMeter', version: String(registry.version || '1'), access: () => level, tools, timeoutMs: 16 * 60000,
    where: 'Settings, General, AI assistants', from: 'this PC\'s network and AdeeboMeter\'s measurements',
    ask: async q => (await ready).ab.answer(q) as any,
    /* an act the planner chose (a command line given): the shell tool itself asks the person for that exact line, so the
       yes is asked once, by AdeeboMeter */
    confirm: async (tool: any, args: any, command?: string) => {
      if (typeof command === 'string' && command) return true; const a = await call('door_allow', { title: tool.title, args }, 5 * 60000 + 10000); return !!(a.ok && a.data && a.data.yes === true); },
    /* the door's instructions, prompts and resources (MindBot's door from 51b6466 on; an older pin leaves them out) */
    instructions: 'Use `shell` with `help` to see everything AdeeboMeter can do.',
    prompts: [{ name: 'shell_help', title: 'What can AdeeboMeter do?', description: 'Start with the shell: help, then tools <word> and man <command>.',
      get: () => ({ text: 'Use the shell tool with `help` to see everything AdeeboMeter can do, then `tools <word>` to find a tool and `man <command>` for one in detail.' }) },
      { name: 'what_happened', title: 'What happened to my connection?', description: 'The readings and events of a time, from AdeeboMeter\'s History.', arguments: [{ name: 'when', description: 'last 2h, yesterday, last night, yesterday 21:00, 2026-12-19', required: true }],
        get: (a: Record<string, string>) => ({ text: `What happened to my connection ${a.when || 'today'}? Use the shell tool: \`history readings ${a.when || 'today'} --json\` and \`history events ${a.when || 'today'} --json\`, then say what went wrong, when, and how it compares with the usual.` }) }],
    resources: {
      list: async () => [{ uri: 'adeebometer://catalog', name: 'catalog', title: 'What AdeeboMeter can run', description: 'Every tool and shell command: group, what it answers, typed inputs, needs, time, fields, related tools', mimeType: 'application/json' }],
      templates: [
        { uriTemplate: 'adeebometer://history/day/{date}', name: 'history-day', title: 'A day from History', description: 'yyyy-mm-dd, today or yesterday: hour by hour, and its events', mimeType: 'application/json' },
        { uriTemplate: 'adeebometer://history/readings?from={from}&to={to}', name: 'history-readings', title: 'Readings over a time', description: 'router, internet, loss and level per period', mimeType: 'application/json' },
        { uriTemplate: 'adeebometer://history/events?from={from}&to={to}', name: 'history-events', title: 'Events over a time', description: 'drops, recoveries, verdicts, changes', mimeType: 'application/json' },
        { uriTemplate: 'adeebometer://history/week', name: 'history-week', title: 'The last 7 days against the 7 before', mimeType: 'application/json' }],
      read: async (uri: string) => {
        if (uri === 'adeebometer://catalog') { const c = await call('catalog', {}, 30000); return c.ok ? { text: JSON.stringify(c.data), mimeType: 'application/json' } : null; }
        /* the past: the shell's history command, the same as an agent's shell call and Ask's (look: it only reads) */
        const q = (s: string) => `'${s.replace(/'/g, '')}'`;
        let cmd = '';
        const day = /^adeebometer:\/\/history\/day\/([\w-]+)$/.exec(uri); if (day) cmd = `history day ${q(day[1])} --json`;
        if (uri === 'adeebometer://history/week') cmd = 'history week --compare --json';
        const rg = /^adeebometer:\/\/history\/(readings|events)\?(.*)$/.exec(uri);
        if (rg) { const p = new URLSearchParams(rg[2]); cmd = `history ${rg[1]}${p.get('from') ? ' --from ' + q(p.get('from')!) : ''}${p.get('to') ? ' --to ' + q(p.get('to')!) : ''} --json`; }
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
  const g = await call('door_get', {}, 10000);
  const m = g.ok && g.data ? g.data.mode : 'off';
  level = m === 'look' || m === 'act' ? m : 'off';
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
