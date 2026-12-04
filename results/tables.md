### Initial load: warm median ms (cold ms) — bytes .NET→browser per load

| Library | Host | 10k / 500 vis | 10k / 2000 vis | 100k / 500 vis | 100k / 2000 vis | 1000k / 500 vis | 1000k / 2000 vis |
|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 67 (135) — 1.1 MB | 50 (83) — 1.1 MB | 196 (252) — 10.7 MB | 234 (267) — 10.7 MB | 3033 (3189) — 106.7 MB | 2897 (2979) — 106.7 MB |
| Lightweight Charts | server | 47 (116) — 805 KB | 54 (109) — 805 KB | 537 (537) — 8.0 MB | 520 (498) — 8.0 MB | 6991 (6790) — 80.0 MB | 9064 (6241) — 80.0 MB |
| Radzen | hybrid | 109 (187) — 2.9 MB | 608 (554) — 11.2 MB | 110 (166) — 2.9 MB | 593 (571) — 11.2 MB | 107 (183) — 2.9 MB | 1615 (1019) — 11.2 MB |
| Radzen | server | 104 (185) — 2.2 MB | 630 (697) — 8.4 MB | 104 (170) — 2.2 MB | 599 (612) — 8.4 MB | 291 (647) — 2.2 MB | 1105 (630) — 8.4 MB |
| ScottPlot (img) | hybrid | 63 (150) — 764 KB | 80 (162) — 799 KB | 63 (123) — 690 KB | 79 (128) — 755 KB | 88 (204) — 700 KB | 191 (351) — 802 KB |
| ScottPlot (img) | server | 60 (129) — 573 KB | 330 (696) — 599 KB | 62 (122) — 518 KB | 74 (143) — 566 KB | 63 (126) — 525 KB | 113 (248) — 602 KB |

### Operation latency, median / p95 ms — 100k candles, 4 indicators, 500 visible

| Library | Host | pan | zoom | crosshair | update-last | append | indicator-recompute | drawing-add | drawing-modify | drawing-remove |
|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 17 / 21 | 17 / 19 | 17 / 18 | 80 / 98 | 95 / 113 | 59 / 69 | 17 / 17 | 17 / 18 | 17 / 18 |
| Lightweight Charts | server | 17 / 17 | 17 / 18 | 17 / 17 | 85 / 116 | 89 / 124 | 61 / 94 | 17 / 17 | 17 / 17 | 17 / 17 |
| Radzen | hybrid | 66 / 84 | 51 / 78 | 33 / 34 | 17 / 18 | 34 / 41 | 17 / 17 | 17 / 18 | 17 / 17 | 17 / 17 |
| Radzen | server | 53 / 67 | 57 / 69 | 33 / 35 | 17 / 30 | 39 / 52 | 17 / 17 | 17 / 27 | 17 / 19 | 17 / 17 |
| ScottPlot (img) | hybrid | 50 / 66 | 67 / 84 | 83 / 94 | 76 / 84 | 66 / 67 | 50 / 67 | 50 / 67 | 67 / 84 | 67 / 83 |
| ScottPlot (img) | server | 100 / 134 | 101 / 233 | 50 / 67 | 50 / 51 | 50 / 51 | 50 / 51 | 51 / 70 | 98 / 115 | 89 / 150 |

### Operation latency, median / p95 ms — 100k candles, 4 indicators, 2000 visible

