/* Ask on MindBot: MindBot is the engine and the screen (mindbot/ui), AdeeboMeter is the hands.
   MindBot understands, plans, keeps the chat's memory, turns AdeeboMeter's measurements into a reply with the checks
   to offer, and shows each offer with its own Approve button. What only AdeeboMeter has comes through MindBot's Host,
   made here: its live numbers (measure), its checks (propose, labelOf), its pages and calls (appMap, askApp), its words.
   MindBot gets no shell, no files and no network of its own: it is made with model off, autoStudy off and no research
   engine, and the window it runs in blocks every request that isn't this folder. English only (Host.languages). */

/* "yes", "run it", "go ahead" right after a reply that offered a check: that check, never anything else */
const YES = /^\s*(?:yes|yeah|yep|yup|ya|sure|ok(?:ay)?|ok(?:ay)? (?:do (?:it|that)|go)|go ahead|go for it|do it|do that|run it|run that|start it|check it|please do|yes please|let'?s do it|y)\s*(?:please|now|then)?\s*[.!]*\s*$/i;
/* "what is my ip", "my router's address", "which dns", "wifi link speed": AdeeboMeter's live reading, before MindBot's memory;
   a how-to or a problem with the same words ("change my dns", "ip conflict") stays with MindBot */
const MY_NET = /\b(?:ip|ip address|gateway|dns|ssid|link (?:speed|rate)|(?:wi-?fi|wifi|ethernet|connection) (?:speed|rate|signal|name)|signal strength|network name)\b/i;
const NOT_FACT = /\b(?:change|set|switch|reset|renew|release|flush|conflict|hide|static|fix|block|leak\w*|why|slow|not|won'?t|can'?t|fail\w*|keeps?)\b/i;
const ONLY_ENGLISH = 'I only understand English. Ask me in English and I\'ll check your network and PC.';
const NOT_UNDERSTOOD = 'I didn\'t understand that. I only understand English, and questions about your network and PC.';

/* words people use, for the matching below: lower case, no punctuation, no little words */
const LITTLE = new Set('a an the my me i is are am be it its this that to of in on at for and or but with do does did can could would should will what why how when where which who whats keep keeps so very really too just'.split(' '));
const words = s => (s || '').toLowerCase().replace(/[^a-z0-9+.\- ]+/g, ' ').split(/\s+/).filter(w => w && !LITTLE.has(w));

/** The app's map for MindBot (Host.appMap), from AdeeboMeter's own registry: its pages, its checks and the named calls
 *  an assistant may make. Nothing here is written by hand. */
export function appMapOf(reg) {
  const out = [];
  for (const p of reg.pages || []) out.push({ name: p.names[0], aka: p.names.slice(1).filter(n => n !== p.names[0]), words: p.words || [], what: p.what || '' });
  /* a call by the name a person sees (its title, "Watch a destination"), with what it does in a person's words: the
     registry leaves out what was written for an AI agent (pilot 2: "ACTS: ... Input: target" was said) */
  for (const t of reg.calls || []) {
    const name = t.name.replace(/_/g, ' '), short = name.replace(/\b(\w+) is\b/, "$1's");   /* "where is the break" is said "where's the break" */
    const title = t.title || name;
    out.push({ name: title, aka: [...new Set([name, t.name, short].filter(n => n !== title))], words: [], what: t.what, ...(t.how ? { how: t.how } : {}) });
  }
  return out;
}

/** The best entries of the registry for some words, by how many of their words match. */
function bestOf(list, text, wordsOf, most) {
  const q = new Set(words(text)); if (!q.size) return [];
  return list.map(x => { const w = wordsOf(x); let n = 0; for (const t of w) if (q.has(t)) n++; return { x, n: n / Math.sqrt(Math.max(1, w.length)) }; })
    .filter(s => s.n > 0).sort((a, b) => b.n - a.n).slice(0, most).map(s => s.x);
}

/** AdeeboMeter's checks that fit some words, as offers (call "run_check:<id>"): the Ask screen's proposeAction. */
export function checksFor(reg, text, most) {
  return bestOf(reg.checks || [], text, x => words(x.title + ' ' + x.id), most).map(x => ({ call: 'run_check:' + x.id, label: x.title }));
}

/** MindBot's host: what only AdeeboMeter has. */
/** A shell answer from AdeeboMeter (bridge shell_run, or an agent's shell tool) as MindBot's ShellRun {exit, out, data}:
 *  a refusal (a no, past the traffic allowance, a setting only the person sets) is exit 1 with its words as they are. */
export function shellAnswer(r) {
  if (!r || !r.ok) return { exit: 1, out: r && typeof r.data === 'string' ? r.data : 'AdeeboMeter did not answer.' };
  const text = r.data && typeof r.data.text === 'string' ? r.data.text : '';
  let o = null; try { o = JSON.parse(text); } catch { o = null; }
  if (!o || typeof o.exit !== 'number') return { exit: r.data && r.data.ok === false ? 1 : 0, out: text };
  return { exit: o.exit, out: String(o.out || ''), ...(o.data && typeof o.data === 'object' ? { data: o.data } : {}) };
}
export function makeHost(reg, bridge) {
  const persona = text => {
    const t = text.toLowerCase();
    if (!/\b(talk|speak|be|mode|persona|voice|switch|change|set|use)\b/.test(t)) return null;
    for (const p of reg.personas || []) if (t.includes(p.name.toLowerCase()) || new RegExp(`\\b${p.id}\\b`).test(t)) return { step: 'persona', id: p.id, label: 'Talk as ' + p.name };
    for (const m of reg.moods || []) if (new RegExp(`\\b${m.id}\\b`).test(t) || t.includes(m.name.toLowerCase())) return { step: 'mood', id: m.id, label: 'Mood: ' + m.name };
    return null;
  };
  const run = text => {
    const t = text.toLowerCase();
    if (!/^(please |can you |could you |pls )?(run|start|do|check|test|measure|scan|ping|trace)\b/.test(t)) return null;
    const c = bestOf(reg.checks || [], text, x => words(x.title + ' ' + x.id), 1)[0];
    return c ? { step: 'check', id: c.id, label: c.title, level: 2 } : null;
  };
  /* "flush my dns", "watch github.com": one of the app's calls that acts, asked for by its name's own doing word; a plan
     of that one step, which runs only after the person's yes (and AdeeboMeter's own strip) */
  const act = text => {
    const t = text.toLowerCase().replace(/^(please |can you |could you |pls )/, '');
    for (const c of reg.calls || []) {
      if (!(c.level >= 3)) continue;
      const title = words(c.title || ''), said = words(t);
      if (!title.length || said[0] !== title[0]) continue;
      if (title.slice(1).every(w => said.includes(w)) || words(c.name.replace(/_/g, ' ')).slice(1).every(w => said.includes(w))) return { step: 'call', id: c.name, label: c.title || c.name, level: 3 };
    }
    return null;
  };
  const read = async text => {
    const s = persona(text) || act(text) || run(text);
    return { steps: s ? [s] : [], heard: [], fixed: [], questions: [], notes: [], name: s ? s.label : '', followUp: false };
  };
  return {
    name: 'AdeeboMeter',
    languages: ['en'],
    words: { otherLanguage: ONLY_ENGLISH, own: ['AdeeboMeter', 'Ask'] },
    /* a network app: addresses and names are what it's about, so answers show them (MindBot hides them otherwise) */
    notPrivate: ['IP address', 'MAC address', 'host name'],
    actsOnFiles: false,
    /* MindBot held the page's thread 3 s or more: a line in AdeeboMeter's log */
    onHang: h => { void bridge.call('hang', { ms: String(Math.round(h.lateMs)), doing: String(h.doing || '').slice(0, 120) }); },
    /* a problem or a what's-wrong question: AdeeboMeter reads it and its live numbers; null when it isn't sure.
       MindBot makes the reply from it, with the offered check as the reply's offer. */
    measure: async q => {
      const d = await bridge.call('diagnose', { text: q });
      if (!(d && d.ok && d.data && d.data.sure && Array.isArray(d.data.lines) && d.data.lines.length)) return null;
      /* the lead is AdeeboMeter's voice line only: MindBot shows it inline before the lines */
      const lead = typeof d.data.lead === 'string' && d.data.lead ? d.data.lead : undefined;
      /* the readings as MindBot's measured facts: its screen shows them as rows with their level, its text as lines */
      const facts = Array.isArray(d.data.facts) ? d.data.facts : [];
      return { ...(lead ? { lead } : {}), lines: d.data.lines, ...(facts.length ? { facts } : {}), ...(d.data.offer ? { offer: d.data.offer } : {}) };
    },
    about: reg.about,
    /* AdeeboMeter's own problems (knowledge/ask.txt), so MindBot knows a complaint about the network or the PC when it
       hears one: it is measured, never answered from something remembered */
    problems: reg.problems || [],
    help: reg.help,
    keepConversation: false,
    appMap: () => appMapOf(reg),
    /* a question about the app: answered from the registry's own words */
    askApp: async q => {
      /* a name said whole wins ("where's the break"); else the best match among entries that can say what they do */
      const map = appMapOf(reg).filter(f => f.what), low = ' ' + q.toLowerCase().replace(/[?!.,]/g, ' ') + ' ';
      /* (a name of two words or more counts when all its words are said, in any order and with others between: "pin a
         destination" is pin destination) */
      const said = new Set(words(q)), all = n => { const w = words(n.replace(/_/g, ' ')); return w.length >= 2 && w.every(x => said.has(x)); };
      /* among the names said, the entry whose names cover most of the question's words wins: MindBot hands the question
         with a page's short name made whole ("destination" -> "Check a destination"), so "how do I pin a destination to
         watch" named Check a destination too (pilot 2); Watch a destination (pin, destination, watch) covers more */
      const cover = f => { const w = new Set([f.name, ...(f.aka || [])].flatMap(n => words(n.replace(/_/g, ' ')))); let n = 0; for (const x of said) if (w.has(x)) n++; return n; };
      const named = map.filter(f => [f.name, ...(f.aka || [])].some(n => n && n.length > 3 && (low.includes(' ' + n.toLowerCase().replace(/[?!.,_]/g, ' ').trim() + ' ') || all(n))))
        .sort((a, b) => cover(b) - cover(a) || b.name.length - a.name.length)[0];
      const hit = named || bestOf(map, q, f => words([f.name, ...(f.aka || []), ...(f.words || []), f.what].join(' ')), 1)[0];
      /* "how do I ..." gets how a person does it in the app, when the app says; else what it does */
      const how = /^\W*how\b/i.test(q) && hit && hit.how;
      return hit && hit.what ? { text: how ? `${hit.name}: ${hit.how}` : `${hit.name}: ${hit.what}`, cites: [], plain: true } : null;
    },
    understand: read,
    /* the words that ask AdeeboMeter to do something: the common ones, and the doing word of each call that acts ("flush",
       "watch", "stop"); without "flush" here, "flush my dns" was read as a question and measured (pilot 2) */
    doingWords: [...new Set(['run', 'start', 'test', 'check', 'measure', 'scan', 'ping', 'trace', 'switch', 'talk', 'speak', 'set', 'change', 'use',
      ...(reg.calls || []).filter(c => c.level >= 3).map(c => words(c.title || '')[0]).filter(Boolean)])],
    propose: async text => ({ ...(await read(text)), from: 'rules' }),
    labelOf: id => { const c = (reg.checks || []).find(x => x.id === id); return c ? c.title : id; },
    environment: async () => { const r = await bridge.call('environment', {}); return r && r.ok ? r.data : null; },
    busy: () => false,
    /* AdeeboMeter's shell, the one engine of its features (MindBot's Host.run and Host.catalog): Do, @Do, Auto's offers
       and the planner run its command lines through shell_run, where an act waits for the person's yes on the strip
       and test traffic counts against the 2-an-hour allowance (the same classes as the Terminal and the agents) */
    run: async (command, o) => {
      if (o && o.signal && o.signal.aborted) return { exit: 130, out: 'Stopped.' };
      return shellAnswer(await bridge.call('shell_run', { command, timeout_s: 300 }));
    },
    catalog: async () => { const r = await bridge.call('shell_catalog', {}); return r && r.ok && Array.isArray(r.data) ? r.data : []; }
  };
}

/** MindBot with AdeeboMeter as its host, and respond() for the Ask screen (MindBotUIOptions.respond): AdeeboMeter's
 *  own two shortcuts first (a yes to the check just offered; its live network facts), then MindBot. info(reply) says
 *  who answered, and go: the reply is a yes, so its offer starts at once (AdeeboMeter still asks first).
 *  answer(text): the same for an AI agent's question (the door's ask). */
export function askBot({ mindbot, registry, bridge, store, space }) {
  const host = makeHost(registry, bridge);
  const bot = mindbot.createMindBot({ host, space: space || 'adeebometer', autoStudy: false, ...(store ? { store } : {}) });
  const knows = { docs: [], code: [], commands: [], packages: [] };
  const tools = q => bestOf(registry.checks || [], q, x => words(x.title + ' ' + x.id), 6).map(x => ({ id: x.id, label: x.title, about: x.group }));
  const infos = new WeakMap();
  let lastOffer = null;
  /* agent: an AI agent's question through the door; it never takes the person's yes, nor leaves an offer for it */
  async function respond(text, s, agent) {
    const t0 = performance.now();
    const why = s && Array.isArray(s.why) ? s.why : [];
    if (!agent && lastOffer && YES.test(text || '')) {
      const offer = lastOffer; lastOffer = null;
      const out = { kind: 'say', text: offer.label.replace(/\s*\(.*\)\s*$/, '') + ': starting it. AdeeboMeter asks you first, below.', offer };
      infos.set(out, { by: 'adapter', go: true, ms: performance.now() - t0 });
      why.push('A yes to the check offered just before: that check, nothing else.');
      return out;
    }
    if (bridge && MY_NET.test(text || '') && !NOT_FACT.test(text || '')) {
      const f = await bridge.call('netfacts', { text });
      if (f && f.ok && f.data && Array.isArray(f.data.lines) && f.data.lines.length) {
        const out = { kind: 'say', text: f.data.lines.join('\n') };
        infos.set(out, { by: 'measure', ms: performance.now() - t0 });
        why.push('Read now from this PC\'s network settings; nothing was sent.');
        if (!agent) lastOffer = null;
        return out;
      }
    }
    let out = await bot.respond(text, { docs: async () => [], attached: [], model: false, prev: s && s.prev, lastKind: s && s.lastKind, why, app: async () => knows, tools });
    /* an AI agent gets the facts, not the persona's voice line (pilot 2: "Harmony across the ecosystem." led its answer) */
    if (agent && out.lead) { const { lead, ...rest } = out; out = rest; }
    if (out.kind === 'none' && !(out.text || '').trim()) out = { ...out, text: NOT_UNDERSTOOD };
    if (!agent) lastOffer = (out.offers && out.offers[0]) || out.offer || null;
    infos.set(out, { by: out.measured ? 'measure' : 'mindbot', ms: performance.now() - t0 });
    return out;
  }
  return { bot, respond: (text, s) => respond(text, s, false), answer: text => respond(text, { why: [] }, true), info: r => infos.get(r) || null };
}

/** One conversation without a screen (tools/ask_pilot.mjs, in Node). turn(text) -> { lines, kind, card?, ms, by }. */
export async function startAsk({ mindbot, registry, bridge, store }) {
  const ab = askBot({ mindbot, registry, bridge, store });
  let prev, lastKind;
  async function turn(text) {
    const t0 = performance.now();
    text = (text || '').trim().slice(0, 500);
    if (!text) return null;
    const reply = await ab.respond(text, { prev, lastKind, why: [] });
    prev = text; lastKind = reply.kind;
    const info = ab.info(reply) || {};
    const lines = [reply.lead || '', mindbot.replyText(reply)].join('\n').split(/\n+/).filter(Boolean);
    const card = reply.offer || (reply.kind === 'plan' && reply.steps && reply.steps.length ? { steps: reply.steps } : null);
    return { kind: reply.kind, lines: lines.length ? lines : [NOT_UNDERSTOOD], raw: reply, by: info.by || 'mindbot', ...(card ? { card } : {}), ms: performance.now() - t0 };
  }
  return { turn, bot: ab.bot };
}
