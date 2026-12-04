# STS charting investigation: prototypes and benchmarks

The current report is [REPORT.md](REPORT.md), the final v3 study. It compares Lightweight Charts, uPlot and KLineChart in a shared Blazor client: Interactive Server in the browser, Photino and MAUI Blazor Hybrid on the desktop, a Blazor Blueprint workspace, and ScottPlot as the reference. The previous reports are in [docs/](docs/).

## v3 layout (JavaScript charts in a shared Blazor client)

| Path | What |
|---|---|
| `src/Sts.Core` | ChartFeed: full history + studies (F# engine stand-in) + annotations in .NET; bounded window mirrored to the renderer as binary columnar frames; coalescing, paging, validation |
| `src/Sts.Charts` | Shared Razor component `StsChart` + ES modules: `sts-core.js` (decoder, window store, paging, staleness), `sts-draw.js` (drawing tools for LWC/uPlot), `lwc.js` / `uplot.js` / `kline.js` adapters, vendored libraries in `wwwroot/lib` |
| `src/Sts.Workspace` | Shared Blazor Blueprint workspace (`/`), `/account`, benchmark page `/bench3`, overlay checks `/ui-checks` |
| `src/Sts.Web` | Blazor Web App, Interactive Server only (no WASM, no API, no hub); CircuitHandler-driven resync |
| `src/Sts.Photino` | Photino.Blazor desktop host |
| `src/Sts.Maui` | MAUI Blazor Hybrid (Mac Catalyst) host; `/native-overlay` puts the v2 native ScottPlot view under the same Blueprint overlays |
| `bench/v3-*.mjs` | Drivers (process sampling, latency/bandwidth proxy, outage/restart, Playwright trusted input), matrix runners, analysis |
| `results/v3/` | Raw results, tables, screenshots, LOC, project health |

Prerequisites: .NET SDK 11.0.100 (+ `maui` workload for the MAUI host), Xcode 27.2, Node 20+ (`cd bench && npm install`, then `npx playwright-core install webkit` for WebKit runs), Google Chrome. Commands are in REPORT.md §25.

---

## v2 layout (ScottPlot vs LiveCharts2; report: docs/report-v2-scottplot-vs-livecharts.md)

| Path | What |
|---|---|
| `src/ChartEval.Engine` | Deterministic market data + indicators + drawings (no UI deps); binary wire format; NativeAOT-clean |
| `src/Fin.Core` | `WorkspaceState`, `IBenchTarget`, `BenchRunner` (shared benchmark runner), trim-safe JSON |
| `src/Fin.UI` | Shared RCL: `Workspace.razor`, `ChartSlot` (platform seam), `/bench` page |
| `src/Fin.ScottPlot` / `src/Fin.LiveCharts` | One platform-neutral chart definition per library + benchmark adapter |
| `src/Fin.Maui` | MAUI Blazor Hybrid (Mac Catalyst): native overlay host, slot component, CADisplayLink clock, `/hybrid-checks` |
| `src/Fin.Web.Charts` | WASM chart slot (`BlazorPlot`/`BlazorPlotGL`, LiveCharts `CartesianChart`), rAF clock |
| `src/Fin.Wasm` | Standalone Blazor WASM host (architecture 3 + browser benchmarks) |
| `src/Fin.Web` + `src/Fin.Web.Client` | Blazor Web App: Interactive Server UI, SignalR market hub, WASM chart island (`/islands`), whole-workspace WASM page (`/trade`), nesting test (`/nested`) |
| `src/Fin.EngineAot` | NativeAOT probe for the engine without UI |
| `bench/maui-driver.mjs`, `wasm-driver.mjs`, `web-driver.mjs`, `web-check.mjs` | Drivers (process sampling, latency proxy, Playwright) |
| `bench/run-v2-matrix.mjs`, `analyze-v2.mjs`, `loc.mjs` | Matrix, tables, code-reuse counts → `results/v2/` |

Prerequisites: .NET SDK 11.0.100 with the `maui` **and `wasm-tools`** workloads (wasm-tools is needed to link
SkiaSharp into `dotnet.wasm` and for WASM AOT), Xcode 27.2, Node 20+ (`cd bench && npm install`; `npx playwright-core install webkit`
for the WebKit runs), Google Chrome. Commands are in REPORT.md §18.

---

## v1 (first study): Lightweight Charts / Radzen / ScottPlot-image survey

A standalone harness, independent of the STS application, that compares candidate charting libraries in the two required
Blazor hosting models. The findings are in [REPORT.md](REPORT.md).

## Layout

| Path | What |
|---|---|
| `src/ChartEval.Engine` | Stand-in indicator engine: deterministic OHLCV generator (5-min bars, 09:30–16:00 Mon–Fri sessions), SMA/RSI, pivot-based RSI divergence detector, drawing model. **No chart-library references.** Columnar `NumBuffer<T>` storage (one primitive array per column). |
| `src/ChartEval.Charts` | Shared Razor Class Library: one adapter per library behind `IBenchChart`, the benchmark page (`/bench`), gate pages (`/gate/{lib}`), JS helpers. |
| `src/ChartEval.Charts/Charts/LwcChart.razor` + `wwwroot/lwc-adapter.js` | TradingView Lightweight Charts v5 via JS interop (binary Float64 transfer, native panes, primitives plugin for drawings). |
| `src/ChartEval.Charts/Charts/RadzenFinChart.razor` | Radzen.Blazor 13.4 SVG charts (3 synchronised charts, data virtualised to the visible window). |
| `src/ChartEval.Charts/Charts/ScottPlotRenderer.cs` + `ScottPlotImageChart.razor` | ScottPlot 5 rendered **in .NET** to PNG and shown in an `<img>` (zero-copy custom plottables over engine buffers). |
| `src/ChartEval.Charts/Gate/*` | Unmodified `ScottPlot.Blazor` and `LiveChartsCore.SkiaSharpView.Blazor` controls (gate test only). |
| `src/ChartEval.Server` | Blazor Web App, Interactive Server render mode. |
| `src/ChartEval.Hybrid` | Blazor Hybrid host using **Photino.Blazor** (BlazorWebView core + WKWebView, in-process, no HTTP server). See the caveat below. |
| `src/ChartEval.Micro` | .NET-only micro benchmarks (render/encode cost, scaling, payload sizes). |
| `bench/driver.mjs` | Runs one scenario in one host. Starts Kestrel + headed Chrome via Playwright (optional latency proxy) or launches the Hybrid app, and samples CPU/RSS of every involved OS process every 200 ms. |
| `bench/run-matrix.mjs` | Full matrix (resumable). |
| `bench/analyze.mjs` | Produces `results/tables.md`, `results/summary.json`, `results/phases.csv`. |

### Hybrid host caveat

Xcode is not installed on the evaluation machine, so a .NET MAUI (Mac Catalyst) app could not be built. The Hybrid
host uses Photino.Blazor instead. It is built on the same `Microsoft.AspNetCore.Components.WebView` `WebViewManager`
that MAUI's `BlazorWebView` uses (pinned to 11.0.0), runs in-process, and talks to a native WKWebView over string IPC
with no HTTP server. On macOS, MAUI's `BlazorWebView` also hosts a WKWebView. Rendering, JS-interop and IPC behaviour
should therefore be representative. MAUI-specific overhead (Mac Catalyst UI thread, the `app://` scheme handler) was
not measured. To use a real MAUI host, add the RCL to a `dotnet new maui-blazor` project and register
`AddRadzenComponents()` and an `IBenchResultSink`; the components need no changes.

## Prerequisites

- .NET SDK 11.0.100
- Node 20+ (`cd bench && npm install`; this installs `playwright-core` and `lightweight-charts`)
- Google Chrome (the driver launches `channel: 'chrome'`)
- macOS for the Hybrid host as configured (Photino supports Windows/Linux too)

## Commands

```sh
dotnet build ChartEval.slnx -c Release
dotnet publish src/ChartEval.Server -c Release -o out/server
dotnet publish src/ChartEval.Hybrid -c Release -o out/hybrid

# .NET-side micro benchmarks (~1 min)
dotnet run -c Release --project src/ChartEval.Micro -- results/micro.json

# Gate tests (each writes results/raw/gate_<host>_<lib>.json)
for g in lwc radzen scottplot scottplot-blazor livecharts-blazor; do
  node bench/driver.mjs --host server --path /gate/$g --name gate_server_${g}_shot --timeout 90
  node bench/driver.mjs --host hybrid --path /gate/$g --name gate_hybrid_${g}_shot --expect gate_hybrid_$g.json --timeout 60
done

# One scenario
node bench/driver.mjs --host server --path "/bench?lib=lwc&n=100000&ind=4&vis=500" --name server_lwc_demo
node bench/driver.mjs --host hybrid --path "/bench?lib=radzen&n=100000&ind=4&vis=500" --name hybrid_radzen_demo --expect hybrid_radzen_n100000_i4_v500

# Full matrix (about 1 hour, resumable) + tables
node bench/run-matrix.mjs
node bench/analyze.mjs
```

Manual exploration: run `dotnet out/server/ChartEval.Server.dll --urls http://127.0.0.1:5000` and open `/` (links to every gate and demo page).

## What one benchmark run does (`/bench`)

Every run uses identical deterministic data (seed 42) and an identical workload (`Pages/Bench.razor`):

1. Load and render: 1 cold run + 2–3 warm runs; the component is re-created each time.
2. Browser-initiated interactions: 20 pans (10% of the viewport), 20 zooms (×1.25 / ÷1.25), 30 crosshair moves (3 warm-up each).
   They start in JS, as a mouse gesture would. For Radzen and ScottPlot that means a JS→.NET round trip.
3. .NET-initiated updates: 30 × update current candle, 30 × append, 10 × indicator recompute (parameter change, full series), 10 × add line+label, 30 × modify, 10 × remove.
4. Streaming at 1, 10 and 30 updates/s for 5 s each. Every 10th tick appends; a rAF frame monitor runs alongside.

Every operation is timed until the browser has produced the next frame (rAF followed by a post-frame task), so the
resolution is one display frame (~16.7 ms at 60 Hz). Per phase it also records: bytes and messages on the
.NET↔browser transport (WebSocket frames in Server; `window.external` IPC strings in Hybrid), .NET allocations,
and .NET CPU time. The driver adds OS-level CPU% and RSS for the .NET host, the browser renderer / WKWebView
WebContent process, and the GPU process.
