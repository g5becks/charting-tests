// benchmark instrumentation: bytes on every WebSocket (the Blazor circuit is the only one). Static file so a strict CSP
// (script-src 'self') can be used.
(function () { const ipc = window.__ws = { inBytes: 0, outBytes: 0, inMsgs: 0, outMsgs: 0 }; const N = window.WebSocket; const sz = d => typeof d === 'string' ? d.length : (d && (d.byteLength ?? d.size)) || 0;
  window.WebSocket = class extends N { constructor(...a) { super(...a); this.addEventListener('message', e => { ipc.inBytes += sz(e.data); ipc.inMsgs++; }); } send(d) { ipc.outBytes += sz(d); ipc.outMsgs++; return super.send(d); } }; })();
