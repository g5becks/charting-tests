// kline.js — KLineChart 10.1.1 adapter. Native: candles, volume, panes, crosshair/tooltip legend, axes, log axis, history
// loading (DataLoader), drawing tools + overlays (segment, horizontal/vertical lines, Fibonacci) with select/move.
// Custom: external indicator template (calc maps .NET-computed columns; cached incrementally), band/area fill and levels
// via indicator draw callbacks, rectangle/marker/label overlays.
let K = null;
async function lib() {
  if (K) return K;
  if (!window.klinecharts) await new Promise((res, rej) => { const s = document.createElement('script'); s.src = new URL('./lib/klinecharts-10.1.1.min.js', import.meta.url).href; s.onload = res; s.onerror = rej; document.head.appendChild(s); });
  K = window.klinecharts;
  K.registerIndicator({ name: 'sts_ext', shortName: 'EXT', calc: () => [], figures: [] });
  K.registerOverlay({
    name: 'stsRect', totalStep: 3, needDefaultPointFigure: true,
    createPointFigures: ({ coordinates, overlay }) => {
      if (coordinates.length < 2) return [];
      const [a, b] = coordinates, e = overlay.extendData || {};
      const figs = [{ type: 'rect', attrs: { x: Math.min(a.x, b.x), y: Math.min(a.y, b.y), width: Math.abs(b.x - a.x), height: Math.abs(b.y - a.y) }, styles: { style: 'stroke_fill', color: e.fill || 'rgba(41,98,255,0.18)', borderColor: e.border || 'rgba(41,98,255,0.6)', borderSize: 1 } }];
      if (e.text) figs.push({ type: 'text', attrs: { x: Math.min(a.x, b.x) + 4, y: Math.min(a.y, b.y) + 4, text: e.text, baseline: 'top' }, styles: { color: e.textColor || '#64748b', backgroundColor: 'transparent', size: 11 }, ignoreEvent: true });
      return figs;
    },
  });
  K.registerOverlay({
    name: 'stsMarker', totalStep: 2, needDefaultPointFigure: false, needDefaultXAxisFigure: false, needDefaultYAxisFigure: false,
    createPointFigures: ({ coordinates, overlay }) => {
      const c = coordinates[0]; if (!c) return [];
      const e = overlay.extendData || {}, s = 6, up = e.shape === 'arrowUp', dn = e.shape === 'arrowDown';
      let pts, ty;
      if (up) { const y = c.y + 6; pts = [{ x: c.x, y }, { x: c.x - s, y: y + s * 1.4 }, { x: c.x + s, y: y + s * 1.4 }]; ty = y + s * 1.4 + 2; }
      else if (dn) { const y = c.y - 6; pts = [{ x: c.x, y }, { x: c.x - s, y: y - s * 1.4 }, { x: c.x + s, y: y - s * 1.4 }]; ty = y - s * 1.4 - 14; }
      else { pts = [{ x: c.x, y: c.y - 16 }, { x: c.x + s, y: c.y - 10 }, { x: c.x, y: c.y - 4 }, { x: c.x - s, y: c.y - 10 }]; ty = c.y - 30; }
      return [{ type: 'polygon', attrs: { coordinates: pts }, styles: { style: 'fill', color: e.color } },
        { type: 'text', attrs: { x: c.x, y: ty, text: e.text || '', align: 'center', baseline: 'top' }, styles: { color: e.color, backgroundColor: 'transparent', size: 10 }, ignoreEvent: true }];
    },
  });
  K.registerOverlay({
    name: 'stsLabel', totalStep: 2, needDefaultPointFigure: false,
    createPointFigures: ({ coordinates, overlay }) => coordinates[0] ? [{ type: 'text', attrs: { x: coordinates[0].x + 4, y: coordinates[0].y + 6, text: overlay.extendData?.text || '', baseline: 'top' }, styles: { color: overlay.extendData?.color, backgroundColor: 'transparent', size: 11 } }] : [],
  });
  return K;
}
const PANE = p => p === 'price' ? 'candle_pane' : 'pane_' + p;
const TOOL = { TrendLine: 'segment', HLine: 'horizontalStraightLine', Rect: 'stsRect', Fib: 'fibonacciLine', VLine: 'verticalStraightLine' };
const KIND_OF = Object.fromEntries(Object.entries(TOOL).map(([k, v]) => [v, k]));

