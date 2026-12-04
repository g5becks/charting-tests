namespace ChartEval.Charts.Bench;

public sealed class Phase
{
    public string Name { get; set; } = "";
    public double WallStartMs { get; set; }
    public double WallEndMs { get; set; }
    public List<double> Ms { get; set; } = new();
    public long AllocBytes { get; set; }
    public double DotnetCpuMs { get; set; }
    public double IpcInBytes { get; set; }
    public double IpcOutBytes { get; set; }
    public double IpcInMsgs { get; set; }
    public double IpcOutMsgs { get; set; }
    public long PayloadBytes { get; set; }
    public Dictionary<string, double?> Summary => Summarize(Ms);
    public object? Extra { get; set; }

    public static Dictionary<string, double?> Summarize(IReadOnlyList<double> xs)
    {
        if (xs.Count == 0) return new() { ["count"] = 0 };
        var s = xs.OrderBy(x => x).ToArray();
        double Q(double p) => s[Math.Min(s.Length - 1, (int)Math.Floor(p * s.Length))];
        return new()
        {
            ["count"] = s.Length, ["min"] = s[0], ["median"] = Q(0.5), ["p95"] = Q(0.95), ["max"] = s[^1], ["mean"] = s.Average(),
        };
    }
}
