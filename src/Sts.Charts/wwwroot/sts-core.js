// sts-core.js — library-independent chart client: binary frame decoding, the windowed columnar store, history
// paging, annotation state and instrumentation. Each library adapter (lwc.js, uplot.js, kline.js) renders from it.
export const HDR = 64;
export const K = { Load: 1, Prepend: 2, Tail: 3, AppendAfter: 4, ReplaceCols: 5 };

export const counters = { framesIn: 0, bytesIn: 0, interopCallsIn: 0, alignedViews: 0, alignCopies: 0, storeReallocs: 0, decodeMs: 0, storeMs: 0, adapterMs: 0, ticksIn: 0, tailFrames: 0, historyLoads: 0, historyMs: [] };

export const LIMITS = { maxRows: 4_000_000, maxCols: 512, maxPayload: 256 << 20 };
const FLAG_DEFLATE = 1, FLAG_SHUFFLED = 2, FLAG_TIMEDELTA = 4;

/** Validate a frame header (format v2). Throws on anything malformed; never trusts sizes from the wire. */
export function header(u8) {
  if (!(u8 instanceof Uint8Array)) u8 = new Uint8Array(u8.buffer ?? u8, u8.byteOffset ?? 0, u8.byteLength);
  if (u8.byteLength < HDR) throw new Error('frame: shorter than header');
  const dv = new DataView(u8.buffer, u8.byteOffset, HDR);
  if (dv.getInt32(0, true) !== 0x31535453) throw new Error('frame: bad magic');
  const version = dv.getUint16(44, true), flags = dv.getUint16(46, true);
  if (version !== 2) throw new Error('frame: unsupported version ' + version);
  if (flags & ~(FLAG_DEFLATE | FLAG_SHUFFLED | FLAG_TIMEDELTA)) throw new Error('frame: unknown flags');
  const f = { u8, version, flags, kind: dv.getInt32(4, true), n: dv.getInt32(8, true), nc: dv.getInt32(12, true), start: dv.getInt32(16, true), total: dv.getInt32(20, true),
    seq: dv.getInt32(24, true), ticks: dv.getInt32(28, true), keepLo: dv.getInt32(32, true), keepHi: dv.getInt32(36, true), colOffset: dv.getInt32(40, true),
    stamp: dv.getFloat64(48, true), sentAt: dv.getFloat64(56, true), bytes: u8.byteLength, copied: false, cols: [] };
  if (f.kind < 1 || f.kind > 5) throw new Error('frame: bad kind');
  if (f.n < 0 || f.nc < 0 || f.n > LIMITS.maxRows || f.nc > LIMITS.maxCols) throw new Error('frame: bad dimensions');
  if (f.start < 0 || f.total < 0 || f.keepLo < -1 || f.keepHi < -1 || f.colOffset < 0) throw new Error('frame: bad header field');
  f.payload = f.n * f.nc * 8;   // ≤ 4e6 × 512 × 8 < 2^53: exact
  if (f.payload > LIMITS.maxPayload) throw new Error('frame: payload too large');
  if (!(flags & FLAG_DEFLATE) && u8.byteLength !== HDR + f.payload) throw new Error('frame: length mismatch');
  return f;
}
function views(f, buf, base) { for (let i = 0; i < f.nc; i++) f.cols.push(new Float64Array(buf, base + i * f.n * 8, f.n)); return f; }

/** Decode an uncompressed frame. Columns are Float64Array VIEWS over the received buffer when it is 8-byte aligned (no copy). */
export function decode(u8) {
  const t0 = performance.now();
  const f = header(u8); u8 = f.u8;
  if (f.flags & FLAG_DEFLATE) throw new Error('frame: compressed frame needs decodeAsync');
  let buf = u8.buffer, base = u8.byteOffset + HDR;
  if (base % 8 !== 0) { buf = u8.slice(HDR).buffer; base = 0; f.copied = true; counters.alignCopies++; } else counters.alignedViews++;
  views(f, buf, base);
  counters.framesIn++; counters.bytesIn += u8.byteLength; counters.decodeMs += performance.now() - t0;
  return f;
}

