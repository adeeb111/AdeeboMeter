/* The little of MindBot's journey/recorder.ts that tools/ask/test.mjs needs: what was written down, in order. */
export function recorderFor() {
  const steps = []; let n = 0; const put = k => s => void steps.push({ k, ...s });
  return { steps, message: text => void steps.push({ k: 'message', text }), read: put('read'), asked: put('asked'), judged: put('judged'), refused: put('refused'), said: put('said'), kept: put('kept'), part: () => recorderFor(),
    place: p => found => { const its = found.map(f => ({ ...f, id: `${p}-${++n}` })); steps.push({ k: 'handed', place: p, found: its }); return its; } };
}
