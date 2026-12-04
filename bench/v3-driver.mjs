// v3 driver: one benchmark run in one host, with OS-level process sampling (CPU, RSS) of every involved process.
//   node bench/v3-driver.mjs --host web|photino|maui --path "/bench3?lib=lwc&n=10000" --name NAME [--latency 50 (one-way ms)] [--browser chrome|webkit] [--timeout 600]
import { spawn, execFile } from 'node:child_process';
import { promisify } from 'node:util';
import fs from 'node:fs'; import path from 'node:path'; import net from 'node:net'; import os from 'node:os';
import { fileURLToPath } from 'node:url';
import { chromium, webkit } from 'playwright-core';
const exec = promisify(execFile);
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results', 'v3', 'raw'); fs.mkdirSync(RAW, { recursive: true });
const argv = process.argv.slice(2), args = {}; for (let i = 0; i < argv.length; i += 2) args[argv[i].slice(2)] = argv[i + 1];
const host = args.host || 'web', name = args.name, latency = +(args.latency || 0), timeoutS = +(args.timeout || 600);
const sep = args.path.includes('?') ? '&' : '?'; const pagePath = args.path + sep + 'name=' + encodeURIComponent(name);
const sleep = ms => new Promise(r => setTimeout(r, ms));
const parseCpu = s => { const p = s.split(':').map(Number); return p.length === 2 ? p[0] * 60 + p[1] : p[0] * 3600 + p[1] * 60 + p[2]; };
const parseEt = s => { let d = 0; if (s.includes('-')) { const [a, b] = s.split('-'); d = +a * 86400; s = b; } const p = s.split(':').map(Number); return d + (p.length === 3 ? p[0] * 3600 + p[1] * 60 + p[2] : p[0] * 60 + p[1]); };
async function ps() {
  const { stdout } = await exec('/bin/ps', ['-axo', 'pid=,ppid=,rss=,time=,etime=,command='], { maxBuffer: 32 << 20 }); const now = Date.now();
  return stdout.split('\n').filter(Boolean).map(l => { const m = l.trim().match(/^(\d+)\s+(\d+)\s+(\d+)\s+(\S+)\s+(\S+)\s+(.*)$/); return m && { pid: +m[1], ppid: +m[2], rssKB: +m[3], cpuS: parseCpu(m[4]), startMs: now - parseEt(m[5]) * 1000, cmd: m[6] }; }).filter(Boolean);
}
function sampler(select) {
  const samples = []; let run = true;
  (async () => { while (run) { try { const all = await ps(); const g = {}; for (const [p, k] of select(all)) { const G = g[k] ??= { rssKB: 0, cpuS: 0, n: 0 }; G.rssKB += p.rssKB; G.cpuS += p.cpuS; G.n++; } samples.push({ t: Date.now(), groups: g }); } catch { } await sleep(250); } })();
  return { samples, stop: () => { run = false; } };
}
async function waitPort(port) { for (let i = 0; i < 200; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); return; } catch { await sleep(100); } } throw new Error('port ' + port); }
function proxy(target, oneWay, kbps) {
  const ctl = { up: true, sockets: new Set() };
  const bytesPerMs = kbps ? kbps / 8 : 0;   // kbit/s -> bytes/ms
  const srv = net.createServer(c => {
    if (!ctl.up) { c.destroy(); return; }
    const u = net.connect(target, '127.0.0.1'); c.setNoDelay(true); u.setNoDelay(true); ctl.sockets.add(c); ctl.sockets.add(u);
    // FIFO per direction. (The v3 version used one setTimeout per chunk with a fractional delay; Node truncates
    // non-integer delays, so chunks due in the same millisecond could be written out of order -> corrupted streams.)
    const pipe = (a, b) => { let free = 0, chain = Promise.resolve(); a.on('data', d => {
      if (!bytesPerMs && !oneWay) { b.write(d); return; }
      const now = Date.now(); free = Math.max(free, now) + (bytesPerMs ? d.length / bytesPerMs : 0); const due = free + oneWay;
      chain = chain.then(() => new Promise(r => setTimeout(() => { b.write(d); r(); }, Math.max(0, due - Date.now()))));
    }); };
    pipe(c, u); pipe(u, c);
    const end = () => { c.destroy(); u.destroy(); ctl.sockets.delete(c); ctl.sockets.delete(u); };
    c.on('error', end); u.on('error', end); c.on('close', end); u.on('close', end);
  });
  return new Promise(r => srv.listen(0, '127.0.0.1', () => r({ srv, ctl, port: srv.address().port })));
}
const result = { host, name, path: pagePath, latencyOneWayMs: latency, kbps: +(args.kbps || 0), startedAt: new Date().toISOString(), launchEpochMs: Date.now() };

