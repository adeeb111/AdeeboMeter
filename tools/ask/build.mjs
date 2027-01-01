/* Builds Ask's page from a MindBot checkout, and pins it.
     node tools/ask/build.mjs <MindBot checkout>          the whole thing, moving the pin to that commit
     node tools/ask/build.mjs --page <MindBot checkout>   app.js and mindbot.css only, from the pinned commit; package and pin stay
   The checkout must be clean (what is built is exactly a commit). It writes, next to AdeeboMeter.exe's ask/ folder:
     ask/mindbot/     MindBot's package (its own `npm run build:lib`), unchanged
     ask/app.js       tools/ask/main.ts with MindBot's screens (site/chat-view, mind-view, journey/), bundled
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
if (process.argv[2] === '--check') {
  const want = (/^tree .*: ([0-9a-f]{16})$/m.exec(readFileSync(join(ask, 'MINDBOT-PIN.txt'), 'utf8')) || [])[1];
  const { tree, count } = treeOf();
  console.log(tree === want ? `ask/mindbot matches the pin (${count} files, ${tree})` : `ask/mindbot does NOT match the pin: ${tree}, pinned ${want}`);
  process.exit(tree === want ? 0 : 1);
}
const pageOnly = process.argv[2] === '--page';
const mb = resolve(process.argv[pageOnly ? 3 : 2] || join(repo, '..', 'MindBot'));
const git = (...a) => execFileSync('git', ['-C', mb, ...a], { encoding: 'utf8' }).trim();

if (!existsSync(join(mb, 'site', 'chat-view.ts'))) throw new Error('Not a MindBot checkout: ' + mb);
if (git('status', '--porcelain')) throw new Error('The MindBot checkout has changes: commit or stash them, so the pin is exactly one commit.');
const commit = git('rev-parse', 'HEAD'), branch = git('rev-parse', '--abbrev-ref', 'HEAD');

/* the lines Ask knows MindBot's own subjects by (ITS_OWN in ask/adeeboask.js) must still be said by MindBot */
const its = /ITS_OWN = \[([^\]]*)\]/.exec(readFileSync(join(ask, 'adeeboask.js'), 'utf8')), said = execFileSync('git', ['-C', mb, 'grep', '-hE', 'Read as s|From what you told me', '--', 'src'], { encoding: 'utf8' });
for (const [, line] of (its ? its[1] : '').matchAll(/'([^']+)'/g)) if (!said.includes(line)) throw new Error('MindBot no longer says "' + line + '": see ITS_OWN in ask/adeeboask.js');

