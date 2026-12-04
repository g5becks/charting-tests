using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using Sts.Core;
using Sts.Workspace;

// Protocol + placement tests. Exit code = number of failures. Writes a malformed-frame corpus for the JS decoder test.
int pass = 0, fail = 0; var log = new List<object>();
void T(string name, bool ok, string? detail = null) { if (ok) pass++; else fail++; log.Add(new { name, ok, detail }); Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name} {detail}"); }
void Throws(string name, Action a) { try { a(); T(name, false, "no exception"); } catch (Exception ex) when (ex is InvalidDataException or ArgumentException or OverflowException) { T(name, true, ex.GetType().Name + ": " + ex.Message); } catch (Exception ex) { T(name, false, "unexpected " + ex.GetType().Name + ": " + ex.Message); } }
var corpus = args.Length > 0 ? args[0] : "corpus"; Directory.CreateDirectory(corpus);
var manifest = new List<object>();
void Save(string name, byte[] b, bool valid) { File.WriteAllBytes(Path.Combine(corpus, name + ".bin"), b); manifest.Add(new { name, valid, bytes = b.Length }); }

// ---------- fixtures ----------
var rnd = new Random(7); int N = 3000, C = 6;
var time = new long[N]; for (int i = 0; i < N; i++) time[i] = 1_700_000_000 + i * 300L;
var cols = Enumerable.Range(0, C - 1).Select(c => Enumerable.Range(0, N).Select(i => c == 4 ? (double)rnd.Next(1000, 9000) : 100 + Math.Sin(i * 0.01 + c) * 5 + rnd.NextDouble()).ToArray()).ToList();
cols[2][17] = double.NaN;   // gaps must survive
FrameHeader H(int rows, FrameKind k = FrameKind.Load) => new(k, rows, C, 0, N, 42, 3, -1, -1, 0, 1234.5, 6789.25);

