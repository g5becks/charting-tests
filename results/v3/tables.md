
#### Full history mirrored to the renderer — 1,000 candles, 4 indicators, 500 visible (Interactive Server, Chrome)

| Library | first chart ms | load MB | symbol switch ms | pan p50/p95 | pan draw ms | zoom p50/p95 | crosshair p50/p95 | crosshair draw ms | theme | indicator visibility | indicator add ms | 10 Hz tick→screen p50/p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50/p95 | JS heap MB | browser/WebView peak RSS MB | .NET process peak RSS MB | state correct |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 155 | 0 | 34 | 17 / 18 | 1 | 17 / 18 | 17 / 19 | 0.4 | 33 / 34 | 34 / 35 | 34 | 13 / 15 | 60 | 60 | 17 / 33 | 19 | 810 | 170 | yes |
| uPlot | 119 | 0 | 16 | 17 / 19 | 0.6 | 17 / 19 | 17 / 19 | 0 | 17 / 18 | 17 / 17 | 17 | 12 / 15 | 60 | 60 | 17 / 19 | 6 | 749 | 173 | yes |
| KLineChart | 137 | 0 | 17 | 17 / 19 | 0.1 | 17 / 19 | 17 / 18 | 0.6 | 18 / 19 | 17 / 19 | 17 | 14 / 17 | 60 | 60 | 17 / 19 | 9 | 841 | 175 | yes |

#### Full history mirrored to the renderer — 10,000 candles, 4 indicators, 500 visible (Interactive Server, Chrome)

| Library | first chart ms | load MB | symbol switch ms | pan p50/p95 | pan draw ms | zoom p50/p95 | crosshair p50/p95 | crosshair draw ms | theme | indicator visibility | indicator add ms | 10 Hz tick→screen p50/p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50/p95 | JS heap MB | browser/WebView peak RSS MB | .NET process peak RSS MB | state correct |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 235 | 1 | 83 | 17 / 19 | 1.1 | 17 / 19 | 17 / 19 | 0.5 | 33 / 33 | 33 / 34 | 64 | 15 / 19 | 60 | 59 | 17 / 33 | 31 | 983 | 178 | yes |
| uPlot | 157 | 1 | 50 | 17 / 18 | 0.7 | 17 / 18 | 17 / 18 | 0.1 | 17 / 18 | 17 / 18 | 16 | 12 / 15 | 60 | 60 | 17 / 18 | 12 | 714 | 171 | yes |
| KLineChart | 191 | 1 | 61 | 17 / 18 | 2 | 17 / 19 | 17 / 19 | 0.4 | 17 / 18 | 17 / 18 | 23 | 10 / 17 | 60 | 60 | 17 / 19 | 28 | 827 | 187 | yes |

#### Full history mirrored to the renderer — 25,000 candles, 4 indicators, 500 visible (Interactive Server, Chrome)

| Library | first chart ms | load MB | symbol switch ms | pan p50/p95 | pan draw ms | zoom p50/p95 | crosshair p50/p95 | crosshair draw ms | theme | indicator visibility | indicator add ms | 10 Hz tick→screen p50/p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50/p95 | JS heap MB | browser/WebView peak RSS MB | .NET process peak RSS MB | state correct |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 283 | 2 | 159 | 17 / 19 | 1.1 | 17 / 18 | 17 / 18 | 1 | 33 / 34 | 33 / 35 | 96 | 28 / 84 | 58 | 44 | 17 / 40 | 334 | 1164 | 199 | yes |
| uPlot | 641 | 2 | 332 | 17 / 18 | 0.7 | 17 / 19 | 17 / 18 | 0.1 | 17 / 17 | 17 / 17 | 33 | 10 / 11 | 60 | 60 | 17 / 18 | 19 | 763 | 196 | yes |
| KLineChart | 232 | 2 | 117 | 17 / 19 | 1.8 | 17 / 18 | 16 / 19 | 0.6 | 17 / 20 | 17 / 17 | 31 | 13 / 17 | 60 | 59 | 17 / 19 | 50 | 974 | 217 | yes |

#### Full history mirrored to the renderer — 100,000 candles, 4 indicators, 500 visible (Interactive Server, Chrome)

| Library | first chart ms | load MB | symbol switch ms | pan p50/p95 | pan draw ms | zoom p50/p95 | crosshair p50/p95 | crosshair draw ms | theme | indicator visibility | indicator add ms | 10 Hz tick→screen p50/p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50/p95 | JS heap MB | browser/WebView peak RSS MB | .NET process peak RSS MB | state correct |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 867 | 9 | 657 | 17 / 19 | 1.3 | 17 / 19 | 17 / 19 | 0.7 | 56 / 81 | 82 / 114 | 408 | 370 / 788 | 8 | 6 | 17 / 3051 | 372 | 1991 | 270 | yes |
| uPlot | 374 | 9 | 284 | 17 / 19 | 0.6 | 17 / 19 | 17 / 19 | 0.1 | 17 / 19 | 17 / 19 | 66 | 5 / 8 | 60 | 60 | 17 / 19 | 56 | 772 | 295 | yes |
| KLineChart | 538 | 9 | 433 | 16 / 20 | 2 | 17 / 18 | 17 / 19 | 0.3 | 17 / 18 | 17 / 18 | 75 | 8 / 48 | 57 | 50 | 17 / 19 | 137 | 1207 | 299 | yes |

#### Windowed: 100,000 candles in .NET, bounded window in the renderer (4 indicators, 500 visible)

