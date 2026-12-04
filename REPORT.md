# STS — Financial charting and Blazor client architecture (final study, v3)

_2026-12-04 · Apple M5 (10-core), 24 GB, macOS 27.2.1 · .NET SDK 11.0.100 · MAUI 11.0.100.1 · Xcode 27.2 · Mac Catalyst arm64 · Chrome 158 (Playwright, headed) · Playwright WebKit · Photino.Blazor 4.0.13 (WKWebView) · Release builds everywhere · 60 Hz display, DPR 2._

Previous studies are preserved:
* [docs/report-v2-scottplot-vs-livecharts.md](docs/report-v2-scottplot-vs-livecharts.md): ScottPlot vs LiveCharts2, Architecture A reference.
* [docs/report-v1-library-survey.md](docs/report-v1-library-survey.md): first library survey.

Raw data for this study is in `results/v3/`.

## Executive summary

**Recommendation:**
* **Library: KLineChart 10.1.1**, with Lightweight Charts 5.3.0 as the documented fallback.
* **Client: one shared Razor client.** Interactive Server in the browser with no WebAssembly runtime; MAUI Blazor Hybrid on the desktop. Every chart is a DOM canvas driven by a small ES module; all data, indicators and drawings live in .NET.
* **ScottPlot's performance advantage no longer pays for its architecture.**

What the measurements show:

1. **All three JavaScript libraries meet the interaction targets in every host when the renderer holds a bounded window (2k–10k bars).**
   * Pan, wheel zoom and crosshair are presented on the next frame: p50 17 ms, p95 ≤ 20 ms.
   * Library JS cost per pointer move is 0.6–3.5 ms.
   * 10 Hz streaming lands on screen in 10–15 ms at a steady 60 fps.
   * The same holds with four charts streaming at once and while dragging during streaming.
   * After paging, eviction and reconnects, the data in the renderer is checksum-identical to .NET.
2. **The libraries differ in how they scale and in how much you have to build.**

| | Lightweight Charts | uPlot | KLineChart |
|---|---|---|---|
| Scaling with fully mirrored history | **cost per update grows with points × series**: 100k bars → 8 fps at 10 Hz; 25k bars × 25 indicators → 12 fps; 250k bars failed (main thread saturated). The library does this on its own too (§9.2). | flat: 250k bars × 10 indicators still 60 fps at 30 Hz, 176 MB JS heap | moderate: 100k → 57 fps at 10 Hz; 250k → 30 fps at 30 Hz |
| With a 2k–10k window | 60 fps at 30 Hz, 19–105 MB heap | 60 fps, 6–11 MB heap | 60 fps, 11–22 MB heap |
| Built-in financial features | strong core (panes, series types, markers, price lines, crosshair, log scale); **no drawing tools, no gaps in line series** | plotting engine only: candles, volume, panes, axes, touch and drawings are all custom | most complete: **drawing tools with select/drag/magnet**, tooltips, panes, axes, log scale, history DataLoader |
| External indicator integration | native (any series takes any values) | native (typed arrays straight in) | via one generic indicator template; per-bar objects; library re-runs calc on every update (cache added) |
| Custom JS in this prototype | 207 adapter + 132 drawing tools + 298 shared core | 263 + 132 + 298 | 217 + 298 (no drawing module) |
| Project | TradingView, 18k★, Apache-2.0 **with mandatory attribution link** | single maintainer, MIT, last release 03/2025 | small team around one maintainer, Apache-2.0, very active, **v10 is a recent major rewrite** |
| Weighted score (§19) | 4.00 | 3.80 | **4.15** |

3. **The JavaScript architecture removes ScottPlot's structural problems.** All verified in prototypes:
   * HTML overlays (Blueprint dropdowns, popovers, tooltips, modal dialogs, context menus, command palette) draw over the charts in Chrome, WebKit, Photino and MAUI.
   * A native ScottPlot view in MAUI hides every one of them and swallows the clicks; the v2 workaround hides the chart instead (screenshots in §5).
   * The browser client needs no WebAssembly, no chart-data API and no market-data hub. Everything goes through the authenticated circuit as binary interop (Interactive Server sends byte[] as binary, 1.0× on the wire).
   * New for Architecture A: **the ScottPlot WebAssembly client does not run at all without AOT.** The .NET 11 Mono interpreter asserts in `ScottPlot.Blazor.BlazorPlot..ctor`. The v2 crash attributed to LiveCharts happens with ScottPlot alone.
4. **Interactive Server holds up remotely.**
   * Chart interaction is local: pan stays at 17 ms from 0 to 200 ms RTT.
   * Server updates arrive in one-way latency + ~10 ms (RTT 200 → 113–119 ms), with frames pipelined.
   * During a network cut the chart keeps panning and zooming locally and shows DISCONNECTED. It resynchronises on reconnect; after a server restart it shows STALE until the page reloads.
   * No lost or duplicated bars and no leaked chart instances.
   * Weak point: large window loads at very low bandwidth. 4 Mbit/s works; **1 Mbit/s runs failed** (§12).
5. **Photino works and starts faster** (≈450 vs ≈580 ms warm). **MAUI is the better production desktop host:**
   * equal rendering;
   * MAUI's packaging, signing, native APIs and maintenance are first-class;
   * Photino.Blazor had no release since 01/2025 and pins the .NET 9 WebView package.

**The compromise you accept with KLineChart:**
* its indicator API is object-per-bar;
* it pages history only at the left edge (no prefetch, no eviction);
* its newest major version is young;
* its community is far smaller than TradingView's.

**The compromise with Lightweight Charts (the fallback):** you build and own a drawing-tool system and must keep the renderer windowed. If ecosystem maturity is weighted above ≈12 %, Lightweight Charts wins (§19.3).

## Contents
1. Scope, environment, method · 2. Verified compatibility matrix · 3. What was built · 4. Representative workspace and Blazor Blueprint ·
5. Overlay and composition · 6. Performance (full history, windowed, indicators, viewport, multi-chart, hosts, stress) · 7. Custom indicator integration ·
8. Financial functionality and drawing tools · 9. Data transfer and serialisation · 10. Historical windowing · 11. Memory and stability ·
12. Interactive Server and remote responsiveness · 13. API surface and security · 14. Photino vs MAUI · 15. Code reuse and complexity ·
16. Deployment · 17. Licensing and project health · 18. Architecture A reference (ScottPlot) · 19. Decision framework, weighted matrix, sensitivity ·
20. Recommendations · 21. Per-library summary · 22. Answers to the final questions · 23. Known limitations and risks · 24. Reusable components · 25. Reproduction

---

## 1. Scope, environment and method

**Candidates.** All pinned (bench/package.json, *.csproj):
* Lightweight Charts 5.3.0 (standalone ESM)
* uPlot 1.6.32 (IIFE min)
* KLineChart 10.1.1 (UMD min)
* ScottPlot 5.1.59: reference only, from v2 plus a targeted rerun
* Blazor Blueprint 4.2.0 (+ Lucide icons 2.0.2)
* Photino.Blazor 4.0.13 with Microsoft.AspNetCore.Components.WebView 11.0.0 pinned

Out of scope, as instructed: NativeAOT, WebAssembly AOT work, other libraries and frameworks.

**Hosts.**
* *Architecture B (browser):* Blazor Web App, Interactive Server, prerender off, Chrome and Playwright WebKit.
* *Architecture B (desktop):* Photino.
* *Architecture C:* MAUI Blazor Hybrid on Mac Catalyst.
* *Architecture A:* the v2 prototypes; one new MAUI page puts the v2 native ScottPlot view under the same Blueprint overlays.

**Identical workload for every library.** Same synthetic market data (5-minute bars, 09:30–16:00 Mon–Fri sessions) and the same .NET-computed studies:
* 4 indicators: SMA 20, SMA 50, Bollinger band + basis, RSI 14;
* 10 indicators: adds MACD, session VWAP, 2 EMAs, ROC area, SMA 100;
* 25 indicators: adds 15 more overlays and RSI variants.

Indicator computation is excluded from renderer timings; .NET compute is reported separately (`computeMs`).

**Chart size.** 1200 × 700 CSS px (DPR 2) for single charts; 4 charts tile the same area.

**What "presented" means.** An operation's time runs until:
1. the library has no pending animation-frame work (rAF calls are wrapped and counted); then
2. one more frame is produced (rAF + post-frame task).

This is the best available proxy for "on screen". At 60 Hz, 17 ms = the next frame and 33 ms = two frames. Returning from an API call is never treated as presented.

**JS cost.** "JS cost" / "busy" = synchronous handler time + time spent inside the library's rAF callbacks.

**Input.** Benchmark gestures are synthetic MouseEvent/WheelEvent dispatched to the element under the pointer; they go through each library's real handlers (isTrusted = false). To check this, the workspace was also driven with **trusted input** (Playwright CDP / WebKit native events) and measured from the OS event timestamp to the presented frame:
* Chrome p50 11–12 ms, p95 13–17 ms;
* WebKit p50 5–7 ms, p95 12–16 ms.

The desktop WebViews (Photino, MAUI) could not be driven with trusted input; synthetic only.

**Streaming.** Ticks are timestamped in .NET when generated. The browser records receipt, application and presentation against the same machine clock (`performance.timeOrigin`). Each phase runs 5 s at 1, 5, 10 and 30 Hz. Every 20th tick opens a new bar; the others update the forming bar. Afterwards the full window is checksummed in .NET and in JS: every bar and indicator value.

**Process accounting.** Every 250 ms `ps` samples RSS and CPU of:
* the .NET host;
* the browser renderer, GPU and other processes (Chrome);
* WebContent, GPU and Networking (WKWebView).

JS heap (`performance.memory`) exists only in Chrome.

**Runs.** 80 matrix runs plus 50 targeted runs. One matrix run failed: the LWC 250k stress run. It is included, not excluded.

**Two builds.** The scale/window/indicator/viewport/stress/multi/host matrix ran on build A. A review of the remote results led to build B, which pipelines streaming frames (up to 4 unacknowledged instead of 1) and loads windows ≤ 1 MiB in one call instead of three. Build B was used for the remote, bandwidth, persistence, transfer, outage, UI and soak runs. Local rendering paths are identical. Build B is faster for symbol switches (e.g. uPlot 25k: 310 → 66 ms) and much faster remotely. Build-A latencies in §6 are therefore conservative; the superseded remote runs are kept in `results/v3/raw/superseded/`.

## 2. Verified compatibility matrix

✅ verified at runtime in this study · ⚠️ works with a stated caveat · ❌ fails · — not applicable. Windows and Linux were **not** tested for any host.

| | Lightweight Charts | uPlot | KLineChart | ScottPlot (v2 + v3 rerun) |
|---|---|---|---|---|
| Interactive Server, Chrome (local rendering, no WASM) | ✅ | ✅ | ✅ | — (needs WASM) |
| Interactive Server, WebKit engine (Playwright) | ✅ | ✅ | ✅ | ✅ v2 (WASM AOT) |
| Real Safari | not run: safaridriver needs "Allow Remote Automation" (a user-consented setting) | same | same | same |
| Photino.Blazor 4.0.13 (WKWebView, macOS) | ✅ | ✅ | ✅ | — |
| MAUI Blazor Hybrid, Mac Catalyst | ✅ | ✅ | ✅ | ✅ native view (overlay limits, §5) |
| Blazor Blueprint overlays above the chart | ✅ all hosts | ✅ | ✅ | ❌ hidden behind native view (MAUI); ✅ in WASM |
| WASM without AOT (interpreter) | — | — | — | ❌ Mono interpreter assertion in BlazorPlot ctor (§18) |
| Windowed history + eviction + drawing persistence | ✅ | ✅ | ⚠️ paging by library DataLoader, no eviction | n/a (direct buffer access) |
| Reconnect / server restart (Interactive Server) | ✅ | ✅ | ✅ | v2: WASM island keeps running |
| Windows (WebView2), Linux (WebKitGTK) | documented only | documented only | documented only | documented only |

## 3. What was built

Everything is new code under src/Sts.* (v1/v2 projects are untouched and still build).