export class KlineAdapter {
  constructor(el, opts) { this.el = el; this.opts = opts || {}; this.dark = !!opts?.dark; this.inds = []; this.ovl = new Map(); this.ownPaging = true; this.sel = null; }
  attach(host) { this.host = host; }
  get store() { return this.host.store; }
  lay() { return this.host.lay; }
  _kd(i) { const s = this.store; return { timestamp: s.at(0, i) * 1000, open: s.at(1, i), high: s.at(2, i), low: s.at(3, i), close: s.at(4, i), volume: s.at(5, i) }; }
  _rows(from, to) { const out = new Array(to - from); for (let i = from; i < to; i++) out[i - from] = this._kd(i); return out; }

  async load(visibleBars, view, focusTime) {
    await lib();
    if (!this.chart) {
      this.chart = K.init(this.el, { locale: 'en-US', timezone: 'UTC', styles: this.dark ? 'dark' : 'light' });
      this.chart.setStyles({ candle: { tooltip: { showRule: 'always' } }, indicator: { tooltip: { showRule: 'always' } } });
      this.chart.subscribeAction('onVisibleRangeChange', r => this.host.viewChanged?.(r.from, r.to));
      this.el.tabIndex = 0;
      this.el.addEventListener('keydown', e => { if ((e.key === 'Delete' || e.key === 'Backspace') && this.sel) { this.deleteSelected(); e.preventDefault(); } if (e.key === 'Escape') this.setTool(null); });
      if (!this.ro) { this.ro = new ResizeObserver(() => this.chart?.resize()); this.ro.observe(this.el); }
    }
    const sch = this.host.schema, bs = sch.barSeconds;
    this.chart.setSymbol({ ticker: sch.symbol, pricePrecision: 2, volumePrecision: 0 });
    this.chart.setPeriod(bs >= 86400 ? { type: 'day', span: 1 } : bs >= 3600 ? { type: 'hour', span: bs / 3600 } : { type: 'minute', span: bs / 60 });
    const self = this;
    this.chart.setDataLoader({
      getBars: async ({ type, callback }) => {
        if (type === 'init') { callback(self._rows(0, self.store.n), { forward: self.store.start > 0, backward: false }); return; }
        if (type === 'forward') {   // older history requested by the chart when the left edge is reached
          const added = await self.host.pageBefore(Math.max(2000, (self.host.lastView?.to - self.host.lastView?.from) * 4 || 2000));
          for (const i of self.inds) i.cache.full = true;
          callback(self._rows(0, added), { forward: self.store.start > 0, backward: false });
          // KLineChart never evicts: past maxRetained bars, re-centre the window on what the user is looking at
          if (self.store.n > (self.opts.maxRetained || 20000)) {
            const v = self.host.lastView, mid = v ? Math.round((v.from + v.to) / 2) : 0;
            const t = self.store.at(0, Math.max(0, Math.min(self.store.n - 1, mid)));
            self.recenters = (self.recenters || 0) + 1;
            setTimeout(() => self.host.dotnet.invokeMethodAsync('RecenterAt', t).catch(() => { }), 0);
          }
          return;
        }
        callback([], { forward: false, backward: false });
      },
      subscribeBar: ({ callback }) => { self.barCb = callback; },
      unsubscribeBar: () => { self.barCb = null; },
    });
    this._buildIndicators();
    this._annotations(true);
    const n = this.store.n;
    this.chart.setBarSpace(Math.max(1, (this.el.clientWidth - 70) / visibleBars));
    if (focusTime != null) this.chart.scrollToTimestamp(focusTime * 1000);
  }

