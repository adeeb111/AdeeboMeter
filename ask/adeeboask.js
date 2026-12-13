/* Ask pilot: MindBot as the engine, AdeeboMeter as the hands.
   MindBot understands and plans. AdeeboMeter measures and runs checks, through a narrow bridge (named calls only).
   MindBot gets no shell, no files and no network of its own: it is made with model off, autoStudy off and no research
   engine, and the window it runs in blocks every request that isn't this folder.
   English only. Lines that are TEMP work around a MindBot bug logged in MINDBOT-BUGS.md; each says which. */

const LETTERS_NOT_LATIN = /[Ͱ-ϿЀ-ӿ֐-׿؀-ۿऀ-෿฀-๿ᄀ-ᇿ぀-ヿ㐀-鿿가-힯]/;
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
  for (const t of reg.calls || []) out.push({ name: t.name.replace(/_/g, ' '), aka: [t.name], words: [], what: t.what });
  return out;
}

/** The best entries of the registry for some words, by how many of their words match. */
function bestOf(list, text, wordsOf, most) {
  const q = new Set(words(text)); if (!q.size) return [];
  return list.map(x => { const w = wordsOf(x); let n = 0; for (const t of w) if (q.has(t)) n++; return { x, n: n / Math.sqrt(Math.max(1, w.length)) }; })
    .filter(s => s.n > 0).sort((a, b) => b.n - a.n).slice(0, most).map(s => s.x);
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
    about: reg.about,
    help: reg.help,
    keepConversation: false,
    appMap: () => appMapOf(reg),
    /* a question about the app: answered from the registry's own words */
    askApp: async q => {
      const hit = bestOf(appMapOf(reg), q, f => words([f.name, ...(f.aka || []), ...(f.words || []), f.what].join(' ')), 1)[0];
      return hit && hit.what ? { text: `${hit.name}: ${hit.what}`, cites: [], plain: true } : null;
    },
    understand: read,
    propose: async text => ({ ...(await read(text)), from: 'rules' }),
    labelOf: id => { const c = (reg.checks || []).find(x => x.id === id); return c ? c.title : id; },
    environment: async () => { const r = await bridge.call('environment', {}); return r && r.ok ? r.data : null; },
    busy: () => false
  };
}

/** MindBot for MindBot's own screens (Chat, Memory, Academy): the same bot, with respond() going through the routes
 *  below. Every other call (mind, change, curriculum, study, forget...) is MindBot's own, so Memory shows and undoes
 *  what MindBot really keeps. info(reply) says who answered, what MindBot said first, and the check to offer. */
export function askBot({ mindbot, registry, bridge, temp = true, store }) {
  const host = makeHost(registry, bridge);
  const bot = mindbot.createMindBot({ host, space: 'adeebometer', autoStudy: false, ...(store ? { store } : {}) });
  const knows = { docs: [], code: [], commands: [], packages: [] };
  const tools = q => bestOf(registry.checks || [], q, x => words(x.title + ' ' + x.id), 6).map(x => ({ id: x.id, label: x.title, about: x.group }));
  const infos = new WeakMap();
  async function respond(text, s) {
    const t0 = performance.now();
    if (LETTERS_NOT_LATIN.test(text || '')) { const r = { kind: 'say', text: ONLY_ENGLISH }; infos.set(r, { by: 'adapter', ms: performance.now() - t0 }); return r; }
    const reply = await bot.respond(text, { ...(s || {}), docs: async () => [], attached: [], model: false, app: async () => knows, tools });
    let out = reply, info = { by: 'mindbot' };
    /* TEMP (MINDBOT-BUGS B1, B2): as in startAsk below */
    const kept = reply.kind === 'say' && /^(Got it: |Okay\. If you want me to keep that)/.test(reply.text || '');
    if (temp && (reply.kind === 'none' || kept || !mindbot.replyText(reply).trim())) {
      const d = await bridge.call('diagnose', { text });
      if (d && d.ok && d.data && d.data.sure) {
        const [lead, ...rest] = d.data.lines;
        out = { kind: 'say', lead, text: rest.join('\n\n') };
        info = { by: 'temp', mindbot: [mindbot.replyText(reply)], offer: d.data.offer || null };
        if (s && Array.isArray(s.why)) s.why.push('MindBot had no answer of its own (' + reply.kind + '): AdeeboMeter read the question and its live numbers (TEMP, MINDBOT-BUGS B1/B2).');
      }
    }
    if (out.kind === 'none' && !(out.text || '').trim()) out = { ...out, text: NOT_UNDERSTOOD };
    info.ms = performance.now() - t0;
    infos.set(out, info);
    return out;
  }
  const wrapped = new Proxy(bot, { get: (b, k) => (k === 'respond' ? respond : typeof b[k] === 'function' ? b[k].bind(b) : b[k]) });
  return { bot: wrapped, info: r => infos.get(r) || null };
}

/** One conversation. mindbot: the imported package. Returns turn(text) -> { lines, kind, card?, ms, by }. */
export async function startAsk({ mindbot, registry, bridge, temp = true, store }) {
  const host = makeHost(registry, bridge);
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
    if (LETTERS_NOT_LATIN.test(text)) return { kind: 'english', lines: [ONLY_ENGLISH], ms: performance.now() - t0, by: 'adapter' };
    const reply = await bot.respond(text, src());
    const out = render(reply);
    out.raw = reply; out.by = 'mindbot';
    /* TEMP (MINDBOT-BUGS B1, B2): MindBot has no way to ask the host for a measurement, and it takes a problem said as a
       statement ("my wifi keeps dropping") as something to remember. Either way the question goes to AdeeboMeter's own
       reading (Ask.Understand) and its live numbers. B2's kept line can't be taken back (B3). */
    const kept = reply.kind === 'say' && /^(Got it: |Okay\. If you want me to keep that)/.test(reply.text || '');
    if (temp && (reply.kind === 'none' || kept || out.lines.join(' ').trim() === '')) {
      const d = await bridge.call('diagnose', { text });
      if (d && d.ok && d.data && d.data.sure) {
        out.mindbot = out.lines; out.lines = d.data.lines; out.card = d.data.offer || null; out.kind = 'diagnose'; out.by = 'temp';
      }
    }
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
