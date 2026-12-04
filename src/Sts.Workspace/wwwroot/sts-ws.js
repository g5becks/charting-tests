import { afterPaint, fire } from '../Sts.Charts/sts-core.js';
// Workspace page helpers: resizable grid tracks (no docking dependency), per-window display facts, chart presentation checks.
let raf = [], rafLast = 0, rafOn = false;
function rafLoop(t) { if (rafLast) { raf.push(t - rafLast); if (raf.length > 600) raf.splice(0, raf.length - 600); } rafLast = t; requestAnimationFrame(rafLoop); }
function ensureRaf() { if (!rafOn) { rafOn = true; requestAnimationFrame(rafLoop); } }
const median = a => { if (!a.length) return null; const s = [...a].sort((x, y) => x - y); return s[s.length >> 1]; };
const pct = (a, p) => { if (!a.length) return null; const s = [...a].sort((x, y) => x - y); return s[Math.min(s.length - 1, Math.floor(s.length * p))]; };

export function initSplit(grid, dotnet, cols, rows) {
  ensureRaf();
  const fr = (n, cur) => cur && cur.length === n ? cur.slice() : Array(n).fill(1);
  let cf = fr(cols, grid._cf), rf = fr(rows, grid._rf); grid._cf = cf; grid._rf = rf;
  const apply = () => { grid.style.gridTemplateColumns = cf.map(x => x + 'fr').join(' '); grid.style.gridTemplateRows = rf.map(x => x + 'fr').join(' '); };
  grid.querySelectorAll(':scope > .ws-gutter').forEach(g => g.remove());
  const mk = (axis, i) => {
    const g = document.createElement('div'); g.className = 'ws-gutter ws-gutter-' + axis; grid.appendChild(g);
    const place = () => { const r = grid.getBoundingClientRect(), a = axis === 'v' ? cf : rf, tot = a.reduce((s, x) => s + x, 0), len = axis === 'v' ? r.width : r.height; const pos = a.slice(0, i + 1).reduce((s, x) => s + x, 0) / tot * len; if (axis === 'v') { g.style.left = (pos - 3) + 'px'; } else { g.style.top = (pos - 3) + 'px'; } };
    g._place = place; place();
    g.onpointerdown = e => {
      g.setPointerCapture(e.pointerId); const r = grid.getBoundingClientRect(), a = axis === 'v' ? cf : rf, len = axis === 'v' ? r.width : r.height; const tot = a.reduce((s, x) => s + x, 0);
      const start = axis === 'v' ? e.clientX : e.clientY, a0 = a[i], a1 = a[i + 1];
      g.onpointermove = ev => { const d = ((axis === 'v' ? ev.clientX : ev.clientY) - start) / len * tot; const lo = 0.15 * tot / a.length; a[i] = Math.max(lo, a0 + d); a[i + 1] = Math.max(lo, a1 - d); apply(); grid.querySelectorAll(':scope > .ws-gutter').forEach(x => x._place()); };
      g.onpointerup = () => { g.onpointermove = null; dotnet.invokeMethodAsync('SplitChanged', cf, rf).catch(() => { }); };
    };
  };
  for (let i = 0; i < cols - 1; i++) mk('v', i);
  for (let i = 0; i < rows - 1; i++) mk('h', i);
  apply();
  if (!grid._ro) { grid._ro = new ResizeObserver(() => grid.querySelectorAll(':scope > .ws-gutter').forEach(x => x._place())); grid._ro.observe(grid); }
}
export function setFr(grid, cf, rf) { grid._cf = cf; grid._rf = rf; }

const prev = new WeakMap();
function chartState(h) {
  const n = h.store?.n ?? 0; const close = n ? h.store.at(4, n - 1) : null; const time = n ? h.store.at(0, n - 1) : null;
  let shown = null; try { const l = h.adapter?.chart?.getDataList?.(); const last = l && l[l.length - 1]; shown = last ? { close: last.close, time: last.timestamp } : null; } catch { }
  return { n, close, time, shownClose: shown?.close ?? null, shownTime: shown?.time ?? null };
}
/** One report per second per window: display facts + per-chart "is it still updating and does the chart show the store's last bar". */
export function report(hosts) {
  ensureRaf();
  const charts = hosts.map(h => { if (!h) return null; const s = chartState(h); const p = prev.get(h); s.changed = !!p && (p.close !== s.close || p.n !== s.n); s.presentedMatch = s.shownClose === null ? null : Math.abs(s.shownClose - s.close) < 1e-9; prev.set(h, s); return s; });
  const canv = [...document.querySelectorAll('canvas')]; const backing = canv.reduce((s, c) => s + c.width * c.height, 0);
  return { dpr: devicePixelRatio, w: innerWidth, h: innerHeight, screenX, screenY, visible: document.visibilityState, focus: document.hasFocus(), rafHz: raf.length > 10 ? 1000 / median(raf.slice(-120)) : null,
    canvases: canv.length, backingPixels: backing, charts, jsHeap: performance.memory ? performance.memory.usedJSHeapSize : null, ws: window.__ws ? { in: window.__ws.inBytes, msgs: window.__ws.inMsgs } : null };
}

