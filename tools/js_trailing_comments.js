// Reports every "code // comment" line in the given JS files and HTML pages (inline <script>s), for tools/ci_checks.py.
// Code added after a // on the same line silently becomes comment, so a comment after code is always /* ... */.
// Exit 0 = clean, 1 = found (one line each), 3 = acorn isn't installed (npm install acorn) - the check is skipped.
let acorn; try { acorn = require('acorn'); } catch (e) { try { acorn = require(require('path').join(process.env.ACORN_DIR || '', 'acorn')); } catch (e2) { console.log('acorn is not installed (npm install acorn)'); process.exit(3); } }
const fs = require('fs');
const OPTS = [{ ecmaVersion: 'latest', sourceType: 'script', allowHashBang: true, allowReturnOutsideFunction: true },
              { ecmaVersion: 'latest', sourceType: 'module', allowHashBang: true }];
function lineComments(src) {
  let err;
  for (const o of OPTS) { const cs = []; try { acorn.parse(src, Object.assign({}, o, { onComment: (b, t, s) => { if (!b) cs.push(s); } })); return cs; } catch (e) { err = e; } }
  throw err;
}
const SCRIPT = /(<script\b(?![^>]*\bsrc=)(?![^>]*type="(?!text\/javascript|module)[^"]*")[^>]*>)([\s\S]*?)<\/script>/gi;
const out = [];
for (const f of process.argv.slice(2)) {
  const raw = fs.readFileSync(f, 'utf8'); const parts = [];
  if (f.endsWith('.html')) { let m; while ((m = SCRIPT.exec(raw))) if (m[2].trim()) parts.push([m.index + m[1].length, m[2]]); SCRIPT.lastIndex = 0; }
  else parts.push([0, raw]);
  for (const [base, src] of parts) {
    let cs; try { cs = lineComments(src); } catch (e) { out.push(f + ': does not parse: ' + e.message); continue; }
    for (const s of cs) {
      const ls = src.lastIndexOf('\n', s - 1) + 1;
      if (src.slice(ls, s).replace(/\/\*[\s\S]*?\*\//g, '').trim())
        out.push(f + ':' + raw.slice(0, base + s).split('\n').length + ': // comment after code - use /* ... */ (code added after a // is silently lost)');
    }
  }
}
out.forEach(l => console.log(l)); process.exit(out.length ? 1 : 0);
