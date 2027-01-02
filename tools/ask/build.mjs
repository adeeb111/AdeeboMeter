/* Builds Ask's page from a MindBot checkout, and pins it.
     node tools/ask/build.mjs <MindBot checkout>          the whole thing, moving the pin to that commit, with MindBot's small package (mindbot)
     node tools/ask/build.mjs --plus <MindBot checkout>   the same with the package that has the 27 MB reading model (mindbot-plus)
     node tools/ask/build.mjs --check                     whether ask/mindbot matches the pin, and ask/app.js the sources it is built from
     node tools/ask/build.mjs --page <MindBot checkout>   app.js and mindbot.css only, from the pinned commit; package and pin stay
   Adeeb, 1 Jan 2027: "I think I will let it try both the sdks". --plus is the one switch: nothing else of AdeeboMeter differs. What the model needs follows
   the package: the page may compile WebAssembly only with it (ask/index.html), and V8's lite mode is off only with it (WebView2Host.LeanArgs).
   The checkout must be clean (what is built is exactly a commit). It writes, next to AdeeboMeter.exe's ask/ folder:
     ask/mindbot/     MindBot's package (its own `npm run build:lib`), unchanged
     ask/app.js       tools/ask/main.ts with MindBot's chat screens (site/chat-view, mind-view), bundled; Journey stays in the package
     ask/mindbot.css  MindBot's site/style.css with its screens' styles in place, as MindBot's own site build makes it
   Ask has no Academy and reads no files (Adeeb, 21 Dec 2026), and Journey in place of Memory (1 Jan 2027): those screens, and the lines that promise files are left out here; so is MindBot's name where the page speaks as Ask.
     ask/MINDBOT-PIN.txt  the commit, and a hash of ask/mindbot to check it by
   It uses the checkout's own esbuild (npm install there first). */
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { cpSync, existsSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join, relative, resolve, sep } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = fileURLToPath(new URL('.', import.meta.url));
const repo = resolve(here, '..', '..'), ask = join(repo, 'ask');

/* the tree hash: sha256 of the lines "<sha256 of the file>  ./<path>" sorted by path (code units), as Linux's
   `find . -type f | LC_ALL=C sort | xargs sha256sum | sha256sum` gives it; Git Bash's sha256sum writes " *./path", so
   check with --check, not the shell */
function treeOf() {
  const files = [];
  const walk = d => { for (const n of readdirSync(d)) { const p = join(d, n); if (statSync(p).isDirectory()) walk(p); else files.push(p); } };
  walk(join(ask, 'mindbot'));
  const rel = p => './' + relative(join(ask, 'mindbot'), p).split(sep).join('/');
  const list = files.map(rel).sort().map(r => createHash('sha256').update(readFileSync(join(ask, 'mindbot', r))).digest('hex') + '  ' + r + '\n').join('');
  return { tree: createHash('sha256').update(list).digest('hex').slice(0, 16), count: files.length };
}
/* what the page is built from in this repo, and the page itself: both stand in the first line of ask/app.js, so that an app.js older than its sources, merged by hand
   or edited is found (2 Jan 2027: it was older than ask/adeeboask.js, and nothing said so). The line ends of a checkout don't count */