| Library | history page p50/p95 ms | data correct after paging | user drawing after eviction+reload | first chart ms | load MB | symbol switch ms | pan p50/p95 | pan draw ms | zoom p50/p95 | crosshair p50/p95 | crosshair draw ms | theme | indicator visibility | indicator add ms | 10 Hz tick→screen p50/p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50/p95 | JS heap MB | browser/WebView peak RSS MB | .NET process peak RSS MB | state correct |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts · window 2,000 | 53 / 54 | yes | kept | 374 | 0 | 111 | 17 / 17 | 1.3 | 17 / 18 | 17 / 19 | 0.5 | 33 / 35 | 33 / 34 | 47 | 13 / 16 | 60 | 60 | 17 / 34 | 42 | 846 | 194 | yes |
| Lightweight Charts · window 5,000 | 50 / 53 | yes | kept | 247 | 0 | 83 | 17 / 18 | 1 | 17 / 18 | 17 / 19 | 0.4 | 33 / 34 | 33 / 35 | 35 | 11 / 15 | 60 | 60 | 17 / 34 | 19 | 931 | 209 | yes |
| Lightweight Charts · window 10,000 | 66 / 73 | yes | kept | 238 | 1 | 101 | 17 / 18 | 1 | 17 / 19 | 17 / 20 | 0.8 | 33 / 35 | 33 / 35 | 49 | 14 / 17 | 60 | 60 | 17 / 34 | 105 | 990 | 216 | yes |
| Lightweight Charts · window 20,000 | 137 / 138 | yes | kept | 310 | 2 | 166 | 17 / 19 | 1 | 17 / 19 | 17 / 18 | 0.4 | 34 / 34 | 33 / 34 | 80 | 21 / 25 | 59 | 55 | 17 / 38 | 118 | 1217 | 248 | yes |
| uPlot · window 2,000 | 33 / 35 | yes | kept | 167 | 0 | 66 | 17 / 18 | 0.6 | 17 / 18 | 17 / 19 | 0.1 | 17 / 18 | 17 / 18 | 32 | 11 / 13 | 60 | 60 | 17 / 19 | 6 | 730 | 196 | yes |
| uPlot · window 5,000 | 33 / 35 | yes | kept | 172 | 0 | 65 | 17 / 18 | 0.6 | 17 / 19 | 17 / 19 | 0.1 | 17 / 19 | 17 / 17 | 32 | 13 / 15 | 60 | 60 | 17 / 19 | 8 | 746 | 193 | yes |
| uPlot · window 10,000 | 33 / 34 | yes | kept | 171 | 1 | 79 | 17 / 18 | 0.6 | 17 / 18 | 17 / 18 | 0.1 | 17 / 17 | 17 / 18 | 33 | 10 / 12 | 60 | 60 | 17 / 19 | 11 | 758 | 192 | yes |
| uPlot · window 20,000 | 33 / 35 | yes | kept | 205 | 2 | 118 | 17 / 19 | 0.6 | 17 / 19 | 17 / 19 | 0.1 | 17 / 18 | 17 / 18 | 35 | 5 / 6 | 60 | 60 | 17 / 18 | 16 | 766 | 226 | yes |
| KLineChart · window 2,000 | 33 / 34 | yes | kept | 196 | 0 | 63 | 17 / 18 | 1.9 | 17 / 18 | 17 / 18 | 0.6 | 17 / 19 | 17 / 18 | 29 | 15 / 17 | 60 | 60 | 17 / 19 | 12 | 817 | 196 | yes |
| KLineChart · window 5,000 | 33 / 34 | yes | kept | 186 | 0 | 71 | 17 / 18 | 2.1 | 17 / 18 | 17 / 19 | 0.5 | 17 / 19 | 17 / 18 | 29 | 11 / 14 | 60 | 60 | 17 / 19 | 22 | 846 | 201 | yes |
| KLineChart · window 10,000 | 35 / 49 | yes | kept | 204 | 1 | 86 | 17 / 19 | 2 | 17 / 19 | 17 / 19 | 0.6 | 17 / 19 | 17 / 18 | 31 | 13 / 18 | 60 | 60 | 17 / 19 | 11 | 905 | 219 | yes |
| KLineChart · window 20,000 | 53 / 62 | yes | kept | 275 | 2 | 130 | 17 / 19 | 1.9 | 17 / 19 | 17 / 19 | 0.5 | 17 / 18 | 17 / 19 | 41 | 10 / 14 | 60 | 60 | 17 / 19 | 49 | 930 | 227 | yes |

#### Indicator count — 25,000 candles, full history, 500 visible

