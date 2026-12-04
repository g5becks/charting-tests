// sts-draw.js — annotation rendering and an interactive drawing-tool controller shared by the LWC and uPlot adapters.
// Anchors are (global bar index, price); persisted by .NET as (timestamp, price), so they survive window changes.
// The adapter supplies geometry: { x(gi) -> css px in pane, gi(x), y(pane, price), price(pane, y), paneAt(clientX, clientY), redraw() }.

const FIB = [0, 0.236, 0.382, 0.5, 0.618, 0.786, 1];

export function drawAnnotations(ctx, pr, pane, anns, geo, sel, theme, skipKinds) {
  ctx.save();
  ctx.font = (11 * pr) + 'px -apple-system, Segoe UI, sans-serif';
  for (const a of anns.values()) {
    if (a.pane !== pane) continue;
    if (skipKinds && skipKinds.has(a.k)) continue;
    const X = gi => geo.x(gi) * pr, Y = p => geo.y(pane, p) * pr;
    ctx.strokeStyle = ctx.fillStyle = a.c; ctx.lineWidth = (a.id === sel ? 2.5 : 1.5) * pr;
    ctx.setLineDash(a.st === 'dashed' ? [6 * pr, 4 * pr] : a.st === 'dotted' ? [2 * pr, 3 * pr] : []);
    const w = geo.width * pr, h = geo.height(pane) * pr;
    switch (a.k) {
      case 'TrendLine': { const x1 = X(a.i1), y1 = Y(a.p1), x2 = X(a.i2), y2 = Y(a.p2); line(ctx, x1, y1, x2, y2); if (a.id === sel) handles(ctx, pr, [[x1, y1], [x2, y2]]); break; }
      case 'HLine': { const y = Y(a.p1); line(ctx, 0, y, w, y); if (a.txt) { ctx.setLineDash([]); ctx.fillText(a.txt + ' ' + a.p1.toFixed(2), 6 * pr, y - 4 * pr); } if (a.id === sel) handles(ctx, pr, [[w / 2, y]]); break; }
      case 'VLine': { const x = X(a.i1); line(ctx, x, 0, x, h); break; }
      case 'Rect': {
        const x1 = X(a.i1), x2 = X(a.i2), y1 = Y(a.p1), y2 = Y(a.p2);
        ctx.setLineDash([]); ctx.globalAlpha = a.o === 'user' ? 0.2 : 1; ctx.fillRect(Math.min(x1, x2), Math.min(y1, y2), Math.abs(x2 - x1), Math.abs(y2 - y1)); ctx.globalAlpha = 1;
        if (a.o === 'user') { ctx.strokeRect(Math.min(x1, x2), Math.min(y1, y2), Math.abs(x2 - x1), Math.abs(y2 - y1)); }
        if (a.txt) { ctx.fillStyle = theme.text; ctx.fillText(a.txt, Math.min(x1, x2) + 4 * pr, Math.min(y1, y2) + 12 * pr); }
        if (a.id === sel) handles(ctx, pr, [[x1, y1], [x2, y2]]); break;
      }
      case 'Fib': {
        const x1 = X(a.i1), x2 = X(a.i2), y1 = Y(a.p1), y2 = Y(a.p2); ctx.setLineDash([]);
        for (const f of FIB) { const p = a.p2 + (a.p1 - a.p2) * f, y = Y(p); line(ctx, Math.min(x1, x2), y, Math.max(x1, x2), y); ctx.fillText(f.toFixed(3) + '  ' + p.toFixed(2), Math.max(x1, x2) + 4 * pr, y + 4 * pr); }
        ctx.setLineDash([3 * pr, 3 * pr]); line(ctx, x1, y1, x2, y2);
        if (a.id === sel) handles(ctx, pr, [[x1, y1], [x2, y2]]); break;
      }
      case 'Label': { ctx.setLineDash([]); const x = X(a.i1), y = Y(a.p1); ctx.fillText(a.txt || '', x + 4 * pr, y + 16 * pr); break; }
      case 'Marker': { ctx.setLineDash([]); marker(ctx, X(a.i1), Y(a.p1), a.sh, pr, a.txt); break; }
    }
  }
  ctx.restore();
}
function line(ctx, x1, y1, x2, y2) { if (![x1, y1, x2, y2].every(Number.isFinite)) return; ctx.beginPath(); ctx.moveTo(x1, y1); ctx.lineTo(x2, y2); ctx.stroke(); }
function handles(ctx, pr, pts) { ctx.save(); ctx.setLineDash([]); ctx.fillStyle = '#fff'; ctx.lineWidth = 1.5 * pr; for (const [x, y] of pts) { ctx.beginPath(); ctx.arc(x, y, 4.5 * pr, 0, 7); ctx.fill(); ctx.stroke(); } ctx.restore(); }
export function marker(ctx, x, y, shape, pr, txt) {
  if (!Number.isFinite(x) || !Number.isFinite(y)) return;
  const s = 6 * pr; ctx.beginPath();
  if (shape === 'arrowUp') { y += 6 * pr; ctx.moveTo(x, y); ctx.lineTo(x - s, y + s * 1.4); ctx.lineTo(x + s, y + s * 1.4); }
  else if (shape === 'arrowDown') { y -= 6 * pr; ctx.moveTo(x, y); ctx.lineTo(x - s, y - s * 1.4); ctx.lineTo(x + s, y - s * 1.4); }
  else { ctx.moveTo(x, y - s * 1.6); ctx.lineTo(x + s, y - s * 0.6); ctx.lineTo(x, y + s * 0.4); ctx.lineTo(x - s, y - s * 0.6); y -= s; }
  ctx.closePath(); ctx.fill();
  if (txt) ctx.fillText(txt, x - 10 * pr, shape === 'arrowUp' ? y + s * 1.4 + 12 * pr : y - s * 1.6 - 4 * pr);
}

