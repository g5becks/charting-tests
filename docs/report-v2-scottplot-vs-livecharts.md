# AgentX — ScottPlot vs. LiveCharts2 for a shared Blazor client (native desktop + WebAssembly)

_2026-12-04 · Apple M5 (10-core), 24 GB, macOS 27.2.1 · .NET SDK 11.0.100 · MAUI 11.0.100.1 · Xcode 27.2 · Mac Catalyst arm64 · Chrome (Playwright, headed) + Playwright WebKit 2388 · Release builds everywhere._
_The earlier multi-library survey (Lightweight Charts, Radzen, server-rendered ScottPlot) is preserved in [docs/report-v1-library-survey.md](docs/report-v1-library-survey.md)._

## Executive summary

**ScottPlot is the only one of the two that can carry a TradingView-style trading client. LiveCharts2 is not viable at
financial data volumes.** Both libraries do run in both required environments: native SkiaSharp views in a genuine
MAUI Blazor Hybrid app, and SkiaSharp-in-WebAssembly in the browser.

| | ScottPlot 5.1.59 | LiveCharts2 2.2.0 |
|---|---|---|
| Native Mac Catalyst rendering inside a Razor UI | ✅ `MauiPlot` (SKCanvasView) | ✅ `CartesianChart` (SKCanvasView or SKGLView) |
| Local WebAssembly rendering, interactions without server round trips | ✅ `BlazorPlot` / `BlazorPlotGL` | ✅ only with CPU raster; the **default WebGL path is broken** (5.2 s first chart at 1k candles, 1.8 GB WASM memory, frames stop completing) |
| Cost vs. history size (pan, 1k → 100k candles) | **flat**: 2–7 ms draw on native, 6–9 ms in WASM; every change on the next display frame | **linear in history**: native pan 33 ms at 1k, 110 ms at 10k, 259 ms at 25k, 519 ms at 50k; WASM 810 ms at 10k |
| Long-running churn (create → load → dispose) | flat: 340 cycles in 2 min, footprint steady ≈148 MB | **unbounded growth**: 50 cycles → 5.8 GB managed heap, 6.3 GB footprint, 33.6 s of GC pauses |
| Same chart definition on desktop and browser | yes: one `SpFinancialChart` (224 lines) drives both controls | yes: one `LcFinancialChart` (177 lines) bound by both controls |
| Weighted score (§17) | **3.94 / 5** | 2.04 / 5 |

**What a single shared Blazor client looks like:**
- **Feasible today:** shared Razor UI, shared state contracts and one shared chart definition per library. Only a thin
  platform chart slot differs: **348 lines for MAUI** (native view host, slot, frame clock) and **150 lines for WASM**,
  against **913 shared product lines**. Total: 37 lines of JS and 15 lines of XAML.
- **Hybrid has one structural limitation.** HTML can never draw above a native chart view. Dialogs, menus and tooltips
  that overlap a chart must hide it (as demonstrated) or be native.
- **On the web,** run the whole trading workspace as Interactive WebAssembly (§13).
- **Blockers that need engineering or upstream fixes** (none is a chart-library design limitation; the first two are toolchain/SkiaSharp issues):
  1. .NET 11 WebAssembly requires SkiaSharp 4, which neither library targets yet.
  2. The WebAssembly AOT compiler crashes on SkiaSharp/HarfBuzzSharp. The workaround is to leave those two assemblies interpreted.
  3. A NativeAOT build of the Blazor Hybrid app compiles but its WebView UI never starts.

## Contents
1. Method and what was built · 2. Compatibility matrix · 3. Rendering pipelines · 4. Native Mac Catalyst benchmarks ·
5. WebAssembly benchmarks · 6. Startup, memory, multi-chart · 7. Long-running stability · 8. Blazor Hybrid integration ·
9. Blazor Web: mixed render modes and remote responsiveness · 10. Financial charting features · 11. Shared architecture and code reuse ·
12. Deployment, NativeAOT, WASM AOT, trimming · 13. Recommendations · 14. Limitations by category · 15. Risks ·
16. Licensing and maintenance · 17. Weighted scoring and sensitivity · 18. Reproduction and raw data

---

## 1. Method and what was built

All prototypes live in `src/`. They reuse the deterministic engine from the first study (`ChartEval.Engine`: OHLCV in
09:30–16:00 sessions, RSI + N−1 SMAs, pivot divergences → 24 drawing objects).

```mermaid
flowchart LR
  subgraph Shared["Shared (net11.0)"]
    E[ChartEval.Engine<br/>bars + indicators, no UI deps]
    C[Fin.Core<br/>WorkspaceState, IBenchTarget, BenchRunner]
    U[Fin.UI RCL<br/>Workspace.razor, ChartSlot, BenchPage]
    SP[Fin.ScottPlot<br/>SpFinancialChart: Multiplot, plottables,<br/>crosshair IUserActionResponse]
    LC[Fin.LiveCharts<br/>LcFinancialChart: series, axes, sections]
  end
  subgraph Desktop["Fin.Maui — MAUI Blazor Hybrid, Mac Catalyst"]
    BWV[BlazorWebView + Razor UI]
    OV[MAUI overlay layer: MauiPlot / CartesianChart native views]
    NCH[NativeChartHost + NativeChartSlot + slots.js]
  end
  subgraph Browser["Fin.Web.Charts / Fin.Wasm / Fin.Web"]
    WC[WasmChart: BlazorPlot(GL) / CartesianChart]
    SRV[Fin.Web server: Interactive Server UI, SignalR market hub, history API]
    CLI[Fin.Web.Client: WASM island + /trade workspace]
  end
  E-->C-->U
  SP & LC --> NCH & WC
  U --> BWV & WC
  NCH --> OV
  SRV <-->|ticks, commands| CLI
```

**How the benchmarks work:**
- **One harness for all hosts.** `BenchRunner` and the per-library adapters (`SpBenchTarget`, `LcBenchTarget`) are
  identical on Mac Catalyst and in WebAssembly.
- **What drives each library.** ScottPlot is driven through its real input pipeline
  (`UserInputProcessor.Process(new MouseMove(...))`). LiveCharts goes through `CartesianChartEngine.InvokePointer*`,
  the same entry points its controls call; they are `protected internal`, so reflection is used (benchmark only).
- **Every operation has three timings:**
  - *request → presented*: library frame rendered, then the next display frame (CADisplayLink on Catalyst, rAF in the browser);
  - *request → rendered*;
  - for ScottPlot, *draw cost*: wall time of its own `Multiplot` render pass, both panes.
- **Units.** Display refresh was 60 Hz, so presented latencies are quantised to 16.7 ms steps. "33 ms" means the change
  appeared on the second display frame after the request; that is the floor of the SKCanvasView invalidate → paint → present pipeline.
- **Indicators are precomputed by the engine and excluded.** `modelBuildMs` is reported separately (3 ms at 10k candles).
- **Hybrid runs use the genuine app.** That is `AgentXCharts.app` (Release, Mac Catalyst arm64), launched through
  LaunchServices (`open -n -F`) with a start route. Each library is allowed its high-performance path:
  - ScottPlot: custom zero-copy plottables over engine arrays, explained in §10;
  - LiveCharts: `FinancialPointI`, `LineSeries<double>` over an `IReadOnlyList<double>` view, animations off,
    `UpdaterThrottler = 0`, CPU and GPU render modes both measured.

## 2. Compatibility matrix (verified in prototypes)

