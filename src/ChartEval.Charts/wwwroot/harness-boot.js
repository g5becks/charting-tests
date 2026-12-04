// Classic (non-module) script. Must load BEFORE blazor.web.js / blazor.webview.js.
// Counts bytes crossing the .NET <-> browser boundary in both hosting models and captures errors.
(function () {
  const ipc = window.__ipc = { inBytes: 0, outBytes: 0, inMsgs: 0, outMsgs: 0, transport: 'none' };
  window.__errors = [];
  window.__paintTimeouts = 0;
  window.addEventListener('error', e => window.__errors.push('error: ' + String(e.message || e.error)));
  window.addEventListener('unhandledrejection', e => window.__errors.push('rejection: ' + String(e.reason && (e.reason.stack || e.reason.message) || e.reason)));
  const ce = console.error;
  console.error = function (...a) { try { window.__errors.push(a.map(x => String(x && x.stack || x)).join(' ').slice(0, 3000)); } catch { } return ce.apply(this, a); };
  const size = d => typeof d === 'string' ? d.length : (d && (d.byteLength ?? d.size)) || 0;

  // Blazor Interactive Server: SignalR over WebSocket (binary MessagePack frames).
  const NativeWS = window.WebSocket;
  if (NativeWS) {
    window.WebSocket = class extends NativeWS {
      constructor(...args) {
        super(...args);
        ipc.transport = 'websocket';
        this.addEventListener('message', e => { ipc.inBytes += size(e.data); ipc.inMsgs++; });
      }
      send(d) { ipc.outBytes += size(d); ipc.outMsgs++; return super.send(d); }
    };
  }

  // Blazor Hybrid (BlazorWebView / Photino / MAUI): string messages over window.external.
  function hookExternal() {
    const ext = window.external;
    if (!ext || typeof ext.sendMessage !== 'function' || ext.__hooked) return !!(ext && ext.__hooked);
    const s = ext.sendMessage.bind(ext), r = ext.receiveMessage.bind(ext);
    ext.sendMessage = m => { ipc.outBytes += size(m); ipc.outMsgs++; return s(m); };
    ext.receiveMessage = cb => r(m => { ipc.inBytes += size(m); ipc.inMsgs++; return cb(m); });
    ext.__hooked = true; ipc.transport = 'webview-ipc';
    return true;
  }
  hookExternal();
})();
