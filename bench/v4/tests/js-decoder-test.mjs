// Feeds the .NET-generated corpus (valid + malformed + bomb) to the browser decoder (sts-core.js header/decodeAsync) in Node.
import fs from 'node:fs'; import path from 'node:path';
const dir = process.argv[2]; const core = await import(path.resolve(process.argv[3]));
const M = JSON.parse(fs.readFileSync(path.join(dir, 'manifest.json'), 'utf8'));
let pass = 0, fail = 0; const out = [];
for (const e of M) {
  const u8 = new Uint8Array(fs.readFileSync(path.join(dir, e.name + '.bin')));
  const t0 = performance.now(); let ok, err = null;
  try { const f = await core.decodeAsync(u8); ok = !!f && f.n >= 0; } catch (x) { ok = false; err = String(x.message || x).slice(0, 120); }
  const ms = performance.now() - t0; const right = ok === e.valid;
  right ? pass++ : fail++; out.push({ name: e.name, expectValid: e.valid, decoded: ok, right, ms: +ms.toFixed(2), err });
  console.log((right ? 'PASS ' : 'FAIL ') + e.name + ' ' + (err ?? '') + ' ' + ms.toFixed(1) + 'ms');
}
fs.writeFileSync(path.join(dir, 'js-results.json'), JSON.stringify({ pass, fail, out }));
console.log(pass + ' passed, ' + fail + ' failed'); process.exit(fail);
