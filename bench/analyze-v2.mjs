// Builds results/v2/tables.md + summary.json from results/v2/raw.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results', 'v2', 'raw');
const f0 = (x, d = 0) => x == null || Number.isNaN(+x) ? '–' : (+x).toFixed(d);
const mb = b => b == null ? '–' : (b / 1048576).toFixed(0) + ' MB';
const load = n => { try { return JSON.parse(fs.readFileSync(path.join(RAW, n + '.json'), 'utf8')); } catch { return null; } };
const proc = n => { try { return JSON.parse(fs.readFileSync(path.join(RAW, n + '_run.proc.json'), 'utf8')); } catch { return null; } };
const ph = (r, name) => r?.phases?.find(p => p.name === name);
const cell = (r, name, k = 'median') => { const p = ph(r, name); return p ? f0(p.summary[k]) : (r?.error ? 'ERR' : '–'); };
const mp = (r, name) => { const p = ph(r, name); return p ? f0(p.summary.median) + ' / ' + f0(p.summary.p95) + ' / ' + f0(p.summary.p99) : (r ? (r.error ? 'ERR' : '–') : 'n/a'); };
function cpu(pr, r, name) {
  const p = ph(r, name); if (!p || !pr?.samples?.length) return null;
  const t0 = p.startEpochMs, t1 = p.startEpochMs + p.wallMs, s = pr.samples;
  const a = s.filter(x => x.t <= t0).at(-1) ?? s[0], b = s.find(x => x.t >= t1) ?? s.at(-1); const dt = (b.t - a.t) / 1000; if (dt <= 0) return null;
  const o = {}; for (const g of Object.keys(b.groups)) o[g] = a.groups[g] ? (b.groups[g].cpuS - a.groups[g].cpuS) / dt * 100 : null; return o;
}
const peak = pr => { const p = {}; for (const s of pr?.samples ?? []) for (const [g, v] of Object.entries(s.groups)) p[g] = Math.max(p[g] ?? 0, v.rssKB * 1024); return p; };
const md = [];
const ops = ['pan', 'zoom', 'crosshair', 'update-last', 'append', 'indicator-recompute', 'indicator-visibility', 'theme', 'drawing-modify', 'symbol-switch'];
function platformTables(title, prefix, variants, ns) {
  md.push('\n### ' + title + ' — first chart, load and interaction latency (request → presented frame, ms median / p95 / p99)\n');
  md.push('| Library / variant | Candles | first chart | load (warm) | ' + ops.join(' | ') + ' |');
  md.push('|---|---|---|---|' + '---|'.repeat(ops.length));
  for (const [label, lib, tag] of variants) for (const n of ns) {
    const r = load(prefix + '_' + lib + '_standard_n' + n + '_i4_' + tag); if (!r && n > 25000 && lib === 'livecharts') continue;
    md.push('| ' + label + ' | ' + (n / 1000) + 'k | ' + (r?.meta?.firstChartMs != null ? f0(r.meta.firstChartMs) : r?.error ? 'ERR' : 'n/a') + ' | ' + mp(r, 'load-warm') + ' | ' + ops.map(o => mp(r, o)).join(' | ') + ' |');
  }
  md.push('\n### ' + title + ' — library render time (request → library reports frame rendered, ms median) and continuous interaction\n');
  md.push('| Library / variant | Candles | draw cost (library-reported) pan / crosshair / update | request→rendered pan / crosshair / update | continuous pan: fps / frame p95 / p99 ms | 30 Hz stream: achieved Hz / latency p95 | managed alloc per pan | GC gen0 during run |');
  md.push('|---|---|---|---|---|---|---|---|');
  for (const [label, lib, tag] of variants) for (const n of ns) {
    const r = load(prefix + '_' + lib + '_standard_n' + n + '_i4_' + tag); if (!r) continue;
    const pc = ph(r, 'pan-continuous'), st = ph(r, 'stream-30hz'), pan = ph(r, 'pan');
    const gen0 = (r.phases ?? []).reduce((a, p) => a + (p.gen0 || 0), 0);
    const c3 = ['pan', 'crosshair', 'update-last'].map(x => ph(r, x)?.cost?.median).map(v => v == null ? 'n/a' : f0(v, 1)).join(' / ');
    md.push('| ' + label + ' | ' + (n / 1000) + 'k | ' + c3 + ' | ' + f0(pan?.rendered?.median, 0) + ' / ' + f0(ph(r, 'crosshair')?.rendered?.median, 0) + ' / ' + f0(ph(r, 'update-last')?.rendered?.median, 0) + ' | ' +
      (pc ? f0(pc.extra?.fps, 1) + ' / ' + f0(pc.summary.p95) + ' / ' + f0(pc.summary.p99) : '–') + ' | ' + (st ? f0(st.extra?.achievedHz, 1) + ' / ' + f0(st.summary.p95) : '–') + ' | ' +
      (pan ? f0(pan.allocBytes / pan.summary.count / 1024) + ' KB' : '–') + ' | ' + gen0 + ' |');
  }
}
platformTables('Native Mac Catalyst (MAUI Blazor Hybrid, Release)', 'maccatalyst',
  [['ScottPlot (MauiPlot, SKCanvasView)', 'scottplot', 'm'], ['LiveCharts2 (CartesianChart, CPU)', 'livecharts', 'm'], ['LiveCharts2 (CartesianChart, GPU)', 'livecharts', 'gpu']], [1000, 10000, 25000, 50000, 100000]);
