// sts-bench.js — benchmark operations executed in the page (shared by every host). Input is synthetic DOM events
// dispatched to the element under the pointer (MouseEvent/WheelEvent; isTrusted=false) unless the driver uses real input.
import { afterPaint, settle, perf, counters, mem, fire, nowEpoch } from './sts-core.js';

export function stats(a) {
  const d = a.filter(x => Number.isFinite(x)).sort((x, y) => x - y), n = d.length;
  if (!n) return { n: 0 };
  const q = p => d[Math.min(n - 1, Math.floor(p * n))];
  return { n, p50: q(0.5), p95: q(0.95), p99: q(0.99), max: d[n - 1], mean: d.reduce((s, x) => s + x, 0) / n };
}
/** Run fn, then wait until the library has finished drawing and a frame was presented. busy = sync + rAF callback time. */
async function measure(fn) {
  const b0 = perf.rafBusy, t0 = performance.now();
  await fn();
  const sync = performance.now() - t0;
  const frames = await settle();
  return { ms: performance.now() - t0, sync, busy: sync + (perf.rafBusy - b0), frames };
}
function pack(list) { return { presented: stats(list.map(x => x.ms)), busy: stats(list.map(x => x.busy)), sync: stats(list.map(x => x.sync)), raw: list.map(x => +x.ms.toFixed(2)) }; }

// ---------- frame monitor ----------
let fm = null;
export function framesStart() {
  const raf = window.__origRaf; const s = fm = { d: [], run: true, last: 0, lt0: perf.longTaskMs, ltn0: perf.longTasks };
  const loop = t => { if (!s.run) return; if (s.last) s.d.push(t - s.last); s.last = t; raf(loop); }; raf(loop);
}
export function framesStop() {
  if (!fm) return null; fm.run = false; const d = fm.d;
  const r = { ...stats(d), fps: d.length ? 1000 / (d.reduce((a, b) => a + b, 0) / d.length) : 0, over20: d.filter(x => x > 20).length, over34: d.filter(x => x > 34).length, over50: d.filter(x => x > 50).length, longTaskMs: perf.longTaskMs - fm.lt0, longTasks: perf.longTasks - fm.ltn0 };
  fm = null; return r;
}

function center(h) { const r = h.adapter.plotRect(); return { r, cx: r.left + r.width * 0.55, cy: r.top + r.height * 0.45 }; }

export async function interactions(h, o) {
  o = { pan: 30, zoom: 20, cross: 40, ...o };
  const { r, cx, cy } = center(h), out = {};
  // pan: one drag, measured per mousemove step
  let x = cx; const pan = [];
  fire('mousemove', x, cy); fire('mousedown', x, cy, { buttons: 1 }); await settle();
  for (let i = 0; i < o.pan + 3; i++) {
    const dir = Math.floor(i / 8) % 2 ? -1 : 1; x += dir * 25;
    const m = await measure(() => fire('mousemove', x, cy, { buttons: 1 })); if (i >= 3) pan.push(m);
  }
  fire('mouseup', x, cy); await settle();
  out.pan = pack(pan);
  // wheel zoom
  const zoom = [];
  for (let i = 0; i < o.zoom + 2; i++) { const m = await measure(() => fire('wheel', cx, cy, { deltaY: i % 2 ? 100 : -100 })); if (i >= 2) zoom.push(m); }
  out.zoom = pack(zoom);
  // crosshair / tooltip
  const cross = [];
  for (let i = 0; i < o.cross + 3; i++) { const fx = r.left + r.width * (0.1 + 0.8 * ((i * 37) % 100) / 100), fy = r.top + r.height * (0.2 + 0.6 * ((i * 7) % 10) / 10); const m = await measure(() => fire('mousemove', fx, fy)); if (i >= 3) cross.push(m); }
  fire('mouseleave', r.left - 5, cy);
  out.crosshair = pack(cross);
  return out;
}

export async function resize(h, count) {
  const el = h.el.parentElement, w0 = el.style.width, list = [];
  for (let i = 0; i < count; i++) list.push(await measure(() => { el.style.width = (i % 2 ? 100 : 82) + '%'; }));
  el.style.width = w0; await settle();
  return pack(list);
}
export async function theme(h, count) {
  const list = [];
  for (let i = 0; i < count; i++) list.push(await measure(() => h.adapter.setTheme(i % 2 === 0)));
  h.adapter.setTheme(false); await settle();
  return pack(list);
}
export async function visibility(h, count) {
  const st = h.schema.studies.find(s => s.outputs.length) ; if (!st) return null;
  const list = [];
  for (let i = 0; i < count; i++) list.push(await measure(() => h.setStudyVisible(st.id, i % 2 === 1)));
  h.setStudyVisible(st.id, true); await settle();
  return pack(list);
}

