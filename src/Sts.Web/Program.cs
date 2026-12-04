using BlazorBlueprint.Components;
using Sts.Workspace;

// Architecture B (browser): Blazor Web App, Interactive Server everywhere. No chart-data endpoint, no market-data hub,
// no WebAssembly runtime. The only network entry points are the static assets and the Blazor circuit (_blazor).
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents(o =>
{
    o.DetailedErrors = builder.Environment.IsDevelopment();
    o.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(3);
    o.JSInteropDefaultCallTimeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddBlazorBlueprintComponents();
builder.Services.AddSingleton<IHostInfo, WebHostInfo>();
builder.Services.AddScoped<CircuitConnection>();
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler>(sp => sp.GetRequiredService<CircuitConnection>());
builder.Services.AddScoped<Sts.Charts.IConnectionMonitor>(sp => sp.GetRequiredService<CircuitConnection>());
if (int.TryParse(Environment.GetEnvironmentVariable("STS_RETENTION_SEC"), out var ret))
    builder.Services.Configure<Microsoft.AspNetCore.Components.Server.CircuitOptions>(o => o.DisconnectedCircuitRetentionPeriod = TimeSpan.FromSeconds(ret));
var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<Sts.Web.App>().AddInteractiveServerRenderMode().AddAdditionalAssemblies(typeof(StsRoutes).Assembly);
app.Run();

sealed class WebHostInfo : IHostInfo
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