/** Decode any frame; compressed frames use the browser's native DecompressionStream('deflate-raw') with a hard size limit. */
export async function decodeAsync(u8) {
  const f = header(u8); if (!(f.flags & FLAG_DEFLATE)) return decode(f.u8);
  const t0 = performance.now();
  const out = new Uint8Array(f.payload); let got = 0;
  const reader = new Blob([f.u8.subarray(HDR)]).stream().pipeThrough(new DecompressionStream('deflate-raw')).getReader();
  for (;;) {
    const { done, value } = await reader.read(); if (done) break;
    if (got + value.byteLength > f.payload) { reader.cancel(); throw new Error('frame: decompressed size exceeds header'); }
    out.set(value, got); got += value.byteLength;
  }
  if (got !== f.payload) throw new Error('frame: decompressed size mismatch');
  let bytes = out;
  if (f.flags & FLAG_SHUFFLED) { bytes = new Uint8Array(f.payload); unshuffle(out, bytes, f.n, f.nc); }
  views(f, bytes.buffer, 0);
  if (f.flags & FLAG_TIMEDELTA) { const t = f.cols[0]; let acc = 0; for (let i = 0; i < f.n; i++) { acc += t[i]; t[i] = acc; } }
  counters.framesIn++; counters.bytesIn += f.u8.byteLength; counters.inflatedBytes = (counters.inflatedBytes || 0) + f.payload;
  counters.decodeMs += performance.now() - t0;
  return f;
}
export function unshuffle(src, dst, n, nc) {
  for (let c = 0; c < nc; c++) { const s0 = c * n * 8; for (let b = 0; b < 8; b++) { const p = s0 + b * n; for (let i = 0; i < n; i++) dst[s0 + i * 8 + b] = src[p + i]; } }
}

/** Windowed columnar store: one Float64Array per column with head/tail headroom. col 0 = time (s), 1..5 = OHLCV, 6.. = outputs.
 *  start = global bar index of row 0 (the full history stays in .NET). */
export class Store {
  constructor() { this.cols = []; this.cap = 0; this.off = 0; this.n = 0; this.start = 0; this.total = 0; }
  get nc() { return this.cols.length; }
  get end() { return this.start + this.n; }
  col(c) { return this.cols[c].subarray(this.off, this.off + this.n); }
  at(c, i) { return this.cols[c][this.off + i]; }
  _realloc(front, back) {
    const cap = front + this.n + back;
    this.cols = this.cols.map(a => { const b = new Float64Array(cap); b.set(a.subarray(this.off, this.off + this.n), front); return b; });
    this.off = front; this.cap = cap; counters.storeReallocs++;
  }
  load(f) {
    const n = f.n, front = Math.max(256, n >> 3), back = Math.max(1024, n >> 3);
    this.cap = front + n + back; this.off = front; this.n = n; this.start = f.start; this.total = f.total;
    this.cols = f.cols.map(c => { const b = new Float64Array(this.cap); b.set(c, front); return b; });
  }
  prepend(f) {
    if (this.off < f.n) this._realloc(f.n + Math.max(256, f.n), Math.max(1024, this.cap - this.off - this.n));
    this.off -= f.n; this.n += f.n; this.start -= f.n;
    for (let c = 0; c < f.nc; c++) this.cols[c].set(f.cols[c], this.off);
    this.total = f.total; return this.keep(f.keepLo, f.keepHi);
  }
  appendAfter(f) {
    if (this.cap - this.off - this.n < f.n) this._realloc(this.off, f.n + Math.max(1024, f.n));
    for (let c = 0; c < f.nc; c++) this.cols[c].set(f.cols[c], this.off + this.n);
    this.n += f.n; this.total = f.total; return this.keep(f.keepLo, f.keepHi);
  }
  /** Trim to [lo, hi) global; returns {left, right} rows evicted. */
  keep(lo, hi) {
    let left = 0, right = 0;
    if (lo >= 0 && lo > this.start) { left = lo - this.start; this.off += left; this.n -= left; this.start = lo; }
    if (hi >= 0 && hi < this.end) { right = this.end - hi; this.n -= right; }
    return { left, right };
  }
  /** Replace rows from f.start and append beyond the end (forming bar updates + new bars). */
  tail(f) {
    const first = f.start - this.start, newEnd = first + f.n;
    if (first < 0) throw new Error('tail before window');
    if (newEnd > this.n && this.cap - this.off < newEnd) this._realloc(this.off, newEnd - this.n + Math.max(1024, this.n >> 3));
    for (let c = 0; c < f.nc; c++) this.cols[c].set(f.cols[c], this.off + first);
    const appended = Math.max(0, newEnd - this.n);
    this.n = Math.max(this.n, newEnd); this.total = f.total;
    return { first, appended };
  }
  replaceCols(f) {
    const first = f.start - this.start;
    for (let i = 0; i < f.nc; i++) {
      const c = f.colOffset + i;
      if (c >= this.cols.length) this.cols.push(new Float64Array(this.cap));
      const src = f.cols[i], from = Math.max(0, -first), to = Math.min(src.length, this.n - first);
      if (to > from) this.cols[c].set(src.subarray(from, to), this.off + first + from);
    }
  }
  removeCols(from, count) { this.cols.splice(from, count); }
  /** Local row index of the bar at or before time t (binary search over the time column). */
  indexOfTime(t) {
    const T = this.cols[0]; let lo = this.off, hi = this.off + this.n - 1;
    if (this.n === 0) return -1;
    if (t < T[lo]) return -1;
    while (lo < hi) { const m = (lo + hi + 1) >> 1; if (T[m] <= t) lo = m; else hi = m - 1; }
    return lo - this.off;
  }
}

