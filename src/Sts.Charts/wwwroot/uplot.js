// uplot.js — uPlot 1.6.32 adapter. uPlot is a plotting engine, not a financial chart: candles, volume, histogram colouring,
// gap-aware lines, band fill, stacked synchronised panes, pan/zoom, time labels over a gapless index axis, markers and
// drawings are all implemented here. Data: uPlot reads Float64Array VIEWS of the store directly (no per-point objects).
import { drawAnnotations, DrawingController, marker } from './sts-draw.js';

let uPlotLib = null;
async function lib() {
  if (uPlotLib) return uPlotLib;
  if (!window.uPlot) await new Promise((res, rej) => { const s = document.createElement('script'); s.src = new URL('./lib/uPlot-1.6.32.iife.min.js', import.meta.url).href; s.onload = res; s.onerror = rej; document.head.appendChild(s); });
  if (!document.querySelector('link[data-uplot]')) { const l = document.createElement('link'); l.rel = 'stylesheet'; l.href = new URL('./lib/uPlot-1.6.32.min.css', import.meta.url).href; l.dataset.uplot = '1'; document.head.appendChild(l); }
  return uPlotLib = window.uPlot;
}
const THEMES = {
  light: { bg: '#ffffff', text: '#334155', grid: '#eef1f5', up: '#089981', down: '#f23645', upV: 'rgba(8,153,129,0.35)', downV: 'rgba(242,54,69,0.35)', cross: '#94a3b8' },
  dark: { bg: '#0b0f17', text: '#cbd5e1', grid: '#1a2130', up: '#22ab94', down: '#f7525f', upV: 'rgba(34,171,148,0.35)', downV: 'rgba(247,82,95,0.35)', cross: '#64748b' },
};
const fmtTime = t => { const d = new Date(t * 1000); const p = n => String(n).padStart(2, '0'); return d.getUTCFullYear() + '-' + p(d.getUTCMonth() + 1) + '-' + p(d.getUTCDate()) + ' ' + p(d.getUTCHours()) + ':' + p(d.getUTCMinutes()); };

/** Line/area path builder that breaks on NaN (uPlot only treats null as a gap) and decimates to min/max per pixel column. */
function gapPath(area) {
  return (u, si, i0, i1) => {
    const xs = u.data[0], ys = u.data[si], sc = u.series[si].scale;
    const stroke = new Path2D(), fill = area ? new Path2D() : null;
    const y0 = area ? u.valToPos(0, sc, true) : 0;
    let pen = false, segX0 = 0, lastX = 0, col = -1e9, cmin = 0, cmax = 0, clast = 0;
    const emit = (X, Y) => { if (!pen) { stroke.moveTo(X, Y); if (fill) fill.moveTo(X, Y); segX0 = X; pen = true; } else { stroke.lineTo(X, Y); if (fill) fill.lineTo(X, Y); } lastX = X; };
    const closeSeg = () => { if (pen && fill) { fill.lineTo(lastX, y0); fill.lineTo(segX0, y0); fill.closePath(); } pen = false; };
    const flushCol = () => { if (col > -1e9) { emit(col, cmin); if (cmax !== cmin) emit(col, cmax); if (clast !== cmax) emit(col, clast); } col = -1e9; };
    for (let i = Math.max(0, i0 - 1); i <= Math.min(xs.length - 1, i1 + 1); i++) {
      const v = ys[i];
      if (v !== v) { flushCol(); closeSeg(); continue; }
      const X = Math.round(u.valToPos(xs[i], 'x', true)), Y = u.valToPos(v, sc, true);
      if (X !== col) { flushCol(); col = X; cmin = cmax = clast = Y; }
      else { if (Y < cmin) cmin = Y; if (Y > cmax) cmax = Y; clast = Y; }
    }
    flushCol(); closeSeg();
    return { stroke, fill, clip: null, flags: 0 };
  };
}

export class UplotAdapter {
  constructor(el, opts) { this.el = el; this.opts = opts || {}; this.dark = !!opts?.dark; this.theme = THEMES[this.dark ? 'dark' : 'light']; this.plots = []; this.syncKey = 'sts' + Math.random().toString(36).slice(2); this.log = false; this.storeGen = -1; }
  attach(host) { this.host = host; }
  get store() { return this.host.store; }
  lay() { return this.host.lay; }

