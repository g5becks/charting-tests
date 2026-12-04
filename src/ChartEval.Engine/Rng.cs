namespace ChartEval.Engine;

/// <summary>Deterministic xorshift64 RNG so every library/host sees identical data.</summary>
public sealed class Rng(ulong seed = 42)
{
    ulong _s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;
    double? _spare;

    public ulong Next() { _s ^= _s << 13; _s ^= _s >> 7; _s ^= _s << 17; return _s; }
    public double NextDouble() => (Next() >> 11) * (1.0 / (1UL << 53));

    public double NextGaussian()
    {
        if (_spare is { } s) { _spare = null; return s; }
        double u, v, r;
        do { u = NextDouble() * 2 - 1; v = NextDouble() * 2 - 1; r = u * u + v * v; } while (r >= 1 || r == 0);
        double f = Math.Sqrt(-2 * Math.Log(r) / r);
        _spare = v * f;
        return u * f;
    }
}