/** Drawing lifecycle with pointer input: create a trend line, drag it, select + delete it. */
export async function drawings(h, count) {
  const ad = h.adapter, { r } = center(h), create = [], move = [], del = [], steps = [];
  const kline = !!ad.ownPaging;
  for (let k = 0; k < count; k++) {
    const x1 = r.left + r.width * 0.3, y1 = r.top + r.height * (0.3 + 0.03 * (k % 5)), x2 = r.left + r.width * 0.55, y2 = r.top + r.height * (0.55 - 0.03 * (k % 5));
    const before = h.anns.size;
    const t0 = performance.now();
    ad.setTool('TrendLine');
    if (kline) { fire('mousemove', x1, y1); fire('mousedown', x1, y1, { buttons: 1 }); fire('mouseup', x1, y1); fire('click', x1, y1); }
    else { fire('mousemove', x1, y1); fire('mousedown', x1, y1, { buttons: 1 }); }
    for (let s = 1; s <= 8; s++) steps.push(await measure(() => fire('mousemove', x1 + (x2 - x1) * s / 8, y1 + (y2 - y1) * s / 8, { buttons: kline ? 0 : 1 })));
    if (kline) { fire('mousedown', x2, y2, { buttons: 1 }); fire('mouseup', x2, y2); fire('click', x2, y2); } else fire('mouseup', x2, y2);
    await settle();
    create.push({ ms: performance.now() - t0, busy: 0, sync: 0, ok: h.anns.size > before });
    // grab the middle of the line and drag it
    const mx = (x1 + x2) / 2, my = (y1 + y2) / 2; const t1 = performance.now();
    fire('mousemove', mx, my); fire('mousedown', mx, my, { buttons: 1 });
    for (let s = 1; s <= 6; s++) move.push(await measure(() => fire('mousemove', mx + s * 6, my - s * 3, { buttons: 1 })));
    fire('mouseup', mx + 36, my - 18); fire('click', mx + 36, my - 18); await settle();
    del.push(await measure(() => ad.deleteSelected()));
    void t1;
  }
  const users = [...h.anns.values()].filter(a => a.o === 'user').length;
  return { create: { ...stats(create.map(x => x.ms)), ok: create.filter(x => x.ok).length }, drawStep: pack(steps), move: pack(move), remove: pack(del), userDrawingsLeft: users };
}

/** Scroll back until n history pages were loaded; latency = request -> data rendered (includes the .NET round trip). */
export async function history(h, pages) {
  const ad = h.adapter, list = [], frames = [];
  framesStart();
  for (let k = 0; k < pages; k++) {
    const loads = counters.historyLoads, v = ad.visible(); if (!v) break;
    const w = v.to - v.from;
    const t0 = performance.now();
    ad.setVisible(ad.ownPaging ? 0 : 5, (ad.ownPaging ? 0 : 5) + w);
    const tEnd = t0 + 8000;
    while (counters.historyLoads === loads && performance.now() < tEnd) await afterPaint();
    if (counters.historyLoads === loads) { list.push({ ms: NaN, timeout: true }); break; }
    await settle();
    list.push({ ms: performance.now() - t0, start: h.store.start, n: h.store.n });
  }
  const f = framesStop();
  const ok = h.store.n > 0;
  return { load: stats(list.map(x => x.ms)), raw: list, frames: f, storeRows: h.store.n, storeStart: h.store.start, live: h.live, ok };
}

