// Aggregates results/raw/*.json (+ .proc.json OS samples) into results/summary.json, results/phases.csv and results/tables.md
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results', 'raw');
const files = fs.readdirSync(RAW).filter(f => f.endsWith('.json') && !f.endsWith('.proc.json') && !f.startsWith('gate_'));
const fmt = (x, d = 0) => x == null || Number.isNaN(x) ? '–' : Number(x).toFixed(d);
const kb = b => b == null ? '–' : b >= 1e6 ? (b / 1e6).toFixed(1) + ' MB' : b >= 1e3 ? (b / 1e3).toFixed(0) + ' KB' : Math.round(b) + ' B';
const LIB = { lwc: 'Lightweight Charts', radzen: 'Radzen', scottplot: 'ScottPlot (img)' };

function cpuPct(samples, t0, t1) {
  if (!samples?.length) return null;
  const a = samples.filter(s => s.t <= t0).at(-1) ?? samples[0];
  const b = samples.find(s => s.t >= t1) ?? samples.at(-1);
  const dt = (b.t - a.t) / 1000; if (dt <= 0) return null;
  const out = {};
  for (const g of new Set([...Object.keys(a.groups), ...Object.keys(b.groups)]))
    out[g] = a.groups[g] && b.groups[g] ? Math.max(0, (b.groups[g].cpuS - a.groups[g].cpuS) / dt * 100) : null;
  return out;
}
function rssAt(samples, t) { const s = samples?.filter(x => x.t <= t).at(-1); return s ? Object.fromEntries(Object.entries(s.groups).map(([g, v]) => [g, v.rssKB * 1024])) : null; }
function rssPeak(samples) { const p = {}; for (const s of samples ?? []) for (const [g, v] of Object.entries(s.groups)) p[g] = Math.max(p[g] ?? 0, v.rssKB * 1024); return p; }

const rows = [];
for (const f of files) {
  const r = JSON.parse(fs.readFileSync(path.join(RAW, f), 'utf8'));
  const base = f.replace(/\.json$/, '');
  const procF = path.join(RAW, base + '.proc.json');
  const proc = fs.existsSync(procF) ? JSON.parse(fs.readFileSync(procF, 'utf8')) : null;
  const ph = {};
  for (const p of r.phases) {
    const cnt = p.ms.length || 1;
    const x = ph[p.name] ??= { name: p.name, ms: [], ipcIn: 0, ipcOut: 0, alloc: 0, cpu: 0, payload: 0, n: 0, start: p.wallStartMs, end: p.wallEndMs, extra: p.extra };
    x.ms.push(...p.ms); x.ipcIn += p.ipcInBytes; x.ipcOut += p.ipcOutBytes; x.alloc += p.allocBytes; x.cpu += p.dotnetCpuMs; x.payload += p.payloadBytes; x.n += cnt; x.end = p.wallEndMs;
  }
  for (const x of Object.values(ph)) {
    const s = x.ms.slice().sort((a, b) => a - b);
    x.median = s[Math.floor(s.length / 2)]; x.p95 = s[Math.min(s.length - 1, Math.floor(s.length * 0.95))]; x.min = s[0]; x.max = s.at(-1);
    x.bytesPerOp = (x.ipcIn + x.ipcOut) / x.n; x.inPerOp = x.ipcIn / x.n; x.allocPerOp = x.alloc / x.n; x.payloadPerOp = x.payload / x.n;
    if (x.name.startsWith('stream')) x.cpuPct = cpuPct(proc?.samples, x.start, x.end);
  }
  const snap = Object.fromEntries((r.memory ?? []).map(m => [m.label, m]));
  rows.push({
    file: base, host: r.host, lib: r.lib, n: r.n, ind: r.indicators, vis: r.visible, tag: r.tag, error: r.error ?? null, meta: r.meta, phases: ph,
    mem: {
      managedAfterLoad: snap['after-load']?.managedHeap, managedAfterStream: snap['after-stream']?.managedHeap,
      jsHeapAfterLoad: snap['after-load']?.js?.jsHeapUsed, jsHeapAfterStream: snap['after-stream']?.js?.jsHeapUsed,
      domNodes: snap['after-load']?.js?.domNodes, paintTimeouts: (r.memory ?? []).at(-1)?.js?.paintTimeouts,
      rssAfterLoad: rssAt(proc?.samples, snap['after-load']?.atMs), rssAfterStream: rssAt(proc?.samples, snap['after-stream']?.atMs), rssPeak: rssPeak(proc?.samples),
    },
  });
}
rows.sort((a, b) => (a.lib + a.host + a.n + a.ind + a.vis + a.tag).localeCompare(b.lib + b.host + b.n + b.ind + b.vis + b.tag));
fs.writeFileSync(path.join(ROOT, 'results', 'summary.json'), JSON.stringify(rows, (k, v) => k === 'ms' ? undefined : v, 1));