/** Column layout from the schema: col index of each output (time=0, OHLCV=1..5). */
export function layout(studies) {
  let c = 6; const outs = [];
  for (const s of studies) for (const o of s.outputs) { outs.push({ ...o, study: s.id, studyVisible: s.visible, col: c }); c += o.cols; }
  const panes = ['price'];
  for (const o of outs) if (!panes.includes(o.pane)) panes.push(o.pane);
  return { outs, panes, ncols: c };
}

// ---------------- instrumentation ----------------
export const perf = { rafBusy: 0, rafCalls: 0, paintTimeouts: 0, longTaskMs: 0, longTasks: 0 };
let rafWrapped = false;
/** Wrap requestAnimationFrame to measure time spent in rendering callbacks (library draw work). */
export function wrapRaf() {
  if (rafWrapped) return; rafWrapped = true;
  const orig = window.requestAnimationFrame.bind(window), origCancel = window.cancelAnimationFrame.bind(window), live = new Set();
  perf.pending = 0;
  window.requestAnimationFrame = cb => {
    const id = orig(ts => { if (live.delete(id)) perf.pending--; const s = performance.now(); try { cb(ts); } finally { perf.rafBusy += performance.now() - s; perf.rafCalls++; } });
    live.add(id); perf.pending++; return id;
  };
  window.cancelAnimationFrame = id => { if (live.delete(id)) perf.pending--; origCancel(id); };
  window.__origRaf = orig;
  try {
    new PerformanceObserver(l => { for (const e of l.getEntries()) { perf.longTaskMs += e.duration; perf.longTasks++; } }).observe({ type: 'longtask', buffered: false });
  } catch { }
}
/** Resolves after the next frame has been produced (rAF + post-frame task): best available presented-frame proxy. */
export function afterPaint() {
  const raf = window.__origRaf || window.requestAnimationFrame;
  return new Promise(resolve => {
    let done = false; const fin = () => { if (!done) { done = true; resolve(); } };
    raf(() => { const ch = new MessageChannel(); ch.port1.onmessage = fin; ch.port2.postMessage(0); });
    setTimeout(() => { if (!done) { perf.paintTimeouts++; fin(); } }, 2000);
  });
}
/** Wait until the library has no pending animation-frame work, then one more presented frame (max ~10 frames). */
export async function settle() { for (let k = 0; k < 10; k++) { await afterPaint(); if (!perf.pending) return k + 1; } return -1; }
export function nowEpoch() { return performance.timeOrigin + performance.now(); }
export function mem() {
  const m = performance.memory;
  return { jsHeapUsed: m ? m.usedJSHeapSize : null, jsHeapTotal: m ? m.totalJSHeapSize : null, dom: document.getElementsByTagName('*').length };
}

