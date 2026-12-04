// .NET-side micro benchmarks: isolates costs that the end-to-end harness cannot separate.
//   dotnet run -c Release --project src/ChartEval.Micro -- [out.json]
using System.Diagnostics;
using System.Text.Json;
using ChartEval.Charts.Charts;
using ChartEval.Engine;
using SkiaSharp;

var results = new List<object>();
static (double median, double min, long allocPerOp) Time(Action a, int warm = 3, int reps = 10)
{
    for (int i = 0; i < warm; i++) a();
    var xs = new double[reps];
    long a0 = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < reps; i++) { var sw = Stopwatch.StartNew(); a(); xs[i] = sw.Elapsed.TotalMilliseconds; }
    long alloc = (GC.GetAllocatedBytesForCurrentThread() - a0) / reps;
    Array.Sort(xs);
    return (xs[reps / 2], xs[0], alloc);
}
void Log(string what, object o) { Console.WriteLine($"{what,-58} {JsonSerializer.Serialize(o)}"); results.Add(new { what, o }); }

var configs = new List<(int n, int ind, int vis)>
{
    (10_000, 4, 500), (10_000, 4, 2000), (100_000, 4, 500), (100_000, 4, 2000), (1_000_000, 4, 500), (1_000_000, 4, 2000),
    (100_000, 1, 500), (100_000, 10, 500), (100_000, 25, 500),
};

foreach (var (n, ind, vis) in configs)
{
    var tag = $"n={n} ind={ind} vis={vis}";
    var sw = Stopwatch.StartNew();
    long a0 = GC.GetTotalAllocatedBytes(true);
    var m = ChartModel.Create(n, ind);
    Log($"engine.create {tag}", new { ms = sw.Elapsed.TotalMilliseconds, allocMB = (GC.GetTotalAllocatedBytes(true) - a0) / 1e6 });

    // ---- ScottPlot (custom viewport-only plottables, zero-copy engine buffers), DPR 2 ----
    var r = new ScottPlotRenderer(m) { Dpr = 2 };
    r.SetView(n - vis, n - 1);
    foreach (var (fmt, q, fast, label) in new[] { (SKEncodedImageFormat.Png, 100, false, "Png(default zlib6)"), (SKEncodedImageFormat.Png, 100, true, "Png(fast zlib1)"), (SKEncodedImageFormat.Jpeg, 85, false, "Jpeg q85"), (SKEncodedImageFormat.Webp, 80, false, "Webp q80") })
    {
        r.Format = fmt; r.Quality = q; r.FastPng = fast;
        byte[]? last = null;
        var t = Time(() => last = r.Render());
        Log($"scottplot.render+encode {label} {tag}", new { t.median, t.min, allocKB = t.allocPerOp / 1024, bytesKB = last!.Length / 1024 });
    }
    r.Format = SKEncodedImageFormat.Png; r.FastPng = true;
    // raster-only cost (no encode), to separate drawing from compression
    {
        int pw = 2400, ph = 1400;
        var t = Time(() =>
        {
            using var s = SKSurface.Create(new SKImageInfo(pw, ph));
            s.Canvas.Scale(2);
            r.Price.Render(s.Canvas, new ScottPlot.PixelRect(0, 1200, 504, 0));
            r.Rsi.Render(s.Canvas, new ScottPlot.PixelRect(0, 1200, 700, 504));
        });
        Log($"scottplot.raster-only {tag}", new { t.median, t.min, allocKB = t.allocPerOp / 1024 });
    }
    // ScottPlot's built-in CandlestickPlot: needs a materialised OHLC list and iterates every candle each frame.
    if (ind == 4)
    {
        sw.Restart(); a0 = GC.GetTotalAllocatedBytes(true);
        var rb = new ScottPlotRenderer(m, useBuiltInCandles: true) { Dpr = 2, Format = SKEncodedImageFormat.Png };
        Log($"scottplot.builtin-candles.copy {tag}", new { ms = sw.Elapsed.TotalMilliseconds, allocMB = (GC.GetTotalAllocatedBytes(true) - a0) / 1e6 });
        rb.SetView(n - vis, n - 1);
        var t = Time(() =>
        {
            using var s = SKSurface.Create(new SKImageInfo(2400, 1400));
            s.Canvas.Scale(2);
            rb.Price.Render(s.Canvas, new ScottPlot.PixelRect(0, 1200, 504, 0));
        }, 2, 5);
        Log($"scottplot.builtin-candles.raster(price pane) {tag}", new { t.median, t.min });
        var t2 = Time(() =>
        {
            using var s = SKSurface.Create(new SKImageInfo(2400, 1400));
            s.Canvas.Scale(2);
            r.Price.Render(s.Canvas, new ScottPlot.PixelRect(0, 1200, 504, 0));
        }, 2, 5);
        Log($"scottplot.custom-candles.raster(price pane) {tag}", new { t2.median, t2.min });
    }

    // ---- What a JS chart (LWC) must receive: full history, columnar float64 ----
    {
        long bytes = (long)n * (6 + ind) * 8;
        var buf = new byte[1 << 20];
        var t = Time(() =>
        {
            foreach (var col in new[] { m.Bars.Open, m.Bars.High, m.Bars.Low, m.Bars.Close, m.Bars.Volume }.Concat(m.Indicators.Select(i => i.Values)))
                for (int off = 0; off < n; off += buf.Length / 8)
                    Buffer.BlockCopy(col.RawArray, off * 8, buf, 0, Math.Min(buf.Length / 8, n - off) * 8);
        }, 2, 5);
        Log($"lwc.binary-pack {tag}", new { t.median, payloadMB = bytes / 1e6, base64MB_webview = bytes * 4 / 3 / 1e6 });
    }
    // naive wrapper alternative: JSON array of per-candle objects (what most Blazor chart wrappers do)
    if (n <= 100_000 && ind == 4)
    {
        string? json = null;
        var t = Time(() =>
        {
            var arr = new object[n];
            for (int i = 0; i < n; i++) arr[i] = new { time = m.Bars.Time[i], open = m.Bars.Open[i], high = m.Bars.High[i], low = m.Bars.Low[i], close = m.Bars.Close[i] };
            json = JsonSerializer.Serialize(arr);
        }, 1, 3);
        Log($"naive.json-objects(candles only) {tag}", new { t.median, sizeMB = json!.Length / 1e6, allocMB = t.allocPerOp / 1e6 });
    }
}

// ---- incremental update cost in the engine itself ----
{
    var m = ChartModel.Create(100_000, 25);
    var t = Time(() => m.UpdateLastBar(), 10, 200);
    Log("engine.update-last (25 indicators)", new { t.median, allocB = t.allocPerOp });
    t = Time(() => m.AppendBar(), 10, 200);
    Log("engine.append (25 indicators)", new { t.median, allocB = t.allocPerOp });
}

var outPath = args.Length > 0 ? args[0] : "micro.json";
File.WriteAllText(outPath, JsonSerializer.Serialize(new { env = new { dotnet = Environment.Version.ToString(), os = System.Runtime.InteropServices.RuntimeInformation.OSDescription, cpu = Environment.ProcessorCount }, results }, new JsonSerializerOptions { WriteIndented = true }));
