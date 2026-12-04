// Decode every payload written by Program.cs the way the browser would and verify exactness (checksum). V8 (Node) timing.
import fs from 'node:fs'; import zlib from 'node:zlib';
import { decode as mpDecode } from '@msgpack/msgpack';
import * as fzstd from 'fzstd'; import { createRequire } from 'node:module';
const require = createRequire(import.meta.url); const lz4 = require('lz4js'); const _b = require('brotli/decompress.js'); const brotliDec = typeof _b === 'function' ? _b : (_b.default || _b.decompress || require('brotli').decompress);
import { NinoFrameCodec, deserialize } from './ninogen.mjs';
const dir = process.argv[2] || 'out';
const M = JSON.parse(fs.readFileSync(dir + '/manifest.json', 'utf8'));
const HDR = 64;
function checksum(cols, n, nc) { let s = 0; for (let c = 0; c < nc; c++) { const a = cols[c]; const w = 1 + (c % 7) * 0.01; for (let i = 0; i < n; i++) { const v = a[i]; if (Number.isFinite(v)) s += v * w + i * 1e-12; } } return s; }
function viewsFrom(buf, off, n, nc) { const cols = []; for (let c = 0; c < nc; c++) cols.push(new Float64Array(buf, off + c * n * 8, n)); return cols; }
function unshuffle(src, n, nc) { const dst = new Uint8Array(src.length); for (let c = 0; c < nc; c++) { const s0 = c * n * 8; for (let b = 0; b < 8; b++) { const p = s0 + b * n; for (let i = 0; i < n; i++) dst[s0 + i * 8 + b] = src[p + i]; } } return dst; }
async function inflateRaw(u8) { const s = new Blob([u8]).stream().pipeThrough(new DecompressionStream('deflate-raw')); return new Uint8Array(await new Response(s).arrayBuffer()); }
async function decodeOne(cand, u8, n, nc) {
  const fresh = new Uint8Array(u8.length); fresh.set(u8);             // as delivered by interop: its own ArrayBuffer at offset 0
  if (cand === 'custom' || cand === 'frame-deflate') {
    if (cand === 'frame-deflate') { const body = await inflateRaw(fresh.subarray(HDR)); const p = unshuffle(body, n, nc); const cols = viewsFrom(p.buffer, 0, n, nc); let a = 0; for (let i = 0; i < n; i++) { a += cols[0][i]; cols[0][i] = a; } return cols; }
    return viewsFrom(fresh.buffer, HDR, n, nc);                         // zero-copy typed-array views
  }
  if (cand === 'nino') { const f = deserialize(NinoFrameCodec, fresh); return viewsFrom(f.data.buffer, f.data.byteOffset, n, nc); }
  if (cand === 'msgpack-bin') { const f = mpDecode(fresh); const d = f[12]; const al = d.byteOffset % 8 === 0 ? d : d.slice(); return viewsFrom(al.buffer, al.byteOffset, n, nc); }
  if (cand === 'msgpack-f64') { const f = mpDecode(fresh); const arr = Float64Array.from(f[12]); return viewsFrom(arr.buffer, 0, n, nc); }
  // compressed custom payloads
  const shuf = cand.endsWith('+shuffle'), base = cand.replace('+shuffle', ''); const body = fresh.subarray(HDR);
  let p;
  if (base.startsWith('deflate')) p = await inflateRaw(body);
  else if (base.startsWith('brotli')) p = brotliDec(body);
  else if (base.startsWith('zstd')) p = fzstd.decompress(body);
  else if (base === 'lz4') { p = lz4.decompressBlock ? null : null; const out = new Uint8Array(n * nc * 8); lz4.decompressBlock(body, out, 0, body.length, 0); p = out; }
  if (shuf) { p = unshuffle(p, n, nc); }
  const al = p.byteOffset % 8 === 0 ? p : p.slice();
  const cols = viewsFrom(al.buffer, al.byteOffset, n, nc);
  if (shuf) { let a = 0; const t = cols[0]; for (let i = 0; i < n; i++) { a += t[i]; t[i] = a; } }
  return cols;
}
const rows = [];
for (const e of M) {
  const u8 = new Uint8Array(fs.readFileSync(dir + '/' + e.cand + '_' + e.cols + '_' + e.n + '.bin'));
  const reps = e.n >= 100000 ? 5 : e.n >= 20000 ? 11 : 31; const t = [];
  let cols = await decodeOne(e.cand, u8, e.n, e.cols);
  const ok = Math.abs(checksum(cols, e.n, e.cols) - e.check) <= Math.abs(e.check) * 1e-12;
  for (let r = 0; r < 3; r++) await decodeOne(e.cand, u8, e.n, e.cols);
  const h0 = process.memoryUsage().arrayBuffers;
  for (let r = 0; r < reps; r++) { const s = performance.now(); cols = await decodeOne(e.cand, u8, e.n, e.cols); t.push(performance.now() - s); }
  t.sort((a, b) => a - b);
  rows.push({ ...e, decMs: t[t.length >> 1], decP95: t[Math.floor(t.length * 0.95)], exact: ok });
}
fs.writeFileSync(dir + '/decode.json', JSON.stringify(rows));
console.log('decoded', rows.length, 'mismatches', rows.filter(r => !r.exact).map(r => r.cand + '_' + r.cols + '_' + r.n).slice(0, 10));
