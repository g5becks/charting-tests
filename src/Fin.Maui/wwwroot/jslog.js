(function () {
  const q = [];
  const send = m => { try { DotNet.invokeMethodAsync('Fin.Maui', 'JsLog', String(m).slice(0, 1500)); } catch (e) { q.push(String(m)); } };
  window.__finlog = send;
  window.addEventListener('error', e => send('error: ' + e.message + ' @' + e.filename + ':' + e.lineno));
  window.addEventListener('unhandledrejection', e => send('rejection: ' + (e.reason && (e.reason.stack || e.reason.message) || e.reason)));
  const ce = console.error; console.error = function (...a) { send('console.error: ' + a.map(x => x && x.stack || x).join(' ')); return ce.apply(this, a); };
  const cw = console.warn; console.warn = function (...a) { send('console.warn: ' + a.join(' ')); return cw.apply(this, a); };
})();
