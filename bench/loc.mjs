// Code-reuse accounting for the v2 prototypes: non-blank, non-comment lines per file, grouped by category.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const S = p => path.join(ROOT, 'src', p);
// [file glob root, category, sharedness, library, purpose]
const cats = [
  ['ChartEval.Engine', 'Indicator engine stand-in (no UI deps)', 'shared', 'none', 'product'],
  ['Fin.Core/WorkspaceState.cs', 'App state contract', 'shared', 'none', 'product'],
  ['Fin.Core/Bench.cs', 'Benchmark runner', 'shared', 'none', 'bench'],
  ['Fin.Core/JsonOut.cs', 'Benchmark serialisation', 'shared', 'none', 'bench'],
  ['Fin.Core/Trace.cs', 'Diagnostics', 'shared', 'none', 'bench'],
  ['Fin.UI/Workspace.razor', 'Workspace UI (toolbar, watchlist, chart grid, dialog)', 'shared', 'none', 'product'],
  ['Fin.UI/ChartSlot.razor', 'Chart slot (platform seam)', 'shared', 'none', 'product'],
  ['Fin.UI/IChartPlatform.cs', 'Platform contract', 'shared', 'none', 'product'],
  ['Fin.UI/Pages/WorkspacePage.razor', 'Routes', 'shared', 'none', 'product'],
  ['Fin.UI/wwwroot/fin.css', 'Styles', 'shared', 'none', 'product'],
  ['Fin.UI/Pages/BenchPage.razor', 'Benchmark page', 'shared', 'none', 'bench'],
  ['Fin.ScottPlot/SpFinancialChart.cs', 'ScottPlot chart definition (panes, axes, theme, crosshair, drawings)', 'shared', 'scottplot', 'product'],
  ['Fin.ScottPlot/EnginePlottables.cs', 'ScottPlot zero-copy custom plottables', 'shared', 'scottplot', 'product'],
  ['Fin.ScottPlot/SpBenchTarget.cs', 'ScottPlot benchmark adapter', 'shared', 'scottplot', 'bench'],
  ['Fin.LiveCharts/LcFinancialChart.cs', 'LiveCharts chart definition (series, axes, sections, theme, drawings)', 'shared', 'livecharts', 'product'],
  ['Fin.LiveCharts/LcBenchTarget.cs', 'LiveCharts benchmark adapter', 'shared', 'livecharts', 'bench'],
  ['Fin.Maui/NativeChartHost.cs', 'Native view host (create/position/hide/dispose)', 'maui', 'both', 'product'],
  ['Fin.Maui/Components/NativeChartSlot.razor', 'Hybrid slot component', 'maui', 'none', 'product'],
  ['Fin.Maui/wwwroot/slots.js', 'Slot geometry observer (JS)', 'maui', 'none', 'product'],
  ['Fin.Maui/MauiChartPlatform.cs', 'Platform services (frame clock, metrics)', 'maui', 'none', 'product'],
  ['Fin.Maui/MainPage.xaml', 'XAML: WebView + native overlay', 'maui', 'none', 'product'],
  ['Fin.Maui/MainPage.xaml.cs', 'XAML code-behind', 'maui', 'none', 'product'],
  ['Fin.Maui/MauiProgram.cs', 'MAUI bootstrap', 'maui', 'none', 'product'],
  ['Fin.Maui/App.xaml.cs', 'MAUI app', 'maui', 'none', 'product'],
  ['Fin.Maui/Components/Routes.razor', 'Router', 'maui', 'none', 'product'],
  ['Fin.Maui/wwwroot/index.html', 'Host page', 'maui', 'none', 'product'],
  ['Fin.Maui/Components/HybridChecks.razor', 'Integration checks', 'maui', 'none', 'bench'],
  ['Fin.Maui/TraceLogger.cs', 'Diagnostics', 'maui', 'none', 'bench'],
  ['Fin.Maui/JsBridge.cs', 'Diagnostics', 'maui', 'none', 'bench'],
  ['Fin.Maui/wwwroot/jslog.js', 'Diagnostics (JS)', 'maui', 'none', 'bench'],
  ['Fin.Maui/wwwroot/ipclog.js', 'Diagnostics (JS)', 'maui', 'none', 'bench'],
  ['Fin.Web.Charts/WasmChart.razor', 'WASM chart slot (both libraries)', 'wasm', 'both', 'product'],
  ['Fin.Web.Charts/WasmChartPlatform.cs', 'Platform services (rAF clock, metrics)', 'wasm', 'none', 'product'],
  ['Fin.Web.Charts/wwwroot/wasm-bench.js', 'rAF clock + metrics (JS)', 'wasm', 'none', 'product'],
  ['Fin.Wasm', 'Standalone WASM host', 'wasm', 'none', 'product'],
  ['Fin.Web.Client/ChartIsland.razor', 'WASM island (history over HTTP, ticks over SignalR)', 'web', 'none', 'product'],
  ['Fin.Web.Client/Program.cs', 'WASM client bootstrap', 'web', 'none', 'product'],
  ['Fin.Web.Client/Pages', 'WASM workspace page', 'web', 'none', 'product'],
  ['Fin.Web', 'Server host (hub, history API, server UI, pages)', 'web', 'none', 'product'],
];
const lines = f => fs.readFileSync(f, 'utf8').split('\n').filter(l => l.trim() && !/^\s*(\/\/|@\*|\*|<!--)/.test(l)).length;
const walk = p => fs.statSync(p).isDirectory() ? fs.readdirSync(p).filter(x => !['bin', 'obj', 'Resources', 'Platforms', 'Properties', 'lib'].includes(x)).flatMap(x => walk(path.join(p, x))) : [p];
const seen = new Set(); const rows = [];
for (const [p, what, where, lib, purpose] of cats) {
  const files = walk(S(p)).filter(f => /\.(cs|razor|js|html|css|xaml)$/.test(f) && !seen.has(f));
  let n = 0, js = 0, xaml = 0; for (const f of files) { seen.add(f); const c = lines(f); n += c; if (f.endsWith('.js')) js += c; if (f.endsWith('.xaml')) xaml += c; }
  rows.push({ path: p, what, where, lib, purpose, files: files.length, lines: n, js, xaml });
}
const sum = (f) => rows.filter(f).reduce((a, r) => a + r.lines, 0);
const out = { rows, totals: {
  productShared: sum(r => r.purpose === 'product' && r.where === 'shared'),
  productSharedLibNeutral: sum(r => r.purpose === 'product' && r.where === 'shared' && r.lib === 'none'),
  productSharedScottPlot: sum(r => r.purpose === 'product' && r.where === 'shared' && r.lib === 'scottplot'),
  productSharedLiveCharts: sum(r => r.purpose === 'product' && r.where === 'shared' && r.lib === 'livecharts'),
  productMaui: sum(r => r.purpose === 'product' && r.where === 'maui'),
  productWasm: sum(r => r.purpose === 'product' && r.where === 'wasm'),
  productWeb: sum(r => r.purpose === 'product' && r.where === 'web'),
  js: rows.filter(r => r.purpose === 'product').reduce((a, r) => a + r.js, 0),
  xaml: rows.reduce((a, r) => a + r.xaml, 0),
  bench: sum(r => r.purpose === 'bench'),
} };
fs.writeFileSync(path.join(ROOT, 'results', 'v2', 'loc.json'), JSON.stringify(out, null, 1));
console.log(JSON.stringify(out.totals));
