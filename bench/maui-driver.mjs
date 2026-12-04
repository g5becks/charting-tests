// Launch the Release Mac Catalyst app (LaunchServices, fresh) with a start route; sample CPU/RSS of the app and its WebKit XPC processes.
//   node bench/maui-driver.mjs --path "/bench?lib=scottplot&n=10000" --name NAME [--env K=V] [--timeout 600]
import { spawn, execFile } from 'node:child_process';
import { promisify } from 'node:util';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';
const exec = promisify(execFile);
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results', 'v2', 'raw'); fs.mkdirSync(RAW, { recursive: true });
const argv = process.argv.slice(2); const args = {}; const envs = [];
for (let i = 0; i < argv.length; i += 2) { if (argv[i] === '--env') envs.push(argv[i + 1]); else args[argv[i].slice(2)] = argv[i + 1]; }
const APP = args.app || path.join(ROOT, 'src/Fin.Maui/bin/Release/net11.0-maccatalyst/maccatalyst-arm64/AgentXCharts.app');
const sleep = ms => new Promise(r => setTimeout(r, ms));
const parseCpu = s => { const p = s.split(':').map(Number); return p.length === 2 ? p[0] * 60 + p[1] : p[0] * 3600 + p[1] * 60 + p[2]; };
const parseEt = s => { let d = 0; if (s.includes('-')) { const [a, b] = s.split('-'); d = +a * 86400; s = b; } const p = s.split(':').map(Number); return d + (p.length === 3 ? p[0] * 3600 + p[1] * 60 + p[2] : p[0] * 60 + p[1]); };
async function ps() {
  const { stdout } = await exec('/bin/ps', ['-axo', 'pid=,rss=,time=,etime=,command='], { maxBuffer: 32 << 20 }); const now = Date.now();
  return stdout.split('\n').filter(Boolean).map(l => { const m = l.trim().match(/^(\d+)\s+(\d+)\s+(\S+)\s+(\S+)\s+(.*)$/); return m && { pid: +m[1], rssKB: +m[2], cpuS: parseCpu(m[3]), startMs: now - parseEt(m[4]) * 1000, cmd: m[5] }; }).filter(Boolean);
}
fs.rmSync(path.join(os.homedir(), 'Library/Saved Application State/dev.charteval.fin.maui.savedState'), { recursive: true, force: true });
const before = new Set((await ps()).map(p => p.pid));
const launch = Date.now();
const log = path.join(RAW, args.name + '.log');
const openArgs = ['-W', '-n', '-F', '--env', 'CHARTEVAL_START=' + args.path, '--env', 'CHARTEVAL_RESULTS=' + RAW, '--env', 'CHARTEVAL_EXIT=1', ...envs.flatMap(e => ['--env', e]), '--stdout', log, '--stderr', log, APP];
const opener = spawn('open', openArgs, { stdio: 'ignore' });
const done = new Promise(r => opener.on('exit', r));
const samples = []; let finished = false; done.then(() => finished = true);
let appPid = null;
while (!finished && Date.now() - launch < (+args.timeout || 600) * 1000) {
  try {
    const all = await ps(); const g = {};
    for (const p of all) {
      if (before.has(p.pid)) continue;
      let k = null;
      if (p.cmd.includes('AgentXCharts.app/Contents/MacOS')) { k = 'app'; appPid = p.pid; }
      else if (p.startMs >= launch - 1000 && /iOSSupport.*com\.apple\.WebKit\.(WebContent|GPU|Networking)/.test(p.cmd)) k = /WebContent/.test(p.cmd) ? 'webcontent' : /GPU/.test(p.cmd) ? 'webkitGpu' : 'webkitNet';
      if (!k) continue; const G = g[k] ??= { rssKB: 0, cpuS: 0 }; G.rssKB += p.rssKB; G.cpuS += p.cpuS;
    }
    samples.push({ t: Date.now(), groups: g });
  } catch { }
  await sleep(250);
}
if (!finished) { try { await exec('pkill', ['-f', 'AgentXCharts.app/Contents/MacOS']); } catch { } }
fs.writeFileSync(path.join(RAW, args.name + '.proc.json'), JSON.stringify({ name: args.name, path: args.path, envs, launchEpochMs: launch, wallMs: Date.now() - launch, timedOut: !finished, samples }));
console.log(JSON.stringify({ name: args.name, timedOut: !finished, wallMs: Date.now() - launch }));
