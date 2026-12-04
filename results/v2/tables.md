
### Native Mac Catalyst (MAUI Blazor Hybrid, Release) — first chart, load and interaction latency (request → presented frame, ms median / p95 / p99)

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

### Native Mac Catalyst (MAUI Blazor Hybrid, Release) — library render time (request → library reports frame rendered, ms median) and continuous interaction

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

### WebAssembly in Chrome (standalone Blazor WASM, Release) — first chart, load and interaction latency (request → presented frame, ms median / p95 / p99)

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

### WebAssembly in Chrome (standalone Blazor WASM, Release) — library render time (request → library reports frame rendered, ms median) and continuous interaction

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

### Indicator-count scaling (median ms, presented): load / pan / update-last for 1 · 4 · 10 · 25 indicator series

| Platform · library | candles | load | pan | update-last |
|---|---|---|---|---|
| Mac Catalyst · ScottPlot | 10k | 33 · 33 · 33 · 33 | 33 · 33 · 33 · 33 | 33 · 33 · 33 · 33 |
| Mac Catalyst · LiveCharts2 | 10k | 231 · 447 · 981 · 2245 | 50 · 110 · 218 · 541 | 52 · 92 · 199 · 483 |
| WASM AOT · ScottPlot | 10k | 33 · 33 · 49 · 49 | 50 · 50 · 50 · 67 | 33 · 33 · 33 · 50 |
| WASM AOT · LiveCharts2 (CPU) | 1k | 36 · 57 · 97 · 271 | 50 · 53 · 91 · 197 | 33 · 33 · 108 · 284 |

### Startup and memory (standard run, 10k candles, 4 indicators)

| Platform · library | time from process/page start to first chart (ms) | .NET managed heap after load | process footprint / WASM memory | peak RSS: app / WebContent or renderer | CPU % during 30 Hz stream (app · web/renderer · GPU) |
|---|---|---|---|---|---|
| Mac Catalyst · ScottPlot | 575 | 4 MB | 120 MB footprint | 847 MB / 51 MB | 37 · 0 · 0 |
| Mac Catalyst · LiveCharts2 CPU | 953 | 120 MB | 353 MB footprint | 996 MB / 51 MB | 98 · 0 · 0 |
| Mac Catalyst · LiveCharts2 GPU | 1164 | 119 MB | 407 MB footprint | 629 MB / 51 MB | 97 · 0 · 0 |
| WASM AOT · ScottPlot | 488 | 23 MB | 100 MB wasm | 601 MB | 41 · – · 4 |
| WASM AOT · LiveCharts2 CPU | 889 | 93 MB | 495 MB wasm | 1019 MB | 100 · – · 1 |
| WASM AOT · LiveCharts2 CPU (1k) | 522 | 15 MB | 138 MB wasm | 643 MB | 78 · – · 3 |

### Multiple simultaneous charts (4 charts)

| Platform · library | candles per chart | create 4 (ms) | load 4 (ms) | pan 1-of-4 med/p95 | crosshair 1-of-4 med/p95 | theme all 4 med | managed heap with 4 | footprint / wasm |
|---|---|---|---|---|---|---|---|---|
| Mac Catalyst · ScottPlot | 25k | 92 | 79 | 33 / 33 / 34 | 33 / 33 / 33 | 83 | 14 MB | 164 MB |
| Mac Catalyst · LiveCharts2 | 10k | 124 | 1712 | 101 / 131 / 134 | 56 / 66 / 67 | 420 | 471 MB | 702 MB |
| WASM AOT · ScottPlot | 25k | 54 | 250 | 33 / 50 / 50 | 33 / 35 / 35 | 83 | 32 MB | 96 MB |
| WASM AOT · LiveCharts2 CPU | 1k | 82 | 466 | 49 / 65 / 79 | 50 / 52 / 52 | 241 | 47 MB | 138 MB |

### Long-running churn (create chart → 3 symbol loads → indicator toggles → pan → dispose, repeated)

| Platform · library | duration | iterations | managed heap start → end | footprint / wasm start → end | GC pause total | notes |
|---|---|---|---|---|---|---|
| Mac Catalyst · ScottPlot | ≈120 s | 340 | 2 MB → 4 MB | 51 MB → 147 MB | 661 ms | MB per 10 iters: 148→148→149→148→149→148→147→148→148→148→151→148→148→149→148→151→148→129→149→147→148→150→150→149→150→150→149→150→148→149→ |
| Mac Catalyst · LiveCharts2 | ≈120 s | 50 | 2 MB → 5814 MB | 51 MB → 6286 MB | 33582 ms | MB per 10 iters: 2025→3841→5383→5667→9297 |
| WASM AOT · ScottPlot | ≈120 s | 229 | 4 MB → 23 MB | 55 MB → 174 MB | 0 ms | MB per 10 iters: 174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174→174 |
| WASM AOT · LiveCharts2 CPU (1k) | ≈90 s | 117 | 4 MB → 409 MB | 55 MB → 1167 MB | 0 ms | MB per 10 iters: 286→344→591→591→591→783→975→1167→1167→1167→1167 |

### Blazor Web App: Interactive Server UI + Interactive WebAssembly chart island under simulated latency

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