async function runWeb() {
  const port = 6300 + Math.floor(Math.random() * 600);
  const dir = path.join(ROOT, 'out/sts-web');
  const srv = spawn('dotnet', [path.join(dir, 'Sts.Web.dll'), '--urls', 'http://127.0.0.1:' + port], { cwd: dir, env: { ...process.env, STS_RESULTS: RAW, ASPNETCORE_ENVIRONMENT: 'Production', Logging__LogLevel__Default: 'Warning' }, stdio: ['ignore', 'pipe', 'pipe'] });
  let log = ''; srv.stdout.on('data', d => log += d); srv.stderr.on('data', d => log += d);
  await waitPort(port);
  const px = await proxy(port, latency, +(args.kbps || 0));
  const wk = args.browser === 'webkit';
  const browser = wk ? await webkit.launch({ headless: false }) : await chromium.launch({ channel: 'chrome', headless: false,
    args: ['--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding', '--disable-background-timer-throttling', '--enable-precise-memory-info', '--window-position=20,20', '--window-size=1540,800'] });
  const ctx = await browser.newContext({ viewport: { width: 1520, height: 740 }, deviceScaleFactor: 2 });
  const page = await ctx.newPage();
  const consoleLog = []; page.on('console', m => { if (consoleLog.length < 200 && m.type() !== 'debug') consoleLog.push(m.type() + ': ' + m.text().slice(0, 400)); }); page.on('pageerror', e => consoleLog.push('pageerror: ' + e.message));
  const nodePid = process.pid;
  const smp = sampler(all => {
    const out = []; const s = all.find(p => p.pid === srv.pid); if (s) out.push([s, 'server']);
    const ids = new Set(all.filter(p => p.ppid === nodePid && /Chrome|WebKit|webkit|Playwright/i.test(p.cmd)).map(p => p.pid)); let grew = true;
    while (grew) { grew = false; for (const p of all) if (!ids.has(p.pid) && ids.has(p.ppid)) { ids.add(p.pid); grew = true; } }
    for (const p of all) if (ids.has(p.pid)) out.push([p, /--type=renderer|WebContent/.test(p.cmd) ? 'renderer' : /--type=gpu|GPU/.test(p.cmd) ? 'gpu' : 'browserOther']);
    return out;
  });
  const t0 = Date.now();
  await page.goto('http://127.0.0.1:' + px.port + pagePath, { waitUntil: 'load', timeout: 120000 });
  let title = '';
  while (Date.now() - t0 < timeoutS * 1000) { title = await page.title().catch(() => ''); if (/BENCH_DONE|BENCH_ERROR/.test(title)) break; await sleep(400); }
  await page.screenshot({ path: path.join(RAW, name + '.png') }).catch(() => { });
  smp.stop(); await browser.close(); px.srv.close(); srv.kill('SIGTERM');
  Object.assign(result, { title, elapsedMs: Date.now() - t0, consoleLog, serverLog: log.slice(-8000), samples: smp.samples, browser: wk ? 'playwright-webkit' : 'chrome' });
}

async function runDesktop(kind) {
  const before = new Set((await ps()).map(p => p.pid)); const launch = Date.now();
  const env = { STS_START: pagePath, STS_RESULTS: RAW, STS_EXIT: '1' };
  let child, appMatch;
  if (kind === 'photino') {
    const dir = path.join(ROOT, 'out/sts-photino');
    child = spawn(path.join(dir, 'Sts.Photino'), [], { cwd: dir, env: { ...process.env, ...env }, stdio: ['ignore', 'pipe', 'pipe'] });
    appMatch = p => p.pid === child.pid;
  } else {
    const app = args.app || path.join(ROOT, 'out/sts-maui/StsHybrid.app');
    fs.rmSync(path.join(os.homedir(), 'Library/Saved Application State/dev.sts.hybrid.savedState'), { recursive: true, force: true });
    child = spawn('open', ['-W', '-n', '-F', ...Object.entries(env).flatMap(([k, v]) => ['--env', k + '=' + v]), '--stdout', path.join(RAW, name + '.log'), '--stderr', path.join(RAW, name + '.log'), app], { stdio: 'ignore' });
    appMatch = p => p.cmd.includes('StsHybrid.app/Contents/MacOS');
  }
  let log = ''; child.stdout?.on('data', d => log += d); child.stderr?.on('data', d => log += d);
  const smp = sampler(all => {
    const out = [];
    for (const p of all) {
      if (before.has(p.pid)) continue;
      if (appMatch(p)) out.push([p, 'app']);
      else if (p.startMs >= launch - 1500 && /com\.apple\.WebKit\.(WebContent|GPU|Networking)/.test(p.cmd)) out.push([p, /WebContent/.test(p.cmd) ? 'webcontent' : /GPU/.test(p.cmd) ? 'webkitGpu' : 'webkitNet']);
    }
    return out;
  });
  const exited = new Promise(r => child.on('exit', c => r(c)));
  const resFile = path.join(RAW, (args.expect || name) + '.json'); let shot = false, code = null;
  while (Date.now() - launch < timeoutS * 1000) {
    if (!shot && fs.existsSync(resFile) && fs.statSync(resFile).mtimeMs >= launch) { shot = true; await exec('screencapture', ['-x', path.join(RAW, name + '.png')]).catch(() => { }); }
    const r = await Promise.race([exited, sleep(250).then(() => undefined)]); if (r !== undefined) { code = r; break; }
  }
  if (code === null) { try { child.kill('SIGKILL'); } catch { } if (kind === 'maui') await exec('pkill', ['-f', 'StsHybrid.app/Contents/MacOS']).catch(() => { }); log += '\nKILLED (timeout)'; }
  smp.stop();
  Object.assign(result, { exitCode: code, elapsedMs: Date.now() - launch, log: log.slice(-6000), samples: smp.samples, title: fs.existsSync(resFile) ? 'BENCH_DONE' : 'NO_RESULT' });
}

if (host === 'web') await runWeb(); else await runDesktop(host);
fs.writeFileSync(path.join(RAW, name + '.proc.json'), JSON.stringify(result));
console.log(JSON.stringify({ name, title: result.title, elapsedMs: result.elapsedMs }));
process.exit(0);
