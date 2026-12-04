// Isolates Lightweight Charts' own update() cost vs. history length (no Blazor, no interop).
//   node bench/lwc-standalone.mjs
import { chromium } from 'playwright-core';
import path from 'node:path';
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const b = await chromium.launch({ channel: 'chrome', headless: false, args: ['--enable-precise-memory-info', '--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding'] });
const out = [];
for (const n of [10000, 100000, 1000000]) for (const lines of [0, 4]) {
  const p = await (await b.newContext({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 2 })).newPage();
  await p.setContent('<div id="c" style="width:1200px;height:700px"></div>');
  await p.addScriptTag({ path: path.join(ROOT, 'bench/node_modules/lightweight-charts/dist/lightweight-charts.standalone.production.js') });
  const r = await p.evaluate(async ({ n, lines }) => {
    const L = window.LightweightCharts;
    const raf = () => new Promise(r => requestAnimationFrame(() => { const c = new MessageChannel(); c.port1.onmessage = r; c.port2.postMessage(0); }));
    const chart = L.createChart(document.getElementById('c'), { autoSize: true });
    const cs = chart.addSeries(L.CandlestickSeries, {});
    const ls = []; for (let k = 0; k < lines; k++) ls.push(chart.addSeries(L.LineSeries, {}));
    let t = 631000000, px = 100; const bars = new Array(n), pts = new Array(n);
    for (let i = 0; i < n; i++) { const o = px, c = px * (1 + (Math.random() - 0.5) * 0.004); bars[i] = { time: t, open: o, high: Math.max(o, c) * 1.001, low: Math.min(o, c) * 0.999, close: c }; pts[i] = { time: t, value: c }; px = c; t += 300; }
    let t0 = performance.now();
    cs.setData(bars); for (const l of ls) l.setData(pts);
    chart.timeScale().setVisibleLogicalRange({ from: n - 500, to: n - 1 });
    await raf(); const load = performance.now() - t0;
    const upd = [], sync = [];
    for (let i = 0; i < 25; i++) {
      const last = bars[n - 1]; const c = last.close * 1.0001;
      t0 = performance.now();
      cs.update({ ...last, close: c, high: Math.max(last.high, c) });
      for (const l of ls) l.update({ time: last.time, value: c });
      sync.push(performance.now() - t0);
      await raf(); upd.push(performance.now() - t0);
    }
    const med = a => a.slice().sort((x, y) => x - y)[a.length >> 1];
    return { n, series: 1 + lines, loadMs: load, updateSyncMedMs: med(sync), updatePaintMedMs: med(upd), jsHeapMB: performance.memory.usedJSHeapSize / 1e6 };
  }, { n, lines });
  out.push(r); console.log(JSON.stringify(r));
  await p.context().close();
}
await b.close();
fs.writeFileSync(path.join(ROOT, 'results', 'lwc-standalone.json'), JSON.stringify(out, null, 1));