platformTables('WebAssembly in Chrome (standalone Blazor WASM, Release)', 'wasm',
  [['ScottPlot BlazorPlot (CPU raster) AOT', 'scottplot', 'aot'], ['ScottPlot BlazorPlotGL (WebGL) AOT', 'scottplot', 'aotgl'], ['ScottPlot BlazorPlot interpreter', 'scottplot', 'interp'],
   ['LiveCharts2 CPU raster AOT', 'livecharts', 'aot'], ['LiveCharts2 WebGL (default) AOT', 'livecharts', 'aotgpu'], ['LiveCharts2 CPU raster interpreter', 'livecharts', 'interp']], [1000, 10000, 25000, 50000, 100000]);

md.push('\n### Indicator-count scaling (median ms, presented): load / pan / update-last for 1 · 4 · 10 · 25 indicator series\n');
md.push('| Platform · library | candles | load | pan | update-last |'); md.push('|---|---|---|---|---|');
for (const [label, prefix, lib, n, tag] of [['Mac Catalyst · ScottPlot', 'maccatalyst', 'scottplot', 10000, 'm'], ['Mac Catalyst · LiveCharts2', 'maccatalyst', 'livecharts', 10000, 'm'], ['WASM AOT · ScottPlot', 'wasm', 'scottplot', 10000, 'aot'], ['WASM AOT · LiveCharts2 (CPU)', 'wasm', 'livecharts', 1000, 'aot']]) {
  const rs = [1, 4, 10, 25].map(i => load(prefix + '_' + lib + '_standard_n' + n + '_i' + i + '_' + tag));
  md.push('| ' + label + ' | ' + (n / 1000) + 'k | ' + rs.map(r => cell(r, 'load-warm')).join(' · ') + ' | ' + rs.map(r => cell(r, 'pan')).join(' · ') + ' | ' + rs.map(r => cell(r, 'update-last')).join(' · ') + ' |');
}

