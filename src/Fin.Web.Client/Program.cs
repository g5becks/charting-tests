using Fin.Core;
using Fin.UI;
using Fin.Web.Charts;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.Services.AddSingleton<WorkspaceState>();          // WASM-side instance (separate DI container from the server circuit)
builder.Services.AddSingleton<IChartPlatform, WasmChartPlatform>();
builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
var host = builder.Build();
var uri = host.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri;
if (uri.Contains("lcgpu=0")) LiveChartsCore.LiveCharts.Configure(c => c.HasRenderingSettings(s => s.UseGPU = false));
await host.RunAsync();
