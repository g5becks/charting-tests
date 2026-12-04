using System.Buffers;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using MessagePack;
using Nino.Core;
using Sts.Core;

// Encodes identical chart frames with every candidate; writes the payloads + a manifest for the JS decoder (dec.mjs).
var outDir = args.Length > 0 ? args[0] : "out"; Directory.CreateDirectory(outDir);
int[] sizes = [500, 2000, 5000, 10000, 20000, 100000];
var manifest = new List<Dictionary<string, object>>();
foreach (var ind in new[] { 0, 4, 10, 25 })
{
    var feed = new ChartFeed();
    feed.Load("AAPL", Timeframe.M5, 100_000, ind == 0 ? [] : StudyCatalog.BenchSet(ind));
    int ncols = feed.ColumnCount;
    foreach (int n in sizes)
    {
        int lo = feed.Bars.Count - n, hi = feed.Bars.Count;
        var cols = new List<double[]> { feed.Bars.Open.RawArray, feed.Bars.High.RawArray, feed.Bars.Low.RawArray, feed.Bars.Close.RawArray, feed.Bars.Volume.RawArray };
        foreach (var o in feed.Outputs) { cols.Add(o.A.RawArray); if (o.B is not null) cols.Add(o.B.RawArray); }
        var hdr = new FrameHeader(FrameKind.Load, n, ncols, lo, feed.Bars.Count, 1, 0, -1, -1, 0, 0, 0);
        var raw = FrameCodec.Build(hdr, feed.Bars.Time.RawArray, cols, lo);
        double check = Checksum(raw.AsSpan(FrameCodec.HeaderBytes), n, ncols);
        string tag = ncols + "_" + n;
        int reps = n >= 100_000 ? 7 : n >= 20_000 ? 15 : 41;
        void Emit(string cand, Func<byte[]> enc, string? note = null)
        {
            byte[] bytes = enc(); for (int i = 0; i < 3; i++) enc();
            var times = new double[reps]; long alloc = 0; int g0 = GC.CollectionCount(0);
            for (int r = 0; r < reps; r++) { long a0 = GC.GetAllocatedBytesForCurrentThread(); var sw = Stopwatch.StartNew(); bytes = enc(); times[r] = sw.Elapsed.TotalMilliseconds; alloc += GC.GetAllocatedBytesForCurrentThread() - a0; }
            Array.Sort(times);
            File.WriteAllBytes(Path.Combine(outDir, cand + "_" + tag + ".bin"), bytes);
            manifest.Add(new() { ["cand"] = cand, ["cols"] = ncols, ["n"] = n, ["bytes"] = bytes.Length, ["rawBytes"] = raw.Length, ["encMs"] = times[reps / 2], ["encP95"] = times[(int)(reps * 0.95)],
                ["allocPerEnc"] = alloc / reps, ["gen0PerRep"] = (GC.CollectionCount(0) - g0) / (double)reps, ["check"] = check, ["note"] = note ?? "" });
        }
        // A: current custom protocol (exact-length array; payload written once)
        Emit("custom", () => FrameCodec.Build(hdr, feed.Bars.Time.RawArray, cols, lo));
        // C: Nino 4 (generated serializer; frame object needs the columns as one contiguous double[] -> an extra copy)
        Emit("nino", () => { var f = NinoFrame.From(hdr, raw); return NinoSerializer.Serialize(f); }, "includes building the double[] the type needs");
        // D: MessagePack 4: columns as one bin (raw bytes), header as fields
        Emit("msgpack-bin", () => MessagePackSerializer.Serialize(MpFrame.From(hdr, raw)), "includes copying the payload into byte[] Data");
        // D2: MessagePack with a float64 array (one 9-byte msgpack float per value)
        if (n <= 20000) Emit("msgpack-f64", () => MessagePackSerializer.Serialize(MpFrame64.From(hdr, raw)));
        // compression of the custom payload (header uncompressed), with and without byte-plane shuffle + time delta
        foreach (bool shuf in new[] { false, true })
        {
            string s = shuf ? "+shuffle" : "";
            Emit("deflate1" + s, () => Compress(raw, n, ncols, shuf, b => { var ms = new MemoryStream(); using (var z = new DeflateStream(ms, CompressionLevel.Fastest, true)) z.Write(b); return ms.ToArray(); }));
            Emit("deflate6" + s, () => Compress(raw, n, ncols, shuf, b => { var ms = new MemoryStream(); using (var z = new DeflateStream(ms, CompressionLevel.Optimal, true)) z.Write(b); return ms.ToArray(); }));
            Emit("brotli1" + s, () => Compress(raw, n, ncols, shuf, b => Brotli(b, 1)));
            Emit("brotli5" + s, () => Compress(raw, n, ncols, shuf, b => Brotli(b, 5)));
            Emit("zstd1" + s, () => Compress(raw, n, ncols, shuf, b => { using var c = new ZstdSharp.Compressor(1); return c.Wrap(b).ToArray(); }));
            Emit("zstd3" + s, () => Compress(raw, n, ncols, shuf, b => { using var c = new ZstdSharp.Compressor(3); return c.Wrap(b).ToArray(); }));
            Emit("lz4" + s, () => Compress(raw, n, ncols, shuf, b => { var o = new byte[K4os.Compression.LZ4.LZ4Codec.MaximumOutputSize(b.Length)]; int len = K4os.Compression.LZ4.LZ4Codec.Encode(b, o); return o.AsSpan(0, len).ToArray(); }));
        }
        // production path: FrameCodec deflate (pooled scratch buffers) with shuffle + time delta
        Emit("frame-deflate", () => FrameCodec.Build(hdr, feed.Bars.Time.RawArray, cols, lo, new FrameOptions { Compression = FrameCompression.Deflate, MinCompressBytes = 0 }));
        Console.Error.WriteLine("done " + tag);
    }
}
File.WriteAllText(Path.Combine(outDir, "manifest.json"), JsonSerializer.Serialize(manifest));

