/* Ask's adapter (ask/adeeboask.js) with the pinned MindBot: nothing forgotten is kept beside MindBot, every answer says who
   gave it, and what Journey is given matches it. In memory only; no window, no AdeeboMeter.
     node tools/ask/test.mjs            MINDBOT as pinned in ask/mindbot
     MINDBOT=<a package's index.js> node tools/ask/test.mjs     another one, before it is pinned */
import { recorderFor } from './test-recorder.mjs';
import { pathToFileURL } from 'node:url';
import { askBot } from '../../ask/adeeboask.js';

const mindbot = await import(process.env.MINDBOT ? pathToFileURL(process.env.MINDBOT).href : '../../ask/mindbot/index.js');

const kept = new Map(), store = { getItem: k => kept.get(k) ?? null, setItem: (k, v) => void kept.set(k, String(v)), removeItem: k => void kept.delete(k), keys: () => [...kept.keys()] };
const seen = []; let dropped = 0;
const OFFER = {}, APP = { 'how much memory is free': 'The memory is 45% full now.' };
const bridge = {
  forgot: () => { dropped++; },
  call: async (name, a) => { if (name !== 'askapp') return { ok: false }; seen.push(a.said); return APP[a.text] ? { ok: true, data: { text: APP[a.text], did: ['data'], covers: [a.text], ...(OFFER[a.text] ? { did: ['check:speedtest'], offer: OFFER[a.text], go: true } : {}) } } : { ok: false }; },
};
const registry = { pages: [], checks: [], calls: [], problems: [], about: 'Ask', help: 'Ask' };
const { bot, info } = askBot({ mindbot, registry, bridge, store });
const bad = []; const is = (what, ok, more = '') => { console.log((ok ? 'ok   ' : 'FAIL ') + what + (ok ? '' : ': ' + more)); if (!ok) bad.push(what); };
const ask = async (q, more = {}) => { const why = [], R = recorderFor(), t0 = performance.now(), r = await bot.respond(q, { docs: async () => [], attached: [], model: false, why, now: new Date(), record: R, ...more }); return { text: mindbot.replyText(r), why, by: info(r), rec: R.steps, ms: performance.now() - t0, r }; };
const red = s => /red/i.test(s || '');