| Project | Role |
|---|---|
| src/Sts.Core | Server-side model of one chart: full history in .NET, studies (stand-in for the F# engine: SMA/EMA, Bollinger band, session VWAP with gaps, RSI, MACD with sign-coloured histogram, ROC area, MA-cross signals, RSI divergence lifecycle, key levels/zones), annotations, and ChartFeed: the bounded window mirrored to the renderer, binary frame encoding, tick coalescing, history paging, validation of client input. No UI or chart-library dependency. |
| src/Sts.Charts | Shared Razor component StsChart (C# API: load, stream, add/remove/configure studies, drawings, theme, jump/go-to-date, window state events) + ES modules: sts-core.js (frame decoder, columnar window store, paging, staleness), sts-draw.js (drawing tools/annotation renderer for LWC and uPlot), one adapter per library (lwc.js, uplot.js, kline.js). Libraries are vendored under wwwroot/lib; no CDN, no npm build step. |
| src/Sts.Workspace | Shared Blazor Blueprint UI: the trading workspace (/), an ordinary page (/account), the benchmark page (/bench3) and the overlay checks (/ui-checks). Identical in every host. |
| src/Sts.Web | Architecture B (browser): Blazor Web App, Interactive Server everywhere, prerender off. No API endpoints, no hub, no WebAssembly. A CircuitHandler tells charts about connection loss so they resynchronise on reconnect. |
| src/Sts.Photino | Architecture B (desktop): Photino.Blazor 4.0.13 (WKWebView), in-process .NET, no HTTP server. |
| src/Sts.Maui | Architecture C: MAUI Blazor Hybrid on Mac Catalyst with the same JS charts; also hosts /native-overlay, which puts v2's native ScottPlot view (NativeChartHost, linked from src/Fin.Maui) under the same Blueprint overlays for the Architecture A comparison. |

**Data path (all JS libraries, all hosts).** The engine's columns (time, OHLCV, every indicator output) are copied once into one little-endian float64 byte[] per frame: a 64-byte header, then column-major data. The array crosses the interop boundary as a byte[] argument. The JS side creates Float64Array views over the received buffer (zero-copy when it is 8-byte aligned), then copies once into the window store. The store keeps head and tail headroom so prepend, append and evict don't reallocate. Each library is fed in its preferred shape:

* uPlot reads typed-array views of the store directly. No per-point objects; updates write in place.
* Lightweight Charts gets {time, open, …} / {time, value} objects built from the store; it requires per-point objects.
* KLineChart gets KLineData objects for candles. Indicator values come from a calc callback that reads store columns and returns one object per bar, cached and updated incrementally.

**Streaming.** Ticks are applied to .NET state at arrival. Frames to the renderer are coalesced, with at most one in flight per chart. A frame always contains every bar touched since the previous frame, so a skipped frame can never lose data. Frames carry sequence numbers; after a reconnect, older frames are discarded. Annotation changes (create, move, finalise, remove) ride along as small JSON deltas.

**Windowing.** The renderer holds WindowSize bars (2k/5k/10k/20k tested; 0 = everything).
* Scrolling near the left edge requests older bars from .NET (LoadBefore) before the edge is reached. If the window would overflow, the far end is evicted, never closer to the view than half a page. Once the newest bars are evicted, the chart leaves live mode; ticks keep updating .NET and the chart shows HISTORY / "Jump to latest".
* "Go to date" and "Jump to latest" re-centre the window.
* KLineChart pages through its own DataLoader instead (left edge only, no eviction).

Source code for the recommended architecture is all in the repository:
* the shared component: `src/Sts.Charts/StsChart.razor`;
* the window/frame model: `src/Sts.Core/ChartFeed.cs`;
* the client core: `src/Sts.Charts/wwwroot/sts-core.js`;
* the KLineChart adapter: `src/Sts.Charts/wwwroot/kline.js` (≈ 220 lines).

## 4. Representative workspace and Blazor Blueprint

The workspace (`src/Sts.Workspace/Pages/Workspace.razor`) uses real Blazor Blueprint 4.2 components:
* a resizable (and collapsible) watchlist panel;
* symbol `BbSelect` and timeframe buttons;
* an Indicators `BbDropdownMenu` with sub-menus (visible / configure / remove);
* drawing-tool buttons with `BbTooltip`s, plus a floating drawing toolbar inside each chart;
* a "Go to date" `BbPopover` and a layout `BbSelect` (1/2/4 charts);
* a `BbContextMenu` on every chart (add indicator sub-menu, jump to latest, log scale, settings);
* a `BbCommandDialog` command palette (Ctrl+K);
* a settings `BbDialog` (library, update rate, window size, history size) and a per-indicator configuration dialog;
* a dark/light toggle through Blueprint's `ThemeService`;
* a live/history badge, plus a staleness badge drawn by the chart itself.

The same page runs unchanged in all three hosts.

| | |
|---|---|
| ![KLineChart workspace](docs/v3/chrome_kline_workspace.png) | ![LWC, 4 charts, dark](docs/v3/chrome_lwc_layout4.png) |
| KLineChart, Interactive Server, Chrome | Lightweight Charts, 4 charts streaming, dark theme |
| ![uPlot + command palette](docs/v3/chrome_uplot_palette.png) | ![MAUI: KLineChart + Blueprint context menu](docs/v3/ui_maui_hybrid_kline_contextmenu.png) |
| uPlot under the Blueprint command palette | MAUI Hybrid: right-click on a KLineChart opens the Blueprint context menu |

**Blueprint integration findings:**
* **Packaging.** No Node/Tailwind build: Blueprint ships prebuilt CSS and JS modules.
  * The default theme variables are **not** in `blazorblueprint.css`. Without a theme file, menus and dialogs render with transparent backgrounds; the prototype adds the shadcn theme file.
  * `BbPortalHost` must sit in the root layout.
* **Absolute positioning.** `BbContextMenuTrigger` renders a `w-fit` wrapper, so an absolutely positioned chart inside it collapses to 0 px wide until the wrapper is given a size (one CSS rule).
* **Focus restoration.**
  * Works for trigger-opened overlays: dropdown, popover and context menu return focus to their trigger.
  * Dialogs opened from C# state (`Open=...`) do **not** restore focus. Use `BbDialogTrigger` or restore focus manually.
  * Typed filtering in the command palette is debounced, so Enter within ~300 ms picks the unfiltered first item.
* **Hosts.** Photino and MAUI run Blueprint unchanged. In Photino, navigating to a start route after the first render briefly mounted the default page; the disposed chart then threw on a stale `DotNetObjectReference` and terminated the renderer. Fixed by rendering nothing until the start route is reached, and by making `StsChart` tolerate disposal during initialisation (both in the shared code).

## 5. Overlay and composition (the Architecture A vs B/C question)

The same check page runs in every host (`/ui-checks`, `src/Sts.Workspace/UiChecksCore.razor`). For each overlay it:
1. opens the real Blueprint overlay from its trigger;
2. checks that the overlay is the topmost element where it overlaps the chart (`elementFromPoint`);
3. on MAUI, also asks UIKit which view would receive a click there (`hitTest`);
4. closes it with Escape and checks where focus went;
5. collapses the watchlist and checks that the chart canvas resizes.

MAUI screenshots are composited in z-order: WKWebView snapshot first, then native views on top.

| Host | Chart | dropdown over chart | popover | tooltip | modal dialog + backdrop | right-click → Blueprint context menu | resize when layout changes | command palette | keyboard menu nav + focus return |
|---|---|---|---|---|---|---|---|---|---|
| Server + Chrome | Lightweight Charts | on top, focus back | on top, focus back | on top | on top | on top | chart follows | opens (Ctrl+K) | yes |
| Server + Chrome | uPlot | on top, focus back | on top, focus back | on top | on top | on top | chart follows | opens (Ctrl+K) | yes |
| Server + Chrome | KLineChart | on top, focus back | on top, focus back | on top | on top | on top | chart follows | opens (Ctrl+K) | yes |
| Server + WebKit | Lightweight Charts | on top, focus back | on top, focus back | on top | on top | on top | chart follows | opens (Ctrl+K) | yes |
| Server + WebKit | uPlot | on top, focus back | on top, focus back | on top | on top | on top | chart follows | opens (Ctrl+K) | yes |
| Server + WebKit | KLineChart | on top, focus back | on top, focus back | on top | on top | on top | chart follows | opens (Ctrl+K) | yes |
| Photino | Lightweight Charts | on top, focus back | on top, focus back | on top | on top | on top | chart follows | not driven (no trusted keys) | – |
| Photino | uPlot | on top, focus back | on top, focus back | on top | on top | on top | chart follows | not driven (no trusted keys) | – |
| Photino | KLineChart | on top, focus back | on top, focus back | on top | on top | on top | chart follows | not driven (no trusted keys) | – |
| MAUI Hybrid | Lightweight Charts | on top, focus back | on top, focus back | on top | on top | on top | chart follows | not driven (no trusted keys) | – |
| MAUI Hybrid | uPlot | on top, focus back | on top, focus back | on top | on top | on top | chart follows | not driven (no trusted keys) | – |
| MAUI Hybrid | KLineChart | on top, focus back | on top, focus back | on top | on top | on top | chart follows | not driven (no trusted keys) | – |
| MAUI Hybrid | ScottPlot **native view** (workaround OFF) | **hidden behind chart**, focus back | **hidden behind chart**, focus back | **hidden behind chart** | **hidden behind chart** | n/a (native view gets the click) | see note | not driven | – |
| MAUI Hybrid | ScottPlot **native view** (workaround ON) | chart hidden, focus back | chart hidden, focus back | chart hidden | chart hidden | n/a (native view gets the click) | see note | not driven | – |

Notes on the table:
* "focus back" = focus returned to the opening control.
* Tooltips never take focus.
* Dialogs here were opened from state, so focus was not returned (see §4).
* The scripted Ctrl+K in the check page used synthetic keys, which Blueprint's shortcut handler ignores. With trusted keys (Chrome and WebKit workspace test) the palette opens, accepts typing, and menus are keyboard-navigable with focus returned.
* Native resize: the native view tracks its Razor slot through `ResizeObserver`, as shown in v2; the DOM-canvas check does not apply.

| ScottPlot native view, workaround OFF | ScottPlot native view, workaround ON | JS chart (Lightweight Charts) in MAUI |
|---|---|---|
| ![](docs/v3/ui_maui_native_scottplot_occlude0_dropdown.png) | ![](docs/v3/ui_maui_native_scottplot_occlude1_dropdown.png) | ![](docs/v3/ui_maui_hybrid_lwc_dialog.png) |
| The dropdown is drawn but hidden behind the chart, and clicks there go to the chart (`SKCanvasView`). | The chart disappears while any overlay is open. | Modal dialog and backdrop over a live chart. |

![ScottPlot native + modal dialog, workaround off](docs/v3/ui_maui_native_scottplot_occlude0_dialog.png)
*Modal dialog with the workaround OFF: the backdrop dims the HTML, but the native chart stays on top and covers the dialog.*

**Conclusion.** With a DOM chart, ordinary HTML/CSS composition removes the native-overlay limitations completely: z-order, hit-testing, focus, context menus, floating toolbars inside the chart, and layout-driven resizing. No integration code is needed beyond a CSS rule.

With the native ScottPlot view, each of these needs a workaround:
* hide the charts whenever any overlay opens (state wiring for every overlay component);
* native context menus;
* no HTML tooltips or toolbars over the plot area;
* slot geometry tracking (v2: ≈350 lines of host code).

## 6. Performance

All tables in this section: Interactive Server + Chrome unless stated, build A, 5-minute bars, 500 visible, 4 indicators unless stated.

**Column definitions:**
* *pan / crosshair*: synthetic pointer move → presented (p50 / p95 ms).
* *pan JS cost*: library work per move.
* *tick→screen*: .NET tick creation → presented frame.
* *fps*: page frame rate during the stream phase.
* *pan while streaming*: continuous drag while 10 Hz updates flow.
* *renderer RSS*: Chrome renderer process.

Full per-run JSON, including raw distributions, is in `results/v3/raw/`. `results/v3/tables.md` has wider tables: zoom, theme, visibility, indicator add/remove, drawing create/move/delete, and process peaks.

### 6.1 Full history mirrored to the renderer (stress for LWC, realistic for uPlot)

| Library | candles | first chart ms | symbol switch ms | pan p50 / p95 ms | pan JS cost ms | 10 Hz tick→screen p50 / p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50 / p95 | JS heap MB | renderer RSS MB | correct / completed |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 1k | 155 | 33 | 17 / 18 | 1 | 13 / 15 | 60 | 60 | 17 / 33 | 19 | 417 | yes |
| Lightweight Charts | 10k | 235 | 69 | 17 / 19 | 1.1 | 15 / 19 | 60 | 59 | 17 / 33 | 31 | 587 | yes |
| Lightweight Charts | 25k | 283 | 157 | 17 / 19 | 1.1 | 28 / 84 | 58 | 44 | 17 / 40 | 334 | 785 | yes |
| Lightweight Charts | 100k | 867 | 634 | 17 / 19 | 1.3 | 370 / 788 | 8 | 6 | 17 / 3051 | 372 | 1635 | yes |
| Lightweight Charts | 250k (10 ind) | 3209 | 2900 | 17 / 19 | 1.7 | 2320 / 3981 | 3 | 1 | – | 1261 | 3285 | **failed** (interop timeout) |
| uPlot | 1k | 119 | 15 | 17 / 19 | 0.6 | 12 / 15 | 60 | 60 | 17 / 19 | 6 | 358 | yes |
| uPlot | 10k | 157 | 34 | 17 / 18 | 0.7 | 12 / 15 | 60 | 60 | 17 / 18 | 12 | 337 | yes |
| uPlot | 25k | 641 | 310 | 17 / 18 | 0.7 | 10 / 11 | 60 | 60 | 17 / 18 | 19 | 370 | yes |
| uPlot | 100k | 374 | 283 | 17 / 19 | 0.6 | 5 / 8 | 60 | 60 | 17 / 19 | 56 | 384 | yes |
| uPlot | 250k (10 ind) | 1295 | 1183 | 17 / 19 | 0.8 | 7 / 9 | 60 | 60 | 17 / 19 | 176 | 589 | yes |
| KLineChart | 1k | 137 | 17 | 17 / 19 | 0.1 | 14 / 17 | 60 | 60 | 17 / 19 | 9 | 411 | yes |
| KLineChart | 10k | 191 | 59 | 17 / 18 | 2 | 10 / 17 | 60 | 60 | 17 / 19 | 28 | 430 | yes |
| KLineChart | 25k | 232 | 116 | 17 / 19 | 1.8 | 13 / 17 | 60 | 59 | 17 / 19 | 50 | 524 | yes |
| KLineChart | 100k | 538 | 417 | 16 / 20 | 2 | 8 / 48 | 57 | 50 | 17 / 19 | 137 | 816 | yes |
| KLineChart | 250k (10 ind) | 1680 | 1468 | 17 / 19 | 2.8 | 14 / 268 | 53 | 30 | 17 / 19 | 333 | 1576 | yes |

### 6.2 Bounded window (100,000 bars in .NET)

| Library | bars in renderer | history page ms p50 / p95 | symbol switch ms | pan p50 / p95 | 10 Hz tick→screen p50 / p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50 / p95 | JS heap MB | renderer RSS MB | data identical to .NET after paging + jump | user drawing after eviction |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 2,000 | 53 / 54 | 97 | 17 / 17 | 13 / 16 | 60 | 60 | 17 / 34 | 42 | 448 | yes | kept |
| Lightweight Charts | 5,000 | 50 / 53 | 83 | 17 / 18 | 11 / 15 | 60 | 60 | 17 / 34 | 19 | 495 | yes | kept |
| Lightweight Charts | 10,000 | 66 / 73 | 101 | 17 / 18 | 14 / 17 | 60 | 60 | 17 / 34 | 105 | 581 | yes | kept |
| Lightweight Charts | 20,000 | 137 / 138 | 160 | 17 / 19 | 21 / 25 | 59 | 55 | 17 / 38 | 118 | 820 | yes | kept |
| Lightweight Charts | all 100k | n/a | 634 | 17 / 19 | 370 / 788 | 8 | 6 | 17 / 3051 | 372 | 1635 | yes | n/a |
| uPlot | 2,000 | 33 / 35 | 65 | 17 / 18 | 11 / 13 | 60 | 60 | 17 / 19 | 6 | 340 | yes | kept |
| uPlot | 5,000 | 33 / 35 | 61 | 17 / 18 | 13 / 15 | 60 | 60 | 17 / 19 | 8 | 354 | yes | kept |
| uPlot | 10,000 | 33 / 34 | 67 | 17 / 18 | 10 / 12 | 60 | 60 | 17 / 19 | 11 | 362 | yes | kept |
| uPlot | 20,000 | 33 / 35 | 100 | 17 / 19 | 5 / 6 | 60 | 60 | 17 / 18 | 16 | 371 | yes | kept |
| uPlot | all 100k | n/a | 283 | 17 / 19 | 5 / 8 | 60 | 60 | 17 / 19 | 56 | 384 | yes | n/a |
| KLineChart | 2,000 | 33 / 34 | 61 | 17 / 18 | 15 / 17 | 60 | 60 | 17 / 19 | 12 | 419 | yes | kept |
| KLineChart | 5,000 | 33 / 34 | 67 | 17 / 18 | 11 / 14 | 60 | 60 | 17 / 19 | 22 | 442 | yes | kept |
| KLineChart | 10,000 | 35 / 49 | 83 | 17 / 19 | 13 / 18 | 60 | 60 | 17 / 19 | 11 | 474 | yes | kept |
| KLineChart | 20,000 | 53 / 62 | 129 | 17 / 19 | 10 / 14 | 60 | 60 | 17 / 19 | 49 | 515 | yes | kept |
| KLineChart | all 100k | n/a | 417 | 16 / 20 | 8 / 48 | 57 | 50 | 17 / 19 | 137 | 816 | yes | n/a |

### 6.3 Indicator count (25,000 bars, full history mirrored)

| Library | indicators | symbol switch ms | pan JS cost ms | 10 Hz tick→screen p50 / p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50 / p95 | indicator visibility toggle p50 / p95 | JS heap MB |
|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 1 | 67 | 0.8 | 14 / 17 | 60 | 60 | 17 / 33 | 33 / 35 | 37 |
| Lightweight Charts | 4 | 157 | 1.1 | 28 / 84 | 58 | 44 | 17 / 40 | 33 / 35 | 334 |
| Lightweight Charts | 10 | 281 | 1.4 | 53 / 100 | 48 | 22 | 17 / 62 | 41 / 44 | 261 |
| Lightweight Charts | 25 | 566 | 2.1 | 258 / 493 | 12 | 11 | 18 / 1388 | 84 / 117 | 495 |
| uPlot | 1 | 49 | 0.3 | 12 / 15 | 60 | 60 | 17 / 18 | 17 / 19 | 11 |
| uPlot | 4 | 310 | 0.7 | 10 / 11 | 60 | 60 | 17 / 18 | 17 / 17 | 19 |
| uPlot | 10 | 133 | 0.9 | 8 / 10 | 60 | 60 | 17 / 18 | 17 / 19 | 25 |
| uPlot | 25 | 331 | 1.2 | 7 / 9 | 60 | 60 | 17 / 18 | 17 / 19 | 58 |
| KLineChart | 1 | 85 | 1.5 | 7 / 11 | 60 | 59 | 17 / 18 | 17 / 18 | 14 |
| KLineChart | 4 | 116 | 1.8 | 13 / 17 | 60 | 59 | 17 / 19 | 17 / 17 | 50 |
| KLineChart | 10 | 165 | 2.7 | 10 / 15 | 60 | 59 | 17 / 18 | 17 / 18 | 27 |
| KLineChart | 25 | 302 | 4 | 9 / 22 | 60 | 59 | 17 / 18 | 17 / 18 | 53 |

### 6.4 Visible range (25,000 bars, full history): pan p95 ms · pan JS cost ms · 30 Hz fps

| Library | 200 visible | 500 visible | 2,000 visible | 10,000 visible (zoomed out) |
|---|---|---|---|---|
| Lightweight Charts | 19 · 0.8 · 49 | 19 · 1.1 · 44 | 18 · 1.9 · 39 | 18 · 2.2 · 36 |
| uPlot | 18 · 0.5 · 60 | 18 · 0.7 · 60 | 19 · 1.3 · 60 | 19 · 3.2 · 60 |
| KLineChart | 18 · 1.2 · 59 | 19 · 1.8 · 59 | 18 · 3.4 · 59 | 19 · 3.5 · 59 |

### 6.5 Multiple charts (25,000 bars each, 5,000-bar window, all streaming)

| Library | charts (each streaming) | pan chart 1 p50 / p95 | 10 Hz tick→screen p50 / p95 | page fps @10 Hz | page fps @30 Hz | pan while all stream p50 / p95 | JS heap MB | renderer RSS MB | all charts correct |
|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 1 | 17 / 18 | 11 / 15 | 60 | 60 | 17 / 34 | 19 | 495 | yes |
| Lightweight Charts | 2 | 17 / 19 | 20 / 23 | 60 | 60 | 17 / 34 | 85 | 586 | yes |
| Lightweight Charts | 4 | 17 / 18 | 39 / 55 | 59 | 58 | 17 / 40 | 89 | 758 | yes |
| uPlot | 1 | 17 / 18 | 13 / 15 | 60 | 60 | 17 / 19 | 8 | 354 | yes |
| uPlot | 2 | 17 / 18 | 10 / 12 | 60 | 60 | 17 / 18 | 9 | 376 | yes |
| uPlot | 4 | 17 / 18 | 8 / 10 | 60 | 60 | 17 / 18 | 11 | 390 | yes |
| KLineChart | 1 | 17 / 18 | 11 / 14 | 60 | 60 | 17 / 19 | 22 | 442 | yes |
| KLineChart | 2 | 17 / 18 | 18 / 29 | 60 | 60 | 17 / 19 | 27 | 477 | yes |
| KLineChart | 4 | 17 / 18 | 19 / 27 | 60 | 60 | 17 / 22 | 40 | 519 | yes |

The fps and frame counters are per page. The single-chart rows are the 100k / 5k-window runs.

### 6.6 Same workload in each host (25,000 bars, full history mirrored)

| Library | host | first chart ms (page) | symbol switch ms | pan p50 / p95 | 10 Hz tick→screen p50 / p95 | 30 Hz fps | pan while streaming p50 / p95 | renderer / WebContent peak RSS MB | correct |
|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | Server + Chrome | 283 | 157 | 17 / 19 | 28 / 84 | 44 | 17 / 40 | 785 | yes |
| Lightweight Charts | Server + WebKit (Playwright) | 342 | 192 | 17 / 19 | 26 / 35 | 61 | 17 / 39 | – | yes |
| Lightweight Charts | Photino (WKWebView) | 239 | 143 | 17 / 19 | 23 / 33 | 54 | 17 / 96 | 2028 | yes |
| Lightweight Charts | MAUI Hybrid (WKWebView) | 203 | 167 | 17 / 18 | 33 / 91 | 54 | 17 / 43 | 618 | yes |
| uPlot | Server + Chrome | 641 | 310 | 17 / 18 | 10 / 11 | 60 | 17 / 18 | 370 | yes |
| uPlot | Server + WebKit (Playwright) | 181 | 66 | 17 / 18 | 6 / 7 | 60 | 17 / 18 | – | yes |
| uPlot | Photino (WKWebView) | 124 | 50 | 17 / 18 | 9 / 10 | 60 | 17 / 19 | 229 | yes |
| uPlot | MAUI Hybrid (WKWebView) | 70 | 33 | 17 / 17 | 5 / 6 | 60 | 17 / 17 | 167 | yes |
| KLineChart | Server + Chrome | 232 | 116 | 17 / 19 | 13 / 17 | 59 | 17 / 19 | 524 | yes |
| KLineChart | Server + WebKit (Playwright) | 269 | 100 | 17 / 19 | 8 / 13 | 59 | 17 / 19 | – | yes |
| KLineChart | Photino (WKWebView) | 183 | 62 | 17 / 18 | 10 / 16 | 60 | 17 / 19 | 531 | yes |
| KLineChart | MAUI Hybrid (WKWebView) | 166 | 64 | 17 / 18 | 9 / 53 | 59 | 17 / 19 | 258 | yes |

Photino's LWC run had a 2 GB WebContent peak; that was the full-history LWC case. With a 5k window, WebContent RSS was 270–500 MB in Photino and 260–360 MB in MAUI (`results/v3/tables.md`, Hosts).

### 6.7 Reading the performance results

* **Realistic swing/position workload.** 1–4 charts, ≤ 10 indicators, ≤ 10 Hz, 2–10k bars in the renderer, daily to 5-minute bars. All three libraries:
  * present every interaction on the next frame;
  * keep 60 fps;
  * show updates within ~10–20 ms (one chart) or 8–40 ms (four charts).
  
  The provisional targets in the brief (≈60 fps, < 50 ms interaction, 10 Hz) are met with large margins. A tighter, still realistic target: interactions presented within 1–2 frames; data updates within 50 ms at 10 Hz.
* **Stress.** uPlot is the only library with essentially flat costs at 100k–250k bars fully mirrored. KLineChart degrades gracefully. Lightweight Charts collapses: 100k bars → 8 fps at 10 Hz; 25 indicators at 25k → 12 fps; 250k → failed.
* **Why Lightweight Charts collapses (§9.2).** Its last-bar `update()` costs time proportional to series length × number of series. In this study that is a library property, not an integration bug. Windowing removes the problem completely.
* **Frame cost differences are real but small** at realistic sizes:
  * uPlot 0.6 ms per pan move;
  * LWC 1–2 ms;
  * KLineChart 2–3.5 ms (more when zoomed out to 10k bars: 3.5 ms).
  
  LWC needs two frames (33 ms) for theme, visibility and indicator changes; the others need one.

## 7. Custom indicator integration (externally computed outputs)

All three libraries rendered the same .NET-computed outputs, with no indicator maths in JavaScript:
* line overlays and oscillators;
* a two-column band with fill (Bollinger);
* a sign-coloured histogram (MACD) and an area series (ROC);
* a multi-output study (MACD: three outputs; BB: band + basis);
* a discontinuous series (session VWAP: NaN at every session open);
* horizontal levels (RSI 70/30, support/resistance), vertical session markers, buy/sell markers, a custom symbol (diamond), text labels and rectangular zones;
* RSI divergence lines in both the price and the RSI pane.

| | Lightweight Charts | uPlot | KLineChart |
|---|---|---|---|
| How an output column reaches the renderer | one LWC series per output column; values copied into {time, value} objects (whitespace for NaN) | a typed-array view of the store column is the series data | one KLineChart indicator per (study, pane), from a generic registered template; its calc returns the store values as one object per bar |
| Gaps (NaN) | **not supported by line/area series** (whitespace points are skipped and the line is joined); emulated by making the segment before a gap transparent (public per-point colour) | NaN is not a gap in uPlot either (only null is); solved with a 30-line gap-aware, pixel-decimating path builder | undefined value = gap (native) |
| Band fill / area / sign colours | area + histogram per-point colour native; band fill custom primitive | all custom draw code | histogram colour via figure styles; band/area fill via the indicator's draw callback |
| Forming-bar update | series.update(point) per output — **cost grows with series length × number of series** (81 ms at 100k × 9 series; §10) | write in place + redraw (cost independent of history) | calc is re-run for every indicator on every update; the cached template makes it O(changed bars), the library then redraws |
| Rewrite historical outputs (parameter change) | setData for that study's series | replace columns in place | invalidate that indicator's cache |
| Add / remove an indicator instance | add/remove series (+ pane) | rebuild the stacked plots (cheap) | createIndicator / removeIndicator |
| Divergence lifecycle (create → move → finalise → remove) | primitive redraw; markers re-sent as a list | redraw | overrideOverlay / removeOverlay per drawing (no rebuild) |
| Custom JS written for this | 207-line adapter + 132-line shared drawing/annotation module | 261-line adapter + the same 132 lines | 212-line adapter (no drawing module needed) |

The lifecycle test used the stand-in engine's divergence study:
* During streaming it created provisional dashed lines in both panes from the forming pivot.
* It moved their endpoint as new extremes printed, replaced them with solid lines plus a label when the pivot was confirmed, and removed them when the condition failed.
* Each change crossed the boundary as a small JSON delta in the same frame as the bar data, so data and drawings stay consistent.

All three libraries applied these deltas incrementally. After every streaming phase the .NET and JS checksums matched; checksums cover all bar and indicator values in the window.

## 8. Financial charting functionality

Scale: **1** provided directly · **2** documented public API · **3** modest custom extension · **4** substantial custom infrastructure · **5** not reasonably supported.
"Built" = implemented and exercised in this prototype; "doc" = assessed from the library's API/types only.

| Capability | Lightweight Charts 5.3 | uPlot 1.6.32 | KLineChart 10.1.1 | ScottPlot 5.1.59 (v2 reference) |
|---|---|---|---|---|
| Candlesticks / OHLC | 1 (built) | 3 (built: 45-line draw hook incl. per-pixel aggregation when zoomed out) | 1 (built) | 1, but 3 for large data (v2 custom plottable) |
| Volume | 2 (histogram on an overlay price scale; built) | 3 (built, same draw hook) | 1 (VOL indicator, own pane; built) | 3 (v2 custom plottable) |
| Multiple panes | 1 (v5 panes, draggable separators; built) | 4 (one uPlot per pane, x-scale + cursor sync, splitter; built) | 1 (built; draggable) | 2 (Multiplot) |
| Multiple price scales | 1 (left/right/overlay scales) | 2 (scales/axes API) | 2 (createYAxis, doc) | 1 |
| Financial time axis (sessions, gaps) | 1 (index-based business time; built) | 3 (index x-axis + time formatter; built) | 1 (built) | 3 (v2) |
| Logarithmic price scale | 1 (built: context menu) | 2 (distr 3; built) | 1 (logarithm axis; built) | 3 |
| Crosshair, synchronised across panes | 1 | 2 (cursor.sync; built) | 1 | 3 (v2 custom) |
| Price/time crosshair labels | 1 | 4 (none; not built) | 1 | 3 |
| Tooltip / OHLC legend | 3 (crosshair event → DOM legend; not built) | 2 (built-in legend; disabled in prototype) | 1 (candle + indicator tooltips; built) | 3 |
| Drawing tools: create / select / move / delete | 4 (none in the package; built a shared controller, 132 lines) | 4 (same shared controller) | 1 (overlays: step drawing, select, drag, magnet modes, lock; built) | 4 |
| Trend lines | 3 (built) | 3 (built) | 1 (built) | 3 |
| Fibonacci retracement | 3 (built) | 3 (built) | 1 (built) | 4 |
| Rectangles / zones | 3 (built) | 3 (built) | 2 (custom overlay via registerOverlay; built) | 3 |
| Annotations in data coordinates (labels, markers, levels, vertical markers) | 2 (series markers + price lines native; rest via primitives; built) | 3 (built) | 2 (overlays; markers/labels via registerOverlay; built) | 2 |
| Arbitrary external indicator outputs | 1 (any series type takes any values; built) | 2 (typed arrays straight in; built) | 3 (must go through an indicator template whose calc returns one object per bar; built generic template + incremental cache) | 2 (v2 zero-copy plottables) |
| Custom rendering | 2 (series primitives, custom series) | 2 (hooks, path builders) | 2 (registerFigure/Overlay/Indicator draw) | 2 (IPlottable) |
| Runtime theme switching | 1 (applyOptions; built) | 2 (stroke functions + redraw; built) | 1 (setStyles light/dark; built) | 2 |
| High-DPI | 1 | 1 | 1 | 1 |
| Touch (pan, pinch) | 1 (doc) | 3 (none; basic pan/pinch built, untested on a device) | 1 (doc) | 3 |
| Keyboard | 3 (none; Delete/Escape built in the drawing controller) | 3 (same) | 2 (registerHotkey; Delete built) | 3 |
| History loading when scrolling back | 3 (no paging API: setData + logical-range shift; built) | 3 (built; global-index x keeps the viewport for free) | 1 (DataLoader forward/backward; built) — no prefetch, no eviction | n/a (renders the full buffer) |
| Incremental last-bar / append | 1 (update), but O(points × series) per call — see §10 | 2 (in-place typed arrays + setData; built) | 2 (subscribeBar callback; built) — triggers every indicator's calc (coalesced to a microtask) | 1 |
| State persistence (drawings, viewport, config) | 3 (application-level; built: timestamp+price in .NET) | 3 (same) | 2 (overlay points carry timestamps; built) | 3 |

### Drawing tools in practice

* **Lightweight Charts / uPlot.** Neither ships drawing tools. One controller (src/Sts.Charts/wwwroot/sts-draw.js, 132 lines) provides trend line, horizontal line, rectangle and Fibonacci with create, hit-test selection, endpoint/body dragging, Delete and Escape, and renders the engine's annotations (trend/divergence lines, zones, levels, labels, markers). Each adapter only supplies coordinate conversion and a render hook: an LWC series primitive per pane (draws inside the chart's own frame) or uPlot's draw hook. That covers the four basic tools. A TradingView-class drawing system (≈60 tools, magnet/snap, multi-select, undo, per-tool style editors, text tools, templates, z-order, hit-test of curves) would be several thousand lines and the dominant cost of the charting work.
* **KLineChart.** User tools are built-in overlays (segment, rays, straight/horizontal/vertical lines, price channel, parallel lines, Fibonacci, annotation/tag) with step-wise creation, selection, point dragging, magnet modes and locking. The prototype added only a rectangle overlay (≈15 lines via registerOverlay) and the persistence callbacks (onDrawEnd / onPressedMoveEnd → .NET). Engine annotations are locked overlays updated in place with overrideOverlay (no rebuild).
* **Persistence across windows.** All drawings are stored in .NET as (timestamp, price). .NET resolves the global bar index when sending, so an anchor outside the renderer's window still places correctly; after paging + eviction + "jump to latest" the drawing is restored with identical coordinates (§11).

## 9. Data transfer and serialisation

### 9.1 Strategies

The same 12 columns per bar (time, OHLCV, 6 indicator outputs) were delivered four ways, five repetitions each (median). End-to-end time = .NET encode + interop + JS decode to typed arrays.

| transport | bars | encoding | .NET encode ms | JS decode ms | end-to-end ms (median of 5) | payload MB | on the wire MB | .NET alloc KB / transfer |
|---|---|---|---|---|---|---|---|---|
| Server (SignalR, BlazorPack) | 5,000 | binary columnar byte[] | 0.1 | 0 | 10 | 0.46 | 0.46 | (n/a) |
| Server (SignalR, BlazorPack) | 5,000 | JSON columns (string) | 5.5 | 3 | 26 | 1.01 | 1.01 | (n/a) |
| Server (SignalR, BlazorPack) | 5,000 | JSON objects (string) | 8.3 | 2 | 42 | 1.37 | 1.94 | (n/a) |
| Server (SignalR, BlazorPack) | 5,000 | double?[][] argument | 0.1 | 2 | 31 | 0.46 | 1.01 | (n/a) |
| Server (SignalR, BlazorPack) | 20,000 | binary columnar byte[] | 0.1 | 0 | 40 | 1.83 | 1.83 | (n/a) |
| Server (SignalR, BlazorPack) | 20,000 | JSON columns (string) | 14.7 | 10 | 96 | 4.04 | 4.04 | (n/a) |
| Server (SignalR, BlazorPack) | 20,000 | JSON objects (string) | 19 | 6 | 163 | 5.49 | 7.78 | (n/a) |
| Server (SignalR, BlazorPack) | 20,000 | double?[][] argument | 0.2 | 6 | 122 | 1.83 | 4.04 | (n/a) |
| Server (SignalR, BlazorPack) | 100,000 | binary columnar byte[] | 0.7 | 1 | 203 | 9.16 | 9.16 | (n/a) |
| Server (SignalR, BlazorPack) | 100,000 | JSON columns (string) | 82.9 | 60 | 502 | 20.22 | 20.22 | (n/a) |
| Server (SignalR, BlazorPack) | 100,000 | JSON objects (string) | 89.6 | 33 | 772 | 27.47 | 38.91 | (n/a) |
| Photino IPC | 5,000 | binary columnar byte[] | 0 | 0 | 2 | 0.46 | 0.61 | 3180 |
| Photino IPC | 5,000 | JSON columns (string) | 5.5 | 1 | 14 | 1.01 | 1.01 | 11402 |
| Photino IPC | 5,000 | JSON objects (string) | 8.1 | 1 | 29 | 1.37 | 2.06 | 31548 |
| Photino IPC | 5,000 | double?[][] argument | 0.1 | 1 | 15 | 0.46 | 1.01 | 7124 |
| Photino IPC | 20,000 | binary columnar byte[] | 0.2 | 0 | 10 | 1.83 | 2.44 | 11881 |
| Photino IPC | 20,000 | JSON columns (string) | 74.3 | 4 | 117 | 4.04 | 4.04 | 45879 |
| Photino IPC | 20,000 | JSON objects (string) | 17.4 | 6 | 94 | 5.49 | 8.24 | 126492 |
| Photino IPC | 20,000 | double?[][] argument | 0.2 | 1 | 42 | 1.83 | 4.04 | 28591 |
| Photino IPC | 100,000 | binary columnar byte[] | 0.3 | 0 | 46 | 9.16 | 12.21 | 59383 |
| Photino IPC | 100,000 | JSON columns (string) | 78 | 24 | 272 | 20.22 | 20.22 | 334303 |
| Photino IPC | 100,000 | JSON objects (string) | 96.2 | 30 | 388 | 27.47 | 41.2 | 576306 |
| MAUI IPC | 5,000 | binary columnar byte[] | 0 | 0 | 3 | 0.46 | (not instrumented) | 5869 |
| MAUI IPC | 5,000 | JSON columns (string) | 4.6 | 2 | 11 | 1.01 | (not instrumented) | 15525 |
| MAUI IPC | 5,000 | JSON objects (string) | 6 | 2 | 21 | 1.37 | (not instrumented) | 40906 |
| MAUI IPC | 5,000 | double?[][] argument | 0.1 | 0 | 16 | 0.46 | (not instrumented) | 11252 |
| MAUI IPC | 20,000 | binary columnar byte[] | 0.1 | 0 | 11 | 1.83 | (not instrumented) | 22459 |
| MAUI IPC | 20,000 | JSON columns (string) | 18.7 | 5 | 44 | 4.04 | (not instrumented) | 62439 |
| MAUI IPC | 20,000 | JSON objects (string) | 23.5 | 6 | 86 | 5.49 | (not instrumented) | 163987 |
| MAUI IPC | 20,000 | double?[][] argument | 0.2 | 1 | 60 | 1.83 | (not instrumented) | 45151 |
| MAUI IPC | 100,000 | binary columnar byte[] | 0.6 | 0 | 55 | 9.16 | (not instrumented) | 112133 |
| MAUI IPC | 100,000 | JSON columns (string) | 97.4 | 29 | 227 | 20.22 | (not instrumented) | 417134 |
| MAUI IPC | 100,000 | JSON objects (string) | 124.8 | 32 | 443 | 27.47 | (not instrumented) | 763808 |

Findings:
* **Binary columnar byte[] is the right format everywhere.**
  * 0.1 ms to encode 5k bars (one memcpy per column) and ~0 ms to decode (typed-array views).
  * 2.2× smaller than JSON columns and 3× smaller than JSON objects (4.2× on the wire, because object strings are re-escaped).
* **The transport is not the same in every host:**
  * *Interactive Server (BlazorPack/MessagePack).* byte[] arguments travel as binary, 1.00× payload on the wire. The Uint8Array arrives at an unaligned offset, so the decoder makes one copy before creating Float64Array views (`alignCopies` = every frame). Larger frames cost more here than in the WebViews (100k bars: 203 ms vs 46–55 ms) because they go through the socket.
  * *Photino and MAUI (BlazorWebView IPC).* Interop is a string channel: byte[] is **base64** inside the JSON message (measured 1.33× in Photino). The received buffer is aligned, so the JS views are zero-copy. MAUI's IPC bytes could not be instrumented (`window.external` is installed after page scripts run). MAUI's timings match Photino's, and both use the same Microsoft.AspNetCore.Components.WebView 11 message format.
* **Blazor's own JSON for `double?[][]` arguments** is 2.2× the binary size and 3–5× slower end to end. Use it only for small control messages.
* **Copies along the path, uPlot (the leanest library):**
  1. engine columns → frame byte[] (one .NET memcpy per column);
  2. transport (binary socket, or base64 in WebViews);
  3. in Server only, one alignment copy;
  4. one memcpy into the window store;
  5. uPlot then **reads typed-array views of the store with no per-point objects**. Forming-bar updates are written in place; uPlot just redraws.

  So "zero-copy" holds only for the last hop (store → renderer) and, in WebViews, for decode. Lightweight Charts and KLineChart allocate one JS object per bar per series on load and on every prepend.
* **.NET allocations per load** are the frame array itself (469 KB for 5k bars × 12 columns, a large-object-heap allocation) plus serialisation buffers. A soak of 260 symbol/history cycles in Photino caused ~630 gen-2 collections in 6 min, all background GCs with no visible stalls. Production code should rent frames from `ArrayPool`.
* **Interop calls per operation (build B).**
  * load ≤ 1 MiB: 1 call; larger: pipelined 1 MiB chunks;
  * tail update: 1 call per frame, up to 4 in flight, coalesced beyond that;
  * history page: 1 JS→.NET call returning a byte[];
  * indicator add, remove or parameter change: 1 call;
  * user drawing: 1 JS→.NET call.

### 9.2 Lightweight Charts update cost (isolated)

Standalone page with no STS code (`bench/lwc-diag`): time of one `series.update()` of the last bar, median.

| points per series × series | 25k × 1 | 25k × 9 | 100k × 1 | 100k × 3 | 100k × 9 |
|---|---|---|---|---|---|
| synchronous update() ms | 2.7 | 20.7 | 16.3 | 35 | 81 |

This is why fully mirrored histories degrade in Lightweight Charts and why a bounded window fixes it.

## 10. Historical windowing

**Implementation.**
* *.NET (`ChartFeed`):* keeps the full history; sends only [Lo, Hi).
* *JS (`sts-core.js`):*
  * requests `LoadBefore` when the view comes within max(150, min(visible, 1000)) bars of the window's left edge;
  * prepends;
  * evicts the far end beyond the window size, never closer than half a page to the view;
  * leaves live mode when the newest bars are evicted.
* *Per library:*
  * Lightweight Charts re-sets data and shifts the logical range by the number of prepended bars (≈15 lines);
  * uPlot uses the global bar index as x, so the viewport is preserved for free;
  * KLineChart uses its own DataLoader (`forward` = older), which fires only when the left edge is reached and never evicts.

**Results (§6.2 and the persistence runs, build B).**
* **History pages render in 33–66 ms locally** (LWC 48–66, uPlot 33, KLineChart 33–53 with 2k–20k windows) and in 133–152 ms at 100 ms RTT.
* **Prefetch hides it** for LWC and uPlot: the request goes out well before the edge. KLineChart's edge-triggered loading shows a brief stop at the edge.
* **Correctness.**
  * After 5 history pages, eviction, "go to date" and "jump to latest", every bar and indicator value in the renderer equals .NET (checksums) for all three libraries.
  * A user trend line drawn near the live edge, then evicted and restored, came back at the same timestamp/price and the same library pixel position: LWC `timeToCoordinate` = our index mapping; uPlot index = time lookup; KLineChart overlay timestamp and dataIndex = expected.
* **Indicator alignment.** Indicators stay aligned because output columns travel in the same frame as bars and share their global index.
* **Symbol / timeframe switching.** A window re-load (50–170 ms locally for 5k bars; 1 RTT + transfer remotely).
* **Live data while scrolled back.**
  * LWC and uPlot: when the newest bars have been evicted, ticks keep updating .NET only. The chart shows HISTORY with "Jump to latest", and the live tail is re-sent on return (`LoadAfter` / re-centre). No data is lost; the checksum after the jump equals .NET.
  * KLineChart: never evicts, so it stays live.

**Does windowing degrade normal navigation?** Not measurably at 2k–10k bars: pan, zoom and crosshair are unchanged and paging happens ahead of the view. The cost is code:
* .NET: ≈ 90 lines;
* JS core: ≈ 60 lines;
* LWC: ≈ 15 lines;
* plus making drawings and annotations index-independent (time + price, with .NET resolving indices).

**Recommended windows.**
* Lightweight Charts: 5,000 bars. Its update cost starts to show at 20k: 30 Hz → 55 fps, 10 Hz tick→screen 21/25 ms.
* uPlot and KLineChart: 5,000–10,000 bars for memory, not speed.

## 11. Memory and stability

Each soak cycle:
* switched symbol and timeframe (new window);
* added and removed a MACD;
* created and deleted user drawings;
* paged history twice and jumped back to live (window 5k of 50k);
* ran interactions;
* disposed and recreated the whole chart every third cycle (workspace open/close);
* streamed at 5 Hz throughout.

| Run (8 min web / 6 min Photino) | cycles | JS heap MB over time (Chrome) | .NET managed MB | .NET process RSS MB | renderer / WebContent RSS MB (start → end) | final state = .NET |
|---|---|---|---|---|---|---|
| Lightweight Charts, Server + Chrome | 227 | 46 · 87 · 100 · 161 · 41 · 51 · 56 · 122 · 64 (sawtooth, no trend) | 23–86 (sawtooth, no trend) | 206–263 | 587 → 688 (range 526–688) | yes |
| uPlot, Server + Chrome | 343 | 6 → 9 (flat) | 19–86 (sawtooth, no trend) | 206–257 | 353 → 369 | yes |
| KLineChart, Server + Chrome | 335 | 18 · 19 · 25 · 27 · 43 · 24 · 35 · 25 · 25 (no trend) | 22–28 | 197–244 | 471 → 497 | yes |
| KLineChart, Photino | 260 | n/a (WebKit) | 11–35 (sawtooth) | 223–251 | 440 → 511 | yes |

Interpretation:
* **No monotonic growth** in the JS heap or .NET managed memory for any library; the curves are garbage-collection sawtooth.
* **Renderer RSS creeps slightly:**
  * uPlot +16 MB and KLineChart +26 MB in Chrome over 8 min;
  * KLineChart in Photino +71 MB over 6 min, flattening in the last third (497 → 505 → 511).
  
  Lightweight Charts oscillates in a wider band (526–688 MB) without a trend.
* None of this shows an unbounded leak in an 8-minute window, but the creep has not been followed long enough to prove a plateau. **A multi-hour soak of the chosen library is the first follow-up.** No anomaly was traced to the integration: chart disposal removes canvases and observers, and `StsChart.LiveInstances` returned to the expected count in every outage and restart test.

Startup and desktop footprint are in §14.

## 12. Interactive Server and remote responsiveness

Latency proxy between browser and server; RTT = 2 × one-way delay; build B; 25,000 bars, 5,000-bar window. Each cell:
* pan p50/p95 (local);
* tick→screen p50/p95 at 5 Hz;
* symbol switch ms (window re-load, includes one extra round trip for the measurement probe);
* history page p50/p95;
* chart→server acknowledged command ms (persist a drawing and await the server).

| RTT ms | Lightweight Charts | uPlot | KLineChart |
|---|---|---|---|
| 0 | 17 / 17 · 12 / 22 · 50 · 48 / 50 · 16 | 17 / 19 · 6 / 9 · 33 · 33 / 34 · 16 | 17 / 19 · 7 / 24 · 38 · 32 / 34 · 16 |
| 25 | 17 / 19 · 26 / 37 · 94 · 68 / 73 · 29 | 17 / 18 · 24 / 26 · 86 · 52 / 62 · 30 | 17 / 18 · 21 / 35 · 102 · 57 / 66 · 30 |
| 50 | 17 / 19 · 46 / 51 · 152 · 99 / 105 · 56 | 17 / 18 · 39 / 41 · 136 · 82 / 85 · 56 | 17 / 18 · 44 / 49 · 144 · 83 / 83 · 55 |
| 100 | 17 / 18 · 66 / 74 · 248 · 152 / 152 · 106 | 17 / 18 · 62 / 64 · 238 · 132 / 134 · 106 | 17 / 18 · 69 / 73 · 255 · 133 / 133 · 106 |
| 200 | 17 / 18 · 119 / 127 · 455 · 250 / 273 · 207 | 17 / 19 · 113 / 115 · 437 · 233 / 233 · 206 | 17 / 19 · 117 / 121 · 451 · 239 / 246 · 206 |

* **Local interaction is independent of the network:** pan and crosshair stay at 17 ms from 0 to 200 ms RTT.
* **Server→chart updates cost one-way latency + 10–19 ms** of render/coalescing.
  * With only one frame in flight (build A) they cost up to a full extra round trip (RTT 200: 190–207 ms). Pipelining (≤ 4 unacknowledged frames, coalescing beyond that) fixed it.
  * Chart→server commands cost one RTT.
  * Window loads cost one RTT + transfer.
* **First chart after page load** is 1.2–1.5 s at 100 ms RTT, mostly Blazor circuit start-up round trips: 160 ms locally, 2.4–2.6 s at 200 ms.
* **Bandwidth.**
  * At 4 Mbit/s + 100 ms RTT: symbol switch ≈ 1.07 s (480 KB window) and history page ≈ 480 ms; interactions unaffected.
  * At 1 Mbit/s all three runs failed:
    * LWC: no result within 600 s;
    * uPlot: interop timeout (30 s) on an indicator add after three symbol switches;
    * KLineChart: the page itself failed to load through the throttling proxy.
  
  The proxy throttling is simple and the failure was not root-caused. For slow links, use a 2k window (190 KB per load) and consider raising the JS interop timeout. Low-bandwidth remote access is an open risk (§23).

**Outage and reconnection** (`bench/v3-outage.mjs`, all three libraries, 5 Hz stream):

| Scenario | During the outage | After restoration |
|---|---|---|
| Network cut 15 s (circuit retained) | Pan/zoom keep working locally with trusted input (event→frame p50 14 ms, p95 30–37 ms). The chart shows **DISCONNECTED · last update n s ago** within ~1 s (driven by Blazor's reconnect state, not by the server). | Blazor reconnects to the same circuit. `CircuitHandler.OnConnectionUp` makes each chart resynchronise its window and keep its viewport; frames sent before the drop are discarded by sequence number. **Checksum = .NET**, ticks generated = ticks represented (200/200), one chart instance. |
| Server restarted during a 20 s cut (all circuits lost) | as above | Reconnect is **rejected**. The chart switches to **STALE** and stays usable on its last data. The page reload (browser refresh) creates a new circuit; the chart reloads with correct data, one live chart instance and no leaked server-side streams. |
| Browser refresh / short retention (5 s) | — | New circuit; the old circuit's charts are disposed and their streams stopped (`LiveInstances` back to 1); correct data. |

The application can tell stale data from live data without the server, because staleness is judged in JS: the expected update rate plus Blazor's reconnect state.

## 13. API surface and security architecture

| | Architecture A web (ScottPlot WASM workspace, v2) | Architecture B web (JS chart, Interactive Server) |
|---|---|---|
| Externally reachable endpoints | static files incl. _framework (WASM runtime + app DLLs), /api/history (chart data), /hubs/market (SignalR hub), the Blazor circuit (_blazor) for server pages | static files, the Blazor circuit (_blazor). Nothing else. |
| Where market data / indicators run | server; client DLLs (engine, chart code) are downloadable and inspectable | server only; the browser receives numbers to draw |
| Authentication surface | cookie/token for the API and the hub **and** the circuit, plus per-message authorisation in the hub | the circuit (standard ASP.NET Core auth on the host page + AuthorizeView/[Authorize] in components) |
| Inputs that must be treated as untrusted | API query parameters, hub method arguments, WASM-side state | [JSInvokable] methods on the chart component (LoadBefore/LoadAfter: counts clamped; UserDrawing: kind/pane/colour/size validated, engine annotations read-only, count capped; UserDrawingRemoved: only user-owned ids) and ordinary Blazor event handlers |
| Resource exhaustion | per-request limits on the API, hub message limits, client-side subscriptions | per-circuit: number of charts, streaming rate, history request size (clamped), SignalR MaximumReceiveMessageSize (32 KB default applies to JS→.NET), circuit retention limits |

Notes:
* Removing REST endpoints does not remove attack surface. Every [JSInvokable] method and every UI event is a remote call from an untrusted client and is validated server-side (ChartFeed.AcceptUserDrawing is the template).
* The bars and indicator values a user sees are by definition disclosed to that user. Credentials, broker sessions and order execution stay server-side in both architectures; in B, no engine assembly is shipped to the browser at all.
* The desktop hosts have no network entry point in this prototype. Both Photino and MAUI host the services in-process. If STS deploys the engine as a separate process, the desktop needs a transport (named pipe / loopback with auth) and the "direct service call" advantage shrinks to the UI layer.
* All chart assets are bundled under _content/Sts.Charts/lib (licences alongside); no CDN or external service is contacted.

## 14. Photino vs MAUI Blazor Hybrid

Both hosts ran the identical Razor class libraries (workspace, chart component, benchmark and check pages) with all three libraries. Both use the system WKWebView on macOS.

| Host | Library | launch → first chart, 1st run ms | launch → first chart, warm median ms | app process RSS MB | WebContent RSS MB | total RSS MB (app + WebKit) |
|---|---|---|---|---|---|---|
| Photino 4.0.13 | Lightweight Charts | 771 | 498 | 194 | 110 | 338 |
| Photino 4.0.13 | uPlot | 439 | 447 | 194 | 58 | 284 |
| Photino 4.0.13 | KLineChart | 477 | 453 | 193 | 84 | 316 |
| MAUI 11.0.100.1 | Lightweight Charts | 1830 | 610 | 170 | 125 | 376 |
| MAUI 11.0.100.1 | uPlot | 618 | 557 | 170 | 72 | 320 |
| MAUI 11.0.100.1 | KLineChart | 550 | 578 | 170 | 97 | 352 |

| | Photino.Blazor 4.0.13 | MAUI Blazor Hybrid 11.0.100.1 (Mac Catalyst) |
|---|---|---|
| Rendering / interaction / streaming | identical within noise (§6.6) | identical within noise |
| Startup, launch → first chart | ≈ 450–500 ms warm, 0.44–0.77 s first | ≈ 560–610 ms warm, 0.55–1.83 s first |
| Footprint at first chart | app 194 MB (framework-dependent `dotnet` host) + WebKit | app 170 MB + WebKit |
| Interop | BlazorWebView IPC, base64 for byte[] (measured) | same message format (same WebView package) |
| Package size | 18 MB framework-dependent (needs .NET installed); **102 MB self-contained** osx-arm64 folder. **No .app bundle, signing or notarisation tooling.** | 252 MB .app built, signed by the SDK. Includes ScottPlot/SkiaSharp for the comparison page; the v2 chart-free MAUI app was 110 MB. |
| In-process services, no HTTP server, no ports | yes (verified) | yes (verified) |
| Window management, menus, multiple windows | one main window API (size/position/title/topmost); native menus and multiple Blazor windows not available out of the box (documented; not tested) | MAUI windows, `MenuBarItem`s, `Application.OpenWindow` (documented; not tested here) |
| File dialogs, clipboard | ShowOpenFile/ShowSaveFile in Photino.NET (documented); clipboard via the browser API under a custom scheme (not tested) | MAUI Essentials `FilePicker`, `Clipboard` (documented; not tested) |
| Lifecycle / background | ordinary AppKit app. The benchmark had to opt out of App Nap and activate the window to keep WebKit from throttling (benchmark hygiene, not a product need). | Catalyst uses iOS WebKit, which suspends WebContent when the app is not foreground (v2 finding); LaunchServices state restoration quirks (v2) |
| Graceful shutdown | normal process exit (verified in every run) | normal (verified) |
| Development experience | plain console project; incremental builds of a few seconds here; a start-route issue had to be fixed (§4) | Xcode/MAUI workload; slower builds (≈35 s incremental Catalyst build) |
| Platform support (documented) | Windows (WebView2), macOS (WKWebView), Linux (WebKitGTK) | Windows (WebView2), macOS (Catalyst); **no Linux** |
| Verified here | macOS only | Mac Catalyst only |
| Maintenance | last Photino.Blazor release **2025-01-23**; 0 commits to Photino.Blazor in the last 90 days; Photino.NET last push 2026-03-26; the package still targets the .NET 9 WebView (pinned to 11.0.0 here) | Microsoft, monthly servicing (MAUI 11.0.10 released 2026-11-11) |

**Verdict.** If no native controls are needed, Photino is a credible, lighter host: same rendering, ~120 ms faster start, tiny framework-dependent footprint, and Linux on paper. It is not clearly better.
* Its maintenance has largely stalled.
* It lags .NET releases.
* It offers no packaging or signing story.
* Native integrations (menus, multiple windows, notifications, auto-update) would be STS's own code.

MAUI costs ~100 ms of startup and a bigger bundle but is actively serviced and packages properly. **Use MAUI Blazor Hybrid for the desktop client, keep the host layer thin (≈150 lines here), and treat Photino as a fallback.** Both hosts only matter as shells, because the client is identical.

Both desktop hosts call application services **in-process**. If the STS engine runs as a separate service (for example, a self-hosted server shared by web and desktop), the desktop needs an authenticated transport to it. The advantage of "direct service calls" then applies only to UI-side services. That deployment choice should be made before the desktop host is.

## 15. Code reuse and implementation complexity

Non-blank, non-comment lines (`bench/loc-v3.mjs` → `results/v3/loc.json`):

| Group | Lines |
|---|---:|
| Engine stand-in (F# engine in production; not chart code) | 399 |
| Shared C#: data window, binary frames, annotations, validation (ChartFeed) | 305 |
| Shared Razor chart component (C# API over the JS module) | 216 |
| Shared workspace UI (Blazor Blueprint) | 355 |
| Shared JS: store/decoder/history paging/staleness (all libraries) | 298 |
| Shared JS: drawing tools + annotation renderer (LWC and uPlot only) | 132 |
| JS adapter: Lightweight Charts | 207 |
| JS adapter: uPlot | 263 |
| JS adapter: KLineChart | 217 |
| Host: Blazor Web App (Interactive Server) | 76 |
| Host: Photino | 89 |
| Host: MAUI Blazor Hybrid | 146 |
| Benchmark/test harness (not product code) | 694 |
| v2 ScottPlot native host pieces (Architecture A, for comparison) | 625 |

* **Shared across all hosts:** chart component, workspace, data window, JS core and adapters (≈ 1,700 lines).
* **Host-specific code is tiny:** web 76, Photino 89, MAUI 146 lines (plus XAML and Info.plist). None of it touches charts.
* **Architecture A for comparison:** the v2 ScottPlot path needed ≈ 625 lines of native host, slot tracking, WASM chart slot, API and hub code on top of the shared chart definition.

**JavaScript to maintain for the recommended KLineChart path:** `sts-core.js` (298) + `kline.js` (217) + `sts-chart.js` (13) ≈ **530 lines**, plus the vendored library.

| Library | JS to maintain | Additional infrastructure for a TradingView-class product |
|---|---|---|
| Lightweight Charts | ≈ 650 lines | the drawing-tool system: many tools, snapping, styles, undo. Thousands of lines over time. |
| uPlot | ≈ 700 lines | everything financial beyond what was built: crosshair labels, legends, touch polish, more drawing tools |

Everything else is C#: the data window, encoding, validation, studies, annotations, persistence, the workspace and the public component API. No Node build, bundler or npm runtime dependency; the libraries are copied into `wwwroot/lib` with their licences.

Estimated maintenance burden: KLineChart low–medium · Lightweight Charts medium (drawings) · uPlot high · ScottPlot (Architecture A) medium–high (native host + WASM toolchain issues).

## 16. Deployment

* **Browser (Architecture B).** One ASP.NET Core app (`out/sts-web` = 20 MB).
  * Static assets: Blueprint CSS/JS, chart module ≈ 20 KB gzip, chart library gzip 22 KB (uPlot) / 61 KB (KLineChart) / 63 KB (LWC).
  * No WebAssembly download.
  * v2's WASM workspace was 4–9 MB Brotli with ScottPlot, and needs AOT (§18).
* **Desktop.** MAUI `.app` (Catalyst; Windows via WinUI is documented but untested), or Photino (framework-dependent 18 MB / self-contained 102 MB).
* **Trimming.** Not used for the web host. MAUI Release trims: the Razor class libraries and Blueprint are rooted (`TrimmerRootAssembly`) because routable components are found by reflection. All JSON on the chart path is hand-written (`Utf8JsonWriter`), so it is trim-safe.
* **No CDN or external service at runtime.** Verified: all chart assets load from `_content/Sts.Charts/lib`.

## 17. Licensing and project health

Project data is from the GitHub API on 2026-12-04 (`results/v3/project-health.json`). "Commits 90 d" is capped at 100. Licence texts are in `src/Sts.Charts/wwwroot/lib/*.LICENSE`.

| | Licence | Commercial use / redistribution | Attribution and notices | Stars | Commits 90 d | Last release | Open issues+PRs | Notes |
|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | Apache-2.0 | yes | **Must show the TradingView attribution notice and a link to tradingview.com on the page that shows the chart.** The `attributionLogo` option satisfies the link. | 18088 | 100 | 5.3.0 (2026-11-10) | 114 | Company-backed; stable v5 API; official plugin examples (drawing tools as examples, not package features). The TradingView "Advanced Charts" product is a different, separately licensed product and is **not** needed. |
| uPlot | MIT | yes | keep the licence notice | 10697 | 100 | 1.6.32 (2025-03-14) | 137 | One primary maintainer; very stable API; plotting engine by design. |
| KLineChart | Apache-2.0 | yes | ship its LICENSE and NOTICE; the NOTICE also credits TradingView Lightweight Charts, whose code it incorporates, so reproduce that notice too (an about/licences page is enough; no on-chart logo required) | 4366 | 91 | 10.1.1 (2026-11-16) | 62 | Small team around one maintainer; 41 contributors; rapid releases (10.0.3 → 10.1.1 in 3 months). **v10 broke the v9 API** (e.g. `applyNewData` was replaced by the DataLoader). "KLineChart Pro" (Apache-2.0, a UI shell on top) is not used or needed. |
| ScottPlot (reference) | MIT | yes | licence notice | 6819 | 0 | 5.1.59 (2026-06-22) | 255 | Not yet on SkiaSharp 4, which .NET 11 WASM requires (v2). |
| Blazor Blueprint | Apache-2.0 | yes | NOTICE | 711 | 100 | 4.2.0 | 14 | young (created 2025-11), very active |
| Photino.Blazor / .NET / Native | Apache-2.0 | yes | NOTICE | 542 / 1,361 / 184 | 0 | 2025-01 | 16 / 44 / 34 | maintenance stalled since early 2025 |
| .NET MAUI | MIT | yes | — | 23k | 100 | 11.0.10 (2026-11-11) | 1,345 | Microsoft |

Dependency licences: none of the three JavaScript libraries has runtime dependencies. KLineChart's bundle includes tslib (0BSD) and code derived from Lightweight Charts (Apache-2.0), both covered by its NOTICE.

**Fork risk.**
* *KLineChart:* moderate. A single-maintainer project with fast major versions. Apache-2.0 makes a fork legally simple, but maintaining a large TypeScript codebase is not free. Pin the version; review upgrades.
* *Lightweight Charts:* low (company-backed).
* *uPlot:* low for the core (stable), but STS would own most of the financial features anyway.

## 18. Architecture A reference (ScottPlot)

Reused from v2, where conditions were comparable:
* Native Mac Catalyst, MAUI Hybrid: draw cost 2–7 ms, flat from 1k to 100k bars; every change presented on the second frame (33 ms); continuous pan 40–60 fps; churn soak flat at ≈148 MB.
* WebAssembly (AOT): draw 6–9 ms; pan presented at 50 ms, crosshair at 33 ms; first chart ≈ 100–120 ms after the runtime starts.
* Remote: local pan constant; tick → screen ≈ one-way + 35 ms.

These numbers come from the v2 harness, which uses the same "request → presented frame" definition. They are comparable in kind, not to the millisecond.

**New targeted rerun: ordinary, non-AOT ScottPlot WebAssembly, isolated from LiveCharts.**
* Build: `dotnet publish src/Fin.Wasm -p:ChartLib=scottplot -p:RunAOTCompilation=false`.
* Result: **fails at the first chart, at both 10k and 100k bars.** "MONO interpreter: NIY encountered in method ScottPlot.Blazor.BlazorPlot:.ctor" followed by an assertion at interp.c:4135.
* So v2's failure was not caused by LiveCharts. **ScottPlot in the browser currently needs WebAssembly AOT** together with v2's internal `_AOT_InternalForceInterpretAssemblies` workaround for SkiaSharp/HarfBuzzSharp, and SkiaSharp 4 forced under both libraries.
* No compiler investigation was done, as instructed.
* Raw data: `results/v3/raw/scottplot-wasm-interp/`.

## 19. Decision framework

### 19.1 Fundamental requirements

| Requirement | Lightweight Charts | uPlot | KLineChart | ScottPlot (Architecture A) |
|---|---|---|---|---|
| Responsive local interaction | ✅ (next frame) | ✅ | ✅ | ✅ (2 frames native, 3 frames WASM pan) |
| Correct historical and streaming data | ✅ (checksums) | ✅ | ✅ | ✅ (v2) |
| Practical custom-indicator integration | ✅ (gap workaround needed) | ✅ (custom paths) | ✅ (template + cache) | ✅ |
| Multiple synchronised panes | ✅ native | ⚠️ custom (built) | ✅ native | ✅ Multiplot |
| Extensible drawings and annotations | ⚠️ primitives; tools to build | ⚠️ everything to build | ✅ built-in + extensible | ⚠️ to build |
| Reliable desktop + browser integration | ✅ all hosts | ✅ | ✅ | ⚠️ native overlay conflict; WASM needs AOT + workarounds |
| Acceptable resources | ✅ **only with a bounded window** | ✅ | ✅ | ✅ |
| Licensing compatible with commercial distribution | ✅ (attribution link on screen) | ✅ | ✅ | ✅ |
| No conflict with STS architecture goals | ✅ | ✅ | ✅ | ⚠️ needs WASM + chart API + hub on the web |

No candidate fails outright. ScottPlot's ⚠️s are structural; the JavaScript libraries' ⚠️s are build work.

### 19.2 Weighted comparison

Scores are 1–5, grounded in the sections cited.

| Category (weight) | Lightweight Charts | uPlot | KLineChart | ScottPlot (A) | Evidence |
|---|---:|---:|---:|---:|---|
| Rendering & interaction performance (25 %) | 4 | 5 | 4 | 4 | §6, §9.2, v2. LWC: 5 when windowed, 2 when fully mirrored; windowing is required, hence 4. KLineChart degrades past 100k. ScottPlot: flat but 2–3 frames to present. |
| Financial functionality & extensibility (20 %) | 4 | 2 | 4 | 3 | §8. KLineChart has most built-ins but object-per-bar indicators; LWC has strong primitives but no drawing tools or gaps. |
| Architectural simplicity (20 %) | 5 | 5 | 5 | 2 | §5, §12, §13. DOM composition, Interactive Server only, no extra endpoints vs native overlays + WASM + API + hub. |
| Maintainability & implementation complexity (15 %) | 3 | 2 | 4 | 3 | §15. Drawing system to own (LWC); everything to own (uPlot); ≈ 530 JS lines (KLineChart); native host + WASM toolchain (ScottPlot). |
| Resource efficiency & stability (10 %) | 3 | 5 | 4 | 5 | §6, §11. LWC heaviest per point; uPlot leanest; ScottPlot flat 148 MB (v2). |
| Remote responsiveness & security architecture (5 %) | 4 | 4 | 4 | 3 | §12, §13. Equal local behaviour; A has more entry points. |
| Deployment, platform support, project health (5 %) | 5 | 3 | 3 | 3 | §16, §17. |
| **Weighted total** | **4.00** | **3.80** | **4.15** | **3.25** | |

### 19.3 Sensitivity analysis

Each scenario raises one weight and scales the others proportionally.

| Scenario | Lightweight Charts | uPlot | KLineChart | ScottPlot |
|---|---:|---:|---:|---:|
| Base weights | 4.00 | 3.80 | **4.15** | 3.25 |
| Performance 40 % | 4.00 | 4.04 | **4.12** | 3.40 |
| Architectural simplicity 35 % | 4.19 | 4.03 | **4.31** | 3.02 |
| Financial functionality 35 % | 4.00 | 3.46 | **4.12** | 3.20 |
| Maintainability 30 % | 3.82 | 3.48 | **4.12** | 3.21 |
| Realistic swing-trading emphasis (performance re-scored on 1–4 charts, ≤ 10 Hz, 2–10k bars: LWC/uPlot/KLineChart 5, ScottPlot 4) | 4.25 | 3.80 | **4.40** | 3.25 |
| Project health / ecosystem 20 % | **4.16** | 3.67 | 3.97 | 3.21 |

**Break-even.** KLineChart's lead over Lightweight Charts comes from maintainability (+1) and resources (+1) against project health (−2). Lightweight Charts overtakes once project health/ecosystem carries more than **≈ 12 %** of the weight; this assumes performance stays equal at 4, i.e. the renderer is windowed. uPlot leads only if performance gets ≥ 40 % and the cost of building financial features is ignored. ScottPlot is last in every scenario because its architectural cost (−3 on a 20 % category) outweighs its resource advantage.

### 19.4 Trade-offs, quantified

* **JavaScript slightly slower than ScottPlot, without native overlays or mandatory WASM?** The JS libraries are not slower at realistic sizes:
  * they present on the next frame (17 ms) where ScottPlot needs 33 ms native and 33–50 ms WASM;
  * their per-move cost (0.6–3.5 ms) is in the same range as ScottPlot's draw cost (2–9 ms).
  
  ScottPlot wins on flat cost at 100k+ bars fully in memory and on memory (≈ 148 MB). Neither matters with a 5k window. In exchange, the JS path removes the overlay workaround (≈ 350 lines and a permanent UX restriction) plus the WASM toolchain chain (SkiaSharp 4 override + AOT + internal workaround), and it needs no chart API or hub.
* **uPlot: superior performance, but custom drawing infrastructure.**
  * Gains: ≈ 1 ms less JS work per frame than LWC/KLineChart; 3–10× less JS heap (6–56 MB vs 19–372 MB); the only library that stays at 60 fps at 250k bars fully mirrored.
  * Costs: +260 lines of adapter for things the others provide (candles, volume, panes, axes, touch), the same 132-line drawing module, and no crosshair labels or legend yet. With a 5k window the performance gain is invisible to the user (both 60 fps, 1 frame).
* **KLineChart: slightly lower performance, much less financial development.**
  * Costs: 2–3.5 ms per pan move (vs 0.6 for uPlot); 30 fps at 30 Hz only at 250k fully mirrored.
  * Saves: the entire drawing-tool system (the 132-line module would need to grow into thousands of lines to match KLineChart's tools), tooltips/legend, the volume pane, axis labels and history loading.
* **Lightweight Charts: mature API, but windowing and drawing extensions.**
  * Windowing: ≈ 90 .NET + 60 JS + 15 adapter lines; it brings LWC from 8 fps to 60 fps at 100k history and cuts the heap 20×.
  * Drawings: start at ≈ 130 lines for four tools and grow with every tool.
  * In return: the most battle-tested financial charting core and company backing.
* **ScottPlot: memory efficiency and direct buffer access, for a more complicated client.** Its direct access to .NET buffers is elegant: no transfer, no window. But the browser needs WASM + AOT + an API + a hub, and the desktop needs a native overlay host whose UX limitations remain. The JS architecture's transfer cost is ~10 ms per 5k-bar window load, which is not a user-visible cost.

## 20. Recommendations

**Library: KLineChart 10.1.1** (pin it; upgrade deliberately). Conditions:
1. Keep `StsChart` + `ChartFeed` as the boundary: data, indicators, annotations and drawings in .NET; the library behind a ≈ 220-line adapter. Switching to Lightweight Charts stays a ≈ 350-line job (adapter + drawing module), already prototyped.
2. Feed external indicators through the single generic template with the incremental cache (`kline.js` `_indicator`).
3. Bound the history: initial window 5k bars; re-centre on symbol/timeframe change and "jump to latest". KLineChart grows its own list when scrolling back; it never evicts.
4. Run a multi-hour soak, and a check of KLineChart's touch, keyboard and RTL behaviour, before committing.

**Choose Lightweight Charts instead if** TradingView backing and API stability are worth more to STS than the drawing-tool work, i.e. maturity outweighs ≈ 12 % in §19.3. Then:
* use a 5k-bar window (never mirror the full history);
* build drawings as series primitives on the existing controller;
* keep the gap workaround and the attribution link.

**Client architecture.**
* **Browser.** Blazor Web App with Interactive Server everywhere and no WebAssembly. Chart data and updates go over the circuit as binary byte[] interop. Add a `CircuitHandler`-driven resync (as built) and JS-side staleness detection. No chart-data API, no market-data hub.
* **Desktop.** MAUI Blazor Hybrid hosting the same Razor class libraries, with services in-process. Photino is a fallback.
* **Shared.** One RCL for the workspace (Blazor Blueprint), one RCL for the chart component + ES modules. All application logic in C#. Library JS vendored; no Node build.
* **Do not adopt Architecture A** (native ScottPlot + WASM workspace) for STS.

## 21. Per-library summary

| | Lightweight Charts | uPlot | KLineChart |
|---|---|---|---|
| **Already works** (built here) | candles, volume, panes, external lines/areas/histograms, markers, price lines, primitives for zones/trendlines/labels, log scale, theme, history paging with viewport preservation, drawing tools via our controller, all hosts | everything in the workspace, via custom code; typed-array ingestion; best scaling | candles, VOL, panes, tooltips, built-in drawing tools with persistence, custom overlays (rect/marker/label), external indicators via template, DataLoader paging, theme, log axis, all hosts |
| **Modest engineering** | gap workaround (done); legend/tooltip; more drawing tools; keyboard shortcuts | crosshair labels, legend, touch polish, pane splitter polish | prefetch before the left edge (DataLoader only fires at the edge), eviction, styling the built-in tools to the app theme |
| **Substantial** | a TradingView-class drawing system (tool catalogue, snapping, styles, undo, text) | the whole financial feature set at product quality, plus drawings | — (only if the built-in tool set or its UX had to be replaced) |
| **Unverified** | touch on real devices, Windows/Linux, multi-hour soak | touch on real devices, Windows/Linux | touch/RTL, Windows/Linux, multi-hour soak (slight RSS creep in 6–8 min), behaviour across future v10.x releases |
| **Long-term maintenance risk** | owning the drawing system; O(n) updates if anyone removes the window | owning almost everything | single-maintainer dependency, major-version churn, object-per-bar indicator API |

## 22. Answers to the final questions

1. **Best overall fit:** KLineChart: the least custom financial code with performance that meets STS's needs. Lightweight Charts is a close, safer-ecosystem second (§19).
2. **Best rendering and interaction performance:** uPlot. Lowest per-frame cost (0.6 ms per pan move), flat to 250k bars, lowest memory.
3. **Most efficient integration with the numerical buffers:** uPlot on the JS side: typed-array views of the window store, no per-point objects, in-place updates. ScottPlot is more direct still on the desktop (plottables over the .NET arrays, no transfer), but it is not part of the recommended architecture.
4. **Least custom financial infrastructure:** KLineChart (≈ 220-line adapter; built-in drawing tools, tooltips and paging).
5. **Does windowing fix Lightweight Charts' memory and streaming limits?** Yes.
   * At 100k history with a 5k window: 10 Hz updates in 11/15 ms (p50/p95), 60 fps at 30 Hz, 19 MB JS heap. Fully mirrored: 370/788 ms, 8 fps, 372 MB.
   * History pages arrive in 50–66 ms with the viewport and drawings preserved, and data checksum-identical.
   * Cost: ≈ 165 lines in total.
   * Keep the window ≤ 10k: degradation starts to show at 20k.
6. **Does uPlot's data architecture give a meaningful practical advantage?** Measurable, but not decisive. It needs 3–10× less JS memory and is the only library that scales flat without windowing. With windowing, all three are equally responsive to the user, so the advantage does not repay roughly twice the custom JavaScript.
7. **Do KLineChart's built-ins substantially reduce effort?** Yes, and they are genuinely usable. Verified:
   * built-in drawing tools with select, drag and delete, persisted to .NET by timestamp;
   * locked engine annotations updated in place;
   * tooltips and panes;
   * DataLoader history paging;
   * arbitrary external indicators through one generic template.
   
   The one weak spot is the object-per-bar indicator API (mitigated with a cache).
8. **Interactive Server throughout, without Blazor WASM?** Yes:
   * local interactions are unaffected by latency (17 ms at 0–200 ms RTT);
   * updates arrive at one-way latency + ~10–19 ms;
   * history pages take one round trip;
   * outages, reconnects and server restarts are handled with correct data.
9. **Can the chart-data API and the market-data hub go?** Yes. History, updates, indicator changes and drawing persistence all use the circuit (binary on the wire). A dedicated transport would only be justified for very low-bandwidth clients (§12) or for sharing one feed across many browser tabs, neither of which was needed here.
10. **Does JavaScript charting eliminate the native overlay limitations?** Yes, completely: menus, popovers, tooltips, dialogs, context menus, the command palette and floating toolbars compose above the charts in every host (§5).
11. **Is Photino a better desktop host than MAUI without native controls?** Not clearly. It is slightly faster and lighter (startup ≈ 450 vs 580 ms, smaller bundle) with identical rendering, but its maintenance has stalled, it lags .NET releases, and it has no packaging story. Prefer MAUI; keep Photino as a fallback.
12. **Does ScottPlot's performance advantage justify its architectural complexity?** No. At realistic sizes the JS libraries are as fast or faster to the screen. ScottPlot's advantages (flat cost with unbounded history, low memory, C#-only) don't offset the native overlay restrictions, the WASM AOT dependency (no interpreter fallback), the SkiaSharp override, and the extra API/hub surface.
13. **How much JavaScript would we maintain?** ≈ 530 lines for KLineChart (shared core + adapter); ≈ 650 for Lightweight Charts plus its growing drawing module; ≈ 700 for uPlot plus everything it lacks. The libraries themselves are vendored files.
14. **Compromises per candidate:**
    * *KLineChart:* a smaller, single-maintainer ecosystem; young v10; object-per-bar indicators; edge-only paging without eviction; 2–3.5 ms per frame.
    * *Lightweight Charts:* build and own drawing tools; mandatory windowing; line-gap workaround; on-screen attribution.
    * *uPlot:* build and own nearly every financial feature.
    * *ScottPlot:* native overlay restrictions on the desktop, WASM + AOT + workarounds + API + hub on the web.
15. **Risks that could invalidate the recommendation** — see §23.
    * KLineChart's project health or an incompatible v11 (mitigation: pinned version, thin adapter, prototyped LWC fallback).
    * Low-bandwidth remote use of Interactive Server (1 Mbit/s runs failed).
    * The engine deployed out-of-process from the desktop (the in-process advantage disappears).
    * A multi-hour soak revealing growth that 8 minutes could not.
    * Windows/WebView2 behaviour, not tested.

## 23. Known limitations and risks

**By category:**
* **Library:**
  * LWC has O(n×series) updates and no line gaps (workaround).
  * KLineChart: object-per-bar indicators and edge-only paging.
  * uPlot has no financial features.
* **Integration (built here):**
  * coalescing caps frames in flight at 4;
  * a history page stops streaming to that chart until "jump to latest" (by design).
* **Host:**
  * Catalyst WKWebView suspends in the background (v2);
  * Photino's start-route behaviour (fixed) and stalled maintenance;
  * MAUI IPC byte counts not instrumented.
* **Network:** 1 Mbit/s runs failed; the large initial window costs one transfer per symbol switch.
* **Measurement:**
  * synthetic input in the desktop hosts;
  * trusted input only in Chrome and Playwright WebKit;
  * no real Safari (remote automation not enabled);
  * WebKit timers are 1 ms granular;
  * 60 Hz display only;
  * warm starts plus one cold run per host;
  * the matrix used build A and the remote/stability runs build B (§1);
  * soaks were 6–8 minutes.
* **Platform:** Windows and Linux are not verified for any host; touch was not tested on devices.

**Risks, ordered by impact:**
1. KLineChart project continuity.
2. Low-bandwidth Interactive Server use.
3. Engine deployment topology for the desktop.
4. Long-session memory.
5. Blazor Blueprint is young (created 2025-11): API churn in a UI library used across the whole client.

## 24. Reusable components for production

**Keep:**
* `Sts.Core/ChartFeed.cs`: window, binary frames, coalescing, validation, checksums;
* `Annotations.cs`: annotation model and change log;
* `Sts.Charts/StsChart.razor`: C# component API, reconnect resync, pipelining;
* `sts-core.js`: decoder, window store, paging, staleness;
* `kline.js` (and `lwc.js` + `sts-draw.js` as the fallback);
* the `CircuitHandler` connection monitor;
* the Blueprint workspace layout as a starting point;
* `bench/` v3 drivers for regression benchmarking.

**Keep from v2 for reference only:** `Fin.ScottPlot` zero-copy plottables, if ScottPlot is ever needed for non-trading plots.

**Replace:** `Studies.cs` is a stand-in for the F# engine.

## 25. Reproduction and raw data

~~~sh
# builds (Release)
dotnet publish src/Sts.Web -c Release -o out/sts-web
dotnet publish src/Sts.Photino -c Release -o out/sts-photino
dotnet build src/Sts.Maui -c Release && cp -R src/Sts.Maui/bin/Release/net11.0-maccatalyst/maccatalyst-arm64/StsHybrid.app out/sts-maui/
cd bench && npm install   # playwright-core + the three chart libraries (versions pinned)

# one run (host: web | photino | maui); results -> results/v3/raw/NAME.json + .proc.json + .png
node bench/v3-driver.mjs --host web --path "/bench3?lib=kline&n=100000&win=5000&ind=4&vis=500&mode=standard" --name demo
#   remote: add --latency 50 (one-way ms) [--kbps 4000]; WebKit: --browser webkit; modes: standard|quick|remote|soak|transfer|startup|outage

node bench/v3-matrix.mjs            # main matrix (resumable)
node bench/v3-post.mjs              # startup, transfer, persistence, bandwidth, UI checks, outage, soak
node bench/v3-outage.mjs --lib kline --variant outage|loss|restart
node bench/v3-ui.mjs [--browser webkit]   # Blueprint overlay + trusted-input checks -> results/v3/ui
node bench/analyze-v3.mjs           # -> results/v3/tables.md
node bench/loc-v3.mjs               # -> results/v3/loc.json
node bench/lwc-diag.mjs bench/lwc-diag   # Lightweight Charts update() cost in isolation
~~~

Interactive use: run `dotnet out/sts-web/Sts.Web.dll --urls http://127.0.0.1:5000` and open `/?lib=kline` (or `lwc`, `uplot`), `/?layout=4`, `/ui-checks` or `/bench3`. For the MAUI app, `/native-overlay?occlude=0|1` shows the ScottPlot comparison.

**Raw data:**
* `results/v3/raw/`: per-run JSON (all samples, distributions and checksums), process samples (`*.proc.json`) and screenshots;
* `results/v3/ui/`: web overlay screenshots and checks;
* `results/v3/tables.md`, `results/v3/loc.json`, `results/v3/project-health.json`, `results/v3/lwc_update_cost.json`;
* `results/v3/raw/superseded/`: build-A remote runs and the first UI pass before the theme fix;
* `results/v3/raw/scottplot-wasm-interp/`.