| Library | Host | pan | zoom | crosshair | update-last | append | indicator-recompute | drawing-add | drawing-modify | drawing-remove |
|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 17 / 21 | 17 / 19 | 17 / 18 | 106 / 132 | 105 / 119 | 62 / 72 | 17 / 17 | 17 / 18 | 16 / 35 |
| Lightweight Charts | server | 17 / 17 | 17 / 17 | 17 / 18 | 149 / 193 | 98 / 136 | 97 / 157 | 17 / 18 | 17 / 17 | 17 / 19 |
| Radzen | hybrid | 233 / 302 | 295 / 431 | 34 / 37 | 37 / 65 | 216 / 264 | 50 / 67 | 33 / 52 | 33 / 50 | 33 / 51 |
| Radzen | server | 252 / 425 | 413 / 623 | 33 / 34 | 51 / 73 | 264 / 315 | 51 / 72 | 39 / 50 | 45 / 62 | 50 / 66 |
| ScottPlot (img) | hybrid | 65 / 68 | 66 / 68 | 50 / 51 | 50 / 52 | 50 / 67 | 50 / 52 | 50 / 52 | 50 / 51 | 50 / 66 |
| ScottPlot (img) | server | 98 / 150 | 133 / 202 | 100 / 133 | 70 / 83 | 102 / 120 | 114 / 149 | 67 / 81 | 50 / 65 | 50 / 67 |

### Operation latency, median / p95 ms — 1000k candles, 4 indicators, 500 visible

| Library | Host | pan | zoom | crosshair | update-last | append | indicator-recompute | drawing-add | drawing-modify | drawing-remove |
|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 17 / 145 | 16 / 20 | 17 / 19 | 1200 / 2847 | 2021 / 3208 | 1404 / 2397 | 17 / 39 | 17 / 18 | 17 / 19 |
| Lightweight Charts | server | 17 / 19 | 17 / 19 | 17 / 18 | 1516 / 1761 | 1580 / 1758 | 879 / 1392 | 17 / 17 | 17 / 18 | 16 / 19 |
| Radzen | hybrid | 66 / 67 | 83 / 216 | 33 / 35 | 25 / 33 | 60 / 81 | 20 / 33 | 17 / 18 | 17 / 19 | 19 / 33 |
| Radzen | server | 110 / 159 | 102 / 294 | 33 / 35 | 17 / 19 | 47 / 74 | 33 / 173 | 27 / 41 | 27 / 67 | 27 / 47 |
| ScottPlot (img) | hybrid | 67 / 83 | 68 / 84 | 66 / 69 | 50 / 68 | 67 / 67 | 67 / 68 | 66 / 69 | 50 / 67 | 67 / 68 |
| ScottPlot (img) | server | 50 / 67 | 50 / 67 | 50 / 52 | 84 / 117 | 66 / 68 | 66 / 69 | 67 / 68 | 117 / 163 | 100 / 102 |

### Bytes crossing the .NET↔browser boundary per operation (in+out) — 100k candles, 4 indicators, 500 visible

| Library | Host | pan | zoom | crosshair | update-last | append | indicator-recompute | drawing-modify |
|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 20 B | 20 B | 15 B | 274 B | 277 B | 1.1 MB | 726 B |
| Lightweight Charts | server | 31 B | 31 B | 27 B | 266 B | 267 B | 800 KB | 439 B |
| Radzen | hybrid | 1.6 MB | 1.9 MB | 7 KB | 247 KB | 1.3 MB | 89 KB | 40 KB |
| Radzen | server | 1.2 MB | 1.4 MB | 6 KB | 185 KB | 991 KB | 67 KB | 29 KB |
| ScottPlot (img) | hybrid | 998 KB | 921 KB | 827 KB | 690 KB | 698 KB | 705 KB | 749 KB |
| ScottPlot (img) | server | 749 KB | 691 KB | 620 KB | 517 KB | 523 KB | 528 KB | 562 KB |

### Managed allocations per operation (.NET process) — 100k candles, 4 indicators, 500 visible