| Library | first chart ms | load MB | symbol switch ms | pan p50/p95 | pan draw ms | zoom p50/p95 | crosshair p50/p95 | crosshair draw ms | theme | indicator visibility | indicator add ms | 10 Hz tick→screen p50/p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50/p95 | JS heap MB | browser/WebView peak RSS MB | .NET process peak RSS MB | state correct |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts · 1 ind | 204 | 1 | 67 | 17 / 19 | 0.8 | 17 / 18 | 17 / 18 | 0.4 | 33 / 35 | 33 / 35 | 54 | 14 / 17 | 60 | 60 | 17 / 33 | 37 | 954 | 191 | yes |
| Lightweight Charts · 4 ind | 283 | 2 | 159 | 17 / 19 | 1.1 | 17 / 18 | 17 / 18 | 1 | 33 / 34 | 33 / 35 | 96 | 28 / 84 | 58 | 44 | 17 / 40 | 334 | 1164 | 199 | yes |
| Lightweight Charts · 10 ind | 387 | 4 | 297 | 17 / 19 | 1.4 | 17 / 18 | 17 / 18 | 0.9 | 33 / 35 | 41 / 44 | 172 | 53 / 100 | 48 | 22 | 17 / 62 | 261 | 1325 | 199 | yes |
| Lightweight Charts · 25 ind | 625 | 7 | 613 | 17 / 19 | 2.1 | 17 / 18 | 17 / 20 | 2 | 33 / 34 | 84 / 117 | 423 | 258 / 493 | 12 | 11 | 18 / 1388 | 495 | 1830 | 280 | yes |
| uPlot · 1 ind | 168 | 1 | 50 | 17 / 19 | 0.3 | 16 / 19 | 17 / 18 | 0 | 18 / 18 | 17 / 19 | 33 | 12 / 15 | 60 | 60 | 17 / 18 | 11 | 765 | 203 | yes |
| uPlot · 4 ind | 641 | 2 | 332 | 17 / 18 | 0.7 | 17 / 19 | 17 / 18 | 0.1 | 17 / 17 | 17 / 17 | 33 | 10 / 11 | 60 | 60 | 17 / 18 | 19 | 763 | 196 | yes |
| uPlot · 10 ind | 238 | 4 | 133 | 17 / 18 | 0.9 | 17 / 19 | 17 / 19 | 0 | 16 / 17 | 17 / 19 | 32 | 8 / 10 | 60 | 60 | 17 / 18 | 25 | 815 | 221 | yes |
| uPlot · 25 ind | 476 | 7 | 333 | 17 / 18 | 1.2 | 17 / 19 | 17 / 18 | 0.1 | 16 / 18 | 17 / 19 | 31 | 7 / 9 | 60 | 60 | 17 / 18 | 58 | 830 | 295 | yes |
| KLineChart · 1 ind | 277 | 1 | 97 | 17 / 18 | 1.5 | 17 / 18 | 17 / 18 | 0.4 | 17 / 19 | 17 / 18 | 31 | 7 / 11 | 60 | 59 | 17 / 18 | 14 | 890 | 206 | yes |
| KLineChart · 4 ind | 232 | 2 | 117 | 17 / 19 | 1.8 | 17 / 18 | 16 / 19 | 0.6 | 17 / 20 | 17 / 17 | 31 | 13 / 17 | 60 | 59 | 17 / 19 | 50 | 974 | 217 | yes |
| KLineChart · 10 ind | 289 | 4 | 166 | 17 / 18 | 2.7 | 17 / 18 | 17 / 18 | 0.6 | 17 / 19 | 17 / 18 | 29 | 10 / 15 | 60 | 59 | 17 / 18 | 27 | 984 | 250 | yes |
| KLineChart · 25 ind | 429 | 7 | 310 | 17 / 18 | 4 | 17 / 18 | 17 / 19 | 0.9 | 17 / 21 | 17 / 18 | 45 | 9 / 22 | 60 | 59 | 17 / 18 | 53 | 1111 | 273 | yes |

#### Visible range — 25,000 candles, 4 indicators

| Library | first chart ms | load MB | symbol switch ms | pan p50/p95 | pan draw ms | zoom p50/p95 | crosshair p50/p95 | crosshair draw ms | theme | indicator visibility | indicator add ms | 10 Hz tick→screen p50/p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50/p95 | JS heap MB | browser/WebView peak RSS MB | .NET process peak RSS MB | state correct |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts · 200 visible | 303 | 2 | 162 | 17 / 19 | 0.8 | 17 / 18 | 17 / 18 | 0.4 | 33 / 35 | 33 / 34 | 96 | 31 / 42 | 59 | 49 | 17 / 47 | 213 | 1239 | 209 | yes |
| Lightweight Charts · 500 visible | 283 | 2 | 159 | 17 / 19 | 1.1 | 17 / 18 | 17 / 18 | 1 | 33 / 34 | 33 / 35 | 96 | 28 / 84 | 58 | 44 | 17 / 40 | 334 | 1164 | 199 | yes |
| Lightweight Charts · 2000 visible | 305 | 2 | 163 | 17 / 18 | 1.9 | 17 / 18 | 17 / 19 | 0.5 | 34 / 34 | 33 / 35 | 109 | 30 / 32 | 59 | 39 | 17 / 38 | 154 | 1232 | 219 | yes |
| Lightweight Charts · 10000 visible | 414 | 2 | 199 | 17 / 18 | 2.2 | 17 / 18 | 17 / 19 | 0.6 | 33 / 34 | 34 / 38 | 140 | 33 / 49 | 58 | 36 | 17 / 47 | 211 | 1177 | 197 | yes |
| uPlot · 200 visible | 261 | 2 | 116 | 17 / 18 | 0.5 | 17 / 18 | 17 / 18 | 0.1 | 16 / 19 | 17 / 18 | 18 | 4 / 7 | 60 | 60 | 17 / 18 | 18 | 780 | 225 | yes |
| uPlot · 500 visible | 641 | 2 | 332 | 17 / 18 | 0.7 | 17 / 19 | 17 / 18 | 0.1 | 17 / 17 | 17 / 17 | 33 | 10 / 11 | 60 | 60 | 17 / 18 | 19 | 763 | 196 | yes |
| uPlot · 2000 visible | 180 | 2 | 80 | 17 / 19 | 1.3 | 17 / 19 | 17 / 19 | 0.1 | 17 / 18 | 17 / 19 | 35 | 9 / 11 | 60 | 60 | 17 / 19 | 15 | 867 | 224 | yes |
| uPlot · 10000 visible | 194 | 2 | 83 | 17 / 19 | 3.2 | 17 / 18 | 17 / 19 | 0.1 | 17 / 19 | 17 / 18 | 33 | 6 / 9 | 60 | 60 | 17 / 18 | 18 | 928 | 205 | yes |
| KLineChart · 200 visible | 280 | 2 | 158 | 17 / 18 | 1.2 | 17 / 19 | 17 / 18 | 0.4 | 16 / 19 | 17 / 18 | 32 | 9 / 13 | 60 | 59 | 17 / 18 | 45 | 923 | 218 | yes |
| KLineChart · 500 visible | 232 | 2 | 117 | 17 / 19 | 1.8 | 17 / 18 | 16 / 19 | 0.6 | 17 / 20 | 17 / 17 | 31 | 13 / 17 | 60 | 59 | 17 / 19 | 50 | 974 | 217 | yes |
| KLineChart · 2000 visible | 252 | 2 | 130 | 17 / 18 | 3.4 | 17 / 20 | 17 / 19 | 0.7 | 17 / 20 | 17 / 18 | 30 | 10 / 16 | 60 | 59 | 17 / 18 | 60 | 974 | 215 | yes |
| KLineChart · 10000 visible | 238 | 2 | 122 | 17 / 19 | 3.5 | 17 / 20 | 17 / 18 | 0.6 | 17 / 20 | 17 / 18 | 30 | 11 / 14 | 60 | 59 | 17 / 18 | 54 | 934 | 217 | yes |