await ask('my kayak is red');
let a = await ask('what colour is my kayak');
is('a told fact is answered', red(a.text), a.text);
is('... by MindBot, and it says so', a.by.by === 'mindbot' && a.why.at(-1) === 'Answered by: MindBot.', JSON.stringify([a.by, a.why.at(-1)]));
is('... and Journey gets the same words', red((a.rec.find(s => s.k === 'said') || {}).text), JSON.stringify(a.rec.map(s => s.k)));
a = await ask('how much memory is free');
is('AdeeboMeter\'s own answer says so', a.by.by === 'app' && /^Answered by: AdeeboMeter\. MindBot compared it/.test(a.why.at(-1)), a.why.at(-1));
is('... in Journey too', a.rec.some(s => s.k === 'judged') && (a.rec.find(s => s.k === 'said') || {}).text === a.text, JSON.stringify(a.rec));
await ask('is it raining');
is('"you said" gets AdeeboMeter\'s own answers only', /45%/.test(seen.at(-1)) && !red(seen.at(-1)), seen.at(-1));
const was = seen.at(-1); await ask('what colour is my kayak', { looks: true, chat: 'journey' }); await ask('thanks');
is('asked again from Journey, the chat\'s own thread stays', seen.at(-1) === was, seen.at(-1));
await bot.forget(); a = await ask('what colour is my kayak');
is('after forget() nothing of it is left: the answer', !red(a.text), a.text);
is('... and what the app is given', seen.at(-1) === '', seen.at(-1)); is('... and the copy made before an update is dropped', dropped > 0);
await ask('my kayak is red'); await ask('how much memory is free'); const before = dropped; await ask('forget my kayak'); a = await ask('what colour is my kayak');
is('the same when it is typed', !red(a.text) && seen.at(-1) === '' && dropped > before, JSON.stringify([a.text, seen.at(-1), dropped - before]));
const n = dropped; await ask('how do i remove an app'); is('"remove an app" forgets nothing', dropped === n);
/* only what MindBot really forgot lets this page's own words go: no word of a message decides it */
await ask('how much memory is free'); for (const q of ['how do i forget a wifi network', 'why does windows forget my printer', "don't forget to check my dns", 'i forgot my wi-fi password', 'i forget what my plan costs', 'how do i delete my history', 'can i undo a windows update']) { await ask(q); is(`"${q}" forgets nothing`, dropped === n && /45%/.test(seen.at(-1)), JSON.stringify([dropped - n, seen.at(-1)])); }
/* forgotten while Journey asks once more: what the chat was on does not come back with it */
await ask('my kayak is red'); await ask('how much memory is free'); { const look = ask('how much memory is free', { looks: true, chat: 'journey' }); await bot.forget(); await look; await ask('hello'); is('a replay brings back nothing that was forgotten meanwhile', !seen.at(-1), seen.at(-1)); }
await ask('my kayak is red'); await ask('how much memory is free'); { const look = ask('how much memory is free', { looks: true, chat: 'journey' }); await ask('forget my kayak'); await look; a = await ask('what colour is my kayak'); is('... and the same when it was typed', !red(a.text) && !seen.at(-1), JSON.stringify([a.text, seen.at(-1)])); }
await ask('my kayak is red'); await ask('how much memory is free'); const last = dropped; await ask('please get my kayak out of your memory'); a = await ask('what colour is my kayak'); is('a real forget, in other words, leaves no copy', red(a.text) || dropped > last && seen.at(-1) === '', JSON.stringify([a.text, seen.at(-1), dropped - last]));
/* AdeeboMeter's part in every message (Host.hear): told is kept whatever it says, a correction goes back to the question, "don't" asks nothing of it, and an offer is no answer */
Object.assign(APP, { 'my laptop is called Fern': 'Your PC is fine.', 'how much memory is free today': 'The memory is 45% full now.', 'how much memory is used yesterday': 'It was 60% full.' });
a = await ask('my laptop is called Fern'); a = await ask('what is my laptop called'); is('a told name is kept, whatever AdeeboMeter says of it', /Fern/.test(a.text), a.text);
const offer = { call: 'run_check', label: 'Run Speed test', args: { id: 'speedtest' } }; APP['run a speed test'] = 'Speed test. It starts when you press Run.'; OFFER['run a speed test'] = offer;
a = await ask('run a speed test'); is('a check is offered, with its Run card', a.by.by === 'app' && a.by.offer === offer && /press Run/.test(a.text), a.text);
a = await ask('yes'); is('... and a yes brings it up, nothing run', a.by.by === 'adapter' && a.by.go === true && a.by.offer === offer, JSON.stringify(a.by));
a = await ask('do not run a speed test'); is('... and "do not" doesn\'t', !a.by.offer && !/press Run/.test(a.text), a.text);
/* forgotten while an answer is being made */
const slow = ask('how much memory is free'); await bot.forget(); await slow; await ask('hello'); is('an answer made during a forget is not kept', !seen.at(-1), seen.at(-1));
/* Journey is the package's own, number 2 or newer, and each step of an answer has its time and what it loaded */
const { execFileSync } = await import('node:child_process'), { fileURLToPath } = await import('node:url'), at = f => fileURLToPath(new URL('../../ask/' + f, import.meta.url));
let old = ''; try { execFileSync(process.execPath, [at('mindbot/check-journey.mjs'), '--journey', '2', '--page', at('app.js')], { stdio: 'pipe' }); } catch (e) { old = String(e.stderr || e.message); }
is('the newest Journey is in the package, and none is built into app.js', !old, old);
const { journeyOf } = await import('../../ask/mindbot/journey.js'), J = journeyOf({ bot: Promise.resolve(bot), docs: async () => [], key: 'test.journey', store }), r = await J.wrap(bot).respond('what is latency', { docs: async () => [], attached: [], model: false, why: [], now: new Date() });
await J.settled(); const rec = (await J.source.answers()).find(x => x.id === J.of(r)) || { steps: [] };
is('each place that was asked has its time', rec.ms > 0 && rec.steps.some(s => s.k === 'handed') && rec.steps.every(s => s.k !== 'handed' || s.ms >= 0), JSON.stringify(rec.steps.map(s => [s.k, s.ms])));
is('... and the answer has its memory, against the limit', !!rec.memory && rec.memory.limit > 0 && rec.memory.after > 0, JSON.stringify(rec.memory));
/* its checks: MindBot finds them by what the Toolbox says of them, and asks for one by its id */
{
  const used = [], checks = [{ id: 'kettle', title: 'Kettle time', called: 'how long until the water boils', what: 'Watts and litres give the minutes. Use it for: tea. Returns rows: minutes.', about: 'Hard water takes no longer.', inputs: [{ label: 'Litres', hint: 'l' }] }, { id: 'lamp', title: 'Lamp check', called: 'a bulb that flickers', what: 'Looks at each bulb.', about: '', inputs: [] }, { id: 'door', title: 'Door log', called: 'who came in', what: 'Lists each opening.', about: '', inputs: [] }];
  const hand = { forgot: () => {}, call: async (name, a) => { if (name !== 'askapp' || !a.use) return { ok: true, data: {} }; used.push(a.use); return { ok: true, data: a.use === 'kettle' ? { text: 'Boils in: 4 min', did: ['sum:kettle'], covers: ['Kettle time'] } : { text: 'Looks at each bulb.', did: ['check:' + a.use], covers: [], offer: { call: 'run_check', label: 'Run Lamp check', args: { id: a.use } } } }; } };
  const two = askBot({ mindbot, registry: { ...registry, checks }, bridge: hand, store: { getItem: () => null, setItem: () => {}, removeItem: () => {}, keys: () => [] } }), say = async q => { const r = await two.bot.respond(q, { docs: async () => [], attached: [], model: false, why: [], now: new Date() }); return { text: mindbot.replyText(r), by: two.info(r) }; };
  let b = await say('How long until the water boils?'); is('a sum it found by the Toolbox\'s words is the answer', /4 min/.test(b.text) && b.by.by === 'app', JSON.stringify(b));
  b = await say('Why does this bulb flicker?'); is('a check it found is offered, with its Run card', used.at(-1) === 'lamp' && !!b.by.offer, JSON.stringify([b, used]));
  const n = used.length; b = await say('Who painted the Mona Lisa?'); is('what is about something else asks for none', used.length === n, JSON.stringify(used));
}
console.log(bad.length ? bad.length + ' FAILED' : 'ALL PASSED'); process.exit(bad.length ? 1 : 0);