  _buildIndicators() {
    for (const i of this.inds) this.chart.removeIndicator({ id: i.id });
    this.chart.removeIndicator({ name: 'VOL' });
    this.inds = [];
    this.chart.createIndicator({ name: 'VOL', paneId: 'pane_vol', calcParams: [] }, false);
    this.chart.setPaneOptions({ id: 'pane_vol', height: 70 });
    const lay = this.lay();
    for (const st of this.host.schema.studies) {
      const outs = lay.outs.filter(o => o.study === st.id); if (!outs.length) continue;
      for (const pane of [...new Set(outs.map(o => o.pane))]) this._indicator(st, outs.filter(o => o.pane === pane), pane);
    }
    for (const p of lay.panes) if (p !== 'price') this.chart.setPaneOptions({ id: PANE(p), height: Math.max(80, Math.round(this.el.clientHeight * 0.15)) });
  }
  /** One KLineChart indicator per (study, pane): figures map to .NET-computed columns; calc only reads the store. */
  _indicator(st, outs, pane) {
    const figs = [], lines = [], keys = [];
    for (const o of outs) {
      for (let c = 0; c < o.cols; c++) {
        const key = 'k' + keys.length; keys.push({ key, col: o.col + c, o });
        if (o.kind === 'histogram') figs.push({ key, title: o.name + ': ', type: 'bar', baseValue: 0, styles: d => { const v = d?.current?.[key] ?? d?.data?.current?.[key]; return { color: v >= 0 ? o.color : (o.color2 || o.color) }; } });
        else { figs.push({ key, title: (o.kind === 'band' ? (c ? 'Lower' : 'Upper') : o.name) + ': ', type: 'line' }); lines.push({ color: o.color, size: o.width, style: 'solid', smooth: false, dashedValue: [2, 2] }); }
      }
    }
    const cache = { rows: [], full: true, dirtyFrom: 0 };
    const store = () => this.store;
    const calc = (dataList) => {
      const s = store(), n = dataList.length;
      if (cache.full || cache.rows.length > n || n !== s.n) { cache.rows = new Array(n); cache.dirtyFrom = 0; cache.full = false; }
      for (let i = cache.dirtyFrom; i < n; i++) {
        const r = {}; for (const k of keys) { const v = s.at(k.col, i); if (v === v) r[k.key] = v; } cache.rows[i] = r;
      }
      cache.dirtyFrom = n; this.calcCalls++;
      return cache.rows;
    };
    const fills = outs.filter(o => o.kind === 'band' || o.kind === 'area');
    const levels = st.levels.filter(l => l.pane === pane);
    const draw = (fills.length || levels.length) ? ({ ctx, chart, bounding, xAxis, yAxis }) => {
      const r = chart.getVisibleRange(), s = store();
      for (const o of fills) {
        const A = o.col, B = o.kind === 'band' ? o.col + 1 : -1;
        ctx.fillStyle = o.color2 || 'rgba(41,98,255,0.1)';
        let open = false, back = [];
        const flush = () => { if (!open) return; for (let k = back.length - 1; k >= 0; k--) ctx.lineTo(back[k][0], back[k][1]); ctx.closePath(); ctx.fill(); open = false; back = []; };
        for (let i = Math.max(0, r.from - 1); i < Math.min(s.n, r.to + 1); i++) {
          const a = s.at(A, i), b = B >= 0 ? s.at(B, i) : 0; if (!(a === a && b === b)) { flush(); continue; }
          const x = xAxis.convertToPixel(i), ya = yAxis.convertToPixel(a), yb = yAxis.convertToPixel(b);
          if (!open) { ctx.beginPath(); ctx.moveTo(x, ya); open = true; } else ctx.lineTo(x, ya);
          back.push([x, yb]);
        }
        flush();
      }
      ctx.strokeStyle = '#94a3b8'; ctx.setLineDash([2, 3]);
      for (const l of levels) { const y = yAxis.convertToPixel(l.value); ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(bounding.width, y); ctx.stroke(); }
      return false;
    } : null;
    const id = 'sts_' + st.id + '_' + pane;
    this.chart.createIndicator({ name: 'sts_ext', id, shortName: st.title, paneId: PANE(pane), figures: figs, calc, draw, visible: st.visible, precision: 2, styles: { lines } }, pane === 'price');
    this.inds.push({ id, st: st.id, cache });
  }

