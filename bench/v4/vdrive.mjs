// Client side of run-web.sh (inside the sts-client container). Optional in-container Node throttling proxy (SHAPE=proxy)
// reproduces the v3 method; SHAPE=netem shapes at the kernel instead.
import { chromium } from 'playwright';
import net from 'node:net'; import fs from 'node:fs';
const E = process.env, NAME = E.NAME, TIMEOUT = +(E.TIMEOUT || 900);
const sleep = ms => new Promise(r => setTimeout(r, ms));
let target = 'http://sts-srv:5000';
for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(5000, 'sts-srv', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await sleep(200); } }
const proxyLog = [];
if (E.SHAPE === 'proxy') {   // the v3 proxy, same semantics: per-connection, per-direction serialisation at RATE, plus one-way delay
  const kbps = parseFloat(E.RATE) * (/mbit/.test(E.RATE) ? 1000 : 1), bytesPerMs = kbps / 8, oneWay = +E.OWD;
  const srv = net.createServer(c => {
    const u = net.connect(5000, 'sts-srv'); c.setNoDelay(true); u.setNoDelay(true); const id = proxyLog.length; proxyLog.push({ id, opened: Date.now(), bytesDown: 0, bytesUp: 0, maxQueueMs: 0 });
    const fifo = E.PROXYFIX === '1';   // PROXYFIX=1: FIFO release (correct); default reproduces v3's per-chunk timers
    const pipe = (a, b, dir) => { let free = 0, chain = Promise.resolve(); a.on('data', d => { const now = Date.now(); free = Math.max(free, now) + d.length / bytesPerMs; const q = free - now; const L = proxyLog[id]; L[dir] += d.length; L.maxQueueMs = Math.max(L.maxQueueMs, q);
      if (fifo) { const due = free + oneWay; chain = chain.then(() => new Promise(r => setTimeout(() => { b.write(d); r(); }, Math.max(0, due - Date.now())))); } else setTimeout(() => b.write(d), q + oneWay); }); };
    pipe(c, u, 'bytesUp'); pipe(u, c, 'bytesDown');
    const end = () => { proxyLog[id].closed = Date.now(); c.destroy(); u.destroy(); }; c.on('error', end); u.on('error', end); c.on('close', end); u.on('close', end);
  });
  await new Promise(r => srv.listen(7000, '127.0.0.1', r)); target = 'http://127.0.0.1:7000';
}
const b = await chromium.launch({ args: ['--disable-renderer-backgrounding', '--disable-background-timer-throttling'] });
const ctx = await b.newContext({ viewport: { width: 1520, height: 740 }, deviceScaleFactor: 1 });
const p = await ctx.newPage();
const log = [], ws = [], t0 = Date.now();
p.on('console', m => { if (log.length < 300) log.push((Date.now() - t0) + ' ' + m.type() + ': ' + m.text().slice(0, 300)); });
p.on('pageerror', e => log.push((Date.now() - t0) + ' pageerror: ' + e.message));
p.on('requestfailed', r => log.push((Date.now() - t0) + ' requestfailed: ' + r.url().slice(0, 120) + ' ' + r.failure()?.errorText));
p.on('websocket', s => { const W = { url: s.url(), opened: Date.now() - t0, in: 0, out: 0, inN: 0, maxIn: 0, closed: null, gapsOver5s: 0, last: Date.now() };
  ws.push(W);
  s.on('framereceived', f => { const n = f.payload.length; W.in += n; W.inN++; W.maxIn = Math.max(W.maxIn, n); const now = Date.now(); if (now - W.last > 5000) W.gapsOver5s++; W.last = now; });
  s.on('framesent', f => { W.out += f.payload.length; });
  s.on('close', () => W.closed = Date.now() - t0); });
const url = target + E.PATHQ + (E.PATHQ.includes('?') ? '&' : '?') + 'name=' + NAME;
let gotoErr = null;
try { await p.goto(url, { waitUntil: 'load', timeout: 120000 }); } catch (e) { gotoErr = String(e).slice(0, 300); }
const loadMs = Date.now() - t0;
let title = '';
while (!gotoErr && Date.now() - t0 < TIMEOUT * 1000) { title = await p.title().catch(() => ''); if (/BENCH_DONE|BENCH_ERROR|UI_DONE/.test(title)) break; await sleep(500); }
const nav = await p.evaluate(() => { const r = performance.getEntriesByType('resource').map(x => ({ n: x.name.split('/').slice(-1)[0].slice(0, 40), ms: Math.round(x.responseEnd - x.startTime), kb: Math.round((x.transferSize || 0) / 1024) })); const n = performance.getEntriesByType('navigation')[0]; return { load: n && n.loadEventEnd, resources: r }; }).catch(() => null);
if (E.EXTRA === 'shot') await p.screenshot({ path: '/results/' + NAME + '.png' }).catch(() => { });
await b.close();
const out = { name: NAME, shape: E.SHAPE, rate: E.RATE, owdMs: +E.OWD, gotoErr, loadMs, title, elapsedMs: Date.now() - t0, ws, nav, proxyLog, log };
fs.writeFileSync('/results/' + NAME + '.client.json', JSON.stringify(out, null, 1));
console.log(JSON.stringify({ name: NAME, title, gotoErr, loadMs, elapsedMs: out.elapsedMs, ws: ws.map(w => ({ in: w.in, inN: w.inN, closed: w.closed, gaps: w.gapsOver5s })) }));
process.exit(0);