#### Stress — 250,000 candles fully mirrored, 10 indicators

| Library | first chart ms | load MB | symbol switch ms | pan p50/p95 | pan draw ms | zoom p50/p95 | crosshair p50/p95 | crosshair draw ms | theme | indicator visibility | indicator add ms | 10 Hz tick→screen p50/p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50/p95 | JS heap MB | browser/WebView peak RSS MB | .NET process peak RSS MB | state correct |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 3209 | 38 | 3134 | 17 / 19 | 1.7 | 17 / 18 | 17 / 20 | 1.1 | 184 / 229 | 468 / 739 | 2318 | 2320 / 3981 | 3 | 1 | – | – | 3633 | 416 | ERROR |
| uPlot | 1295 | 38 | 1296 | 17 / 19 | 0.8 | 17 / 21 | 17 / 18 | 0.1 | 17 / 17 | 17 / 18 | 134 | 7 / 9 | 60 | 60 | 17 / 19 | 176 | 987 | 694 | yes |
| KLineChart | 1680 | 38 | 1582 | 17 / 19 | 2.8 | 17 / 21 | 17 / 19 | 0.5 | 17 / 21 | 17 / 18 | 233 | 14 / 268 | 53 | 30 | 17 / 19 | 333 | 1975 | 599 | yes |

#### Multiple charts — 25,000 candles each, 5,000-bar window, 4 indicators, all streaming

| Library | charts | all charts painted ms | pan (chart 1) p50/p95 | 10 Hz fps per chart | 10 Hz tick→screen per chart | 30 Hz fps per chart | pan while all stream | JS heap MB | browser peak RSS MB | correct |
|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 2 | 226 | 17 / 19 | 60,– | 20 / 23; 20 / 23 | 60,– | 17 / 34 | 85 | 997 | yes |
| Lightweight Charts | 4 | 290 | 17 / 18 | 59,–,–,– | 39 / 55; 39 / 55; 39 / 55; 39 / 55 | 58,–,–,– | 17 / 40 | 89 | 1174 | yes |
| uPlot | 2 | 150 | 17 / 18 | 60,– | 10 / 12; 10 / 12 | 60,– | 17 / 18 | 9 | 775 | yes |
| uPlot | 4 | 188 | 17 / 18 | 60,–,–,– | 8 / 10; 8 / 10; 8 / 10; 8 / 10 | 60,–,–,– | 17 / 18 | 11 | 825 | yes |
| KLineChart | 2 | 189 | 17 / 18 | 60,– | 18 / 29; 18 / 29 | 60,– | 17 / 19 | 27 | 912 | yes |
| KLineChart | 4 | 252 | 17 / 18 | 60,–,–,– | 19 / 27; 19 / 27; 19 / 27; 19 / 27 | 60,–,–,– | 17 / 22 | 40 | 931 | yes |

#### Hosts — same workload in each host

