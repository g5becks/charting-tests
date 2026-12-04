namespace Fin.Core;
/// <summary>Append-only diagnostic trace (file when CHARTEVAL_RESULTS is set, otherwise console).</summary>
public static class Trace
{
    static readonly object gate = new();
    public static string? Path { get; set; }
    public static void Write(string msg)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {msg}";
        Console.WriteLine(line);
        if (Path is null) return;
        lock (gate) { try { File.AppendAllText(Path, line + Environment.NewLine); } catch { } }
    }
}
