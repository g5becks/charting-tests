// Blazor Web App (Interactive Server + Interactive WebAssembly) tests through a latency proxy.
//   node bench/web-driver.mjs --test islands|nested|outage --lib scottplot --latency 50 (one-way ms) --name NAME
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import net from 'node:net';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results', 'v2', 'raw'); fs.mkdirSync(RAW, { recursive: true });
const args = Object.fromEntries(process.argv.slice(2).reduce((a, x, i, arr) => (x.startsWith('--') ? a.concat([[x.slice(2), arr[i + 1] ?? '1']]) : a), []));
const sleep = ms => new Promise(r => setTimeout(r, ms));
const port = 5300 + Math.floor(Math.random() * 600), oneWay = +(args.latency || 0);
const srv = spawn('dotnet', [path.join(ROOT, 'out/web/Fin.Web.dll'), '--urls', 'http://127.0.0.1:' + port], { cwd: path.join(ROOT, 'out/web'), env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Production', Logging__LogLevel__Default: 'Warning' }, stdio: ['ignore', 'pipe', 'pipe'] });
let srvLog = ''; srv.stdout.on('data', d => srvLog += d); srv.stderr.on('data', d => srvLog += d);
for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await sleep(100); } }
let up = true; const sockets = new Set();
const proxy = net.createServer(c => {
  if (!up) { c.destroy(); return; }
  const u = net.connect(port, '127.0.0.1'); c.setNoDelay(true); u.setNoDelay(true); sockets.add(c); sockets.add(u);
  const pipe = (a, b) => a.on('data', d => oneWay ? setTimeout(() => b.write(d), oneWay) : b.write(d));
  pipe(c, u); pipe(u, c);
  const end = () => { c.destroy(); u.destroy(); sockets.delete(c); sockets.delete(u); };
  c.on('error', end); u.on('error', end); c.on('close', end); u.on('close', end);
});
await new Promise(r => proxy.listen(0, '127.0.0.1', r));
const base = 'http://127.0.0.1:' + proxy.address().port;
const browser = await chromium.launch({ channel: 'chrome', headless: false, args: ['--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding', '--enable-precise-memory-info', '--window-position=40,40', '--window-size=1300,1000'] });
const page = await (await browser.newContext({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 })).newPage();
const log = []; page.on('console', m => { if (log.length < 300) log.push(m.type() + ': ' + m.text().slice(0, 300)); }); page.on('pageerror', e => log.push('pageerror: ' + e.message));
const out = { test: args.test, lib: args.lib, oneWayMs: oneWay, rttMs: oneWay * 2 };
try {
  if (args.test === 'nested') {
    await page.goto(base + '/nested'); await sleep(6000);
    out.errorText = await page.locator('#nest-error').textContent({ timeout: 2000 }).catch(() => null);
    out.serverLog = srvLog.split('\n').filter(l => /render mode|InvalidOperation|Cannot/.test(l)).slice(0, 6);
    out.body = (await page.locator('body').innerText()).slice(0, 600);
  } else if (args.test === 'islands') {
    const t0 = Date.now();
    await page.goto(base + '/islands?bench=1&lib=' + args.lib + (args.extra || ''));
    await page.waitForFunction(() => window.__islandReady === true, null, { timeout: 120000 });
    out.timeToIslandReadyMs = Date.now() - t0;
    await page.waitForFunction(() => document.title === 'BENCH_DONE', null, { timeout: 300000 });
    out.island = JSON.parse(await page.evaluate(() => Object.values(window.__benchResults)[0]));
    // Server UI -> WASM island state sync: click an Interactive Server button, wait until the island has loaded the symbol
    const ws0 = await page.evaluate(() => ({ ...window.__ws }));
    const s0 = Date.now();
    await page.click('#sym-NVDA');
    await page.waitForFunction(() => window.__islandSymbol === 'NVDA', null, { timeout: 60000 });
    out.serverUiToIslandMs = Date.now() - s0;
    const ws1 = await page.evaluate(() => ({ ...window.__ws }));
    out.symbolSwitchWsBytes = { in: ws1.inBytes - ws0.inBytes, out: ws1.outBytes - ws0.outBytes };
    out.wsTotals = ws1;
  } else if (args.test === 'outage') {
    await page.goto(base + '/islands?lib=' + args.lib);
    await page.waitForFunction(() => window.__islandReady === true, null, { timeout: 120000 });
    await sleep(1000);
    const box = await page.locator('canvas').first().boundingBox();
    const shot = async () => (await page.locator('canvas').first().screenshot()).toString('base64');
    up = false; for (const s of sockets) s.destroy();   // drop the network: Blazor Server circuit + SignalR hub lose their connections
    await sleep(1500);
    const before = await shot();
    const tDrag = Date.now();
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 3); await page.mouse.down();
    for (let i = 0; i < 10; i++) await page.mouse.move(box.x + box.width / 2 - i * 20, box.y + box.height / 3);
    await page.mouse.up(); await sleep(300);
    const after = await shot();
    out.chartInteractiveWhileOffline = before !== after;
    out.offlineDragMs = Date.now() - tDrag;
    out.reconnectUiShown = await page.evaluate(() => !!document.querySelector('#components-reconnect-modal, .components-reconnect-show, [id*=reconnect]'));
    await sleep(3000);
    up = true; const tUp = Date.now();
    await page.waitForFunction(() => window.__islandReady === true, null, { timeout: 5000 }).catch(() => { });
    for (let i = 0; i < 60 && !log.some(l => /hub reconnected/.test(l)); i++) await sleep(500);
    out.hubReconnected = log.some(l => /hub reconnected/.test(l));
    out.hubReconnectMs = out.hubReconnected ? Date.now() - tUp : null;
    out.serverCircuitText = (await page.locator('body').innerText()).slice(0, 300);
  }
} catch (e) { out.error = String(e); }
out.log = log.slice(-40);
fs.writeFileSync(path.join(RAW, args.name + '.json'), JSON.stringify(out, null, 1));
await page.screenshot({ path: path.join(RAW, args.name + '.png') }).catch(() => { });
await browser.close(); proxy.close(); srv.kill();
console.log(JSON.stringify({ name: args.name, error: out.error ?? null }));
process.exit(0);