| Library | first chart ms | load MB | symbol switch ms | pan p50/p95 | pan draw ms | zoom p50/p95 | crosshair p50/p95 | crosshair draw ms | theme | indicator visibility | indicator add ms | 10 Hz tick→screen p50/p95 | 10 Hz fps | 30 Hz fps | pan while streaming p50/p95 | JS heap MB | browser/WebView peak RSS MB | .NET process peak RSS MB | state correct |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts · Server+Chrome · n25000 full | 283 | 2 | 159 | 17 / 19 | 1.1 | 17 / 18 | 17 / 18 | 1 | 33 / 34 | 33 / 35 | 96 | 28 / 84 | 58 | 44 | 17 / 40 | 334 | 1164 | 199 | yes |
| Lightweight Charts · Server+WebKit · n25000 full | 342 | 2 | 200 | 17 / 19 | 2 | 17 / 19 | 17 / 18 | 0 | 34 / 35 | 33 / 36 | 132 | 26 / 35 | 59 | 61 | 17 / 39 | – | 161 | 208 | yes |
| Lightweight Charts · Photino (WKWebView) · n25000 full | 239 | 2 | 150 | 17 / 19 | 2 | 17 / 19 | 17 / 19 | 0 | 33 / 35 | 33 / 35 | 123 | 23 / 33 | 59 | 54 | 17 / 96 | – | 2072 | 251 | yes |
| Lightweight Charts · MAUI Hybrid (WKWebView) · n25000 full | 203 | 2 | 167 | 17 / 18 | 2 | 17 / 25 | 17 / 17 | 0 | 34 / 37 | 33 / 38 | 145 | 33 / 91 | 58 | 54 | 17 / 43 | – | 708 | 272 | yes |
| uPlot · Server+Chrome · n25000 full | 641 | 2 | 332 | 17 / 18 | 0.7 | 17 / 19 | 17 / 18 | 0.1 | 17 / 17 | 17 / 17 | 33 | 10 / 11 | 60 | 60 | 17 / 18 | 19 | 763 | 196 | yes |
| uPlot · Server+WebKit · n25000 full | 181 | 2 | 68 | 17 / 18 | 1 | 17 / 18 | 17 / 19 | 0 | 17 / 17 | 17 / 18 | 33 | 6 / 7 | 60 | 60 | 17 / 18 | – | 163 | 209 | yes |
| uPlot · Photino (WKWebView) · n25000 full | 124 | 2 | 50 | 17 / 18 | 1 | 17 / 18 | 17 / 19 | 0 | 17 / 18 | 17 / 18 | 17 | 9 / 10 | 59 | 60 | 17 / 19 | – | 276 | 258 | yes |
| uPlot · MAUI Hybrid (WKWebView) · n25000 full | 70 | 2 | 33 | 17 / 17 | 2 | 17 / 18 | 17 / 17 | 0 | 17 / 17 | 17 / 18 | 18 | 5 / 6 | 60 | 60 | 17 / 17 | – | 258 | 316 | yes |
| KLineChart · Server+Chrome · n25000 full | 232 | 2 | 117 | 17 / 19 | 1.8 | 17 / 18 | 16 / 19 | 0.6 | 17 / 20 | 17 / 17 | 31 | 13 / 17 | 60 | 59 | 17 / 19 | 50 | 974 | 217 | yes |
| KLineChart · Server+WebKit · n25000 full | 269 | 2 | 110 | 17 / 19 | 2 | 17 / 18 | 17 / 18 | 0 | 17 / 17 | 17 / 18 | 35 | 8 / 13 | 60 | 59 | 17 / 19 | – | 174 | 211 | yes |
| KLineChart · Photino (WKWebView) · n25000 full | 183 | 2 | 67 | 17 / 18 | 2 | 17 / 19 | 17 / 18 | 0 | 18 / 22 | 17 / 18 | 17 | 10 / 16 | 60 | 60 | 17 / 19 | – | 583 | 290 | yes |
| KLineChart · MAUI Hybrid (WKWebView) · n25000 full | 166 | 2 | 66 | 17 / 18 | 3 | 17 / 17 | 17 / 17 | 0 | 17 / 18 | 17 / 18 | 21 | 9 / 53 | 59 | 59 | 17 / 19 | – | 357 | 365 | yes |
| Lightweight Charts · Server+Chrome · n100000 window 5000 | 247 | 0 | 83 | 17 / 18 | 1 | 17 / 18 | 17 / 19 | 0.4 | 33 / 34 | 33 / 35 | 35 | 11 / 15 | 60 | 60 | 17 / 34 | 19 | 931 | 209 | yes |
| Lightweight Charts · Photino (WKWebView) · n100000 window 5000 | 151 | 0 | 74 | 16 / 19 | 1 | 17 / 19 | 17 / 19 | 0 | 34 / 35 | 34 / 35 | 35 | 15 / 17 | 60 | 60 | 17 / 34 | – | 500 | 235 | yes |
| Lightweight Charts · MAUI Hybrid (WKWebView) · n100000 window 5000 | 141 | 0 | 68 | 17 / 17 | 2 | 17 / 19 | 17 / 18 | 0 | 33 / 35 | 33 / 35 | 45 | 15 / 29 | 60 | 60 | 17 / 33 | – | 355 | 239 | yes |
| uPlot · Server+Chrome · n100000 window 5000 | 172 | 0 | 65 | 17 / 18 | 0.6 | 17 / 19 | 17 / 19 | 0.1 | 17 / 19 | 17 / 17 | 32 | 13 / 15 | 60 | 60 | 17 / 19 | 8 | 746 | 193 | yes |
| uPlot · Photino (WKWebView) · n100000 window 5000 | 146 | 0 | 67 | 17 / 18 | 1 | 16 / 18 | 17 / 19 | 0 | 17 / 17 | 17 / 18 | 16 | 5 / 7 | 60 | 60 | 17 / 18 | – | 317 | 248 | yes |
| uPlot · MAUI Hybrid (WKWebView) · n100000 window 5000 | 64 | 0 | 28 | 17 / 17 | 2 | 17 / 19 | 17 / 17 | 0 | 17 / 17 | 17 / 18 | 17 | 5 / 7 | 60 | 60 | 17 / 17 | – | 269 | 267 | yes |
| KLineChart · Server+Chrome · n100000 window 5000 | 186 | 0 | 71 | 17 / 18 | 2.1 | 17 / 18 | 17 / 19 | 0.5 | 17 / 19 | 17 / 18 | 29 | 11 / 14 | 60 | 60 | 17 / 19 | 22 | 846 | 201 | yes |
| KLineChart · Photino (WKWebView) · n100000 window 5000 | 145 | 0 | 68 | 17 / 20 | 3 | 17 / 19 | 17 / 19 | 0 | 17 / 20 | 17 / 18 | 30 | 12 / 15 | 60 | 60 | 17 / 18 | – | 428 | 250 | yes |
| KLineChart · MAUI Hybrid (WKWebView) · n100000 window 5000 | 126 | 0 | 50 | 17 / 20 | 3 | 17 / 24 | 17 / 17 | 0 | 17 / 20 | 17 / 20 | 17 | 12 / 21 | 60 | 60 | 17 / 18 | – | 304 | 237 | yes |

