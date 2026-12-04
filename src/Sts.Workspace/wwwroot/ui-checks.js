// Drives Blazor Blueprint overlays the way a user would (click / keyboard) and inspects the result in the DOM.
const sleep = ms => new Promise(r => setTimeout(r, ms));
const chartRect = () => document.querySelector('.ui-chart').getBoundingClientRect();
const OVERLAY = '[role=menu],[role=dialog],[role=alertdialog],[role=tooltip],[role=listbox],[data-slot=popover-content],[data-radix-popper-content-wrapper],[data-state=open]';
let lastTrigger = null;
function overlays() {
  return [...document.querySelectorAll(OVERLAY)].filter(e => { const r = e.getBoundingClientRect(); return r.width > 8 && r.height > 8 && !e.id?.startsWith('t-') && !e.closest('header'); });
}
function key(k, opts = {}) { const t = document.activeElement || document.body; for (const type of ['keydown', 'keyup']) t.dispatchEvent(new KeyboardEvent(type, { key: k, bubbles: true, cancelable: true, ...opts })); }
export function title(t) { document.title = t; }
export async function run(step) {
  document.title = 'UISTEP ' + step;
  const out = { chart: rect(chartRect()) };
  const trig = { dropdown: 't-dropdown', popover: 't-popover', tooltip: 't-tooltip', dialog: 't-dialog', sidebar: 't-sidebar' }[step];
  const canvases0 = [...document.querySelectorAll('.ui-chart canvas')].map(c => c.width);
  if (trig) {
    const el = document.getElementById(trig); lastTrigger = el; el.focus();
    if (step === 'tooltip') { el.dispatchEvent(new PointerEvent('pointerenter', { bubbles: true })); el.dispatchEvent(new MouseEvent('mouseenter', { bubbles: true })); el.dispatchEvent(new FocusEvent('focus')); el.dispatchEvent(new FocusEvent('focusin', { bubbles: true })); }
    else { el.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, button: 0, pointerType: 'mouse' })); el.dispatchEvent(new MouseEvent('mousedown', { bubbles: true })); el.dispatchEvent(new PointerEvent('pointerup', { bubbles: true, button: 0, pointerType: 'mouse' })); el.click(); }
  } else if (step === 'palette') {
    lastTrigger = document.getElementById('t-dropdown'); lastTrigger.focus();
    key('k', { ctrlKey: true }); key('k', { metaKey: true });
  } else if (step === 'contextmenu') {
    const r = chartRect(); const x = r.left + r.width * 0.5, y = r.top + r.height * 0.4; const t = document.elementFromPoint(x, y);
    lastTrigger = null; out.contextTarget = t?.tagName + '.' + String(t?.className || '').slice(0, 40);
    const ev = new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: x, clientY: y, button: 2 }); t.dispatchEvent(ev); out.defaultPrevented = ev.defaultPrevented;
  }
  await sleep(step === 'tooltip' ? 1200 : 600);
  if (step === 'sidebar') {
    await sleep(300);
    const canvases1 = [...document.querySelectorAll('.ui-chart canvas')].map(c => c.width);
    out.chartAfter = rect(chartRect()); out.canvasWidthsBefore = canvases0.slice(0, 3); out.canvasWidthsAfter = canvases1.slice(0, 3);
    out.chartResized = Math.abs(out.chartAfter.w - out.chart.w) > 50 && canvases1.some((w, i) => w !== canvases0[i]);
    out.probe = { x: out.chartAfter.x + 20, y: out.chartAfter.y + 20 };
    return out;
  }
  const ovs = overlays(); const cr = chartRect();
  let best = null, bestArea = 0;
  for (const e of ovs) { const r = e.getBoundingClientRect(); const ix = Math.max(0, Math.min(r.right, cr.right) - Math.max(r.left, cr.left)), iy = Math.max(0, Math.min(r.bottom, cr.bottom) - Math.max(r.top, cr.top)); if (ix * iy > bestArea) { bestArea = ix * iy; best = e; } }
  out.overlayFound = !!best; out.overlapsChartPx = Math.round(bestArea);
  if (best) {
    const r = best.getBoundingClientRect(); out.overlay = rect(r); out.overlayRole = best.getAttribute('role') || best.getAttribute('data-state');
    const x = (Math.max(r.left, cr.left) + Math.min(r.right, cr.right)) / 2, y = (Math.max(r.top, cr.top) + Math.min(r.bottom, cr.bottom)) / 2;
    const top = document.elementFromPoint(x, y);
    out.probe = { x, y }; out.topElement = top ? top.tagName + '.' + String(top.className || '').slice(0, 50) : null;
    out.overlayIsTopmostOverChart = !!top && (best.contains(top) || top === best || !!top.closest('[role=dialog],[role=menu],[role=tooltip],[role=listbox]') || /backdrop|overlay/i.test(String(top.className)));
    out.chartUnderneathIsCanvas = !!document.querySelector('.ui-chart canvas');
  }
  out.activeElement = document.activeElement?.tagName + (document.activeElement?.id ? '#' + document.activeElement.id : '') + '[' + (document.activeElement?.getAttribute('role') || '') + ']';
  out.focusMovedIntoOverlay = !!best && best.contains(document.activeElement);
  return out;
}
export async function close(step) {
  if (step === 'sidebar') { document.getElementById('t-sidebar').click(); return; }
  if (step === 'tooltip') { const el = document.getElementById('t-tooltip'); el.dispatchEvent(new PointerEvent('pointerleave', { bubbles: true })); el.dispatchEvent(new MouseEvent('mouseleave', { bubbles: true })); el.blur(); return; }
  key('Escape');
}
export function afterClose(step) {
  const ae = document.activeElement;
  return { open: overlays().map(e => e.getAttribute('role') || 'x'), activeElement: ae?.tagName + (ae?.id ? '#' + ae.id : ''),
    focusRestoredToTrigger: lastTrigger ? ae === lastTrigger || lastTrigger.contains(ae) : null };
}
function rect(r) { return { x: Math.round(r.left), y: Math.round(r.top), w: Math.round(r.width), h: Math.round(r.height) }; }