// ---------- round trips ----------
foreach (var comp in new[] { FrameCompression.None, FrameCompression.Deflate })
foreach (var pre in new[] { true, false })
foreach (var rows in new[] { 1, 100, N })
{
    var opt = new FrameOptions { Compression = comp, Precondition = pre, MinCompressBytes = 0 };
    var f = FrameCodec.Build(H(rows), time, cols, 0, opt);
    var (h, p) = FrameCodec.Read(f);
    bool same = h.Rows == rows && h.Cols == C && h.Seq == 42 && h.Ticks == 3 && h.Stamp == 1234.5 && h.SentAt == 6789.25;
    for (int i = 0; i < rows && same; i++) { if (p[i] != time[i]) same = false; for (int c = 0; c < C - 1 && same; c++) { double a = p[(c + 1) * rows + i], b = cols[c][i]; if (!(a.Equals(b))) same = false; } }
    T($"roundtrip {comp} pre={pre} rows={rows}", same, $"{f.Length} bytes flags={h.Flags}");
    if (rows == 100) Save($"valid_{comp}_{pre}", f, true);
}
// tail frames are never compressed
{ var f = FrameCodec.Build(H(2, FrameKind.Tail), time, cols, 0, new FrameOptions { Compression = FrameCompression.Deflate, MinCompressBytes = 0 }); T("tail frame uncompressed", (BinaryPrimitives.ReadUInt16LittleEndian(f.AsSpan(46)) & 1) == 0); }
// deterministic header: identical bytes for identical input; bytes 44..47 = version, flags (never garbage)
{
    var a = FrameCodec.Build(H(100), time, cols, 0); var b = FrameCodec.Build(H(100), time, cols, 0);
    T("deterministic bytes", a.AsSpan().SequenceEqual(b));
    T("version at 44", BinaryPrimitives.ReadUInt16LittleEndian(a.AsSpan(44)) == FrameCodec.Version);
    T("flags at 46 = 0 (uncompressed)", BinaryPrimitives.ReadUInt16LittleEndian(a.AsSpan(46)) == 0);
    T("exact length", a.Length == 64 + 100 * C * 8);
}
// ---------- malformed / hostile ----------
var good = FrameCodec.Build(H(100), time, cols, 0);
var goodZ = FrameCodec.Build(H(N), time, cols, 0, new FrameOptions { Compression = FrameCompression.Deflate, MinCompressBytes = 0 });
byte[] Mut(byte[] src, Action<byte[]> m) { var c = (byte[])src.Clone(); m(c); return c; }
var bad = new List<(string, byte[])>
{
    ("empty", []), ("header-only-truncated-10", good[..10]), ("header-63", good[..63]), ("payload-truncated", good[..(good.Length - 8)]), ("payload-extra-byte", [.. good, 0]),
    ("bad-magic", Mut(good, b => b[0] ^= 0xFF)), ("bad-version", Mut(good, b => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(44), 99))),
    ("unknown-flag", Mut(good, b => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(46), 0x80))), ("bad-kind", Mut(good, b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), 77))),
    ("negative-rows", Mut(good, b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8), -5))), ("huge-rows", Mut(good, b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8), int.MaxValue))),
    ("huge-cols", Mut(good, b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(12), 100_000))), ("rows-cols-overflow", Mut(good, b => { BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8), 3_999_999); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(12), 512); })),
    ("compressed-truncated", goodZ[..(goodZ.Length / 2)]), ("compressed-garbage", Mut(goodZ, b => { for (int i = 64; i < b.Length; i += 7) b[i] ^= 0x5A; })),
    ("compressed-flag-on-raw", Mut(good, b => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(46), 1))),
};
// decompression bomb: header claims 100 rows x 6 cols, deflate stream inflates to 64 MB of zeros
{
    var ms = new MemoryStream(); using (var z = new DeflateStream(ms, CompressionLevel.SmallestSize, true)) z.Write(new byte[64 << 20]);
    var hdr = good[..64].ToArray(); BinaryPrimitives.WriteUInt16LittleEndian(hdr.AsSpan(46), 1);
    bad.Add(("deflate-bomb-64MB", [.. hdr, .. ms.ToArray()]));
}
foreach (var (name, b) in bad) { Throws("reject " + name, () => FrameCodec.Read(b)); Save("bad_" + name, b, false); }
// fuzz: random single-byte corruption of the header must either decode with valid fields or be rejected — never crash/hang
{
    int ok = 0, rej = 0, crash = 0; var r = new Random(1);
    for (int k = 0; k < 20000; k++)
    {
        var src = k % 2 == 0 ? good : goodZ; var c = (byte[])src.Clone(); c[r.Next(0, 64)] ^= (byte)(1 << r.Next(8)); if (r.Next(4) == 0) c = c[..r.Next(0, c.Length)];
        try { FrameCodec.Read(c, 8 << 20); ok++; } catch (Exception ex) when (ex is InvalidDataException or ArgumentException or OverflowException) { rej++; } catch { crash++; }
    }
    T("fuzz 20k header mutations: no unexpected exception types", crash == 0, $"decoded {ok}, rejected {rej}, other {crash}");
}

