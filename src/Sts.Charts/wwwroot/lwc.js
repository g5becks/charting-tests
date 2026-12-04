// lwc.js — TradingView Lightweight Charts 5.3 adapter. Native: candles, volume, panes, line/area/histogram series,
// whitespace gaps, per-point colours, series markers, price lines, crosshair. Custom: band fill + drawings via series primitives.
import { createChart, CandlestickSeries, HistogramSeries, LineSeries, AreaSeries, CrosshairMode, LineStyle, PriceScaleMode, createSeriesMarkers } from './lib/lightweight-charts-5.3.0.mjs';
import { drawAnnotations, DrawingController } from './sts-draw.js';

const THEMES = {
  light: { bg: '#ffffff', text: '#334155', grid: '#eef1f5', up: '#089981', down: '#f23645', upV: 'rgba(8,153,129,0.35)', downV: 'rgba(242,54,69,0.35)', sep: '#e2e8f0' },
  dark: { bg: '#0b0f17', text: '#cbd5e1', grid: '#1a2130', up: '#22ab94', down: '#f7525f', upV: 'rgba(34,171,148,0.35)', downV: 'rgba(247,82,95,0.35)', sep: '#1f2937' },
};
const NATIVE = new Set(['Marker', 'HLine']);

class PanePrimitive {   // draws annotations (and band fills) of one pane inside the chart's own render pass
  constructor(ad, pane) { this.ad = ad; this.pane = pane; this._v = { renderer: () => ({ draw: t => this.draw(t) }) }; }
  attached(p) { this.req = p.requestUpdate; }
  detached() { this.req = null; }
  updateAllViews() { }
  paneViews() { return [this._v]; }
  draw(target) {
    const ad = this.ad;
    target.useBitmapCoordinateSpace(({ context: ctx, horizontalPixelRatio: pr }) => {
      for (const b of ad.bands) if (b.o.pane === this.pane && b.o.studyVisible) ad.drawBand(ctx, pr, b);
      drawAnnotations(ctx, pr, this.pane, ad.host.anns, ad.geo, ad.draw?.sel, ad.theme, NATIVE);
    });
  }
}

export class LwcAdapter {
  constructor(el, opts) { this.el = el; this.opts = opts || {}; this.dark = !!opts?.dark; this.theme = THEMES[this.dark ? 'dark' : 'light']; this.series = []; this.bands = []; this.prims = new Map(); this.priceLines = []; }
  attach(host) { this.host = host; }
  get store() { return this.host.store; }

  _chart() {
    if (this.chart) return;
    const t = this.theme;
    this.chart = createChart(this.el, {
      autoSize: true,
      layout: { background: { color: t.bg }, textColor: t.text, attributionLogo: true, panes: { separatorColor: t.sep, enableResize: true } },
      grid: { vertLines: { color: t.grid }, horzLines: { color: t.grid } },
      crosshair: { mode: CrosshairMode.Normal },
      timeScale: { timeVisible: true, secondsVisible: false, rightOffset: 5 },
      rightPriceScale: { borderVisible: false },
    });
    this.candles = this.chart.addSeries(CandlestickSeries, { upColor: t.up, downColor: t.down, borderVisible: false, wickUpColor: t.up, wickDownColor: t.down }, 0);
    this.volume = this.chart.addSeries(HistogramSeries, { priceScaleId: 'vol', priceFormat: { type: 'volume' }, lastValueVisible: false, priceLineVisible: false }, 0);
    this.volume.priceScale().applyOptions({ scaleMargins: { top: 0.82, bottom: 0 } });
    this.markers = createSeriesMarkers(this.candles, []);
    this.chart.timeScale().subscribeVisibleLogicalRangeChange(r => { if (r && !this._silent) this.host.viewChanged(r.from, r.to); });
    const geo = this.geo = {
      width: 0,
      x: gi => this.chart.timeScale().logicalToCoordinate(gi - this.store.start),
      gi: x => this.chart.timeScale().coordinateToLogical(x) + this.store.start,
      y: (pane, p) => this.paneSeries(pane)?.priceToCoordinate(p),
      price: (pane, y) => this.paneSeries(pane)?.coordinateToPrice(y),
      height: pane => this.chart.panes()[this.paneIndex(pane)]?.getHeight() ?? 0,
      paneAt: (cx, cy) => {
        const panes = this.chart.panes();
        for (let k = 0; k < panes.length; k++) {
          const r = panes[k].getHTMLElement()?.getBoundingClientRect();
          if (r && cy >= r.top && cy < r.bottom && cx >= r.left && cx < r.left + this.chart.timeScale().width()) return { pane: this.lay().panes[k], x: cx - r.left, y: cy - r.top };
        }
        return null;
      },
      redraw: () => { for (const p of this.prims.values()) p.req?.(); },
    };
    Object.defineProperty(geo, 'width', { get: () => this.chart.timeScale().width() });
    this.draw = new DrawingController(this.host, geo, this.el);
  }
  lay() { return this.host.lay; }
  paneIndex(pane) { return Math.max(0, this.lay().panes.indexOf(pane)); }
  paneSeries(pane) { return pane === 'price' ? this.candles : this.paneMain.get(pane); }

