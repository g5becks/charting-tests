using System.Text;
using System.Text.Json;
namespace Sts.Core;

/// <summary>Alternative encodings used only by the transfer benchmark (the chart path uses ChartFeed's binary frames).</summary>
public static class Wire
{
    static IEnumerable<double[]> Cols(ChartFeed f)
    {
        var b = f.Bars; yield return b.Open.RawArray; yield return b.High.RawArray; yield return b.Low.RawArray; yield return b.Close.RawArray; yield return b.Volume.RawArray;
        foreach (var o in f.Outputs) { yield return o.A.RawArray; if (o.B is not null) yield return o.B.RawArray; }
    }

    /// <summary>{"c":[[t...],[o...],...]} with null for NaN.</summary>
    public static string JsonColumns(ChartFeed f, int lo, int hi)
    {
        using var ms = new MemoryStream(); using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject(); w.WriteStartArray("c");
            w.WriteStartArray(); for (int i = lo; i < hi; i++) w.WriteNumberValue(f.Bars.Time[i]); w.WriteEndArray();
            foreach (var c in Cols(f)) { w.WriteStartArray(); for (int i = lo; i < hi; i++) { var v = c[i]; if (double.IsFinite(v)) w.WriteNumberValue(v); else w.WriteNullValue(); } w.WriteEndArray(); }
            w.WriteEndArray(); w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    /// <summary>[{"time":..,"open":..,...,"v0":..},...] — the per-point object shape charting APIs usually ask for.</summary>
    public static string JsonObjects(ChartFeed f, int lo, int hi)
    {
        var cols = Cols(f).ToArray(); string[] names = ["open", "high", "low", "close", "volume"];
        using var ms = new MemoryStream(); using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartArray();
            for (int i = lo; i < hi; i++)
            {
                w.WriteStartObject(); w.WriteNumber("time", f.Bars.Time[i]);
                for (int c = 0; c < cols.Length; c++) { var v = cols[c][i]; var name = c < 5 ? names[c] : "v" + (c - 5); if (double.IsFinite(v)) w.WriteNumber(name, v); }
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    /// <summary>double?[][] passed as an interop argument (Blazor's own JSON serialisation).</summary>
    public static double?[][] Columns(ChartFeed f, int lo, int hi)
    {
        var list = new List<double?[]>();
        var t = new double?[hi - lo]; for (int i = lo; i < hi; i++) t[i - lo] = f.Bars.Time[i]; list.Add(t);
        foreach (var c in Cols(f)) { var a = new double?[hi - lo]; for (int i = lo; i < hi; i++) a[i - lo] = double.IsFinite(c[i]) ? c[i] : null; list.Add(a); }
        return list.ToArray();
    }
}
