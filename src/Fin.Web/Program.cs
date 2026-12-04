using ChartEval.Engine;
using Fin.Core;
using Fin.Web;
using Microsoft.AspNetCore.SignalR;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents(o => o.DetailedErrors = true).AddInteractiveWebAssemblyComponents();
builder.Services.AddSignalR();
builder.Services.AddSingleton<MarketData>();
builder.Services.AddScoped<WorkspaceState>(); // server-circuit instance: NOT shared with WASM islands
var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapGet("/api/history", (string symbol, int n, MarketData md) => Results.Bytes(Wire.EncodeHistory(md.Get(symbol, n)), "application/octet-stream"));
app.MapHub<MarketHub>("/hubs/market");
app.MapRazorComponents<Fin.Web.Components.App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(Fin.Web.Client.ChartIsland).Assembly, typeof(Fin.UI.ChartSlot).Assembly);
app.Run();

namespace Fin.Web
{
    /// <summary>Server-side market data + indicator computation (the trading engine stays on the server).</summary>
    public sealed class MarketData
    {
        readonly Dictionary<(string, int), ChartModel> cache = new();
        public ChartModel Get(string symbol, int n)
        {
            lock (cache) { if (!cache.TryGetValue((symbol, n), out var m)) cache[(symbol, n)] = m = ChartModel.Create(n, 4, WorkspaceState.SeedFor(symbol, 5)); return m; }
        }
    }

    public sealed class MarketHub(MarketData md) : Hub
    {
        public Task Subscribe(string symbol) => Groups.AddToGroupAsync(Context.ConnectionId, symbol);
        public double Echo(double x) => x;
        /// <summary>Push ticks to this client at a fixed rate (benchmark helper).</summary>
        public async Task Stream(string symbol, int hz, double seconds)
        {
            var m = md.Get(symbol, 10_000); var caller = Clients.Caller;
            _ = Task.Run(async () =>
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1000.0 / hz)); int i = 0;
                var end = DateTime.UtcNow.AddSeconds(seconds);
                while (DateTime.UtcNow < end && await timer.WaitForNextTickAsync())
                {
                    bool append = ++i % 10 == 0; lock (m) { if (append) m.AppendBar(); else m.UpdateLastBar(); }
                    await caller.SendAsync("tick", m.LastAsTick(symbol, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), append));
                }
            });
            await Task.CompletedTask;
        }
    }
}