// CSV of every phase
const csv = ['host,lib,n,indicators,visible,tag,phase,count,median_ms,p95_ms,min_ms,max_ms,bytes_in_per_op,bytes_out_per_op,alloc_per_op,payload_per_op'];
for (const r of rows) for (const p of Object.values(r.phases))
  csv.push([r.host, r.lib, r.n, r.ind, r.vis, r.tag, p.name, p.n, fmt(p.median, 2), fmt(p.p95, 2), fmt(p.min, 2), fmt(p.max, 2), Math.round(p.inPerOp), Math.round(p.ipcOut / p.n), Math.round(p.allocPerOp), Math.round(p.payloadPerOp)].join(','));
fs.writeFileSync(path.join(ROOT, 'results', 'phases.csv'), csv.join('\n'));

// ---------- markdown tables ----------
const find = (lib, host, n, ind, vis, tag = 'm') => rows.find(r => r.lib === lib && r.host === host && r.n === n && r.ind === ind && r.vis === vis && r.tag === tag);
const libs = ['lwc', 'radzen', 'scottplot'], hosts = ['hybrid', 'server'];
const md = [];
const cell = (r, phase, f = p => fmt(p.median, 0) + ' / ' + fmt(p.p95, 0)) => r?.error ? 'ERR' : r?.phases?.[phase] ? f(r.phases[phase]) : '–';

md.push('### Initial load: warm median ms (cold ms) — bytes .NET→browser per load\n');
md.push('| Library | Host | ' + [[10000, 500], [10000, 2000], [100000, 500], [100000, 2000], [1000000, 500], [1000000, 2000]].map(([n, v]) => (n / 1000) + 'k / ' + v + ' vis').join(' | ') + ' |');
md.push('|---|---|' + '---|'.repeat(6));
for (const lib of libs) for (const host of hosts) {
  md.push('| ' + LIB[lib] + ' | ' + host + ' | ' + [[10000, 500], [10000, 2000], [100000, 500], [100000, 2000], [1000000, 500], [1000000, 2000]].map(([n, v]) => {
    const r = find(lib, host, n, 4, v); if (!r) return '–'; if (r.error) return 'ERR';
    const w = r.phases['load-warm'], c = r.phases['load-cold'];
    return fmt(w?.median) + ' (' + fmt(c?.median) + ') — ' + kb(c?.inPerOp);
  }).join(' | ') + ' |');
}

for (const [n, vis] of [[100000, 500], [100000, 2000], [1000000, 500]]) {
  md.push('\n### Operation latency, median / p95 ms — ' + (n / 1000) + 'k candles, 4 indicators, ' + vis + ' visible\n');
  const ops = ['pan', 'zoom', 'crosshair', 'update-last', 'append', 'indicator-recompute', 'drawing-add', 'drawing-modify', 'drawing-remove'];
  md.push('| Library | Host | ' + ops.join(' | ') + ' |'); md.push('|---|---|' + '---|'.repeat(ops.length));
  for (const lib of libs) for (const host of hosts) { const r = find(lib, host, n, 4, vis); md.push('| ' + LIB[lib] + ' | ' + host + ' | ' + ops.map(o => cell(r, o)).join(' | ') + ' |'); }
}

md.push('\n### Bytes crossing the .NET↔browser boundary per operation (in+out) — 100k candles, 4 indicators, 500 visible\n');
{
  const ops = ['pan', 'zoom', 'crosshair', 'update-last', 'append', 'indicator-recompute', 'drawing-modify'];
  md.push('| Library | Host | ' + ops.join(' | ') + ' |'); md.push('|---|---|' + '---|'.repeat(ops.length));
  for (const lib of libs) for (const host of hosts) { const r = find(lib, host, 100000, 4, 500); md.push('| ' + LIB[lib] + ' | ' + host + ' | ' + ops.map(o => cell(r, o, p => kb(p.bytesPerOp))).join(' | ') + ' |'); }
}

md.push('\n### Managed allocations per operation (.NET process) — 100k candles, 4 indicators, 500 visible\n');
{
  const ops = ['pan', 'crosshair', 'update-last', 'append', 'indicator-recompute', 'drawing-modify'];
  md.push('| Library | Host | load (cold) | ' + ops.join(' | ') + ' |'); md.push('|---|---|---|' + '---|'.repeat(ops.length));
  for (const lib of libs) for (const host of hosts) { const r = find(lib, host, 100000, 4, 500); md.push('| ' + LIB[lib] + ' | ' + host + ' | ' + cell(r, 'load-cold', p => kb(p.allocPerOp)) + ' | ' + ops.map(o => cell(r, o, p => kb(p.allocPerOp))).join(' | ') + ' |'); }
}

