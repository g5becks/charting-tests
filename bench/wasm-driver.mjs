// Runs the shared /bench page of a published WASM app in Chrome (or Playwright WebKit) and collects results + OS samples.
//   node bench/wasm-driver.mjs --dir out/wasm-interp/wwwroot --path "/bench?lib=scottplot&n=10000" --name NAME [--browser chrome|webkit] [--cache warm]
import { spawn, execFile } from 'node:child_process';
import { promisify } from 'node:util';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium, webkit } from 'playwright-core';
const exec = promisify(execFile);
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results', 'v2', 'raw'); fs.mkdirSync(RAW, { recursive: true });
const args = Object.fromEntries(process.argv.slice(2).reduce((a, x, i, arr) => (x.startsWith('--') ? a.concat([[x.slice(2), arr[i + 1] ?? '1']]) : a), []));
const sleep = ms => new Promise(r => setTimeout(r, ms));
const port = 6100 + Math.floor(Math.random() * 800);
const srv = spawn('node', [path.join(ROOT, 'bench/static-server.mjs'), path.resolve(ROOT, args.dir), String(port)].concat(args.coi ? ['--coi'] : []), { stdio: 'ignore' });
await sleep(400);
const parseCpu = s => { const p = s.split(':').map(Number); return p.length === 2 ? p[0] * 60 + p[1] : p[0] * 3600 + p[1] * 60 + p[2]; };
async function sample(rootPid) {
  const { stdout } = await exec('/bin/ps', ['-axo', 'pid=,ppid=,rss=,time=,command='], { maxBuffer: 32 << 20 });
  const ps = stdout.split('\n').filter(Boolean).map(l => { const m = l.trim().match(/^(\d+)\s+(\d+)\s+(\d+)\s+(\S+)\s+(.*)$/); return m && { pid: +m[1], ppid: +m[2], rssKB: +m[3], cpuS: parseCpu(m[4]), cmd: m[5] }; }).filter(Boolean);
  const ids = new Set(ps.filter(p => p.ppid === process.pid && /Chrome|WebKit|Playwright|pw_run/.test(p.cmd)).map(p => p.pid)); let grew = true;
  while (grew) { grew = false; for (const p of ps) if (!ids.has(p.pid) && ids.has(p.ppid)) { ids.add(p.pid); grew = true; } }
  const g = {};
  for (const p of ps) if (ids.has(p.pid)) { const k = /--type=renderer|WebContent/.test(p.cmd) ? 'renderer' : /--type=gpu|GPU/.test(p.cmd) ? 'gpu' : 'browser'; const G = g[k] ??= { rssKB: 0, cpuS: 0 }; G.rssKB += p.rssKB; G.cpuS += p.cpuS; }
  return { t: Date.now(), groups: g };
}
const bt = args.browser === 'webkit' ? webkit : chromium;
const browser = await bt.launch(args.browser === 'webkit' ? { headless: false } : { channel: 'chrome', headless: false,
  args: ['--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding', '--disable-background-timer-throttling', '--enable-precise-memory-info', '--window-position=40,40', '--window-size=1300,1000'] });
const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 });
const page = await ctx.newPage();
const log = []; page.on('console', m => { if (log.length < 200) log.push(m.type() + ': ' + m.text().slice(0, 400)); }); page.on('pageerror', e => log.push('pageerror: ' + e.message));
let bytes = { encoded: 0, decoded: 0, requests: 0 };
page.on('requestfinished', async r => { try { const s = await r.sizes(); bytes.encoded += s.responseBodySize + s.responseHeadersSize; bytes.requests++; } catch { } });
const url = 'http://127.0.0.1:' + port + args.path;
if (args.cache === 'warm') { await page.goto(url.replace('/bench', '/'), { waitUntil: 'load' }); await page.waitForTimeout(4000); bytes = { encoded: 0, decoded: 0, requests: 0 }; }
const samples = []; let run = true;
(async () => { while (run) { try { samples.push(await sample()); } catch { } await sleep(250); } })();
const t0 = Date.now();
await page.goto(url, { waitUntil: 'load' });
let title = '';
while (Date.now() - t0 < (+args.timeout || 600) * 1000) { title = await page.title().catch(() => ''); if (/BENCH_/.test(title)) break; await sleep(300); }
const results = await page.evaluate(() => window.__benchResults || {}).catch(() => ({}));
const nav = await page.evaluate(() => { const n = performance.getEntriesByType('navigation')[0]; return { domContentLoaded: n && n.domContentLoadedEventEnd, load: n && n.loadEventEnd }; }).catch(() => null);
run = false;
for (const [k, v] of Object.entries(results)) fs.writeFileSync(path.join(RAW, k + (args.suffix || '') + '.json'), v);
fs.writeFileSync(path.join(RAW, args.name + '.proc.json'), JSON.stringify({ title, url: args.path, browser: args.browser || 'chrome', elapsedMs: Date.now() - t0, transfer: bytes, nav, log, samples, resultNames: Object.keys(results) }));
await page.screenshot({ path: path.join(RAW, args.name + '.png') }).catch(() => { });
await browser.close(); srv.kill();
console.log(JSON.stringify({ name: args.name, title, results: Object.keys(results), transfer: bytes }));