// ---------------- the chart host (one per chart component) ----------------
export class ChartHost {
  constructor(el, adapter, dotnet, opts) {
    this.el = el; this.adapter = adapter; this.dotnet = dotnet; this.opts = opts || {};
    this.store = new Store(); this.anns = new Map(); this.schema = null; this.lay = null;
    this.loading = false; this.live = true; this.chunks = []; this.chunkBytes = 0;
    this.applyLat = []; this.frameLog = []; this.disposed = false; this.lastView = null;
    this.streamHz = 0; this.lastFrameAt = 0; this.minSeq = 0;
    adapter.attach(this);
    this.badge = document.createElement('div'); this.badge.className = 'sts-stale'; this.badge.style.display = 'none'; el.appendChild(this.badge);
    this.staleTimer = setInterval(() => this._stale(), 1000);
  }
  /** .NET tells the chart what update rate to expect; staleness is then judged locally (no server needed). */
  setStreaming(hz) { this.streamHz = hz; this.lastFrameAt = performance.now(); }
  _stale() {
    if (this.disposed) return;
    const modal = document.getElementById('components-reconnect-modal');
    const down = !!modal && (modal.classList.contains('components-reconnect-show') || modal.classList.contains('components-reconnect-retrying') || modal.classList.contains('components-reconnect-failed') || (modal.open === true));
    const age = performance.now() - this.lastFrameAt, limit = this.streamHz > 0 ? Math.max(3000, 3000 / this.streamHz) : Infinity;
    const stale = down || age > limit;
    this.isStale = stale;
    this.badge.style.display = stale ? '' : 'none';
    if (stale) this.badge.textContent = (down ? 'DISCONNECTED · ' : 'STALE · ') + 'last update ' + Math.round(age / 1000) + 's ago';
  }
  // chunked load (large histories): loadBegin/loadChunk*/loadEnd
  loadBegin() { counters.interopCallsIn++; this.chunks = []; this.chunkBytes = 0; }
  loadChunk(u8) { counters.interopCallsIn++; this.chunks.push(u8); this.chunkBytes += u8.byteLength; }
  /** Whole window in one call (frames up to 1 MiB). */
  loadOne(u8, schemaJson, annsJson, visibleBars) { this.chunks = [u8]; this.chunkBytes = u8.byteLength; return this.loadEnd(schemaJson, annsJson, visibleBars, null); }
  async loadEnd(schemaJson, annsJson, visibleBars, view) {
    counters.interopCallsIn++;
    let u8 = this.chunks[0];
    if (this.chunks.length > 1) { u8 = new Uint8Array(this.chunkBytes); let o = 0; for (const c of this.chunks) { u8.set(c, o); o += c.byteLength; } }
    this.chunks = [];
    const t0 = performance.now();
    const f = await decodeAsync(u8); this.minSeq = f.seq;
    this.schema = JSON.parse(schemaJson); this.lay = layout(this.schema.studies);
    const t1 = performance.now();
    this.store.load(f); counters.storeMs += performance.now() - t1;
    this.live = this.store.end >= f.total;
    this.anns.clear(); for (const a of JSON.parse(annsJson)) this.anns.set(a.id, a);
    const t2 = performance.now();
    this.ready = false;
    await this.adapter.load(visibleBars, view);
    counters.adapterMs += performance.now() - t2;
    this.ready = true;
    this.notifyState();
    return { decodeAndStoreMs: t2 - t0, adapterMs: performance.now() - t2, copied: f.copied, bytes: f.bytes };
  }
  /** Streaming / replace frame (+ optional annotation changes). */
  frame(u8, annsJson) {
    counters.interopCallsIn++;
    const recv = nowEpoch(); this.lastFrameAt = performance.now();
    if (u8 && (header(u8).flags & FLAG_DEFLATE || header(u8).kind === K.Prepend)) return this._historyFrame(u8, annsJson);
    if (u8) {
      const f = decode(u8);
      if (f.seq <= this.minSeq) { counters.staleFramesIgnored = (counters.staleFramesIgnored || 0) + 1; return; }
      const t1 = performance.now();
      if (f.kind === K.Tail) {
        if (f.start < this.store.start || f.start > this.store.end) { this.frameLog.push({ seq: f.seq, dropped: 'outside window' }); }
        else {
          const r = this.store.tail(f); counters.storeMs += performance.now() - t1;
          counters.tailFrames++; counters.ticksIn += f.ticks;
          const t2 = performance.now(); this.adapter.tail(r.first, r.appended); counters.adapterMs += performance.now() - t2;
          if (this.opts.measure) this._measureApply(f, recv);
        }
      } else if (f.kind === K.ReplaceCols) {
        this.store.replaceCols(f); this.adapter.columnsChanged();
      }
    }
    if (annsJson) this.applyAnns(JSON.parse(annsJson));
  }
  /** Server-pushed history (progressive loading) or compressed replace-columns frame. */
  async _historyFrame(u8, annsJson) {
    const f = await decodeAsync(u8);
    if (f.seq <= this.minSeq) { counters.staleFramesIgnored = (counters.staleFramesIgnored || 0) + 1; return; }
    if (f.kind === K.Prepend) {
      if (f.start + f.n !== this.store.start) { counters.droppedHistory = (counters.droppedHistory || 0) + 1; return; }   // superseded window
      const ev = this.store.prepend(f); this.adapter.prepended(f.n, ev); counters.historyLoads++;
      if (this.adapter.historyPushed) this.adapter.historyPushed(f.n);
    } else if (f.kind === K.ReplaceCols) { this.store.replaceCols(f); this.adapter.columnsChanged(); }
    if (annsJson) this.applyAnns(JSON.parse(annsJson));
    this.notifyState();
  }
  _measureApply(f, recv) {
    const rec = { seq: f.seq, ticks: f.ticks, stamp: f.stamp, sentAt: f.sentAt, recv, applied: nowEpoch() };
    afterPaint().then(() => { rec.presented = nowEpoch(); if (this.applyLat.length < 20000) this.applyLat.push(rec); });
  }
  applyAnns(changes) {
    for (const ch of changes) { if (ch.rm) this.anns.delete(ch.id); else this.anns.set(ch.id, ch); }
    this.adapter.annotationsChanged(changes);
  }
  applyAnnsJson(json) { this.applyAnns(JSON.parse(json)); }
  setStudies(schemaJson) { this.schema = JSON.parse(schemaJson); this.lay = layout(this.schema.studies); }
  async addStudies(studiesJson, u8, annsJson) {
    counters.interopCallsIn++;
    const f = await decodeAsync(u8);
    const add = JSON.parse(studiesJson);
    this.schema.studies.push(...add); this.lay = layout(this.schema.studies);
    this.store.replaceCols(f);
    if (annsJson) for (const a of JSON.parse(annsJson)) { if (a.rm) this.anns.delete(a.id); else this.anns.set(a.id, a); }
    this.adapter.studiesChanged();
  }
  /** ids: the study and any dependent studies .NET removed with it (e.g. RSI + its divergence study). */
  removeStudies(idsJson, annsJson) {
    counters.interopCallsIn++;
    const ids = JSON.parse(idsJson);
    const keep = this.schema.studies.filter(s => !ids.includes(s.id));
    const lay = this.lay; const removedCols = [];
    for (const o of lay.outs) if (ids.includes(o.study)) for (let k = 0; k < o.cols; k++) removedCols.push(o.col + k);
    for (const c of removedCols.sort((a, b) => b - a)) this.store.removeCols(c, 1);
    this.schema.studies = keep; this.lay = layout(keep);
    if (annsJson) for (const a of JSON.parse(annsJson)) { if (a.rm) this.anns.delete(a.id); else this.anns.set(a.id, a); }
    this.adapter.studiesChanged();
  }
  setStudyVisible(id, v) { const s = this.schema.studies.find(x => x.id === id); if (s) s.visible = v; this.lay = layout(this.schema.studies); this.adapter.visibilityChanged(id, v); }

