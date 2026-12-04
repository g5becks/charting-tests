using ChartEval.Charts.Bench;
using ChartEval.Server;
using ChartEval.Server.Components;
using Radzen;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(o =>
    {
        o.DetailedErrors = true;
        o.JSInteropDefaultCallTimeout = TimeSpan.FromMinutes(10);
    })
    .AddHubOptions(o => o.MaximumReceiveMessageSize = 4 * 1024 * 1024);
builder.Services.AddRadzenComponents();
builder.Services.AddSingleton<IBenchResultSink, FileResultSink>();

var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(ChartEval.Charts.ChartRoutes).Assembly);
app.Run();
