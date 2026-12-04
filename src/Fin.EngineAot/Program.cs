using ChartEval.Engine;
var sw = System.Diagnostics.Stopwatch.StartNew();
var m = ChartModel.Create(100_000, 25);
for (int i = 0; i < 10_000; i++) { if (i % 10 == 0) m.AppendBar(); else m.UpdateLastBar(); }
var bytes = Wire.EncodeHistory(m);
Console.WriteLine(Fin.Core.JsonOut.Write(new Dictionary<string, object?> { ["bars"] = m.Bars.Count, ["indicators"] = m.Indicators.Count, ["historyBytes"] = bytes.Length, ["ms"] = sw.Elapsed.TotalMilliseconds, ["aot"] = !System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported }));
