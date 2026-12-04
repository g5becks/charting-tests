// Interactive Server resilience: network outage (circuit kept) and circuit loss (retention exceeded -> reload).
//   node bench/v3-outage.mjs --lib lwc --variant outage|loss
import { spawn } from 'node:child_process';
import fs from 'node:fs'; import path from 'node:path'; import net from 'node:net'; import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results/v3/raw');
const argv = process.argv.slice(2), args = {}; for (let i = 0; i < argv.length; i += 2) args[argv[i].slice(2)] = argv[i + 1];
const lib = args.lib || 'lwc', variant = args.variant || 'outage', loss = variant === 'loss' || variant === 'restart', restart = variant === 'restart';
const name = 'outage_' + lib + '_' + variant, sleep = ms => new Promise(r => setTimeout(r, ms));
const port = 7100 + Math.floor(Math.random() * 500), dir = path.join(ROOT, 'out/sts-web');
const startSrv = () => spawn('dotnet', [path.join(dir, 'Sts.Web.dll'), '--urls', 'http://127.0.0.1:' + port], { cwd: dir, env: { ...process.env, STS_RESULTS: RAW, Logging__LogLevel__Default: 'Warning', ...(variant === 'loss' ? { STS_RETENTION_SEC: '5' } : {}) }, stdio: 'ignore' });
let srv = startSrv();
for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await sleep(100); } }
let up = true; const socks = new Set();
const proxy = net.createServer(c => {
  if (!up) { c.destroy(); return; }
  const u = net.connect(port, '127.0.0.1'); socks.add(c); socks.add(u);
  const pipe = (a, b) => a.on('data', d => setTimeout(() => { if (up) b.write(d); }, 10));
  pipe(c, u); pipe(u, c); const end = () => { c.destroy(); u.destroy(); socks.delete(c); socks.delete(u); };
  c.on('error', end); u.on('error', end); c.on('close', end); u.on('close', end);
});
await new Promise(r => proxy.listen(0, '127.0.0.1', r));
const browser = await chromium.launch({ channel: 'chrome', headless: false, args: ['--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows', '--window-size=1540,800'] });
const page = await (await browser.newContext({ viewport: { width: 1520, height: 740 } })).newPage();
const url = 'http://127.0.0.1:' + proxy.address().port + '/bench3?' + new URLSearchParams({ mode: 'outage', lib, n: '20000', win: '5000', ind: '4', vis: '300', secs: loss ? '40' : '40', name });
const timeline = []; const t0 = Date.now();
const snap = async label => {
  const s = await page.evaluate(() => {
    const b = document.querySelector('.sts-stale'); const m = document.getElementById('components-reconnect-modal');
    return { badge: b && b.style.display !== 'none' ? b.textContent : null, reconnectUi: m ? (m.className + ' ' + (m.open ? 'open' : '')) : null, charts: document.querySelectorAll('.sts-chart').length };
  }).catch(e => ({ err: String(e).slice(0, 100) }));
  timeline.push({ t: Date.now() - t0, label, ...s });
};
const waitTitle = async (re, ms) => { const end = Date.now() + ms; while (Date.now() < end) { const t = await page.title().catch(() => ''); if (re.test(t)) return t; await sleep(200); } return null; };
await page.goto(url); await waitTitle(/OUTAGE_READY/, 60000);
await page.evaluate(() => { window.__lat = []; const raf = window.__origRaf || requestAnimationFrame; for (const type of ['mousemove', 'wheel']) window.addEventListener(type, e => { const ts = e.timeStamp; raf(() => { const ch = new MessageChannel(); ch.port1.onmessage = () => window.__lat.push({ type, ms: performance.now() - ts }); ch.port2.postMessage(0); }); }, { capture: true, passive: true }); });
for (let i = 0; i < 5; i++) { await sleep(1000); await snap('live'); }
// cut the network: refuse new connections and kill the open ones
up = false; for (const s of socks) s.destroy(); socks.clear();
if (restart) { srv.kill('SIGKILL'); await sleep(1500); srv = startSrv(); for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await sleep(100); } } }
const box = { x: 200, y: 200, w: 900, h: 350 };
for (let i = 0; i < (loss ? 20 : 15); i++) {
  // local interaction while disconnected (trusted input)
  await page.mouse.move(box.x + 400, box.y + 150); await page.mouse.down();
  for (let k = 0; k < 10; k++) { await page.mouse.move(box.x + 400 + (k % 2 ? -20 : 20) * k, box.y + 150); await sleep(15); }
  await page.mouse.up(); await page.mouse.wheel(0, i % 2 ? 100 : -100);
  await snap('down'); await sleep(500);
}
const latDuringOutage = await page.evaluate(() => { const a = window.__lat.map(x => x.ms).sort((x, y) => x - y); return { n: a.length, p50: a[Math.floor(a.length / 2)], p95: a[Math.floor(a.length * 0.95)] }; });
up = true;
let reloaded = false;
if (loss) {
  for (let i = 0; i < 12; i++) { await sleep(1000); await snap('restored'); }
  reloaded = true; await page.reload(); await waitTitle(/OUTAGE_READY/, 60000);
  for (let i = 0; i < 3; i++) { await sleep(1000); await snap('after reload'); }
} else { for (let i = 0; i < 10; i++) { await sleep(1000); await snap('restored'); } }
await waitTitle(/BENCH_DONE|BENCH_ERROR/, 120000);
await sleep(500);
const res = JSON.parse(fs.readFileSync(path.join(RAW, name + '.json'), 'utf8'));
const out = { lib, variant, retentionSec: loss ? 5 : 180, reloaded, latDuringOutage, timeline, bench: res };
fs.writeFileSync(path.join(RAW, name + '.outage.json'), JSON.stringify(out, null, 1));
console.log(JSON.stringify({ name, latDuringOutage, resyncs: res.resyncs, match: res.checksum?.match, liveCharts: res.liveChartInstances, stale: timeline.filter(x => x.badge).length, reconnectUi: timeline.map(x => x.reconnectUi).filter(Boolean).slice(0, 3) }));
await browser.close(); srv.kill(); proxy.close(); process.exit(0);
