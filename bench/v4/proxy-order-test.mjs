// Does the v3 throttling proxy (per-direction serialisation via setTimeout) preserve byte order?
// A sender writes 4-byte sequence numbers in irregular chunk sizes; the receiver checks they arrive in order.
import net from 'node:net';
const RATE_KBPS = +(process.argv[2] || 1000), OWD = +(process.argv[3] || 50), FIXED = process.argv[4] === 'fixed';
const bytesPerMs = RATE_KBPS / 8;
const sink = net.createServer(c => {
  let expect = 0, bad = 0, firstBad = null, buf = Buffer.alloc(0), got = 0;
  c.on('data', d => { buf = Buffer.concat([buf, d]); while (buf.length >= 4) { const v = buf.readUInt32LE(0); buf = buf.subarray(4); if (v !== expect) { bad++; if (firstBad === null) firstBad = { at: expect, got: v }; } expect = v + 1; got++; } });
  c.on('end', () => { console.log(JSON.stringify({ rateKbps: RATE_KBPS, owdMs: OWD, fixed: FIXED, numbers: got, outOfOrder: bad, firstBad })); process.exit(0); });
});
await new Promise(r => sink.listen(0, '127.0.0.1', r));
const proxy = net.createServer(c => {
  const u = net.connect(sink.address().port, '127.0.0.1');
  let free = 0, chain = Promise.resolve();
  c.on('data', d => {
    if (!FIXED) {   // v3 code, verbatim: fractional delay per chunk
      const now = Date.now(); free = Math.max(free, now) + d.length / bytesPerMs;
      setTimeout(() => u.write(d), free - now + OWD);
    } else {        // fixed: one FIFO queue per direction; a chunk is released only after its predecessor
      const now = Date.now(); free = Math.max(free, now) + d.length / bytesPerMs; const due = free + OWD;
      chain = chain.then(() => new Promise(r => setTimeout(() => { u.write(d); r(); }, Math.max(0, due - Date.now()))));
    }
  });
  c.on('end', () => setTimeout(() => u.end(), 120000 / bytesPerMs + 2000 + OWD));
});
await new Promise(r => proxy.listen(0, '127.0.0.1', r));
const s = net.connect(proxy.address().port, '127.0.0.1', async () => {
  let v = 0;
  for (let k = 0; k < 400; k++) {       // ~400 irregular writes, 4..1200 bytes, sent in quick bursts like a WebSocket
    const n = 1 + ((k * 7919) % 300), b = Buffer.alloc(n * 4); for (let i = 0; i < n; i++) b.writeUInt32LE(v++, i * 4);
    s.write(b); if (k % 13 === 0) await new Promise(r => setTimeout(r, (k % 3)));
  }
  s.end();
});
