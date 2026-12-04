# STS: charting library feasibility and performance evaluation

_Date: 2026-12-03 · Machine: Apple M5, 24 GB RAM, macOS 27.2 · .NET 11.0.100 · Chrome (Playwright, headed) · Release builds._
_Source and commands: [README.md](README.md) · Raw data: `results/raw/*.json`, `results/phases.csv`, `results/micro.json`, `results/lwc-standalone.json`._

## TL;DR

| | Lightweight Charts v5 (JS) | Radzen.Blazor 13.4 | ScottPlot 5.1 | LiveCharts2 2.2 |
|---|---|---|---|---|
| Blazor Hybrid + Interactive Server | **Yes** (same JS module in both) | **Yes**, natively | **Only via a custom adapter** that rasterises in .NET and ships PNGs. `ScottPlot.Blazor` itself fails. | **No.** Fails and crashes the circuit/renderer. **Eliminated.** |
| Weighted score (see §8) | **3.7** | 3.2 | 3.2 | n/a |

**Recommendation:** take **TradingView Lightweight Charts** forward as the primary candidate, with two conditions the
prototype proved necessary:
1. Do **not** mirror the full history into the browser. Load a window (≈10–20k bars) and page more in on scroll.
2. Coalesce streaming updates to at most one per animation frame.

Keep **Radzen** as the pure-.NET fallback for simple, low-density charts. Use **ScottPlot** only for non-interactive
or exported images; it is not a sound foundation for an interactive chart in either Blazor host.

## Method (short)

- One shared RCL holds three adapters behind one interface (`IBenchChart`) and one benchmark page. It runs unchanged in
  **Blazor Interactive Server** (Kestrel + Chrome) and **Blazor Hybrid**.
- **Hybrid caveat:** Xcode is not installed on this machine, so MAUI could not be built. The Hybrid host is **Photino.Blazor**,
  which uses the same `Microsoft.AspNetCore.Components.WebView` 11.0 `WebViewManager` and the same in-process string IPC
  as MAUI's `BlazorWebView`, with a native WKWebView and no HTTP server. MAUI-specific overhead was not measured.
- **Data:** deterministic 5-min bars in 09:30–16:00 Mon–Fri sessions (discontinuous axis), RSI plus N−1 SMAs, and
  pivot-based RSI divergences (8 divergences = 24 drawing objects) from a chart-agnostic engine (`NumBuffer<double>` columns).
- **Timing:** every operation is timed until the browser has produced the next frame, so resolution is about one frame
  (16.7 ms). **"17 ms" means "next frame".** Transport bytes are counted at the WebSocket (Server) and at
  `window.external` IPC (Hybrid). The driver samples OS CPU and RSS of every process every 200 ms.
- **Scope cut, made for time:** the indicator-count sweep (1/10/25) ran only on Server. In the Hybrid host, macOS throttles
  WKWebView rendering whenever the test window is not the active app (the machine was in use). The affected Hybrid runs
  are flagged at the bottom of §4; treat their numbers as noisy. LWC at 1M bars also hit genuine >2 s main-thread
  blocks, so those values are lower bounds.

## 1. Hosting compatibility matrix (validated by gate prototypes, `/gate/{lib}`)

| Library | Interactive Server | Hybrid (BlazorWebView) | How it works | Host-specific code |
|---|---|---|---|---|
| Lightweight Charts | ✅ renders, all ops work | ✅ | ES module + JS interop; data marshalled as binary `byte[]` (binary frames in Server; **base64 strings in Hybrid**, +33%) | None. Same Razor wrapper and JS. |
| Radzen.Blazor | ✅ | ✅ | Razor renders SVG in .NET; render-tree diffs go to the DOM; Radzen.Blazor.js forwards mouse/wheel to .NET | None |
| ScottPlot (`ScottPlot.Blazor` control) | ❌ `PlatformNotSupportedException: System.Runtime.InteropServices.JavaScript is not supported on this platform` | ❌ same | `SkiaSharp.Views.Blazor` SKCanvasView needs .NET running **in WebAssembly** | n/a |
| ScottPlot (custom image adapter) | ✅ | ✅ | `Plot` rendered by Skia in .NET to PNG and set as an `<img>` blob; every interaction is a JS→.NET round trip | Custom interaction layer required (see §5) |
| LiveCharts2 Blazor | ❌ same JSHost exception in `SKGLView.OnAfterRenderAsync`, then an NRE in `Dispose` **kills the circuit** | ❌ renderer hangs | Same SkiaSharp WASM dependency | n/a |

