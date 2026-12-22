/* Ask pilot: MindBot as the engine, AdeeboMeter as the hands.
   MindBot understands and plans. AdeeboMeter measures and runs checks, through a narrow bridge (named calls only).
   MindBot gets no shell, no files and no network of its own: it is made with model off, autoStudy off and no research
   engine, and the window it runs in blocks every request that isn't this folder.
   English only (MindBot's languages option). A problem ("my internet is slow") goes to AdeeboMeter through MindBot's
   measure hook: AdeeboMeter's own reading (Ask.Understand) and its live numbers, with the check to offer. */

/* "yes", "run it", "go ahead" right after a reply that offered a check: that check, never anything else */
const YES = /^\s*(?:yes|yeah|yep|yup|ya|sure|ok(?:ay)?|ok(?:ay)? (?:do (?:it|that)|go)|go ahead|go for it|do it|do that|run it|run that|start it|check it|please do|yes please|let'?s do it|y)\s*(?:please|now|then)?\s*[.!]*\s*$/i;
/* "what is my ip", "my router's address", "which dns", "wifi link speed": AdeeboMeter's live reading, before MindBot's memory;
   a how-to or a problem with the same words ("change my dns", "ip conflict") stays with MindBot */
const MY_NET = /\b(?:ip|ip address|gateway|dns|ssid|link (?:speed|rate)|(?:wi-?fi|wifi|ethernet|connection) (?:speed|rate|signal|name)|signal strength|network name)\b/i;
const NOT_FACT = /\b(?:change|set|switch|reset|renew|release|flush|conflict|hide|static|fix|block|leak\w*|why|slow|not|won'?t|can'?t|fail\w*|keeps?)\b/i;
/* a question about the app itself - flows, the GPU / Hardware / Security / Apps / AI pages, connecting an AI assistant: asked of
   AdeeboMeter (AskTopics) before MindBot; it answers only when it is sure, else MindBot has it as before */
const APP_Q = /\b(?:flows?|automat\w*|evidence|proof|schedul\w*|gpu|graphics|vram|hardware|ram|bios|secure boot|processor|throttl\w*|ai|model|llm|ollama|lm studio|tokens|find out why|security|secure|safe|hacked|privacy|apps?|passport|startup|agents?|claude|chat ?gpt|gpt|openai|codex|cursor|copilot|gemini|mcp|assistants?)\b/i;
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

/** MindBot's host: what only AdeeboMeter has. onMeasured(m) hears each measurement AdeeboMeter gave. */
export function makeHost(reg, bridge, onMeasured) {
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
    /* a problem or a what's-wrong question: AdeeboMeter reads it and its live numbers; null when it isn't sure */
    /* AdeeboMeter's problems, as data: MindBot says which one a complaint is about (ctx.kind), so the app never reads
       the sentence again (MindBot issue #5) */
    problems: Array.isArray(reg.problems) ? reg.problems : undefined,
    measure: async (q, ctx) => {
      const d = await bridge.call('diagnose', { text: q, kind: (ctx && ctx.kind) || '', sure: ctx && ctx.sure ? '1' : '' });
      if (!(d && d.ok && d.data && d.data.sure && Array.isArray(d.data.lines) && d.data.lines.length)) return null;
      /* the lead is AdeeboMeter's voice line only: MindBot shows it inline before the lines, so a title there ran into the
         next line ("not the internet The network is fine") */
      const lead = typeof d.data.lead === 'string' && d.data.lead ? d.data.lead : undefined;
      const m = { ...(lead ? { lead } : {}), lines: d.data.lines, ...(d.data.offer ? { offer: d.data.offer } : {}) };
      /* the "keep evidence next time" flow stays with this page (a chip), MindBot gets the answer as before */
      if (onMeasured) onMeasured(d.data.next ? { ...m, next: d.data.next } : m);
      return m;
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

/* Ask reads no files and speaks as itself: MindBot's few lines that say otherwise, where a person meets them (21 Dec
   2026, found by asking). Whole phrases only, so what the person told Ask is never reworded. */
const OWN_WORDS = [
  [/^I can't do that from here\.$/, 'I can\'t do that from here. I can run AdeeboMeter\'s checks (say "run a speed test"), or tell me what\'s wrong.'],
  [/From MindBot's built-in/g, 'From built-in'],
  [/MindBot's built-in/g, 'built-in'],
  [/Common knowledge, written for MindBot;/g, 'Common knowledge;'],
  [/Nothing in your files or what you said answers this;/g, 'Nothing you told me answers this;'],
  [/I only know what you tell me and what's in the files you add\./g, 'I only know what you tell me.'],
  [/^Answered from what you stated, not from your files\./, 'Answered from what you stated.'],
  [/I learn from what you tell me and the files you give me\./g, 'I learn from what you tell me.'],
  [/That last one wasn't from a file: it came from our conversation\./g, 'That last one came from our conversation.'],
  [/I checked again against your files:/g, 'I checked again:'],
  [/Take it easy today\. The files will keep\./g, 'Take it easy today.'],
  [/That last one wasn't from a file: it came from what I know built in\./g, 'That last one came from what I know built in.'],
  [/, and I read files written in many\./g, '.'],
];
const own = s => (typeof s === 'string' ? OWN_WORDS.reduce((t, [from, to]) => t.replace(from, to), s) : s);
/** The reply in those words: a copy, with its parts, sources and checks. */
export function ownWords(r) {
  if (!r || typeof r !== 'object') return r;
  const out = { ...r };
  for (const k of ['text', 'lead', 'note', 'from']) if (typeof out[k] === 'string') out[k] = own(out[k]);
  if (Array.isArray(out.cites)) out.cites = out.cites.map(c => (c && c.where ? { ...c, where: own(c.where) } : c));
  if (Array.isArray(out.checks)) out.checks = out.checks.map(c => (c && c.label ? { ...c, label: own(c.label) } : c));
  if (Array.isArray(out.parts)) out.parts = out.parts.map(p => (p && p.reply ? { ...p, reply: ownWords(p.reply) } : p));
  return out;
}
/* "How I got this": the same words, and no line about a search of no files */
function ownWhy(why) {
  if (!Array.isArray(why)) return;
  const kept = why.map(w => own(w).replace(/(^|[.:] )Searched 0 files, by words\. ?/g, '$1').trim()).filter(Boolean);
  why.splice(0, why.length, ...kept);
}

/** MindBot for MindBot's own screens (Chat, Memory): the same bot, with respond() going through the routes
 *  below. Every other call (mind, change, curriculum, study, forget...) is MindBot's own, so Memory shows and undoes
 *  what MindBot really keeps. info(reply) says who answered, what MindBot said first, and the check to offer. */
export function askBot({ mindbot, registry, bridge, store }) {
  let measured = null;
  const host = makeHost(registry, bridge, m => { measured = m; });
  const bot = mindbot.createMindBot({ host, space: 'adeebometer', autoStudy: false, ...(store ? { store } : {}) });
  const knows = { docs: [], code: [], commands: [], packages: [] };
  const tools = q => bestOf(registry.checks || [], q, x => words(x.title + ' ' + x.id), 6).map(x => ({ id: x.id, label: x.title, about: x.group }));
  const infos = new WeakMap();
  let lastOffer = null;
  async function respond(text, s) {
    const t0 = performance.now();
    /* a yes to the check just offered: its Run card comes up (the person still presses Run) */
    if (lastOffer && YES.test(text || '')) {
      const offer = lastOffer; lastOffer = null;
      const out = { kind: 'say', text: offer.label.replace(/\s*\(.*\)\s*$/, '') + ': press Run below to start it.' };
      infos.set(out, { by: 'adapter', offer, go: true, ms: performance.now() - t0 });
      if (s && Array.isArray(s.why)) s.why.push('A yes to the check offered just before: its Run card, nothing run yet.');
      return out;
    }
    if (bridge && MY_NET.test(text || '') && !NOT_FACT.test(text || '')) {
      const f = await bridge.call('netfacts', { text });
      if (f && f.ok && f.data && Array.isArray(f.data.lines) && f.data.lines.length) {
        const out = { kind: 'say', text: f.data.lines.join('\n') };
        infos.set(out, { by: 'measure', offer: null, ms: performance.now() - t0 });
        if (s && Array.isArray(s.why)) s.why.push('Read now from this PC\'s network settings; nothing was sent.');
        lastOffer = null;
        return out;
      }
    }
    if (bridge && APP_Q.test(text || '')) {
      const a = await bridge.call('askapp', { text });
      if (a && a.ok && a.data && typeof a.data.text === 'string' && a.data.text) {
        const out = { kind: 'say', text: a.data.text };
        const chips = Array.isArray(a.data.chips) ? a.data.chips : [];
        infos.set(out, { by: 'app', offer: a.data.offer || null, chips, ms: performance.now() - t0 });
        if (s && Array.isArray(s.why)) s.why.push('A question about AdeeboMeter itself, answered from its own flows, pages and settings.');
        lastOffer = a.data.offer || null;
        return out;
      }
    }
    measured = null;
    const reply = await bot.respond(text, { ...(s || {}), docs: async () => [], attached: [], model: false, app: async () => knows, tools });
    let out = ownWords(reply);
    if (s) ownWhy(s.why);
    /* by: 'measure' when MindBot asked AdeeboMeter for the numbers (its measure hook), else MindBot alone */
    const info = { by: measured ? 'measure' : 'mindbot', offer: reply.offer || (measured && measured.offer) || null, chips: measured && measured.next ? [measured.next] : [] };
    if (out.kind === 'none' && !(out.text || '').trim()) out = { ...out, text: NOT_UNDERSTOOD };
    info.ms = performance.now() - t0;
    lastOffer = info.offer || null;
    infos.set(out, info);
    return out;
  }
  const wrapped = new Proxy(bot, { get: (b, k) => (k === 'respond' ? respond : typeof b[k] === 'function' ? b[k].bind(b) : b[k]) });
  return { bot: wrapped, info: r => infos.get(r) || null };
}

/** One conversation. mindbot: the imported package. Returns turn(text) -> { lines, kind, card?, ms, by }. */
export async function startAsk({ mindbot, registry, bridge, store }) {
  let measured = null;
  const host = makeHost(registry, bridge, m => { measured = m; });
  const bot = mindbot.createMindBot({ host, space: 'adeebometer', autoStudy: false, ...(store ? { store } : {}) });
  const knows = { docs: [], code: [], commands: [], packages: [] };
  let prev = '', before = '';
  const src = () => ({
    docs: async () => [], attached: [], model: false, prev, before,
    app: async () => knows,
    tools: q => bestOf(registry.checks || [], q, x => words(x.title + ' ' + x.id), 6).map(x => ({ id: x.id, label: x.title, about: x.group }))
  });
  async function turn(text) {
    const t0 = performance.now();
    text = (text || '').trim().slice(0, 500);
    if (!text) return null;
    measured = null;
    const reply = ownWords(await bot.respond(text, src()));
    const out = render(reply);
    out.raw = reply; out.by = measured ? 'measure' : 'mindbot';
    if (reply.offer || (measured && measured.offer)) out.card = reply.offer || measured.offer;
    if (out.kind === 'none' || !out.lines.join('').trim()) out.lines = [NOT_UNDERSTOOD];
    before = (before + '\nYou: ' + text + '\nAsk: ' + out.lines.join(' ')).slice(-1200); prev = text;
    out.ms = performance.now() - t0;
    return out;
  }
  function render(r) {
    const lead = r.lead ? [r.lead] : [];
    switch (r.kind) {
      case 'plan': {
        const steps = r.steps || [];
        return { kind: 'plan', lines: [...lead, steps.length ? 'I can do this:' : 'I couldn\'t find a way to do that here.', ...steps.map(s => '• ' + (s.label || s.step))], card: steps.length ? { steps } : null };
      }
      case 'tools': return { kind: 'tools', lines: [...lead, 'These checks fit:', ...r.tools.map(x => '• ' + x.label)], card: { tools: r.tools } };
      case 'none': return { kind: 'none', lines: [...lead, r.text || ''] };
      default: return { kind: r.kind, lines: [...lead, mindbot.replyText(r)].filter(x => x !== '') };
    }
  }
  return { turn, bot };
}