if (pageOnly) {
  const pinned = (/^commit ([0-9a-f]{40})$/m.exec(readFileSync(join(ask, 'MINDBOT-PIN.txt'), 'utf8')) || [])[1];
  if (commit !== pinned) throw new Error(`--page needs the pinned commit ${pinned}; the checkout is at ${commit}.`);
} else {
  /* 1. MindBot's package, as MindBot builds it: the small one (dist/mindbot), without the 27 MB reading model that
     mindbot-plus has, and without the 4 MB voice worker, which Ask has no use for */
  execFileSync(process.execPath, [join(mb, 'scripts', 'build-lib.mjs')], { cwd: mb, stdio: 'inherit', env: { ...process.env, MINDBOT_MODEL: '0', MINDBOT_VOICE: '0', MINDBOT_TYPES: '0' /* Ask is plain JavaScript and never ships MindBot's type files */ } });
  if (readdirSync(join(mb, 'dist', 'mindbot', 'c')).includes('mindbot-model.bin')) throw new Error('dist/mindbot has the reading model in it: Ask takes the small package');
  rmSync(join(ask, 'mindbot'), { recursive: true, force: true });
  cpSync(join(mb, 'dist', 'mindbot'), join(ask, 'mindbot'), { recursive: true });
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
  /* Journey: Ask has no files to read, so nothing offers a folder or speaks of papers; "the app" is AdeeboMeter */
  'journey/words.ts': [
    ["app: { name: 'App',", "app: { name: 'AdeeboMeter',"], ["has: 'what the app holds and measures'", "has: 'this PC and its network, as read now'"],
    ["itself: { name: 'MindBot', icon: 'chip', has: 'about MindBot itself' }", "itself: { name: 'About it', icon: 'chip', has: 'about Ask itself' }"],
    ["['memory', 'files', 'book', 'finder', 'app', 'knowledge', 'together', 'itself']", "['memory', 'app', 'knowledge', 'together']"],
    ["app: 'From the app'", "app: 'From AdeeboMeter'"], ["now: 'The app reads it right now'", "now: 'AdeeboMeter reads it right now'"],
  ],
  'journey/ui/change.ts': [["'It asks your memory, files and app.'", "'It asks your memory and AdeeboMeter.'"], ['Not in MindBot yet', 'Not possible yet']],
  'journey/ui/memory.ts': [["['file', 'From files'], ['worked'", "['worked'"]],
  'journey/ui/learning.ts': [['<h2>What it read</h2>', '<h2>What you told it</h2>'], ['Nothing read yet. Pick a folder, and it learns it now.', 'Nothing yet. Tell it something in the chat, such as "my desk is in room 4".']],
  'journey/ui/journey.ts': [["${studying ? study(studying, said) : ''}", '']],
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
  outfile: join(ask, 'app.js'), alias: { 'mindbot-site': join(mb, 'site'), 'mindbot-journey': join(mb, 'journey') }, external: ['./mindbot/index.js'], plugins: [asAsk], logLevel: 'warning',
  banner: { js: `/* Ask page, built by tools/ask/build.mjs from tools/ask/main.ts and MindBot ${commit.slice(0, 7)} site/ (MIT). Don't edit. */` },
});
{ const big = statSync(join(ask, 'app.js')).size; if (big > 600000) throw new Error('ask/app.js is ' + big + ' bytes: a second copy of MindBot is in it again'); }
/* 21 Dec PC bench: the Memory map drew black circles with unreadable names - since MindBot 31449b9 the Memory and Academy
   styles live with those screens in its SDK, and MindBot's own site build puts them into style.css at its @screens mark
   (scripts/screen-styles.mjs). Done the same way here; a MindBot from before that has them in style.css already */
const screens = join(mb, 'scripts', 'screen-styles.mjs'), siteCss = readFileSync(join(mb, 'site', 'style.css'), 'utf8');
writeFileSync(join(ask, 'mindbot.css'), withoutAcademy(existsSync(screens) ? (await import(pathToFileURL(screens).href)).styled(siteCss) : siteCss)
  + '\n' + readFileSync(join(mb, 'journey', 'ui', 'journey.css'), 'utf8'));

if (pageOnly) { console.log(`Ask's page built from MindBot ${commit.slice(0, 7)}; ask/mindbot and the pin are as they were`); process.exit(0); }

/* 3. the pin */
const { tree, count } = treeOf();
const version = JSON.parse(readFileSync(join(ask, 'mindbot', 'package.json'), 'utf8')).version;
writeFileSync(join(ask, 'MINDBOT-PIN.txt'), [
  `commit ${commit}`,
  `MindBot pinned for Ask (branch ${branch} when built).`,
  `repo     github.com/adeeb111/MindBot`,
  `version  ${version}, the small package: dist/mindbot, no reading model (MINDBOT_MODEL=0)`,
  `built    node tools/ask/build.mjs <checkout>: npm run build:lib -> ask/mindbot (${count} files); site/chat-view, mind-view,`,
  `         journey/ + tools/ask/main.ts -> ask/app.js; site/style.css + the screens' styles -> ask/mindbot.css`,
  `tree     sha256 of every file's sha256, sorted by path: ${tree}`,
  `         check: node tools/ask/build.mjs --check  (the same on Windows and Linux; files are kept byte for byte, .gitattributes)`,
  `options  createMindBot({ host, space: 'adeebometer', autoStudy: false }); respond(..., { model: false })`,
  `         research is not passed at all, so the research engine and research.conversation are off.`,
  `page     no Academy and no files; MindBot's Journey (journey/) in place of its Memory screen (asAsk in tools/ask/build.mjs)`,
  `Never edit files under ask/mindbot, ask/app.js or ask/mindbot.css. To move the pin: check out the new commit, run this again.`,
  ''].join('\n'));
console.log(`Ask built from MindBot ${commit.slice(0, 7)}: ${count} package files, tree ${tree}`);
