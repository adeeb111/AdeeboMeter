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
const words = s => (s || '').toLowerCase().replace(/\bwi-fi\b/g, 'wifi').replace(/[^a-z0-9+.\- ]+/g, ' ').split(/\s+/).filter(w => w && !LITTLE.has(w));

/** The app's map for MindBot (Host.appMap), from AdeeboMeter's own registry: its pages (with what each shows, how and
 *  where, from knowledge/ask-app.txt), what it says of itself (how-tos, settings, levels, what it doesn't do), its
 *  checkups, its checks and the named calls an assistant may make. Nothing here is written by hand. */
export function appMapOf(reg) {
  const out = [];
  const opt = (x, k) => (x[k] ? { [k]: x[k] } : {});
  for (const p of reg.pages || []) out.push({ name: p.names[0], aka: p.names.slice(1).filter(n => n !== p.names[0]), words: p.words || [], what: p.what || '', ...opt(p, 'how'), ...opt(p, 'where'), ...opt(p, 'reads'), open: p.open || p.id, kind: 'page' });
  for (const t of reg.topics || []) if (t.names && t.names.length) out.push({ name: t.names[0], aka: t.names.slice(1), words: t.words || [], what: t.what || '', ...opt(t, 'how'), ...opt(t, 'where'), ...opt(t, 'open'), ...opt(t, 'reads'), kind: 'topic', topic: t.id });
  for (const c of reg.checkups || []) out.push({ name: c.title, aka: [c.id.replace(/-/g, ' ') + ' checkup'], words: ['checkup'], what: c.what || '', kind: 'checkup', checkup: c.id, ask: c.ask || '' });
  /* a call by the name a person sees (its title, "Watch a destination"), with what it does in a person's words: the
     registry leaves out what was written for an AI agent (pilot 2: "ACTS: ... Input: target" was said) */
  for (const t of reg.calls || []) {
    const name = t.name.replace(/_/g, ' '), short = name.replace(/\b(\w+) is\b/, "$1's");   /* "where is the break" is said "where's the break" */
    const title = t.title || name;
    out.push({ name: title, aka: [...new Set([name, t.name, short].filter(n => n !== title))], words: [], what: t.what, ...(t.how ? { how: t.how } : {}), kind: 'call', call: t.name, level: t.level });
  }
  for (const c of reg.checks || []) out.push({ name: c.title, aka: [c.id], words: [], what: c.what || '', kind: 'check', check: c.id, inputs: c.inputs || [] });
  return out;
}

/* a site, server or address in the question ("github.com", "10.0.0.5:3389"): what a check is run on. Never a program's
   file name ("svchost.exe") */
