/* Ask's adapter (ask/adeeboask.js) with the pinned MindBot: nothing forgotten is kept beside MindBot, every answer says who
   gave it, and what Journey is given matches it. In memory only; no window, no AdeeboMeter.
     node tools/ask/test.mjs            MINDBOT as pinned in ask/mindbot */
import { recorderFor } from './test-recorder.mjs';
import * as mindbot from '../../ask/mindbot/index.js';
import { askBot } from '../../ask/adeeboask.js';

const kept = new Map(), store = { getItem: k => kept.get(k) ?? null, setItem: (k, v) => void kept.set(k, String(v)), removeItem: k => void kept.delete(k), keys: () => [...kept.keys()] };
const seen = [], sent = []; let dropped = 0, says = { text: 'Model words.', who: 'Claude (claude-opus-5-6)', where: 'online, with your key' };
const APP = { 'how much memory is free': 'The memory is 45% full now.' };
const bridge = {
  forgot: () => { dropped++; },
  call: async (name, a) => { if (name === 'model') { sent.push(a); return { ok: true, data: says }; } if (name !== 'askapp') return { ok: false }; seen.push(a.said); return APP[a.text] ? { ok: true, data: { text: APP[a.text], did: ['data'] } } : { ok: false }; },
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
is('AdeeboMeter\'s own answer says so', a.by.by === 'app' && /^Answered by: AdeeboMeter\. MindBot was not asked/.test(a.why.at(-1)), a.why.at(-1));
is('... in Journey too', a.rec.some(s => s.k === 'judged' && /AdeeboMeter/.test(s.why)) && (a.rec.find(s => s.k === 'said') || {}).text === a.text, JSON.stringify(a.rec));
await ask('hello');
is('"you said" gets AdeeboMeter\'s own answers only', /45%/.test(seen.at(-1)) && !red(seen.at(-1)), seen.at(-1));
const was = seen.at(-1); await ask('what colour is my kayak', { looks: true, chat: 'journey' }); await ask('thanks');
is('asked again from Journey, the chat\'s own thread stays', seen.at(-1) === was, seen.at(-1));
await bot.forget(); a = await ask('what colour is my kayak');
is('after forget() nothing of it is left: the answer', !red(a.text), a.text);
is('... and what the app is given', seen.at(-1) === '', seen.at(-1)); is('... and the copy made before an update is dropped', dropped > 0);
await ask('my kayak is red'); await ask('how much memory is free'); const before = dropped; await ask('forget my kayak'); a = await ask('what colour is my kayak');
is('the same when it is typed', !red(a.text) && seen.at(-1) === '' && dropped > before, JSON.stringify([a.text, seen.at(-1), dropped - before]));
const n = dropped; await ask('how do i remove an app'); is('"remove an app" forgets nothing', dropped === n);
/* forgotten while an answer is being made */
const slow = ask('how much memory is free'); await bot.forget(); await slow; await ask('hello'); is('an answer made during a forget is not kept', !seen.at(-1), seen.at(-1));
/* a chosen model words the answers (Settings > Intelligence) */
is('MindBot chosen: nothing was given to a model', sent.length === 0, JSON.stringify(sent));
registry.brain = { id: 'claude', name: 'Claude' };
a = await ask('how much memory is free');
is('the model words AdeeboMeter\'s reading', a.text.startsWith('Model words.') && a.by.by === 'model' && /45%/.test(sent.at(-1).facts), JSON.stringify([a.text, a.by, sent.at(-1)]));
is('... and the answer says who gave it', /Answered by: Claude \(claude-opus-5-6\)\.$/.test(a.text) && /^Answered by: Claude .*readings went along/.test(a.why.at(-1)), JSON.stringify([a.text, a.why.at(-1)]));
is('... in Journey too', (a.rec.find(s => s.k === 'said') || {}).text === a.text && a.rec.some(s => s.k === 'judged' && /Claude/.test(s.why)), JSON.stringify(a.rec));
a = await ask('why is the sky blue'); is('a question with no reading goes without one', a.by.by === 'model' && sent.at(-1).facts === '', JSON.stringify([a.by, sent.at(-1)]));
await ask('hello'); is('the model\'s words are not given to AdeeboMeter as its own', /45%/.test(seen.at(-1)) && !/Model words/.test(seen.at(-1)), seen.at(-1));
let went = sent.length; await ask('my kayak is red'); a = await ask('what colour is my kayak');
is('what Ask was told is kept and recalled here, and never sent', red(a.text) && a.by.by === 'mindbot' && sent.length === went, JSON.stringify([a.text, a.by, sent.slice(went)]));
await ask('how much memory is free', { looks: true }); is('Journey looking again sends nothing', sent.length === went);
says = { why: 'it didn\'t accept your key' }; a = await ask('how much memory is free');
is('a model that can\'t: AdeeboMeter\'s own answer, and why', /45%/.test(a.text) && /Not from Claude: it didn't accept your key\.$/.test(a.text) && a.by.by === 'app', a.text);
console.log(bad.length ? bad.length + ' FAILED' : 'ALL PASSED'); process.exit(bad.length ? 1 : 0);
