import { spawn } from 'node:child_process';
import net from 'node:net'; import path from 'node:path'; import fs from 'node:fs'; import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const port = 6700 + Math.floor(Math.random() * 200);
const dll = path.join(ROOT, 'out/sts-web/Sts.Web.dll');
const srv = spawn('dotnet', [dll, '--urls', 'http://127.0.0.1:' + port], { cwd: path.dirname(dll), env: { ...process.env, Logging__LogLevel__Default: 'Warning' }, stdio: 'ignore' });
for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await new Promise(r => setTimeout(r, 100)); } }
const b = await chromium.launch({ channel: 'chrome', headless: true });
const p = await b.newPage({ viewport: { width: 1400, height: 900 } });
await p.goto('http://127.0.0.1:' + port + '/?lib=' + (process.argv[2] || 'lwc'));
await p.waitForTimeout(4000);
const r = await p.evaluate(() => {
  const out = []; let el = document.querySelector('.sts-chart');
  while (el && el !== document.body) { const cs = getComputedStyle(el); out.push(el.tagName + '.' + (el.className?.baseVal ?? el.className).toString().slice(0, 80) + ' ' + el.clientWidth + 'x' + el.clientHeight + ' disp=' + cs.display + ' flex=' + cs.flex + ' pos=' + cs.position + ' style=' + (el.getAttribute('style') || '').slice(0, 80)); el = el.parentElement; }
  return out;
});
console.log(r.join('\n'));
await b.close(); srv.kill(); process.exit(0);
