/* Ask pilot: MindBot as the engine, AdeeboMeter as the hands.
   MindBot understands and plans. AdeeboMeter measures and runs checks, through a narrow bridge (named calls only).
   MindBot gets no shell, no files and no network of its own: it is made with model off, autoStudy off and no research
   engine, and the window it runs in blocks every request that isn't this folder.
   English only (MindBot's languages option). A problem ("my internet is slow") goes to AdeeboMeter through MindBot's
   measure hook: AdeeboMeter's own reading (Ask.Understand) and its live numbers, with the check to offer. */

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
 *  numbers answered), 'app' (AdeeboMeter) or 'adapter' (a yes to what was offered). mind: what became of MindBot's own answer. */
export function whoSays(info) {
  const m = (info && info.mind) || 'not asked';
  if (info && info.by === 'mindbot') return 'Answered by: MindBot.';
  if (info && info.by === 'measure') return 'Answered by: AdeeboMeter\'s live numbers, after MindBot read the question.';
  if (info && info.by === 'model') return `Answered by: ${info.model}, ${info.where}.${info.facts ? ' AdeeboMeter\'s readings went along.' : ' It got only what you typed, and this chat so far.'}`;
  return 'Answered by: AdeeboMeter. MindBot ' + (m === 'set aside' ? 'was asked too, and its answer was not used.' : 'was not asked.');
}

/* Journey's record of one answer (MindBot's journey/recorder.ts), held until it is known whose answer was given. MindBot writes
   down what it does as it does it; its own "said" waits here. Its three places that only look in files are left out: Ask
   reads no files. When AdeeboMeter answered, that is what is written: what MindBot said instead is there too, if it was asked. */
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
    app: (said, why, by) => {
      if (!said) return;
      if (!read) { R.read({ text, kind: 'ask', whose: 'unsure' }); R.asked({ round: 1, to: ['app'], skipped: [], sure: true, why }); }
      const [f] = R.place('app')([{ by: by || 'read on this PC', answer: said }]);
      R.judged({ pick: f.id, rule: 'now', why }); R.said({ text: said, state: 'sure' });
    },
  };
}

/** MindBot for MindBot's own screens (Chat, Memory): the same bot, with respond() going through the routes
 *  below. Every other call (mind, change, curriculum, study, forget...) is MindBot's own, so Memory shows and undoes
 *  what MindBot really keeps. info(reply) says who answered, what MindBot said first, and the check to offer. */