| Requirement | ScottPlot | LiveCharts2 |
|---|---|---|
| Native chart view in MAUI Blazor Hybrid (Mac Catalyst, Release) | ✅ `ScottPlot.Maui.MauiPlot` | ✅ `LiveChartsCore.SkiaSharpView.Maui.CartesianChart` (`UseGPU` toggles SKGLView) |
| Shared Razor UI controls the native chart (theme, indicators, symbol, timeframe, drawings) | ✅ | ✅ |
| WASM rendering in Chrome, .NET 11 | ✅ needs **SkiaSharp 4.159 override** (§12) | ✅ CPU raster only, same override; WebGL default unusable |
| WASM rendering in WebKit (Playwright 2388, Safari engine; quick run) | ✅ 10k: draw 6–8 ms, presented 33–35 ms | ✅ 1k |
| Interactions local in browser (no server round trip) | ✅ local pan 33 ms at 0–200 ms RTT | ✅ local, but 560–700 ms per pan at 10k |
| Interactive WebAssembly island inside an Interactive Server component | ❌ Blazor limitation (§9) | ❌ same |
| Interactive WebAssembly island next to Interactive Server components (static SSR page) | ✅ | ✅ |
| Whole workspace as Interactive WebAssembly page in a Server-hosted app (`/trade`) | ✅ | ✅ |
| WebAssembly AOT | ✅ with SkiaSharp/HarfBuzzSharp left interpreted (internal SDK item) | ✅ same |
| Trimming (Release Catalyst and WASM) | ✅ after rooting the RCL; see §12 | ✅ same |
| NativeAOT, Mac Catalyst app | ⚠ publishes (29 MB vs 147 MB) but the Blazor WebView UI never starts; not chart-specific | ⚠ same |

## 3. Rendering pipelines (identified, not assumed)

| | Native (Mac Catalyst) | WebAssembly |
|---|---|---|
| ScottPlot | `MauiPlot` derives from `SKCanvasView`. Skia CPU raster into a bitmap, then a CALayer contents update (**CPU raster; no GPU view offered**). Invalidate → next display cycle → paint → present. | `BlazorPlot` = `SKCanvasView`: Skia CPU raster in WASM linear memory, copied to a 2D canvas (`putImageData`). `BlazorPlotGL` = `SKGLView`: Skia GL backend on WebGL2. **Measured draw cost is the same** (6–9 ms vs 7–9 ms at 2400×1400 px), so WebGL brought no benefit for this workload. |
| LiveCharts2 | `MotionCanvas` hosts `CPURenderMode` (SKCanvasView) or `GPURenderMode` (SKGLView; `LiveCharts.RenderingSettings.UseGPU`). Retained-mode scene: one `ChartPoint` + geometry per data point, measured every update. GPU mode was **not faster** (10k pan 92 vs 110 ms): the cost is in .NET measure/update, not rasterisation. | Default is `SKGLView` (WebGL). Under SkiaSharp 4 on .NET 11 this path was pathological (above). CPU raster (`UseGPU=false`) works. |

