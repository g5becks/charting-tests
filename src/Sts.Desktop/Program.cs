using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Photino.NET;
using Sts.AppHost;
using Sts.Desktop;
using Sts.Workspace;

var t0 = Stopwatch.StartNew();
var dataDir = Environment.GetEnvironmentVariable("STS_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "STS");
var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
var mgr = new DesktopWindowManager(Path.Combine(dataDir, "windows.json"));
var scenario = Environment.GetEnvironmentVariable("STS_SCENARIO");

// 1) the one server (engine + Interactive Server + workspaces) in this process, loopback only, token-gated
var web = StsServer.Build(args, new StsServerOptions
{
    ApplicationName = "Sts.Desktop", Urls = "http://127.0.0.1:0", LaunchToken = token, DataDirectory = dataDir,
    Services = s =>
    {
        s.AddSingleton<IWindowHost>(mgr); s.AddSingleton(mgr);
        s.AddSingleton<IHostInfo, DesktopHostInfo>();
        if (scenario is not null) s.AddHostedService<Scenario>();
    }
});
web.Start();
var baseUri = web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
Log.Write($"server {baseUri} up in {t0.ElapsedMilliseconds} ms");

// 2) native windows (UI thread = this thread)
var app = new PhotinoApplication().SetName("STS").SetShutdownMode(PhotinoShutdownMode.OnLastWindowClose);
mgr.Attach(app, baseUri, token, web.Services.GetRequiredService<WorkspaceStore>(), web.Services.GetRequiredService<UiProbe>());
using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; mgr.RequestQuit("SIGTERM"); });
using var intr = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => { c.Cancel = true; mgr.RequestQuit("SIGINT"); });
var main = mgr.CreateSessionWindows();
int code = app.Run(main);

// 3) graceful termination: persist session, stop the server (circuits, engine, strategy runner, DB writer flush)
var sw = Stopwatch.StartNew();
mgr.SaveSession();
web.Services.GetRequiredService<WorkspaceStore>().SaveNow();
try { web.StopAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult(); } catch (Exception ex) { Log.Write("stop: " + ex.Message); }
web.DisposeAsync().AsTask().GetAwaiter().GetResult();
Log.Write($"shutdown complete in {sw.ElapsedMilliseconds} ms (exit {code}, reason {mgr.QuitReason})");
return code;

namespace Sts.Desktop
{
    static class Log
    {
        static readonly string? file = Environment.GetEnvironmentVariable("STS_DESKTOP_LOG");
        static readonly object gate = new();
        public static void Write(string s)
        {
            var line = DateTime.UtcNow.ToString("HH:mm:ss.fff") + " " + s;
            Console.WriteLine(line);
            if (file is not null) lock (gate) File.AppendAllText(file, line + "\n");
        }
    }
    sealed class DesktopHostInfo : IHostInfo
    {
        readonly string? dir = Environment.GetEnvironmentVariable("STS_RESULTS");
        public string Name => "PhotinoX shell";
        public async Task WriteResultAsync(string name, string json)
        {
            if (dir is null) return;
            Directory.CreateDirectory(dir); await File.WriteAllTextAsync(Path.Combine(dir, Path.GetFileName(name) + ".json"), json);
        }
    }
}