static byte[] Brotli(ReadOnlySpan<byte> b, int q) { var o = new byte[BrotliEncoder.GetMaxCompressedLength(b.Length)]; BrotliEncoder.TryCompress(b, o, out int w, q, 22); return o.AsSpan(0, w).ToArray(); }
// payload transform identical to FrameCodec's (time delta on column 0, then byte-plane shuffle); header kept raw
static byte[] Compress(byte[] frame, int n, int nc, bool shuffle, Func<byte[], byte[]> codec)
{
    int len = frame.Length - FrameCodec.HeaderBytes;
    byte[] p = frame.AsSpan(FrameCodec.HeaderBytes).ToArray();
    if (shuffle)
    {
        var d = MemoryMarshal.Cast<byte, double>(p.AsSpan(0, n * 8)); double prev = 0; for (int i = 0; i < n; i++) { double t = d[i]; d[i] = t - prev; prev = t; }
        var s = new byte[len]; FrameCodec.Shuffle(p, s, n, nc); p = s;
    }
    var c = codec(p);
    var o = new byte[FrameCodec.HeaderBytes + c.Length]; frame.AsSpan(0, FrameCodec.HeaderBytes).CopyTo(o); c.CopyTo(o, FrameCodec.HeaderBytes); return o;
}
static double Checksum(ReadOnlySpan<byte> payload, int n, int nc)
{
    var d = MemoryMarshal.Cast<byte, double>(payload); double s = 0;
    for (int c = 0; c < nc; c++) for (int i = 0; i < n; i++) { double v = d[c * n + i]; if (double.IsFinite(v)) s += v * (1 + (c % 7) * 0.01) + i * 1e-12; }
    return s;
}

[NinoType]
public partial class NinoFrame
{
    public int Kind, Rows, Cols, Start, Total, Seq, Ticks, KeepLo, KeepHi, ColOffset;
    public double Stamp, SentAt;
    public double[] Data = [];
    public static NinoFrame From(in FrameHeader h, byte[] raw) => new() { Kind = (int)h.Kind, Rows = h.Rows, Cols = h.Cols, Start = h.Start, Total = h.Total, Seq = h.Seq, Ticks = h.Ticks, KeepLo = h.KeepLo, KeepHi = h.KeepHi, ColOffset = h.ColOffset, Stamp = h.Stamp, SentAt = h.SentAt,
        Data = MemoryMarshal.Cast<byte, double>(raw.AsSpan(FrameCodec.HeaderBytes)).ToArray() };
}
[MessagePackObject]
public class MpFrame
{
    [Key(0)] public int Kind; [Key(1)] public int Rows; [Key(2)] public int Cols; [Key(3)] public int Start; [Key(4)] public int Total; [Key(5)] public int Seq;
    [Key(6)] public int Ticks; [Key(7)] public int KeepLo; [Key(8)] public int KeepHi; [Key(9)] public int ColOffset; [Key(10)] public double Stamp; [Key(11)] public double SentAt;
    [Key(12)] public byte[] Data = [];
    public static MpFrame From(in FrameHeader h, byte[] raw) => new() { Kind = (int)h.Kind, Rows = h.Rows, Cols = h.Cols, Start = h.Start, Total = h.Total, Seq = h.Seq, Ticks = h.Ticks, KeepLo = h.KeepLo, KeepHi = h.KeepHi, ColOffset = h.ColOffset, Stamp = h.Stamp, SentAt = h.SentAt, Data = raw.AsSpan(FrameCodec.HeaderBytes).ToArray() };
}
[MessagePackObject]
public class MpFrame64
{
    [Key(0)] public int Kind; [Key(1)] public int Rows; [Key(2)] public int Cols; [Key(3)] public int Start; [Key(4)] public int Total; [Key(5)] public int Seq;
    [Key(6)] public int Ticks; [Key(7)] public int KeepLo; [Key(8)] public int KeepHi; [Key(9)] public int ColOffset; [Key(10)] public double Stamp; [Key(11)] public double SentAt;
    [Key(12)] public double[] Data = [];
    public static MpFrame64 From(in FrameHeader h, byte[] raw) => new() { Kind = (int)h.Kind, Rows = h.Rows, Cols = h.Cols, Start = h.Start, Total = h.Total, Seq = h.Seq, Ticks = h.Ticks, KeepLo = h.KeepLo, KeepHi = h.KeepHi, ColOffset = h.ColOffset, Stamp = h.Stamp, SentAt = h.SentAt, Data = MemoryMarshal.Cast<byte, double>(raw.AsSpan(FrameCodec.HeaderBytes)).ToArray() };
}
