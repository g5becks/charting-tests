// Loaded BEFORE blazor.webview.js: logs IPC message kinds (diagnostics only).
(function () {
  const ext = window.external; if (!ext || !ext.sendMessage) return;
  const s = ext.sendMessage.bind(ext), r = ext.receiveMessage.bind(ext);
  let n = 0;
  const kind = m => { const i = m.indexOf('['); const j = m.indexOf(',', i + 2); return m.slice(i + 1, j > 0 ? Math.min(j, i + 40) : i + 40); };
  const log = m => { if (window.__finlog && n++ < 400) window.__finlog(m); };
  ext.sendMessage = m => { log('JS->NET ' + kind(m) + ' len=' + m.length); return s(m); };
  ext.receiveMessage = cb => r(m => { log('NET->JS ' + kind(m) + ' len=' + m.length); return cb(m); });
})();
