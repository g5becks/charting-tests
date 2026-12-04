// N concurrent Interactive Server circuits (one page each, engine-fed charts) from one headless Chromium.
import { chromium } from 'playwright'; import fs from 'node:fs'; import net from 'node:net';
const E = process.env, NAME = E.NAME, N = +(E.CLIENTS || 1), SECS = +(E.SECS || 60);
const sleep = ms => new Promise(r => setTimeout(r, ms));
for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(5000, 'sts-srv', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await sleep(200); } }
const t0 = Date.now(); const out = { name: NAME, circuits: N, secs: SECS, pages: [] };
if (N === 0) { await sleep(SECS * 1000 + 10000); fs.writeFileSync('/results/' + NAME + '.client.json', JSON.stringify(out)); process.exit(0); }
const b = await chromium.launch({ args: ['--disable-renderer-backgrounding', '--disable-background-timer-throttling', '--disable-backgrounding-occluded-windows'] });
const pages = [];
for (let i = 0; i < N; i++) {
  const ctx = await b.newContext({ viewport: { width: 640, height: 400 }, deviceScaleFactor: 1 });
  const p = await ctx.newPage(); const errs = []; p.on('pageerror', e => errs.push(e.message));
  const url = 'http://sts-srv:5000' + E.PATHQ + '&secs=' + SECS + '&offset=' + i + '&name=' + NAME + '&win=p' + i;
  const s = Date.now(); await p.goto(url, { waitUntil: 'load', timeout: 120000 }).catch(e => errs.push(String(e)));
  pages.push({ p, errs, opened: Date.now() - t0, gotoMs: Date.now() - s });
  await sleep(150);   // staggered arrival
}
out.allOpenedMs = Date.now() - t0;
while (Date.now() - t0 < (SECS + 150) * 1000) { const t = await Promise.all(pages.map(x => x.p.title().catch(() => ''))); if (t.every(x => /MW_DONE|MW_ERROR/.test(x))) break; await sleep(1000); }
for (const x of pages) out.pages.push({ opened: x.opened, gotoMs: x.gotoMs, title: await x.p.title().catch(() => ''), errs: x.errs.slice(0, 3) });
out.elapsedMs = Date.now() - t0;
await b.close();
fs.writeFileSync('/results/' + NAME + '.client.json', JSON.stringify(out));
console.log(JSON.stringify({ name: NAME, N, done: out.pages.filter(p => /MW_DONE/.test(p.title)).length, elapsedMs: out.elapsedMs }));
process.exit(0);
