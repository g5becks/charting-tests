// Builds results/v3/tables.md from results/v3/raw/*.json (+ .proc.json process samples).
import fs from 'node:fs'; import path from 'node:path'; import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const RAW = path.join(ROOT, 'results/v3/raw');
const LIB = { lwc: 'Lightweight Charts', uplot: 'uPlot', kline: 'KLineChart' };
const load = n => { try { const d = JSON.parse(fs.readFileSync(path.join(RAW, n + '.json'), 'utf8')); let p = null; try { p = JSON.parse(fs.readFileSync(path.join(RAW, n + '.proc.json'), 'utf8')); } catch { } return { d, p }; } catch { return null; } };
const f0 = x => x == null || Number.isNaN(x) ? '–' : Math.round(x).toString();
const f1 = x => x == null || Number.isNaN(x) ? '–' : (Math.round(x * 10) / 10).toString();
const pp = s => s && s.n ? f0(s.p50) + ' / ' + f0(s.p95) : '–';
const ppp = s => s && s.n ? f0(s.p50) + ' / ' + f0(s.p95) + ' / ' + f0(s.p99) : '–';
const med = a => { if (!a || !a.length) return null; const s = [...a].sort((x, y) => x - y); return s[Math.floor(s.length / 2)]; };
const mb = b => b == null ? '–' : f0(b / 1048576);
function peak(p, ...groups) { if (!p?.samples?.length) return null; let m = 0; for (const s of p.samples) { let t = 0; for (const g of groups) t += s.groups[g]?.rssKB ?? 0; m = Math.max(m, t); } return m / 1024; }
function cpuS(p, ...groups) { if (!p?.samples?.length) return null; const a = p.samples[0], b = p.samples.at(-1); let t = 0; for (const g of groups) t += (b.groups[g]?.cpuS ?? 0) - (a.groups[g]?.cpuS ?? 0); return t; }
const out = [];
const T = (title, head, rows, note) => { out.push('', '#### ' + title, '', '| ' + head.join(' | ') + ' |', '|' + head.map(() => '---').join('|') + '|', ...rows.map(r => '| ' + r.join(' | ') + ' |')); if (note) out.push('', note); };
const s = (d, hz) => d?.stream?.[String(hz)]?.charts?.[0];
const rendererGroups = p => p?.host === 'web' ? ['renderer', 'gpu', 'browserOther'] : ['webcontent', 'webkitGpu', 'webkitNet'];
const hostGroup = p => p?.host === 'web' ? ['server'] : ['app'];

function mainRow(label, r) {
  const { d, p } = r;
  const i = d.interactions || {};
  return [label, f0(d.firstPaintMs), mb(d.firstLoad?.[0]?.bytes), f0(med(d.symbolSwitchMs)), pp(i.pan?.presented), f1(i.pan?.busy?.p50), pp(i.zoom?.presented), pp(i.crosshair?.presented), f1(i.crosshair?.busy?.p50),
    pp(d.theme?.presented), pp(d.visibility?.presented), f0(med(d.indicatorAddMs)), pp(s(d, 10)?.js?.tickToPresented), f0(s(d, 10)?.js?.frames?.fps), f0(s(d, 30)?.js?.frames?.fps), pp(d.combined?.panWhileStreaming?.presented),
    mb(d.memoryEnd?.js?.jsHeapUsed), f0(peak(p, ...rendererGroups(p))), f0(peak(p, ...hostGroup(p))), (s(d, 10)?.checksum?.match && d.checksumAfterCombined?.match) ? 'yes' : (d.error ? 'ERROR' : 'NO')];
}
const MAINHEAD = ['Library', 'first chart ms', 'load MB', 'symbol switch ms', 'pan p50/p95', 'pan draw ms', 'zoom p50/p95', 'crosshair p50/p95', 'crosshair draw ms', 'theme', 'indicator visibility', 'indicator add ms', '10 Hz tick→screen p50/p95', '10 Hz fps', '30 Hz fps', 'pan while streaming p50/p95', 'JS heap MB', 'browser/WebView peak RSS MB', '.NET process peak RSS MB', 'state correct'];

