// Benchmark instrumentation (loaded before blazor.webview.js): count bytes/messages on the WebView IPC channel.
(function () {
  const ipc = window.__ipc = { inBytes: 0, outBytes: 0, inMsgs: 0, outMsgs: 0, kinds: {} };
  const ext = window.external; if (!ext || !ext.sendMessage) return;
  const s = ext.sendMessage.bind(ext), r = ext.receiveMessage.bind(ext);
  const kind = m => { const i = m.indexOf('['); return i < 0 ? m.slice(0, 24) : m.slice(i + 1, Math.min(m.length, i + 30)).split(',')[0]; };
  ext.sendMessage = m => { ipc.outBytes += m.length; ipc.outMsgs++; return s(m); };
  ext.receiveMessage = cb => r(m => { ipc.inBytes += m.length; ipc.inMsgs++; const k = kind(m); ipc.kinds[k] = (ipc.kinds[k] || 0) + m.length; return cb(m); });
})();
