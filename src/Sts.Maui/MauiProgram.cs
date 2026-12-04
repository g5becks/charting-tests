using BlazorBlueprint.Components;
using Fin.Core;
using Fin.Maui;
using SkiaSharp.Views.Maui.Controls.Hosting;
using Sts.Workspace;

namespace Sts.Maui;

public interface IStartPath { string? Path { get; } }

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        Sts.Workspace.StsRoutes.ExtraAssemblies.Add(typeof(MauiProgram).Assembly);
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().UseSkiaSharp();
        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddBlazorBlueprintComponents();
        var info = new MauiHostInfo();
        builder.Services.AddSingleton<IHostInfo>(info);
        builder.Services.AddSingleton<IStartPath>(info);
        builder.Services.AddSingleton<WorkspaceState>();      // native ScottPlot comparison page only
        builder.Services.AddSingleton<NativeChartHost>();
        builder.Services.AddSingleton<MainPage>();
        return builder.Build();
    }
}

sealed class MauiHostInfo : IHostInfo, IStartPath
{
    public static Microsoft.AspNetCore.Components.WebView.Maui.BlazorWebView? WebView; public static AbsoluteLayout? Overlay;

    /// <summary>UIKit hit-test at a point in WebView coordinates: which view would receive a real click there.</summary>
    public static string? HitTest(double x, double y)
    {
        string? res = null;
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            var root = (Overlay?.Parent as VisualElement)?.Handler?.PlatformView as UIKit.UIView;
            var hit = root?.HitTest(new CoreGraphics.CGPoint(x, y), null);
            res = hit is null ? null : hit.GetType().Name + (hit is WebKit.WKWebView || hit.Superview is WebKit.WKWebView || hit.Superview?.Superview is WebKit.WKWebView ? " (web content)" : " (native view)");
        }).Wait(2000);
        return res;
    }

    /// <summary>Window snapshot: WKWebView.TakeSnapshot, then any visible native overlay views drawn on top in z-order.</summary>
    public async Task<string?> SnapshotAsync(string name)
    {
        if (dir is null || WebView?.Handler?.PlatformView is not WebKit.WKWebView wk) return null;
        var file = System.IO.Path.Combine(dir, System.IO.Path.GetFileName(name) + ".png");
        await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var img = await wk.TakeSnapshotAsync(new WebKit.WKSnapshotConfiguration());
            var size = wk.Bounds.Size;
            var r = new UIKit.UIGraphicsImageRenderer(size);
            var composed = r.CreateImage(ctx =>
            {
                img.Draw(new CoreGraphics.CGRect(0, 0, size.Width, size.Height));
                if (Overlay is not null)
                    foreach (var v in Overlay.Children.OfType<View>())
                        if (v.IsVisible && v.Handler?.PlatformView is UIKit.UIView uv) uv.DrawViewHierarchy(uv.Frame, false);
            });
            composed.AsPNG()!.Save(file, true);
        });
        return System.IO.Path.GetFileName(file);
    }

    readonly string? dir = Environment.GetEnvironmentVariable("STS_RESULTS");
    public string Name => "MAUI Hybrid";
    // MAUI uses BlazorWebView.StartPath (navigating after startup stalls WKWebView on Catalyst; see v2 report)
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
