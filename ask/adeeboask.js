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
  for (const t of reg.calls || []) {
    const name = t.name.replace(/_/g, ' '), short = name.replace(/\b(\w+) is\b/, "$1's");   /* "where is the break" is said "where's the break" */
    out.push({ name, aka: short !== name ? [t.name, short] : [t.name], words: [], what: t.what });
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
  const read = async text => {
    const s = persona(text) || run(text);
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
      return { ...(lead ? { lead } : {}), lines: d.data.lines, ...(d.data.offer ? { offer: d.data.offer } : {}) };
    },
    about: reg.about,
    help: reg.help,
    keepConversation: false,
    appMap: () => appMapOf(reg),
    /* a question about the app: answered from the registry's own words */
    askApp: async q => {
      /* a name said whole wins ("where's the break"); else the best match among entries that can say what they do */
      const map = appMapOf(reg).filter(f => f.what), low = ' ' + q.toLowerCase().replace(/[?!.,]/g, ' ') + ' ';
      const named = map.filter(f => [f.name, ...(f.aka || [])].some(n => n && n.length > 3 && low.includes(' ' + n.toLowerCase().replace(/[?!.,_]/g, ' ').trim() + ' ')))
        .sort((a, b) => b.name.length - a.name.length)[0];
      const hit = named || bestOf(map, q, f => words([f.name, ...(f.aka || []), ...(f.words || []), f.what].join(' ')), 1)[0];
      return hit && hit.what ? { text: `${hit.name}: ${hit.what}`, cites: [], plain: true } : null;
    },
    understand: read,
    propose: async text => ({ ...(await read(text)), from: 'rules' }),
    labelOf: id => { const c = (reg.checks || []).find(x => x.id === id); return c ? c.title : id; },
    environment: async () => { const r = await bridge.call('environment', {}); return r && r.ok ? r.data : null; },
    busy: () => false
  };
}

/** MindBot with AdeeboMeter as its host, and respond() for the Ask screen (MindBotUIOptions.respond): AdeeboMeter's
 *  own two shortcuts first (a yes to the check just offered; its live network facts), then MindBot. info(reply) says
 *  who answered, and go: the reply is a yes, so its offer starts at once (AdeeboMeter still asks first).
 *  answer(text): the same for an AI agent's question (the door's ask). */
export function askBot({ mindbot, registry, bridge, store }) {
  const host = makeHost(registry, bridge);
  const bot = mindbot.createMindBot({ host, space: 'adeebometer', autoStudy: false, ...(store ? { store } : {}) });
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
