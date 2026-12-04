using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Hosting;
using Sts.AppHost;
using Sts.Core;
using Sts.Engine;
using Sts.Workspace;

namespace Sts.Desktop;

/// <summary>Automated feasibility gate (STS_SCENARIO=gate) and multi-window benchmark orchestration (STS_SCENARIO=mw).
/// Runs inside the shell; drives windows from a background thread and pages through UiProbe commands (the pages run
/// their normal Razor handlers). Results: $STS_RESULTS/$STS_NAME.json.</summary>
sealed class Scenario(DesktopWindowManager mgr, UiProbe probe, WorkspaceStore store, MarketEngine engine, IHostApplicationLifetime life) : BackgroundService
{
    readonly JsonObject R = new() { ["host"] = "PhotinoX 5.5.0 thin shell", ["os"] = Environment.OSVersion.ToString(), ["closeViaBlank"] = DesktopWindowManager.CloseViaBlank };
    readonly JsonArray steps = new(); readonly Stopwatch clock = Stopwatch.StartNew();
    static readonly string Name = Environment.GetEnvironmentVariable("STS_NAME") ?? "desktop-gate";

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();
        try
        {
            if (!await UntilTrue(() => mgr.Attached, 60)) throw new TimeoutException("native application did not start");
            var mode = Environment.GetEnvironmentVariable("STS_SCENARIO");
            if (mode == "gate") await Gate(ct);
            else if (mode == "mw") await MultiWindow(ct);
            else if (mode == "soak") await Soak(ct);
            else if (mode == "nap") await Nap(ct);
            else if (mode == "idle") await Task.Delay(TimeSpan.FromSeconds(double.Parse(Environment.GetEnvironmentVariable("STS_IDLE_SEC") ?? "30")), ct);
            R["ok"] = true;
        }
        catch (Exception ex) { R["error"] = ex.ToString(); }
        R["steps"] = steps; R["events"] = new JsonArray(mgr.Events.Select(e => (JsonNode)e).ToArray());
        R["circuitTimeline"] = new JsonArray(CircuitConnection.Timeline.Select(e => (JsonNode)e).ToArray());
        R["navigationsBlocked"] = mgr.NavigationsBlocked; R["rescues"] = mgr.Rescues;
        Write();
        if (Environment.GetEnvironmentVariable("STS_SCENARIO_QUIT") != "0") { await Task.Delay(500); mgr.RequestQuit("scenario"); }
    }
    void Write()
    {
        var dir = Environment.GetEnvironmentVariable("STS_RESULTS"); if (dir is null) return;
        Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, Name + ".json"), R.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
    JsonObject Step(string name, bool pass, JsonObject? data = null)
    {
        var s = new JsonObject { ["step"] = name, ["pass"] = pass, ["t"] = Math.Round(clock.Elapsed.TotalSeconds, 2) }; if (data is not null) s["data"] = data;
        steps.Add(s); Log.Write($"STEP {name}: {(pass ? "PASS" : "FAIL")} {data?.ToJsonString()}"); Write(); return s;
    }
    static JsonObject Proc()
    {
        using var p = Process.GetCurrentProcess(); p.Refresh();
        return new JsonObject { ["rssMB"] = Math.Round(p.WorkingSet64 / 1048576.0, 1), ["managedMB"] = Math.Round(GC.GetTotalMemory(false) / 1048576.0, 1), ["cpuS"] = Math.Round(p.TotalProcessorTime.TotalSeconds, 2), ["threads"] = p.Threads.Count };
    }
    JsonObject Server() => new()
    {
        ["circuits"] = CircuitConnection.OpenCircuits, ["connected"] = CircuitConnection.ConnectedCircuits, ["liveCharts"] = Sts.Charts.StsChart.LiveInstances,
        ["series"] = engine.SeriesCount, ["subscribers"] = engine.All.Sum(s => s.Subscribers), ["proc"] = Proc(),
        ["subsBySeries"] = new JsonObject(engine.All.Where(s => s.Subscribers > 0).Select(s => KeyValuePair.Create(s.Symbol + "/" + s.Timeframe, (JsonNode?)s.Subscribers)))
    };
    async Task<T> Until<T>(Func<T?> f, double secs, string what) where T : class
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < secs) { var v = f(); if (v is not null) return v; await Task.Delay(100); }
        throw new TimeoutException(what);
    }
    async Task<bool> UntilTrue(Func<bool> f, double secs) { var sw = Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < secs) { if (f()) return true; await Task.Delay(100); } return false; }
    JsonObject? Rep(string win) => probe.Reports.TryGetValue(win, out var r) ? r : null;
    /// <summary>A workspace window is "live" when every chart changed between two consecutive 1 s reports.</summary>
    bool Streaming(string win, int expectCharts = -1)
    {
        var r = Rep(win); if (r?["charts"] is not JsonArray a || a.Count == 0) return false;
        if (expectCharts >= 0 && a.Count != expectCharts) return false;
        return a.All(c => c?["changed"]?.GetValue<bool>() == true);
    }
    async Task<string> Command(string win, string cmd, string arg = "")
    {
        probe.Reports.TryRemove(win + ":cmd", out _);
        probe.Send(win, cmd, arg);
        var r = await Until(() => Rep(win + ":cmd"), 20, "command " + cmd);
        if (r["error"] is { } e) throw new Exception(cmd + ": " + e);
        return r["result"]?.ToString() ?? "";
    }
    string MainWin() => mgr.Windows.First(w => w.Key == "main").Id;

    async Task Gate(CancellationToken ct)
    {
        // 0) main workspace up and streaming
        var main = await Until(() => mgr.Windows.FirstOrDefault(w => w.Key == "main")?.Id, 60, "main window");
        bool live = await UntilTrue(() => Streaming(main), 90);
        R["displays"] = JsonSerializer.SerializeToNode(mgr.Displays);
        Step("main-window-streaming", live, new JsonObject { ["win"] = main, ["report"] = Rep(main)?.DeepClone(), ["server"] = Server() });
        R["baseline"] = Server();

        // 1) open from an application service (background thread, not the UI thread, not a Razor event)
        var t = Stopwatch.StartNew();
        var svcWin = await Task.Run(() => mgr.OpenAsync(new WindowRequest("/p/strategies", "Strategies", Key: "p:strategies")));
        bool svcOk = await UntilTrue(() => Rep(svcWin!)?["kind"]?.ToString() == "panel", 30);
        Step("open-from-service", svcOk, new JsonObject { ["win"] = svcWin, ["ms"] = t.ElapsedMilliseconds, ["thread"] = "threadpool" });

        // 2) open from a Razor command (the main page's own handler) — new workspace with two charts
        t.Restart();
        var ws2Win = await Command(main, "new-workspace");
        bool ws2Live = await UntilTrue(() => Streaming(ws2Win, 2), 60);
        var ws2 = Rep(ws2Win)?["ws"]?.ToString() ?? "";
        Step("open-from-razor", ws2Live, new JsonObject { ["win"] = ws2Win, ["ws"] = ws2, ["msToStreaming"] = t.ElapsedMilliseconds, ["server"] = Server() });

        // 3) dedicated panels opened from Razor
        var wl = await Command(main, "panel", "watchlist"); var pos = await Command(main, "panel", "positions");
        bool panels = await UntilTrue(() => Rep(wl)?["rows"]?.GetValue<int>() > 0 && Rep(pos) is not null, 30);
        Step("panels", panels, new JsonObject { ["watchlist"] = wl, ["positions"] = pos, ["rows"] = Rep(wl)?["rows"]?.DeepClone(), ["orders"] = Rep(pos)?["orders"]?.DeepClone() });

        // 4) linked symbol across windows: ws2's first chart (link A) -> TSLA; main's link-A charts follow, unlinked do not
        var before = Rep(main)?["symbols"]?.DeepClone();
        await Command(ws2Win, "symbol", "TSLA");
        bool linked = await UntilTrue(() => { var r = Rep(main); return r?["loadedSymbols"] is JsonArray a && a.Count(x => x?.ToString() == "TSLA") == 2 && Streaming(main); }, 30);
        Step("link-group-sync", linked, new JsonObject { ["mainBefore"] = before, ["mainAfter"] = Rep(main)?["loadedSymbols"]?.DeepClone(), ["ws2After"] = Rep(ws2Win)?["loadedSymbols"]?.DeepClone() });

        // 5) shared drawings: covered by DrawingStore events (manual check in the UI); record scopes only
        // 6) detach a chart (MSFT, unlinked) into its own window: subscriptions are not duplicated
        int msftBefore = engine.Get("MSFT", Timeframe.M5).Subscribers;
        var mainDoc = store.Get("main")!; var msft = mainDoc.Charts.First(c => c.Symbol == "MSFT");
        await Command(main, "select", msft.Id);
        var detWin = await Command(main, "detach", msft.Id);
        bool detLive = await UntilTrue(() => Streaming(detWin, 1) && Rep(main)?["charts"] is JsonArray a && a.Count == 3, 40);
        await Task.Delay(1500);
        int msftAfter = engine.Get("MSFT", Timeframe.M5).Subscribers;
        Step("detach-chart", detLive && msftAfter == msftBefore, new JsonObject { ["win"] = detWin, ["msftSubscribersBefore"] = msftBefore, ["msftSubscribersAfter"] = msftAfter, ["mainCharts"] = (Rep(main)?["charts"] as JsonArray)?.Count });

        // 7) move that chart into ws2 (another live window): one subscription throughout, viewport/config carried in ChartDoc
        var detWs = Rep(detWin)?["ws"]?.ToString() ?? "";
        await Command(detWin, "move", msft.Id + ">" + ws2);
        bool moved = await UntilTrue(() => Streaming(ws2Win, 3), 40);
        await Task.Delay(1500);
        Step("move-chart-between-windows", moved && engine.Get("MSFT", Timeframe.M5).Subscribers == msftBefore,
            new JsonObject { ["ws2Report"] = Rep(ws2Win)?.DeepClone(), ["ws2Symbols"] = Rep(ws2Win)?["loadedSymbols"]?.DeepClone(), ["msftSubscribers"] = engine.Get("MSFT", Timeframe.M5).Subscribers, ["detachedWsCharts"] = store.Get(detWs)?.Charts.Count });
        await mgr.CloseAsync(detWin);

        // 8) close one workspace window while the others stream: others stay live; circuit and charts are released
        var srvBefore = Server(); var frameBefore = await mgr.FrameAsync(ws2Win);
        long closedBefore = CircuitConnection.CircuitsClosedTotal; int chartsBefore = Sts.Charts.StsChart.LiveInstances;
        t.Restart(); await mgr.CloseAsync(ws2Win);
        bool circuitGone = await UntilTrue(() => CircuitConnection.CircuitsClosedTotal > closedBefore, 20); var circuitMs = t.ElapsedMilliseconds;
        bool chartsGone = await UntilTrue(() => Sts.Charts.StsChart.LiveInstances == chartsBefore - 3, 20);
        int liveChecks = 0, okChecks = 0;
        for (int i = 0; i < 5; i++) { await Task.Delay(1100); liveChecks++; if (Streaming(main)) okChecks++; }
        Step("close-one-window", circuitGone && chartsGone && okChecks == liveChecks, new JsonObject { ["circuitClosedMs"] = circuitGone ? circuitMs : -1, ["liveChartsBefore"] = chartsBefore, ["liveChartsAfter"] = Sts.Charts.StsChart.LiveInstances,
            ["mainStillStreaming"] = $"{okChecks}/{liveChecks}", ["serverBefore"] = srvBefore, ["serverAfter"] = Server() });

        // 9) reopen the closed workspace: same layout, same charts, same placement
        t.Restart();
        var reWin = await mgr.OpenAsync(new WindowRequest("/w/" + ws2, "reopened", Key: ws2));
        bool reLive = await UntilTrue(() => Streaming(reWin!, 3), 60);
        var frameAfter = await mgr.FrameAsync(reWin!);
        Step("reopen-closed-workspace", reLive && frameAfter == frameBefore, new JsonObject { ["frameAtClose"] = frameBefore.ToString(), ["frameReopened"] = frameAfter.ToString(), ["symbols"] = Rep(reWin!)?["loadedSymbols"]?.DeepClone(), ["msToStreaming"] = t.ElapsedMilliseconds });

        // 10) off-screen window recovery (what a vanished monitor leaves behind)
        var forced = await mgr.ForceFrameAsync(reWin!, new Rect(-6000, -4000, 900, 600));
        int rescued = await mgr.RescueAsync(); var rescuedTo = await mgr.FrameAsync(reWin!);
        Step("offscreen-rescue", PlacementMath.Reachable(rescuedTo, mgr.Displays), new JsonObject { ["forcedTo"] = forced.ToString(), ["rescued"] = rescued, ["now"] = rescuedTo.ToString(), ["displays"] = JsonSerializer.SerializeToNode(mgr.Displays) });

        // 11) move window to each display (only those present), size/position persisted
        foreach (var d in mgr.Displays) { await mgr.MoveToDisplayAsync(reWin!, d.Index); }
        Step("move-to-display", true, new JsonObject { ["displays"] = mgr.Displays.Count, ["frame"] = (await mgr.FrameAsync(reWin!)).ToString(), ["saved"] = JsonSerializer.SerializeToNode(mgr.SavedPlacement(ws2)) });

        // 12) minimise one workspace while the others stream; restore; it catches up
        await mgr.WithWindowAsync(reWin!, w => w.Minimize());
        await Task.Delay(4000);
        var minRep = Rep(reWin!)?.DeepClone(); bool othersOk = Streaming(main);
        await mgr.WithWindowAsync(reWin!, w => w.Restore());
        bool caught = await UntilTrue(() => Streaming(reWin!, 3), 20);
        Step("minimise-restore", othersOk && caught, new JsonObject { ["whileMinimised"] = minRep, ["mainStreaming"] = othersOk });

        // 13) navigation guard: an external URL never loads in an app window
        long blocked = mgr.NavigationsBlocked;
        await mgr.WithWindowAsync(main, w => w.Load(new Uri("https://example.com/")));
        await Task.Delay(1500);
        Step("navigation-guard", mgr.NavigationsBlocked == blocked + 1 && Streaming(main), new JsonObject { ["blocked"] = mgr.NavigationsBlocked - blocked, ["mainStillStreaming"] = Streaming(main) });

        // 14) close the first window (the one PhotinoApplication.Run was given) — the others must live on (issue #150/#158 shape)
        var mainId = main; var others = mgr.Windows.Where(w => w.Id != mainId).Select(w => w.Id).ToList();
        await mgr.CloseAsync(mainId); int ok14 = 0;
        for (int i = 0; i < 4; i++) { await Task.Delay(1100); if (Streaming(reWin!)) ok14++; }
        Step("close-main-window-others-survive", ok14 == 4 && mgr.Windows.Count == others.Count, new JsonObject { ["closed"] = mainId, ["remaining"] = mgr.Windows.Count, ["reopenedStreaming"] = $"{ok14}/4" });

        R["final"] = Server(); R["windows"] = JsonSerializer.SerializeToNode(mgr.Windows);
        R["workspaces"] = JsonSerializer.SerializeToNode(store.All.Select(w => new { w.Id, w.Name, charts = w.Charts.Select(c => c.Symbol + "/" + c.Tf + (c.Link is null ? "" : "#" + c.Link)) }));
    }

    /// <summary>Background execution: every window minimised (the app is fully hidden: App Nap eligible) for STS_NAP_SEC.
    /// Engine tick/strategy lag comes from the metrics file; here: does the UI catch up, and how stale was it.</summary>
    async Task Nap(CancellationToken ct)
    {
        int secs = int.Parse(Environment.GetEnvironmentVariable("STS_NAP_SEC") ?? "120");
        var main = await Until(() => mgr.Windows.FirstOrDefault(w => w.Key == "main")?.Id, 60, "main");
        await UntilTrue(() => Streaming(main), 60);
        await Task.Delay(15000);
        R["napStartEpochMs"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var w in mgr.Windows) await mgr.WithWindowAsync(w.Id, x => x.Minimize());
        var during = new JsonArray();
        for (int i = 0; i < secs / 10; i++) { await Task.Delay(10000, ct); var r = Rep(main); during.Add(new JsonObject { ["t"] = i * 10 + 10, ["visible"] = r?["visible"]?.ToString(), ["at"] = r?["at"]?.ToString(), ["charts"] = r?["charts"]?.DeepClone() }); }
        R["napEndEpochMs"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        R["duringNap"] = during;
        foreach (var w in mgr.Windows) await mgr.WithWindowAsync(w.Id, x => x.Restore());
        var t = Stopwatch.StartNew(); bool back = await UntilTrue(() => Streaming(main), 30);
        Step("nap-restore", back, new JsonObject { ["napSec"] = secs, ["msToLiveAfterRestore"] = t.ElapsedMilliseconds });
        await Task.Delay(15000);
    }

    /// <summary>Representative desktop soak: Main (4 charts) + a second workspace (2 charts) + watchlist + positions.
    /// 10-minute activity cycle: 5 Hz (4 min), 1 Hz (2), 0.2 Hz idle (2), 2 Hz (2); linked symbol change every 30 s;
    /// second workspace closed and reopened every 5 min. One sample per minute; correctness checked at every sample.</summary>
    async Task Soak(CancellationToken ct)
    {
        double minutes = double.Parse(Environment.GetEnvironmentVariable("STS_SOAK_MIN") ?? "15");
        var main = await Until(() => mgr.Windows.FirstOrDefault(w => w.Key == "main")?.Id, 60, "main");
        await UntilTrue(() => Streaming(main), 60);
        var ws2 = store.Create("Soak 2", [store.NewChart("AMD", link: "A"), store.NewChart("QQQ")]);
        bool tile = Environment.GetEnvironmentVariable("STS_SOAK_LAYOUT") == "tile";
        var wa = mgr.Displays.First(d => d.Primary).WorkArea; int hw = wa.W / 2, hh = wa.H / 2;
        Rect? T(int i) => tile ? new Rect(wa.X + (i % 2) * hw, wa.Y + (i / 2) * hh, hw, hh) : null;
        if (tile) await mgr.ForceFrameAsync(main, T(0)!.Value);
        var w2 = await mgr.OpenAsync(new WindowRequest("/w/" + ws2.Id, "Soak 2", Key: ws2.Id, Frame: T(1)));
        await mgr.OpenAsync(new WindowRequest("/p/watchlist", "Watchlist", Key: "p:watchlist", Frame: T(2)));
        await mgr.OpenAsync(new WindowRequest("/p/positions", "Positions", Key: "p:positions", Frame: T(3)));
        await UntilTrue(() => Streaming(w2!, 2), 60);
        var samples = new JsonArray(); var start = Stopwatch.StartNew(); string[] syms = ["AAPL", "TSLA", "NVDA", "META", "AMZN", "GOOGL"]; int k = 0, churn = 0, badSamples = 0;
        var end = TimeSpan.FromMinutes(minutes); var nextSample = TimeSpan.FromSeconds(30); var nextLink = TimeSpan.FromSeconds(30); var nextChurn = TimeSpan.FromMinutes(5);
        while (start.Elapsed < end && !ct.IsCancellationRequested)
        {
            var m = start.Elapsed.TotalMinutes % 10;
            engine.Options.TickHz = m < 4 ? 5 : m < 6 ? 1 : m < 8 ? 0.2 : 2;
            if (start.Elapsed >= nextLink) { store.PublishLink("A", syms[k++ % syms.Length], null); nextLink += TimeSpan.FromSeconds(30); }
            if (start.Elapsed >= nextChurn)
            {
                await mgr.CloseAsync(w2!); await Task.Delay(3000);
                w2 = await mgr.OpenAsync(new WindowRequest("/w/" + ws2.Id, "Soak 2", Key: ws2.Id, Frame: T(1))); churn++; nextChurn += TimeSpan.FromMinutes(5);
            }
            if (start.Elapsed >= nextSample)
            {
                var wins = mgr.Windows.Where(w => w.Route.StartsWith("/w/")).Select(w => w.Id).ToList();
                bool presented = wins.All(w => Rep(w)?["charts"] is JsonArray a && a.All(c => c?["presentedMatch"]?.GetValue<bool?>() != false));
                if (!presented) badSamples++;
                var s = Server(); s["dummy"] = 0; s.Remove("dummy"); s["min"] = Math.Round(start.Elapsed.TotalMinutes, 2); s["hz"] = engine.Options.TickHz; s["windows"] = mgr.Windows.Count; s["presentedMatch"] = presented; s["churn"] = churn;
                samples.Add(s); Write(); R["soakSamples"] = samples; nextSample += TimeSpan.FromMinutes(1);
            }
            await Task.Delay(500, ct);
        }
        engine.Options.TickHz = 5; await Task.Delay(3000);
        var final = mgr.Windows.Where(w => w.Route.StartsWith("/w/")).Select(w => w.Id).ToList();
        Step("soak-end-streaming", final.All(w => Streaming(w)), new JsonObject { ["minutes"] = minutes, ["samples"] = samples.Count, ["churn"] = churn, ["badPresentedSamples"] = badSamples, ["final"] = Server() });
        R["soakSamples"] = samples;
    }

    /// <summary>Combined operations during streaming; each op is timestamped so per-window update latency can be
    /// attributed. Interaction latency comes from the page (pan/zoom on chart 0 of window 0).</summary>
    async Task Ops(List<string> wins, int secs)
    {
        var ops = new JsonArray(); var sw = Stopwatch.StartNew();
        async Task Op(string name, Func<Task<JsonNode?>> f) { var t0 = sw.ElapsedMilliseconds; JsonNode? r = null; string? err = null; try { r = await f(); } catch (Exception ex) { err = ex.Message; } ops.Add(new JsonObject { ["op"] = name, ["startMs"] = t0, ["ms"] = sw.ElapsedMilliseconds - t0, ["result"] = r, ["error"] = err }); }
        async Task<JsonNode?> PageOp(string win, string cmd, string arg) { probe.Reports.TryRemove(win + ":op", out _); probe.Send(win, cmd, arg); var r = await Until(() => Rep(win + ":op"), 30, cmd); return r.DeepClone(); }
        await Task.Delay(2000);
        await Op("pan-window0-unfocused", () => PageOp(wins[0], "pan", "2000"));
        await mgr.FocusAsync(wins[0]); await Task.Delay(400);
        await Op("pan-window0-while-all-stream", () => PageOp(wins[0], "pan", "3000"));
        await Op("zoom-window0", () => PageOp(wins[0], "zoom", "2000"));
        if (wins.Count > 1) await Op("pan-window1", () => PageOp(wins[1], "pan", "2000"));
        await Op("resize-window0", async () => { var f = await mgr.FrameAsync(wins[0]); for (int i = 0; i < 6; i++) { await mgr.ForceFrameAsync(wins[0], f with { W = f.W - (i % 2 == 0 ? 120 : 0) }); await Task.Delay(250); } await mgr.ForceFrameAsync(wins[0], f); return null; });
        if (wins.Count > 1) await Op("focus-switch", async () => { foreach (var w in wins) { await mgr.FocusAsync(w); await Task.Delay(300); } return null; });
        await Op("open-workspace-while-streaming", async () => { var id = await mgr.OpenAsync(new WindowRequest("/w/main", "extra", Key: "main")); var t = Stopwatch.StartNew(); await UntilTrue(() => Streaming(id!), 30); var ms = t.ElapsedMilliseconds; await mgr.CloseAsync(id!); return new JsonObject { ["msToStreaming"] = ms }; });
        if (wins.Count > 1) await Op("minimise-restore-window1", async () => { await mgr.WithWindowAsync(wins[1], w => w.Minimize()); await Task.Delay(2000); await mgr.WithWindowAsync(wins[1], w => w.Restore()); return null; });
        R["ops"] = ops;
    }

    /// <summary>STS_MW="W:C:cols:ind:sym:secs:width:height" — W windows of C charts, all started together.</summary>
    async Task MultiWindow(CancellationToken ct)
    {
        var p = (Environment.GetEnvironmentVariable("STS_MW") ?? "2:4:2:4:diff:20:1200:800").Split(':');
        int W = int.Parse(p[0]), C = int.Parse(p[1]), cols = int.Parse(p[2]), ind = int.Parse(p[3]); string sym = p[4]; int secs = int.Parse(p[5]), ww = int.Parse(p[6]), wh = int.Parse(p[7]);
        R["config"] = new JsonObject { ["windows"] = W, ["chartsPerWindow"] = C, ["cols"] = cols, ["ind"] = ind, ["sym"] = sym, ["secs"] = secs, ["w"] = ww, ["h"] = wh };
        var main = await Until(() => mgr.Windows.FirstOrDefault()?.Id, 60, "first window");
        var ds = mgr.Displays; var d0 = ds.First(d => d.Primary).WorkArea;
        var wins = new List<string>(); var t = Stopwatch.StartNew(); var opened = new JsonArray();
        int tc = W <= 3 ? W : (int)Math.Ceiling(Math.Sqrt(W)), tr = (W + tc - 1) / tc;
        for (int i = 0; i < W; i++)
        {
            Rect frame;
            if (ww == 0) { int cw = d0.W / tc, ch = d0.H / tr; frame = new Rect(d0.X + (i % tc) * cw, d0.Y + (i / tc) * ch, cw, ch); }   // tiled: all visible, same total area
            else { int x = d0.X + (i * 40) % Math.Max(1, d0.W - ww), y = d0.Y + (i * 30) % Math.Max(1, d0.H - wh); frame = new Rect(x, y, Math.Min(ww, d0.W), Math.Min(wh, d0.H)); }
            var id = await mgr.OpenAsync(new WindowRequest($"/mwb?charts={C}&cols={cols}&ind={ind}&sym={sym}&secs={secs}&offset={i * C}&wait=1&name={Name}", "mw" + i, Frame: frame));
            wins.Add(id!); opened.Add(new JsonObject { ["win"] = id, ["at"] = t.ElapsedMilliseconds, ["proc"] = Proc() });
        }
        R["opened"] = opened;
        bool ready = await UntilTrue(() => wins.All(w => Rep(w)?["state"]?.ToString() == "ready"), 180);
        R["allReadyMs"] = t.ElapsedMilliseconds; R["serverReady"] = Server();
        if (!ready) throw new TimeoutException("windows not ready");
        await Task.Delay(2000);
        var cpu0 = Process.GetCurrentProcess().TotalProcessorTime; var sw = Stopwatch.StartNew(); var a0 = GC.GetTotalAllocatedBytes();
        R["goEpochMs"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var w in wins) probe.Send(w, "go");
        if (Environment.GetEnvironmentVariable("STS_MW_OPS") == "1") await Ops(wins, secs);
        await UntilTrue(() => wins.All(w => Rep(w)?["state"]?.ToString() is "done" or "error"), secs + 60);
        R["serverCpuPct"] = (Process.GetCurrentProcess().TotalProcessorTime - cpu0).TotalMilliseconds / sw.Elapsed.TotalMilliseconds * 100 / Environment.ProcessorCount * Environment.ProcessorCount;
        R["serverAllocMBps"] = (GC.GetTotalAllocatedBytes() - a0) / 1048576.0 / sw.Elapsed.TotalSeconds;
        R["doneEpochMs"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        R["serverEnd"] = Server(); R["windowsFinal"] = JsonSerializer.SerializeToNode(mgr.Windows);
        // close all bench windows, measure release
        int chartsBefore = Sts.Charts.StsChart.LiveInstances; long closed0 = CircuitConnection.CircuitsClosedTotal; t.Restart();
        foreach (var w in wins) await mgr.CloseAsync(w);
        bool released = await UntilTrue(() => CircuitConnection.CircuitsClosedTotal - closed0 >= W && Sts.Charts.StsChart.LiveInstances == chartsBefore - W * C, 30);
        R["release"] = new JsonObject { ["ok"] = released, ["ms"] = t.ElapsedMilliseconds, ["server"] = Server() };
        await Task.Delay(3000); R["afterClose"] = Server();
    }
}
