// Full benchmark matrix (resumable: skips scenarios whose result JSON already exists).
//   node bench/run-matrix.mjs [--hosts server,hybrid] [--libs lwc,radzen,scottplot] [--only-latency]
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results', 'raw');
const args = Object.fromEntries(process.argv.slice(2).reduce((a, x, i, arr) => (x.startsWith('--') ? a.concat([[x.slice(2), arr[i + 1] ?? '1']]) : a), []));
const hosts = (args.hosts || 'server,hybrid').split(',');
const libs = (args.libs || 'lwc,radzen,scottplot').split(',');
const configs = [
  [10000, 4, 500], [10000, 4, 2000], [100000, 4, 500], [100000, 4, 2000], [1000000, 4, 500], [1000000, 4, 2000],
  [100000, 1, 500], [100000, 10, 500], [100000, 25, 500],
];
const runs = [];
if (!args['only-latency'])
  for (const [n, ind, vis] of configs) for (const lib of libs) for (const host of hosts) runs.push({ host, lib, n, ind, vis, tag: 'm' });
if (hosts.includes('server'))
  for (const lib of libs) runs.push({ host: 'server', lib, n: 100000, ind: 4, vis: 500, tag: 'rtt80', latency: 40 });

const log = m => { const line = new Date().toISOString() + ' ' + m; console.log(line); fs.appendFileSync(path.join(ROOT, 'results', 'matrix.log'), line + '\n'); };
let i = 0;
for (const r of runs) {
  i++;
  const base = r.host + '_' + r.lib + '_n' + r.n + '_i' + r.ind + '_v' + r.vis + '_' + r.tag;
  if (fs.existsSync(path.join(RAW, base + '.json'))) { log('skip ' + base); continue; }
  const p = '/bench?lib=' + r.lib + '&n=' + r.n + '&ind=' + r.ind + '&vis=' + r.vis + '&tag=' + r.tag + '&loads=3';
  const a = [path.join(ROOT, 'bench/driver.mjs'), '--host', r.host, '--path', p, '--name', base, '--expect', base + '.json', '--timeout', '900'];
  if (r.latency) a.push('--latency', String(r.latency));
  const t0 = Date.now();
  try { const out = execFileSync('node', a, { cwd: ROOT, encoding: 'utf8', timeout: 1000 * 1000 }); log('[' + i + '/' + runs.length + '] ' + base + ' ' + out.trim() + ' ' + Math.round((Date.now() - t0) / 1000) + 's'); }
  catch (e) { log('[' + i + '/' + runs.length + '] FAILED ' + base + ' ' + String(e).slice(0, 300)); }
}
log('MATRIX DONE');