  // ---------- history paging (called by adapters on visible-range changes; local indices) ----------
  viewChanged(from, to) {
    this.lastView = { from, to };
    if (!this.ready || this.loading || this.disposed || !this.schema || this.adapter.ownPaging) return;
    const vis = Math.max(10, to - from);
    if (this.schema.window > 0 && vis > this.schema.window * 0.6) return;   // zoomed out beyond what the window can hold
    const margin = Math.max(Math.min(vis, 1000), 150), chunk = Math.max(1000, Math.min(5000, Math.round(vis * 4)));
    if (from < margin && this.store.start > 0) this._page('before', chunk, to).catch(e => console.error('history', e));
    else if (!this.live && to > this.store.n - margin) this._page('after', chunk, from).catch(e => console.error('history', e));
  }
  async _page(dir, count, edge) {
    this.loading = true; const t0 = performance.now();
    try {
      const u8 = await this.dotnet.invokeMethodAsync(dir === 'before' ? 'LoadBefore' : 'LoadAfter', Math.round(count), Math.round(this.store.start + edge));
      if (this.disposed) return;
      const f = await decodeAsync(u8);
      if (f.kind === K.Prepend) { const ev = this.store.prepend(f); this.live = this.store.end >= this.store.total; this.adapter.prepended(f.n, ev); }
      else { const ev = this.store.appendAfter(f); this.live = this.store.end >= this.store.total; this.adapter.appended(f.n, ev); }
      counters.historyLoads++; counters.historyMs.push(performance.now() - t0);
      this.notifyState();
    } finally { this.loading = false; }
  }
  /** Older history on demand for adapters that page themselves (KLineChart DataLoader). Never evicts. Returns rows added. */
  async pageBefore(count) {
    if (this.store.start <= 0) return 0;
    const t0 = performance.now();
    const u8 = await this.dotnet.invokeMethodAsync('LoadBefore', Math.round(count), 2147483000);
    const f = await decodeAsync(u8); this.store.prepend(f);
    counters.historyLoads++; counters.historyMs.push(performance.now() - t0);
    this.notifyState();
    return f.n;
  }
  /** Reconnect: replace the window with .NET's current state, keep the user's viewport, ignore older in-flight frames. */
  async resync(u8, annsJson) {
    counters.interopCallsIn++; counters.resyncs = (counters.resyncs || 0) + 1;
    const view = this.adapter.visible?.(); const startBefore = this.store.start;
    const f = await decodeAsync(u8); this.minSeq = f.seq; this.store.load(f); this.live = this.store.end >= f.total; this.lastFrameAt = performance.now();
    this.anns.clear(); for (const a of JSON.parse(annsJson)) this.anns.set(a.id, a);
    const shift = startBefore - this.store.start;
    this.ready = false;
    await this.adapter.load(view ? (view.to - view.from) : 200, view ? { from: view.from + shift, to: view.to + shift } : null);
    this.ready = true; this.notifyState();
  }
  /** .NET re-centered the window (go to date / jump to latest): full reload keeping the schema. */
  async reload(u8, annsJson, focusTime, visibleBars) {
    counters.interopCallsIn++;
    const f = await decodeAsync(u8); this.minSeq = f.seq; this.store.load(f); this.live = this.store.end >= f.total;
    if (annsJson) { this.anns.clear(); for (const a of JSON.parse(annsJson)) this.anns.set(a.id, a); }
    this.ready = false;
    return Promise.resolve(this.adapter.load(visibleBars, null, focusTime)).then(() => { this.ready = true; this.notifyState(); });
  }
  notifyState() { this.dotnet.invokeMethodAsync('WindowState', this.live, this.store.start, this.store.n, this.store.total).catch(() => { }); }

