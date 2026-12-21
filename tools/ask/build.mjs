/* Builds Ask's page from a MindBot checkout, and pins it.
     node tools/ask/build.mjs <MindBot checkout>
   The checkout must be clean (what is built is exactly a commit). It writes, next to AdeeboMeter.exe's ask/ folder:
     ask/mindbot/     MindBot's package (its own `npm run build:lib`), unchanged, replaced as a whole
     ask/app.js       tools/ask/main.ts and ask/adeeboask.js, bundled; MindBot itself (mindbot/index, ui, door) stays
                      the package above, loaded from ./mindbot/
     ask/speech.worker.js  MindBot's speech worker (mindbot/speech), for voice
     ask/mindbot.css  the styles of MindBot's screen (mindbot/ui), as it would inject them: the page's
                      Content-Security-Policy takes no <style>, so they come as a file
     ask/MINDBOT-PIN.txt  the commit, and a hash of ask/mindbot to check it by
   It uses the checkout's own esbuild (npm install there first). */
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { cpSync, existsSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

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

if (!existsSync(join(mb, 'src', 'sdk', 'ui.ts'))) throw new Error('Not a MindBot checkout: ' + mb);
if (git('status', '--porcelain')) throw new Error('The MindBot checkout has changes: commit or stash them, so the pin is exactly one commit.');
const commit = git('rev-parse', 'HEAD'), branch = git('rev-parse', '--abbrev-ref', 'HEAD');

/* 1. MindBot's package, as MindBot builds it */
execFileSync(process.execPath, [join(mb, 'scripts', 'build-lib.mjs')], { cwd: mb, stdio: 'inherit' });
rmSync(join(ask, 'mindbot'), { recursive: true, force: true });
cpSync(join(mb, 'dist', 'mindbot'), join(ask, 'mindbot'), { recursive: true });
/* voice: MindBot's speech worker (its build puts it apart from the package), served beside the page */
cpSync(join(mb, 'dist', 'mindbot-voice', 'speech.worker.js'), join(ask, 'speech.worker.js'));

/* 2. the page: this host in one file; MindBot itself stays the package above */
const { build } = createRequire(join(mb, 'package.json'))('esbuild');
await build({
  entryPoints: [join(here, 'main.ts')], bundle: true, format: 'esm', target: 'es2022', minify: true, legalComments: 'none',
  outfile: join(ask, 'app.js'), external: ['./mindbot/*'], logLevel: 'warning',
  banner: { js: `/* Ask page, built by tools/ask/build.mjs from tools/ask/main.ts and ask/adeeboask.js, for MindBot ${commit.slice(0, 7)}. Don't edit. */` },
});

/* 3. the screen's styles, exactly as mountMindBotUI injects them (mindbotUIStyles): the page's Content-Security-Policy
   takes no <style>, so they are written into ask/mindbot.css */
const css = await build({
  stdin: { contents: `export { mindbotUIStyles as default } from ${JSON.stringify(join(mb, 'src', 'sdk', 'ui.ts'))};`, resolveDir: mb, loader: 'ts' },
  bundle: true, format: 'esm', platform: 'neutral', write: false, logLevel: 'warning',
});
const styles = (await import('data:text/javascript;base64,' + Buffer.from(css.outputFiles[0].text).toString('base64'))).default();
writeFileSync(join(ask, 'mindbot.css'), `/* MindBot ${commit.slice(0, 7)}'s screen (mindbot/ui), its styles as it injects them; written by tools/ask/build.mjs. Don't edit. */\n` + styles);

/* 4. the pin */
const { tree, count } = treeOf();
const version = JSON.parse(readFileSync(join(ask, 'mindbot', 'package.json'), 'utf8')).version;
writeFileSync(join(ask, 'MINDBOT-PIN.txt'), [
  `commit ${commit}`,
  `MindBot pinned for Ask (branch ${branch} when built).`,
  `repo     github.com/adeeb111/MindBot`,
  `version  ${version} (dist/mindbot/package.json)`,
  `built    ${new Date().toISOString().slice(0, 10)}, node tools/ask/build.mjs <checkout>: npm ci, then npm run build:lib -> ask/mindbot`,
  `         (${count} files, unchanged); tools/ask/main.ts + ask/adeeboask.js -> ask/app.js; mindbot/ui's styles -> ask/mindbot.css`,
  `uses     mindbot (createMindBot, replyText), mindbot/ui (mountMindBotUI: the Ask, Memory, Academy, Settings screen),`,
  `         mindbot/door (createDoor: AI agents ask through AdeeboMeter, replacing its own MCP server),`,
  `         mindbot/speech (offline voice; its worker -> ask/speech.worker.js), mindbot/apps + mindbot/bots (Connect: other apps' MCP tools)`,
  `tree     sha256 of every file's sha256, sorted by path: ${tree}`,
  `         check: node tools/ask/build.mjs --check  (the same on Windows and Linux; files are kept byte for byte, .gitattributes)`,
  `options  createMindBot({ host, space: 'adeebometer', autoStudy: false }); respond(..., { model: false }); no models`,
  `         for the screen; research is not passed at all, so the research engine and research.conversation are off.`,
  `replace  git clone github.com/adeeb111/MindBot; git checkout --detach <commit>; npm ci; node tools/ask/build.mjs <checkout>`,
  `Never edit files under ask/mindbot, ask/app.js, ask/mindbot.css or ask/speech.worker.js. To move the pin: check out the new commit, run this again.`,
  ''].join('\n'));
console.log(`Ask built from MindBot ${commit.slice(0, 7)}: ${count} package files, tree ${tree}`);
