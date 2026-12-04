using ChartEval.Engine;
using Fin.Lc;
using Fin.Sp;
using LiveChartsCore.SkiaSharpView.SKCharts;
using SkiaSharp;

var outDir = args.Length > 0 ? args[0] : ".";
var m = ChartModel.Create(10_000, 4);
var sp = new SpFinancialChart();
sp.Load(m, 300);
sp.ApplyTheme(Fin.Core.ChartTheme.Dark);
sp.SetCrosshair(new ScottPlot.Coordinates(9850, m.Bars.Close[9850]));
using (var surf = SKSurface.Create(new SKImageInfo(1200, 700)))
{
    sp.Multiplot.Render(surf.Canvas, new ScottPlot.PixelRect(0, 1200, 700, 0));
    using var img = surf.Snapshot(); using var d = img.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(Path.Combine(outDir, "check_scottplot.png"), d.ToArray());
}
var lc = new LcFinancialChart();
lc.Load(m, 300);
var price = new SKCartesianChart { Width = 1200, Height = 500, Series = lc.PriceSeries, XAxes = lc.PriceX, YAxes = lc.PriceY, Sections = lc.PriceSections, Background = lc.Background };
var rsi = new SKCartesianChart { Width = 1200, Height = 200, Series = lc.RsiSeries, XAxes = lc.RsiX, YAxes = lc.RsiY, Sections = lc.RsiSections, Background = lc.Background };
using (var surf = SKSurface.Create(new SKImageInfo(1200, 700)))
{
    using (var a = price.GetImage()) surf.Canvas.DrawImage(a, 0, 0);
    using (var b = rsi.GetImage()) surf.Canvas.DrawImage(b, 0, 500);
    using var img = surf.Snapshot(); using var d = img.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(Path.Combine(outDir, "check_livecharts.png"), d.ToArray());
}
Console.WriteLine("ok");
