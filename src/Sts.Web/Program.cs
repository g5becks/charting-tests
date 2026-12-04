using Sts.AppHost;

// Architecture B (browser): Blazor Web App, Interactive Server everywhere. No chart-data endpoint, no market-data hub,
// no WebAssembly runtime. The only network entry points are the static assets and the Blazor circuit (_blazor).
var app = StsServer.Build(args, new StsServerOptions { ApplicationName = "Sts.Web" });
app.Run();
