import { spawn } from 'node:child_process'; import { chromium } from 'playwright-core';
const [dir, page, out] = process.argv.slice(2); const port = 7800 + Math.floor(Math.random() * 100);
const srv = spawn('node', [new URL('./static-server.mjs', import.meta.url).pathname, dir, String(port)], { stdio: 'ignore' }); await new Promise(r => setTimeout(r, 400));
const b = await chromium.launch({ channel: 'chrome' }); const p = await b.newPage({ viewport: { width: 620, height: 620 } });
await p.goto('http://127.0.0.1:' + port + '/' + page); await p.waitForFunction(() => document.title === 'DONE'); await p.screenshot({ path: out }); await b.close(); srv.kill(); process.exit(0);