WebKit (Photino, MAUI, Playwright WebKit) has no JS heap API; use the WebView peak RSS. WebKit timers are 1 ms granular.

#### Interactive Server through a latency proxy (round-trip time = 2 × one-way delay)

| Library | RTT ms | pan p50/p95 (local) | crosshair p50/p95 (local) | tick→screen p50/p95 | server→browser transport p50/p95 | chart→server ack ms | symbol switch ms | indicator add ms | history page p50/p95 | first chart ms (after page load) | correct |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | 0 | 17 / 17 | 17 / 20 | 12 / 22 | 1 / 2 | 16 | 50 | 24 | 48 / 50 | 161 | yes |
| Lightweight Charts | 25 | 17 / 19 | 17 / 19 | 26 / 37 | 15 / 16 | 29 | 94 | 77 | 68 / 73 | 408 | yes |
| Lightweight Charts | 50 | 17 / 19 | 17 / 20 | 46 / 51 | 27 / 29 | 56 | 152 | 126 | 99 / 105 | 695 | yes |
| Lightweight Charts | 100 | 17 / 18 | 17 / 19 | 66 / 74 | 53 / 53 | 106 | 248 | 225 | 152 / 152 | 1267 | yes |
| Lightweight Charts | 200 | 17 / 18 | 17 / 19 | 119 / 127 | 102 / 103 | 207 | 455 | 428 | 250 / 273 | 2371 | yes |
| uPlot | 0 | 17 / 19 | 17 / 18 | 6 / 9 | 1 / 2 | 16 | 33 | 15 | 33 / 34 | 127 | yes |
| uPlot | 25 | 17 / 18 | 17 / 19 | 24 / 26 | 15 / 16 | 30 | 86 | 60 | 52 / 62 | 487 | yes |
| uPlot | 50 | 17 / 18 | 17 / 19 | 39 / 41 | 28 / 29 | 56 | 136 | 112 | 82 / 85 | 837 | yes |
| uPlot | 100 | 17 / 18 | 17 / 18 | 62 / 64 | 53 / 53 | 106 | 238 | 217 | 132 / 134 | 1506 | yes |
| uPlot | 200 | 17 / 19 | 17 / 18 | 113 / 115 | 103 / 104 | 206 | 437 | 418 | 233 / 233 | 2376 | yes |
| KLineChart | 0 | 17 / 19 | 17 / 20 | 7 / 24 | 1 / 1 | 16 | 38 | 14 | 32 / 34 | 158 | yes |
| KLineChart | 25 | 17 / 18 | 17 / 18 | 21 / 35 | 15 / 16 | 30 | 102 | 72 | 57 / 66 | 422 | yes |
| KLineChart | 50 | 17 / 18 | 17 / 18 | 44 / 49 | 28 / 29 | 55 | 144 | 113 | 83 / 83 | 673 | yes |
| KLineChart | 100 | 17 / 18 | 17 / 19 | 69 / 73 | 53 / 54 | 106 | 255 | 215 | 133 / 133 | 1204 | yes |
| KLineChart | 200 | 17 / 19 | 17 / 19 | 117 / 121 | 103 / 104 | 206 | 451 | 418 | 239 / 246 | 2612 | yes |
| Lightweight Charts | rtt100_4mbit | 17 / 18 | 17 / 18 | 63 / 76 | 53 / 53 | 106 | 1075 | 303 | 483 / 497 | 2134 | yes |
| uPlot | rtt100_4mbit | 17 / 18 | 17 / 18 | 68 / 70 | 53 / 54 | 106 | 1058 | 600 | 469 / 469 | 2177 | yes |
| uPlot | rtt100_1mbit | 17 / 19 | 17 / 18 | 64 / 66 | 53 / 54 | 107 | 3550 | – | – | 4995 | yes |
| KLineChart | rtt100_4mbit | 17 / 18 | 17 / 18 | 68 / 72 | 53 / 53 | 106 | 1067 | 288 | 491 / 493 | 2162 | yes |

#### Data transfer strategies (12 columns per bar: time, OHLCV, 6 indicator outputs)