md.push('\n### Startup and memory (standard run, 10k candles, 4 indicators)\n');
md.push('| Platform · library | time from process/page start to first chart (ms) | .NET managed heap after load | process footprint / WASM memory | peak RSS: app / WebContent or renderer | CPU % during 30 Hz stream (app · web/renderer · GPU) |');
md.push('|---|---|---|---|---|---|');
for (const [label, name] of [['Mac Catalyst · ScottPlot', 'maccatalyst_scottplot_standard_n10000_i4_m'], ['Mac Catalyst · LiveCharts2 CPU', 'maccatalyst_livecharts_standard_n10000_i4_m'], ['Mac Catalyst · LiveCharts2 GPU', 'maccatalyst_livecharts_standard_n10000_i4_gpu'],
  ['WASM AOT · ScottPlot', 'wasm_scottplot_standard_n10000_i4_aot'], ['WASM AOT · LiveCharts2 CPU', 'wasm_livecharts_standard_n10000_i4_aot'], ['WASM AOT · LiveCharts2 CPU (1k)', 'wasm_livecharts_standard_n1000_i4_aot']]) {
  const r = load(name), pr = proc(name); if (!r) { md.push('| ' + label + ' | n/a | | | | |'); continue; }
  const m = r.memory?.find(x => x.label === 'after-load'); const pm = r.meta?.platformMemory ?? {}; const pk = peak(pr); const c = cpu(pr, r, 'stream-30hz') ?? {};
  md.push('| ' + label + ' | ' + f0(r.meta?.firstChartSinceStartMs) + ' | ' + mb(m?.managedHeap) + ' | ' + (pm.physFootprintBytes != null ? mb(pm.physFootprintBytes) + ' footprint' : mb(pm.wasmMemoryBytes) + ' wasm') + ' | ' +
    (pk.app != null ? mb(pk.app) + ' / ' + mb(pk.webcontent) : mb(pk.renderer)) + ' | ' + (c.app != null ? f0(c.app) + ' · ' + f0(c.webcontent) + ' · ' + f0(c.webkitGpu) : f0(c.renderer) + ' · – · ' + f0(c.gpu)) + ' |');
}

md.push('\n### Multiple simultaneous charts (4 charts)\n');
md.push('| Platform · library | candles per chart | create 4 (ms) | load 4 (ms) | pan 1-of-4 med/p95 | crosshair 1-of-4 med/p95 | theme all 4 med | managed heap with 4 | footprint / wasm |');
md.push('|---|---|---|---|---|---|---|---|---|');
for (const [label, name, n] of [['Mac Catalyst · ScottPlot', 'maccatalyst_scottplot_multi_n25000_i4_m', 25], ['Mac Catalyst · LiveCharts2', 'maccatalyst_livecharts_multi_n10000_i4_m', 10], ['WASM AOT · ScottPlot', 'wasm_scottplot_multi_n25000_i4_aot', 25], ['WASM AOT · LiveCharts2 CPU', 'wasm_livecharts_multi_n1000_i4_aot', 1]]) {
  const r = load(name); if (!r) { md.push('| ' + label + ' | ' + n + 'k | n/a |||||||'); continue; }
  const m = r.memory?.find(x => x.label === '4-charts');
  md.push('| ' + label + ' | ' + n + 'k | ' + f0(r.meta?.create4Ms) + ' | ' + f0(r.meta?.load4Ms) + ' | ' + mp(r, 'pan-1-of-4') + ' | ' + mp(r, 'crosshair-1-of-4') + ' | ' + cell(r, 'theme-all-4') + ' | ' + mb(m?.managedHeap) + ' | ' +
    (m?.extra?.physFootprintBytes != null ? mb(m.extra.physFootprintBytes) : mb(m?.extra?.wasmMemoryBytes)) + (r.error ? ' (ERR: ' + r.error.split('\n')[0].slice(0, 60) + ')' : '') + ' |');
}

