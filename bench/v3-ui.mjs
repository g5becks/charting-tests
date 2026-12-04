// Web composition + real-input checks (Interactive Server host, Chromium or Playwright WebKit).
//   node bench/v3-ui.mjs [--browser webkit] [--libs lwc,uplot,kline]
import { spawn } from 'node:child_process';
import fs from 'node:fs'; import path from 'node:path'; import net from 'node:net'; import { fileURLToPath } from 'node:url';
import { chromium, webkit } from 'playwright-core';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const OUT = path.join(ROOT, 'results/v3/ui'); fs.mkdirSync(OUT, { recursive: true });
const argv = process.argv.slice(2), args = {}; for (let i = 0; i < argv.length; i += 2) args[argv[i].slice(2)] = argv[i + 1];
const sleep = ms => new Promise(r => setTimeout(r, ms));
const port = 6900 + Math.floor(Math.random() * 90), dir = path.join(ROOT, 'out/sts-web');
const srv = spawn('dotnet', [path.join(dir, 'Sts.Web.dll'), '--urls', 'http://127.0.0.1:' + port], { cwd: dir, env: { ...process.env, STS_RESULTS: OUT, Logging__LogLevel__Default: 'Warning' }, stdio: 'ignore' });
for (let i = 0; i < 100; i++) { try { await new Promise((res, rej) => { const s = net.connect(port, '127.0.0.1', () => { s.destroy(); res(); }); s.on('error', rej); }); break; } catch { await sleep(100); } }
const wk = args.browser === 'webkit', tag = wk ? 'webkit' : 'chrome';
const browser = wk ? await webkit.launch({ headless: false }) : await chromium.launch({ channel: 'chrome', headless: false, args: ['--window-size=1500,900', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'] });
const page = await (await browser.newContext({ viewport: { width: 1440, height: 860 }, deviceScaleFactor: 2 })).newPage();
const errs = []; page.on('pageerror', e => errs.push(e.message)); page.on('console', m => { if (m.type() === 'error') errs.push(m.text().slice(0, 300)); });
const base = 'http://127.0.0.1:' + port;
const report = { browser: tag, libs: {} };
for (const lib of (args.libs || 'lwc,uplot,kline').split(',')) {
  const R = report.libs[lib] = { errors: [] }; errs.length = 0;
  // 1) scripted Blueprint overlay checks (same page the desktop hosts run)
  await page.goto(base + '/ui-checks?lib=' + lib);
  let last = '', t0 = Date.now();
  while (Date.now() - t0 < 60000) {
    const t = await page.title().catch(() => '');
    if (t !== last && t.startsWith('UISTEP')) { last = t; await sleep(450); await page.screenshot({ path: path.join(OUT, tag + '_' + lib + '_' + t.split(' ')[1] + '.png') }); }
    if (t === 'UI_DONE') break; await sleep(60);
  }
  R.uiChecks = JSON.parse(fs.readFileSync(path.join(OUT, 'ui_blazor_server_' + lib + '.json'), 'utf8'));
  // 2) the real workspace with trusted input (CDP / WebKit native events)
  await page.goto(base + '/?lib=' + lib + '&hz=2'); await page.waitForSelector('.sts-chart canvas', { timeout: 30000 }); await sleep(2500);
  await page.screenshot({ path: path.join(OUT, tag + '_' + lib + '_workspace.png') });
  const box = await page.locator('.sts-cell').first().boundingBox();
  const cx = box.x + box.width * 0.5, cy = box.y + box.height * 0.35;
  await page.evaluate(() => {   // presented-frame probe for trusted input events
    window.__lat = []; const raf = window.__origRaf || requestAnimationFrame;
    for (const type of ['mousemove', 'wheel', 'keydown']) window.addEventListener(type, e => { const ts = e.timeStamp; raf(() => { const ch = new MessageChannel(); ch.port1.onmessage = () => window.__lat.push({ type, ms: performance.now() - ts }); ch.port2.postMessage(0); }); }, { capture: true, passive: true });
  });
  // real drag-pan
  await page.mouse.move(cx, cy); await page.mouse.down();
  for (let i = 0; i < 40; i++) { await page.mouse.move(cx + (i % 20 < 10 ? i % 10 : 10 - i % 10) * 15, cy, { steps: 1 }); await sleep(20); }
  await page.mouse.up();
  // real wheel zoom
  for (let i = 0; i < 20; i++) { await page.mouse.wheel(0, i % 2 ? 120 : -120); await sleep(40); }
  // real crosshair
  for (let i = 0; i < 40; i++) { await page.mouse.move(box.x + box.width * (0.1 + 0.02 * i), cy + (i % 5) * 10); await sleep(20); }
  R.trustedInput = await page.evaluate(() => { const g = {}; for (const x of window.__lat) (g[x.type] ??= []).push(x.ms); const q = a => { a.sort((x, y) => x - y); return { n: a.length, p50: a[Math.floor(a.length * 0.5)], p95: a[Math.floor(a.length * 0.95)], max: a[a.length - 1] }; }; return Object.fromEntries(Object.entries(g).map(([k, v]) => [k, q(v)])); });
  // real right-click on the chart -> Blueprint context menu (trusted contextmenu event)
  await page.mouse.click(cx, cy + 40, { button: 'right' }); await sleep(500);
  R.contextMenuVisible = await page.locator('[role=menu]').first().isVisible().catch(() => false);
  await page.screenshot({ path: path.join(OUT, tag + '_' + lib + '_contextmenu.png') });
  await page.keyboard.press('Escape'); await sleep(300);
  // keyboard: Ctrl/Cmd+K palette, type a symbol, Enter; focus afterwards
  await page.locator('.sts-cell').first().click({ position: { x: 30, y: 60 } });
  await page.keyboard.press('Control+k'); await sleep(500);
  R.paletteOpen = await page.locator('[role=dialog]').first().isVisible().catch(() => false);
  await page.keyboard.type('MSFT'); await sleep(300); await page.screenshot({ path: path.join(OUT, tag + '_' + lib + '_palette.png') });
  await page.keyboard.press('Enter'); await sleep(1500);
  R.symbolAfterPalette = await page.locator('.sts-top').innerText().then(t => /MSFT/.test(t)).catch(() => null);
  // dropdown over the chart via keyboard (Tab to the Indicators button, Enter, arrows, Escape) and focus return
  const ind = page.getByRole('button', { name: /Indicators/ }); await ind.focus(); await page.keyboard.press('Enter'); await sleep(400);
  await page.keyboard.press('ArrowDown'); await page.keyboard.press('ArrowDown'); await sleep(200);
  R.dropdownKeyboardFocusInMenu = await page.evaluate(() => !!document.activeElement?.closest('[role=menu]'));
  await page.screenshot({ path: path.join(OUT, tag + '_' + lib + '_dropdown_keyboard.png') });
  await page.keyboard.press('Escape'); await sleep(300);
  R.dropdownFocusReturned = await page.evaluate(() => /Indicators/.test(document.activeElement?.textContent || ''));
  // drag the resizable handle: the chart must follow the layout
  const w0 = await page.locator('.sts-cell').first().boundingBox();
  const h = page.locator('[data-panel-resize-handle-id],[role=separator]').first(); const hb = await h.boundingBox().catch(() => null);
  if (hb) { await page.mouse.move(hb.x + hb.width / 2, hb.y + hb.height / 2); await page.mouse.down(); await page.mouse.move(hb.x + 180, hb.y + hb.height / 2, { steps: 8 }); await page.mouse.up(); await sleep(600); }
  const w1 = await page.locator('.sts-cell').first().boundingBox();
  R.resizeHandle = { found: !!hb, cellWidthBefore: Math.round(w0.width), cellWidthAfter: Math.round(w1.width), canvasFollows: await page.evaluate(() => { const c = document.querySelector('.sts-cell canvas'), cell = document.querySelector('.sts-cell'); return c ? Math.abs(c.getBoundingClientRect().right - cell.getBoundingClientRect().right) < 80 : null; }) };
  // dark theme + 4-chart layout screenshot
  await page.getByRole('button', { name: 'Toggle theme' }).click(); await sleep(800);
  await page.goto(base + '/?lib=' + lib + '&layout=4&hz=2'); await sleep(4000);
  await page.screenshot({ path: path.join(OUT, tag + '_' + lib + '_layout4.png') });
  R.errors = [...errs];
}
fs.writeFileSync(path.join(OUT, 'web_ui_' + tag + '.json'), JSON.stringify(report, null, 1));
console.log(JSON.stringify(report, null, 1).slice(0, 4000));
await browser.close(); srv.kill(); process.exit(0);
