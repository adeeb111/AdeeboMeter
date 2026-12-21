/* Builds Ask's page from a MindBot checkout, and pins it.
     node tools/ask/build.mjs <MindBot checkout>
   The checkout must be clean (what is built is exactly a commit). It writes, next to AdeeboMeter.exe's ask/ folder:
     ask/mindbot/     MindBot's package (its own `npm run build:lib`), unchanged
     ask/app.js       tools/ask/main.ts with MindBot's screens (site/chat-view, mind-view, mind-map), bundled
     ask/mindbot.css  MindBot's site/style.css with the Memory and Academy styles in place, as MindBot's own site build makes it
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
const mb = resolve(process.argv[2] || join(repo, '..', 'MindBot'));
const git = (...a) => execFileSync('git', ['-C', mb, ...a], { encoding: 'utf8' }).trim();

if (!existsSync(join(mb, 'site', 'chat-view.ts'))) throw new Error('Not a MindBot checkout: ' + mb);
if (git('status', '--porcelain')) throw new Error('The MindBot checkout has changes: commit or stash them, so the pin is exactly one commit.');
const commit = git('rev-parse', 'HEAD'), branch = git('rev-parse', '--abbrev-ref', 'HEAD');

/* 1. MindBot's package, as MindBot builds it */
execFileSync(process.execPath, [join(mb, 'scripts', 'build-lib.mjs')], { cwd: mb, stdio: 'inherit' });
rmSync(join(ask, 'mindbot'), { recursive: true, force: true });
cpSync(join(mb, 'dist', 'mindbot'), join(ask, 'mindbot'), { recursive: true });

/* 2. the page: this host and MindBot's screens in one file; MindBot itself stays the package above */
const { build } = createRequire(join(mb, 'package.json'))('esbuild');
await build({
  entryPoints: [join(here, 'main.ts')], bundle: true, format: 'esm', target: 'es2022', minify: true, legalComments: 'none',
  outfile: join(ask, 'app.js'), alias: { 'mindbot-site': join(mb, 'site') }, external: ['./mindbot/index.js'], logLevel: 'warning',
  banner: { js: `/* Ask page, built by tools/ask/build.mjs from tools/ask/main.ts and MindBot ${commit.slice(0, 7)} site/ (MIT). Don't edit. */` },
});
/* 21 Dec PC bench: the Memory map drew black circles with unreadable names - since MindBot 31449b9 the Memory and Academy
   styles live with those screens in its SDK, and MindBot's own site build puts them into style.css at its @screens mark
   (scripts/screen-styles.mjs). Done the same way here; a MindBot from before that has them in style.css already */
const screens = join(mb, 'scripts', 'screen-styles.mjs'), siteCss = readFileSync(join(mb, 'site', 'style.css'), 'utf8');
writeFileSync(join(ask, 'mindbot.css'), existsSync(screens) ? (await import(pathToFileURL(screens).href)).styled(siteCss) : siteCss);

/* 3. the pin */
const { tree, count } = treeOf();
const version = JSON.parse(readFileSync(join(ask, 'mindbot', 'package.json'), 'utf8')).version;
writeFileSync(join(ask, 'MINDBOT-PIN.txt'), [
  `commit ${commit}`,
  `MindBot pinned for Ask (branch ${branch} when built).`,
  `repo     github.com/adeeb111/MindBot`,
  `version  ${version} (dist/mindbot/package.json)`,
  `built    node tools/ask/build.mjs <checkout>: npm run build:lib -> ask/mindbot (${count} files); site/chat-view, mind-view,`,
  `         mind-map + tools/ask/main.ts -> ask/app.js; site/style.css + the screens' styles -> ask/mindbot.css`,
  `tree     sha256 of every file's sha256, sorted by path: ${tree}`,
  `         check: node tools/ask/build.mjs --check  (the same on Windows and Linux; files are kept byte for byte, .gitattributes)`,
  `options  createMindBot({ host, space: 'adeebometer', autoStudy: false }); respond(..., { model: false })`,
  `         research is not passed at all, so the research engine and research.conversation are off.`,
  `Never edit files under ask/mindbot, ask/app.js or ask/mindbot.css. To move the pin: check out the new commit, run this again.`,
  ''].join('\n'));
console.log(`Ask built from MindBot ${commit.slice(0, 7)}: ${count} package files, tree ${tree}`);
