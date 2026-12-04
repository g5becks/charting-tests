// sts-chart.js — entry point used by StsChart.razor. Creates the library adapter + host; everything after that is
// JS object-reference calls from .NET (frames, commands) and DotNetObjectReference calls back (history, drawings, state).
import { ChartHost, wrapRaf, counters, perf, mem } from './sts-core.js';
const ADAPTERS = { lwc: () => import('./lwc.js'), uplot: () => import('./uplot.js'), kline: () => import('./kline.js') };

class ChartApi extends ChartHost {
  cmd(name, ...args) { return this.adapter[name]?.(...args); }
  stats() { return { counters: { ...counters, historyMs: undefined }, perf: { ...perf }, mem: mem(), applyLat: this.applyLat.length }; }
}
export async function create(el, lib, dotnet, dark, measure) {
  wrapRaf();
  const opts = { dark: !!dark, measure: !!measure };
  const m = await (ADAPTERS[lib] || ADAPTERS.lwc)();
  return new ChartApi(el, m.create(el, opts), dotnet, opts);
}