let idSeq = 1;
/** Interactive drawing tools (create, select, move, delete) on top of any chart that provides the geometry interface. */
export class DrawingController {
  constructor(host, geo, root) {
    this.host = host; this.geo = geo; this.root = root; this.tool = null; this.sel = null; this.drag = null; this.draft = null;
    this.stats = { created: 0, moved: 0, removed: 0 };
    const cap = { capture: true };
    this._down = e => this.down(e); this._move = e => this.move(e); this._up = e => this.up(e); this._key = e => this.key(e);
    root.addEventListener('mousedown', this._down, cap); root.addEventListener('mousemove', this._move, cap);
    window.addEventListener('mouseup', this._up, cap); root.addEventListener('keydown', this._key);
    root.tabIndex = 0;
  }
  setTool(t) { this.tool = t || null; this.draft = null; this.root.style.cursor = t ? 'crosshair' : ''; }
  pt(e) { const p = this.geo.paneAt(e.clientX, e.clientY); if (!p) return null; return { pane: p.pane, gi: this.geo.gi(p.x), price: this.geo.price(p.pane, p.y), x: p.x, y: p.y }; }
  hit(e) {
    const p = this.geo.paneAt(e.clientX, e.clientY); if (!p) return null;
    let best = null, bd = 7;
    for (const a of this.host.anns.values()) {
      if (a.o !== 'user' || a.pane !== p.pane) continue;
      const x1 = this.geo.x(a.i1), y1 = this.geo.y(a.pane, a.p1), x2 = this.geo.x(a.i2), y2 = this.geo.y(a.pane, a.p2);
      let d, part = 'body';
      if (Math.hypot(p.x - x1, p.y - y1) < 8) { d = 0; part = 'p1'; }
      else if (Math.hypot(p.x - x2, p.y - y2) < 8 && a.k !== 'HLine') { d = 0; part = 'p2'; }
      else if (a.k === 'HLine') d = Math.abs(p.y - y1);
      else if (a.k === 'Rect') d = (p.x >= Math.min(x1, x2) && p.x <= Math.max(x1, x2) && p.y >= Math.min(y1, y2) && p.y <= Math.max(y1, y2)) ? 0 : 99;
      else d = segDist(p.x, p.y, x1, y1, x2, y2);
      if (d < bd) { bd = d; best = { a, part, x: p.x, y: p.y }; }
    }
    return best;
  }
  down(e) {
    if (e.button !== 0) return;
    if (this.tool) {
      const p = this.pt(e); if (!p) return;
      e.stopPropagation(); e.preventDefault();
      const gi = Math.round(p.gi);
      const a = { id: 'u' + Date.now().toString(36) + (idSeq++), k: this.tool, pane: p.pane, i1: gi, p1: p.price, i2: gi, p2: p.price, c: this.tool === 'Rect' ? '#2962ff' : '#f57c00', st: 'solid', o: 'user' };
      a.t1 = this.host.timeOf(a.i1); a.t2 = a.t1;
      this.host.anns.set(a.id, a); this.draft = a; this.sel = a.id; this.drag = { a, part: 'p2' };
      if (this.tool === 'HLine') { this.finish(); }
      this.geo.redraw(); return;
    }
    const h = this.hit(e);
    if (h) { e.stopPropagation(); e.preventDefault(); this.sel = h.a.id; this.drag = { a: h.a, part: h.part, x: h.x, y: h.y, i1: h.a.i1, i2: h.a.i2, p1: h.a.p1, p2: h.a.p2, moved: false }; this.root.focus(); this.geo.redraw(); }
    else if (this.sel) { this.sel = null; this.geo.redraw(); }
  }
  move(e) {
    if (!this.drag) return;
    e.stopPropagation(); e.preventDefault();
    const d = this.drag, a = d.a, p = this.geo.paneAt(e.clientX, e.clientY); if (!p) return;
    const gi = Math.round(this.geo.gi(p.x)), pr = this.geo.price(a.pane, p.y);
    if (d.part === 'p2') { a.i2 = gi; a.p2 = pr; }
    else if (d.part === 'p1') { a.i1 = gi; a.p1 = pr; if (a.k === 'HLine') a.p2 = pr; }
    else {
      const di = Math.round(this.geo.gi(p.x) - this.geo.gi(d.x)), dp = this.geo.price(a.pane, p.y) - this.geo.price(a.pane, d.y);
      a.i1 = d.i1 + di; a.i2 = d.i2 + di; a.p1 = d.p1 + dp; a.p2 = d.p2 + dp;
    }
    d.moved = true; this.geo.redraw();
  }
  up(e) {
    if (!this.drag) return;
    const d = this.drag; this.drag = null;
    if (this.draft) { this.finish(); return; }
    if (d.moved) { const a = d.a; a.t1 = this.host.timeOf(a.i1); a.t2 = this.host.timeOf(a.i2); this.host.userDrawing(a); this.stats.moved++; }
  }
  finish() {
    const a = this.draft; this.draft = null; this.drag = null;
    if (a.k !== 'HLine' && a.i1 === a.i2 && a.p1 === a.p2) { this.host.anns.delete(a.id); this.geo.redraw(); return; }
    a.t1 = this.host.timeOf(a.i1); a.t2 = this.host.timeOf(a.i2);
    this.host.userDrawing(a); this.stats.created++;
    this.setTool(null); this.host.adapter.toolDone?.();
    this.geo.redraw();
  }
  key(e) {
    if ((e.key === 'Delete' || e.key === 'Backspace') && this.sel) { this.removeSelected(); e.preventDefault(); }
    else if (e.key === 'Escape') { if (this.draft) { this.host.anns.delete(this.draft.id); this.draft = null; this.drag = null; } this.setTool(null); this.sel = null; this.geo.redraw(); this.host.adapter.toolDone?.(); }
  }
  removeSelected() { const id = this.sel; if (!id) return; this.sel = null; this.host.userDrawingRemoved(id); this.stats.removed++; this.geo.redraw(); }
  dispose() {
    const cap = { capture: true };
    this.root.removeEventListener('mousedown', this._down, cap); this.root.removeEventListener('mousemove', this._move, cap);
    window.removeEventListener('mouseup', this._up, cap); this.root.removeEventListener('keydown', this._key);
  }
}
function segDist(px, py, x1, y1, x2, y2) {
  const dx = x2 - x1, dy = y2 - y1, l2 = dx * dx + dy * dy; let t = l2 ? ((px - x1) * dx + (py - y1) * dy) / l2 : 0;
  t = Math.max(0, Math.min(1, t)); return Math.hypot(px - (x1 + t * dx), py - (y1 + t * dy));
}
