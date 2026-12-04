// TradingView Lightweight Charts v5 adapter. All rendering + interaction is client-side;
// .NET pushes columnar Float64 data (binary) once, then small incremental updates.
import { createChart, CandlestickSeries, HistogramSeries, LineSeries, CrosshairMode } from './lib/lightweight-charts.standalone.production.mjs';
import { afterPaint } from './bench.js';

const UP = '#089981', DOWN = '#f23645', UPV = 'rgba(8,153,129,0.45)', DOWNV = 'rgba(242,54,69,0.45)';

// ---- Programmable drawing primitive (ISeriesPrimitive plugin API) ----
class DrawingPrimitive {
  constructor(d) { this.d = d; this._view = new DrawingView(this); }
  attached({ chart, series, requestUpdate }) { this.chart = chart; this.series = series; this.requestUpdate = requestUpdate; }
  detached() { this.chart = this.series = this.requestUpdate = null; }
  set(d) { this.d = d; this.requestUpdate && this.requestUpdate(); }
  updateAllViews() { this._view.update(); }
  paneViews() { return [this._view]; }
}
class DrawingView {
  constructor(src) { this.src = src; this.p = null; }
  update() {
    const { chart, series, d } = this.src;
    if (!chart) { this.p = null; return; }
    const ts = chart.timeScale();
    this.p = { x1: ts.timeToCoordinate(d.t1), x2: ts.timeToCoordinate(d.t2), y1: series.priceToCoordinate(d.v1), y2: series.priceToCoordinate(d.v2) };
  }
  renderer() { const p = this.p, d = this.src.d; return { draw(target) { drawDrawing(target, p, d); } }; }
}
function drawDrawing(target, p, d) {
  if (!p || p.x1 == null || p.x2 == null || p.y1 == null || p.y2 == null) return;
  target.useBitmapCoordinateSpace(({ context: ctx, horizontalPixelRatio: hr, verticalPixelRatio: vr }) => {
    ctx.strokeStyle = d.color; ctx.fillStyle = d.color;
    if (d.kind === 0) {
      ctx.lineWidth = 2 * hr; ctx.beginPath(); ctx.moveTo(p.x1 * hr, p.y1 * vr); ctx.lineTo(p.x2 * hr, p.y2 * vr); ctx.stroke();
    } else {
      ctx.font = (12 * vr) + 'px sans-serif'; ctx.fillText(d.text, (p.x2 + 4) * hr, (p.y2 + 16) * vr);
    }
  });
}

class LwcHandle {
  constructor(el) {
    this.el = el;
    this.chart = createChart(el, {
      autoSize: true,
      layout: { background: { color: '#ffffff' }, textColor: '#333', attributionLogo: true },
      crosshair: { mode: CrosshairMode.Normal },
      timeScale: { timeVisible: true, secondsVisible: false },
    });
    this.candles = this.chart.addSeries(CandlestickSeries, { upColor: UP, downColor: DOWN, borderVisible: false, wickUpColor: UP, wickDownColor: DOWN }, 0);
    this.volume = this.chart.addSeries(HistogramSeries, { priceScaleId: 'vol', priceFormat: { type: 'volume' }, lastValueVisible: false, priceLineVisible: false }, 0);
    this.volume.priceScale().applyOptions({ scaleMargins: { top: 0.8, bottom: 0 } });
    this.lines = []; this.meta = null; this.prims = new Map();
    this.times = new Float64Array(16); this.n = 0;
  }

  beginLoad(meta) { // meta: { n, series: [{name,color,pane}] }
    this.meta = meta;
    this.blob = new Float64Array(meta.n * (6 + meta.series.length));
    this.u8 = new Uint8Array(this.blob.buffer); this.off = 0;
    for (const l of this.lines) this.chart.removeSeries(l);
    this.lines = meta.series.map(s => this.chart.addSeries(LineSeries,
      { color: s.color, lineWidth: s.pane ? 2 : 1, priceLineVisible: false, lastValueVisible: s.pane === 1, crosshairMarkerVisible: false }, s.pane));
  }