// ---------- streaming ----------
export function streamStart(h) { h.applyLat = []; h.opts.measure = true; h._t0 = { ticks: counters.ticksIn, frames: counters.tailFrames, ms: performance.now() }; framesStart(); }
export async function streamStop(h) {
  const f = framesStop(); await settle(); await new Promise(r => setTimeout(r, 300));
  const L = h.applyLat;
  return {
    frames: f, framesApplied: counters.tailFrames - h._t0.frames, ticksIn: counters.ticksIn - h._t0.ticks,
    tickToPresented: stats(L.map(x => x.presented - x.stamp)), sendToPresented: stats(L.map(x => x.presented - x.sentAt)),
    transport: stats(L.map(x => x.recv - x.sentAt)), applyToPresented: stats(L.map(x => x.presented - x.applied)),
    coalescedTicksPerFrame: stats(L.map(x => x.ticks)), stale: !!h.isStale,
  };
}
/** Continuous drag-pan for ms milliseconds (one move per frame) — run while .NET streams (combined workload). */
export async function panFor(h, ms) {
  const { cx, cy } = center(h); let x = cx; const list = []; const t0 = performance.now(); let i = 0;
  fire('mousemove', x, cy); fire('mousedown', x, cy, { buttons: 1 });
  while (performance.now() - t0 < ms) { x += (Math.floor(i++ / 15) % 2 ? -1 : 1) * 12; list.push(await measure(() => fire('mousemove', x, cy, { buttons: 1 }))); }
  fire('mouseup', x, cy); await settle();
  return pack(list);
}
export async function zoomFor(h, ms) {
  const { cx, cy } = center(h); const list = []; const t0 = performance.now(); let i = 0;
  while (performance.now() - t0 < ms) list.push(await measure(() => fire('wheel', cx, cy, { deltaY: i++ % 2 ? 60 : -60 })));
  return pack(list);
}
export async function resizeFor(h, ms) {
  const el = h.el.parentElement, w0 = el.style.width, list = []; const t0 = performance.now(); let i = 0;
  while (performance.now() - t0 < ms) list.push(await measure(() => { el.style.width = (i++ % 2 ? 100 : 85) + '%'; }));
  el.style.width = w0; await settle();
  return pack(list);
}
export async function drawFor(h, ms) {
  const t0 = performance.now(); const out = [];
  while (performance.now() - t0 < ms) out.push(await drawings(h, 1));
  return { cycles: out.length, move: stats(out.flatMap(o => o.move.raw)), step: stats(out.flatMap(o => o.drawStep.raw)) };
}
// ---------- transfer strategies (same window, three encodings) ----------
export function xferBinary(u8) { const t0 = performance.now(); const b = u8 instanceof Uint8Array ? u8 : new Uint8Array(u8); const hdr = new DataView(b.buffer, b.byteOffset, 64); const n = hdr.getInt32(8, true), nc = hdr.getInt32(12, true); let cols = [], copied = false; let buf = b.buffer, off = b.byteOffset + 64; if (off % 8) { buf = b.slice(64).buffer; off = 0; copied = true; } for (let i = 0; i < nc; i++) cols.push(new Float64Array(buf, off + i * n * 8, n)); return { ms: performance.now() - t0, n, copied, check: cols[nc - 1][n - 1] }; }
export function xferJsonColumns(s) { const t0 = performance.now(); const o = JSON.parse(s); const cols = o.c.map(a => Float64Array.from(a, v => v === null ? NaN : v)); return { ms: performance.now() - t0, n: cols[0].length, chars: s.length }; }
export function xferJsonObjects(s) { const t0 = performance.now(); const a = JSON.parse(s); return { ms: performance.now() - t0, n: a.length, chars: s.length }; }
export function xferArrays(cols) { const t0 = performance.now(); const t = cols.map(a => Float64Array.from(a, v => v === null ? NaN : v)); return { ms: performance.now() - t0, n: t[0].length }; }
export function wire() { return { ws: window.__ws ? window.__ws.inBytes : null, ipc: window.__ipc ? window.__ipc.inBytes : null }; }
export async function timed(h, fn, ...args) { const m = await measure(() => h[fn](...args)); return m.ms; }
export async function paint() { const t0 = performance.now(); await settle(); return performance.now() - t0; }
export function memory() { return { ...mem(), wsIn: window.__ws?.inBytes ?? null, wsOut: window.__ws?.outBytes ?? null, wsInMsgs: window.__ws?.inMsgs ?? null, ipcIn: window.__ipc?.inBytes ?? null, ipcOut: window.__ipc?.outBytes ?? null, ipcInMsgs: window.__ipc?.inMsgs ?? null, ipcOutMsgs: window.__ipc?.outMsgs ?? null, counters: { ...counters, historyMs: undefined }, perf: { ...perf } }; }
export function annCheck(h, id) { const a = h.anns.get(id); return a ? { present: true, t1: a.t1, p1: a.p1, i1: a.i1, idxNow: h.indexOf(a.t1), storeStart: h.store.start, storeEnd: h.store.end, library: h.adapter.annInfo?.(a) } : { present: false }; }
export function checksum(h) { return h.checksum(50); }
export function env() { return { ua: navigator.userAgent, dpr: devicePixelRatio, w: innerWidth, h: innerHeight, perfMemory: !!performance.memory }; }
export function setTitle(t) { document.title = t; }
export async function sleep(ms) { await new Promise(r => setTimeout(r, ms)); }
