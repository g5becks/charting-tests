// Quick feasibility check: start Sts.Web, open the workspace per library, screenshot, collect console errors.
import { spawn } from 'node:child_process';
import net from 'node:net'; import path from 'node:path'; import fs from 'node:fs'; import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const OUT = path.join(ROOT, 'results/v3/raw'); fs.mkdirSync(OUT, { recursive: true });
const args = Object.fromEntries(process.argv.slice(2).reduce((a, x, i, arr) => (x.startsWith('--') ? a.concat([[x.slice(2), arr[i + 1] ?? '1']]) : a), []));
const port = 6100 + Math.floor(Math.random() * 500);
const dll = args.dll || path.join(ROOT, 'out/sts-web/Sts.Web.dll');
const srv = spawn('dotnet', [dll, '--urls', 'http://127.0.0.1:' + port], { cwd: path.dirname(dll), env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Production', Logging__LogLevel__Default: 'Warning' }, stdio: ['ignore', 'pipe', 'pipe'] });
let log = ''; srv.stdout.on('data', d => log += d); srv.stderr.on('data', d => log += d);
for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await new Promise(r => setTimeout(r, 100)); } }
const b = await chromium.launch({ channel: 'chrome', headless: !args.headed });
const p = await b.newPage({ viewport: { width: 1400, height: 900 }, deviceScaleFactor: 2 });
const errs = []; p.on('console', m => { if (m.type() === 'error' || m.type() === 'warning') errs.push(m.type() + ': ' + m.text().slice(0, 300)); }); p.on('pageerror', e => errs.push('pageerror: ' + e.message));
const libs = (args.libs || 'lwc,uplot,kline').split(',');
const out = {};
for (const lib of libs) {
  errs.length = 0;
  await p.goto('http://127.0.0.1:' + port + '/?lib=' + lib + '&layout=' + (args.layout || 1) + '&hz=' + (args.hz || 2));
  await p.waitForTimeout(+(args.wait || 5000));
  out[lib] = { canvases: await p.evaluate(() => document.querySelectorAll('canvas').length), errors: [...errs] };
  await p.screenshot({ path: path.join(OUT, 'smoke_' + lib + (args.tag || '') + '.png') });
}
console.log(JSON.stringify(out, null, 1));
console.log('SERVER LOG:', log.slice(-3000));
await b.close(); srv.kill();
process.exit(0);
