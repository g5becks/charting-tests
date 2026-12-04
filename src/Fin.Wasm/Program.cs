using Fin.Core;
using Fin.UI;
using Fin.Web.Charts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Fin.Wasm.App>("#app");
builder.Services.AddSingleton<WorkspaceState>();
builder.Services.AddSingleton<IChartPlatform, WasmChartPlatform>();
var host = builder.Build();
var q = new Uri(builder.HostEnvironment.BaseAddress).Query;
var nav = host.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
WasmChart.Gl = nav.Uri.Contains("gl=1");
#if HAS_LIVECHARTS
if (nav.Uri.Contains("lcgpu=0")) LiveChartsCore.LiveCharts.Configure(c => c.HasRenderingSettings(s => s.UseGPU = false));
#endif
await host.RunAsync();