  // ---------- full build ----------
  load(visibleBars, view, focusTime) {
    this._chart();
    this._silent = true;
    this._buildOutputs();
    this._setAllData();
    this._annotations();
    const n = this.store.n;
    if (focusTime != null) { const i = this.store.indexOfTime(focusTime); this.chart.timeScale().setVisibleLogicalRange({ from: i - visibleBars / 2, to: i + visibleBars / 2 }); }
    else if (view) this.chart.timeScale().setVisibleLogicalRange(view);
    else this.chart.timeScale().setVisibleLogicalRange({ from: n - visibleBars, to: n + 4 });
    this._silent = false;
  }
  _buildOutputs() {
    for (const s of this.series) this.chart.removeSeries(s.api);
    for (const p of this.prims.values()) p.host.detachPrimitive(p);
    this.series = []; this.bands = []; this.prims.clear(); this.paneMain = new Map();
    const lay = this.lay();
    for (const o of lay.outs) {
      const pi = this.paneIndex(o.pane), common = { priceLineVisible: false, lastValueVisible: o.pane !== 'price', visible: o.studyVisible, crosshairMarkerVisible: false };
      if (o.kind === 'band') {
        const up = this.chart.addSeries(LineSeries, { ...common, color: o.color, lineWidth: 1 }, pi), lo = this.chart.addSeries(LineSeries, { ...common, color: o.color, lineWidth: 1 }, pi);
        this.series.push({ o, api: up, col: o.col }, { o, api: lo, col: o.col + 1 }); this.bands.push({ o, up, lo });
      } else {
        const api = o.kind === 'histogram' ? this.chart.addSeries(HistogramSeries, { ...common, color: o.color }, pi)
          : o.kind === 'area' ? this.chart.addSeries(AreaSeries, { ...common, lineColor: o.color, topColor: o.color2 || o.color, bottomColor: 'rgba(0,0,0,0)', lineWidth: o.width }, pi)
          : this.chart.addSeries(LineSeries, { ...common, color: o.color, lineWidth: o.width }, pi);
        this.series.push({ o, api, col: o.col });
        if (o.pane !== 'price' && !this.paneMain.has(o.pane)) this.paneMain.set(o.pane, api);
      }
    }
    const panes = this.chart.panes();
    for (let k = 1; k < panes.length; k++) panes[k].setHeight(Math.max(90, Math.round(this.el.clientHeight * 0.16)));
    for (const pane of lay.panes) {   // one primitive per pane draws bands + custom annotations
      const host = this.paneSeries(pane); if (!host) continue;
      const p = new PanePrimitive(this, pane); p.host = host; host.attachPrimitive(p); this.prims.set(pane, p);
    }
  }
  _setAllData() {
    const s = this.store, n = s.n, T = s.col(0), O = s.col(1), H = s.col(2), L = s.col(3), C = s.col(4), V = s.col(5), t = this.theme;
    const bars = new Array(n), vols = new Array(n);
    for (let i = 0; i < n; i++) {
      bars[i] = { time: T[i], open: O[i], high: H[i], low: L[i], close: C[i] };
      vols[i] = { time: T[i], value: V[i], color: C[i] >= O[i] ? t.upV : t.downV };
    }
    this.candles.setData(bars); this.volume.setData(vols);
    for (const x of this.series) x.api.setData(this._points(x, 0, n));
  }
  // LWC line/area series connect across whitespace points. A gap (NaN) is emulated with the public per-point colour:
  // a point's colour styles the segment that starts at it, so the last point before a gap is made transparent.
  _points(x, from, to) {
    const s = this.store, T = s.col(0), Vc = s.col(x.col), out = new Array(to - from), o = x.o, n = s.n;
    const line = o.kind === 'line' || o.kind === 'band', area = o.kind === 'area';
    for (let i = from; i < to; i++) {
      const v = Vc[i];
      if (!(v === v)) { out[i - from] = { time: T[i] }; continue; }
      const gapNext = i + 1 < n && !(Vc[i + 1] === Vc[i + 1]);
      if (o.colorBySign) out[i - from] = { time: T[i], value: v, color: v >= 0 ? o.color : o.color2 };
      else if (gapNext && line) out[i - from] = { time: T[i], value: v, color: 'rgba(0,0,0,0)' };
      else if (gapNext && area) out[i - from] = { time: T[i], value: v, lineColor: 'rgba(0,0,0,0)', topColor: 'rgba(0,0,0,0)', bottomColor: 'rgba(0,0,0,0)' };
      else out[i - from] = { time: T[i], value: v };
    }
    return out;
  }
  drawBand(ctx, pr, b) {
    const s = this.store, ts = this.chart.timeScale(), r = ts.getVisibleLogicalRange(); if (!r) return;
    const U = s.col(b.o.col), Lw = s.col(b.o.col + 1);
    const i0 = Math.max(0, Math.floor(r.from) - 1), i1 = Math.min(s.n - 1, Math.ceil(r.to) + 1);
    ctx.fillStyle = b.o.color2 || 'rgba(41,98,255,0.08)';
    let open = false; const back = [];
    const flush = () => { if (!open) return; for (let k = back.length - 1; k >= 0; k--) ctx.lineTo(back[k][0], back[k][1]); ctx.closePath(); ctx.fill(); open = false; back.length = 0; };
    for (let i = i0; i <= i1; i++) {
      const u = U[i], l = Lw[i];
      if (!(u === u && l === l)) { flush(); continue; }
      const x = ts.logicalToCoordinate(i) * pr, yu = b.up.priceToCoordinate(u) * pr, yl = b.lo.priceToCoordinate(l) * pr;
      if (!open) { ctx.beginPath(); ctx.moveTo(x, yu); open = true; } else ctx.lineTo(x, yu);
      back.push([x, yl]);
    }
    flush();
  }

