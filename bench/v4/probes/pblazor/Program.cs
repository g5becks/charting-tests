using Microsoft.Extensions.DependencyInjection;
using Photino.Blazor;
using Probe;

// Photino.Blazor 4.0.13: the maintainers' runtime multi-window recipe from issue #150 — each extra window is a new
// PhotinoBlazorApp (own container) built and Run() on the UI thread; plus the same from a background thread.
static class Program
{
    static PhotinoBlazorApp? main;
    static PhotinoBlazorApp OpenWindow(string name)
    {
        var b = PhotinoBlazorAppBuilder.CreateDefault([]);
        b.Services.AddSingleton<Shared>(); b.Services.AddScoped<PerScope>(); b.Services.AddSingleton(new WindowName(name));
        b.RootComponents.Add<Hello>("#app");
        var app = b.Build(); app.MainWindow.SetTitle(name).SetSize(500, 300).SetLeft(100 + name.Length * 40).SetTop(100);
        Log.W($"OPEN {name} thread={Environment.CurrentManagedThreadId}");
        app.Run(); Log.W($"RUN-RETURNED {name}");
        return app;
    }
    [STAThread]
    static void Main()
    {
        var b = PhotinoBlazorAppBuilder.CreateDefault([]);
        b.Services.AddSingleton<Shared>(); b.Services.AddScoped<PerScope>(); b.Services.AddSingleton(new WindowName("main"));
        b.RootComponents.Add<Hello>("#app");
        main = b.Build(); main.MainWindow.SetTitle("main").SetSize(500, 300).SetLeft(80).SetTop(80);
        main.MainWindow.RegisterWindowCreatedHandler((_, _) => _ = Task.Run(async () =>
        {
            await Task.Delay(2500);
            try { main.MainWindow.Invoke(() => OpenWindow("ui-thread-child")); } catch (Exception ex) { Log.W("ui-thread-child EXC " + ex.GetType().Name + ": " + ex.Message); }
            await Task.Delay(3000);
            if (Environment.GetEnvironmentVariable("PROBE_SKIP_BG") != "1") try { OpenWindow("bg-thread-child"); } catch (Exception ex) { Log.W("bg-thread-child EXC " + ex.GetType().Name + ": " + ex.Message); }
            await Task.Delay(4000);
            Log.W("CLOSING main window");
            try { main.MainWindow.Invoke(() => main.MainWindow.Close()); } catch (Exception ex) { Log.W("close EXC " + ex.Message); }
            await Task.Delay(5000);
            File.WriteAllLines(Environment.GetEnvironmentVariable("PROBE_OUT") ?? "probe.log", Log.Events);
            Environment.Exit(0);
        }));
        main.Run();
        Log.W("MAIN RUN RETURNED (main window closed)");
        Thread.Sleep(6000);
        File.WriteAllLines(Environment.GetEnvironmentVariable("PROBE_OUT") ?? "probe.log", Log.Events);
    }
}