  // ---------- annotations as overlays ----------
  _ov(a) {
    const pts = [{ timestamp: a.t1 * 1000, value: a.p1 }], paneId = PANE(a.pane), lock = a.o !== 'user';
    const st = { line: { color: a.c, style: a.st === 'solid' ? 'solid' : 'dashed', size: 1.5, dashedValue: a.st === 'dotted' ? [2, 3] : [6, 4] } };
    switch (a.k) {
      case 'TrendLine': return { name: 'segment', paneId, lock, points: [...pts, { timestamp: a.t2 * 1000, value: a.p2 }], styles: st };
      case 'Fib': return { name: 'fibonacciLine', paneId, lock, points: [...pts, { timestamp: a.t2 * 1000, value: a.p2 }] };
      case 'HLine': return { name: 'horizontalStraightLine', paneId, lock, points: pts, styles: st };
      case 'VLine': return { name: 'verticalStraightLine', paneId, lock, points: pts, styles: st };
      case 'Rect': return { name: 'stsRect', paneId, lock, points: [...pts, { timestamp: a.t2 * 1000, value: a.p2 }], extendData: { fill: a.c, border: a.o === 'user' ? a.c : 'transparent', text: a.txt } };
      case 'Marker': return { name: 'stsMarker', paneId, lock: true, points: pts, extendData: { shape: a.sh, color: a.c, text: a.txt } };
      case 'Label': return { name: 'stsLabel', paneId, lock: true, points: pts, extendData: { text: a.txt, color: a.c } };
    }
    return null;
  }
  _annotations(full) {
    if (full) { for (const id of this.ovl.values()) this.chart.removeOverlay({ id }); this.ovl.clear(); }
    for (const a of this.host.anns.values()) if (!this.ovl.has(a.id)) this._addOv(a);
  }
  _addOv(a) {
    const o = this._ov(a); if (!o) return;
    if (a.o === 'user') Object.assign(o, this._userHandlers(a.id));
    const id = this.chart.createOverlay(o); if (id) this.ovl.set(a.id, id);
  }
  annotationsChanged(changes) {
    for (const ch of changes) {
      const oid = this.ovl.get(ch.id);
      if (ch.rm) { if (oid) { this.chart.removeOverlay({ id: oid }); this.ovl.delete(ch.id); } continue; }
      if (oid) { const o = this._ov(ch); this.chart.overrideOverlay({ id: oid, points: o.points, styles: o.styles, extendData: o.extendData }); }   // single drawing update, no rebuild
      else this._addOv(ch);
    }
  }
  _userHandlers(aid) {
    const persist = e => {
      const ov = e.overlay, p = ov.points, a = this.host.anns.get(aid) || { id: aid, o: 'user', c: '#f57c00', st: 'solid' };
      a.k = KIND_OF[ov.name] || a.k; a.pane = ov.paneId === 'candle_pane' ? 'price' : ov.paneId.replace('pane_', '');
      a.t1 = Math.round((p[0]?.timestamp ?? 0) / 1000); a.p1 = p[0]?.value ?? 0; a.t2 = Math.round((p[1]?.timestamp ?? p[0]?.timestamp ?? 0) / 1000); a.p2 = p[1]?.value ?? a.p1;
      a.i1 = this.host.indexOf(a.t1); a.i2 = this.host.indexOf(a.t2);
      this.host.userDrawing(a);
    };
    return {
      onDrawEnd: e => { persist(e); this.toolDone(); return false; },
      onPressedMoveEnd: e => { persist(e); return false; },
      onSelected: () => { this.sel = aid; return false; },
      onDeselected: () => { if (this.sel === aid) this.sel = null; return false; },
    };
  }

