// Shared measurement helpers (ES module), identical in both hosts.

/** Resolves after the next frame has been produced (rAF + post-frame task). */
export function afterPaint() {
  return new Promise(resolve => {
    let done = false;
    const fin = () => { if (!done) { done = true; resolve(); } };
    requestAnimationFrame(() => {
      const ch = new MessageChannel();
      ch.port1.onmessage = fin;
      ch.port2.postMessage(0);
    });
    setTimeout(() => { if (!done) { window.__paintTimeouts++; fin(); } }, 2000);
  });
}

export function info() {
  return { dpr: window.devicePixelRatio, ua: navigator.userAgent, w: window.innerWidth, h: window.innerHeight };
}

export function ipc() { return { ...window.__ipc }; }

export function mem() {
  const m = performance.memory;
  return {
    jsHeapUsed: m ? m.usedJSHeapSize : null,
    jsHeapTotal: m ? m.totalJSHeapSize : null,
    domNodes: document.getElementsByTagName('*').length,
    paintTimeouts: window.__paintTimeouts,
    errors: window.__errors.slice(-20),
  };
}

export function setTitle(t) { document.title = t; }

/** Wait until el contains at least min elements matching selector (used for Radzen's async first render). */
export function waitForCount(el, selector, min, timeoutMs) {
  return new Promise((resolve) => {
    const t0 = performance.now();
    const tick = () => {
      const n = el.querySelectorAll(selector).length;
      if (n >= min) { afterPaint().then(() => resolve(n)); return; }
      if (performance.now() - t0 > timeoutMs) { resolve(-n); return; }
      requestAnimationFrame(tick);
    };
    tick();
  });
}

/** Wait for any DOM mutation under el (or timeout), then for the next painted frame. */
export function waitMutation(el, timeoutMs) {
  return new Promise(resolve => {
    let done = false;
    const obs = new MutationObserver(() => { if (!done) { done = true; obs.disconnect(); afterPaint().then(() => resolve(true)); } });
    obs.observe(el, { subtree: true, childList: true, attributes: true, characterData: true });
    setTimeout(() => { if (!done) { done = true; obs.disconnect(); resolve(false); } }, timeoutMs);
  });
}

// ---------- frame monitor (streaming tests) ----------
let fm = null;
export function startFrames() {
  if (fm) fm.run = false;
  const s = fm = { d: [], run: true, last: 0, lt: 0 };
  if ('PerformanceObserver' in window && PerformanceObserver.supportedEntryTypes?.includes('longtask')) {
    s.obs = new PerformanceObserver(list => { for (const e of list.getEntries()) s.lt += e.duration; });
    s.obs.observe({ type: 'longtask' });
  }
  const loop = t => { if (!s.run) return; if (s.last) s.d.push(t - s.last); s.last = t; requestAnimationFrame(loop); };
  requestAnimationFrame(loop);
}
export function stopFrames() {
  if (!fm) return null;
  fm.run = false; fm.obs?.disconnect();
  const d = fm.d.slice().sort((a, b) => a - b);
  const q = p => d.length ? d[Math.min(d.length - 1, Math.floor(p * d.length))] : null;
  const r = { frames: d.length, p50: q(0.5), p95: q(0.95), p99: q(0.99), max: d.length ? d[d.length - 1] : null,
    over34ms: d.filter(x => x > 34).length, over50ms: d.filter(x => x > 50).length, longTaskMs: fm.obs ? fm.lt : null };
  fm = null;
  return r;
}

// ---------- interaction benchmark (initiated in the browser, like a real gesture) ----------
export async function runInteraction(h, n, vis, kind, count) {
  const reps = { pan: 0, zoom: 0, crosshair: 0 }; reps[kind] = count;
  const out = await runInteractions(h, n, vis, reps, kind);
  return out[kind];
}