  chunk(bytes) { this.u8.set(bytes, this.off); this.off += bytes.byteLength; }

  async endLoad(vis, drawings) {
    const n = this.meta.n, c = this.blob;
    const T = c.subarray(0, n), O = c.subarray(n, 2 * n), H = c.subarray(2 * n, 3 * n), L = c.subarray(3 * n, 4 * n), C = c.subarray(4 * n, 5 * n), V = c.subarray(5 * n, 6 * n);
    const bars = new Array(n), vols = new Array(n);
    for (let i = 0; i < n; i++) {
      bars[i] = { time: T[i], open: O[i], high: H[i], low: L[i], close: C[i] };
      vols[i] = { time: T[i], value: V[i], color: C[i] >= O[i] ? UPV : DOWNV };
    }
    this.candles.setData(bars); this.volume.setData(vols);
    for (let k = 0; k < this.lines.length; k++) this.lines[k].setData(toLine(T, c.subarray((6 + k) * n, (7 + k) * n)));
    this.times = new Float64Array(Math.max(16, n * 2)); this.times.set(T); this.n = n;
    this.blob = this.u8 = null; // release the transfer buffer; LWC keeps its own object copy
    const panes = this.chart.panes(); if (panes.length > 1) panes[1].setHeight(170);
    this.drawings(drawings, true);
    this.chart.timeScale().setVisibleLogicalRange({ from: n - vis, to: n - 1 });
    await afterPaint();
  }

  // a = [t,o,h,l,c,v, ind0..indK] (null = NaN)
  async updateBar(a) {
    const t = a[0];
    this.candles.update({ time: t, open: a[1], high: a[2], low: a[3], close: a[4] });
    this.volume.update({ time: t, value: a[5], color: a[4] >= a[1] ? UPV : DOWNV });
    for (let k = 0; k < this.lines.length; k++) { const v = a[6 + k]; this.lines[k].update(v == null ? { time: t } : { time: t, value: v }); }
    if (t > this.times[this.n - 1]) {
      if (this.n === this.times.length) { const nt = new Float64Array(this.n * 2); nt.set(this.times); this.times = nt; }
      this.times[this.n++] = t;
    }
    await afterPaint();
  }

  async replaceIndicator(k, bytes) {
    const v = new Float64Array(bytes.slice().buffer); // aligned copy
    this.lines[k].setData(toLine(this.times.subarray(0, this.n), v));
    await afterPaint();
  }

  async drawings(changes, noPaint) {
    for (const ch of changes) {
      const p = this.prims.get(ch.id);
      if (!ch.item) { if (p) { p.host.detachPrimitive(p); this.prims.delete(ch.id); } continue; }
      if (p) { p.set(ch.item); continue; }
      const host = ch.item.pane === 0 ? this.candles : this.lines[0];
      const np = new DrawingPrimitive(ch.item); np.host = host; host.attachPrimitive(np); this.prims.set(ch.id, np);
    }
    if (!noPaint) await afterPaint();
  }

  // ---- interaction handle API (used by bench.runInteractions) ----
  async setView(from, to) { this.chart.timeScale().setVisibleLogicalRange({ from, to }); }
  async crosshair(fx, fy) {
    const ts = this.chart.timeScale();
    const lg = ts.coordinateToLogical(fx * ts.width());
    const i = Math.max(0, Math.min(this.n - 1, Math.round(lg)));
    const h = this.chart.panes()[0].getHeight();
    const price = this.candles.coordinateToPrice(fy * h);
    this.chart.setCrosshairPosition(price, this.times[i], this.candles);
  }
  async clearCrosshair() { this.chart.clearCrosshairPosition(); }

  dispose() { this.chart.remove(); }
}

function toLine(T, v) {
  const n = v.length, pts = new Array(n);
  for (let i = 0; i < n; i++) { const x = v[i]; pts[i] = x === x ? { time: T[i], value: x } : { time: T[i] }; }
  return pts;
}

export function create(el) { return new LwcHandle(el); }
