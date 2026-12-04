// Real Safari via safaridriver (WebDriver). Requires "Allow Remote Automation" (Safari > Develop) / safaridriver --enable.
//   node bench/v3-safari.mjs --lib lwc --path "/bench3?..." --name NAME
import { spawn } from 'node:child_process'; import net from 'node:net'; import path from 'node:path'; import fs from 'node:fs'; import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..'); const RAW = path.join(ROOT, 'results/v3/raw');
const argv = process.argv.slice(2), args = {}; for (let i = 0; i < argv.length; i += 2) args[argv[i].slice(2)] = argv[i + 1];
const sleep = ms => new Promise(r => setTimeout(r, ms));
const port = 7300 + Math.floor(Math.random() * 300), dport = 4444 + Math.floor(Math.random() * 50), dir = path.join(ROOT, 'out/sts-web');
const srv = spawn('dotnet', [path.join(dir, 'Sts.Web.dll'), '--urls', 'http://127.0.0.1:' + port], { cwd: dir, env: { ...process.env, STS_RESULTS: RAW, Logging__LogLevel__Default: 'Warning' }, stdio: 'ignore' });
const drv = spawn('safaridriver', ['-p', String(dport)], { stdio: 'ignore' });
await sleep(1500);
const wd = async (method, p, body) => { const r = await fetch('http://127.0.0.1:' + dport + p, { method, headers: { 'content-type': 'application/json' }, body: body ? JSON.stringify(body) : undefined }); return r.json(); };
let out = { ok: false };
try {
  const s = await wd('POST', '/session', { capabilities: { alwaysMatch: { browserName: 'safari' } } });
  if (!s.value?.sessionId) { out.error = s.value?.message || JSON.stringify(s).slice(0, 400); }
  else {
    const id = s.value.sessionId; out.session = true;
    await wd('POST', '/session/' + id + '/window/rect', { x: 20, y: 20, width: 1540, height: 820 });
    const q = args.path + (args.path.includes('?') ? '&' : '?') + 'name=' + args.name;
    await wd('POST', '/session/' + id + '/url', { url: 'http://127.0.0.1:' + port + q });
    const t0 = Date.now(); let title = '';
    while (Date.now() - t0 < 600000) { title = (await wd('GET', '/session/' + id + '/title')).value; if (/BENCH_DONE|BENCH_ERROR/.test(title)) break; await sleep(500); }
    out.title = title; out.ok = /BENCH_DONE/.test(title);
    await wd('DELETE', '/session/' + id);
  }
} catch (e) { out.error = String(e); }
fs.writeFileSync(path.join(RAW, args.name + '.safari.json'), JSON.stringify(out));
console.log(JSON.stringify(out)); drv.kill(); srv.kill(); process.exit(0);