  // ---------- user drawings (validated by .NET; the chart already shows them) ----------
  userDrawing(a) { this.anns.set(a.id, a); this.dotnet.invokeMethodAsync('UserDrawing', a.id, a.k, a.pane, a.t1, a.p1, a.t2, a.p2, a.c).catch(() => { }); }
  /** Round trip used by the remote test: persist a drawing and wait for the server's acknowledgement. */
  async userDrawingAck(id) { const t = this.store.at(0, this.store.n - 20); await this.dotnet.invokeMethodAsync('UserDrawing', id, 'HLine', 'price', t, this.store.at(4, this.store.n - 1), t, 0, '#888888'); }
  userDrawingRemoved(id) { this.anns.delete(id); this.dotnet.invokeMethodAsync('UserDrawingRemoved', id).catch(() => { }); }
  /** time (s) of a global bar index (extrapolated outside the window from the bar interval) */
  timeOf(gi) {
    const s = this.store, i = Math.round(gi) - s.start;
    if (i >= 0 && i < s.n) return s.at(0, i);
    const bs = this.schema?.barSeconds || 300;
    return i < 0 ? s.at(0, 0) + i * bs : s.at(0, s.n - 1) + (i - s.n + 1) * bs;
  }
  /** global index of a time inside the window, else -1 */
  indexOf(t) { const i = this.store.indexOfTime(t); return i < 0 ? -1 : i + this.store.start; }

  checksum(tailBars = 50) {
    const s = this.store; let all = 0, tail = 0;
    for (let i = 0; i < s.n; i++) {
      let r = s.at(0, i) * 1e-9;
      for (let c = 1; c < s.nc; c++) { const v = s.at(c, i); if (Number.isFinite(v)) r += v * (1 + ((c - 1) % 7) * 0.01); }
      all += r; if (i >= s.n - tailBars) tail += r;
    }
    return { all, tail, lo: s.start, hi: s.end, n: s.n };
  }
  dispose() { this.disposed = true; clearInterval(this.staleTimer); try { this.adapter.dispose(); } catch { } this.badge?.remove(); }
}

// ---------------- synthetic input (programmatic; identified as such in results) ----------------
export function fire(type, x, y, extra) {
  const target = document.elementFromPoint(x, y) || document.body;
  const init = { bubbles: true, cancelable: true, composed: true, clientX: x, clientY: y, screenX: x, screenY: y, view: window, button: 0, buttons: type === 'mouseup' ? 0 : (extra?.buttons ?? 0), ...extra };
  const ev = type === 'wheel' ? new WheelEvent('wheel', { ...init, deltaMode: 0 }) : new MouseEvent(type, init);
  target.dispatchEvent(ev);
  return target;
}
