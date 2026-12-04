// Functional check: /workspace (whole workspace as Interactive WebAssembly) renders charts; /settings is Interactive Server.
import { spawn } from 'node:child_process';
import net from 'node:net';
import path from 'node:path';
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const port = 5900 + Math.floor(Math.random() * 90);
const srv = spawn('dotnet', [path.join(ROOT, 'out/web/Fin.Web.dll'), '--urls', 'http://127.0.0.1:' + port], { cwd: path.join(ROOT, 'out/web'), stdio: 'ignore', env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Production' } });
for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await new Promise(r => setTimeout(r, 100)); } }
const b = await chromium.launch({ channel: 'chrome', headless: false });
const p = await b.newPage({ viewport: { width: 1280, height: 900 } });
const log = []; p.on('console', m => log.push(m.type() + ': ' + m.text().slice(0, 200)));
const out = {};
for (const lib of ['scottplot', 'livecharts']) {
  await p.goto('http://127.0.0.1:' + port + '/trade?lib=' + lib + (lib === 'livecharts' ? '&lcgpu=0' : ''));
  await p.waitForTimeout(6000);
  out[lib] = await p.evaluate(() => ({ canvases: document.querySelectorAll('canvas').length, nonBlank: [...document.querySelectorAll('canvas')].filter(c => c.width > 0).length, toolbar: !!document.querySelector('.fin-toolbar'), host: document.querySelector('.fin-toolbar .host')?.textContent }));
  await p.selectOption('.fin-toolbar select', 'MSFT').catch(() => { }); await p.waitForTimeout(2000);
  await p.click('text=Dark').catch(() => { }); await p.waitForTimeout(1500);
  out[lib].afterInteraction = await p.evaluate(() => ({ dark: !!document.querySelector('.fin-ws.dark'), canvases: document.querySelectorAll('canvas').length }));
  await p.screenshot({ path: path.join(ROOT, 'results/v2/raw/web_workspace_' + lib + '.png') });
}
await p.goto('http://127.0.0.1:' + port + '/settings'); await p.waitForTimeout(2500);
out.settingsPage = (await p.locator('body').innerText()).slice(0, 200);
out.errors = log.filter(l => /error/i.test(l)).slice(0, 5);
fs.writeFileSync(path.join(ROOT, 'results/v2/raw/web_workspace_check.json'), JSON.stringify(out, null, 1));
console.log(JSON.stringify(out));
await b.close(); srv.kill(); process.exit(0);