const FILE_EXT = /\.(?:exe|dll|sys|txt|pdf|docx?|xlsx?|json|log|ini|zip|png|jpe?g|mp4|msi|bat|cmd|ps1|js|cs)$/i;
export function targetOf(text) {
  const m = (text || '').match(/\b(?:https?:\/\/)?(?:(?:\d{1,3}\.){3}\d{1,3}(?::\d{1,5})?|(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,24}(?::\d{1,5})?)\b/gi) || [];
  for (const x of m) { const t = x.replace(/^https?:\/\//i, '').toLowerCase(); if (!FILE_EXT.test(t.replace(/:\d+$/, ''))) return t; }
  return '';
}
/** An offer's call with what it is run on: "name|{json}" ("run_check:<id>" for a Toolbox check, its inputs in order). */
export const callOf = (name, args) => name + (args && Object.keys(args).length ? '|' + JSON.stringify(args) : '');
export function parseCall(c) {
  const i = c.indexOf('|'), head = i < 0 ? c : c.slice(0, i);
  let args = {}; if (i >= 0) { try { args = JSON.parse(c.slice(i + 1)) || {}; } catch { args = {}; } }
  if (head.startsWith('run_check:')) return ['run_check', { id: head.slice(10), inputs: Array.isArray(args.inputs) ? args.inputs.map(String) : [] }];
  return [head, args];
}
/** What a call returned, in a few short lines. */
export function summary(text) {
  let o = null; try { o = JSON.parse(text); } catch { o = null; }
  if (!o || typeof o !== 'object') return String(text).split('\n').filter(Boolean).slice(0, 12).join('\n');
  if (Array.isArray(o)) o = { items: o };
  /* any reading AdeeboMeter answers in JSON, said in lines: its verdict or note first, then its rows by their own fields */
  const size = n => n >= 1e9 ? `${(n / 1e9).toFixed(1)} GB` : n >= 1e6 ? `${Math.round(n / 1e6)} MB` : n >= 1e3 ? `${Math.round(n / 1e3)} KB` : `${n} bytes`;
  const val = (k, v) => /_bytes$/.test(k) && typeof v === 'number' ? size(v) : /_ms$/.test(k) && typeof v === 'number' ? `${v} ms` : /_pct$/.test(k) && typeof v === 'number' ? `${v}%` : v;
  const out = [];
  for (const k of ['verdict', 'headline', 'title', 'summary', 'done', 'note']) if (typeof o[k] === 'string' && o[k]) out.push(o[k]);
  if (typeof o.events_total === 'number') out.push(`${o.events_total} event${o.events_total === 1 ? '' : 's'}${typeof o.hours === 'number' ? ` in the last ${o.hours} hours` : ''}`);
  for (const s of o.steps || []) if (s && s.step) out.push(`${s.step}: ${s.seen || ''}`.trim());
  const list = o.rows || o.items || o.apps || o.days || o.watched || o.parts || o.events || o.incidents || [];
  for (const r of (Array.isArray(list) ? list : []).slice(0, 8)) {
    if (r == null) continue;
    if (typeof r !== 'object') { out.push(String(r)); continue; }
    const n = r.name || r.app || r.target || r.day || r.when || r.time || r.kind;
    const rest = Object.entries(r).filter(([k, v]) => v !== n && v !== '' && v != null && typeof v !== 'object' && !/^(level|id|evidence)$/.test(k)).slice(0, 4).map(([k, v]) => /^(what|value|state|text)$/.test(k) ? String(val(k, v)) : `${k.replace(/_/g, ' ')} ${val(k, v)}`);
    out.push(n ? `${n}: ${rest.join(', ')}` : rest.join(', '));
  }
  return (out.length ? out : [String(text).slice(0, 400)]).join('\n');
}

/** The best entries of the registry for some words, by how many of their words match. */
function bestOf(list, text, wordsOf, most) {
  const q = new Set(words(text)); if (!q.size) return [];
  return list.map(x => { const w = wordsOf(x); let n = 0; for (const t of w) if (q.has(t)) n++; return { x, n: n / Math.sqrt(Math.max(1, w.length)) }; })
    .filter(s => s.n > 0).sort((a, b) => b.n - a.n).slice(0, most).map(s => s.x);
}

/** AdeeboMeter's checks that fit some words, as offers (call "run_check:<id>"): the Ask screen's proposeAction. */
export function checksFor(reg, text, most) {
  const target = targetOf(text);
  return bestOf(reg.checks || [], text, x => words(x.title + ' ' + x.id), most).map(x => checkOffer(x, target));
}
/* a Toolbox check as an offer, its first input filled with the site or address the question named; it only sends test
   traffic, so it runs on a press (AdeeboMeter asks first after two in an hour) */
function checkOffer(c, target) {
  const fill = target && (c.inputs || []).length;
  return { call: callOf('run_check:' + c.id, fill ? { inputs: [target] } : {}), label: c.title + (fill ? ' ' + target : ''), reads: true };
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
  const PLEASE = /^(?:please |can you |could you |pls |would you |i want to |i'd like to |let'?s )+/;
  const lower = text => text.toLowerCase().trim().replace(PLEASE, '');
  const persona = text => {
    const t = text.toLowerCase();
    if (!/\b(talk|speak|be|mode|persona|voice|switch|change|set|use)\b/.test(t)) return null;
    for (const p of reg.personas || []) if (t.includes(p.name.toLowerCase()) || new RegExp(`\\b${p.id}\\b`).test(t)) return { step: 'persona', id: p.id, label: 'Talk as ' + p.name };
    for (const m of reg.moods || []) if (new RegExp(`\\b${m.id}\\b`).test(t) || t.includes(m.name.toLowerCase())) return { step: 'mood', id: m.id, label: 'Mood: ' + m.name };
    return null;
  };
  const pageTitle = id => { if (id === 'settings') return 'Settings'; const p = (reg.pages || []).find(x => x.id === id); return p ? p.names[0] : id; };
  /* the entry a question names: a name said whole wins ("where's the break"); else the best match among entries that can
     say what they do. `only` keeps some kinds (pages to open) */
  /* how rare each word is among the app's entries: a word many entries share ("network", "pc", "check") says little
     about which one is meant (capabilities batch: "why can't I open my bank website" was Open AdeeboMeter) */
  const GENERIC = new Set('adeebometer app please tell about want need there any way thing something much many right now today one also again get got there here you your mine ms mb gb kb percent'.split(' '));
  const stem = w => w.length > 4 ? w.replace(/(?:ing|ed|es|s)$/, '') : w;
  /* (numbers and units, "80 ms", "3%", name no entry: they are the person's reading, not what it is about) */
  const terms = t => words(t).filter(w => !GENERIC.has(w) && !/\d/.test(w)).map(stem);
  /* the map, made again only when the registry grows (its checks arrive after the window is up) */
  let mapKept = null, mapSize = -1, idfKept = null;
  const mapNow = () => {
    const n = ['pages', 'topics', 'checkups', 'calls', 'checks'].reduce((t, k) => t + (reg[k] || []).length, 0);
    if (!mapKept || n !== mapSize) { mapKept = appMapOf(reg).filter(f => f.what); mapSize = n; idfKept = null; }
    return mapKept;
  };
  const idfOf = map => {
    if (idfKept && idfKept.map === map) return idfKept;
    const df = new Map(), sets = new Map();
    for (const f of map) { const w = new Set(terms([f.name, ...(f.aka || []), ...(f.words || []), f.what].join(' '))); sets.set(f, w); for (const x of w) df.set(x, (df.get(x) || 0) + 1); }
    idfKept = { map, df, sets, idf: w => Math.log(1 + map.length / (df.get(w) || 0.5)) };
    return idfKept;
  };
  /* the entry a question names: a name said whole wins ("where's the break"); else the entry whose words cover most of
     the question's weight, and only when they cover most of it. `only` keeps some kinds (pages to open) */
  const findEntry = (q, only, first) => {
    const every = mapNow(), I = idfOf(every), map = every.filter(f => !only || only(f));
    const low = ' ' + q.toLowerCase().replace(/[?!.,]/g, ' ').replace(/\s+/g, ' ') + ' ';
    /* (a name of two words or more counts when all its words are said, in any order and with others between: "pin a
       destination" is pin destination; a name of one word only when few entries share it) */
    const said = new Set(terms(q)), all = n => { const w = terms(n.replace(/_/g, ' ')); return w.length >= 2 && w.every(x => said.has(x)); };
    const whole = n => {
      if (!n || n.length <= 3) return false;
      const raw = n.toLowerCase().replace(/[?!.,_]/g, ' ').replace(/\s+/g, ' ').trim(), w = terms(n.replace(/_/g, ' '));
      if (!w.length) return false;
      /* (a name of two words or more said as it is, "My storage", counts whatever words it shares) */
      if (raw.includes(' ') && low.includes(' ' + raw + ' ')) return true;
      if (w.length === 1 && (I.df.get(w[0]) || 0) > 3) return false;
      return low.includes(' ' + raw + ' ') || all(n);
    };
    /* among the names said, the entry whose names cover most of the question's words wins (pilot 2: "how do I pin a
       destination to watch" is Watch a destination, not Check a destination); then what the app says of itself before
       a page, a call, a checkup or a check of the same name */
    const cover = f => { const w = new Set([f.name, ...(f.aka || [])].flatMap(n => terms(n.replace(/_/g, ' ')))); let n = 0; for (const x of said) if (w.has(x)) n += I.idf(x); return n; };
    const rank = first === 'page' ? { page: 0, topic: 1, call: 2, checkup: 3, check: 4 } : { topic: 0, page: 1, call: 2, checkup: 3, check: 4 };
    const named = map.filter(f => [f.name, ...(f.aka || [])].some(whole)).sort((a, b) => cover(b) - cover(a) || rank[a.kind] - rank[b.kind] || b.name.length - a.name.length)[0];
    if (named) return named;
    const need = [...said].reduce((t, w) => t + I.idf(w), 0); if (!need) return null;
    let best = null, bestS = 0;
    for (const f of map) {
      const w = I.sets.get(f); let got = 0; for (const x of said) if (w.has(x)) got += I.idf(x);
      const sc = got / need; if (sc > bestS || sc === bestS && best && rank[f.kind] < rank[best.kind]) { best = f; bestS = sc; }
    }
    return bestS >= 0.6 ? best : null;
  };
  /* "what is jitter", "what is svchost": AdeeboMeter's glossary, its notes on Windows' programs and its Learn topics */
  const knowKept = new Map();
  const know = async q => {
    if (!/\b(what|whats|meaning|mean|means|define|explain|tell me about|stand for|is\b.*\b(good|bad|normal|ok|okay|safe|high|low))\b/i.test(q)) return null;
    if (knowKept.has(q)) return knowKept.get(q);
    const d = await bridge.call('know', { text: q }).catch(() => null);
    const k = d && d.ok && d.data && d.data.found && Array.isArray(d.data.lines) ? d.data : null;
    if (knowKept.size > 50) knowKept.clear(); knowKept.set(q, k);
    return k;
  };
  /* "ping google.com", "is github.com down", "watch my bank's site example.com", "open my storage", "run the slow pc
     checkup": one step of the app's, with what the question named, planned and run only after the person's press */
  const run = text => {
    const t = lower(text);
    if (!/^(run|start|do|check|test|measure|scan|ping|trace|traceroute|tracert|dig|lookup|nslookup|resolve|make|create|generate)\b/.test(t)) return null;
    const target = targetOf(text);
    if (/\bcheck-?ups?\b/.test(t)) {
      const c = bestOf(reg.checkups || [], text, x => words(x.title + ' ' + x.id.replace(/-/g, ' ')), 1)[0];
      if (c) return { step: 'call', id: 'run_checkup', args: { id: c.id, ...(target ? { input: target } : {}) }, label: 'Checkup: ' + c.title, level: 2 };
    }
    /* ("check github.com": nothing but the doing word and the site, so the site end to end) */
    const rest = words(text.toLowerCase().replace(target, ' ')).filter(w => !/^(run|start|do|check|test|measure|scan|please|now|again)$/.test(w));
    if (!rest.length) return target ? { step: 'call', id: 'check_destination', args: { target }, label: 'Check ' + target, level: 2 } : null;
    const c = bestOf(reg.checks || [], text.toLowerCase().replace(target, ' '), x => words(x.title + ' ' + x.id + ' ' + (x.what || '')), 1)[0];
    if (c) return { step: 'check', id: c.id, inputs: target && (c.inputs || []).length ? [target] : [], label: c.title + (target && (c.inputs || []).length ? ' ' + target : ''), level: 2 };
    return target ? { step: 'call', id: 'check_destination', args: { target }, label: 'Check ' + target, level: 2 } : null;
  };
  const reach = text => {
    const target = targetOf(text); if (!target) return null;
    const t = lower(text);
    if (/^(stop watching|stop monitoring|unpin|unwatch|un-pin)\b/.test(t)) return { step: 'call', id: 'unpin_destination', args: { target }, label: 'Stop watching ' + target, level: 3 };
    if (/^(watch|pin|monitor|keep an eye on|keep watching)\b/.test(t)) return { step: 'call', id: 'pin_destination', args: { target }, label: 'Watch ' + target, level: 3 };
    if (/\b(down|up|reachable|reach|open|load|loading|work|working|slow|blocked|online)\b/.test(t) && /^(is|are|can|why|check|test|does|will)\b|can'?t|cannot|won'?t|doesn'?t/.test(t)) return { step: 'call', id: 'check_destination', args: { target }, label: 'Check ' + target, level: 2 };
    return null;
  };
  const open = text => {
    const t = lower(text), m = /^(open|show me|show|go to|take me to|bring up|navigate to|switch to)\s+(?:the\s+)?(.+)$/.exec(t);
    if (!m) return null;
    const rest = m[2].replace(/\s+(page|tab|screen|window)\s*$/, '').replace(/[?!.]+$/, '');
    if (/^settings?$/.test(rest)) return { step: 'call', id: 'open_page', args: { page: 'settings' }, label: 'Open Settings', level: 1 };
    const hit = findEntry(rest, f => !!f.open, 'page');
    return hit ? { step: 'call', id: 'open_page', args: { page: hit.open }, label: 'Open ' + pageTitle(hit.open), level: 1 } : null;
  };
  /* "flush my dns", "clean temp files": one of the app's calls that acts, asked for by its name's own doing word; a plan
     of that one step, which runs only after the person's yes (and AdeeboMeter's own strip) */
  const act = text => {
    const t = lower(text);
    for (const c of reg.calls || []) {
      if (!(c.level >= 3)) continue;
      const title = words(c.title || ''), said = words(t);
      if (!title.length || said[0] !== title[0]) continue;
      if (title.slice(1).every(w => said.includes(w)) || words(c.name.replace(/_/g, ' ')).slice(1).every(w => said.includes(w))) return { step: 'call', id: c.name, label: c.title || c.name, level: 3 };
    }
    return null;
  };
  const read = async text => {
    /* (a checkup asked for by name comes first: "run the site checkup for example.com" is that checkup, with the site) */
    const s = persona(text) || (/\bcheck-?ups?\b/i.test(text) ? run(text) : null) || reach(text) || act(text) || open(text) || run(text);
    return { steps: s ? [s] : [], heard: [], fixed: [], questions: [], notes: [], name: s ? s.label : '', followUp: false };
  };
  /* the answer to a question about the app, from what it says of itself, with what can be done about it now */
  const answerOf = async (hit, q) => {
    const t = q.toLowerCase(), how = /^\W*(how|can i|where|is there a way)\b/.test(t), where = /\b(where|find|which menu|which setting)\b/.test(t);
    const explain = /^\W*(what|whats|what's|explain|tell me about|define)\b.*\b(is|are|does|do|mean|means|for)\b|\bwhat does .* (do|show|mean)\b/.test(t);
    const target = targetOf(q), offers = [];
    let text = hit.name + ': ' + (how && hit.how ? hit.how : hit.what);
    if ((where || hit.topic && /^set\./.test(hit.topic)) && hit.where && !text.includes(hit.where)) text += ` (${hit.where})`;
    if (hit.open) offers.push({ call: callOf('open_page', { page: hit.open }), label: 'Open ' + pageTitle(hit.open), opens: true });
    if (hit.kind === 'checkup') offers.unshift({ call: callOf('run_checkup', { id: hit.checkup, ...(target ? { input: target } : {}) }), label: 'Run the checkup: ' + hit.name, reads: true });
    if (hit.kind === 'check') { offers.unshift(checkOffer({ id: hit.check, title: hit.name, inputs: hit.inputs }, target)); offers.push({ call: callOf('open_page', { page: 'toolbox', tool: hit.check }), label: 'Open it in the Toolbox', opens: true }); }
    /* what reads it now ("what's pinned", "how was my week"): read and said, with the page to open */
    if (hit.reads && !explain) {
      const r = await bridge.call('run', { call: hit.reads, args: {} }).catch(() => null);
      if (r && r.ok && r.data) return { text: [hit.name + ':', r.data.done || summary(r.data.text != null ? r.data.text : JSON.stringify(r.data))].join('\n'), cites: [], plain: true, ...(offers.length ? { offers: offers.slice(0, 2) } : {}) };
    }
    if (hit.kind === 'call') {
      const args = target ? { target } : {};
      /* a call that only reads ("what's pinned", "how much data did I use"): read now and said, unless what it does was asked */
      if (hit.level <= 1 && !explain && hit.call !== 'list_checks' && hit.call !== 'open_page') {
        const r = await bridge.call('run', { call: hit.call, args }).catch(() => null);
        if (r && r.ok && r.data) return { text: [hit.name + ':', r.data.done || summary(r.data.text != null ? r.data.text : JSON.stringify(r.data))].join('\n'), cites: [], plain: true };
      }
      offers.unshift({ call: callOf(hit.call, args), label: hit.name + (target ? ' ' + target : ''), ...(hit.level < 3 ? { reads: true } : {}) });
    }
    return { text, cites: [], plain: true, ...(offers.length ? { offers: offers.slice(0, 2) } : {}) };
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
    /* MindBot puts a feature's current name for the other names a person uses: only the app's own names go to it (a
       page's short name, a call's name), never the words people use for what it says of itself ("router", "chrome"),
       which many entries share and which Ask matches itself */
    appMap: () => mapNow().filter(f => f.kind === 'page' || f.kind === 'call').map(f => ({ name: f.name, aka: f.aka || [], what: f.what })),
    /* whether a question is about the app: one of its entries is named, or its glossary knows the word */
    aboutApp: async q => !!findEntry(q) || !!(await know(q)),
    /* a question about the app: answered from the registry's own words, then from its glossary */
    askApp: async q => {
      /* "is example.com down?", "why can't I reach example.org": the site the question names, checked end to end on a press */
      const r0 = targetOf(q) ? reach(q) : null;
      if (r0 && r0.id === 'check_destination') return { text: `I can check ${r0.args.target} end to end now: its name, route, connection, lock and answer.`, cites: [], plain: true, offers: [{ call: callOf('check_destination', r0.args), label: r0.label, reads: true }] };
      /* "what is jitter", "what does MTU mean": the glossary's word, said whole, before an entry that only shares words with
         the question; a page, setting or how-to named whole still wins ("what is PC Care") */
      const hit = findEntry(q), k = await know(q);
      const said = hit && [hit.name, ...(hit.aka || [])].some(n => n && (' ' + q.toLowerCase() + ' ').includes(' ' + n.toLowerCase() + ' '));
      if (k && !said) return { text: k.lines.join('\n'), cites: [], plain: true };
      if (hit && hit.what) return answerOf(hit, q);
      return k ? { text: k.lines.join('\n'), cites: [], plain: true } : null;
    },
    understand: read,
    /* what a whole shell line needs, as AdeeboMeter's shell classes it (MindBot asks before it plans a step) */
    needsOf: async command => { const r = await bridge.call('shell_needs', { command }).catch(() => null); return r && r.ok && (r.data === 'look' || r.data === 'traffic') ? r.data : 'act'; },
    /* the words that ask AdeeboMeter to do something: the common ones, and the doing word of each call that acts ("flush",
       "watch", "stop"); without "flush" here, "flush my dns" was read as a question and measured (pilot 2) */
    doingWords: [...new Set(['run', 'start', 'test', 'check', 'measure', 'scan', 'ping', 'trace', 'traceroute', 'switch', 'talk', 'speak', 'set', 'change', 'use', 'open', 'show', 'take', 'go', 'bring', 'pin', 'unpin', 'watch',
      ...(reg.calls || []).filter(c => c.level >= 3).flatMap(c => [words(c.title || '')[0], c.name.split('_')[0]]).filter(Boolean)])],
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