for (const n of [1000, 10000, 25000, 100000]) {
  const rows = []; for (const lib of Object.keys(LIB)) { const r = load('web_' + lib + '_n' + n + '_full'); if (r) rows.push(mainRow(LIB[lib], r)); }
  if (rows.length) T('Full history mirrored to the renderer — ' + n.toLocaleString() + ' candles, 4 indicators, 500 visible (Interactive Server, Chrome)', MAINHEAD, rows);
}
{ const rows = []; for (const lib of Object.keys(LIB)) for (const w of [2000, 5000, 10000, 20000]) { const r = load('web_' + lib + '_n100000_w' + w); if (!r) continue; const row = mainRow(LIB[lib] + ' · window ' + w.toLocaleString(), r); const h = r.d.history; row.splice(1, 0, h ? pp(h.load) + (h.load?.n ? '' : ' (timeout)') : '–', r.d.checksumAfterHistory ? (r.d.checksumAfterHistory.match ? 'yes' : 'NO') : '–', r.d.drawingPersistence ? (r.d.drawingPersistence.present ? 'kept' : 'LOST') : '–'); rows.push(row); }
  if (rows.length) T('Windowed: 100,000 candles in .NET, bounded window in the renderer (4 indicators, 500 visible)', [MAINHEAD[0], 'history page p50/p95 ms', 'data correct after paging', 'user drawing after eviction+reload', ...MAINHEAD.slice(1)], rows); }
{ const rows = []; for (const lib of Object.keys(LIB)) for (const ind of [1, 4, 10, 25]) { const r = load(ind === 4 ? 'web_' + lib + '_n25000_full' : 'web_' + lib + '_n25000_i' + ind); if (r) rows.push(mainRow(LIB[lib] + ' · ' + ind + ' ind', r)); }
  if (rows.length) T('Indicator count — 25,000 candles, full history, 500 visible', MAINHEAD, rows); }
{ const rows = []; for (const lib of Object.keys(LIB)) for (const v of [200, 500, 2000, 10000]) { const r = load(v === 500 ? 'web_' + lib + '_n25000_full' : 'web_' + lib + '_n25000_v' + v); if (r) rows.push(mainRow(LIB[lib] + ' · ' + v + ' visible', r)); }
  if (rows.length) T('Visible range — 25,000 candles, 4 indicators', MAINHEAD, rows); }
{ const rows = []; for (const lib of Object.keys(LIB)) { const r = load('web_' + lib + '_n250000_i10_full'); if (r) rows.push(mainRow(LIB[lib], r)); }
  if (rows.length) T('Stress — 250,000 candles fully mirrored, 10 indicators', MAINHEAD, rows); }
{ const rows = [];
  for (const lib of Object.keys(LIB)) for (const c of [2, 4]) { const r = load('web_' + lib + '_c' + c); if (!r) continue; const st = r.d.stream?.['10']?.charts || []; const st30 = r.d.stream?.['30']?.charts || [];
    rows.push([LIB[lib], c, f0(r.d.firstPaintMs), pp(r.d.interactions?.pan?.presented), st.map(x => f0(x.js?.frames?.fps)).join(','), st.map(x => pp(x.js?.tickToPresented)).join('; '), st30.map(x => f0(x.js?.frames?.fps)).join(','), pp(r.d.combined?.panWhileStreaming?.presented), mb(r.d.memoryEnd?.js?.jsHeapUsed), f0(peak(r.p, 'renderer', 'gpu', 'browserOther')), st.every(x => x.checksum?.match) ? 'yes' : 'NO']); }
  if (rows.length) T('Multiple charts — 25,000 candles each, 5,000-bar window, 4 indicators, all streaming', ['Library', 'charts', 'all charts painted ms', 'pan (chart 1) p50/p95', '10 Hz fps per chart', '10 Hz tick→screen per chart', '30 Hz fps per chart', 'pan while all stream', 'JS heap MB', 'browser peak RSS MB', 'correct'], rows); }
{ const rows = [];
  for (const cfg of ['n25000_full', 'n100000_w5000']) for (const lib of Object.keys(LIB)) for (const [host, pre] of [['Server+Chrome', 'web_'], ['Server+WebKit', 'webkit_'], ['Photino (WKWebView)', 'photino_'], ['MAUI Hybrid (WKWebView)', 'maui_']]) {
    const nm = pre === 'web_' && cfg === 'n100000_w5000' ? 'web_' + lib + '_n100000_w5000' : pre + lib + '_' + cfg; const r = load(nm); if (!r) continue; const row = mainRow(LIB[lib] + ' · ' + host + ' · ' + cfg.replace('_full', ' full').replace('_w', ' window '), r); rows.push(row); }
  if (rows.length) T('Hosts — same workload in each host', MAINHEAD, rows, 'WebKit (Photino, MAUI, Playwright WebKit) has no JS heap API; use the WebView peak RSS. WebKit timers are 1 ms granular.'); }
{ const rows = [];
  for (const lib of Object.keys(LIB)) for (const rtt of [0, 25, 50, 100, 200]) { const r = load('remote_' + lib + '_rtt' + rtt); if (!r) continue; const d = r.d;
    rows.push([LIB[lib], rtt, pp(d.interactions?.pan?.presented), pp(d.interactions?.crosshair?.presented), pp(s(d, 5)?.js?.tickToPresented), pp(s(d, 5)?.js?.transport), f0(med(d.chartToServerAckMs)), f0(med(d.symbolSwitchMs)), f0(med(d.indicatorAddMs)), d.history ? pp(d.history.load) : '–', f0(d.firstPaintMs), s(d, 5)?.checksum?.match ? 'yes' : 'NO']); }
  for (const lib of Object.keys(LIB)) for (const v of ['rtt100_4mbit', 'rtt100_1mbit']) { const r = load('remote_' + lib + '_' + v); if (!r) continue; const d = r.d;
    rows.push([LIB[lib], v, pp(d.interactions?.pan?.presented), pp(d.interactions?.crosshair?.presented), pp(s(d, 5)?.js?.tickToPresented), pp(s(d, 5)?.js?.transport), f0(med(d.chartToServerAckMs)), f0(med(d.symbolSwitchMs)), f0(med(d.indicatorAddMs)), d.history ? pp(d.history.load) : '–', f0(d.firstPaintMs), s(d, 5)?.checksum?.match ? 'yes' : 'NO']); }
  if (rows.length) T('Interactive Server through a latency proxy (round-trip time = 2 × one-way delay)', ['Library', 'RTT ms', 'pan p50/p95 (local)', 'crosshair p50/p95 (local)', 'tick→screen p50/p95', 'server→browser transport p50/p95', 'chart→server ack ms', 'symbol switch ms', 'indicator add ms', 'history page p50/p95', 'first chart ms (after page load)', 'correct'], rows); }
{ const rows = [];
  for (const f of fs.readdirSync(RAW).filter(f => /^transfer_.*\.json$/.test(f) && !f.endsWith('.proc.json'))) { const d = JSON.parse(fs.readFileSync(path.join(RAW, f), 'utf8')); for (const x of d.transfer || []) rows.push([d.host, x.size.toLocaleString(), x.kind, f1(x.encodeMedMs), f1(x.jsDecodeMedMs), f1(x.wallMedMs), mb(x.payloadBytes) === '0' ? f0(x.payloadBytes / 1024) + ' KB' : f1(x.payloadBytes / 1048576) + ' MB', x.wireBytes ? f1(x.wireBytes / 1048576) + ' MB' : '–', f0(x.netAllocPerRep / 1024) + ' KB']); }
  if (rows.length) T('Data transfer strategies (12 columns per bar: time, OHLCV, 6 indicator outputs)', ['Host', 'bars', 'encoding', '.NET encode ms', 'JS decode ms', 'end-to-end ms', 'payload', 'bytes on the wire', '.NET alloc per transfer'], rows); }
{ const rows = [];
  for (const f of fs.readdirSync(RAW).filter(f => /^soak_.*\.json$/.test(f) && !f.endsWith('.proc.json'))) { const r = load(f.replace('.json', '')); const d = r.d; const sm = d.soak || []; if (!sm.length) continue;
    const first = sm[Math.min(1, sm.length - 1)], last = sm.at(-1);
    rows.push([f.replace('.json', ''), d.soakCycles, f0(last.t / 60) + ' min', mb(first.js?.jsHeapUsed) + ' → ' + mb(last.js?.jsHeapUsed), mb(first.managedBytes) + ' → ' + mb(last.managedBytes), mb(first.workingSet) + ' → ' + mb(last.workingSet), r.p ? f0(r.p.samples[Math.floor(r.p.samples.length * 0.1)]?.groups?.renderer?.rssKB / 1024) + ' → ' + f0(r.p.samples.at(-1)?.groups?.renderer?.rssKB / 1024) : '–', d.checksumEnd?.match ? 'yes' : 'NO']); }
  if (rows.length) T('Soak (symbol/timeframe changes, indicator add/remove, history paging, drawings, chart dispose/recreate, 5 Hz stream)', ['Run', 'cycles', 'duration', 'JS heap MB (cycle 2 → end)', '.NET managed MB', '.NET process WS MB', 'renderer RSS MB', 'state correct'], rows); }
{ const rows = [];
  for (const lib of Object.keys(LIB)) for (const [host, pre] of [['Photino', 'photino_'], ['MAUI Hybrid', 'maui_']]) for (const cfg of ['n25000_full', 'n100000_w5000']) {
    const r = load(pre + lib + '_' + cfg); if (!r) continue; const d = r.d, p = r.p;
    const launch = p?.launchEpochMs ?? (p?.samples?.[0]?.t), startup = d.firstPaintEpochMs && launch ? d.firstPaintEpochMs - launch : null;
    const appCpu = cpuS(p, 'app'), wcCpu = cpuS(p, 'webcontent', 'webkitGpu');
    rows.push([LIB[lib], host, cfg.replace('_full', ' full').replace('_w', ' window '), f0(startup), f0(d.firstPaintMs), f0(peak(p, 'app')), f0(peak(p, 'webcontent')), f0(peak(p, 'webkitGpu')), f0(peak(p, 'app', 'webcontent', 'webkitGpu', 'webkitNet')),
      f1(appCpu), f1(wcCpu), pp(d.interactions?.pan?.presented), pp(s(d, 10)?.js?.tickToPresented), pp(s(d, 10)?.js?.transport), f0(s(d, 30)?.js?.frames?.fps), d.memoryEnd?.js?.ipcIn ? f1(d.memoryEnd.js.ipcIn / 1048576) + ' MB' : '–']); }
  if (rows.length) T('Photino vs MAUI Blazor Hybrid (same RCL, same workload; WKWebView in both)', ['Library', 'host', 'config', 'process launch → first chart ms', 'page start → first chart ms', 'app process peak RSS MB', 'WebContent peak RSS MB', 'WebKit GPU peak RSS MB', 'total peak RSS MB', 'app CPU s (run)', 'WebKit CPU s (run)', 'pan p50/p95', '10 Hz tick→screen p50/p95', '.NET→JS transport p50/p95', '30 Hz fps', 'IPC bytes .NET→JS (run)'], rows); }
fs.writeFileSync(path.join(ROOT, 'results/v3/tables.md'), out.join('\n') + '\n');
console.log(out.join('\n'));