| Library | Host | load (cold) | pan | crosshair | update-last | append | indicator-recompute | drawing-modify |
|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 69.8 MB | 1 KB | 273 B | 6 KB | 6 KB | 7.2 MB | 9 KB |
| Lightweight Charts | server | 12.8 MB | 1 KB | 0 B | 5 KB | 5 KB | 812 KB | 5 KB |
| Radzen | hybrid | 163.1 MB | 22.5 MB | 595 KB | 5.5 MB | 19.8 MB | 4.1 MB | 3.4 MB |
| Radzen | server | 45.3 MB | 8.8 MB | 522 KB | 3.3 MB | 8.1 MB | 3.3 MB | 3.1 MB |
| ScottPlot (img) | hybrid | 6.9 MB | 7.6 MB | 6.0 MB | 5.0 MB | 5.3 MB | 5.1 MB | 5.4 MB |
| ScottPlot (img) | server | 2.6 MB | 1.9 MB | 1.0 MB | 859 KB | 1.2 MB | 846 KB | 895 KB |

### Indicator-count scaling — 100k candles, 500 visible (median ms; load = warm)

| Library | Host | load 1/4/10/25 | pan 1/4/10/25 | update-last 1/4/10/25 | load bytes 1/4/10/25 |
|---|---|---|---|---|---|
| Lightweight Charts | hybrid | 189 / 196 / – / – | 17 / 17 / – / – | 2100 / 80 / – / – | 7.5 MB / 10.7 MB / – / – |
| Lightweight Charts | server | 255 / 537 / 1123 / 2545 | 17 / 17 / 17 / 17 | 48 / 85 / 270 / 576 | 5.6 MB / 8.0 MB / 12.8 MB / 24.8 MB |
| Radzen | hybrid | – / 110 / – / – | – / 66 / – / – | – / 17 / – / – | – / 2.9 MB / – / – |
| Radzen | server | 92 / 104 / 340 / 627 | 41 / 53 / 165 / 164 | 17 / 17 / 29 / 66 | 1.6 MB / 2.2 MB / 3.3 MB / 6.2 MB |
| ScottPlot (img) | hybrid | – / 63 / – / – | – / 50 / – / – | – / 76 / – / – | – / 690 KB / – / – |
| ScottPlot (img) | server | 58 / 62 / 92 / 95 | 50 / 100 / 150 / 117 | 67 / 50 / 83 / 99 | 429 KB / 518 KB / 637 KB / 775 KB |

### Streaming (100k candles, 4 indicators, 500 visible) — every 10th tick appends a candle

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

### Memory (4 indicators, 500 visible) — after load / peak during run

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

### Blazor Server: localhost vs. simulated 80 ms RTT (100k candles, 4 indicators, 500 visible), median / p95 ms

| Library | Network | load-warm | pan | zoom | crosshair | update-last | append | drawing-modify |
|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | localhost | 537 / 537 | 17 / 17 | 17 / 18 | 17 / 17 | 85 / 116 | 89 / 124 | 17 / 17 |
| Lightweight Charts | 80 ms RTT | 1461 / 1461 | 17 / 18 | 17 / 18 | 17 / 18 | 173 / 188 | 182 / 227 | 83 / 97 |
| Radzen | localhost | 104 / 104 | 53 / 67 | 57 / 69 | 33 / 35 | 17 / 30 | 39 / 52 | 17 / 19 |
| Radzen | 80 ms RTT | 501 / 501 | 153 / 217 | 142 / 168 | 117 / 117 | 178 / 210 | 208 / 258 | 172 / 179 |
| ScottPlot (img) | localhost | 62 / 62 | 100 / 134 | 101 / 233 | 50 / 67 | 50 / 51 | 50 / 51 | 98 / 115 |
| ScottPlot (img) | 80 ms RTT | 398 / 398 | 200 / 367 | 167 / 167 | 166 / 217 | 133 / 150 | 182 / 205 | 167 / 200 |

_Paint-wait timeouts (should be 0): hybrid_lwc_n1000000_i4_v2000_m=20, hybrid_lwc_n1000000_i4_v500_m=18, hybrid_lwc_n100000_i1_v500_m=125, hybrid_radzen_n1000000_i4_v2000_m=124, hybrid_scottplot_n1000000_i4_v2000_m=178, hybrid_scottplot_n10000_i4_v2000_m=4_