// ---------- placement ----------
DisplayInfo D(int i, bool primary, Rect b, double s, int menu = 25) => new(i, PlacementMath.KeyOf(b, s), primary, b, b with { Y = b.Y + menu, H = b.H - menu }, s);
var laptop = D(0, true, new Rect(0, 0, 1470, 956), 2);
var leftMon = D(1, false, new Rect(-2560, -300, 2560, 1440), 1);      // external monitor to the LEFT and partly ABOVE the primary
var aboveMon = D(2, false, new Rect(0, -2160, 3840, 2160), 1.5);      // 4K above the laptop, different scale
var docked = new List<DisplayInfo> { laptop, leftMon, aboveMon };
var undocked = new List<DisplayInfo> { laptop };
{
    var onLeft = new Rect(-2400, -200, 1200, 800);
    var p = PlacementMath.Capture(onLeft, docked, "Normal");
    T("capture: window on left monitor -> display 1", p.DisplayIndex == 1 && p.Relative == new Rect(160, 100, 1200, 800), $"{p.DisplayKey} rel {p.Relative}");
    var (f1, d1, how1) = PlacementMath.Restore(p, docked);
    T("restore same layout -> same frame", f1 == onLeft && d1.Index == 1, how1);
    var (f2, d2, how2) = PlacementMath.Restore(p, undocked);
    T("undocked: falls back to primary, reachable", d2.Primary && PlacementMath.Reachable(f2, undocked) && how2 == "fallback-primary", $"{f2} {how2}");
    var onAbove = new Rect(400, -1800, 1600, 900); var pa = PlacementMath.Capture(onAbove, docked, "Normal");
    T("capture: window on monitor above (negative Y) -> display 2", pa.DisplayIndex == 2, pa.Relative.ToString());
    T("restore above", PlacementMath.Restore(pa, docked).frame == onAbove);
    // display re-arranged (same monitor, moved to the right): key differs, geometry differs -> primary fallback, still reachable
    var moved = new List<DisplayInfo> { laptop, D(1, false, new Rect(1470, 0, 2560, 1440), 1) };
    var (f3, _, how3) = PlacementMath.Restore(p, moved);
    T("monitor re-arranged -> reachable", PlacementMath.Reachable(f3, moved), $"{f3} {how3}");
    // window larger than the fallback display is shrunk to the work area
    var big = PlacementMath.Capture(new Rect(-2560, -300, 2560, 1440), docked, "Normal");
    var (f4, _, _) = PlacementMath.Restore(big, undocked);
    T("oversized window clamped into laptop work area", f4.W <= laptop.WorkArea.W && f4.H <= laptop.WorkArea.H && PlacementMath.Reachable(f4, undocked), f4.ToString());
    T("unreachable detection: title bar off all displays", !PlacementMath.Reachable(new Rect(-5000, 200, 800, 600), undocked) && !PlacementMath.Reachable(new Rect(100, 2000, 800, 600), undocked));
    T("reachable when 120px of title bar visible", PlacementMath.Reachable(new Rect(1470 - 130, 100, 800, 600), undocked));
    T("mixed DPI identities differ", aboveMon.Key != leftMon.Key && aboveMon.Key.EndsWith("@1.5"));
}
// Cocoa conversions (macOS): primary 1470x956; external 2560x1440 to the left, its bottom 300 px below primary's bottom
{
    int ph = 956;
    var extCocoa = new Rect(-2560, -184, 2560, 1440);   // Cocoa y up: bottom at -184
    var td = PlacementMath.FromCocoa(extCocoa, ph);
    T("cocoa->topdown monitor", td == new Rect(-2560, -300, 2560, 1440), td.ToString());
    T("cocoa->topdown primary", PlacementMath.FromCocoa(new Rect(0, 0, 1470, 956), ph) == new Rect(0, 0, 1470, 956));
    var aboveCocoa = new Rect(0, 956, 3840, 2160);
    T("cocoa->topdown above", PlacementMath.FromCocoa(aboveCocoa, ph) == new Rect(0, -2160, 3840, 2160));
    // window on ext: PhotinoX reports y relative to ext's top edge; convert both ways
    int yRel = 100; int ytd = PlacementMath.TopDownYFromScreenRelative(yRel, extCocoa, ph);
    T("window y: screen-relative -> top-down", ytd == -200, ytd.ToString());
    T("window y: inverse", PlacementMath.ScreenRelativeYFromTopDown(ytd, extCocoa, ph) == yRel);
    T("window y on primary is identity", PlacementMath.TopDownYFromScreenRelative(77, new Rect(0, 0, 1470, 956), ph) == 77);
}
File.WriteAllText(Path.Combine(corpus, "manifest.json"), JsonSerializer.Serialize(manifest));
File.WriteAllText(Path.Combine(corpus, "dotnet-results.json"), JsonSerializer.Serialize(new { pass, fail, log }));
Console.WriteLine($"\n{pass} passed, {fail} failed");
return fail;
