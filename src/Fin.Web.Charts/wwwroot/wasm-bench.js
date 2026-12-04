// Classic script for the WebAssembly host (load before blazor.webassembly.js / blazor.web.js).
window.finAfterPaint = () => new Promise(res => requestAnimationFrame(() => { const c = new MessageChannel(); c.port1.onmessage = () => res(); c.port2.postMessage(0); }));
window.finNow = () => performance.now();
window.finSlotSize = id => [Math.max(200, window.innerWidth - 10), Math.max(200, window.innerHeight - 30)];
window.finMemory = () => {
  const m = performance.memory; let wasm = null;
  try { wasm = globalThis.getDotnetRuntime ? getDotnetRuntime(0).Module.HEAPU8.length : null; } catch { }
  try { if (wasm == null && globalThis.Blazor && Blazor.runtime) wasm = Blazor.runtime.Module.HEAPU8.length; } catch { }
  return { jsHeapUsed: m ? m.usedJSHeapSize : null, jsHeapTotal: m ? m.totalJSHeapSize : null, wasmMemoryBytes: wasm };
};
window.finRuntimeInfo = () => {
  const gl = !!document.createElement('canvas').getContext('webgl2');
  return 'wasm; crossOriginIsolated=' + crossOriginIsolated + '; webgl2=' + gl + '; ua=' + navigator.userAgent.slice(0, 80);
};
window.__benchResults = {};
window.finWriteResult = (name, json) => { window.__benchResults[name] = json; };
window.finDone = () => { document.title = 'BENCH_DONE'; };