md.push('\n### Indicator-count scaling — 100k candles, 500 visible (median ms; load = warm)\n');
md.push('| Library | Host | load 1/4/10/25 | pan 1/4/10/25 | update-last 1/4/10/25 | load bytes 1/4/10/25 |'); md.push('|---|---|---|---|---|---|');
for (const lib of libs) for (const host of hosts) {
  const rs = [1, 4, 10, 25].map(i => find(lib, host, 100000, i, 500));
  const j = (ph, f = p => fmt(p.median)) => rs.map(r => cell(r, ph, f)).join(' / ');
  md.push('| ' + LIB[lib] + ' | ' + host + ' | ' + j('load-warm') + ' | ' + j('pan') + ' | ' + j('update-last') + ' | ' + j('load-cold', p => kb(p.inPerOp)) + ' |');
}

md.push('\n### Streaming (100k candles, 4 indicators, 500 visible) — every 10th tick appends a candle\n');
md.push('| Library | Host | Rate | achieved Hz | update→paint med / p95 ms | frame p95 / max ms | frames >50 ms | CPU% .NET host | CPU% renderer | CPU% GPU proc |');
md.push('|---|---|---|---|---|---|---|---|---|---|');
for (const lib of libs) for (const host of hosts) for (const hz of [1, 10, 30]) {
  const r = find(lib, host, 100000, 4, 500); const p = r?.phases?.['stream-' + hz + 'hz'];
  if (!p) { md.push('| ' + LIB[lib] + ' | ' + host + ' | ' + hz + ' | – | – | – | – | – | – | – |'); continue; }
  const fr = p.extra?.frames ?? {}; const c = p.cpuPct ?? {};
  const dot = host === 'server' ? c.server : c.app, ren = host === 'server' ? c.renderer : c.webcontent, gpu = host === 'server' ? c.gpu : c.webkitGpu;
  md.push('| ' + LIB[lib] + ' | ' + host + ' | ' + hz + ' | ' + fmt(p.extra?.achievedHz, 1) + ' | ' + fmt(p.median, 0) + ' / ' + fmt(p.p95, 0) + ' | ' + fmt(fr.p95, 0) + ' / ' + fmt(fr.max, 0) + ' | ' + (fr.over50ms ?? '–') + ' | ' + fmt(dot) + ' | ' + fmt(ren) + ' | ' + fmt(gpu) + ' |');
}

md.push('\n### Memory (4 indicators, 500 visible) — after load / peak during run\n');
md.push('| Library | Host | Candles | .NET managed heap after load | .NET host RSS peak | Browser renderer / WebContent RSS peak | Chrome JS heap after load | DOM nodes |');
md.push('|---|---|---|---|---|---|---|---|');
for (const n of [10000, 100000, 1000000]) for (const lib of libs) for (const host of hosts) {
  const r = find(lib, host, n, 4, 500); if (!r) continue;
  const pk = r.mem.rssPeak ?? {};
  md.push('| ' + LIB[lib] + ' | ' + host + ' | ' + (n / 1000) + 'k | ' + kb(r.mem.managedAfterLoad) + ' | ' + kb(host === 'server' ? pk.server : pk.app) + ' | ' + kb(host === 'server' ? pk.renderer : pk.webcontent) + ' | ' + kb(r.mem.jsHeapAfterLoad) + ' | ' + (r.mem.domNodes ?? '–') + ' |');
}

md.push('\n### Blazor Server: localhost vs. simulated 80 ms RTT (100k candles, 4 indicators, 500 visible), median / p95 ms\n');
{
  const ops = ['load-warm', 'pan', 'zoom', 'crosshair', 'update-last', 'append', 'drawing-modify'];
  md.push('| Library | Network | ' + ops.join(' | ') + ' |'); md.push('|---|---|' + '---|'.repeat(ops.length));
  for (const lib of libs) for (const [tag, label] of [['m', 'localhost'], ['rtt80', '80 ms RTT']]) {
    const r = find(lib, 'server', 100000, 4, 500, tag); md.push('| ' + LIB[lib] + ' | ' + label + ' | ' + ops.map(o => cell(r, o)).join(' | ') + ' |');
  }
}
const errs = rows.filter(r => r.error).map(r => '- ' + r.file + ': ' + r.error.split('\n')[0].slice(0, 300));
if (errs.length) md.push('\n### Runs with errors\n\n' + errs.join('\n'));
const pt = rows.filter(r => r.mem.paintTimeouts > 0).map(r => r.file + '=' + r.mem.paintTimeouts);
md.push('\n_Paint-wait timeouts (should be 0): ' + (pt.length ? pt.join(', ') : 'none') + '_');
fs.writeFileSync(path.join(ROOT, 'results', 'tables.md'), md.join('\n') + '\n');
console.log('rows', rows.length, 'errors', errs.length);