LiveCharts2 was eliminated at the gate. Its only remaining route would be the same server-side image approach as
ScottPlot, with weaker financial features and per-point object models, so it was not pursued further.

## 2. Financial charting capability matrix

N = native · E = via public extension point (✔ = exercised in the prototype) · C = application-side code · ✗ = not available / substantial work

| Capability | Lightweight Charts | Radzen | ScottPlot |
|---|---|---|---|
| Candlestick / OHLC | N | N (`RadzenCandlestickSeries`, `RadzenOhlcSeries`) | N, but the built-in `CandlestickPlot` is O(total candles) per frame (1.4 s at 1M). Needs **E✔** custom `IPlottable` (1.7–5.6 ms at any size) |
| Line / area / histogram / volume | N | N | N |
| Multiple synchronised panes | N (v5 panes, shared time scale) | C✔: one chart per pane, view synced via `ViewStart/ViewEnd`. **Plot areas don't align** (each pane sizes its own axis) | C✔: two `Plot`s on one canvas, or `Multiplot` + `SharedAxes` |
| Multiple price scales | N (left/right/overlay per pane) | Not found (one value axis per chart observed); unverified | N (extra axes) |
| Synced crosshair | N, client-side | N (`SyncGroup`, `RadzenAxisCrosshair`), but each mouse move is a .NET round trip | C✔ re-render per move (or a custom JS overlay) |
| Zoom / pan | N, client-side | N (`AllowZoom/AllowPan`, wheel/drag), but a .NET round trip per step; window virtualisation via `ViewChange`/`LoadData` ✔ | ✗ in these hosts (ScottPlot's mouse handling lives in its native/WASM controls). C✔ forward events and re-render |
| Financial time axis, session gaps | N (bar-indexed time scale skips gaps) | C✔ numeric index + `Formatter`; zoomed axis shows only one tick label (cosmetic bug) | C✔ index X + label formatter (`FinancialTickGenerator` needs a `DateTime[]` copy) |
| Update current candle / append | N `series.update()` ✔, but cost grows with history (§4) | C: re-slice window + re-render SVG | C: re-render the image |
| Programmable lines, labels, boxes, shapes, fills | **E✔** Primitives plugin API (lines + labels built, ~60 lines JS); markers and price lines native; no built-in drawing tools | C✔ lines as 2-point series + `RadzenSeriesAnnotation`; horizontal bands only; arbitrary shapes need a custom series | **N✔** `LinePlot`, `Text`, rectangles, polygons, arrows, fills, annotations |
| Modify / remove drawings | N/E✔ (primitive `requestUpdate`/`detach`) | C✔ (re-render) | N✔ |
| Custom series / renderers | E (custom series + primitives, **in JS/TS**) | E (`CartesianSeries<T>` is public abstract, Razor); not exercised | E✔ (`IPlottable`, **in C#**) |
| Styling / theming | N (options) | N (CSS themes) | N |

## 3. Indicator integration and memory efficiency

| | Lightweight Charts | Radzen | ScottPlot (image) |
|---|---|---|---|
| Reads engine buffers directly? | No. Every value is copied to JS. | No. Per-point row objects are built for the visible window on each render. | **Yes**, zero-copy: `IReadOnlyList<double>` view over the `NumBuffer` and custom plottables reading `RawArray` |
| Per-point objects | **In JS**: `{time, open, …}` per bar per series (LWC API requirement) | **In .NET**: `TItem` per visible point per render (reflection-compiled getters) | None |
| Full-history copies | .NET → wire (binary Float64; base64 in Hybrid) → Float64Array → JS objects. 100k × 4 ind: 8 MB wire (10.7 MB Hybrid), **0.66 GB JS heap**; 1M: 80/107 MB wire, **2.2 GB JS heap, 3.8 GB renderer RSS (Chrome), 7.4 GB WebContent RSS (WKWebView)** | None (only the visible window) | None |
| Incremental update | ~270 B over the wire (tiny), but LWC's own repaint cost grows with history | Re-renders the window: 185–250 KB diff/update, 1–1.6 MB per pan, 3–20 MB .NET allocations/op | ~0.5–1 MB PNG per frame |
| Engine independence | Yes (adapter converts) | Yes (adapter slices) | Yes (adapter = plottables) |

**Zero-copy vs. copying:** only the ScottPlot path is genuinely zero-copy over the indicator buffers, but it pays for that by
shipping a full raster per frame. LWC is "optimised copying": one binary bulk transfer, then O(1)-sized incremental messages.
Radzen copies only the viewport but re-serialises that viewport as SVG diffs on every interaction.

## 4. Benchmark results

Key observations:

- **Interaction (pan/zoom/crosshair):** LWC always paints on the next frame (17 ms) in both hosts, at every dataset
  size including 1M, and is **unaffected by network latency** (80 ms RTT: still 17 ms). Radzen costs 33–66 ms at 500
  visible but **230–410 ms at 2000 visible**. ScottPlot costs 50–100 ms. Both grow by roughly one RTT per gesture
  remotely (Radzen pan 53 → 153 ms; ScottPlot 100 → 200 ms at 80 ms RTT).
- **Viewport vs. history scaling:** Radzen and ScottPlot per-op cost is **flat from 10k to 1M** (viewport-bound).
  LWC interaction is flat too, but its **load and update cost scale with total history**. The standalone LWC test
  (`bench/lwc-standalone.mjs`, no Blazor) confirms this is intrinsic to LWC: update→paint is 16 ms at 10k,
  34 ms at 100k and 242 ms at 1M with one series, and 1.1 s at 1M with five series.
  In the harness: update-last is 80–85 ms at 100k with 4 indicators, 576 ms at 100k with 25 indicators,
  and 1.2–1.5 s at 1M. This makes LWC history windowing mandatory, not optional.
- **Streaming:** Radzen held 30 Hz with no frames over 50 ms at 500 visible. ScottPlot reached 20 Hz in Hybrid but only
  12 Hz in Server, at 50–80% of a core in .NET (PNG encoding). LWC with a 100k mirror reached only ~12 Hz and had
  38–62 frames over 50 ms in 5 s, because each update triggers its O(history) repaint. Fix: windowed history, plus one
  `update()` batch per frame.
- **ScottPlot internals** (`results/micro.json`): raster takes 2.5–7.5 ms, while Skia's default PNG encoding takes
  ~70 ms (fast zlib-1 PNG ~21–30 ms, 0.5–0.75 MB/frame, used in the e2e runs; JPEG ~11 ms but lossy). The built-in
  candlestick takes 19 ms at 10k, 142 ms at 100k and **1.4 s at 1M** per frame, against 1.7–5.6 ms for the custom plottable.

#### Initial load: warm median ms (cold ms) — bytes .NET→browser per load

| Library | Host | 10k / 500 vis | 10k / 2000 vis | 100k / 500 vis | 100k / 2000 vis | 1000k / 500 vis | 1000k / 2000 vis |
|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 67 (135) — 1.1 MB | 50 (83) — 1.1 MB | 196 (252) — 10.7 MB | 234 (267) — 10.7 MB | 3033 (3189) — 106.7 MB | 2897 (2979) — 106.7 MB |
| Lightweight Charts | server | 47 (116) — 805 KB | 54 (109) — 805 KB | 537 (537) — 8.0 MB | 520 (498) — 8.0 MB | 6991 (6790) — 80.0 MB | 9064 (6241) — 80.0 MB |
| Radzen | hybrid | 109 (187) — 2.9 MB | 608 (554) — 11.2 MB | 110 (166) — 2.9 MB | 593 (571) — 11.2 MB | 107 (183) — 2.9 MB | 1615 (1019) — 11.2 MB |
| Radzen | server | 104 (185) — 2.2 MB | 630 (697) — 8.4 MB | 104 (170) — 2.2 MB | 599 (612) — 8.4 MB | 291 (647) — 2.2 MB | 1105 (630) — 8.4 MB |
| ScottPlot (img) | hybrid | 63 (150) — 764 KB | 80 (162) — 799 KB | 63 (123) — 690 KB | 79 (128) — 755 KB | 88 (204) — 700 KB | 191 (351) — 802 KB |
| ScottPlot (img) | server | 60 (129) — 573 KB | 330 (696) — 599 KB | 62 (122) — 518 KB | 74 (143) — 566 KB | 63 (126) — 525 KB | 113 (248) — 602 KB |

#### Operation latency, median / p95 ms — 100k candles, 4 indicators, 500 visible

| Library | Host | pan | zoom | crosshair | update-last | append | indicator-recompute | drawing-add | drawing-modify | drawing-remove |
|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 17 / 21 | 17 / 19 | 17 / 18 | 80 / 98 | 95 / 113 | 59 / 69 | 17 / 17 | 17 / 18 | 17 / 18 |
| Lightweight Charts | server | 17 / 17 | 17 / 18 | 17 / 17 | 85 / 116 | 89 / 124 | 61 / 94 | 17 / 17 | 17 / 17 | 17 / 17 |
| Radzen | hybrid | 66 / 84 | 51 / 78 | 33 / 34 | 17 / 18 | 34 / 41 | 17 / 17 | 17 / 18 | 17 / 17 | 17 / 17 |
| Radzen | server | 53 / 67 | 57 / 69 | 33 / 35 | 17 / 30 | 39 / 52 | 17 / 17 | 17 / 27 | 17 / 19 | 17 / 17 |
| ScottPlot (img) | hybrid | 50 / 66 | 67 / 84 | 83 / 94 | 76 / 84 | 66 / 67 | 50 / 67 | 50 / 67 | 67 / 84 | 67 / 83 |
| ScottPlot (img) | server | 100 / 134 | 101 / 233 | 50 / 67 | 50 / 51 | 50 / 51 | 50 / 51 | 51 / 70 | 98 / 115 | 89 / 150 |

#### Operation latency, median / p95 ms — 100k candles, 4 indicators, 2000 visible

| Library | Host | pan | zoom | crosshair | update-last | append | indicator-recompute | drawing-add | drawing-modify | drawing-remove |
|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 17 / 21 | 17 / 19 | 17 / 18 | 106 / 132 | 105 / 119 | 62 / 72 | 17 / 17 | 17 / 18 | 16 / 35 |
| Lightweight Charts | server | 17 / 17 | 17 / 17 | 17 / 18 | 149 / 193 | 98 / 136 | 97 / 157 | 17 / 18 | 17 / 17 | 17 / 19 |
| Radzen | hybrid | 233 / 302 | 295 / 431 | 34 / 37 | 37 / 65 | 216 / 264 | 50 / 67 | 33 / 52 | 33 / 50 | 33 / 51 |
| Radzen | server | 252 / 425 | 413 / 623 | 33 / 34 | 51 / 73 | 264 / 315 | 51 / 72 | 39 / 50 | 45 / 62 | 50 / 66 |
| ScottPlot (img) | hybrid | 65 / 68 | 66 / 68 | 50 / 51 | 50 / 52 | 50 / 67 | 50 / 52 | 50 / 52 | 50 / 51 | 50 / 66 |
| ScottPlot (img) | server | 98 / 150 | 133 / 202 | 100 / 133 | 70 / 83 | 102 / 120 | 114 / 149 | 67 / 81 | 50 / 65 | 50 / 67 |

#### Operation latency, median / p95 ms — 1000k candles, 4 indicators, 500 visible

| Library | Host | pan | zoom | crosshair | update-last | append | indicator-recompute | drawing-add | drawing-modify | drawing-remove |
|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 17 / 145 | 16 / 20 | 17 / 19 | 1200 / 2847 | 2021 / 3208 | 1404 / 2397 | 17 / 39 | 17 / 18 | 17 / 19 |
| Lightweight Charts | server | 17 / 19 | 17 / 19 | 17 / 18 | 1516 / 1761 | 1580 / 1758 | 879 / 1392 | 17 / 17 | 17 / 18 | 16 / 19 |
| Radzen | hybrid | 66 / 67 | 83 / 216 | 33 / 35 | 25 / 33 | 60 / 81 | 20 / 33 | 17 / 18 | 17 / 19 | 19 / 33 |
| Radzen | server | 110 / 159 | 102 / 294 | 33 / 35 | 17 / 19 | 47 / 74 | 33 / 173 | 27 / 41 | 27 / 67 | 27 / 47 |
| ScottPlot (img) | hybrid | 67 / 83 | 68 / 84 | 66 / 69 | 50 / 68 | 67 / 67 | 67 / 68 | 66 / 69 | 50 / 67 | 67 / 68 |
| ScottPlot (img) | server | 50 / 67 | 50 / 67 | 50 / 52 | 84 / 117 | 66 / 68 | 66 / 69 | 67 / 68 | 117 / 163 | 100 / 102 |

#### Bytes crossing the .NET↔browser boundary per operation (in+out) — 100k candles, 4 indicators, 500 visible

| Library | Host | pan | zoom | crosshair | update-last | append | indicator-recompute | drawing-modify |
|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 20 B | 20 B | 15 B | 274 B | 277 B | 1.1 MB | 726 B |
| Lightweight Charts | server | 31 B | 31 B | 27 B | 266 B | 267 B | 800 KB | 439 B |
| Radzen | hybrid | 1.6 MB | 1.9 MB | 7 KB | 247 KB | 1.3 MB | 89 KB | 40 KB |
| Radzen | server | 1.2 MB | 1.4 MB | 6 KB | 185 KB | 991 KB | 67 KB | 29 KB |
| ScottPlot (img) | hybrid | 998 KB | 921 KB | 827 KB | 690 KB | 698 KB | 705 KB | 749 KB |
| ScottPlot (img) | server | 749 KB | 691 KB | 620 KB | 517 KB | 523 KB | 528 KB | 562 KB |

#### Managed allocations per operation (.NET process) — 100k candles, 4 indicators, 500 visible

| Library | Host | load (cold) | pan | crosshair | update-last | append | indicator-recompute | drawing-modify |
|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 69.8 MB | 1 KB | 273 B | 6 KB | 6 KB | 7.2 MB | 9 KB |
| Lightweight Charts | server | 12.8 MB | 1 KB | 0 B | 5 KB | 5 KB | 812 KB | 5 KB |
| Radzen | hybrid | 163.1 MB | 22.5 MB | 595 KB | 5.5 MB | 19.8 MB | 4.1 MB | 3.4 MB |
| Radzen | server | 45.3 MB | 8.8 MB | 522 KB | 3.3 MB | 8.1 MB | 3.3 MB | 3.1 MB |
| ScottPlot (img) | hybrid | 6.9 MB | 7.6 MB | 6.0 MB | 5.0 MB | 5.3 MB | 5.1 MB | 5.4 MB |
| ScottPlot (img) | server | 2.6 MB | 1.9 MB | 1.0 MB | 859 KB | 1.2 MB | 846 KB | 895 KB |

#### Indicator-count scaling — 100k candles, 500 visible (median ms; load = warm)

| Library | Host | load 1/4/10/25 | pan 1/4/10/25 | update-last 1/4/10/25 | load bytes 1/4/10/25 |
|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 189 / 196 / – / – | 17 / 17 / – / – | 2100 / 80 / – / – | 7.5 MB / 10.7 MB / – / – |
| Lightweight Charts | server | 255 / 537 / 1123 / 2545 | 17 / 17 / 17 / 17 | 48 / 85 / 270 / 576 | 5.6 MB / 8.0 MB / 12.8 MB / 24.8 MB |
| Radzen | hybrid | – / 110 / – / – | – / 66 / – / – | – / 17 / – / – | – / 2.9 MB / – / – |
| Radzen | server | 92 / 104 / 340 / 627 | 41 / 53 / 165 / 164 | 17 / 17 / 29 / 66 | 1.6 MB / 2.2 MB / 3.3 MB / 6.2 MB |
| ScottPlot (img) | hybrid | – / 63 / – / – | – / 50 / – / – | – / 76 / – / – | – / 690 KB / – / – |
| ScottPlot (img) | server | 58 / 62 / 92 / 95 | 50 / 100 / 150 / 117 | 67 / 50 / 83 / 99 | 429 KB / 518 KB / 637 KB / 775 KB |

#### Streaming (100k candles, 4 indicators, 500 visible) — every 10th tick appends a candle

| Library | Host | Rate | achieved Hz | update→paint med / p95 ms | frame p95 / max ms | frames >50 ms | CPU% .NET host | CPU% renderer | CPU% GPU proc |
|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 1 | 1.0 | 95 / 101 | 18 / 93 | 4 | 1 | 14 | 1 |
| Lightweight Charts | hybrid | 10 | 9.6 | 87 / 99 | 80 / 130 | 49 | 2 | 91 | 2 |
| Lightweight Charts | hybrid | 30 | 12.3 | 79 / 93 | 85 / 110 | 62 | 2 | 117 | 3 |
| Lightweight Charts | server | 1 | 1.0 | 85 / 102 | 17 / 83 | 4 | 1 | 18 | 1 |
| Lightweight Charts | server | 10 | 9.8 | 83 / 117 | 67 / 100 | 38 | 2 | 178 | 3 |
| Lightweight Charts | server | 30 | 11.7 | 83 / 118 | 67 / 100 | 42 | 2 | 208 | 3 |
| Radzen | hybrid | 1 | 1.0 | 20 / 24 | 18 / 27 | 0 | 4 | 3 | 1 |
| Radzen | hybrid | 10 | 9.9 | 13 / 45 | 18 / 36 | 0 | 13 | 9 | 5 |
| Radzen | hybrid | 30 | 30.0 | 19 / 38 | 24 / 37 | 0 | 28 | 19 | 12 |
| Radzen | server | 1 | 1.0 | 30 / 30 | 17 / 18 | 0 | 4 | 3 | 1 |
| Radzen | server | 10 | 9.9 | 27 / 46 | 17 / 18 | 0 | 21 | 10 | 2 |
| Radzen | server | 30 | 30.1 | 20 / 41 | 17 / 18 | 0 | 49 | 25 | 5 |
| ScottPlot (img) | hybrid | 1 | 1.0 | 44 / 96 | 17 / 56 | 1 | 6 | 5 | 0 |
| ScottPlot (img) | hybrid | 10 | 9.9 | 47 / 48 | 32 / 34 | 0 | 30 | 16 | 1 |
| ScottPlot (img) | hybrid | 30 | 19.9 | 50 / 51 | 25 / 28 | 0 | 49 | 30 | 2 |
| ScottPlot (img) | server | 1 | 1.0 | 72 / 88 | 17 / 18 | 0 | 10 | 3 | 1 |
| ScottPlot (img) | server | 10 | 9.7 | 62 / 96 | 17 / 18 | 0 | 58 | 12 | 3 |
| ScottPlot (img) | server | 30 | 11.9 | 83 / 133 | 17 / 18 | 0 | 80 | 20 | 4 |

#### Memory (4 indicators, 500 visible) — after load / peak during run

| Library | Host | Candles | .NET managed heap after load | .NET host RSS peak | Browser renderer / WebContent RSS peak | Chrome JS heap after load | DOM nodes |
|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 10k | 4.7 MB | 198.7 MB | 419.2 MB | – | 58 |
| Lightweight Charts | server | 10k | 10.3 MB | 163.9 MB | 511.4 MB | 21.8 MB | 58 |
| Radzen | hybrid | 10k | 132.4 MB | 655.5 MB | 550.3 MB | – | 3700 |
| Radzen | server | 10k | 61.7 MB | 303.5 MB | 483.0 MB | 17.1 MB | 3700 |
| ScottPlot (img) | hybrid | 10k | 3.5 MB | 239.6 MB | 772.2 MB | – | 15 |
| ScottPlot (img) | server | 10k | 11.0 MB | 212.6 MB | 590.3 MB | 3.6 MB | 15 |
| Lightweight Charts | hybrid | 100k | 14.4 MB | 263.7 MB | 2723.9 MB | – | 58 |
| Lightweight Charts | server | 100k | 28.6 MB | 191.4 MB | 1456.7 MB | 661.6 MB | 58 |
| Radzen | hybrid | 100k | 141.0 MB | 709.7 MB | 664.9 MB | – | 3708 |
| Radzen | server | 100k | 73.8 MB | 321.2 MB | 465.6 MB | 17.1 MB | 3708 |
| ScottPlot (img) | hybrid | 100k | 12.2 MB | 321.8 MB | 762.2 MB | – | 15 |
| ScottPlot (img) | server | 100k | 17.5 MB | 230.2 MB | 618.9 MB | 3.5 MB | 15 |
| Lightweight Charts | hybrid | 1000k | 100.2 MB | 663.9 MB | 7421.9 MB | – | 58 |
| Lightweight Charts | server | 1000k | 115.5 MB | 302.1 MB | 3834.9 MB | 2231.9 MB | 58 |
| Radzen | hybrid | 1000k | 227.4 MB | 833.0 MB | 650.9 MB | – | 3696 |
| Radzen | server | 1000k | 164.5 MB | 450.5 MB | 488.8 MB | 17.4 MB | 3696 |
| ScottPlot (img) | hybrid | 1000k | 98.6 MB | 909.3 MB | 770.0 MB | – | 15 |
| ScottPlot (img) | server | 1000k | 104.6 MB | 466.6 MB | 696.2 MB | 4.6 MB | 15 |

#### Blazor Server: localhost vs. simulated 80 ms RTT (100k candles, 4 indicators, 500 visible), median / p95 ms

| Library | Network | load-warm | pan | zoom | crosshair | update-last | append | drawing-modify |
|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | localhost | 537 / 537 | 17 / 17 | 17 / 18 | 17 / 17 | 85 / 116 | 89 / 124 | 17 / 17 |
| Lightweight Charts | 80 ms RTT | 1461 / 1461 | 17 / 18 | 17 / 18 | 17 / 18 | 173 / 188 | 182 / 227 | 83 / 97 |
| Radzen | localhost | 104 / 104 | 53 / 67 | 57 / 69 | 33 / 35 | 17 / 30 | 39 / 52 | 17 / 19 |
| Radzen | 80 ms RTT | 501 / 501 | 153 / 217 | 142 / 168 | 117 / 117 | 178 / 210 | 208 / 258 | 172 / 179 |
| ScottPlot (img) | localhost | 62 / 62 | 100 / 134 | 101 / 233 | 50 / 67 | 50 / 51 | 50 / 51 | 98 / 115 |
| ScottPlot (img) | 80 ms RTT | 398 / 398 | 200 / 367 | 167 / 167 | 166 / 217 | 133 / 150 | 182 / 205 | 167 / 200 |

_Paint-wait timeouts (should be 0): hybrid_lwc_n1000000_i4_v2000_m=20, hybrid_lwc_n1000000_i4_v500_m=18, hybrid_lwc_n100000_i1_v500_m=125, hybrid_radzen_n1000000_i4_v2000_m=124, hybrid_scottplot_n1000000_i4_v2000_m=178, hybrid_scottplot_n10000_i4_v2000_m=4_


## 5. Blazor Interactive Server considerations

| | Pan/zoom/crosshair need a server round trip? | What is re-sent | Effect of 80 ms RTT |
|---|---|---|---|
| Lightweight Charts | **No** (client-side) | Nothing. Incremental updates are ~270 B. Initial load = full history (8 MB at 100k) | Interaction unchanged (17 ms). Load 0.54 → 1.46 s. Updates +1 RTT |
| Radzen | **Yes**, every mouse move/wheel/drag | SVG diffs: 1.2–1.4 MB per pan/zoom, ~6 KB per crosshair move | Every gesture +100 ms or more (pan 153/217 ms med/p95); feels laggy remotely |
| ScottPlot image | **Yes**, every gesture | 0.5–0.75 MB image per frame | +100 ms per gesture; ~15 MB/s at 30 Hz. Unsuitable for remote use |

## 6. Licensing and maintenance

| Library | License | Paid features? | Extend without fork? | Activity |
|---|---|---|---|---|
| Lightweight Charts | Apache-2.0. **Attribution required** (TradingView link/logo; the `attributionLogo` option, on by default, satisfies it) | No | Yes: plugin APIs (primitives, custom series) | 5.3.0 on 2026-11-10; regular releases |
| Radzen.Blazor | MIT | No (Radzen Studio is a separate product) | Yes: subclass `CartesianSeries<T>` | Several releases per week (13.4.2 on 2026-12-02) |
| ScottPlot | MIT | No | Yes: `IPlottable`, `ISignalSource`, tick generators (verified) | 5.1.59 on 2026-06-22; last commit Aug 2026; cadence slowing |
| LiveCharts2 | MIT | No | n/a | Active (2.2.0 on 2026-11-19) |

## 7. Significant gaps and required custom work

- **Lightweight Charts:** history windowing/paging (essential); update coalescing; a drawing-object layer built on primitives
  (lines/labels done; boxes, fills and shapes still to do); Pine-style objects must be mapped to JS primitives. Extensions are
  written in **TS/JS, not F#/C#**. No host-specific code.
- **Radzen:** pane alignment (needs fixed axis widths or a custom layout); no secondary price scale found; drawings beyond
  lines/labels need custom Razor series; cost grows steeply with visible-point density (2000 bars); every interaction is a
  round trip. No host-specific code.
- **ScottPlot:** an entire interaction layer (mouse → axis mapping, crosshair overlay, gesture coalescing), an image transport,
  and custom plottables for anything scaled to history. No host-specific code, but the most custom code overall.

## 8. Weighted comparison (scores 1–5; justified by §1–§7)

| Criterion (weight) | Lightweight Charts | Radzen | ScottPlot (image) |
|---|---|---|---|
| Financial charting & indicator extensibility (30%) | 5: native panes, scales, session axis, crosshair, update API, plugin drawings | 2.5: candles/zoom/sync exist; panes misaligned, drawings faked as series | 3.5: rich drawing objects, C# `IPlottable`; no interactivity in these hosts |
| Rendering & interaction performance (25%) | 3.5: best interaction everywhere; updates and streaming degrade with history (fixable by windowing) | 3: good at 500 visible and best streaming; poor at 2000 visible and remotely | 2.5: flat but ≥50 ms per gesture, CPU-heavy streaming, image-sized frames |
| Integration & memory efficiency (25%) | 2: full JS mirror, per-point JS objects, GB-scale heaps at 1M | 3: viewport-only, but per-point objects and MB-scale diffs and allocations per op | 4: true zero-copy over engine buffers; only pixels cross the boundary |
| Shared UI implementation complexity (15%) | 4: one wrapper plus one JS module for both hosts | 4.5: pure Razor | 2: custom interaction and transport layer |
| Licensing & maintainability (5%) | 4.5 | 5 | 4 |
| **Weighted total** | **3.70** | **3.18** | **3.18** |

## 9. Answers

1. **Which libraries genuinely support both deployment models?** Lightweight Charts (via JS interop) and Radzen (natively).
   ScottPlot only through a self-built server-side rasterising adapter. `ScottPlot.Blazor` and LiveCharts2's Blazor control
   both require WebAssembly and fail in both hosts.
2. **Which performs best under realistic financial workloads?** Lightweight Charts for interaction (next frame regardless of
   dataset size, host or latency). For high-rate streaming of a large mirrored history it was worst; Radzen streamed best at
   500 visible bars. With a windowed history LWC's update cost falls to ~1 frame (standalone test: 16 ms at 10k bars).
3. **Which integrates most naturally with the indicator engine?** ScottPlot technically (zero-copy C# views and C# plottables),
   but only by giving up client-side interactivity. Among the viable options, the LWC adapter (binary columnar transfer plus O(1)
   incremental pushes) keeps the engine chart-agnostic with the least per-operation traffic.
4. **Which minimises copying and serialisation?** Per operation: LWC (bytes per update/gesture; §4 bytes table). In total memory:
   Radzen and ScottPlot, which never copy history. LWC duplicates all history into JS objects unless windowed.
5. **Best foundation for programmable financial drawings?** Lightweight Charts' primitives API (client-side, survives
   pan/zoom without round trips), with ScottPlot's plottable set as the richest .NET-side model. Radzen is weakest.
6. **Least custom and platform-specific code?** Radzen (pure Razor), with LWC close behind (one JS module). None of the viable
   options needed host-specific code. ScottPlot needs the most custom code.
7. **What deserves further investigation?** **Lightweight Charts**: prototype windowed history paging, update coalescing,
   box/fill primitives, and a typed C#/F# drawing API over primitives, and re-measure the Hybrid host in a real MAUI app.
   **Radzen** only as a fallback for simple embedded charts. Drop ScottPlot and LiveCharts2 for the interactive chart.
