/* Ask pilot: MindBot as the engine, AdeeboMeter as the hands.
   MindBot understands and plans. AdeeboMeter measures and runs checks, through a narrow bridge (named calls only).
   MindBot gets no shell, no files and no network of its own: it is made with model off, autoStudy off and no research
   engine, and the window it runs in blocks every request that isn't this folder.
   English only (MindBot's languages option). A problem ("my internet is slow") goes to AdeeboMeter through MindBot's
   measure hook: AdeeboMeter's own reading (Ask.Understand) and its live numbers, with the check to offer.
   Everything else AdeeboMeter can say or do is its part in MindBot (Host.hear; Adeeb, 1 Jan 2027): it gets a copy of every
   message, already put right ("no, I meant last month"), and says what it has; MindBot's judge holds that against what was
   told and what is known, and says one. Nothing answers in front of MindBot but a yes to what was just offered. */

/* "yes", "run it", "go ahead" right after a reply that offered a check: that check, never anything else */
const YES = /^\s*(?:yes|yeah|yep|yup|ya|sure|ok(?:ay)?|ok(?:ay)? (?:do (?:it|that)|go)|go ahead|go for it|do it|do that|run it|run that|start it|check it|please do|yes please|let'?s do it|y)\s*(?:please|now|then)?\s*[.!]*\s*$/i;
const NEXT_TIME = /^(?:yes|yeah|ok(?:ay)?|sure|please|and|then|[ ,])*(?:can you |could you )?(?:catch|record|keep|save|set|do|make|watch|get)\b.{0,24}\b(?:next time|up|that flow|the flow|evidence|proof)(?: please| then)?[.! ]*$/i;
/* "what is my ip", "my router's address", "which dns", "wifi link speed": AdeeboMeter's live reading, before MindBot's memory;
   a how-to or a problem with the same words ("change my dns", "ip conflict") stays with MindBot */
const MY_NET = /\b(?:ip|ip address|gateway|dns|ssid|link (?:speed|rate)|(?:wi-?fi|wifi|ethernet|connection) (?:speed|rate|signal|name)|signal strength|network name|(?:router|gateway|modem|pc|computer)'?s? address|name of (?:the|my|this) (?:wi-?fi|network)|how (?:strong|good) is (?:my|the) (?:wi-?fi|signal|wireless))\b/i;
const NOT_FACT = /\b(?:change|set|switch|reset|renew|release|flush|conflict|hide|static|fix|block|leak\w*|why|slow|not|won'?t|can'?t|fail\w*|keeps?|fastest|best|compare|race|test|look ?up|records?|router page|[a-z0-9-]+\.[a-z]{2,})\b/i;
const ONLY_ENGLISH = 'I only understand English. Ask me in English and I\'ll check your network and PC.';
const NOT_UNDERSTOOD = 'I didn\'t understand that. I only understand English, and questions about your network and PC.';

/* words people use, for the matching below: lower case, no punctuation, no little words */
const LITTLE = new Set('a an the my me i is are am be it its this that to of in on at for and or but with do does did can could would should will what why how when where which who whats keep keeps so very really too just'.split(' '));
const words = s => (s || '').toLowerCase().replace(/[^a-z0-9+.\- ]+/g, ' ').split(/\s+/).filter(w => w && !LITTLE.has(w));

/* what AdeeboMeter did with a sentence (AskDo's ids), and which of them only offer: a check, a change, a page or a setting */
const didOf = d => (d && Array.isArray(d.did) && d.did[0]) || '', OFFERS = /^(?:check|act|need|page|set):/;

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

/** What AdeeboMeter's checks are, for MindBot to find them by (Host.can): each with all the Toolbox says of it. The registry's own words, none written for this. */
export function canOf(reg) {
  return (reg.checks || []).map(c => ({ id: c.id, title: c.title, called: c.called || '', finds: c.finds || [], of: c.of || [], about: [String(c.what || '').replace(/\s*Use it for: [^.]*\./, '').replace(/Returns rows[^:]*:/, '').replace(/Pure arithmetic, nothing sent\./, ''), c.about || '', ...(c.inputs || []).map(i => `${i.label} ${i.hint}`)] }));
}

/** The best entries of the registry for some words, by how many of their words match. */
function bestOf(list, text, wordsOf, most) {
  const q = new Set(words(text)); if (!q.size) return [];
  return list.map(x => { const w = wordsOf(x); let n = 0; for (const t of w) if (q.has(t)) n++; return { x, n: n / Math.sqrt(Math.max(1, w.length)) }; })
    .filter(s => s.n > 0).sort((a, b) => b.n - a.n).slice(0, most).map(s => s.x);
}

/** MindBot's host: what only AdeeboMeter has. onMeasured(m) hears each measurement AdeeboMeter gave; hear(m) is its part in every message. */
export function makeHost(reg, bridge, onMeasured, hear, use) {
  const persona = text => {
    const t = text.toLowerCase();
    if (!/\b(talk|speak|be|mode|persona|voice|switch|change|set|use)\b/.test(t)) return null;
    for (const p of reg.personas || []) if (t.includes(p.name.toLowerCase()) || new RegExp(`\\b${p.id}\\b`).test(t)) return { step: 'persona', id: p.id, label: 'Talk as ' + p.name };
    for (const m of reg.moods || []) if (new RegExp(`\\b${m.id}\\b`).test(t) || t.includes(m.name.toLowerCase())) return { step: 'mood', id: m.id, label: 'Mood: ' + m.name };
    return null;
  };
  const read = async text => {
    const s = persona(text);   /* (a check is found by MindBot in the app's own list: can) */
    return { steps: s ? [s] : [], heard: [], fixed: [], questions: [], notes: [], name: s ? s.label : '', followUp: false };
  };
  return {
    name: 'AdeeboMeter',
    languages: ['en'],
    words: { otherLanguage: ONLY_ENGLISH, own: ['AdeeboMeter', 'Ask'] },
    /* a network app: addresses and names are what it's about, so answers show them (MindBot hides them otherwise) */
    notPrivate: ['IP address', 'MAC address', 'host name'],
    actsOnFiles: false,
    ...(hear ? { hear } : {}), ...(hear && use ? { use, can: canOf(reg) } : {}),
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
      if (onMeasured) onMeasured({ ...m, intent: d.data.intent, ...(d.data.next ? { next: d.data.next } : {}) });
      return m;
    },
    about: reg.about,
    help: reg.help,
    keepConversation: false,
    appMap: () => appMapOf(reg),
    /* a question about the app: answered from the registry's own words */
    askApp: async q => {
      /* a name said whole wins ("where's the break"); else the best match among entries that can say what they do.
         The named calls are left out: their words are the assistants' manual, and it was read out as the answer to
         "what happened yesterday" (22 Dec). AdeeboMeter answers those itself, before MindBot (askapp) */
      const map = appMapOf({ pages: reg.pages }).filter(f => f.what), low = ' ' + q.toLowerCase().replace(/[?!.,]/g, ' ') + ' ';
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

/* a sentence that asks to forget something: taken widely, as all it costs is this page's own few words */
const FORGETS = /\b(?:forg[eo]t\w*|erase\w*|delete\w*|remove\w*|wipe\w*|take (?:it|that|this) back|undo)\b/i;
/* ... and one that asks it to forget what it was told: only then does the copy made before an update go ("remove an app" is no such thing) */
const TOLD_GONE = /\bforget\b|\b(?:erase|wipe|delete|remove)\b.*\b(?:memory|everything|what (?:i|you)|i (?:said|told)|that|my name)\b|\btake (?:it|that|this) back\b/i;
const takesAway = c => !!c && Object.keys(c).some(k => /^(?:forget|correct|reject|merge|rename|edit)/.test(k));
/** Who wrote an answer, in one line under "How I got this". by: 'mindbot', 'measure' (MindBot read the sentence, AdeeboMeter's
 *  numbers answered), 'app' (AdeeboMeter, chosen by MindBot among all that was found) or 'adapter' (a yes to what was offered). */
export function whoSays(info) {
  const by = info && info.by;
  if (by === 'mindbot') return 'Answered by: MindBot.';
  if (by === 'measure') return 'Answered by: AdeeboMeter\'s live numbers, after MindBot read the question.';
  return by === 'app' ? 'Answered by: AdeeboMeter. MindBot compared it with what else it found.' : 'Answered by: AdeeboMeter. MindBot was not asked.';
}

/* Journey's record of one answer (MindBot's journey/recorder.ts), held until it is known whose answer was given. MindBot writes
   down what it does as it does it; its own "said" waits here. Its three places that only look in files are left out: Ask
   reads no files. What AdeeboMeter had to say is in it beside the others, as MindBot's judge saw it. */
const FILE_PLACES = ['files', 'book', 'finder'];
function journal(R, text) {
  if (!R) return null;
  let held = null, read = false;
  const noFiles = l => (l || []).filter(x => !FILE_PLACES.includes(x && x.place ? x.place : x));
  const forBot = new Proxy(R, { get: (r, k) => k === 'said' ? s => { held = s; } : k === 'read' ? s => { read = true; r.read(s); }
    : k === 'asked' ? s => { const to = noFiles(s.to); if (to.length || s.round === 1) r.asked({ ...s, to, skipped: noFiles(s.skipped) }); }
      : k === 'place' ? p => { const end = r.place(p); return FILE_PLACES.includes(p) ? (found, failed) => (found.length ? end(found, failed) : []) : end; } : r[k] });
  return {
    forBot,
    stood: () => { if (held) R.said({ ...held, text: own(held.text) }); },
    app: (said, why) => {
      if (!said) return;
      if (!read) { R.read({ text, kind: 'ask', whose: 'unsure' }); R.asked({ round: 1, to: ['app'], skipped: [], sure: true, why }); }
      const [f] = R.place('app')([{ by: 'read on this PC', answer: said }]);
      R.judged({ pick: f.id, rule: 'now', why }); R.said({ text: said, state: 'sure' });
    },
  };
}

/** MindBot for MindBot's own screens (Chat, Memory): the same bot, with respond() going through the routes
 *  below. Every other call (mind, change, curriculum, study, forget...) is MindBot's own, so Memory shows and undoes
 *  what MindBot really keeps. info(reply) says who answered, and the check to offer. */
export function askBot({ mindbot, registry, bridge, store }) {
  let measured = null, lastProblem = '';
  const host = makeHost(registry, bridge, m => { measured = m; lastProblem = m.intent || ''; }, bridge && (m => hears(m)), bridge && ((id, m) => uses(id, m)));
  const bot = mindbot.createMindBot({ host, space: 'adeebometer', autoStudy: false, ...(store ? { store } : {}) });
  const knows = { docs: [], code: [], commands: [], packages: [] };
  const infos = new WeakMap();
  /* ctx: the few words AdeeboMeter gave with its last answer, handed back so "and yesterday?" keeps the subject */
  let lastOffer = null, lastFlow = null, ctx = '', told = '';
  const flowIn = l => (l || []).find(c => c && /^flow_ready:/.test(c.call || '')) || null;
  /* told: AdeeboMeter's own answers in this chat, the newest 4,000 letters, so "you said ..." can be checked against its
     readings. Never MindBot's: those can hold what the person told it, and a copy here outlived a "forget" (1 Jan 2027) */
  let life = 0;
  const letGo = all => {
    life++; told = ctx = lastProblem = ''; lastOffer = lastFlow = measured = null;
    if (bridge && bridge.forgot) bridge.forgot(!!all);   /* the page drops what it keeps beside MindBot, and the copy made before an update */
  };
  const dropWords = () => { life++; told = ctx = lastProblem = ''; lastOffer = lastFlow = measured = null; };
  async function respond(text, s) {
    /* Journey asks a question once more, to compare: it only looks, so this chat's own thread is put back after it */
    if (s && s.looks) {
      const was = [told, ctx, lastProblem, lastOffer, lastFlow];
      try { return await answer(text, s); } finally { [told, ctx, lastProblem, lastOffer, lastFlow] = was; }
    }
    /* a thing told, put right in Journey: MindBot's alone */
    if (s && s.chat === 'journey') return bot.respond(text, s);
    const forgets = FORGETS.test(text || ''); if (forgets) dropWords();
    const at = life, out = await answer(text, s), info = infos.get(out) || {};
    if (forgets && TOLD_GONE.test(text || '')) letGo(/\b(?:everything|all)\b/i.test(text));
    if (at !== life) { told = ctx = ''; lastOffer = lastFlow = null; }   /* forgotten while this was being answered */
    else if (info.by !== 'mindbot' && !info.mixed) told = (told + '\n' + ((out && (mindbot.replyText ? mindbot.replyText(out) : out.text)) || '')).slice(-4000);
    if (s && Array.isArray(s.why)) s.why.push(whoSays(info));
    return out;
  }
  async function answer(text, s) {
    const J = journal(s && s.record, text), out = await turn(text, s, J), info = infos.get(out) || {};
    if (J) { if (info.by !== 'adapter') J.stood(); else J.app((mindbot.replyText ? mindbot.replyText(out) : out.text) || '', whoSays(info).replace(/^Answered by: /, '')); }
    return out;
  }
  /* AdeeboMeter's part in one message: what it has for it, by a name MindBot hands back when it was the one chosen. It only reads: an offer
     is made, never begun, and what it says of the chat (ctx, what was offered) is kept once it was said */
  let heard = new Map();
  const has = (id, says, d = {}) => { heard.set(id, d); return { ...says, id }; };
  async function hears(m) {
    /* (what is not to be done, and a yes or no to MindBot's own question, are not for it) */
    if (m.kind === 'dont' || m.kind === 'reply') return null;
    const text = m.text;
    if (MY_NET.test(text) && !NOT_FACT.test(text)) {
      const f = await bridge.call('netfacts', { text }), lines = f && f.ok && f.data && f.data.lines;
      if (Array.isArray(lines) && lines.length) return has('netfacts', { text: lines.join('\n'), covers: text.match(MY_NET)[0], live: true }, { ctx: JSON.stringify({ did: 'netfacts', q: text.slice(0, 200) }), read: true });
    }
    /* (a message that was put right stands by itself: the words of the answer before would be added a second time. Asked to dig something up or to show it, AdeeboMeter looks for that thing by itself too: an answer goes before an offer, and the asking words, "find out", are no part of it) */
    const ask = async (q, c) => { const a = await bridge.call('askapp', { text: q, ctx: c, said: told }); return (a && a.ok && a.data) || {}; };
    const kind = x => (typeof x.text === 'string' && x.text ? (OFFERS.test(didOf(x)) ? 1 : 2) + (x.strange ? 0 : 0.5) : x.problem ? 0.5 : 0);
    let d = await ask(text, m.typed.trim() === text.trim() ? ctx : '');
    if (m.of) { const e = await ask(m.of, ''); if (kind(e) > kind(d) || kind(e) === 2.5) d = e; }
    /* ("and the day before?", "the hardware one": nothing for it made whole, and AdeeboMeter knows what its own answer before was about) */
    if (ctx && kind(d) < 2 && m.typed.trim() !== text.trim()) { const e = await ask(m.typed, ctx); if (kind(e) > kind(d) && e.keep && didOf(e) !== 'cancel') d = { ...e, covers: [...(e.covers || []), text] }; }
    const did = didOf(d), covers = Array.isArray(d.covers) ? d.covers : [];
    if (typeof d.text === 'string' && d.text) {
      /* a check, a change, a page or a setting is something it can do, and no answer; words its examples never had are a guess */
      const offer = OFFERS.test(did), live = !offer && !/^(?:no|def|about|fact|cancel|undo):?/.test(did);
      return has('app', { text: d.text, covers, ...(offer ? { is: 'offer' } : {}), ...(d.offer ? { offers: [{ call: d.offer.call, label: d.offer.label }] } : {}), ...(live ? { live } : {}), ...(d.strange ? { unsure: true } : {}) }, d);
    }
    /* a problem it knows by its own examples: MindBot's reading of trouble goes first (the measure hook), this where it read none */
    if (typeof d.problem === 'string' && d.problem) {
      const r = await bridge.call('diagnose', { text, kind: d.problem, sure: '1' }), x = r && r.ok && r.data;
      if (x && x.sure && Array.isArray(x.lines) && x.lines.length) return has('problem', { text: [x.lead, ...x.lines].filter(Boolean).join('\n'), covers, live: true, unsure: true }, { offer: x.offer || null, chips: x.next ? [x.next] : [], ctx: JSON.stringify({ did: 'problem:' + (x.intent || d.problem), q: text.slice(0, 200) }) });
    }
    return null;
  }
  /* one of its checks, which MindBot found by what the Toolbox says of it: worked out at once where it is a sum and the message has all it takes, else offered */
  async function uses(id, m) {
    const a = await bridge.call('askapp', { text: m.text, ctx: '', said: '', use: id }), d = (a && a.ok && a.data) || {}; if (typeof d.text !== 'string' || !d.text) return null;
    return has('use:' + id, { text: d.text, covers: Array.isArray(d.covers) ? d.covers : [], ...(OFFERS.test(didOf(d)) ? { is: 'offer' } : {}), ...(d.offer ? { offers: [{ call: d.offer.call, label: d.offer.label }] } : {}) }, d);
  }
  const byApp = r => (r && r.app && heard.has(r.app) ? r : r && r.kind === 'multi' ? (r.parts || []).map(p => byApp(p.reply)).find(Boolean) : undefined);
  async function turn(text, s, J) {
    const t0 = performance.now(), why = s && Array.isArray(s.why) ? s.why : [];
    /* a yes to what was just offered: its Run card comes up (the person still presses Run) */
    const go = (offer, say, line) => {
      const out = { kind: 'say', text: offer.label.replace(/\s*\(.*\)\s*$/, '') + say }; lastOffer = lastFlow = null;
      infos.set(out, { by: 'adapter', offer, go: true, ms: performance.now() - t0 }); why.push(line); return out;
    };
    if (lastOffer && YES.test(text || '')) return go(lastOffer, ': press Run below to start it.', 'A yes to the check offered just before: its Run card, nothing run yet.');
    /* "catch it next time", "set that up": the flow offered under the answer before, nothing made yet */
    if (lastFlow && NEXT_TIME.test(text || '')) return go(lastFlow, ': press Run below to set it up.', 'A yes to the flow offered just before: its Run card, nothing made yet.');
    measured = null; heard = new Map();
    const reply = await bot.respond(text, { ...(s || {}), ...(J ? { record: J.forBot } : {}), why, docs: async () => [], attached: [], model: false, app: async () => knows });
    let out = ownWords(reply); ownWhy(why);
    const its = byApp(reply), d = its ? heard.get(its.app) : null, info = { by: d ? (d.read ? 'measure' : 'app') : measured ? 'measure' : 'mindbot' };
    if (d) {
      const chips = Array.isArray(d.chips) ? d.chips : [];
      if (Array.isArray(d.did) && d.did[0] === 'cancel' && !(s && s.looks)) {
        /* a check waiting for Run gets its Not now; one already running is stopped. AdeeboMeter says what happened */
        const c = await bridge.call('notnow', {}); lastOffer = null;
        if (c && c.ok && c.data && typeof c.data.say === 'string' && c.data.say && out.kind === 'say') out = { ...out, text: c.data.say };
      } else { lastFlow = flowIn(chips) || (d.keep ? lastFlow : null); lastOffer = d.offer || (d.keep ? lastOffer : null); if (typeof d.ctx === 'string') ctx = d.ctx; }
      Object.assign(info, { offer: d.offer || null, chips, go: !!(d.go && d.offer), mixed: out.kind === 'multi' });
    } else {
      ctx = measured && lastProblem ? JSON.stringify({ did: 'problem:' + lastProblem, q: String(text || '').slice(0, 200) }) : '';
      /* (its offer stands under MindBot's own answer: "the printer will not print" is kept, and the check is there to run) */
      const label = reply.offers && reply.offers[0] && reply.offers[0].label, under = label && [...heard.values()].map(d => d.offer).find(o => o && o.label === label); if (under) lastFlow = null;
      Object.assign(info, { offer: under || reply.offer || (measured && measured.offer) || null, chips: measured && measured.next ? [measured.next] : [] });
      if (out.kind === 'none' && !(out.text || '').trim()) out = { ...out, text: NOT_UNDERSTOOD };
      lastOffer = info.offer; lastFlow = flowIn(info.chips);
    }
    info.ms = performance.now() - t0; infos.set(out, info);
    return out;
  }
  /* every call of MindBot's that takes something away (forget, forgetSource, purge, retract, undo, change ...) empties this page's own
     few words too: before it, so nothing answers from them meanwhile, and after it */
  const wrapped = new Proxy(bot, { get: (b, k) => (k === 'respond' ? respond : typeof b[k] !== 'function' ? b[k]
    : /^(?:forget|purge|retract|undo|change)/.test(String(k)) ? async (...a) => { if (k === 'change' && !takesAway(a[0])) return b[k](...a); const all = k === 'forget' || k === 'purge'; letGo(all); try { return await b[k](...a); } finally { letGo(all); } } : b[k].bind(b)) });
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
