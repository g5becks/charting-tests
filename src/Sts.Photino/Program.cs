using System.Runtime.InteropServices;
using BlazorBlueprint.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Photino.Blazor;
using Sts.Workspace;

namespace Sts.Photino;

// Architecture B (desktop): Photino.Blazor = BlazorWebView core + the OS WebView (WKWebView on macOS), in-process.
// The workspace calls .NET services directly; no HTTP server, no local ports.
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        MacActivity.Begin();
        var builder = PhotinoBlazorAppBuilder.CreateDefault(args);
        builder.Services.AddBlazorBlueprintComponents();
        if (Environment.GetEnvironmentVariable("STS_DEBUG") == "1") builder.Services.AddLogging(b => b.AddSimpleConsole().SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Information));
        builder.Services.AddSingleton<IHostInfo, DesktopHostInfo>();
        builder.RootComponents.Add<StsRoutes>("#app");
        var app = builder.Build();
        app.MainWindow.SetLogVerbosity(0).SetTitle("STS (Photino)").SetSize(1540, 800).SetLeft(20).SetTop(20);
        if (Environment.GetEnvironmentVariable("STS_EXIT") == "1") app.MainWindow.SetTopMost(true);
        app.MainWindow.RegisterWindowCreatedHandler((_, _) => MacActivity.Activate());
        if (Environment.GetEnvironmentVariable("STS_DEBUG") == "1")
            app.MainWindow.RegisterWebMessageReceivedHandler((_, m) => { if (m.StartsWith("__diag:")) Console.Error.WriteLine("JS " + m); else Console.Error.WriteLine("IPC " + m[..Math.Min(160, m.Length)]); });
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.Error.WriteLine("FATAL " + e.ExceptionObject);
        app.Run();
    }
}

sealed class DesktopHostInfo : IHostInfo
{
    readonly string? dir = Environment.GetEnvironmentVariable("STS_RESULTS");
    public string Name => "Photino";
    public string? StartPath => Environment.GetEnvironmentVariable("STS_START");
    public async Task WriteResultAsync(string name, string json)
    {
        if (dir is null) return;
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, Path.GetFileName(name) + ".json"), json);
    }
    public void Done()
    {
        if (Environment.GetEnvironmentVariable("STS_EXIT") == "1") _ = Task.Run(async () => { await Task.Delay(1500); Environment.Exit(0); });
    }
}

/// <summary>Benchmark hygiene only: opt out of App Nap and bring the window to the front (WebKit throttles hidden apps).</summary>
static class MacActivity
{
    const string Objc = "/usr/lib/libobjc.A.dylib";
    [DllImport(Objc)] static extern IntPtr objc_getClass(string name);
    [DllImport(Objc)] static extern IntPtr sel_registerName(string name);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr r, IntPtr s);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern IntPtr SendStr(IntPtr r, IntPtr s, string a);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern IntPtr SendActivity(IntPtr r, IntPtr s, ulong options, IntPtr reason);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern void SendBool(IntPtr r, IntPtr s, bool b);
    static IntPtr token;
    public static void Activate()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var app = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
        SendBool(app, sel_registerName("activateIgnoringOtherApps:"), true);
    }
    public static void Begin()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var pi = Send(objc_getClass("NSProcessInfo"), sel_registerName("processInfo"));
        var reason = SendStr(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), "chart benchmark");
        token = SendActivity(pi, sel_registerName("beginActivityWithOptions:reason:"), 0x00FFFFFFUL | 0xFF00000000UL, reason);
    }
}