  // ---------- incremental ----------
  tail(first, appended) {
    const s = this.store, T = s.col(0), O = s.col(1), H = s.col(2), L = s.col(3), C = s.col(4), V = s.col(5), t = this.theme;
    for (let i = first; i < s.n; i++) {
      const hist = i < s.n - 1 - appended;
      this.candles.update({ time: T[i], open: O[i], high: H[i], low: L[i], close: C[i] }, hist);
      this.volume.update({ time: T[i], value: V[i], color: C[i] >= O[i] ? t.upV : t.downV }, hist);
      for (const x of this.series) x.api.update(this._points(x, i, i + 1)[0], hist);
    }
  }
  prepended(count, evicted) {   // keep the viewport on the same bars
    const ts = this.chart.timeScale(), r = ts.getVisibleLogicalRange();
    this._silent = true; this._setAllData();
    if (r) ts.setVisibleLogicalRange({ from: r.from + count, to: r.to + count });
    this._silent = false; this._annotations();
  }
  appended(count, evicted) {
    const ts = this.chart.timeScale(), r = ts.getVisibleLogicalRange();
    this._silent = true; this._setAllData();
    if (r) ts.setVisibleLogicalRange({ from: r.from - evicted.left, to: r.to - evicted.left });
    this._silent = false; this._annotations();
  }
  columnsChanged() { for (const x of this.series) x.api.setData(this._points(x, 0, this.store.n)); this.geo.redraw(); }
  studiesChanged() { this._buildOutputs(); for (const x of this.series) x.api.setData(this._points(x, 0, this.store.n)); this._annotations(); }
  visibilityChanged() { for (const x of this.series) x.api.applyOptions({ visible: this.lay().outs.find(o => o.id === x.o.id)?.studyVisible ?? true }); for (const b of this.bands) b.o = this.lay().outs.find(o => o.id === b.o.id) ?? b.o; this.geo.redraw(); }
  annotationsChanged(changes) {
    if (!changes || changes.some(c => c.rm || c.k === 'Marker' || c.k === 'HLine' || !c.k)) this._annotations();
    else this.geo.redraw();
  }
  _annotations() {   // native markers + price lines; the rest is drawn by the pane primitives
    const s = this.store, ms = [];
    for (const a of this.host.anns.values()) {
      if (a.k !== 'Marker') continue;
      const i = a.i1 - s.start; if (i < 0 || i >= s.n) continue;
      ms.push({ time: s.at(0, i), position: a.sh === 'arrowUp' ? 'belowBar' : a.sh === 'arrowDown' ? 'aboveBar' : 'aboveBar', color: a.c, shape: a.sh === 'arrowUp' ? 'arrowUp' : a.sh === 'arrowDown' ? 'arrowDown' : 'circle', text: a.txt });
    }
    ms.sort((a, b) => a.time - b.time);
    this.markers.setMarkers(ms);
    for (const [ser, pl] of this.priceLines) ser.removePriceLine(pl);
    this.priceLines = [];
    const add = (pane, price, color, title, style) => { const ser = this.paneSeries(pane); if (ser) this.priceLines.push([ser, ser.createPriceLine({ price, color, lineWidth: 1, lineStyle: style === 'dashed' ? LineStyle.Dashed : LineStyle.Dotted, axisLabelVisible: true, title: title || '' })]); };
    for (const a of this.host.anns.values()) if (a.k === 'HLine') add(a.pane, a.p1, a.c, a.txt, a.st);
    for (const st of this.host.schema.studies) if (st.visible) for (const l of st.levels) add(l.pane, l.value, l.color, '', 'dotted');
    this.geo.redraw();
  }

