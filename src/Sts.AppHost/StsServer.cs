using System.Security.Cryptography;
using System.Text;
using BlazorBlueprint.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Sts.Engine;
using Sts.Workspace;

namespace Sts.AppHost;

public sealed class StsServerOptions
{
    /// <summary>Static-asset manifest owner (the entry project's name).</summary>
    public string? ApplicationName { get; set; }
    public string? Urls { get; set; }
    /// <summary>Desktop shells: random per-launch secret. Every request must carry it (query once, then an HttpOnly cookie).</summary>
    public string? LaunchToken { get; set; }
    public string? DataDirectory { get; set; }
    public Action<IServiceCollection>? Services { get; set; }
}

/// <summary>The one Interactive Server application. Browser deployment (Sts.Web) and desktop shell (Sts.Desktop) both
/// call this; the shell only adds native window management.</summary>
public static class StsServer
{
    public static WebApplication Build(string[] args, StsServerOptions o)
    {
        // macOS .app bundles: code in Contents/MacOS, static web assets in Contents/Resources/wwwroot (directories under
        // Contents/MacOS break the bundle signature)
        var bundled = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "wwwroot"));
        var webRoot = Directory.Exists(bundled) && !Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot")) ? bundled : null;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ApplicationName = o.ApplicationName, ContentRootPath = AppContext.BaseDirectory, WebRootPath = webRoot });
        if (o.Urls is not null) builder.WebHost.UseUrls(o.Urls);
        if (o.LaunchToken is not null) builder.Configuration["AllowedHosts"] = "127.0.0.1;localhost";   // DNS-rebinding guard
        builder.Services.AddRazorComponents().AddInteractiveServerComponents(c =>
        {
            c.DetailedErrors = builder.Environment.IsDevelopment();
            c.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(3);
            c.JSInteropDefaultCallTimeout = TimeSpan.FromSeconds(30);
        });
        builder.Services.AddBlazorBlueprintComponents();
        o.Services?.Invoke(builder.Services);   // host-specific first (IWindowHost, IHostInfo), so the TryAdd defaults below yield
        builder.Services.TryAddSingleton<IHostInfo, WebHostInfo>();
        builder.Services.TryAddScoped<IWindowHost, BrowserWindowHost>();
        var dataDir = o.DataDirectory ?? Environment.GetEnvironmentVariable("STS_DATA") ?? Path.Combine(AppContext.BaseDirectory, "data");
        builder.Services.TryAddSingleton(_ => new WorkspaceStore(Path.Combine(dataDir, "workspaces.json")));
        builder.Services.TryAddSingleton<UiProbe>();
        builder.Services.TryAddSingleton<DrawingStore>();
        if (Environment.GetEnvironmentVariable("STS_ENGINE") != "0")
        {
            builder.Services.AddStsEngine(e =>
            {
                if (double.TryParse(Environment.GetEnvironmentVariable("STS_TICK_HZ"), out var hz)) e.TickHz = hz;
                if (int.TryParse(Environment.GetEnvironmentVariable("STS_HISTORY"), out var hb)) e.HistoryBars = hb;
                e.DataDirectory = dataDir;
            });
            builder.Services.AddHostedService(sp => new MetricsLogger(sp.GetRequiredService<MarketEngine>(), sp.GetRequiredService<EngineMetrics>(),
                sp.GetRequiredService<EngineStore>(), sp.GetRequiredService<EngineLease>(),
                () => new() { ["circuits"] = CircuitConnection.OpenCircuits, ["connected"] = CircuitConnection.ConnectedCircuits, ["liveCharts"] = Sts.Charts.StsChart.LiveInstances }));
        }
        builder.Services.AddScoped<CircuitConnection>();
        builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler>(sp => sp.GetRequiredService<CircuitConnection>());
        builder.Services.AddScoped<Sts.Charts.IConnectionMonitor>(sp => sp.GetRequiredService<CircuitConnection>());
        if (int.TryParse(Environment.GetEnvironmentVariable("STS_RETENTION_SEC"), out var ret))
            builder.Services.Configure<Microsoft.AspNetCore.Components.Server.CircuitOptions>(c => c.DisconnectedCircuitRetentionPeriod = TimeSpan.FromSeconds(ret));

        var app = builder.Build();
        if (o.LaunchToken is { } token) app.Use(LaunchGate(token));
        if (Environment.GetEnvironmentVariable("STS_CSP") != "0")
            app.Use(async (ctx, next) =>
            {   // no inline or eval'd script anywhere: Blazor Server, BlazorBlueprint and the chart modules run under this policy
                ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
                ctx.Response.Headers.XContentTypeOptions = "nosniff";
                await next(ctx);
            });
        app.UseAntiforgery();
        app.MapStaticAssets();
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode().AddAdditionalAssemblies(typeof(StsRoutes).Assembly);
        return app;
    }

    public const string TokenQuery = "__sts", TokenCookie = "sts_launch";
    /// <summary>Loopback is not a security boundary: any local process (or a web page via DNS rebinding) can reach
    /// 127.0.0.1. Only the shell knows the token; it appends it to each window's first URL.</summary>
    static Func<HttpContext, RequestDelegate, Task> LaunchGate(string token)
    {
        var expected = Encoding.UTF8.GetBytes(token);
        bool Ok(string? v) => v is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(v), expected);
        return async (ctx, next) =>
        {
            if (Ok(ctx.Request.Query[TokenQuery]))
                ctx.Response.Cookies.Append(TokenCookie, token, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true });
            else if (!Ok(ctx.Request.Cookies[TokenCookie])) { ctx.Response.StatusCode = 403; return; }
            await next(ctx);
        };
    }
}

public sealed class WebHostInfo : IHostInfo
{
    readonly string dir = Environment.GetEnvironmentVariable("STS_RESULTS") ?? Path.Combine(AppContext.BaseDirectory, "results");
    public string Name => "Blazor Server";
    public async Task WriteResultAsync(string name, string json)
    {
        if (Environment.GetEnvironmentVariable("STS_RESULTS") is null) return;   // benchmark-only side channel, off by default
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, Path.GetFileName(name) + ".json"), json);
    }
}
