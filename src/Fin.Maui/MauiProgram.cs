using Fin.Core;
using Fin.UI;
using Microsoft.Extensions.Logging;
using SkiaSharp.Views.Maui.Controls.Hosting;
#if HAS_LIVECHARTS
using LiveChartsCore.SkiaSharpView.Maui;
#endif

namespace Fin.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var resultsDir = Environment.GetEnvironmentVariable("CHARTEVAL_RESULTS");
        if (resultsDir is not null) { Directory.CreateDirectory(resultsDir); Fin.Core.Trace.Path = System.IO.Path.Combine(resultsDir, "maui-trace.log"); }
        Fin.Core.Trace.Write("startup");
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().UseSkiaSharp()
#if HAS_LIVECHARTS
            .UseLiveCharts()
#endif
            ;
#if HAS_LIVECHARTS
        LiveChartsCore.LiveCharts.Configure(c => { });
        LiveChartsCore.LiveCharts.RenderingSettings.UseGPU = Environment.GetEnvironmentVariable("CHARTEVAL_GPU") == "1";
#endif
        builder.Services.AddMauiBlazorWebView();
        builder.Logging.AddProvider(new TraceLoggerProvider()).SetMinimumLevel(LogLevel.Warning);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Fin.Core.Trace.Write("FATAL " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Fin.Core.Trace.Write("UNOBSERVED " + e.Exception);
        builder.Services.AddSingleton<WorkspaceState>();
        builder.Services.AddSingleton<NativeChartHost>();
        builder.Services.AddSingleton<IChartPlatform, MauiChartPlatform>();
        builder.Services.AddSingleton(new StartPath(Environment.GetEnvironmentVariable("CHARTEVAL_START")));
        builder.Services.AddSingleton<MainPage>();
        return builder.Build();
    }
}

public sealed record StartPath(string? Path);