SkiaSharp does not mean GPU: both native views used here are CPU raster unless SKGLView is chosen. Neither library's
WebAssembly output used threads. `crossOriginIsolated=false`, and the default .NET WASM build is single-threaded.
SIMD was enabled (`WasmEnableSIMD`; SkiaSharp's `st,simd` native build).


## 4. Native Mac Catalyst benchmarks

#### Native Mac Catalyst (MAUI Blazor Hybrid, Release) — first chart, load and interaction latency (request → presented frame, ms median / p95 / p99)

| Library / variant | Candles | first chart | load (warm) | pan | zoom | crosshair | update-last | append | indicator-recompute | indicator-visibility | theme | drawing-modify | symbol-switch |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| ScottPlot (MauiPlot, SKCanvasView) | 1k | 33 | 33 / 33 / 33 | 33 / 34 / 35 | 33 / 33 / 33 | 33 / 35 / 36 | 33 / 33 / 33 | 33 / 37 / 38 | 33 / 34 / 34 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 32 / 37 / 37 |
| ScottPlot (MauiPlot, SKCanvasView) | 10k | 26 | 33 / 33 / 33 | 33 / 33 / 33 | 34 / 46 / 50 | 34 / 41 / 45 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 35 / 35 |
| ScottPlot (MauiPlot, SKCanvasView) | 25k | 26 | 33 / 33 / 33 | 33 / 33 / 34 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 |
| ScottPlot (MauiPlot, SKCanvasView) | 50k | 33 | 33 / 33 / 33 | 33 / 34 / 34 | 33 / 35 / 36 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 34 / 34 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 34 / 34 | 33 / 33 / 33 | 33 / 33 / 33 |
| ScottPlot (MauiPlot, SKCanvasView) | 100k | 24 | 33 / 33 / 33 | 33 / 34 / 34 | 33 / 33 / 34 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 | 33 / 33 / 33 |
| LiveCharts2 (CartesianChart, CPU) | 1k | 56 | 61 / 67 / 67 | 33 / 42 / 44 | 50 / 50 / 50 | 41 / 43 / 43 | 33 / 34 / 34 | 33 / 34 / 34 | 33 / 33 / 33 | 33 / 43 / 43 | 33 / 34 / 34 | 33 / 34 / 34 | 61 / 66 / 66 |
| LiveCharts2 (CartesianChart, CPU) | 10k | 452 | 447 / 489 / 489 | 110 / 139 / 139 | 100 / 100 / 105 | 62 / 68 / 79 | 92 / 95 / 95 | 92 / 95 / 106 | 50 / 58 / 58 | 138 / 148 / 148 | 95 / 99 / 99 | 84 / 93 / 95 | 485 / 529 / 529 |
| LiveCharts2 (CartesianChart, CPU) | 25k | 1051 | 1216 / 1248 / 1248 | 259 / 454 / 455 | 234 / 254 / 259 | 145 / 151 / 164 | 230 / 245 / 246 | 230 / 236 / 243 | 122 / 140 / 140 | 357 / 433 / 433 | 235 / 244 / 244 | 211 / 233 / 241 | 1202 / 1281 / 1281 |
| LiveCharts2 (CartesianChart, CPU) | 50k | 2070 | 2325 / 2619 / 2619 | 519 / 737 / 738 | 500 / 517 / 550 | 294 / 358 / 372 | 484 / 501 / 544 | 495 / 521 / 565 | 250 / 283 / 283 | 709 / 885 / 885 | 499 / 516 / 516 | 444 / 462 / 467 | 2444 / 2531 / 2531 |
| LiveCharts2 (CartesianChart, GPU) | 1k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| LiveCharts2 (CartesianChart, GPU) | 10k | 636 | 428 / 439 / 439 | 92 / 130 / 132 | 100 / 100 / 100 | 55 / 64 / 66 | 87 / 90 / 91 | 88 / 91 / 103 | 50 / 60 / 60 | 129 / 163 / 163 | 91 / 93 / 93 | 80 / 117 / 118 | 476 / 511 / 511 |
| LiveCharts2 (CartesianChart, GPU) | 25k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |

#### Native Mac Catalyst (MAUI Blazor Hybrid, Release) — library render time (request → library reports frame rendered, ms median) and continuous interaction

| Library / variant | Candles | draw cost (library-reported) pan / crosshair / update | request→rendered pan / crosshair / update | continuous pan: fps / frame p95 / p99 ms | 30 Hz stream: achieved Hz / latency p95 | managed alloc per pan | GC gen0 during run |
|---|---|---|---|---|---|---|---|
| ScottPlot (MauiPlot, SKCanvasView) | 1k | 2.7 / 2.6 / 4.0 | 32 / 27 / 31 | 40.2 / 33 / 34 | 29.8 / 34 | 1760 KB | 89 |
| ScottPlot (MauiPlot, SKCanvasView) | 10k | 2.8 / 6.3 / 3.8 | 29 / 33 / 29 | 50.2 / 27 / 30 | 29.8 / 33 | 1803 KB | 84 |
| ScottPlot (MauiPlot, SKCanvasView) | 25k | 2.6 / 2.7 / 2.8 | 30 / 28 / 28 | 59.8 / 20 / 20 | 29.8 / 33 | 1657 KB | 78 |
| ScottPlot (MauiPlot, SKCanvasView) | 50k | 3.9 / 3.4 / 3.1 | 32 / 28 / 26 | 59.8 / 19 / 21 | 29.8 / 34 | 1814 KB | 88 |
| ScottPlot (MauiPlot, SKCanvasView) | 100k | 3.7 / 2.8 / 2.1 | 32 / 27 / 26 | 59.8 / 18 / 20 | 29.8 / 33 | 1739 KB | 79 |
| LiveCharts2 (CartesianChart, CPU) | 1k | n/a / n/a / n/a | 25 / 26 / 20 | 40.5 / 33 / 33 | 29.4 / 42 | 2028 KB | 178 |
| LiveCharts2 (CartesianChart, CPU) | 10k | n/a / n/a / n/a | 69 / 46 / 69 | 13.7 / 116 / 124 | 11.0 / 95 | 14335 KB | 803 |
| LiveCharts2 (CartesianChart, CPU) | 25k | n/a / n/a / n/a | 184 / 111 / 190 | 5.5 / 290 / 350 | 4.3 / 245 | 31786 KB | 1654 |
| LiveCharts2 (CartesianChart, CPU) | 50k | n/a / n/a / n/a | 399 / 236 / 419 | 2.6 / 708 / 747 | 2.0 / 521 | 62328 KB | 3057 |
| LiveCharts2 (CartesianChart, GPU) | 10k | n/a / n/a / n/a | 66 / 43 / 70 | 14.0 / 113 / 121 | 11.5 / 93 | 14349 KB | 813 |

## 5. WebAssembly benchmarks

#### WebAssembly in Chrome (standalone Blazor WASM, Release) — first chart, load and interaction latency (request → presented frame, ms median / p95 / p99)

| Library / variant | Candles | first chart | load (warm) | pan | zoom | crosshair | update-last | append | indicator-recompute | indicator-visibility | theme | drawing-modify | symbol-switch |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| ScottPlot BlazorPlot (CPU raster) AOT | 1k | 120 | 50 / 50 / 50 | 50 / 52 / 52 | 50 / 52 / 52 | 33 / 35 / 35 | 33 / 34 / 34 | 50 / 51 / 52 | 33 / 34 / 34 | 34 / 35 / 35 | 33 / 35 / 35 | 33 / 48 / 50 | 50 / 52 / 52 |
| ScottPlot BlazorPlot (CPU raster) AOT | 10k | 101 | 33 / 33 / 33 | 50 / 51 / 52 | 50 / 51 / 52 | 33 / 35 / 35 | 33 / 34 / 35 | 50 / 51 / 52 | 33 / 34 / 34 | 33 / 34 / 34 | 33 / 34 / 34 | 33 / 35 / 50 | 50 / 51 / 51 |
| ScottPlot BlazorPlot (CPU raster) AOT | 25k | 112 | 35 / 50 / 50 | 50 / 52 / 52 | 50 / 52 / 52 | 33 / 35 / 50 | 33 / 35 / 35 | 50 / 52 / 52 | 33 / 35 / 35 | 33 / 35 / 35 | 33 / 35 / 35 | 33 / 34 / 34 | 50 / 51 / 51 |
| ScottPlot BlazorPlot (CPU raster) AOT | 50k | 104 | 49 / 50 / 50 | 50 / 52 / 52 | 50 / 52 / 52 | 33 / 50 / 51 | 33 / 50 / 50 | 50 / 51 / 52 | 33 / 34 / 34 | 33 / 50 / 50 | 33 / 34 / 34 | 34 / 50 / 51 | 49 / 52 / 52 |
| ScottPlot BlazorPlot (CPU raster) AOT | 100k | 122 | 33 / 50 / 50 | 50 / 51 / 52 | 50 / 51 / 52 | 33 / 34 / 50 | 33 / 35 / 50 | 50 / 52 / 52 | 33 / 35 / 35 | 34 / 35 / 35 | 33 / 50 / 50 | 33 / 50 / 50 | 50 / 52 / 52 |
| ScottPlot BlazorPlotGL (WebGL) AOT | 1k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| ScottPlot BlazorPlotGL (WebGL) AOT | 10k | 202 | 33 / 33 / 33 | 50 / 51 / 52 | 50 / 51 / 51 | 33 / 35 / 35 | 33 / 35 / 35 | 50 / 52 / 52 | 33 / 35 / 35 | 33 / 34 / 34 | 33 / 34 / 34 | 33 / 35 / 35 | 50 / 51 / 51 |
| ScottPlot BlazorPlotGL (WebGL) AOT | 25k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| ScottPlot BlazorPlotGL (WebGL) AOT | 50k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| ScottPlot BlazorPlotGL (WebGL) AOT | 100k | 135 | 33 / 34 / 34 | 50 / 51 / 52 | 50 / 51 / 52 | 33 / 34 / 35 | 33 / 35 / 35 | 50 / 52 / 52 | 34 / 35 / 35 | 33 / 33 / 33 | 33 / 34 / 34 | 33 / 35 / 35 | 50 / 134 / 134 |
| ScottPlot BlazorPlot interpreter | 1k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| ScottPlot BlazorPlot interpreter | 10k | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR |
| ScottPlot BlazorPlot interpreter | 25k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| ScottPlot BlazorPlot interpreter | 50k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| ScottPlot BlazorPlot interpreter | 100k | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR |
| LiveCharts2 CPU raster AOT | 1k | 120 | 57 / 66 / 66 | 53 / 69 / 90 | 43 / 67 / 69 | 33 / 37 / 37 | 33 / 37 / 37 | 33 / 37 / 38 | 34 / 34 / 34 | 35 / 40 / 40 | 34 / 36 / 36 | 33 / 37 / 41 | 46 / 74 / 74 |
| LiveCharts2 CPU raster AOT | 10k | 488 | 654 / 665 / 665 | 810 / 823 / 827 | 484 / 618 / 621 | 202 / 207 / 217 | 408 / 422 / 425 | 411 / 432 / 435 | 410 / 414 / 414 | 394 / 458 / 458 | 417 / 424 / 424 | 419 / 437 / 447 | 663 / 692 / 692 |
| LiveCharts2 CPU raster AOT | 25k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| LiveCharts2 WebGL (default) AOT | 1k | 5214 | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR | ERR |
| LiveCharts2 WebGL (default) AOT | 10k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| LiveCharts2 WebGL (default) AOT | 25k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| LiveCharts2 CPU raster interpreter | 1k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| LiveCharts2 CPU raster interpreter | 10k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |
| LiveCharts2 CPU raster interpreter | 25k | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a |

#### WebAssembly in Chrome (standalone Blazor WASM, Release) — library render time (request → library reports frame rendered, ms median) and continuous interaction

| Library / variant | Candles | draw cost (library-reported) pan / crosshair / update | request→rendered pan / crosshair / update | continuous pan: fps / frame p95 / p99 ms | 30 Hz stream: achieved Hz / latency p95 | managed alloc per pan | GC gen0 during run |
|---|---|---|---|---|---|---|---|
| ScottPlot BlazorPlot (CPU raster) AOT | 1k | 8.8 / 7.6 / 7.5 | 43 / 31 / 30 | 31.4 / 36 / 38 | 27.5 / 50 | 1475 KB | 117 |
| ScottPlot BlazorPlot (CPU raster) AOT | 10k | 8.1 / 7.6 / 7.5 | 40 / 30 / 30 | 31.3 / 35 / 36 | 28.3 / 50 | 1273 KB | 113 |
| ScottPlot BlazorPlot (CPU raster) AOT | 25k | 7.9 / 7.5 / 7.4 | 40 / 31 / 30 | 31.3 / 36 / 37 | 27.8 / 51 | 1310 KB | 117 |
| ScottPlot BlazorPlot (CPU raster) AOT | 50k | 9.4 / 8.7 / 8.5 | 44 / 32 / 32 | 31.3 / 35 / 35 | 27.1 / 50 | 1439 KB | 124 |
| ScottPlot BlazorPlot (CPU raster) AOT | 100k | 8.4 / 7.6 / 7.7 | 41 / 30 / 31 | 31.3 / 35 / 36 | 28.4 / 50 | 1445 KB | 114 |
| ScottPlot BlazorPlotGL (WebGL) AOT | 10k | 8.7 / 6.7 / 6.7 | 39 / 29 / 28 | 31.5 / 36 / 36 | 28.3 / 50 | 1271 KB | 114 |
| ScottPlot BlazorPlotGL (WebGL) AOT | 100k | 9.2 / 6.8 / 6.4 | 40 / 29 / 28 | 31.4 / 35 / 37 | 28.6 / 50 | 1444 KB | 113 |
| ScottPlot BlazorPlot interpreter | 10k | n/a / n/a / n/a | – / – / – | – | – | – | 0 |
| ScottPlot BlazorPlot interpreter | 100k | n/a / n/a / n/a | – / – / – | – | – | – | 0 |
| LiveCharts2 CPU raster AOT | 1k | n/a / n/a / n/a | 39 / 20 / 20 | 22.6 / 71 / 72 | 29.8 / 36 | 1487 KB | 175 |
| LiveCharts2 CPU raster AOT | 10k | n/a / n/a / n/a | 650 / 43 / 203 | 4.4 / 455 / 968 | 2.3 / 442 | 19160 KB | 1024 |
| LiveCharts2 WebGL (default) AOT | 1k | n/a / n/a / n/a | – / – / – | – | – | – | 2 |



**What these show:**
- **ScottPlot is frame-bound everywhere.** Native draw cost is 2–7 ms and WASM draw cost 6–9 ms, independent of history
  (1k → 100k), because `EngineCandles`/`EngineVolume` iterate only the visible index range and `Signal` decimates per pixel.
  Every operation (pan, zoom, crosshair, update, append, indicator, theme, drawing, symbol switch) appears 2 display
  frames after the request on native, and 2–3 frames in WASM (the extra frame is the canvas upload). Continuous native
  pan reaches 60 fps at ≥25k (40–50 fps at 1k–10k, where the presentation cadence alternated). WASM continuous pan
  holds ~31 fps at 2× DPR.
- **LiveCharts2 cost scales with total history and indicator count.**
  - Native, 10k candles: load 1→25 indicators goes 231 → 2,245 ms, and pan 50 → 541 ms.
  - A 30 Hz stream achieves only 11 Hz at 10k (2 Hz at 50k).
  - Managed allocation is 14 MB per pan step at 10k (62 MB at 50k), against 1.7 MB for ScottPlot.
  - The 100k native and 25k+ WASM LiveCharts runs were not executed: extrapolation (~1 s per pan, minutes per run)
    adds nothing to the conclusion.
- **WASM interpreter vs AOT.**
  - LiveCharts 10k pan: 1,408 ms interpreted vs 835 ms AOT in quick runs (≈1.7×). ScottPlot is frame-bound either way.
  - The full interpreter matrix runs **crashed**: the .NET 11 Mono interpreter asserted ("NIY encountered in method
    `LiveChartsCore.SkiaSharpView.Axis:.cctor()`", interp.c:4135) and the runtime exited. The same build had run
    LiveCharts successfully earlier, so the crash is intermittent. It hits ScottPlot pages too in a build that also
    contains LiveCharts, because the prototype's WASM chart component constructs the LiveCharts definition eagerly.
  - Treat the WASM interpreter on .NET 11 as unreliable with LiveCharts.

#### Indicator-count scaling

| Platform · library | candles | load | pan | update-last |
|---|---|---|---|---|
| Mac Catalyst · ScottPlot | 10k | 33 · 33 · 33 · 33 | 33 · 33 · 33 · 33 | 33 · 33 · 33 · 33 |
| Mac Catalyst · LiveCharts2 | 10k | 231 · 447 · 981 · 2245 | 50 · 110 · 218 · 541 | 52 · 92 · 199 · 483 |
| WASM AOT · ScottPlot | 10k | 33 · 33 · 49 · 49 | 50 · 50 · 50 · 67 | 33 · 33 · 33 · 50 |
| WASM AOT · LiveCharts2 (CPU) | 1k | 36 · 57 · 97 · 271 | 50 · 53 · 91 · 197 | 33 · 33 · 108 · 284 |


## 6. Startup, memory and multiple charts
#### Startup and memory (standard run, 10k candles, 4 indicators)

| Platform · library | time from process/page start to first chart (ms) | .NET managed heap after load | process footprint / WASM memory | peak RSS: app / WebContent or renderer | CPU % during 30 Hz stream (app · web/renderer · GPU) |
|---|---|---|---|---|---|
| Mac Catalyst · ScottPlot | 575 | 4 MB | 120 MB footprint | 847 MB / 51 MB | 37 · 0 · 0 |
| Mac Catalyst · LiveCharts2 CPU | 953 | 120 MB | 353 MB footprint | 996 MB / 51 MB | 98 · 0 · 0 |
| Mac Catalyst · LiveCharts2 GPU | 1164 | 119 MB | 407 MB footprint | 629 MB / 51 MB | 97 · 0 · 0 |
| WASM AOT · ScottPlot | 488 | 23 MB | 100 MB wasm | 601 MB | 41 · – · 4 |
| WASM AOT · LiveCharts2 CPU | 889 | 93 MB | 495 MB wasm | 1019 MB | 100 · – · 1 |
| WASM AOT · LiveCharts2 CPU (1k) | 522 | 15 MB | 138 MB wasm | 643 MB | 78 · – · 3 |

#### Multiple simultaneous charts (4 charts)

| Platform · library | candles per chart | create 4 (ms) | load 4 (ms) | pan 1-of-4 med/p95 | crosshair 1-of-4 med/p95 | theme all 4 med | managed heap with 4 | footprint / wasm |
|---|---|---|---|---|---|---|---|---|
| Mac Catalyst · ScottPlot | 25k | 92 | 79 | 33 / 33 / 34 | 33 / 33 / 33 | 83 | 14 MB | 164 MB |
| Mac Catalyst · LiveCharts2 | 10k | 124 | 1712 | 101 / 131 / 134 | 56 / 66 / 67 | 420 | 471 MB | 702 MB |
| WASM AOT · ScottPlot | 25k | 54 | 250 | 33 / 50 / 50 | 33 / 35 / 35 | 83 | 32 MB | 96 MB |
| WASM AOT · LiveCharts2 CPU | 1k | 82 | 466 | 49 / 65 / 79 | 50 / 52 / 52 | 241 | 47 MB | 138 MB |


Notes:
- Startup ("time from process/page start to first chart") includes .NET runtime start, BlazorWebView or WASM boot, and
  the first chart. These are warm launches; truly cold OS-cache launches could not be produced without `sudo purge`.
- "Peak RSS app" for Mac Catalyst counts shared framework pages. The physical footprint (`proc_pid_rusage`
  `phys_footprint`) is the meaningful number.
- WebContent RSS (≈51 MB) is the WebView process that runs the Razor UI. The charts themselves live in the app process.
- Under a 30 Hz stream the ScottPlot app used 37% of one core (harness included) and LiveCharts 98%. Native chart work
  stays in the app process; WebContent stayed near 0%.

## 7. Long-running stability
#### Churn (create chart → 3 symbol loads → indicator toggles → pan → dispose, repeated)

| Platform · library | duration | iterations | managed heap start → end | footprint / wasm start → end | GC pause total | notes |
|---|---|---|---|---|---|---|
| Mac Catalyst · ScottPlot | ≈120 s | 340 | 2 MB → 4 MB | 51 MB → 147 MB | 661 ms | MB per 10 iters: 148→148→149→148→149→148→147→148→148→148→151→148→148→149→148→151→148→129→149→147→148→150→150→149→150→150→149→150→148→149→ |
| Mac Catalyst · LiveCharts2 | ≈120 s | 50 | 2 MB → 5814 MB | 51 MB → 6286 MB | 33582 ms | MB per 10 iters: 2025→3841→5383→5667→9297 |
| WASM AOT · ScottPlot | ≈120 s | 229 | 4 MB → 23 MB | 55 MB → 174 MB | 0 ms | MB per 10 iters: 174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174 |
| WASM AOT · LiveCharts2 CPU (1k) | ≈90 s | 117 | 4 MB → 409 MB | 55 MB → 1167 MB | 0 ms | MB per 10 iters: 286→344→591→591→591→783→975→1167→1167→1167→1167 |


- **ScottPlot holds steady.** 340 create/load×3/toggle/pan/dispose cycles: managed heap 2 → 4 MB, footprint flat at
  ≈148 MB, 661 ms total GC pause. WASM: 229 cycles at a flat 174 MB of WASM memory.
- **LiveCharts2 retains almost everything.** 50 cycles: managed heap 2 MB → 5.8 GB, footprint → 6.3 GB, 33.6 s of GC
  pauses, and the iteration rate collapses. In WASM (1k candles), WASM memory grows 55 MB → 1.17 GB.
  - The separate Hybrid integration check (20 create/dispose of 10k-candle charts) reached a 3.46 GB footprint, against 167 MB for ScottPlot.
  - The prototype detaches views (`LcFinancialChart.Detach`) and disconnects MAUI handlers on removal.
  - The growth is consistent with LiveCharts retaining charts/series through static or shared state (e.g. `SharedAxes`
    links, theme/paint caches), but the retaining root was not identified.
  - Whether a different teardown sequence avoids it is an open engineering question; as shipped, it is a production blocker.
- **Idle CPU** was not separately sampled. The frame clock pauses CADisplayLink when nothing waits, and neither library
  runs a render loop when idle (LiveCharts' ticker stops when no animation is pending).

## 8. Blazor Hybrid: native charts inside a Razor application

**What was built.** `MainPage.xaml` puts a `BlazorWebView` and an input-transparent `AbsoluteLayout` overlay in one grid.
`NativeChartSlot.razor` (a Razor component in the shared slot position) renders an empty placeholder `<div>`.
`slots.js` reports its rectangle (`ResizeObserver` + `MutationObserver` + scroll/resize) to `NativeChartHost`, which
creates, positions, themes, hides and disposes the native views.

**Programmatic checks in the real window** (`/hybrid-checks`, `results/v2/raw/hybrid_checks_*.json`):

| Check | ScottPlot | LiveCharts2 |
|---|---|---|
| Two charts created from Razor | 90 ms | 130 ms |
| Razor CSS grid change (1fr 1fr → 2fr 1fr) → native views follow | ✅ exact bounds | ✅ |
| UIKit hit-test at chart centre / at HTML toolbar | `SKCanvasView` / WebView content view | same |
| Theme from shared `WorkspaceState` | 21 ms to presented | 253 ms |
| HTML dialog opened → native charts hidden; closed → shown | ✅ | ✅ |
| Remove one slot → native view and handler released | ✅ | ✅ |
| 20× create/load/dispose churn | 1.3 s, 167 MB footprint | 12.0 s, 3.46 GB footprint |
| Root workspace page (`/`): watchlist + toolbar in HTML, native chart in slot | ✅ (placed at 164,39, 1162×914) | ✅ |

**What works naturally:**
- **One process, one DI container.** Razor components and native views share `WorkspaceState`, the engine and services
  directly; no serialisation crosses the WebView boundary for chart data.
- **Layout tracking.** The JS→.NET geometry message happens only on layout change.

**Structural limitations (Blazor Hybrid, not library):**
1. **Z-order.** WKWebView content can never be above a sibling native view. HTML dialogs, dropdowns, context menus and
   tooltips that overlap a chart must hide the chart (implemented via `WorkspaceState.SetOccluded`), show a static
   snapshot, or be native (MAUI menus or `MenuFlyout`). ScottPlot ships a native `MauiPlotMenu`; LiveCharts has none.
2. **Scrolling and clipping.** A native view does not scroll or clip with the DOM. The slot observer repositions it on
   scroll and resize, so charts should live in non-scrolling regions.
3. **Keyboard and focus.** Clicking a native chart moves first responder out of the WKWebView. Neither `MauiPlot` nor the
   LiveCharts MAUI chart forwards keyboard input, so chart shortcuts must be MAUI-level (`KeyboardAccelerator`) or
   routed through Razor. Expected from UIKit behaviour; not exercised with real key events.
4. **Lifecycle.**
   - Navigating away while a slot was mid-creation left the WebView's .NET↔JS traffic stalled in an early prototype
     (the start-route redirect); starting directly on the route (`BlazorWebView.StartPath`) avoided it. Slot creation
     and disposal need careful async guards.
   - **An exception inside a native paint callback terminates the whole app.**
   - Launching repeatedly via LaunchServices needed `open -F`: macOS state restoration otherwise produced an app with zero
     scenes (no window).
5. **Measurement caveat.** Mac Catalyst uses the iOS WebKit (`/System/iOSSupport/…`), which suspends WebContent for
   non-foreground scenes. The Razor UI stalls if the app is backgrounded; the native charts do not.

**Verdict.** Native chart controls can participate in a predominantly Razor application with a small host service
(348 lines incl. 37 lines JS and 15 lines XAML). The z-order rule is the one design constraint the UI must accept.

## 9. Blazor Web: mixed render modes and remote responsiveness

**Verified behaviour (.NET 11):**
- **Nesting.** An Interactive WebAssembly component inside an Interactive Server component **throws** `NotSupportedException:
  Cannot create a component of type 'ChartIsland' because its render mode 'InteractiveWebAssemblyRenderMode' is not
  supported by interactive server-side rendering`. An `ErrorBoundary` does **not** catch it; the circuit dies. With
  prerendering on, it fails earlier: the server tries to build the WASM component with the server's DI container
  (`no registered service of type IChartPlatform`).
- **Siblings.** A static SSR page can host an `InteractiveServer` toolbar next to an
  `InteractiveWebAssembly(prerender:false)` chart island (`/islands`). It works.
- **Communication between islands.** There is none in-process: separate runtimes and separate DI containers
  (`WorkspaceState` exists twice). The server toolbar reaches the island through the SignalR market hub; measured
  server-UI click → island chart reloaded is 118 ms locally, 495 ms at 200 ms RTT. Server-circuit state (`/settings`
  theme) is not visible to WASM components.
- **Whole workspace in WebAssembly.** A page routed in the client assembly (`/trade`, `@rendermode InteractiveWebAssembly`)
  runs the entire shared `Workspace` locally. Symbol switch and dark theme were verified; other pages stay Interactive
  Server. RCL reuse, routing (`AddAdditionalAssemblies`), layouts and DI all work.
  - Pitfall: duplicate `@page` routes across the RCL and the client caused a 500 "matched multiple endpoints".
  - Pitfall: SkiaSharp's Blazor view logged a non-fatal `ResizeObserver.unobserve` error when disposed.
- **Prerendering.** WASM chart components must use `prerender:false` or register server-side stand-ins for their services.
- **Serialisation across the boundary.** Market data travels as compact binary (`/api/history`: 0.8 MB for 10k bars + 4
  indicators) and ticks as SignalR JSON (`Tick` record). The WASM client had to root `ChartEval.Engine` from trimming,
  or the record's constructor metadata is removed and ticks are silently dropped.
- **Authentication and authorization** were not implemented. Per documentation, WASM components need the
  authentication-state serialisation APIs (`AddAuthenticationStateSerialization`) and API calls authenticated
  separately from the circuit. *Documented, not verified.*

#### Remote responsiveness (latency proxy between browser and server; island benchmark)

| Library | RTT | pan med/p95 (local) | zoom med | crosshair med | hub command RTT med | tick server→painted med / p95 | ticks recv (50 sent) | server-UI → island symbol switch | history bytes | island ready |
|---|---|---|---|---|---|---|---|---|---|---|
| scottplot | 0 ms | 33 / 37 | 34 | 33 | 1 | 35 / 40 | 50 | 118 ms | 0.80 MB | 741 ms |
| scottplot | 25 ms | 33 / 37 | 33 | 33 | 29 | 39 / 43 | 50 | 154 ms | 0.80 MB | 1230 ms |
| scottplot | 50 ms | 33 / 37 | 34 | 33 | 56 | 62 / 67 | 50 | 186 ms | 0.80 MB | 1872 ms |
| scottplot | 100 ms | 33 / 36 | 33 | 33 | 106 | 88 / 92 | 50 | 288 ms | 0.80 MB | 3188 ms |
| scottplot | 200 ms | 33 / 37 | 34 | 33 | 207 | 132 / 136 | 50 | 495 ms | 0.80 MB | 5721 ms |
| livecharts | 0 ms | 556 / 914 | 606 | 307 | 1 | 2874 / 4844 | 11 | 1218 ms | 0.80 MB | 1984 ms |
| livecharts | 100 ms | 560 / 964 | 609 | 309 | 107 | 2924 / 4876 | 11 | 1430 ms | 0.80 MB | 4136 ms |

_Connection outage test (ScottPlot island): chart interactive while offline = **true**, Blazor Server reconnect UI shown = true, market-data hub reconnected = true (7027 ms after network restored)._

_Nesting test: System.NotSupportedException: Cannot create a component of type 'Fin.Web.Client.ChartIsland' because its render mode 'Microsoft.AspNetCore.Components.Web.InteractiveWebAssemblyRenderMode' is not supported by interactive server-side rendering.
   at Microsoft.A_

- **Chart interaction does not depend on server latency.** ScottPlot local pan is 33 ms at every RTT from 0 to 200 ms.
- **What does depend on latency.** Commands (hub round trip ≈ RTT) and data delivery: tick server→painted ≈ one-way
  latency + ~35 ms. Island boot time also grows with RTT: 0.7 s → 5.7 s at 200 ms, because the WASM payload and SignalR
  negotiation take many round trips; a CDN/cache would remove most of this.
- **LiveCharts drops ticks.** Updates take ≈0.5 s, so only 11 of 50 ticks were painted, independent of latency.
- **Outage.** With the network cut, the WASM chart stayed fully interactive. Blazor Server's reconnect UI appeared for
  the server toolbar, and the market hub auto-reconnected 7.0 s after the network returned.

## 10. Financial charting functionality

N = provided by the library · E = supported extension point (✔ = built here) · C = significant custom work · ✗ = not reasonably supportable

| Capability | ScottPlot | LiveCharts2 | Same code on native + WASM? |
|---|---|---|---|
| Candlestick / OHLC | N, but the built-in `CandlestickPlot` walks every candle per frame (1.4 s at 1M) → **E✔** `EngineCandles` (zero-copy, visible range only) | N `CandlesticksSeries<FinancialPointI>`, one object per candle, cost ∝ history | yes / yes |
| Volume bars | E✔ `EngineVolume` on a secondary axis (N `Bars` exists) | N `ColumnSeries` + `ScalesYAt` ✔ | yes / yes |
| Multiple synchronised panes | **N✔** `Multiplot` + `SharedAxes.ShareX`; **resizable panes N✔** (`DraggableRows` layout, mouse-draggable) | C✔ one chart per pane + `SharedAxes.Set`; plot areas must be aligned, resizing needs a host splitter | yes / yes |
| Shared / independent axes | N✔ (right axis for volume, locked RSI axis rule) | N✔ (multiple Y axes) | yes |
| Financial time axis, session gaps | C✔ index X + label formatter (N `FinancialTickGenerator` needs a `DateTime[]`) | C✔ index X + `Labeler` | yes |
| Crosshair, synchronised cursor | E✔ `Crosshair` + `VerticalLine` driven by a custom `IUserActionResponse`, synced across panes | N✔ `CrosshairPaint` + labels (per chart) | yes |
| Tooltips, price labels | C (crosshair value labels ✔; data tooltips custom) | N (built-in tooltips; disabled here) | yes |
| Horizontal/vertical markers, bands | N✔ `HorizontalLine`, `VerticalLine`, spans | N✔ `RectangularSection` | yes |
| Indicator overlays, oscillator panes | N✔ `Signal` over a zero-copy engine buffer | N✔ `LineSeries<double>` | yes |
| Trendlines, divergence lines, annotations | N✔ `LinePlot`, `Text`, `Arrow`, `Annotation` | C✔ 2-point `LineSeries` + data-label scatter; `Visual` elements are pixel-positioned | yes |
| Interactive drawing tools | N/E: `InteractiveTrendLine` / `InteractiveHorizontalLine` exist; a TradingView-grade tool set is C | C (pointer handling on top of series) | yes |
| Custom markers, symbols, rendering | E✔ `IPlottable` with direct `SKCanvas` access | E: custom geometries/visuals (not exercised) | yes |
| Logarithmic price scale | C: log-transform data + log tick generator (documented pattern, not built) | C: mapped log points (documented, not built) | yes |
| Dark/light themes | N✔ runtime switch, 2 frames | N✔ runtime switch, 95 ms at 10k | yes |
| High-DPI | N (`DisplayScale`/`ScaleFactor`) | N | yes |
| Mouse / wheel / drag | N✔ `UserInputProcessor` (pan, wheel zoom, right-drag zoom, double-click) | N✔ pointer pan/zoom | yes |
| Keyboard | N in Blazor (`BlazorPlot` forwards keys); **not forwarded by `MauiPlot`** | not built in | partly |
| Touch | N: MAUI gesture recognisers on non-desktop idioms; WASM pointer events | N | not exercised |

**Extensibility verdict.**
- **ScottPlot** exposes the right seams: `IPlottable` (SKCanvas), `ISignalSource`, `IUserActionResponse`,
  `IMultiplotPreRenderAction`, tick generators and axis rules. All ran unchanged on both platforms. The only significant
  custom work for TradingView parity is a drawing-tools layer and log scale; both are clean on its public API.
- **LiveCharts2** has nicer out-of-the-box tooltips and sections. But its object-per-point retained model is the reason
  for the history-proportional cost and the memory retention, and no extension point changes that.

## 11. Shared client architecture and code reuse

Measured with `bench/loc.mjs` (non-blank, non-comment lines; `results/v2/loc.json`):

| Layer | Lines | Notes |
|---|---|---|
| Shared, library-neutral (engine, state, workspace UI, slot, contracts, CSS) | 512 | identical in MAUI, WASM and Web |
| Shared ScottPlot chart definition (`SpFinancialChart` + zero-copy plottables) | 224 | **the same code** drives `MauiPlot` and `BlazorPlot`/`BlazorPlotGL` |
| Shared LiveCharts chart definition (`LcFinancialChart`) | 177 | **the same object** is bound by both `CartesianChart`s |
| MAUI-specific (native host, slot, frame clock, bootstrap, XAML, host page) | 348 | handles both libraries; per library ≈25 lines |
| WASM-specific (chart slot for both libraries, rAF clock, standalone host) | 150 | |
| Blazor Web App-specific (server hub/API, server toolbar, island, pages) | 230 | |
| JavaScript (slot geometry, rAF clock, metrics) | 37 | |
| XAML | 15 | |
| Benchmark/diagnostic only (excluded above) | 507 | the runner and adapters are themselves shared across platforms |

**Duplicated implementation:** none of the chart logic. The two platform slots differ only in how a control is created
and sized. Added dependencies (MAUI): `ScottPlot.Maui` or `LiveChartsCore.SkiaSharpView.Maui`, plus `SkiaSharp.Views.Maui`.
Added dependencies (WASM): `ScottPlot.Blazor` or `LiveChartsCore.SkiaSharpView.Blazor`, plus the SkiaSharp 4 /
HarfBuzzSharp 15 override, and `Microsoft.AspNetCore.SignalR.Client` for the island.

```mermaid
flowchart TB
  subgraph One["One client codebase"]
    R[Fin.UI Razor: Workspace, toolbars, watchlist, settings…]
    D[Chart definition (library-specific, platform-neutral)]
    S[State + contracts + engine]
  end
  R --> Slot{{ChartSlot → IChartPlatform.ChartComponent}}
  Slot -->|Hybrid| N[NativeChartSlot → NativeChartHost → MauiPlot / CartesianChart]
  Slot -->|Browser| W[WasmChart → BlazorPlot / CartesianChart]
  D --> N & W
```

## 12. Deployment, NativeAOT, WebAssembly AOT, trimming

| | Measured |
|---|---|
| Mac Catalyst app (Release, R2R, arm64) | no chart library **110 MB** · ScottPlot **147 MB** (+37) · LiveCharts **123 MB** (+13) · both 156 MB |
| Mac Catalyst NativeAOT (`PublishAot=true`) | publish succeeds in ≈330 s, **29 MB** app (ScottPlot). **Runtime: the process starts but the Blazor WebView UI never renders.** Warnings come from `Microsoft.AspNetCore.Components[.WebView]` and the RCL's `DynamicComponent` (IL2111/IL2104/IL3000/IL3053), **none from ScottPlot or LiveCharts**. Treat as a Blazor Hybrid NativeAOT limitation; unresolved. |
| Engine NativeAOT, independent of UI | `Fin.EngineAot` (engine + state, no UI references): **0 trim/AOT warnings**, 1.7 MB binary, 100k bars × 25 indicators + 10k ticks in 42 ms. The UI does not block an AOT-compiled backend. |
| WASM download (Brotli, interpreter) | baseline Blazor app **1.95 MB** · +ScottPlot (incl. SkiaSharp/HarfBuzz native) **4.28 MB** (+2.33) · +LiveCharts **3.96 MB** (+2.01) · both 4.58 MB |
| WASM AOT | both libraries **8.97 MB** Brotli / 39.7 MB uncompressed; AOT compile **102 s**; 64 assemblies AOT, SkiaSharp + HarfBuzzSharp interpreted |
| WASM AOT blocker | `mono-aot-cross` 11.0.0 asserts (`sgen-alloc.c:409`) compiling **SkiaSharp.dll 4.159.0 and HarfBuzzSharp.dll 15.0.0.100**. A plain Blazor app AOT-compiles fine. Workaround: internal item `_AOT_InternalForceInterpretAssemblies`. |
| SkiaSharp version | .NET 11 WASM links Emscripten 6.0.2 native libs; **only SkiaSharp 4.159 / HarfBuzzSharp 15** ship them. Both libraries target SkiaSharp 3.119 and had to be force-upgraded; no runtime binding failure was observed for ScottPlot. |
| Trimming | (1) Routable pages in an RCL are trimmed away unless rooted (`TrimmerRootAssembly`); seen as "NotFound" on every route. (2) Reflection `System.Text.Json` over anonymous types/records fails after trimming (`ConstructorContainsNullParameterNames`); it killed the Hybrid renderer, and silently dropped SignalR ticks in WASM. Neither chart library caused trim failures. Blazor WASM suppresses trim-analysis warnings by default (0 reported). |
| Windows | not built or run (no Windows host). Both libraries ship `net*-windows` MAUI targets; unverified. |
| Packaging | Mac Catalyst requires App Sandbox for the App Store (disabled here to write benchmark files), plus signing/notarisation. SkiaSharp native frameworks are bundled automatically. |

## 13. Recommendations

**1. Financial charting library: ScottPlot.**
- It is the only candidate whose cost is independent of history size, stable over time, and extensible through public
  seams on both platforms.
- Plan for these custom components (≈1–2 weeks each, maintainable on public API):
  - financial candles/volume plottables, already built here;
  - crosshair/tooltip layer, started;
  - drawing-tools layer (trendline/fib/box editing on top of `IUserActionResponse` + plottables);
  - log price scale.
- **LiveCharts2 is not recommended:** history-proportional cost, memory retention and a broken WebGL default.

**2. Native chart integration in Blazor Hybrid: native overlay views tracked to Razor placeholder slots, as built here.**
- `NativeChartHost` + `NativeChartSlot` + `slots.js`, with one shared `IChartPlatform` seam.
- Design rules:
  - chart regions do not scroll;
  - nothing in HTML overlaps a chart (use native menus, or hide charts while dialogs are open);
  - chart shortcuts are handled at MAUI level;
  - guard async slot creation/disposal.
- Alternative for the very simplest cases: a fixed MAUI layout split (WebView region + native chart region), which avoids
  the geometry bridge but loses Razor control of layout.

**3. Blazor Web architecture: the entire trading workspace as one Interactive WebAssembly page.**
- This is architecture 2 (`/trade`). Account, admin and settings pages stay Interactive Server, and data arrives via
  HTTP + SignalR from the server-side engine.
- Prefer it over per-chart islands (architecture 1): islands cannot be nested in Server components, cannot share state
  in-process with the Server UI around them, and duplicate DI/state.
- A fully WebAssembly client (architecture 3) is equally viable for the workspace. Keep Server only for features that
  benefit from it.

**4. Single shared Blazor client: feasible.**
- One RCL for all UI and state, one chart definition per library, and two thin chart slots (Hybrid native, WASM).
- Resolving the SkiaSharp 4 / WASM AOT toolchain issues and the Blazor Hybrid NativeAOT startup issue are prerequisites
  for production, not for continuing development.

## 14. Limitations by category

| Category | Items |
|---|---|
| **Library — ScottPlot** | Built-in `CandlestickPlot` is O(history) per frame (fixed via custom plottable). `MauiPlot` offers CPU raster only and does not forward keyboard. No TradingView-style drawing toolkit or log price axis out of the box. Release cadence has slowed (5.1.58 Mar 2026, 5.1.59 Jun 2026, last commit Aug 2026). |
| **Library — LiveCharts2** | Cost ∝ total points (no viewport virtualisation): 10k candles already 110 ms/pan native, 810 ms WASM. Memory retained across chart disposal (GBs). WebGL default broken on SkiaSharp 4 / .NET 11 WASM. Data-coordinate drawings only via fake series. Per-point objects required. |
| **Blazor Hybrid** | HTML cannot overlay native views. Native views need a geometry bridge and do not scroll/clip with the DOM. Focus/keyboard split between WebView and native. iOS WebKit on Catalyst suspends WebContent when not foreground. NativeAOT build does not start the Blazor UI. |
| **Blazor Web** | WASM inside Server components is not allowed. Separate runtimes and DI per render mode, so state sync goes through the server. Prerendered WASM components need server-side service stand-ins or `prerender:false`. Trimming removes reflection metadata that SignalR/System.Text.Json need. WASM boot time grows with RTT. |
| **Toolchain** | .NET 11 WASM needs SkiaSharp 4 (libraries target 3.119). WASM AOT crashes on SkiaSharp/HarfBuzzSharp (internal workaround). Mono interpreter assertion with LiveCharts. |
| **Benchmark implementation** | Display at 60 Hz quantises presented latency to 16.7 ms. Native input injected via each library's input pipeline, not OS events; browser input also programmatic. LiveCharts pointer injection uses reflection. No truly cold launches (no `purge`). Interpreter matrix lost to the runtime crash (quick-run interpreter data used). LiveCharts 100k native / ≥25k WASM not run. WebKit runs are Playwright WebKit, not Safari.app, quick mode only. Windows not tested. Idle CPU not separately sampled. |
| **Resolvable by engineering** | Drawing-tools layer, log scale, keyboard routing, native context menus (ScottPlot), slot lifecycle guards, trimming roots / JSON source generation, SkiaSharp 4 pinning, AOT force-interpret workaround. |

## 15. Risks
1. **SkiaSharp 4 pinning.** Shipping .NET 11 WASM depends on force-upgrading SkiaSharp beneath ScottPlot until
   ScottPlot moves to SkiaSharp 4. No incompatibility was observed, but it is untested upstream.
2. **WASM AOT on an internal SDK item.** The workaround (`_AOT_InternalForceInterpretAssemblies`) may change without
   notice. Without AOT, the interpreter is slower and showed a crash with LiveCharts.
3. **Blazor Hybrid NativeAOT does not start.** Desktop must ship R2R/JIT (147 MB) until resolved. The engine itself can be AOT.
4. **ScottPlot maintenance cadence.** It is effectively a single-maintainer project with a slowing release cadence.
   Mitigation: our extensions use public interfaces only, so a fork would be small if ever needed.
5. **Hybrid z-order.** The UX must be designed around "no HTML over charts" from the start.

## 16. Licensing and maintenance
| | ScottPlot | LiveCharts2 |
|---|---|---|
| License | MIT; no paid tier needed | MIT |
| Commercial redistribution | permitted (MIT notice) | permitted (MIT notice) |
| Latest release / activity | 5.1.59 (2026-06-22); last commit 2026-08-15 | 2.2.0 (2026-11-19); commits on 2026-12-03 |
| Native deps | SkiaSharp (MIT) + HarfBuzzSharp (MIT) | same |

## 17. Weighted scoring and sensitivity

**Weights** follow the given priority order: functionality 25 · native perf 20 · WASM perf 15 · unified-client
compatibility 12 · maintainability/reuse 10 · resource/stability 8 · deployment 5 · AOT/trim 3 · dependencies/maturity 2.
**Scores** are 1–5 and grounded in §§4–16.

| Criterion (weight) | ScottPlot | LiveCharts2 | Basis |
|---|---|---|---|
| Financial functionality & extensibility (25) | 3.5 | 2.0 | §10 |
| Native desktop performance (20) | 5.0 | 1.5 | §4 |
| WebAssembly performance (15) | 4.0 | 1.0 | §5 |
| Unified Blazor client compatibility (12) | 3.5 | 3.0 | §§2, 8, 9 (LC WebGL default broken) |
| Maintainability & code reuse (10) | 4.0 | 3.5 | §11 |
| Resource efficiency & stability (8) | 4.5 | 1.0 | §§6–7 |
| Deployment simplicity (5) | 3.0 | 3.0 | §12 |
| NativeAOT / WASM AOT / trimming (3) | 2.5 | 2.5 | §12 (same blockers) |
| Dependency footprint & maturity (2) | 3.0 | 3.5 | §16 |
| **Weighted total** | **3.94** | **2.04** | |

**Sensitivity:**

| Scenario | ScottPlot | LiveCharts2 | Winner |
|---|---|---|---|
| Equal weights | 3.67 | 2.33 | ScottPlot |
| 50% on native performance (rest proportional) | 4.34 | 1.83 | ScottPlot |
| 50% on browser performance | 3.96 | 1.61 | ScottPlot |
| 50% on financial functionality | 3.79 | 2.02 | ScottPlot |
| 50% on code reuse / maintainability | 3.97 | 2.69 | ScottPlot |
| 50% on dependency maturity | 3.48 | 2.75 | ScottPlot |

LiveCharts2 leads on a single criterion, ecosystem maturity (by 0.5). The recommendation would flip only if that
criterion carried about 80% or more of the total weight (computed). **The recommendation is robust.**

## 18. Reproduction and raw data

```sh
# build (genuine Release apps)
dotnet build src/Fin.Maui -c Release -f net11.0-maccatalyst                # → src/Fin.Maui/bin/Release/net11.0-maccatalyst/maccatalyst-arm64/AgentXCharts.app
dotnet publish src/Fin.Wasm -c Release -o out/wasm-interp
dotnet publish src/Fin.Wasm -c Release -o out/wasm-aot -p:RunAOTCompilation=true
dotnet publish src/Fin.Web  -c Release -o out/web

# whole matrix (resumable; MAUI native + WASM + Web latency) and tables
node bench/run-v2-matrix.mjs all          # or maui | wasm | web
node bench/analyze-v2.mjs && node bench/loc.mjs

# single runs
node bench/maui-driver.mjs --path "/bench?lib=scottplot&n=10000&ind=4" --name demo        # add --env CHARTEVAL_GPU=1 for LiveCharts GPU
node bench/maui-driver.mjs --path "/hybrid-checks?lib=scottplot" --name checks
node bench/wasm-driver.mjs --dir out/wasm-aot/wwwroot --path "/bench?lib=scottplot&n=100000&ind=4&gl=1" --name demo [--browser webkit]
node bench/web-driver.mjs --test islands --lib scottplot --latency 50 --name demo           # latency = one-way ms; outage | nested
node bench/web-check.mjs                                                                     # /trade (whole WASM workspace) functional check

# size probes
dotnet publish src/Fin.Wasm -c Release -o /tmp/w -p:ChartLib=none|scottplot|livecharts
dotnet build  src/Fin.Maui  -c Release -f net11.0-maccatalyst -p:ChartLib=none|scottplot|livecharts
dotnet publish src/Fin.Maui -c Release -f net11.0-maccatalyst -p:ChartLib=scottplot -p:PublishAot=true -p:CreatePackage=false
dotnet publish src/Fin.EngineAot -c Release -r osx-arm64
```

The interactive app: launch `AgentXCharts.app` (workspace at `/`), or `dotnet out/web/Fin.Web.dll` and open `/home`.

| Raw data | Location |
|---|---|
| Per-run results (phases with every sample, memory snapshots) | `results/v2/raw/<platform>_<lib>_<mode>_n<candles>_i<indicators>_<tag>.json` |
| OS process samples (CPU/RSS of app, WebContent, renderer, GPU every 250 ms) | `results/v2/raw/*_run.proc.json` |
| Hybrid integration checks | `results/v2/raw/hybrid_checks_{scottplot,livecharts}.json` |
| Web App latency / outage / nesting / workspace | `results/v2/raw/web_*.json`, screenshots `web_*.png` |
| Sizes, AOT, trimming | `results/v2/build-sizes.json` |
| Code-reuse counts | `results/v2/loc.json` |
| Generated tables | `results/v2/tables.md` |
| Matrix log | `results/v2/matrix.log` |
