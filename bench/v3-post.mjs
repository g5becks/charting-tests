// Second batch: transfer strategies, UI/composition checks (web + desktop), outage/reconnect, bandwidth, persistence, soak.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs'; import path from 'node:path'; import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results/v3/raw'), UI = path.join(ROOT, 'results/v3/ui');
const LIBS = ['lwc', 'uplot', 'kline'];
const steps = [];
const drv = (name, host, q, extra = [], expect) => steps.push({ name, check: path.join(expect ? (expect.startsWith('ui_') ? RAW : RAW) : RAW, (expect || name) + '.json'), cmd: ['bench/v3-driver.mjs', '--host', host, '--path', q, '--name', name, '--timeout', '600', ...(expect ? ['--expect', expect] : []), ...extra] });
const groups = process.argv.slice(2);
const want = g => !groups.length || groups.includes(g);
if (want('startup')) for (const host of ['photino', 'maui']) for (const lib of LIBS) for (let k = 1; k <= 5; k++) drv('startup_' + host + '_' + lib + '_' + k, host, '/bench3?mode=startup&lib=' + lib + '&n=25000&win=5000&ind=4&vis=300');
if (want('transfer')) for (const host of ['web', 'photino', 'maui']) drv('transfer_' + host, host, '/bench3?mode=transfer&lib=lwc&n=100000&ind=4&vis=500');
if (want('persist')) for (const lib of LIBS) drv('persist_web_' + lib, 'web', '/bench3?mode=standard&secs=3&lib=' + lib + '&n=100000&win=5000&ind=4&vis=500');
if (want('bandwidth')) for (const lib of LIBS) for (const [k, kbps] of [['4mbit', 4000], ['1mbit', 1000]]) drv('remote_' + lib + '_rtt100_' + k, 'web', '/bench3?mode=remote&lib=' + lib + '&n=25000&win=5000&ind=4&vis=500&secs=6', ['--latency', '50', '--kbps', String(kbps)]);
if (want('uiweb')) { steps.push({ name: 'ui_web_chrome', check: path.join(UI, 'web_ui_chrome.json'), cmd: ['bench/v3-ui.mjs'] }); steps.push({ name: 'ui_web_webkit', check: path.join(UI, 'web_ui_webkit.json'), cmd: ['bench/v3-ui.mjs', '--browser', 'webkit'] }); }
if (want('uidesk')) {
  for (const lib of LIBS) drv('uidesk_photino_' + lib, 'photino', '/ui-checks?lib=' + lib, [], 'ui_photino_' + lib);
  for (const lib of LIBS) drv('uidesk_maui_' + lib, 'maui', '/ui-checks?lib=' + lib, [], 'ui_maui_hybrid_' + lib);
  for (const o of [1, 0]) drv('uidesk_maui_native_' + o, 'maui', '/native-overlay?occlude=' + o, [], 'ui_maui_native_scottplot_occlude' + o);
}
if (want('outage')) for (const lib of LIBS) for (const v of ['outage', 'loss']) steps.push({ name: 'outage_' + lib + '_' + v, check: path.join(RAW, 'outage_' + lib + '_' + v + '.outage.json'), cmd: ['bench/v3-outage.mjs', '--lib', lib, '--variant', v] });
if (want('soak')) for (const lib of LIBS) drv('soak_web_' + lib, 'web', '/bench3?mode=soak&lib=' + lib + '&n=50000&win=5000&ind=4&vis=500&minutes=8', ['--timeout', '900']);
if (want('soakdesk')) drv('soak_photino_kline', 'photino', '/bench3?mode=soak&lib=kline&n=50000&win=5000&ind=4&vis=500&minutes=6', ['--timeout', '800']);
for (const s of steps) {
  if (fs.existsSync(s.check)) { try { const d = JSON.parse(fs.readFileSync(s.check, 'utf8')); if (d.ok !== false && !d.error) { continue; } } catch { } }
  const t0 = Date.now();
  try { const r = execFileSync('node', s.cmd.map((x, i) => i === 0 ? path.join(ROOT, x) : x), { encoding: 'utf8', timeout: 1200 * 1000, cwd: ROOT }); console.log(new Date().toISOString(), s.name, ((Date.now() - t0) / 1000).toFixed(0) + 's', r.trim().slice(-200)); }
  catch (e) { console.log(new Date().toISOString(), s.name, 'FAILED', String(e.message).slice(0, 300)); }
}
console.log('POST DONE');