export async function runInteractions(h, n, vis, reps, only) {
  const out = { pan: [], zoom: [], crosshair: [] };
  const warm = 3;
  const step = Math.max(1, Math.round(vis * 0.1));
  let from = n - vis, to = n - 1;
  for (let i = 0; i < (only && only !== 'pan' ? 0 : reps.pan + warm); i++) {
    const dir = Math.floor(i / 5) % 2 === 0 ? -1 : 1;
    from += dir * step; to += dir * step;
    if (from < 0) { to -= from; from = 0; }
    const t0 = performance.now();
    await h.setView(from, to);
    await afterPaint();
    if (i >= warm) out.pan.push(performance.now() - t0);
  }
  for (let i = 0; i < (only && only !== 'zoom' ? 0 : reps.zoom + warm); i++) {
    const w = Math.round(i % 2 === 0 ? vis * 1.25 : vis / 1.25);
    const t0 = performance.now();
    await h.setView(Math.max(0, n - 1 - w), n - 1);
    await afterPaint();
    if (i >= warm) out.zoom.push(performance.now() - t0);
  }
  await h.setView(n - vis, n - 1); await afterPaint();
  for (let i = 0; i < (only && only !== 'crosshair' ? 0 : reps.crosshair + warm); i++) {
    const fx = 0.1 + 0.8 * ((i * 37) % 100) / 100, fy = 0.25 + 0.5 * ((i * 7) % 10) / 10;
    const t0 = performance.now();
    await h.crosshair(fx, fy);
    await afterPaint();
    if (i >= warm) out.crosshair.push(performance.now() - t0);
  }
  if (h.clearCrosshair) await h.clearCrosshair();
  await h.setView(n - vis, n - 1); await afterPaint();
  return out;
}

// ---------- handles for charts whose interaction logic lives in .NET ----------

/** Radzen: view change / hover handled by .NET; completion = DOM mutation + paint. */
export function radzenHandle(dotnet, root) {
  return {
    async setView(from, to) { const w = waitMutation(root, 3000); await dotnet.invokeMethodAsync('SetView', from, to); await w; },
    async crosshair(fx, fy) { const w = waitMutation(root, 3000); await dotnet.invokeMethodAsync('Crosshair', fx, fy); await w; },
    async clearCrosshair() { const w = waitMutation(root, 1000); await dotnet.invokeMethodAsync('Crosshair', -1, -1); await w; },
  };
}

/** ScottPlot (server-side rasterised): .NET returns encoded image bytes, JS swaps the <img>. */
export function imageHandle(dotnet, img) {
  return {
    async setView(from, to) { await setImage(img, await dotnet.invokeMethodAsync('SetView', from, to)); },
    async crosshair(fx, fy) { await setImage(img, await dotnet.invokeMethodAsync('Crosshair', fx, fy)); },
    async clearCrosshair() { await setImage(img, await dotnet.invokeMethodAsync('Crosshair', -1, -1)); },
  };
}

export async function setImage(img, bytes, mime) {
  const blob = new Blob([bytes], { type: mime || 'image/png' });
  const url = URL.createObjectURL(blob);
  const old = img.src;
  img.src = url;
  try { await img.decode(); } catch { }
  if (old && old.startsWith('blob:')) URL.revokeObjectURL(old);
}

/** setImage + wait for paint (used for .NET-initiated updates). */
export async function setImagePainted(img, bytes, mime) { await setImage(img, bytes, mime); await afterPaint(); }

// ---------- gate check ----------
export function gateCheck(el) {
  const canvases = [...el.querySelectorAll('canvas')];
  let nonBlank = 0; const notes = [];
  for (const c of canvases) {
    try {
      const ctx = c.getContext('2d');
      if (!ctx) { notes.push('canvas has non-2d context'); continue; }
      if (!c.width || !c.height) { notes.push('canvas 0x0'); continue; }
      const d = ctx.getImageData(0, 0, c.width, c.height).data;
      for (let i = 3; i < d.length; i += 4 * 13) if (d[i] !== 0) { nonBlank++; break; }
    } catch (e) { notes.push('canvas read failed: ' + e); }
  }
  return {
    canvases: canvases.length, nonBlankCanvases: nonBlank,
    svgElements: el.querySelectorAll('svg path, svg rect, svg line, svg circle, svg text').length,
    loadedImages: [...el.querySelectorAll('img')].filter(i => i.naturalWidth > 0).length,
    notes, errors: window.__errors.slice(-20),
  };
}
