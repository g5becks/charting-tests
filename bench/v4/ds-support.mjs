import { chromium, webkit, firefox } from 'playwright';
const out = {};
for (const [n, bt] of [['chromium', chromium], ['webkit', webkit]]) {
  const b = await bt.launch(); const p = await b.newPage();
  out[n] = await p.evaluate(async () => { const r = { ua: navigator.userAgent }; for (const f of ['gzip', 'deflate', 'deflate-raw', 'brotli', 'br', 'zstd']) { try { new DecompressionStream(f); r[f] = true; } catch { r[f] = false; } } return r; });
  await b.close();
}
console.log(JSON.stringify(out, null, 1));