md.push('\n### Long-running churn (create chart → 3 symbol loads → indicator toggles → pan → dispose, repeated)\n');
md.push('| Platform · library | duration | iterations | managed heap start → end | footprint / wasm start → end | GC pause total | notes |');
md.push('|---|---|---|---|---|---|---|');
for (const [label, name] of [['Mac Catalyst · ScottPlot', 'maccatalyst_scottplot_soak_n10000_i4_m'], ['Mac Catalyst · LiveCharts2', 'maccatalyst_livecharts_soak_n10000_i4_m'], ['WASM AOT · ScottPlot', 'wasm_scottplot_soak_n10000_i4_aot'], ['WASM AOT · LiveCharts2 CPU (1k)', 'wasm_livecharts_soak_n1000_i4_aot']]) {
  const r = load(name); if (!r) { md.push('| ' + label + ' | n/a ||||||'); continue; }
  const mem = r.memory ?? []; const a = mem[0], b = mem.at(-1);
  const fp = x => x?.extra?.physFootprintBytes ?? x?.extra?.platform?.physFootprintBytes ?? x?.extra?.wasmMemoryBytes ?? x?.extra?.platform?.wasmMemoryBytes;
  const series = mem.filter(x => x.label?.startsWith('iter')).map(x => (fp(x) / 1048576).toFixed(0)).join('→');
  md.push('| ' + label + ' | ' + (r.meta?.iterations != null ? '≈' + (r.n === 1000 ? 90 : 120) + ' s' : '–') + ' | ' + (r.meta?.iterations ?? '–') + ' | ' + mb(a?.managedHeap) + ' → ' + mb(b?.managedHeap) + ' | ' + mb(fp(a)) + ' → ' + mb(fp(b)) + ' | ' + f0(b?.pauseMs) + ' ms | ' + (r.error ? 'ERR ' + r.error.split('\n')[0].slice(0, 80) : 'MB per 10 iters: ' + series.slice(0, 120)) + ' |');
}

md.push('\n### Blazor Web App: Interactive Server UI + Interactive WebAssembly chart island under simulated latency\n');
md.push('| Library | RTT | pan med/p95 (local) | zoom med | crosshair med | hub command RTT med | tick server→painted med / p95 | ticks recv (50 sent) | server-UI → island symbol switch | history bytes | island ready |');
md.push('|---|---|---|---|---|---|---|---|---|---|---|');
for (const lib of ['scottplot', 'livecharts']) for (const rtt of [0, 25, 50, 100, 200]) {
  const r = load('web_islands_' + lib + '_rtt' + rtt); if (!r) continue; const i = r.island;
  if (!i) { md.push('| ' + lib + ' | ' + rtt + ' | ERR ' + (r.error || '').slice(0, 80) + ' |||||||||'); continue; }
  const p = n => i.phases?.find(x => x.name === n);
  md.push('| ' + lib + ' | ' + rtt + ' ms | ' + f0(p('pan')?.summary?.median) + ' / ' + f0(p('pan')?.summary?.p95) + ' | ' + f0(p('zoom')?.summary?.median) + ' | ' + f0(p('crosshair')?.summary?.median) + ' | ' + f0(i.commandRoundTripMs?.median) + ' | ' +
    f0(i.tickLatencyMs?.median) + ' / ' + f0(i.tickLatencyMs?.p95) + ' | ' + i.ticksReceived + ' | ' + f0(r.serverUiToIslandMs) + ' ms | ' + ((i.initialLoad?.bytes ?? 0) / 1e6).toFixed(2) + ' MB | ' + f0(r.timeToIslandReadyMs) + ' ms |');
}
const out = load('web_outage_scottplot_rtt0');
if (out) md.push('\n_Connection outage test (ScottPlot island): chart interactive while offline = **' + out.chartInteractiveWhileOffline + '**, Blazor Server reconnect UI shown = ' + out.reconnectUiShown + ', market-data hub reconnected = ' + out.hubReconnected + (out.hubReconnectMs != null ? ' (' + out.hubReconnectMs + ' ms after network restored)' : '') + '._');
const nest = load('web_nested');
if (nest) md.push('\n_Nesting test: ' + ((nest.log || []).find(l => /NotSupportedException/.test(l)) || '').replace(/^error: \[[^\]]+\] Error: /, '').slice(0, 260) + '_');
fs.writeFileSync(path.join(ROOT, 'results', 'v2', 'tables.md'), md.join('\n') + '\n');
console.log('ok');
