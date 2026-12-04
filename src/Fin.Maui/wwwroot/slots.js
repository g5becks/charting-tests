window.__finlog && window.__finlog('slots.js module evaluated');
// Reports a placeholder's viewport rectangle to .NET so the native chart view can track it.
export function observe(el, ref) {
  window.__finlog && window.__finlog('observe ' + (el ? el.isConnected : 'null'));
  let last = '';
  const send = () => {
    const r = el.getBoundingClientRect();
    const vis = r.width > 0 && r.height > 0;
    const key = [r.left, r.top, r.width, r.height, vis].join(',');
    if (key === last) return; last = key;
    ref.invokeMethodAsync('Layout', r.left, r.top, r.width, r.height, vis);
  };
  const ro = new ResizeObserver(send); ro.observe(el);
  const mo = new MutationObserver(() => requestAnimationFrame(send)); // layout shifts that do not resize the slot
  mo.observe(document.body, { subtree: true, childList: true, attributes: true });
  window.addEventListener('resize', send); window.addEventListener('scroll', send, true);
  el.__fin = { ro, mo, send }; send();
}
export function unobserve(el) {
  const f = el.__fin; if (!f) return;
  f.ro.disconnect(); f.mo.disconnect(); window.removeEventListener('resize', f.send); window.removeEventListener('scroll', f.send, true);
}
