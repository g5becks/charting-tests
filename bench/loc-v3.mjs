// Line counts for the v3 implementation (non-blank, non-comment lines), grouped the way REPORT.md §Code reuse uses them.
import fs from 'node:fs'; import path from 'node:path'; import { fileURLToPath } from 'node:url';
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
function count(f) {
  const t = fs.readFileSync(path.join(ROOT, f), 'utf8'); let n = 0, block = false;
  for (let l of t.split('\n')) {
    l = l.trim(); if (!l) continue;
    if (block) { if (l.includes('*/') || l.includes('*@') || l.includes('-->')) block = false; continue; }
    if (l.startsWith('/*') || l.startsWith('@*') || l.startsWith('<!--')) { if (!(l.includes('*/') || l.includes('*@') || l.includes('-->'))) block = true; continue; }
    if (l.startsWith('//') || l.startsWith('///')) continue;
    n++;
  }
  return n;
}
const groups = {
  'Engine stand-in (F# engine in production; not chart code)': ['src/Sts.Core/Studies.cs', 'src/Sts.Core/Series.cs'],
  'Shared C#: data window, binary frames, annotations, validation (ChartFeed)': ['src/Sts.Core/ChartFeed.cs', 'src/Sts.Core/Annotations.cs'],
  'Shared Razor chart component (C# API over the JS module)': ['src/Sts.Charts/StsChart.razor', 'src/Sts.Charts/ChartTypes.cs', 'src/Sts.Charts/ConnectionMonitor.cs'],
  'Shared workspace UI (Blazor Blueprint)': ['src/Sts.Workspace/Pages/Workspace.razor', 'src/Sts.Workspace/Pages/Account.razor', 'src/Sts.Workspace/StsLayout.razor', 'src/Sts.Workspace/StsRoutes.razor', 'src/Sts.Workspace/HostInfo.cs', 'src/Sts.Workspace/wwwroot/sts.css'],
  'Shared JS: store/decoder/history paging/staleness (all libraries)': ['src/Sts.Charts/wwwroot/sts-core.js', 'src/Sts.Charts/wwwroot/sts-chart.js'],
  'Shared JS: drawing tools + annotation renderer (LWC and uPlot only)': ['src/Sts.Charts/wwwroot/sts-draw.js'],
  'JS adapter: Lightweight Charts': ['src/Sts.Charts/wwwroot/lwc.js'],
  'JS adapter: uPlot': ['src/Sts.Charts/wwwroot/uplot.js'],
  'JS adapter: KLineChart': ['src/Sts.Charts/wwwroot/kline.js'],
  'Host: Blazor Web App (Interactive Server)': ['src/Sts.Web/Program.cs', 'src/Sts.Web/App.razor', 'src/Sts.Web/Connection.cs'],
  'Host: Photino': ['src/Sts.Photino/Program.cs', 'src/Sts.Photino/wwwroot/index.html'],
  'Host: MAUI Blazor Hybrid': ['src/Sts.Maui/MauiProgram.cs', 'src/Sts.Maui/MainPage.xaml', 'src/Sts.Maui/MainPage.xaml.cs', 'src/Sts.Maui/App.xaml', 'src/Sts.Maui/App.xaml.cs', 'src/Sts.Maui/wwwroot/index.html', 'src/Sts.Maui/Platforms/MacCatalyst/AppDelegate.cs', 'src/Sts.Maui/Platforms/MacCatalyst/Program.cs', 'src/Sts.Maui/Platforms/MacCatalyst/SceneDelegate.cs'],
  'Benchmark/test harness (not product code)': ['src/Sts.Workspace/Pages/Bench.razor', 'src/Sts.Workspace/Pages/UiChecks.razor', 'src/Sts.Workspace/UiChecksCore.razor', 'src/Sts.Workspace/wwwroot/ui-checks.js', 'src/Sts.Charts/wwwroot/sts-bench.js', 'src/Sts.Core/Wire.cs', 'src/Sts.Maui/Components/NativeOverlay.razor', 'src/Sts.Photino/wwwroot/ipc.js'],
  'v2 ScottPlot native host pieces (Architecture A, for comparison)': ['src/Fin.Maui/NativeChartHost.cs', 'src/Fin.Maui/Components/NativeChartSlot.razor', 'src/Fin.Maui/wwwroot/slots.js', 'src/Fin.Maui/MauiChartPlatform.cs', 'src/Fin.ScottPlot/EnginePlottables.cs', 'src/Fin.ScottPlot/SpFinancialChart.cs', 'src/Fin.Web.Charts/WasmChart.razor', 'src/Fin.Web.Charts/WasmChartPlatform.cs', 'src/Fin.Web.Client/Pages/WorkspaceWasm.razor', 'src/Fin.Web.Client/Program.cs', 'src/Fin.Web/Program.cs'],
};
const out = {};
for (const [g, files] of Object.entries(groups)) out[g] = { lines: files.reduce((s, f) => s + (fs.existsSync(path.join(ROOT, f)) ? count(f) : 0), 0), files: Object.fromEntries(files.filter(f => fs.existsSync(path.join(ROOT, f))).map(f => [f, count(f)])) };
fs.writeFileSync(path.join(ROOT, 'results/v3/loc.json'), JSON.stringify(out, null, 1));
for (const [g, v] of Object.entries(out)) console.log(String(v.lines).padStart(6), ' ', g);
