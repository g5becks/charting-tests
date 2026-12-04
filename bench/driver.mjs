// Runs one scenario in one host and samples OS-level CPU/RSS of every involved process.
//   node bench/driver.mjs --host server|hybrid --path "/bench?lib=lwc&n=10000" --name NAME [--expect PREFIX] [--latency 40] [--timeout 900]
import { spawn, execFile } from 'node:child_process';
import { promisify } from 'node:util';
import fs from 'node:fs';
import path from 'node:path';
import net from 'node:net';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';

const exec = promisify(execFile);
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results', 'raw');
fs.mkdirSync(RAW, { recursive: true });

const args = Object.fromEntries(process.argv.slice(2).reduce((a, x, i, arr) => (x.startsWith('--') ? a.concat([[x.slice(2), arr[i + 1]]]) : a), []));
const host = args.host, pagePath = args.path, name = args.name, latency = +(args.latency || 0), timeoutS = +(args.timeout || 900);
const sleep = ms => new Promise(r => setTimeout(r, ms));

// ---------------- process sampling ----------------
const parseCpu = s => { const p = s.split(':').map(Number); return p.length === 2 ? p[0] * 60 + p[1] : p[0] * 3600 + p[1] * 60 + p[2]; };
const parseEtime = s => { let d = 0; if (s.includes('-')) { const [dd, r] = s.split('-'); d = +dd * 86400; s = r; } const p = s.split(':').map(Number); return d + (p.length === 3 ? p[0] * 3600 + p[1] * 60 + p[2] : p[0] * 60 + p[1]); };
async function psAll() {
  const { stdout } = await exec('ps', ['-axo', 'pid=,ppid=,rss=,time=,etime=,command='], { maxBuffer: 32 << 20 });
  const now = Date.now();
  return stdout.split('\n').filter(Boolean).map(l => {
    const m = l.trim().match(/^(\d+)\s+(\d+)\s+(\d+)\s+(\S+)\s+(\S+)\s+(.*)$/);
    return m && { pid: +m[1], ppid: +m[2], rssKB: +m[3], cpuS: parseCpu(m[4]), startMs: now - parseEtime(m[5]) * 1000, cmd: m[6] };
  }).filter(Boolean);
}
function classifyChrome(p) {
  if (/--type=renderer/.test(p.cmd)) return 'renderer';
  if (/--type=gpu-process/.test(p.cmd)) return 'gpu';
  if (/--type=/.test(p.cmd)) return 'browserOther';
  return 'browserMain';
}
function startSampler(select) {
  const samples = []; let run = true;
  (async () => { while (run) { try { const ps = await psAll(); const t = Date.now(); const groups = {}; const pids = {};
    for (const [p, g] of select(ps)) { const G = groups[g] ??= { rssKB: 0, cpuS: 0, n: 0 }; G.rssKB += p.rssKB; G.cpuS += p.cpuS; G.n++; (pids[g] ??= []).push(p.pid); }
    samples.push({ t, groups, pids }); } catch (e) { } await sleep(200); } })();
  return { samples, stop: () => { run = false; } };
}

// ---------------- latency proxy (adds one-way delay in both directions) ----------------
function startProxy(targetPort, oneWayMs) {
  return new Promise(resolve => {
    const srv = net.createServer(c => {
      const u = net.connect(targetPort, '127.0.0.1');
      c.setNoDelay(true); u.setNoDelay(true);
      const pipe = (a, b) => a.on('data', d => oneWayMs ? setTimeout(() => b.write(d), oneWayMs) : b.write(d));
      pipe(c, u); pipe(u, c);
      const end = () => { c.destroy(); u.destroy(); };
      c.on('error', end); u.on('error', end); c.on('close', end); u.on('close', end);
    });
    srv.listen(0, '127.0.0.1', () => resolve(srv));
  });
}