  async load(visibleBars, view, focusTime) {
    const U = await lib();
    this._build(U);
    const n = this.store.n, s = this.store.start;
    let min = s + n - visibleBars, max = s + n + 4;
    if (focusTime != null) { const i = this.store.indexOfTime(focusTime) + s; min = i - visibleBars / 2; max = i + visibleBars / 2; }
    else if (view) { min = view.from + s; max = view.to + s; }
    this._setX(min, max);
  }
  _xs() { // global index per row (x axis is gapless bar index; time labels come from the store)
    const s = this.store;
    if (!this._x || this._x.length < s.n || this._xStart !== s.start || this._xN !== s.n) {
      this._x = new Float64Array(s.n); for (let i = 0; i < s.n; i++) this._x[i] = s.start + i;
      this._xStart = s.start; this._xN = s.n;
    }
    return this._x;
  }
  _data(pane) { const s = this.store, d = [this._xs()]; for (const c of pane.cols) d.push(s.col(c)); return d; }

  _build(U) {
    for (const p of this.plots) p.u.destroy();
    if (!this.box) { this.box = document.createElement('div'); this.box.style.cssText = 'position:absolute;inset:0;display:flex;flex-direction:column'; this.el.appendChild(this.box); }
    this.box.innerHTML = '';
    this.el.style.background = this.theme.bg;
    const lay = this.lay(); this.plots = [];
    const W = Math.max(200, this.el.clientWidth), H = Math.max(200, this.el.clientHeight);
    const sub = lay.panes.length - 1, subH = Math.max(80, Math.round(H * 0.17)), mainH = H - sub * (subH + 4);
    lay.panes.forEach((pane, k) => {
      const div = document.createElement('div'); div.style.position = 'relative'; this.box.appendChild(div);
      if (k > 0) { const sp = document.createElement('div'); sp.className = 'sts-split'; sp.style.cssText = 'height:4px;cursor:row-resize;background:' + this.theme.grid; this.box.insertBefore(sp, div); this._splitter(sp, k); }
      const P = { pane, cols: [], outs: [], div, h: k === 0 ? mainH : subH };
      const series = [{}], scales = { x: { time: false, auto: false }, y: { auto: true, distr: k === 0 && this.log ? 3 : 1 } };
      const t = () => this.theme;
      if (k === 0) {   // candles: H & L drive the y range; drawing happens in the draw hook
        P.cols.push(2, 3, 1, 4, 5);
        series.push({ scale: 'y', paths: () => null, points: { show: false } }, { scale: 'y', paths: () => null, points: { show: false } },
          { scale: 'y', show: false }, { scale: 'y', show: false }, { scale: 'vol', paths: () => null, points: { show: false } });
        scales.vol = { auto: true, range: (u, mn, mx) => [0, mx * 5.5] };
      }
      for (const o of lay.outs.filter(o => o.pane === pane)) {
        for (let c = 0; c < o.cols; c++) {
          P.cols.push(o.col + c); P.outs.push({ o, c, si: series.length });
          const hist = o.kind === 'histogram';
          series.push({ scale: 'y', show: o.studyVisible, stroke: o.color, width: o.width, points: { show: false },
            paths: hist ? () => null : gapPath(o.kind === 'area'), fill: o.kind === 'area' ? (o.color2 || o.color) : undefined });
        }
      }
      const axisStroke = () => t().text, gridStroke = () => t().grid;
      const opts = {
        width: W, height: P.h, legend: { show: false }, padding: [6, 4, k === lay.panes.length - 1 ? 0 : 2, 4],
        cursor: { sync: { key: this.syncKey, setSeries: false }, drag: { x: false, y: false, setScale: false }, points: { show: false }, x: true, y: true },
        scales, series,
        axes: [
          { show: k === lay.panes.length - 1, stroke: axisStroke, grid: { stroke: gridStroke, width: 1 }, ticks: { show: false },
            values: (u, splits) => splits.map(gi => fmtTime(this.host.timeOf(gi))), space: 90, size: 28 },
          { side: 1, stroke: axisStroke, grid: { stroke: gridStroke, width: 1 }, ticks: { show: false }, size: 62, values: (u, sp) => sp.map(v => Math.abs(v) >= 1000 ? (v / 1000).toFixed(1) + 'k' : v.toFixed(2)) },
        ],
        hooks: {
          draw: [u => this._drawPane(u, P)],
          setScale: [(u, key) => { if (key === 'x' && !this._syncing) this._xChanged(u); }],
        },
      };
      P.u = new U(opts, this._data(P), div);
      this._input(P);
      this.plots.push(P);
    });
    if (!this.draw) {
      const geo = this.geo = {
        x: gi => this.plots[0].u.valToPos(gi, 'x'),
        gi: x => this.plots[0].u.posToVal(x, 'x'),
        y: (pane, p) => this.plotOf(pane)?.u.valToPos(p, 'y'),
        price: (pane, y) => this.plotOf(pane)?.u.posToVal(y, 'y'),
        height: pane => this.plotOf(pane)?.u.bbox.height / devicePixelRatio,
        paneAt: (cx, cy) => { for (const P of this.plots) { const r = P.u.over.getBoundingClientRect(); if (cy >= r.top && cy < r.bottom && cx >= r.left && cx < r.right) return { pane: P.pane, x: cx - r.left, y: cy - r.top }; } return null; },
        redraw: () => { for (const P of this.plots) P.u.redraw(false, false); },
      };
      Object.defineProperty(geo, 'width', { get: () => this.plots[0].u.bbox.width / devicePixelRatio });
      this.draw = new DrawingController(this.host, geo, this.el);
    }
    if (!this.ro) { this.ro = new ResizeObserver(() => this.resize()); this.ro.observe(this.el); }
    this.storeGen = this.host.store.cols[0];
  }
  plotOf(pane) { return this.plots.find(p => p.pane === pane); }
  _splitter(sp, k) {
    sp.addEventListener('mousedown', e => {
      e.preventDefault(); e.stopPropagation(); const y0 = e.clientY, a = this.plots[k - 1], b = this.plots[k], ha = a.h, hb = b.h;
      const mv = ev => { const d = ev.clientY - y0; a.h = Math.max(60, ha + d); b.h = Math.max(60, hb - d); a.u.setSize({ width: a.u.width, height: a.h }); b.u.setSize({ width: b.u.width, height: b.h }); };
      const up = () => { window.removeEventListener('mousemove', mv); window.removeEventListener('mouseup', up); };
      window.addEventListener('mousemove', mv); window.addEventListener('mouseup', up);
    });
  }
  _input(P) {   // drag-pan, wheel-zoom, touch pan/pinch (uPlot has none of these for financial use)
    const over = P.u.over;
    over.addEventListener('mousedown', e => {
      if (e.button !== 0) return;
      const u = P.u, x0 = e.clientX, mn = u.scales.x.min, mx = u.scales.x.max, w = u.over.clientWidth;
      const mv = ev => { const d = (ev.clientX - x0) / w * (mx - mn); this._setX(mn - d, mx - d); };
      const up = () => { window.removeEventListener('mousemove', mv); window.removeEventListener('mouseup', up); };
      window.addEventListener('mousemove', mv); window.addEventListener('mouseup', up);
    });
    over.addEventListener('wheel', e => {
      e.preventDefault();
      const u = P.u, r = over.getBoundingClientRect(), f = Math.pow(1.0015, e.deltaY), mn = u.scales.x.min, mx = u.scales.x.max;
      const at = u.posToVal(e.clientX - r.left, 'x'), nmin = at - (at - mn) * f, nmax = at + (mx - at) * f;
      if (nmax - nmin > 10 && nmax - nmin < 1e6) this._setX(nmin, nmax);
    }, { passive: false });
    let t0 = null;
    over.addEventListener('touchstart', e => { const u = P.u; t0 = { x: [...e.touches].map(t => t.clientX), mn: u.scales.x.min, mx: u.scales.x.max }; }, { passive: true });
    over.addEventListener('touchmove', e => {
      if (!t0) return; e.preventDefault(); const u = P.u, w = over.clientWidth, span = t0.mx - t0.mn;
      if (e.touches.length === 1) { const d = (e.touches[0].clientX - t0.x[0]) / w * span; this._setX(t0.mn - d, t0.mx - d); }
      else if (e.touches.length === 2 && t0.x.length === 2) { const f = Math.abs(t0.x[1] - t0.x[0]) / Math.max(10, Math.abs(e.touches[1].clientX - e.touches[0].clientX)); const c = (t0.mn + t0.mx) / 2; this._setX(c - span * f / 2, c + span * f / 2); }
    }, { passive: false });
  }
  _setX(min, max) {
    this._syncing = true;
    try { for (const P of this.plots) P.u.setScale('x', { min, max }); } finally { this._syncing = false; }
    this._xChanged(this.plots[0].u);
  }
  _xChanged(u) { const s = this.store.start; this.host.viewChanged(u.scales.x.min - s, u.scales.x.max - s); }

