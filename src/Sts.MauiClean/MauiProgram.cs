using BlazorBlueprint.Components;
using Sts.Workspace;

namespace Sts.Maui;

public interface IStartPath { string? Path { get; } }

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddBlazorBlueprintComponents();
        var info = new MauiHostInfo();
        builder.Services.AddSingleton<IHostInfo>(info);
        builder.Services.AddSingleton<IStartPath>(info);
        builder.Services.AddSingleton<MainPage>();
        return builder.Build();
    }
}

sealed class MauiHostInfo : IHostInfo, IStartPath
{
    readonly string? dir = Environment.GetEnvironmentVariable("STS_RESULTS");
    public string Name => "MAUI Hybrid (clean)";
    public string? Path => Environment.GetEnvironmentVariable("STS_START");
    public async Task WriteResultAsync(string name, string json)
    {
        if (dir is null) return;
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(System.IO.Path.Combine(dir, System.IO.Path.GetFileName(name) + ".json"), json);
    }
    public void Done()
    {
        if (Environment.GetEnvironmentVariable("STS_EXIT") == "1") _ = Task.Run(async () => { await Task.Delay(1500); Environment.Exit(0); });
    }
}
