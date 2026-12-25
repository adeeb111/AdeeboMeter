/* Which of MindBot's files a first question reads: asked of the package itself, so the list follows the pin.
     node tools/ask/ahead.mjs <ask folder>   prints a JSON list of paths under ask/
   build.mjs puts it into app.js; the page reads those files ahead while nobody is typing (tools/ask/main.ts). */
import { registerHooks } from 'node:module';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const ask = resolve(process.argv[2]), base = pathToFileURL(ask).href + '/', seen = new Set();
registerHooks({ load(url, context, next) { if (url.startsWith(base + 'mindbot/')) seen.add(url.slice(base.length)); return next(url, context); } });
const { askBot } = await import(pathToFileURL(join(ask, 'adeeboask.js')).href);
const mindbot = await import(pathToFileURL(join(ask, 'mindbot', 'index.js')).href);
seen.clear();   /* the page has these already */
const registry = { pages: [], checks: [], calls: [], problems: [{ id: 'slow', examples: ['my internet is slow'] }], about: 'Ask', help: 'Ask' };
const bridge = { call: async name => (name === 'diagnose' ? { ok: true, data: { sure: true, lines: ['Ping: 2 ms'] } } : { ok: false }) };
const { bot } = askBot({ mindbot, registry, bridge });
/* a problem, a meaning, a how-to, and one it can't answer: between them, the ways a first question goes */
for (const q of ['my internet is really slow today', 'what is latency', 'how do i fix my wifi', 'what is a zorblax']) await bot.respond(q, { why: [], now: new Date() });
console.log(JSON.stringify([...seen].sort()));
process.exit(0);