  _drawPane(u, P) {
    const ctx = u.ctx, pr = devicePixelRatio, t = this.theme, s = this.store;
    const [i0, i1] = u.series[1]?.idxs ?? [0, -1];
    ctx.save(); ctx.beginPath(); ctx.rect(u.bbox.left, u.bbox.top, u.bbox.width, u.bbox.height); ctx.clip();
    const X = gi => u.valToPos(gi, 'x', true);
    if (P.pane === 'price') this._candles(u, ctx, i0, i1, X, pr);
    for (const h of P.outs) if (h.o.kind === 'histogram' && h.o.studyVisible) this._hist(u, ctx, h, i0, i1, X, pr);
    for (const h of P.outs) if (h.o.kind === 'band' && h.c === 0 && h.o.studyVisible) this._band(u, ctx, h, i0, i1, X);
    // study levels (RSI 70/30) + annotations, in plot-area coordinates
    ctx.translate(u.bbox.left, u.bbox.top);
    ctx.strokeStyle = t.cross; ctx.setLineDash([2 * pr, 3 * pr]); ctx.lineWidth = pr;
    for (const st of this.host.schema.studies) if (st.visible) for (const l of st.levels) if (l.pane === P.pane) { const y = u.valToPos(l.value, 'y') * pr; ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(u.bbox.width, y); ctx.stroke(); }
    ctx.setLineDash([]);
    drawAnnotations(ctx, pr, P.pane, this.host.anns, this.geo, this.draw?.sel, t, null);
    ctx.restore();
  }
  _candles(u, ctx, i0, i1, X, pr) {
    const s = this.store, O = s.col(1), H = s.col(2), L = s.col(3), C = s.col(4), V = s.col(5), t = this.theme;
    const bw = (u.bbox.width / Math.max(1, (u.scales.x.max - u.scales.x.min)));
    const Y = v => u.valToPos(v, 'y', true), Yv = v => u.valToPos(v, 'vol', true);
    if (bw >= 2) {   // per-bar bodies and wicks
      const body = Math.max(1, Math.floor(bw * 0.7)), half = body / 2;
      for (const up of [true, false]) {
        ctx.fillStyle = up ? t.upV : t.downV;
        for (let i = i0; i <= i1; i++) { if ((C[i] >= O[i]) !== up) continue; const x = X(s.start + i), yv = Yv(V[i]); ctx.fillRect(Math.round(x - half), yv, body, Yv(0) - yv); }
        ctx.fillStyle = ctx.strokeStyle = up ? t.up : t.down; ctx.lineWidth = Math.max(1, Math.round(pr));
        ctx.beginPath();
        for (let i = i0; i <= i1; i++) { if ((C[i] >= O[i]) !== up) continue; const x = Math.round(X(s.start + i)) + 0.5; ctx.moveTo(x, Y(H[i])); ctx.lineTo(x, Y(L[i])); }
        ctx.stroke();
        for (let i = i0; i <= i1; i++) { if ((C[i] >= O[i]) !== up) continue; const x = X(s.start + i), yo = Y(O[i]), yc = Y(C[i]); ctx.fillRect(Math.round(x - half), Math.min(yo, yc), body, Math.max(1, Math.abs(yc - yo))); }
      }
    } else {   // zoomed out: aggregate bars per pixel column (OHLC of the column)
      let col = -1, o = 0, h = 0, l = 0, c = 0, v = 0;
      const flush = () => { if (col < 0) return; ctx.fillStyle = c >= o ? t.up : t.down; const yh = Y(h); ctx.fillRect(col, yh, Math.max(1, pr), Math.max(1, Y(l) - yh)); ctx.fillStyle = c >= o ? t.upV : t.downV; const yv = Yv(v); ctx.fillRect(col, yv, Math.max(1, pr), Yv(0) - yv); };
      for (let i = i0; i <= i1; i++) {
        const x = Math.round(X(s.start + i));
        if (x !== col) { flush(); col = x; o = O[i]; h = H[i]; l = L[i]; c = C[i]; v = V[i]; }
        else { if (H[i] > h) h = H[i]; if (L[i] < l) l = L[i]; c = C[i]; if (V[i] > v) v = V[i]; }
      }
      flush();
    }
  }
  _hist(u, ctx, h, i0, i1, X, pr) {
    const s = this.store, V = s.col(h.o.col), y0 = u.valToPos(0, 'y', true);
    const bw = Math.max(1, Math.floor(u.bbox.width / Math.max(1, u.scales.x.max - u.scales.x.min) * 0.6));
    for (const pos of [true, false]) {
      ctx.fillStyle = pos ? h.o.color : (h.o.color2 || h.o.color);
      for (let i = i0; i <= i1; i++) { const v = V[i]; if (!(v === v) || (v >= 0) !== pos) continue; const y = u.valToPos(v, 'y', true); ctx.fillRect(Math.round(X(s.start + i) - bw / 2), Math.min(y, y0), bw, Math.max(1, Math.abs(y0 - y))); }
    }
  }
  _band(u, ctx, h, i0, i1, X) {
    const s = this.store, Up = s.col(h.o.col), Lo = s.col(h.o.col + 1);
    ctx.fillStyle = h.o.color2 || 'rgba(41,98,255,0.08)';
    let open = false; const back = [];
    const flush = () => { if (!open) return; for (let k = back.length - 1; k >= 0; k--) ctx.lineTo(back[k][0], back[k][1]); ctx.closePath(); ctx.fill(); open = false; back.length = 0; };
    const step = Math.max(1, Math.floor((i1 - i0) / u.bbox.width));
    for (let i = i0; i <= i1; i += step) {
      const a = Up[i], b = Lo[i]; if (!(a === a && b === b)) { flush(); continue; }
      const x = X(s.start + i), ya = u.valToPos(a, 'y', true), yb = u.valToPos(b, 'y', true);
      if (!open) { ctx.beginPath(); ctx.moveTo(x, ya); open = true; } else ctx.lineTo(x, ya);
      back.push([x, yb]);
    }
    flush();
  }