const SOURCES = ['ask/adeeboask.js', 'tools/ask/main.ts', 'tools/ask/build.mjs', 'tools/ask/ahead.mjs'];
const hashOf = text => createHash('sha256').update(text.replace(/\r\n/g, '\n')).digest('hex').slice(0, 16);
const sourcesNow = () => hashOf(SOURCES.map(f => f + '\n' + readFileSync(join(repo, f), 'utf8')).join('\n'));
function pageMatches() {
  const [first, ...rest] = readFileSync(join(ask, 'app.js'), 'utf8').replace(/\r\n/g, '\n').split('\n'), said = /\bMindBot ([0-9a-f]{7}) .*\bsources ([0-9a-f]{16}), page ([0-9a-f]{16})/.exec(first) || [], pinned = (/^commit ([0-9a-f]{7})/m.exec(readFileSync(join(ask, 'MINDBOT-PIN.txt'), 'utf8')) || [])[1];
  return !said[2] ? 'it does not say what it was built from' : said[2] !== sourcesNow() ? 'it is older than its sources (' + SOURCES.join(', ') + ')' : said[3] !== hashOf(rest.join('\n')) ? 'it was edited or merged by hand' : said[1] !== pinned ? `it was built from MindBot ${said[1]}, and ${pinned} is pinned` : '';
}
if (process.argv[2] === '--check') {
  const want = (/^tree .*: ([0-9a-f]{16})$/m.exec(readFileSync(join(ask, 'MINDBOT-PIN.txt'), 'utf8')) || [])[1];
  const { tree, count } = treeOf();
  console.log(tree === want ? `ask/mindbot matches the pin (${count} files, ${tree})` : `ask/mindbot does NOT match the pin: ${tree}, pinned ${want}`);
  const old = pageMatches(); console.log(old ? `ask/app.js does NOT match: ${old}. Merge the sources, then run tools/ask/build.mjs again; never merge app.js` : 'ask/app.js matches its sources');
  process.exit(tree === want && !old ? 0 : 1);
}
const flags = process.argv.slice(2).filter(a => a.startsWith('--')), odd = flags.filter(f => f !== '--page' && f !== '--plus');
if (odd.length || flags.length > 1) throw new Error('One of --plus, --page or --check, or none: ' + flags.join(' '));
const pageOnly = flags[0] === '--page', plus = pageOnly ? existsSync(join(ask, 'mindbot', 'c', 'mindbot-model.bin')) : flags[0] === '--plus', pack = plus ? 'mindbot-plus' : 'mindbot';
const mb = resolve(process.argv.slice(2).find(a => !a.startsWith('--')) || join(repo, '..', 'MindBot'));
const git = (...a) => execFileSync('git', ['-C', mb, ...a], { encoding: 'utf8' }).trim();

if (!existsSync(join(mb, 'site', 'chat-view.ts'))) throw new Error('Not a MindBot checkout: ' + mb);
if (git('status', '--porcelain')) throw new Error('The MindBot checkout has changes: commit or stash them, so the pin is exactly one commit.');
const commit = git('rev-parse', 'HEAD'), branch = git('rev-parse', '--abbrev-ref', 'HEAD');

