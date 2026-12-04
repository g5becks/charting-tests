// Same multi-chart workload in ordinary Chrome windows / tabs against the browser deployment (Sts.Web, same server code).
//   node bench/v4/mw-chrome.mjs NAME LAYOUT CHARTS COLS SECS     LAYOUT: win1 | win2 | tabs2
import { spawn, execFile } from 'node:child_process'; import { promisify } from 'node:util';
import fs from 'node:fs'; import path from 'node:path'; import net from 'node:net';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';
const exec = promisify(execFile);
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const RAW = path.join(ROOT, 'results/v4/raw');
const [NAME, LAYOUT, CH, COLS, SECS] = process.argv.slice(2); const charts = +CH, cols = +COLS, secs = +SECS;
const sleep = ms => new Promise(r => setTimeout(r, ms));
const port = 7100 + Math.floor(Math.random() * 500);
const dir = path.join(ROOT, 'out/sts-web');
const srv = spawn('dotnet', [path.join(dir, 'Sts.Web.dll'), '--urls', 'http://127.0.0.1:' + port], { cwd: dir, env: { ...process.env, STS_RESULTS: RAW, STS_DATA: '/tmp/sts-web-mw-' + port, Logging__LogLevel__Default: 'Warning' }, stdio: ['ignore', 'pipe', 'pipe'] });
let slog = ''; srv.stdout.on('data', d => slog += d); srv.stderr.on('data', d => slog += d);
for (let i = 0; i < 200; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await sleep(100); } }
async function ps() { const { stdout } = await exec('/bin/ps', ['-axo', 'pid=,ppid=,rss=,time=,command='], { maxBuffer: 32 << 20 }); return stdout.split('\n').map(l => l.trim().match(/^(\d+)\s+(\d+)\s+(\d+)\s+(\S+)\s+(.*)$/)).filter(Boolean).map(m => { const c = m[4].split(':').map(Number); return { pid: +m[1], ppid: +m[2], rssMB: +m[3] / 1024, cpuS: c.length === 2 ? c[0] * 60 + c[1] : c[0] * 3600 + c[1] * 60 + c[2], cmd: m[5] }; }); }
const samples = []; let run = true;
(async () => { while (run) { try { const all = await ps(); const ids = new Set(all.filter(p => p.ppid === process.pid && /Chrome/i.test(p.cmd)).map(p => p.pid)); let grew = true; while (grew) { grew = false; for (const p of all) if (!ids.has(p.pid) && ids.has(p.ppid)) { ids.add(p.pid); grew = true; } }
  const P = {}; for (const p of all) { if (p.pid === srv.pid) P[p.pid] = { k: 'server', rssMB: p.rssMB, cpuS: p.cpuS }; else if (ids.has(p.pid)) P[p.pid] = { k: /--type=renderer/.test(p.cmd) ? 'renderer' : /--type=gpu/.test(p.cmd) ? 'gpu' : 'browser', rssMB: p.rssMB, cpuS: p.cpuS }; }
  samples.push({ t: Date.now(), P }); } catch { } await sleep(1000); } })();
const W = 1470, H = 895;
const browser = await chromium.launch({ channel: 'chrome', headless: false, args: ['--enable-precise-memory-info', '--disable-features=CalculateNativeWinOcclusion'] });
const pages = []; const nwin = LAYOUT === 'win1' ? 1 : 2;
const url = i => 'http://127.0.0.1:' + port + '/mwb?charts=' + charts + '&cols=' + cols + '&ind=4&sym=diff&secs=' + secs + '&offset=' + i * charts + '&wait=0&name=' + NAME + '&win=c' + i;
if (LAYOUT === 'tabs2') {
  const ctx = await browser.newContext({ viewport: { width: W, height: H }, deviceScaleFactor: 2 });
  for (let i = 0; i < 2; i++) { const p = await ctx.newPage(); await p.goto(url(i)); pages.push(p); }
  await pages[1].bringToFront();   // tab 0 is in the background
} else {
  for (let i = 0; i < nwin; i++) {
    const ctx = await browser.newContext({ viewport: { width: Math.floor(W / nwin), height: H }, deviceScaleFactor: 2 });
    const p = await ctx.newPage(); await p.goto(url(i)); pages.push(p);
  }
}
const t0 = Date.now(); let titles = [];
while (Date.now() - t0 < (secs + 90) * 1000) { titles = await Promise.all(pages.map(p => p.title().catch(() => ''))); if (titles.every(t => /MW_DONE|MW_ERROR/.test(t))) break; await sleep(500); }
const heaps = await Promise.all(pages.map(p => p.evaluate(() => performance.memory ? performance.memory.usedJSHeapSize : null).catch(() => null)));
const tEnd = Date.now();
run = false; await sleep(1100); await browser.close(); srv.kill('SIGTERM');
fs.writeFileSync(path.join(RAW, NAME + '.chrome.json'), JSON.stringify({ name: NAME, layout: LAYOUT, charts, cols, secs, titles, heaps, t0, tEnd, samples, serverLog: slog.slice(-3000) }));
console.log(JSON.stringify({ name: NAME, titles, heaps }));
process.exit(0);
