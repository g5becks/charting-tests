import { spawn } from 'node:child_process'; import { chromium } from 'playwright-core'; import path from 'node:path'; import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const port = 7700 + Math.floor(Math.random() * 100);
const srv = spawn('node', [path.join(ROOT, 'bench/static-server.mjs'), process.argv[2], String(port)], { stdio: 'ignore' });
await new Promise(r => setTimeout(r, 500));
const b = await chromium.launch({ channel: 'chrome', headless: false }); const p = await b.newPage({ viewport: { width: 1280, height: 800 } });
await p.goto('http://127.0.0.1:' + port + '/index.html'); await p.waitForFunction(() => document.title === 'DONE', null, { timeout: 120000 });
console.log(JSON.stringify(await p.evaluate(() => window.__res)));
await b.close(); srv.kill(); process.exit(0);
