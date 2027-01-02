/* Says whether an app ships the Journey it asks for; in the package as check-journey.mjs. An app's build runs it on the folder that ships:
     node <the package>/check-journey.mjs --journey 2 --page <the app's own script>
   It fails when the package is from before Journey was in it (then this file isn't there), when its Journey is older than asked for, when a file of it is missing or changed,
   and when the page has a Journey of its own built in: that one would go on being shown, however new the package is. */
import { createHash } from 'node:crypto';
import { existsSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url)), args = process.argv.slice(2), bad = [], after = k => args.flatMap((a, i) => (a === k && args[i + 1] ? [args[i + 1]] : []));
const want = Number(after('--journey').at(-1)), pages = after('--page'), { version, journey } = JSON.parse(readFileSync(join(here, 'package.json'), 'utf8'));
if (!(want > 0)) bad.push('say which Journey the app needs: --journey 2');
if (!journey) bad.push('this package has no Journey'); else {
  if (journey.version < want) bad.push(`its Journey is ${journey.version}, and the app needs ${want}`);
  for (const [f, sha] of Object.entries(journey.files)) { const p = join(here, f); if (!existsSync(p)) bad.push(`${f} is missing`); else if (createHash('sha256').update(readFileSync(p)).digest('hex') !== sha) bad.push(`${f} is not the one this package was built with`); }
}
/* general: names of Journey's own parts, in its screens and nowhere else */
const OWN = ['j-replay', 'j-steps'];
for (const p of pages) { const text = existsSync(p) ? readFileSync(p, 'utf8') : null; if (text === null) bad.push(`${p} is missing`); else if (OWN.some(x => text.includes(x))) bad.push(`${p} has a Journey of its own built in, so the package's is not the one that is shown`); }
if (pages.length && !pages.some(p => existsSync(p) && /journey\.js/.test(readFileSync(p, 'utf8')))) bad.push('no page loads journey.js');
for (const b of bad) console.error(`Journey: ${b}`);
if (!bad.length) console.log(`Journey ${journey.version}, from MindBot ${version}`);
process.exit(bad.length ? 1 : 0);