| Host | bars | encoding | .NET encode ms | JS decode ms | end-to-end ms | payload | bytes on the wire | .NET alloc per transfer |
|---|---|---|---|---|---|---|---|---|
| MAUI Hybrid | 2,000 | binary | 0 | 0 | 1.4 | 188 KB | – | 2468 KB |
| MAUI Hybrid | 2,000 | jsonColumns | 1.8 | 1 | 4.6 | 410 KB | – | 8842 KB |
| MAUI Hybrid | 2,000 | jsonObjects | 2.5 | 0 | 8.5 | 0.5 MB | – | 18132 KB |
| MAUI Hybrid | 2,000 | arrays | 0 | 1 | 6.1 | 188 KB | – | 4604 KB |
| MAUI Hybrid | 5,000 | binary | 0 | 0 | 2.8 | 469 KB | – | 5869 KB |
| MAUI Hybrid | 5,000 | jsonColumns | 4.6 | 2 | 11 | 1 MB | – | 15525 KB |
| MAUI Hybrid | 5,000 | jsonObjects | 6 | 2 | 21.2 | 1.4 MB | – | 40906 KB |
| MAUI Hybrid | 5,000 | arrays | 0.1 | 0 | 15.7 | 469 KB | – | 11252 KB |
| MAUI Hybrid | 10,000 | binary | 0.1 | 0 | 5.4 | 0.9 MB | – | 11260 KB |
| MAUI Hybrid | 10,000 | jsonColumns | 9.4 | 3 | 21.6 | 2 MB | – | 31122 KB |
| MAUI Hybrid | 10,000 | jsonObjects | 12.6 | 3 | 45.1 | 2.7 MB | – | 81873 KB |
| MAUI Hybrid | 10,000 | arrays | 0.2 | 0 | 30 | 0.9 MB | – | 22518 KB |
| MAUI Hybrid | 20,000 | binary | 0.1 | 0 | 10.7 | 1.8 MB | – | 22459 KB |
| MAUI Hybrid | 20,000 | jsonColumns | 18.7 | 5 | 43.8 | 4 MB | – | 62439 KB |
| MAUI Hybrid | 20,000 | jsonObjects | 23.5 | 6 | 86.2 | 5.5 MB | – | 163987 KB |
| MAUI Hybrid | 20,000 | arrays | 0.2 | 1 | 60.5 | 1.8 MB | – | 45151 KB |
| MAUI Hybrid | 100,000 | binary | 0.6 | 0 | 54.8 | 9.2 MB | – | 112133 KB |
| MAUI Hybrid | 100,000 | jsonColumns | 97.4 | 29 | 226.6 | 20.2 MB | – | 417134 KB |
| MAUI Hybrid | 100,000 | jsonObjects | 124.8 | 32 | 443.2 | 27.5 MB | – | 763808 KB |
| Photino | 2,000 | binary | 0 | 0 | 1.2 | 188 KB | 0.2 MB | 1194 KB |
| Photino | 2,000 | jsonColumns | 2.4 | 0 | 6.5 | 410 KB | 0.4 MB | 7201 KB |
| Photino | 2,000 | jsonObjects | 2.9 | 1 | 10.8 | 0.5 MB | 0.8 MB | 13987 KB |
| Photino | 2,000 | arrays | 0.1 | 0 | 5.8 | 188 KB | 0.4 MB | 2961 KB |
| Photino | 5,000 | binary | 0 | 0 | 2.3 | 469 KB | 0.6 MB | 3180 KB |
| Photino | 5,000 | jsonColumns | 5.5 | 1 | 14 | 1 MB | 1 MB | 11402 KB |
| Photino | 5,000 | jsonObjects | 8.1 | 1 | 28.5 | 1.4 MB | 2.1 MB | 31548 KB |
| Photino | 5,000 | arrays | 0.1 | 1 | 14.8 | 469 KB | 1 MB | 7124 KB |
| Photino | 10,000 | binary | 0.1 | 0 | 5.1 | 0.9 MB | 1.2 MB | 5944 KB |
| Photino | 10,000 | jsonColumns | 11 | 2 | 26.6 | 2 MB | 2 MB | 22868 KB |
| Photino | 10,000 | jsonObjects | 16.7 | 3 | 66.2 | 2.7 MB | 4.1 MB | 63147 KB |
| Photino | 10,000 | arrays | 0.2 | 0 | 29.4 | 0.9 MB | 2 MB | 14261 KB |
| Photino | 20,000 | binary | 0.2 | 0 | 10.5 | 1.8 MB | 2.4 MB | 11881 KB |
| Photino | 20,000 | jsonColumns | 74.3 | 4 | 117.5 | 4 MB | 4 MB | 45879 KB |
| Photino | 20,000 | jsonObjects | 17.4 | 6 | 93.6 | 5.5 MB | 8.2 MB | 126492 KB |
| Photino | 20,000 | arrays | 0.2 | 1 | 41.9 | 1.8 MB | 4 MB | 28591 KB |
| Photino | 100,000 | binary | 0.3 | 0 | 46.4 | 9.2 MB | 12.2 MB | 59383 KB |
| Photino | 100,000 | jsonColumns | 78 | 24 | 272.4 | 20.2 MB | 20.2 MB | 334303 KB |
| Photino | 100,000 | jsonObjects | 96.2 | 30 | 387.6 | 27.5 MB | 41.2 MB | 576306 KB |
| Blazor Server | 2,000 | binary | 0.1 | 0 | 5.5 | 188 KB | 0.2 MB | -5926 KB |
| Blazor Server | 2,000 | jsonColumns | 2.5 | 1 | 10.8 | 410 KB | 0.4 MB | 301 KB |
| Blazor Server | 2,000 | jsonObjects | 3.5 | 0.6 | 16.8 | 0.5 MB | 0.8 MB | 16243 KB |
| Blazor Server | 2,000 | arrays | 0.1 | 0.7 | 12 | 188 KB | 0.4 MB | -5852 KB |
| Blazor Server | 5,000 | binary | 0.1 | 0 | 9.9 | 469 KB | 0.5 MB | -32676 KB |
| Blazor Server | 5,000 | jsonColumns | 5.5 | 2.5 | 25.5 | 1 MB | 1 MB | -15466 KB |
| Blazor Server | 5,000 | jsonObjects | 8.3 | 1.5 | 42.3 | 1.4 MB | 1.9 MB | -18911 KB |
| Blazor Server | 5,000 | arrays | 0.1 | 1.6 | 31.3 | 469 KB | 1 MB | 17042 KB |
| Blazor Server | 10,000 | binary | 0.1 | 0.1 | 21.9 | 0.9 MB | 0.9 MB | -251 KB |
| Blazor Server | 10,000 | jsonColumns | 11.2 | 5.2 | 56.9 | 2 MB | 2 MB | -11924 KB |
| Blazor Server | 10,000 | jsonObjects | 16.5 | 3.1 | 90.7 | 2.7 MB | 3.9 MB | -2604 KB |
| Blazor Server | 10,000 | arrays | 0.1 | 3.2 | 92 | 0.9 MB | 2 MB | -3288 KB |
| Blazor Server | 20,000 | binary | 0.1 | 0.2 | 39.7 | 1.8 MB | 1.8 MB | 55969 KB |
| Blazor Server | 20,000 | jsonColumns | 14.7 | 10.4 | 95.5 | 4 MB | 4 MB | -94603 KB |
| Blazor Server | 20,000 | jsonObjects | 19 | 6.3 | 163.3 | 5.5 MB | 7.8 MB | -147203 KB |
| Blazor Server | 20,000 | arrays | 0.2 | 6.2 | 122.1 | 1.8 MB | 4 MB | -59741 KB |
| Blazor Server | 100,000 | binary | 0.7 | 0.8 | 202.6 | 9.2 MB | 9.2 MB | -124173 KB |
| Blazor Server | 100,000 | jsonColumns | 82.9 | 60 | 502.1 | 20.2 MB | 20.2 MB | 95697 KB |
| Blazor Server | 100,000 | jsonObjects | 89.6 | 33 | 772.3 | 27.5 MB | 38.9 MB | -302716 KB |

