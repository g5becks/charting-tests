using Microsoft.Extensions.DependencyInjection;
using Photino.Blazor;
using Photino.NET;
using Probe;

// PhotinoX.Blazor 5.5.0: one app, shared root services, CreateWindow<T>() at runtime (UI thread via dispatcher, and
// directly from a background thread), then close the main window.
static class Program
{
    static async Task<int> Main()
    {
        var b = PhotinoBlazorApp.CreateBuilder([]);
        b.Services.AddSingleton<Shared>(); b.Services.AddScoped<PerScope>();
        b.RootComponents.Add<Hello>("#app", new Dictionary<string, object?> { ["Name"] = "main" });
        b.ConfigureApplication(a => a.ShutdownMode = PhotinoShutdownMode.OnLastWindowClose);
        b.ConfigureMainWindow(w => w.SetTitle("main").SetSize(500, 300).SetLocation(new System.Drawing.Point(80, 80)));
        await using var app = b.Build();
        var dispatcher = app.MainBlazorWindow.Window.Dispatcher;
        app.MainBlazorWindow.Window.RegisterCreatedHandler((_, _) => _ = Task.Run(async () =>
        {
            await Task.Delay(2500);
            PhotinoBlazorWindow Open(string name) { Log.W($"OPEN {name} thread={Environment.CurrentManagedThreadId}"); var w = app.CreateWindow<Hello>("#app", new Dictionary<string, object?> { ["Name"] = name }); w.Window.SetTitle(name).SetSize(500, 300); w.Show(); return w; }
            try { await dispatcher.InvokeAsync(() => { Open("ui-thread-child"); }); } catch (Exception ex) { Log.W("ui-thread-child EXC " + ex.GetType().Name + ": " + ex.Message); }
            await Task.Delay(3000);
            try { Open("bg-thread-child"); } catch (Exception ex) { Log.W("bg-thread-child EXC " + ex.GetType().Name + ": " + ex.Message); }
            await Task.Delay(4000);
            Log.W("CLOSING main window");
            try { await dispatcher.InvokeAsync(() => app.MainBlazorWindow.Window.Close()); } catch (Exception ex) { Log.W("close EXC " + ex.Message); }
            await Task.Delay(5000);
            File.WriteAllLines(Environment.GetEnvironmentVariable("PROBE_OUT") ?? "probe.log", Log.Events);
            Environment.Exit(0);
        }));
        return app.Run();
    }
}