// ---------------- server host ----------------
async function runServer() {
  const port = 5100 + Math.floor(Math.random() * 800);
  const srvProc = spawn('dotnet', [path.join(ROOT, 'out/server/ChartEval.Server.dll'), '--urls', 'http://127.0.0.1:' + port], {
    cwd: path.join(ROOT, 'out/server'), env: { ...process.env, CHARTEVAL_RESULTS: RAW, ASPNETCORE_ENVIRONMENT: 'Production', Logging__LogLevel__Default: 'Warning' }, stdio: ['ignore', 'pipe', 'pipe'] });
  let srvLog = ''; srvProc.stdout.on('data', d => srvLog += d); srvProc.stderr.on('data', d => srvLog += d);
  for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await sleep(100); } }
  const proxy = await startProxy(port, latency);
  const url = 'http://127.0.0.1:' + proxy.address().port + pagePath;
  const browser = await chromium.launch({ channel: 'chrome', headless: false,
    args: ['--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding', '--disable-background-timer-throttling', '--enable-precise-memory-info', '--window-position=40,40', '--window-size=1300,1000'] });
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 });
  const page = await ctx.newPage();
  const consoleLog = []; page.on('console', m => { if (consoleLog.length < 300) consoleLog.push(m.type() + ': ' + m.text().slice(0, 500)); });
  page.on('pageerror', e => consoleLog.push('pageerror: ' + e.message));
  page.on('requestfailed', r => consoleLog.push('requestfailed: ' + r.url().slice(0, 150) + ' ' + r.failure()?.errorText));
  const nodePid = process.pid;
  const sampler = startSampler(ps => {
    const out = [[ps.find(p => p.pid === srvProc.pid), 'server']].filter(x => x[0]);
    const main = ps.filter(p => p.ppid === nodePid && /Google Chrome/.test(p.cmd));
    const ids = new Set(main.map(p => p.pid)); let grew = true;
    while (grew) { grew = false; for (const p of ps) if (!ids.has(p.pid) && ids.has(p.ppid)) { ids.add(p.pid); grew = true; } }
    for (const p of ps) if (ids.has(p.pid)) out.push([p, classifyChrome(p)]);
    return out;
  });
  const t0 = Date.now();
  await page.goto(url, { waitUntil: 'load' });
  let title = '';
  while (Date.now() - t0 < timeoutS * 1000) { title = await page.title().catch(() => ''); if (/_DONE|_ERROR/.test(title)) break; await sleep(500); }
  await sleep(300);
  await page.screenshot({ path: path.join(RAW, name + '.png') }).catch(() => { });
  sampler.stop();
  await browser.close(); proxy.close(); srvProc.kill('SIGTERM');
  fs.writeFileSync(path.join(RAW, name + '.proc.json'), JSON.stringify({ host, name, url: pagePath, latencyOneWayMs: latency, title, elapsedMs: Date.now() - t0, consoleLog, serverLog: srvLog.slice(0, 20000), samples: sampler.samples }));
  return title;
}

// ---------------- hybrid host ----------------
async function runHybrid() {
  const launchMs = Date.now();
  const before = new Set((await psAll()).map(p => p.pid));
  const app = spawn('dotnet', [path.join(ROOT, 'out/hybrid/ChartEval.Hybrid.dll')], {
    cwd: path.join(ROOT, 'out/hybrid'),
    env: { ...process.env, CHARTEVAL_RESULTS: RAW, CHARTEVAL_START: pagePath, CHARTEVAL_EXIT: '1' }, stdio: ['ignore', 'pipe', 'pipe'] });
  let log = ''; app.stdout.on('data', d => log += d); app.stderr.on('data', d => log += d);
  const sampler = startSampler(ps => {
    const out = [];
    for (const p of ps) {
      if (p.pid === app.pid) out.push([p, 'app']);
      else if (!before.has(p.pid) && p.startMs >= launchMs - 1500 && /com\.apple\.WebKit\.(WebContent|GPU|Networking)/.test(p.cmd))
        out.push([p, /WebContent/.test(p.cmd) ? 'webcontent' : /GPU/.test(p.cmd) ? 'webkitGpu' : 'webkitNet']);
    }
    return out;
  });
  const exited = new Promise(r => app.on('exit', code => r(code)));
  const prefix = args.expect || name;
  const resultFile = () => fs.readdirSync(RAW).find(f => f.startsWith(prefix) && f.endsWith('.json') && !f.endsWith('.proc.json') && fs.statSync(path.join(RAW, f)).mtimeMs >= launchMs);
  let shot = false, code = null;
  const t0 = Date.now();
  while (Date.now() - t0 < timeoutS * 1000) {
    if (!shot && resultFile()) {
      shot = true;
      await exec('screencapture', ['-x', '-R', '40,40,1300,1000', path.join(RAW, name + '.png')]).catch(e => log += '\nscreencapture failed: ' + e);
    }
    const r = await Promise.race([exited, sleep(250).then(() => undefined)]);
    if (r !== undefined) { code = r; break; }
  }
  if (code === null) { app.kill('SIGKILL'); log += '\nKILLED (timeout)'; }
  sampler.stop();
  fs.writeFileSync(path.join(RAW, name + '.proc.json'), JSON.stringify({ host, name, url: pagePath, exitCode: code, elapsedMs: Date.now() - t0, log: log.slice(-6000), samples: sampler.samples }));
  return code;
}

const r = host === 'server' ? await runServer() : await runHybrid();
console.log(JSON.stringify({ name, result: r }));
