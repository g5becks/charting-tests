using ChartEval.Charts.Bench;
using Microsoft.Extensions.DependencyInjection;
using Photino.Blazor;
using Radzen;

namespace ChartEval.Hybrid;

public sealed record StartPath(string? Path);

public sealed class FileResultSink : IBenchResultSink
{
    readonly string dir = Environment.GetEnvironmentVariable("CHARTEVAL_RESULTS") ?? Path.Combine(AppContext.BaseDirectory, "results");
    public string HostName => "hybrid";
    public async Task WriteAsync(string name, string json)
    {
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, name + ".json"), json);
    }
    public void Done()
    {
        if (Environment.GetEnvironmentVariable("CHARTEVAL_EXIT") == "1")
            _ = Task.Run(async () =>
            {
                await Task.Delay(int.TryParse(Environment.GetEnvironmentVariable("CHARTEVAL_EXIT_DELAY_MS"), out var d) ? d : 2500);
                Environment.Exit(0);
            });
    }
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        MacActivity.Begin();
        var builder = PhotinoBlazorAppBuilder.CreateDefault(args);
        builder.Services.AddRadzenComponents();
        builder.Services.AddSingleton<IBenchResultSink, FileResultSink>();
        builder.Services.AddSingleton(new StartPath(Environment.GetEnvironmentVariable("CHARTEVAL_START")));
        builder.RootComponents.Add<HybridRoot>("app");
        var app = builder.Build();
        app.MainWindow.SetLogVerbosity(0).SetTitle("ChartEval Hybrid (BlazorWebView)").SetSize(1300, 1000).SetLeft(40).SetTop(40).SetTopMost(true);
        app.MainWindow.RegisterWindowCreatedHandler((_, _) => MacActivity.Activate());
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.Error.WriteLine("FATAL " + e.ExceptionObject);
        app.Run();
    }
}
