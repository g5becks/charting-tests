// Resumable v3 matrix. node bench/v3-matrix.mjs [group ...]
import { execFileSync } from 'node:child_process';
import fs from 'node:fs'; import path from 'node:path'; import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results/v3/raw');
const LIBS = ['lwc', 'uplot', 'kline'];
const runs = [];
const add = (group, host, name, q, extra = []) => runs.push({ group, host, name, q, extra });
const std = (o) => '/bench3?' + new URLSearchParams({ mode: 'standard', secs: '5', ind: '4', vis: '500', win: '0', ...o }).toString();
for (const lib of LIBS) {
  for (const n of [1000, 10000, 25000, 100000]) add('scale', 'web', 'web_' + lib + '_n' + n + '_full', std({ lib, n }));
  for (const win of [2000, 5000, 10000, 20000]) add('window', 'web', 'web_' + lib + '_n100000_w' + win, std({ lib, n: 100000, win }));
  for (const ind of [1, 10, 25]) add('ind', 'web', 'web_' + lib + '_n25000_i' + ind, std({ lib, n: 25000, ind }));
  for (const vis of [200, 2000, 10000]) add('vis', 'web', 'web_' + lib + '_n25000_v' + vis, std({ lib, n: 25000, vis }));
  add('stress', 'web', 'web_' + lib + '_n250000_i10_full', std({ lib, n: 250000, ind: 10 }), ['--timeout', '900']);
  for (const charts of [2, 4]) add('multi', 'web', 'web_' + lib + '_c' + charts, std({ lib, n: 25000, win: 5000, charts, vis: 300 }));
  add('photino', 'photino', 'photino_' + lib + '_n25000_full', std({ lib, n: 25000 }));
  add('photino', 'photino', 'photino_' + lib + '_n100000_w5000', std({ lib, n: 100000, win: 5000 }));
  add('maui', 'maui', 'maui_' + lib + '_n25000_full', std({ lib, n: 25000 }));
  add('maui', 'maui', 'maui_' + lib + '_n100000_w5000', std({ lib, n: 100000, win: 5000 }));
  add('webkit', 'web', 'webkit_' + lib + '_n25000_full', std({ lib, n: 25000 }), ['--browser', 'webkit']);
  for (const rtt of [0, 25, 50, 100, 200]) add('remote', 'web', 'remote_' + lib + '_rtt' + rtt, '/bench3?' + new URLSearchParams({ mode: 'remote', lib, n: '25000', win: '5000', ind: '4', vis: '500', secs: '6' }), ['--latency', String(rtt / 2)]);
  add('soak', 'web', 'soak_web_' + lib, '/bench3?' + new URLSearchParams({ mode: 'soak', lib, n: '50000', win: '5000', ind: '4', vis: '500', minutes: '8' }), ['--timeout', '900']);
}
const groups = process.argv.slice(2);
const todo = runs.filter(r => (!groups.length || groups.includes(r.group)));
const order = ['scale', 'window', 'ind', 'vis', 'stress', 'multi', 'photino', 'maui', 'webkit', 'remote', 'soak'];
todo.sort((a, b) => order.indexOf(a.group) - order.indexOf(b.group));
for (const r of todo) {
  const out = path.join(RAW, r.name + '.json');
  if (fs.existsSync(out)) { try { const d = JSON.parse(fs.readFileSync(out, 'utf8')); if (d.ok) continue; } catch { } }
  const t0 = Date.now();
  try {
    const res = execFileSync('node', [path.join(ROOT, 'bench/v3-driver.mjs'), '--host', r.host, '--path', r.q, '--name', r.name, '--timeout', '600', ...r.extra], { encoding: 'utf8', timeout: 1000 * 1000 });
    console.log(new Date().toISOString(), r.group, r.name, ((Date.now() - t0) / 1000).toFixed(0) + 's', res.trim().slice(-120));
  } catch (e) { console.log(new Date().toISOString(), r.group, r.name, 'FAILED', String(e.message).slice(0, 300)); }
}
console.log('MATRIX DONE');