  // ---------- incremental ----------
  _refreshData(resetX) {
    const sameBuffers = this.storeGen === this.store.cols[0];
    for (const P of this.plots) P.u.setData(this._data(P), false);
    this.storeGen = this.store.cols[0];
    return sameBuffers;
  }
  tail(first, appended) {
    const u = this.plots[0].u, atEnd = u.scales.x.max >= this.store.end - 1 - appended - 2;
    if (appended === 0 && this.storeGen === this.store.cols[0] && this._xN === this.store.n) {
      // values were written in place into the arrays uPlot is already reading: just redraw (y range may change)
      for (const P of this.plots) P.u.setData(P.u.data, false);
    } else this._refreshData();
    if (appended && atEnd) this._setX(u.scales.x.min + appended, u.scales.x.max + appended);
  }
  prepended(count, ev) { this._refreshData(); }       // x is a global index: the viewport is preserved automatically
  appended(count, ev) { this._refreshData(); }
  columnsChanged() { this._refreshData(); }
  studiesChanged() { const u = this.plots[0]?.u, x = u ? { min: u.scales.x.min, max: u.scales.x.max } : null; this._build(uPlotLib); if (x) this._setX(x.min, x.max); }
  visibilityChanged() {
    const lay = this.lay();
    for (const P of this.plots) for (const h of P.outs) { const o = lay.outs.find(x => x.id === h.o.id); if (o) { h.o = o; P.u.setSeries(h.si, { show: o.studyVisible }); } }
    this.geo.redraw();
  }
  annotationsChanged() { this.geo?.redraw(); }

