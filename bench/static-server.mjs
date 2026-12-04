// Minimal static server for published Blazor WASM output: serves .br/.gz when accepted, SPA fallback to index.html.
//   node bench/static-server.mjs <dir> <port> [--coi]
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
const [dir, port] = [process.argv[2], +process.argv[3]];
const coi = process.argv.includes('--coi');
const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.wasm': 'application/wasm', '.json': 'application/json',
  '.css': 'text/css', '.dat': 'application/octet-stream', '.dll': 'application/octet-stream', '.webcil': 'application/octet-stream', '.blat': 'application/octet-stream', '.pdb': 'application/octet-stream', '.ico': 'image/x-icon', '.png': 'image/png' };
http.createServer((req, res) => {
  let p = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  let f = path.join(dir, p);
  if (!f.startsWith(dir) || !fs.existsSync(f) || fs.statSync(f).isDirectory()) f = path.join(dir, 'index.html');
  const ae = req.headers['accept-encoding'] || '';
  const h = { 'Content-Type': types[path.extname(f)] || 'application/octet-stream', 'Cache-Control': 'no-cache' };
  if (coi) { h['Cross-Origin-Opener-Policy'] = 'same-origin'; h['Cross-Origin-Embedder-Policy'] = 'require-corp'; }
  let body = f;
  if (ae.includes('br') && fs.existsSync(f + '.br')) { body = f + '.br'; h['Content-Encoding'] = 'br'; }
  else if (ae.includes('gzip') && fs.existsSync(f + '.gz')) { body = f + '.gz'; h['Content-Encoding'] = 'gzip'; }
  res.writeHead(200, h); fs.createReadStream(body).pipe(res);
}).listen(port, '127.0.0.1', () => console.log('listening ' + port));