  // ---------- UI commands ----------
  setTheme(dark) {
    this.dark = dark; const t = this.theme = THEMES[dark ? 'dark' : 'light'];
    this.chart.applyOptions({ layout: { background: { color: t.bg }, textColor: t.text, panes: { separatorColor: t.sep } }, grid: { vertLines: { color: t.grid }, horzLines: { color: t.grid } } });
    this.candles.applyOptions({ upColor: t.up, downColor: t.down, wickUpColor: t.up, wickDownColor: t.down });
    const s = this.store, T = s.col(0), O = s.col(1), C = s.col(4), V = s.col(5), vols = new Array(s.n);
    for (let i = 0; i < s.n; i++) vols[i] = { time: T[i], value: V[i], color: C[i] >= O[i] ? t.upV : t.downV };
    this.volume.setData(vols);
  }
  setLog(on) { this.candles.priceScale().applyOptions({ mode: on ? PriceScaleMode.Logarithmic : PriceScaleMode.Normal }); }
  setTool(t) { this.draw.setTool(t); }
  toolDone() { this.host.dotnet.invokeMethodAsync('ToolDone').catch(() => { }); }
  deleteSelected() { this.draw.removeSelected(); }
  scrollToLatest() { this.chart.timeScale().scrollToRealTime(); }
  visible() { const r = this.chart.timeScale().getVisibleLogicalRange(); return r ? { from: r.from, to: r.to } : null; }
  setVisible(from, to) { this.chart.timeScale().setVisibleLogicalRange({ from, to }); }
  annInfo(a) { const x = this.geo.x(a.i1), xt = this.chart.timeScale().timeToCoordinate(a.t1); return { x, xByTime: xt, consistent: x != null && xt != null && Math.abs(x - xt) < 1 }; }
  inputEl() { return this.chart.panes()[0].getHTMLElement(); }
  plotRect() { const r = this.inputEl().getBoundingClientRect(); return { left: r.left, top: r.top, width: this.chart.timeScale().width(), height: r.height }; }
  resize() { }
  dispose() { this.draw?.dispose(); this.chart?.remove(); this.chart = null; }
}
export function create(el, opts) { return new LwcAdapter(el, opts); }