export function askBot({ mindbot, registry, bridge, store }) {
  let measured = null, lastProblem = '';
  const host = makeHost(registry, bridge, m => { measured = m; lastProblem = m.intent || ''; });
  const bot = mindbot.createMindBot({ host, space: 'adeebometer', autoStudy: false, ...(store ? { store } : {}) });
  const knows = { docs: [], code: [], commands: [], packages: [] };
  const tools = q => bestOf(registry.checks || [], q, x => words(x.title + ' ' + x.id), 6).map(x => ({ id: x.id, label: x.title, about: x.group }));
  const infos = new WeakMap();
  /* ctx: the few words AdeeboMeter gave with its last answer, handed back so "and yesterday?" keeps the subject.
     maybe: the sentence it asked about ("Did you mean ...?") */
  let lastOffer = null, lastFlow = null, ctx = '', maybe = '', told = '';
  const flowIn = l => (l || []).find(c => c && /^flow_ready:/.test(c.call || '')) || null;
  /* told: AdeeboMeter's own answers in this chat, the newest 4,000 letters, so "you said ..." can be checked against its
     readings. Never MindBot's: those can hold what the person told it, and a copy here outlived a "forget" (1 Jan 2027) */
  let life = 0;
  const letGo = all => {
    life++; told = ctx = maybe = lastProblem = ''; lastOffer = lastFlow = measured = null;
    if (bridge && bridge.forgot) bridge.forgot(!!all);   /* the page drops what it keeps beside MindBot, and the copy made before an update */
  };
  const dropWords = () => { life++; told = ctx = maybe = lastProblem = ''; lastOffer = lastFlow = measured = null; };
  async function respond(text, s) {
    /* Journey asks a question once more, to compare: it only looks, so this chat's own thread is put back after it */
    if (s && s.looks) {
      const was = [told, ctx, maybe, lastProblem, lastOffer, lastFlow];
      try { return await answer(text, s); } finally { [told, ctx, maybe, lastProblem, lastOffer, lastFlow] = was; }
    }
    /* a thing told, put right in Journey: MindBot's alone */
    if (s && s.chat === 'journey') return bot.respond(text, s);
    const forgets = FORGETS.test(text || ''); if (forgets) dropWords();
    const at = life, out = await answer(text, s), info = infos.get(out) || {};
    if (forgets && TOLD_GONE.test(text || '')) letGo(/\b(?:everything|all)\b/i.test(text));
    if (at !== life) { told = ctx = maybe = ''; lastOffer = lastFlow = null; }   /* forgotten while this was being answered */
    else if (info.by === 'model') told = (told + (info.facts ? '\n' + info.facts : '')).slice(-4000);   /* AdeeboMeter's own words, never the model's */
    else if (info.by !== 'mindbot' && !info.mixed) told = (told + '\n' + ((out && (mindbot.replyText ? mindbot.replyText(out) : out.text)) || '')).slice(-4000);
    if (s && Array.isArray(s.why)) s.why.push(whoSays(info));
    return out;
  }
  async function answer(text, s) {
    const J = journal(s && s.record, text), here = await turn(text, s, J), out = await inModelsWords(text, s, here), info = infos.get(out) || {};
    if (J) { if (info.by !== 'model' && (info.mind === 'answered' || info.mind === 'read it')) J.stood(); else J.app((mindbot.replyText ? mindbot.replyText(out) : out.text) || '', whoSays(info).replace(/^Answered by: /, ''), info.by === 'model' ? info.model : ''); }
    return out;
  }
  /* the person chose a model to word the answers (Settings > Intelligence): the answer made here goes to it as readings, when it is
     one, and it answers. What was done, kept or recalled here, an address read from this PC and a sum stay as they are, and never go.
     AdeeboMeter asks the person before readings leave (its strip, outside this page); no model, no key, "Not now" or an error: the
     answer made here stands, and says why */
  async function inModelsWords(text, s, here) {
    const brain = registry.brain, info = infos.get(here) || {};
    if (!brain || brain.id === 'mindbot' || !bridge || s && s.looks || !mayGo(here, info, s && s.why)) return here;
    const reading = info.by === 'app' || info.by === 'measure', facts = reading ? (mindbot.replyText ? mindbot.replyText(here) : here.text) || '' : '', at = life, t0 = performance.now();
    const r = await bridge.call('model', { q: String(text || ''), facts, offer: (info.offer && info.offer.label) || '' }), d = (r && r.ok && r.data) || {};
    if (d.off) return here;
    if (typeof d.text !== 'string' || !d.text || at !== life) {
      const out = { ...here, unsure: { why: 'Not from ' + brain.name, files: [{ name: String(d.why || (d.stopped || d.done ? 'stopped' : 'no answer')).replace(/\.$/, '') }] } };
      infos.set(out, info); return out;
    }
    const out = { kind: 'say', text: d.text, ...(here.offer ? { offer: here.offer } : {}), unsure: { why: 'Answered by', files: [{ name: d.who }] } };
    maybe = '';
    infos.set(out, { ...info, by: 'model', model: d.who, where: d.where, facts, mixed: false, ms: (info.ms || 0) + performance.now() - t0 });
    return out;
  }
  async function turn(text, s, J) {
    let asked = false; const t0 = performance.now();
    if (maybe && YES.test(text || '')) text = maybe;
    maybe = '';
    /* a yes to the check just offered: its Run card comes up (the person still presses Run) */
    if (lastOffer && YES.test(text || '')) {
      const offer = lastOffer; lastOffer = null;
      const out = { kind: 'say', text: offer.label.replace(/\s*\(.*\)\s*$/, '') + ': press Run below to start it.' };
      infos.set(out, { by: 'adapter', offer, go: true, ms: performance.now() - t0 });
      if (s && Array.isArray(s.why)) s.why.push('A yes to the check offered just before: its Run card, nothing run yet.');
      return out;
    }
    /* "catch it next time", "set that up": the flow offered under the answer before - its Run card, nothing made yet */
    if (lastFlow && NEXT_TIME.test(text || '')) {
      const offer = lastFlow; lastFlow = lastOffer = null;
      const out = { kind: 'say', text: offer.label.replace(/\s*\(.*\)\s*$/, '') + ': press Run below to set it up.' };
      infos.set(out, { by: 'adapter', offer, go: true, ms: performance.now() - t0 });
      return out;
    }
    if (bridge && MY_NET.test(text || '') && !NOT_FACT.test(text || '')) {
      const f = await bridge.call('netfacts', { text });
      if (f && f.ok && f.data && Array.isArray(f.data.lines) && f.data.lines.length) {
        const out = { kind: 'say', text: f.data.lines.join('\n') };
        infos.set(out, { by: 'measure', here: true, offer: null, ms: performance.now() - t0 });
        if (s && Array.isArray(s.why)) s.why.push('Read now from this PC\'s network settings; nothing was sent.');
        lastOffer = null; ctx = JSON.stringify({ did: 'netfacts', q: String(text || '').slice(0, 200) });
        return out;
      }
    }
    /* everything AdeeboMeter can do itself, first: its readings, checks, pages, settings and what it can't do (AskDo). It
       answers only when it is sure; a problem ("my internet is slow") is named and goes on to MindBot, as before */
    let problem = '', near = '', reply = null;
    const why = s && Array.isArray(s.why) ? s.why : [], ask = () => { measured = null; asked = true; return bot.respond(text, { ...(s || {}), ...(J ? { record: J.forBot } : {}), why, docs: async () => [], attached: [], model: false, app: async () => knows, tools }); };
    if (bridge) {
      const a = await bridge.call('askapp', { text, ctx, said: told });
      let d = (a && a.ok && a.data) || {};
      /* words AdeeboMeter's examples never had ("my name is Sam", "the capital of Canada"): MindBot reads the sentence first,
         and what is about the person, the talk or the world stays its answer. So does what AdeeboMeter took for a problem
         and MindBot didn't ("i feel sad", "my wife left"). No list of such sentences is kept here */
      if (d.problem || d.strange && (typeof d.text === 'string' && d.text)) {
        const n = why.length; reply = await ask();
        if (!measured && isItsOwn(reply, why.slice(n))) d = {}; else if (!d.problem) why.splice(n);
      }
      if (typeof d.text === 'string' && d.text) {
        const chips = Array.isArray(d.chips) ? d.chips : [];
        let say = d.text;
        if (Array.isArray(d.did) && d.did[0] === 'cancel' && !(s && s.looks)) {
          /* a check waiting for Run gets its Not now; one already running is stopped. AdeeboMeter says what happened */
          const c = await bridge.call('notnow', {}); lastOffer = null;
          if (c && c.ok && c.data && typeof c.data.say === 'string' && c.data.say) say = c.data.say;
        } else { lastFlow = flowIn(chips) || (d.keep ? lastFlow : null); lastOffer = d.offer || (d.keep ? lastOffer : null); if (typeof d.ctx === 'string') ctx = d.ctx; }
        const out = { kind: 'say', text: say };
        infos.set(out, { by: 'app', here: Array.isArray(d.did) && /^(?:cancel|undo|need:|page:|about:)/.test(d.did[0] || ''), mind: asked ? 'set aside' : 'not asked', offer: d.offer || null, chips, go: !!(d.go && d.offer), ms: performance.now() - t0 });
        if (s && Array.isArray(s.why)) s.why.push('Answered by AdeeboMeter from its own readings, checks, pages and settings on this PC.');
        return out;
      }
      if (typeof d.problem === 'string') problem = d.problem;
      if (typeof d.maybe === 'string') near = d.maybe;
    }
    if (!reply) reply = await ask();
    let out = ownWords(reply), aside = false;
    if (s) ownWhy(s.why);
    if (problem && !measured && out.kind !== 'plan' && out.kind !== 'tools') {
      /* AdeeboMeter knows this problem, MindBot only had words for it: the live numbers answer */
      const m = await host.measure(text, { kind: problem, sure: true });
      if (m) { out = { kind: 'say', ...(m.lead ? { lead: m.lead } : {}), text: m.lines.join('\n') }; aside = true; }
    }
    ctx = measured && lastProblem ? JSON.stringify({ did: 'problem:' + lastProblem, q: String(text || '').slice(0, 200) }) : '';
    /* by: 'measure' when MindBot asked AdeeboMeter for the numbers (its measure hook), else MindBot alone */
    const info = { by: measured ? 'measure' : 'mindbot', mind: aside ? 'set aside' : measured ? 'read it' : 'answered', offer: reply.offer || (measured && measured.offer) || null, chips: measured && measured.next ? [measured.next] : [] };
    /* a complaint MindBot only wrote down ("Got it: ...") or took for a question about a kept fact: what AdeeboMeter could do about it is said under it */
    const kept = near && !measured && out.kind !== 'none' && /^(?:Got it\b|You haven't told me|Okay\. If you want me to keep)/.test(out.text || '');
    if (kept) { info.mixed = true; out = { ...out, text: out.text + `\nOr did you mean "${near}"? Say yes, or ask it that way.` }; maybe = near; }
    if (out.kind === 'none') {
      if (!(out.text || '').trim()) out = { ...out, text: NOT_UNDERSTOOD };
      if (near && out.text !== ONLY_ENGLISH) { info.mixed = true; out = { ...out, text: out.text + `\nDid you mean "${near}"? Say yes, or ask it that way.` }; maybe = near; }
    }
    if (aside) info.by = 'app';
    info.ms = performance.now() - t0;
    lastOffer = info.offer || null; lastFlow = flowIn(info.chips);
    infos.set(out, info);
    return out;
  }
  /* every call of MindBot's that takes something away (forget, forgetSource, purge, retract, undo, change ...) empties this page's own
     few words too: before it, so nothing answers from them meanwhile, and after it */
  const wrapped = new Proxy(bot, { get: (b, k) => (k === 'respond' ? respond : typeof b[k] !== 'function' ? b[k]
    : /^(?:forget|purge|retract|undo|change)/.test(String(k)) ? async (...a) => { if (k === 'change' && !takesAway(a[0])) return b[k](...a); const all = k === 'forget' || k === 'purge'; letGo(all); try { return await b[k](...a); } finally { letGo(all); } } : b[k].bind(b)) });
  return { bot: wrapped, info: r => infos.get(r) || null };
}

/* what a model may word: an answer that only says something. Not one that did or offers to do a thing now, was told or recalled, or is exact */
const KEPT_HERE = ['Read as something you told me', 'From what you told me'];
const mayGo = (r, info, why) => !!r && !info.here && !info.go && info.by !== 'adapter' && !r.undo && ['say', 'none', 'answer', 'steps'].includes(r.kind)
  && !(info.by === 'mindbot' && (why || []).some(w => KEPT_HERE.some(x => String(w).includes(x))));

/** What MindBot says of its own reading when a sentence is about the person, the talk or the world (its "How I got this"
 *  lines; tools/ask/build.mjs stops when a new pin no longer has them). It kept or recalled something, talked, or found
 *  the answer in what it knows. Anything else ("I don't know that yet") is not its. */
export const ITS_OWN = ['Read as something you told me', 'Read as small talk', 'From what you told me'];
export const isItsOwn = (r, why) => !!r && r.kind !== 'none' && (!!r.undo || (r.kind === 'answer' && (r.cites || []).length > 0) || (why || []).some(w => ITS_OWN.some(x => String(w).includes(x))));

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