  // ---------- UI commands ----------
  setTheme(dark) { this.dark = dark; this.theme = THEMES[dark ? 'dark' : 'light']; this.el.style.background = this.theme.bg; for (const sp of this.el.querySelectorAll('.sts-split')) sp.style.background = this.theme.grid; for (const P of this.plots) P.u.redraw(false, true); }
  setLog(on) { this.log = on; this.studiesChanged(); }
  setTool(t) { this.draw.setTool(t); }
  toolDone() { this.host.dotnet.invokeMethodAsync('ToolDone').catch(() => { }); }
  deleteSelected() { this.draw.removeSelected(); }
  scrollToLatest() { const u = this.plots[0].u, w = u.scales.x.max - u.scales.x.min; this._setX(this.store.end - w + 4, this.store.end + 4); }
  visible() { const u = this.plots[0]?.u; return u ? { from: u.scales.x.min - this.store.start, to: u.scales.x.max - this.store.start } : null; }
  setVisible(from, to) { this._setX(from + this.store.start, to + this.store.start); }
  annInfo(a) { const i = this.host.indexOf(a.t1); return { x: this.geo.x(a.i1), xByTime: i < 0 ? null : this.geo.x(i), consistent: i === a.i1 }; }
  inputEl() { return this.plots[0].u.over; }
  plotRect() { const r = this.plots[0].u.over.getBoundingClientRect(); return { left: r.left, top: r.top, width: r.width, height: r.height }; }
  resize() {
    if (!this.plots.length) return;
    const W = this.el.clientWidth, H = this.el.clientHeight; if (W < 50 || H < 50) return;
    const fixed = this.plots.slice(1).reduce((a, P) => a + P.h + 4, 0);
    this.plots.forEach((P, k) => { if (k === 0) P.h = Math.max(120, H - fixed); P.u.setSize({ width: W, height: P.h }); });
  }
  dispose() { this.ro?.disconnect(); this.draw?.dispose(); for (const P of this.plots) P.u.destroy(); this.plots = []; }
}
export function create(el, opts) { return new UplotAdapter(el, opts); }
