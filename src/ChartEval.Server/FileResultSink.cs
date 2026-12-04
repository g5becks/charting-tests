using ChartEval.Charts.Bench;
namespace ChartEval.Server;
public sealed class FileResultSink : IBenchResultSink
{
    readonly string dir = Environment.GetEnvironmentVariable("CHARTEVAL_RESULTS") ?? Path.Combine(AppContext.BaseDirectory, "results");
    public string HostName => "server";
    public async Task WriteAsync(string name, string json)
    {
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, name + ".json"), json);
    }
    public void Done() { }
}