#### Soak (symbol/timeframe changes, indicator add/remove, history paging, drawings, chart dispose/recreate, 5 Hz stream)

| Run | cycles | duration | JS heap MB (cycle 2 → end) | .NET managed MB | .NET process WS MB | renderer RSS MB | state correct |
|---|---|---|---|---|---|---|---|
| soak_photino_kline | 260 | 6 min | – → – | 13 → 14 | 214 → 233 | – → – | yes |
| soak_web_kline | 335 | 8 min | 36 → 25 | 22 → 22 | 191 → 244 | 469 → 497 | yes |
| soak_web_lwc | 227 | 8 min | 56 → 70 | 22 → 59 | 191 → 224 | 660 → 535 | yes |
| soak_web_uplot | 343 | 8 min | 5 → 7 | 22 → 38 | 191 → 240 | 352 → 369 | yes |

#### Photino vs MAUI Blazor Hybrid (same RCL, same workload; WKWebView in both)

| Library | host | config | process launch → first chart ms | page start → first chart ms | app process peak RSS MB | WebContent peak RSS MB | WebKit GPU peak RSS MB | total peak RSS MB | app CPU s (run) | WebKit CPU s (run) | pan p50/p95 | 10 Hz tick→screen p50/p95 | .NET→JS transport p50/p95 | 30 Hz fps | IPC bytes .NET→JS (run) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Lightweight Charts | Photino | n25000 full | 1427 | 239 | 251 | 2028 | 39 | 2292 | 2.5 | 31.9 | 17 / 19 | 23 / 33 | -1 / -1 | 54 | 39.6 MB |
| Lightweight Charts | Photino | n100000 window 5000 | 513 | 151 | 235 | 449 | 42 | 735 | 2.5 | 14.9 | 16 / 19 | 15 / 17 | 0 / 0 | 60 | 11.3 MB |
| Lightweight Charts | MAUI Hybrid | n25000 full | 2412 | 203 | 272 | 618 | 62 | 948 | 2.4 | 35.7 | 17 / 18 | 33 / 91 | 0 / 0 | 54 | – |
| Lightweight Charts | MAUI Hybrid | n100000 window 5000 | 669 | 141 | 239 | 261 | 61 | 594 | 2.6 | 22.6 | 17 / 17 | 15 / 29 | 0 / 0 | 60 | – |
| uPlot | Photino | n25000 full | 531 | 124 | 258 | 229 | 38 | 534 | 2.5 | 5.2 | 17 / 18 | 9 / 10 | -1 / 0 | 60 | 39.6 MB |
| uPlot | Photino | n100000 window 5000 | 541 | 146 | 248 | 270 | 38 | 564 | 3.1 | 6.7 | 17 / 18 | 5 / 7 | -1 / 0 | 60 | 12.2 MB |
| uPlot | MAUI Hybrid | n25000 full | 568 | 70 | 316 | 167 | 57 | 574 | 3.2 | 10.8 | 17 / 17 | 5 / 6 | 0 / 1 | 60 | – |
| uPlot | MAUI Hybrid | n100000 window 5000 | 567 | 64 | 267 | 179 | 56 | 536 | 3.8 | 12.5 | 17 / 17 | 5 / 7 | 0 / 0 | 60 | – |
| KLineChart | Photino | n25000 full | 534 | 183 | 290 | 531 | 43 | 849 | 2.8 | 11.8 | 17 / 18 | 10 / 16 | -1 / 0 | 60 | 48.8 MB |
| KLineChart | Photino | n100000 window 5000 | 495 | 145 | 250 | 377 | 43 | 678 | 2.9 | 11.3 | 17 / 20 | 12 / 15 | -1 / 0 | 60 | 11.2 MB |
| KLineChart | MAUI Hybrid | n25000 full | 668 | 166 | 365 | 258 | 65 | 722 | 3 | 18.8 | 17 / 18 | 9 / 53 | 0 / 0 | 59 | – |
| KLineChart | MAUI Hybrid | n100000 window 5000 | 646 | 126 | 237 | 204 | 66 | 541 | 2.7 | 17.5 | 17 / 20 | 12 / 21 | 0 / 0 | 60 | – |