  // ---------- incremental ----------
  tail(first, appended) {
    for (const i of this.inds) i.cache.dirtyFrom = Math.min(i.cache.dirtyFrom, first);
    if (this.barCb) for (let i = first; i < this.store.n; i++) this.barCb(this._kd(i));
  }
  prepended() { }   // handled inside getBars('forward')
  appended() { this.chart.resetData(); }
  columnsChanged() { for (const i of this.inds) i.cache.full = true; this.chart.overrideIndicator({ name: 'sts_ext', calcParams: [] }); this._buildIndicators(); }
  studiesChanged() { this._buildIndicators(); this._annotations(true); }
  visibilityChanged(id, v) { for (const i of this.inds) if (i.st === id) this.chart.overrideIndicator({ id: i.id, visible: v }); }

  // ---------- UI commands ----------
  setTheme(dark) { this.dark = dark; this.chart.setStyles(dark ? 'dark' : 'light'); this.chart.setStyles({ candle: { tooltip: { showRule: 'always' } }, indicator: { tooltip: { showRule: 'always' } } }); }
  setLog(on) { this.chart.overrideYAxis({ paneId: 'candle_pane', name: on ? 'logarithm' : 'normal' }); }
  setTool(t) {
    if (!t) return;
    const aid = 'u' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6);
    this.host.anns.set(aid, { id: aid, k: t, o: 'user', c: '#f57c00', st: 'solid', pane: 'price' });
    const id = this.chart.createOverlay({ name: TOOL[t], paneId: 'candle_pane', styles: { line: { color: '#f57c00' } }, extendData: t === 'Rect' ? { fill: 'rgba(41,98,255,0.18)', border: '#2962ff' } : undefined, ...this._userHandlers(aid) });
    if (id) this.ovl.set(aid, id);
  }
  toolDone() { this.host.dotnet.invokeMethodAsync('ToolDone').catch(() => { }); }
  deleteSelected() { const aid = this.sel; if (!aid) return; const id = this.ovl.get(aid); if (id) this.chart.removeOverlay({ id }); this.ovl.delete(aid); this.sel = null; this.host.userDrawingRemoved(aid); }
  scrollToLatest() { this.chart.scrollToRealTime(); }
  visible() { const r = this.chart.getVisibleRange(); return { from: r.from, to: r.to }; }
  setVisible(from, to) { this.chart.setBarSpace(Math.max(0.5, (this.el.clientWidth - 70) / Math.max(5, to - from))); this.chart.scrollToDataIndex(Math.round(to)); }
  annInfo(a) {
    const o = this.chart.getOverlays({ id: this.ovl.get(a.id) })[0]; const i = this.host.indexOf(a.t1) - this.store.start;
    const p = o?.points?.[0];
    return { overlay: !!o, ts: p?.timestamp, dataIndex: p?.dataIndex, expectedIndex: i, consistent: !!o && p?.timestamp === a.t1 * 1000 && (p?.dataIndex == null || p.dataIndex === i) };
  }
  inputEl() { return this.el; }
  plotRect() { const r = this.chart.getSize('candle_pane', 'main'), b = this.el.getBoundingClientRect(); return { left: b.left + (r?.left ?? 0), top: b.top + (r?.top ?? 0), width: r?.width ?? b.width - 70, height: r?.height ?? b.height * 0.6 }; }
  resize() { this.chart?.resize(); }
  dispose() { this.ro?.disconnect(); if (this.chart) K.dispose(this.chart); this.chart = null; }
}
export function create(el, opts) { return new KlineAdapter(el, opts); }