// ---------- multi-window benchmark ----------
let mw = null;
export function mwStart(hosts) {
  ensureRaf();
  for (const h of hosts) { h.applyLat = []; h.opts.measure = true; }
  mw = { t0: performance.now(), frames: [], last: performance.now(), checks: 0, mismatch: hosts.map(() => 0), consec: hosts.map(() => 0), stuck: hosts.map(() => 0), lastSeen: hosts.map(() => null), changes: hosts.map(() => 0), long: 0, hosts };
  const loop = t => { if (!mw) return; mw.frames.push(t - mw.last); mw.last = t; requestAnimationFrame(loop); };
  requestAnimationFrame(loop);
  mw.timer = setInterval(() => {   // presentation check: what KLineChart holds for the last bar == what the store received
    mw.checks++;
    hosts.forEach((h, i) => { const s = chartState(h); const bad = s.shownClose !== null && Math.abs(s.shownClose - s.close) > 1e-9; mw.consec[i] = bad ? mw.consec[i] + 1 : 0; if (mw.consec[i] >= 2) mw.mismatch[i]++;
      const key = s.n + ':' + s.close; if (mw.lastSeen[i] === key) mw.stuck[i]++; else mw.changes[i]++; mw.lastSeen[i] = key; });
  }, 250);
  if (typeof PerformanceObserver !== 'undefined') try { mw.po = new PerformanceObserver(l => { for (const e of l.getEntries()) if (e.duration > 50) mw.long++; }); mw.po.observe({ type: 'longtask', buffered: false }); } catch { }
}
export function mwStop() {
  if (!mw) return null; const m = mw; mw = null; clearInterval(m.timer); m.po?.disconnect();
  const st = a => ({ n: a.length, p50: pct(a, .5), p95: pct(a, .95), p99: pct(a, .99), max: a.length ? Math.max(...a) : null });
  const ft = m.frames.slice(5);
  const charts = m.hosts.map((h, i) => { const L = h.applyLat || []; return { applied: L.length, tickToPresented: st(L.filter(x => x.presented).map(x => x.presented - x.stamp)), mismatchChecks: m.mismatch[i], changes: m.changes[i], unchangedChecks: m.stuck[i], ...chartState(h) }; });
  const canv = [...document.querySelectorAll('canvas')];
  return { secs: (performance.now() - m.t0) / 1000, checks: m.checks, frameMs: st(ft), framesOver20ms: ft.filter(x => x > 20).length, framesOver33ms: ft.filter(x => x > 33.4).length, framesOver50ms: ft.filter(x => x > 50).length, longTasks: m.long,
    rafHz: ft.length ? 1000 / pct(ft, .5) : null, dpr: devicePixelRatio, w: innerWidth, h: innerHeight, canvases: canv.length, backingPixels: canv.reduce((s, c) => s + c.width * c.height, 0),
    jsHeap: performance.memory ? performance.memory.usedJSHeapSize : null, visible: document.visibilityState, charts };
}
export function setTitle(t) { document.title = t; }

/** Interaction latency that stays valid while charts stream: input event -> the next presented frame (rAF + post-frame
 *  task). sync = handler time inside the event dispatch. (sts-bench's settle()-based metric waits for the library to be
 *  idle, which never happens during streaming, and caps at 10 frames.) */
export async function interactFor(h, kind, ms) {
  const r = h.adapter.plotRect(); const cx = r.left + r.width * 0.55, cy = r.top + r.height * 0.45;
  const lat = [], sync = []; const t0 = performance.now(); let i = 0, x = cx;
  if (kind === 'pan') { fire('mousemove', x, cy); fire('mousedown', x, cy, { buttons: 1 }); }
  while (performance.now() - t0 < ms) {
    const s = performance.now();
    if (kind === 'pan') { x += (Math.floor(i / 15) % 2 ? -1 : 1) * 12; fire('mousemove', x, cy, { buttons: 1 }); }
    else if (kind === 'zoom') fire('wheel', cx, cy, { deltaY: i % 2 ? 60 : -60 });
    else fire('mousemove', cx + (i % 40) * 4, cy, {});
    sync.push(performance.now() - s); await afterPaint(); lat.push(performance.now() - s); i++;
  }
  if (kind === 'pan') fire('mouseup', x, cy);
  const st = a => { const s = [...a].sort((p, q) => p - q); return { n: s.length, p50: s[s.length >> 1], p95: s[Math.floor(s.length * .95)], max: s[s.length - 1] }; };
  return { kind, nextFrame: st(lat), sync: st(sync), focus: document.hasFocus() };
}
