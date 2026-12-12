/* AdeeboAsk pilot in Node: the same adapter (ask/adeeboask.js) and the same pinned MindBot package (ask/mindbot) the
   window loads, with AdeeboMeter's registry from tools/ask_registry.py and no bridge (MindBot alone).
   Usage: node tools/ask_pilot.mjs /tmp/ask-registry.json [questions file] > out.json */
import { readFileSync } from 'node:fs';
import { performance } from 'node:perf_hooks';
const here = new URL('../ask/', import.meta.url);
const mindbot = await import(new URL('mindbot/index.js', here));
const { startAsk } = await import(new URL('adeeboask.js', here));
const registry = JSON.parse(readFileSync(process.argv[2], 'utf8'));
const qs = readFileSync(process.argv[3] || new URL('questions.txt', here), 'utf8').split('\n').map(l => l.trim()).filter(l => l && !l.startsWith('#')).map(l => l.split('|'));
const calls = [];
const bridge = { call: async (name, args) => { calls.push(name); return { ok: false }; } };
const t0 = performance.now();
const { sqliteStorage } = await import(new URL('mindbot/node.js', here));
const store = sqliteStorage('/tmp/ask-pilot-' + process.pid + '.db');
const ask = await startAsk({ mindbot, registry, bridge, temp: false, store });
const ready = performance.now() - t0;
const out = [];
for (const [kind, q] of qs) {
  const r = await ask.turn(q);
  out.push({ kind, q, replyKind: r.raw ? r.raw.kind : r.kind, ms: Math.round(r.ms), lines: r.lines });
}
const extra = [];
for (const q of ['hi', 'what can you do', 'what does where\'s the break do', 'run a speed test', 'talk like a pirate', 'switch to roast mood', 'mi internet esta lento', 'আমার ইন্টারনেট ধীর', 'asdkjh qwe']) {
  const r = await ask.turn(q); extra.push({ q, replyKind: r.raw ? r.raw.kind : r.kind, ms: Math.round(r.ms), lines: r.lines });
}
console.log(JSON.stringify({ ready: Math.round(ready), calls, out, extra, heapMB: +(process.memoryUsage().heapUsed / 1048576).toFixed(1), rssMB: +(process.memoryUsage().rss / 1048576).toFixed(1) }, null, 1));