/* AdeeboMeter answers through its part in MindBot (Host.hear in ask/adeeboask.js): an older MindBot never asks it, and Ask would know nothing of this PC */
if (!/^\s*hear\?\(/m.test(readFileSync(join(mb, 'src', 'host.ts'), 'utf8'))) throw new Error('This MindBot has no Host.hear: Ask needs one that gives the app a copy of every message');

if (pageOnly) {
  const pinned = (/^commit ([0-9a-f]{40})$/m.exec(readFileSync(join(ask, 'MINDBOT-PIN.txt'), 'utf8')) || [])[1];
  if (commit !== pinned) throw new Error(`--page needs the pinned commit ${pinned}; the checkout is at ${commit}.`);
} else {
  /* 1. MindBot's package, as MindBot builds it: the small one (dist/mindbot), or with --plus the one that has the
     27 MB reading model (dist/mindbot-plus), and without the 4 MB voice worker, which Ask has no use for */
  execFileSync(process.execPath, [join(mb, 'scripts', 'build-lib.mjs')], { cwd: mb, stdio: 'inherit', env: { ...process.env, ...(plus ? {} : { MINDBOT_MODEL: '0' }), MINDBOT_VOICE: '0', MINDBOT_TYPES: '0' /* Ask is plain JavaScript and never ships MindBot's type files */ } });
  const has = readdirSync(join(mb, 'dist', pack, 'c'));
  if (!plus && has.includes('mindbot-model.bin')) throw new Error('dist/mindbot has the reading model in it: without --plus Ask takes the small package');
  if (plus && !['mindbot-model.bin', 'reader.wasm'].every(f => has.includes(f))) throw new Error('dist/mindbot-plus lacks the reading model (mindbot-model.bin and reader.wasm): is models/mindbot-model.bin in the checkout?');
  rmSync(join(ask, 'mindbot'), { recursive: true, force: true });
  cpSync(join(mb, 'dist', pack), join(ask, 'mindbot'), { recursive: true });
}

/* the reading model runs in WebAssembly: the page may compile it only where the model is there */
{
  const page = join(ask, 'index.html'), was = readFileSync(page, 'utf8'), now = was.replace(/script-src 'self'(?: 'wasm-unsafe-eval')?;/, () => `script-src 'self'${plus ? " 'wasm-unsafe-eval'" : ''};`);
  if (!now.includes(`script-src 'self'${plus ? " 'wasm-unsafe-eval'" : ''};`)) throw new Error('ask/index.html no longer says which scripts may run');
  if (now !== was) writeFileSync(page, now);
}

/* Ask has no Academy and reads no files: the Academy's screen is swapped for nothing, Journey (MindBot's journey/) stands where
   Memory was, without folders or files; the Chat mode promises no files; and the page calls itself Ask. Done while bundling; the checkout and ask/mindbot stay as
   they are. A text that is no longer there stops the build, so a new pin can't bring any of it back quietly.
   What MindBot itself answers is worded in ask/adeeboask.js (ownWords). */
function swap(text, pairs, what) {
  for (const [from, to] of pairs) {
    if (text.split(from).length !== 2) throw new Error(`${what} no longer has, once: ${from}`);
    text = text.replace(from, () => to);
  }
  return text;
}
const SWAPS = {
  'src/sdk/ui-model.ts': [
    ["hint: 'Only what I know and your files', placeholder: 'Ask what I know or your files say'", "hint: 'Only what I know', placeholder: 'Ask what I know'"],
    ["hint: 'Use an app on this PC, with your yes', placeholder: 'Say what to do, and in which app'", "hint: 'Run an AdeeboMeter check, with your yes', placeholder: 'Say which check to run'"],
    ["hint: 'use an app, with your yes'", "hint: 'run a check, with your yes'"],
    ['`I have nothing here that does that.${', '`I can\'t do that here. I can run AdeeboMeter\'s checks (say "run a speed test"), or tell me what\'s wrong.${'],
    ["hint: 'only what I know and your files'", "hint: 'only what I know'"],
  ],
  'site/chat-view.ts': [
    ["From MindBot's built-in knowledge: ([", 'From built-in knowledge: (['],   /* as ownWords says it */
    ['<span>From your lessons</span>', '<span>From what you told me</span>'],
    ["'MindBot is writing'", "'Ask is writing'"],
    ['`MindBot [${t.reply.kind}]', '`Ask [${t.reply.kind}]'],
  ],
  'site/reactions.ts': [["'MindBot is on it'", "'Ask is on it'"]],
};
const asAsk = {
  name: 'as-ask',
  setup(b) {
    let screen = 0, mem = 0; const done = new Set();
    b.onLoad({ filter: /[\\/]screens[\\/]academy-pane\.ts$/ }, () => { screen++; return { contents: 'export const academyPane = () => null;', loader: 'js' }; });
    /* Journey stands in the place of the Memory screen: tools/ask/main.ts opens it (mindShell's onOpen) */
    b.onLoad({ filter: /[\\/]screens[\\/]memory-pane\.ts$/ }, () => { mem++; return { contents: "export const memoryPane = () => null, factLine = () => '';", loader: 'js' }; });
    b.onLoad({ filter: /\.ts$/ }, a => {
      const key = relative(mb, a.path).split(sep).join('/');
      if (!SWAPS[key]) return undefined;
      done.add(key);
      const text = readFileSync(a.path, 'utf8').replace(/\r\n/g, '\n');
      return { loader: 'ts', contents: swap(text, SWAPS[key], key) };
    });
    /* 30 Dec: MindBot's Do mode loads its whole brain a second time (6 MB of the 6.2 MB page) for an app with a shell. Ask has none,
       so that branch never runs here: it is left out, and says so if it ever does */
    b.onResolve({ filter: /^\.\.\/investigate$/ }, a => a.kind === 'dynamic-import' && /[\\/]sdk[\\/]ui-model\.ts$/.test(a.importer) ? { path: 'no-shell', namespace: 'as-ask' } : undefined);
    b.onLoad({ filter: /^no-shell$/, namespace: 'as-ask' }, () => ({ contents: "export const investigate = () => { throw new Error('Ask has no shell'); }, investigationReply = investigate;", loader: 'js' }));
    b.onEnd(() => { const lost = Object.keys(SWAPS).filter(k => !done.has(k)); if (!screen || !mem || lost.length) throw new Error('Moved in MindBot (see asAsk in tools/ask/build.mjs): ' + (lost.join(', ') || 'academy-pane.ts or memory-pane.ts')); });
  },
};
/* the Academy's own rules; the hover and small-screen rules after them are Memory's */
function withoutAcademy(css) {
  const from = css.indexOf('/* Academy */'), to = css.indexOf('@media', from);
  if (from < 0 || to < 0) throw new Error('The Academy styles have moved: see withoutAcademy in tools/ask/build.mjs');
  const odd = css.slice(from, to).replace(/\/\*[^]*?\*\//g, '').split('}').map(r => r.split('{')[0].trim()).filter(s => s && !/^(?:\.studying|#now|\.next-name|\.sample|\.tally|\.two|\.words)\b/.test(s));
  if (odd.length) throw new Error('New rules among the Academy styles: ' + odd.join(', '));
  return swap(css.slice(0, from) + css.slice(to), [[' .studying { padding: 20px; }', '']], 'style.css');
}

/* 2. the page: this host and MindBot's screens in one file; MindBot itself stays the package above */
const { build } = createRequire(join(mb, 'package.json'))('esbuild');
const ahead = JSON.parse(execFileSync(process.execPath, [join(here, 'ahead.mjs'), ask], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }));
if (ahead.length < 50) throw new Error('tools/ask/ahead.mjs found only ' + ahead.length + ' files for a first question');
await build({
  define: { READ_AHEAD: JSON.stringify(ahead) },
  entryPoints: [join(here, 'main.ts')], bundle: true, format: 'esm', target: 'es2022', minify: true, legalComments: 'none',
  outfile: join(ask, 'app.js'), alias: { 'mindbot-site': join(mb, 'site') }, external: ['./mindbot/index.js', './mindbot/journey.js'], plugins: [asAsk], logLevel: 'warning',
  banner: { js: `/* Ask page, built by tools/ask/build.mjs from tools/ask/main.ts and MindBot ${commit.slice(0, 7)} site/ (MIT). Don't edit. */` },
});
{ const big = statSync(join(ask, 'app.js')).size; if (big > 600000) throw new Error('ask/app.js is ' + big + ' bytes: a second copy of MindBot is in it again'); }
/* 21 Dec PC bench: the Memory map drew black circles with unreadable names - since MindBot 31449b9 the Memory and Academy
   styles live with those screens in its SDK, and MindBot's own site build puts them into style.css at its @screens mark
   (scripts/screen-styles.mjs). Done the same way here; a MindBot from before that has them in style.css already */
{ /* (the first line says what the page is made of: see pageMatches) */
  const page = join(ask, 'app.js'), [first, ...rest] = readFileSync(page, 'utf8').split('\n'); writeFileSync(page, [first.replace(/ \*\/$/, ` sources ${sourcesNow()}, page ${hashOf(rest.join('\n'))} */`), ...rest].join('\n')); }
const screens = join(mb, 'scripts', 'screen-styles.mjs'), siteCss = readFileSync(join(mb, 'site', 'style.css'), 'utf8');
writeFileSync(join(ask, 'mindbot.css'), withoutAcademy(existsSync(screens) ? (await import(pathToFileURL(screens).href)).styled(siteCss) : siteCss));
/* Journey is the package's (ask/mindbot/journey.js and journey.css): this stops when it is older than Ask needs, or when app.js has one built in */
execFileSync(process.execPath, [join(ask, 'mindbot', 'check-journey.mjs'), '--journey', '2', '--page', join(ask, 'app.js')], { stdio: 'inherit' });

if (pageOnly) { console.log(`Ask's page built from MindBot ${commit.slice(0, 7)}; ask/mindbot and the pin are as they were`); process.exit(0); }

/* 3. the pin */
const { tree, count } = treeOf();
const version = JSON.parse(readFileSync(join(ask, 'mindbot', 'package.json'), 'utf8')).version;
writeFileSync(join(ask, 'MINDBOT-PIN.txt'), [
  `commit ${commit}`,
  `MindBot pinned for Ask (branch ${branch} when built).`,
  `repo     github.com/adeeb111/MindBot`,
  `version  ${version}, ${plus ? 'dist/mindbot-plus, with the reading model' : 'the small package: dist/mindbot, no reading model (MINDBOT_MODEL=0)'}`,
  `built    node tools/ask/build.mjs ${plus ? '--plus ' : ''}<checkout>: npm run build:lib -> ask/mindbot (${count} files); site/chat-view, mind-view,`,
  `         mind-map + tools/ask/main.ts -> ask/app.js; site/style.css + the screens' styles -> ask/mindbot.css`,
  `tree     sha256 of every file's sha256, sorted by path: ${tree}`,
  `         check: node tools/ask/build.mjs --check  (the same on Windows and Linux; files are kept byte for byte, .gitattributes)`,
  `options  createMindBot({ host, space: 'adeebometer', autoStudy: false }); respond(..., { model: false })`,
  `         research is not passed at all, so the research engine and research.conversation are off.`,
  `page     no Academy and no files; the package's Journey (ask/mindbot/journey.js, number 2) in place of its Memory screen (asAsk in tools/ask/build.mjs)`,
  `Never edit files under ask/mindbot, ask/app.js or ask/mindbot.css. To move the pin: check out the new commit, run this again.`,
  ''].join('\n'));
console.log(`Ask built from MindBot ${commit.slice(0, 7)} (${pack}): ${count} package files, tree ${tree}`);
