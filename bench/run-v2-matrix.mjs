// v2 matrix (ScottPlot vs LiveCharts2, MAUI Mac Catalyst native + WASM + Blazor Web App). Resumable.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results', 'v2', 'raw');
const only = process.argv[2] || 'all';
const log = m => { const l = new Date().toISOString() + ' ' + m; console.log(l); fs.appendFileSync(path.join(ROOT, 'results', 'v2', 'matrix.log'), l + '\n'); };
const runs = [];
const maui = (lib, n, ind, mode = 'standard', extra = '', tag = 'm', env = [], timeout = 900) => runs.push({ kind: 'maui', lib, file: 'maccatalyst_' + lib + '_' + mode + '_n' + n + '_i' + ind + '_' + tag, path: '/bench?lib=' + lib + '&n=' + n + '&ind=' + ind + '&mode=' + mode + '&tag=' + tag + extra, env, timeout });
const wasm = (dir, lib, n, ind, mode = 'standard', extra = '', tag = 'm', browser = 'chrome', timeout = 900) => runs.push({ kind: 'wasm', lib, dir, browser, file: 'wasm_' + lib + '_' + mode + '_n' + n + '_i' + ind + '_' + tag, path: '/bench?lib=' + lib + '&n=' + n + '&ind=' + ind + '&mode=' + mode + '&tag=' + tag + extra, timeout });
const web = (test, lib, latency, tag) => runs.push({ kind: 'web', test, lib, latency, file: 'web_' + test + '_' + lib + '_' + tag });
if (only === 'all' || only === 'maui') {
  for (const n of [1000, 10000, 25000, 50000, 100000]) maui('scottplot', n, 4);
  for (const ind of [1, 10, 25]) maui('scottplot', 10000, ind);
  for (const n of [1000, 10000, 25000, 50000]) maui('livecharts', n, 4);
  for (const ind of [1, 10, 25]) maui('livecharts', 10000, ind);
  maui('livecharts', 10000, 4, 'standard', '', 'gpu', ['CHARTEVAL_GPU=1']);
  maui('scottplot', 25000, 4, 'multi'); maui('livecharts', 10000, 4, 'multi');
  maui('scottplot', 10000, 4, 'soak', '&seconds=120'); maui('livecharts', 10000, 4, 'soak', '&seconds=120');
}
if (only === 'all' || only === 'wasm') {
  const A = 'out/wasm-aot/wwwroot', I = 'out/wasm-interp/wwwroot';
  for (const n of [1000, 10000, 25000, 50000, 100000]) wasm(A, 'scottplot', n, 4, 'standard', '', 'aot');
  for (const n of [10000, 100000]) wasm(A, 'scottplot', n, 4, 'standard', '&gl=1', 'aotgl');
  for (const ind of [1, 10, 25]) wasm(A, 'scottplot', 10000, ind, 'standard', '', 'aot');
  for (const n of [1000, 10000]) wasm(A, 'livecharts', n, 4, 'standard', '&lcgpu=0', 'aot');
  for (const ind of [1, 10, 25]) wasm(A, 'livecharts', 1000, ind, 'standard', '&lcgpu=0', 'aot');
  wasm(A, 'livecharts', 1000, 4, 'standard', '', 'aotgpu', 'chrome', 300);
  for (const n of [10000, 100000]) wasm(I, 'scottplot', n, 4, 'standard', '', 'interp');
  for (const n of [1000, 10000]) wasm(I, 'livecharts', n, 4, 'standard', '&lcgpu=0', 'interp');
  wasm(A, 'scottplot', 25000, 4, 'multi', '', 'aot'); wasm(A, 'livecharts', 1000, 4, 'multi', '&lcgpu=0', 'aot');
  wasm(A, 'scottplot', 10000, 4, 'soak', '&seconds=120', 'aot'); wasm(A, 'livecharts', 1000, 4, 'soak', '&seconds=90&lcgpu=0', 'aot');
  wasm(A, 'scottplot', 10000, 4, 'standard', '&quick=1', 'webkit', 'webkit'); wasm(A, 'livecharts', 1000, 4, 'standard', '&quick=1&lcgpu=0', 'webkit', 'webkit');
}
if (only === 'all' || only === 'web') {
  for (const rtt of [0, 25, 50, 100, 200]) web('islands', 'scottplot', rtt / 2, 'rtt' + rtt);
  for (const rtt of [0, 100]) web('islands', 'livecharts', rtt / 2, 'rtt' + rtt);
  web('outage', 'scottplot', 0, 'rtt0');
}
let i = 0;
for (const r of runs) {
  i++;
  const target = path.join(RAW, r.file + '.json');
  if (fs.existsSync(target)) { log('skip ' + r.file); continue; }
  const t0 = Date.now(); let a;
  if (r.kind === 'maui') a = ['bench/maui-driver.mjs', '--path', r.path, '--name', r.file + '_run', '--timeout', String(r.timeout), ...r.env.flatMap(e => ['--env', e])];
  else if (r.kind === 'wasm') a = ['bench/wasm-driver.mjs', '--dir', r.dir, '--path', r.path, '--name', r.file + '_run', '--browser', r.browser, '--timeout', String(r.timeout)];
  else a = ['bench/web-driver.mjs', '--test', r.test, '--lib', r.lib, '--latency', String(r.latency), '--name', r.file];
  try { const out = execFileSync('node', a, { cwd: ROOT, encoding: 'utf8', timeout: (r.timeout || 600) * 1000 + 60000 }); log('[' + i + '/' + runs.length + '] ' + r.file + ' ' + out.trim().slice(0, 200) + ' ' + Math.round((Date.now() - t0) / 1000) + 's' + (fs.existsSync(target) ? '' : ' NO-RESULT')); }
  catch (e) { log('[' + i + '/' + runs.length + '] FAILED ' + r.file + ' ' + String(e).slice(0, 200)); }
}
log('MATRIX DONE ' + only);
