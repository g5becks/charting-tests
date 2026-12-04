using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Text.Json;
using Photino.NET;
using Sts.Workspace;

namespace Sts.Desktop;

/// <summary>Native window management for the shell. Lives outside the Razor libraries; the UI sees only IWindowHost.
/// All native calls are marshalled to the UI thread through PhotinoApplication.Dispatcher, so any thread (a Razor
/// circuit, an engine alert, a test) can open, move or close windows at any time.</summary>
public sealed class DesktopWindowManager(string sessionPath) : IWindowHost
{
    sealed class Entry
    {
        public required string Id; public required PhotinoWindow W; public required WindowRequest Req; public DateTime Opened = DateTime.UtcNow;
        public bool Created; public bool Blanked; public Rect Requested;
    }
    sealed class Session { public List<WindowRequest> Windows { get; set; } = []; public Dictionary<string, PlacementDoc> Placements { get; set; } = []; }

    PhotinoApplication? app_; PhotinoApplication app { get => app_!; set => app_ = value; } string baseUri = ""; string token = ""; WorkspaceStore store = null!; UiProbe probe = null!;
    readonly ConcurrentDictionary<string, Entry> windows = new();
    Session session = new(); int next; bool quitting; System.Threading.Timer? monitorTimer; string displaySig = "";
    public string QuitReason { get; private set; } = "last-window";
    public long NavigationsBlocked, ExternalOpens, Rescues;
    public readonly ConcurrentQueue<string> Events = new();
    public static bool CloseViaBlank = Environment.GetEnvironmentVariable("STS_CLOSE_BLANK") != "0";
    static readonly bool devTools = Environment.GetEnvironmentVariable("STS_DEVTOOLS") == "1";
    static readonly bool noExternal = Environment.GetEnvironmentVariable("STS_NO_EXTERNAL") == "1";

    public bool IsNative => true;
    /// <summary>Completes inside the first window's Created callback, i.e. once AppKit's event loop is really running.
    /// Cross-thread dispatch before that point can make PhotinoX post an NSEvent from a background thread before the main
    /// thread's first nextEvent call; AppKit then traps (main event queue assertion) and CoreCLR loops on the trap (hang).</summary>
    readonly TaskCompletionSource uiReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task UiReady => uiReady.Task;
    public bool Attached => uiReady.Task.IsCompleted;
    public event Action? Changed;
    public PhotinoApplication App => app;

    public void Attach(PhotinoApplication application, string uri, string launchToken, WorkspaceStore s, UiProbe p)
    {
        app = application; baseUri = uri.TrimEnd('/'); token = launchToken; store = s; probe = p;
        try { if (File.Exists(sessionPath)) session = JsonSerializer.Deserialize<Session>(File.ReadAllText(sessionPath)) ?? new(); } catch { session = new(); }
        app.RegisterShutdownRequestedHandler((_, _) => { quitting = true; });
    }

    /// <summary>Main window first (returned to PhotinoApplication.Run); the rest of the saved session opens once it exists.</summary>
    public PhotinoWindow CreateSessionWindows()
    {
        var reqs = session.Windows.Where(r => r.Key is null || !r.Key.StartsWith("ws") || store.Get(r.Key) is not null).ToList();
        var start = Environment.GetEnvironmentVariable("STS_START_ROUTE");
        if (start is not null) reqs = [new WindowRequest(start, "STS", Key: "start")];
        else if (reqs.Count == 0 || reqs.All(r => r.Key != "main")) reqs.Insert(0, new WindowRequest("/w/main", "STS — Main", Key: "main"));
        var first = Build(reqs[0], NewId());
        first.W.RegisterCreatedHandler((_, _) =>
        {
            uiReady.TrySetResult();
            foreach (var r in reqs.Skip(1)) OpenOnUi(r);
            monitorTimer = new System.Threading.Timer(_ => app.Dispatcher.BeginInvoke(CheckDisplays), null, 2000, 2000);
        });
        return first.W;
    }

    string NewId() => "w" + Interlocked.Increment(ref next);
    public async Task<string?> OpenAsync(WindowRequest r) { await UiReady; return await app.Dispatcher.InvokeAsync(() => (string?)OpenOnUi(r)); }
    string OpenOnUi(WindowRequest r)
    {
        if (r.Key is not null && windows.Values.FirstOrDefault(e => e.Req.Key == r.Key && !e.W.IsClosed) is { } existing) { existing.W.Activate(); return existing.Id; }
        var e = Build(r, NewId());
        e.W.Initialize();                       // native window + WebView created hidden: place it, then show (no visible jump)
        e.Created = true; VerifyPlacement(e, "pre-show");
        e.W.Show();
        return e.Id;
    }

    Entry Build(WindowRequest r, string id)
    {
        var ds = DisplaysSafe();
        Rect frame; string how;
        if (r.Frame is { } f0) { frame = f0; how = "requested"; }
        else if (r.Key is not null && session.Placements.TryGetValue(r.Key, out var saved) && ds.Count > 0) { (frame, _, how) = PlacementMath.Restore(saved, ds); }
        else if (r.Key is not null && session.Placements.TryGetValue(r.Key, out var saved0))
        {   // first window: no live window to enumerate displays with yet. Use the saved absolute frame; the 2 s display
            // check rescues it if that display is gone.
            frame = new Rect(saved0.DisplayBounds.X + saved0.Relative.X, saved0.DisplayBounds.Y + saved0.Relative.Y, saved0.Relative.W, saved0.Relative.H); how = "saved-unverified";
        }
        else { var d = ds.ElementAtOrDefault(r.Display ?? -1) ?? ds.FirstOrDefault(x => x.Primary) ?? new DisplayInfo(0, "default", true, new Rect(0, 0, 1470, 956), new Rect(0, 32, 1470, 900), 2); frame = PlacementMath.DefaultOn(d, windows.Count); how = "default"; }
        var w = new PhotinoWindow()
            .SetTitle(r.Title ?? "STS")
            .SetDevToolsEnabled(devTools)
            .SetContextMenuEnabled(devTools)
            .SetUseOsDefaultSize(false)
            .SetUseOsDefaultLocation(false)
            .SetSize(frame.W, frame.H)
            .SetLocation(new Point(frame.X, frame.Y))   // before creation: native init positions against the main screen (verified after Created)
            .SetMinSize(360, 240);
        var e = new Entry { Id = id, W = w, Req = r, Requested = frame };
        windows[id] = e;
        w.RegisterNavigationStartingHandler((_, a) =>
        {
            if (IsApp(a.Uri)) return;
            a.Cancel = true; Interlocked.Increment(ref NavigationsBlocked); Event($"{id} blocked navigation {a.Uri}");
            OpenExternal(a.Uri);
        });
        w.RegisterNewWindowRequestedHandler((_, a) =>
        {
            if (IsApp(a.Uri)) { var route = a.Uri.PathAndQuery; app.Dispatcher.BeginInvoke(() => OpenOnUi(new WindowRequest(StripWin(route)))); }
            else OpenExternal(a.Uri);
        });
        w.RegisterCreatedHandler((_, _) => { if (e.Created) return; e.Created = true; VerifyPlacement(e, how); });
        w.RegisterClosingHandler((_, a) =>
        {
            Capture(e);
            if (!quitting && windows.Count(x => !x.Value.W.IsClosed) == 1) { quitting = true; QuitReason = "last-window"; }
            if (CloseViaBlank && !e.Blanked)
            {   // let the page unload (blazor.web.js sends its disconnect beacon) so the circuit ends now, not after the retention period
                a.Cancel = true; e.Blanked = true; w.Load(new Uri("about:blank"));
                _ = Task.Delay(250).ContinueWith(_ => app.Dispatcher.BeginInvoke(() => { if (!w.IsClosed) w.Close(); }));
            }
        });
        w.RegisterClosedHandler((_, _) =>
        {
            windows.TryRemove(id, out _);
            if (!quitting) session.Windows.RemoveAll(x => x.Key is not null && x.Key == r.Key);
            SaveSession(); Event($"{id} closed"); Changed?.Invoke();
        });
        w.RegisterLocationChangedHandler((_, _) => Debounce(e));
        w.RegisterSizeChangedHandler((_, _) => Debounce(e));
        var sep = r.Route.Contains('?') ? '&' : '?';
        w.Load(new Uri(baseUri + r.Route + sep + "win=" + id + "&" + Sts.AppHost.StsServer.TokenQuery + "=" + token));
        if (r.Key is not null && !session.Windows.Any(x => x.Key == r.Key)) session.Windows.Add(r with { Frame = null });
        Event($"{id} open {r.Route} frame {frame} ({how})"); Changed?.Invoke();
        return e;
    }
    static string StripWin(string pathAndQuery) => System.Text.RegularExpressions.Regex.Replace(pathAndQuery, "[?&](win|__sts)=[^&]*", "");
    bool IsApp(Uri u) => u.AbsoluteUri == "about:blank" || u.GetLeftPart(UriPartial.Authority).Equals(baseUri, StringComparison.OrdinalIgnoreCase);
    void OpenExternal(Uri u)
    {
        if (u.Scheme is not ("http" or "https" or "mailto")) return;   // never hand file:, javascript:, custom schemes to the OS
        Interlocked.Increment(ref ExternalOpens);
        if (!noExternal) try { Process.Start(new ProcessStartInfo("open", u.AbsoluteUri) { UseShellExecute = false }); } catch { }
    }

    readonly ConcurrentDictionary<string, CancellationTokenSource> debounce = new();
    void Debounce(Entry e)
    {
        var cts = new CancellationTokenSource(); debounce.AddOrUpdate(e.Id, cts, (_, old) => { old.Cancel(); return cts; });
        _ = Task.Delay(500, cts.Token).ContinueWith(t => { if (!t.IsCanceled) app.Dispatcher.BeginInvoke(() => { Capture(e); SaveSession(); Changed?.Invoke(); }); });
    }
    void Capture(Entry e)
    {
        if (e.Req.Key is null || e.W.IsClosed || !e.W.IsInitialized) return;
        var ds = DisplaysSafe(); if (ds.Count == 0) return;
        session.Placements[e.Req.Key] = PlacementMath.Capture(FrameOf(e.W), ds, e.W.WindowState.ToString());
    }
    void VerifyPlacement(Entry e, string how)
    {
        var actual = FrameOf(e.W);
        if (actual != e.Requested)
        {   // creation positioned it against the main screen; correct with the current screen as reference
            SetFrame(e.W, e.Requested); var again = FrameOf(e.W);
            Event($"{e.Id} placement requested {e.Requested} got {actual} corrected {again} ({how})");
        }
        else Event($"{e.Id} placement exact {actual} ({how})");
    }

    // ---------------- coordinates & displays ----------------
    // macOS: PhotinoX reports monitors in Cocoa global coordinates (origin bottom-left of the primary display, y up) but
    // window Top relative to the top edge of the window's *current* screen. Normalise everything to one top-down space.
    static bool Mac => OperatingSystem.IsMacOS();
    PhotinoWindow? AnyLive() => windows.Values.Select(x => x.W).FirstOrDefault(w => !w.IsClosed && w.IsInitialized);
    public IReadOnlyList<DisplayInfo> Displays { get { if (app_ is null || !Attached) return []; if (app.Dispatcher.CheckAccess()) return DisplaysSafe(); try { return app.Dispatcher.Invoke(DisplaysSafe); } catch (InvalidOperationException) { return []; } } }
    List<DisplayInfo> DisplaysSafe()
    {
        var w = AnyLive(); if (w is null) return [];
        try { return ToDisplays(w.Monitors); } catch { return []; }
    }
    static List<DisplayInfo> ToDisplays(IReadOnlyList<Photino.NET.Monitor> ms)
    {
        var primary = ms.FirstOrDefault(m => m.MonitorArea.X == 0 && m.MonitorArea.Y == 0); int ph = primary.MonitorArea.Height;
        Rect Conv(Rectangle r) => Mac ? PlacementMath.FromCocoa(new Rect(r.X, r.Y, r.Width, r.Height), ph) : new Rect(r.X, r.Y, r.Width, r.Height);
        return ms.Select((m, i) => { var b = Conv(m.MonitorArea); return new DisplayInfo(i, PlacementMath.KeyOf(b, m.Scale), m.MonitorArea.X == 0 && m.MonitorArea.Y == 0, b, Conv(m.WorkArea), m.Scale); }).ToList();
    }
    int PrimaryHeight(PhotinoWindow w) { var p = w.Monitors.FirstOrDefault(m => m.MonitorArea.X == 0 && m.MonitorArea.Y == 0); return p.MonitorArea.Height; }
    public Rect FrameOf(PhotinoWindow w)
    {
        var loc = w.Location; var size = w.Size;
        if (!Mac) return new Rect(loc.X, loc.Y, size.Width, size.Height);
        var s = w.MainMonitor.MonitorArea; int ph = PrimaryHeight(w);
        return new Rect(loc.X, PlacementMath.TopDownYFromScreenRelative(loc.Y, new Rect(s.X, s.Y, s.Width, s.Height), ph), size.Width, size.Height);
    }
    public void SetFrame(PhotinoWindow w, Rect f)
    {
        w.SetSize(f.W, f.H);
        if (!Mac) { w.SetLocation(new Point(f.X, f.Y)); return; }
        var s = w.MainMonitor.MonitorArea; int ph = PrimaryHeight(w);
        w.SetLocation(new Point(f.X, PlacementMath.ScreenRelativeYFromTopDown(f.Y, new Rect(s.X, s.Y, s.Width, s.Height), ph)));
    }

    /// <summary>Every 2 s: if the display set changed, or a window is unreachable (its display vanished, undocking),
    /// move it back to its saved display or to the primary display.</summary>
    void CheckDisplays()
    {
        var ds = DisplaysSafe(); if (ds.Count == 0) return;
        var sig = string.Join("|", ds.Select(d => d.Key));
        if (sig != displaySig) { if (displaySig != "") Event($"displays changed: {displaySig} -> {sig}"); displaySig = sig; Changed?.Invoke(); }
        RescueAll(ds);
    }
    public int RescueAll(IReadOnlyList<DisplayInfo>? ds = null)
    {
        ds ??= DisplaysSafe(); int n = 0;
        foreach (var e in windows.Values)
        {
            if (e.W.IsClosed || !e.W.IsInitialized || e.W.WindowState == PhotinoWindowState.Minimized) continue;
            var f = FrameOf(e.W); if (PlacementMath.Reachable(f, ds)) continue;
            var target = e.Req.Key is not null && session.Placements.TryGetValue(e.Req.Key, out var p) ? PlacementMath.Restore(p, ds).frame : PlacementMath.DefaultOn(ds.First(d => d.Primary));
            if (!PlacementMath.Reachable(target, ds)) target = PlacementMath.DefaultOn(ds.First(d => d.Primary));
            SetFrame(e.W, target); n++; Interlocked.Increment(ref Rescues); Event($"{e.Id} rescued from {f} to {FrameOf(e.W)}");
        }
        return n;
    }

    // ---------------- IWindowHost ----------------
    public IReadOnlyList<WindowInfo> Windows { get { if (app_ is null || !Attached) return []; if (app.Dispatcher.CheckAccess()) return Snapshot(); try { return app.Dispatcher.Invoke(Snapshot); } catch (InvalidOperationException) { return []; } } }
    List<WindowInfo> Snapshot()
    {
        var ds = DisplaysSafe();
        return windows.Values.Where(e => !e.W.IsClosed && e.W.IsInitialized).OrderBy(e => e.Opened).Select(e =>
        {
            var f = FrameOf(e.W); return new WindowInfo(e.Id, e.Req.Route, e.Req.Title ?? "", e.Req.Key, f, PlacementMath.DisplayOf(f, ds)?.Index ?? -1, e.W.WindowState.ToString(), e.Opened);
        }).ToList();
    }
    public Task CloseAsync(string id) => app.Dispatcher.InvokeAsync(() => { if (windows.TryGetValue(id, out var e) && !e.W.IsClosed) e.W.Close(); });
    public Task FocusAsync(string id) => app.Dispatcher.InvokeAsync(() => { if (windows.TryGetValue(id, out var e)) e.W.Activate(); });
    public Task MoveToDisplayAsync(string id, int display) => app.Dispatcher.InvokeAsync(() =>
    {
        if (!windows.TryGetValue(id, out var e)) return; var ds = DisplaysSafe(); var d = ds.ElementAtOrDefault(display); if (d is null) return;
        var cur = FrameOf(e.W); var src = PlacementMath.DisplayOf(cur, ds) ?? d;
        var rel = new Rect(cur.X - src.Bounds.X, cur.Y - src.Bounds.Y, cur.W, cur.H);
        SetFrame(e.W, PlacementMath.Clamp(new Rect(d.Bounds.X + rel.X, d.Bounds.Y + rel.Y, rel.W, rel.H), d.WorkArea)); Capture(e); SaveSession(); Changed?.Invoke();
    });
    // test/diagnostic helpers (UI thread)
    public Task<Rect> ForceFrameAsync(string id, Rect f) => app.Dispatcher.InvokeAsync(() => { var e = windows[id]; SetFrame(e.W, f); return FrameOf(e.W); });
    public Task<Rect> FrameAsync(string id) => app.Dispatcher.InvokeAsync(() => FrameOf(windows[id].W));
    public Task<int> RescueAsync() => app.Dispatcher.InvokeAsync(() => RescueAll());
    public Task WithWindowAsync(string id, Action<PhotinoWindow> f) => app.Dispatcher.InvokeAsync(() => f(windows[id].W));
    public PlacementDoc? SavedPlacement(string key) => session.Placements.GetValueOrDefault(key);

    public void RequestQuit(string reason)
    {
        QuitReason = reason; quitting = true;
        if (!Attached) { Environment.Exit(130); return; }   // signal before the UI loop is up: nothing to save yet
        app.Dispatcher.BeginInvoke(() => { foreach (var e in windows.Values) Capture(e); SaveSession(); app.Shutdown(); });
    }
    public void SaveSession()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(sessionPath)!); var tmp = sessionPath + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(session, new JsonSerializerOptions { WriteIndented = true })); File.Move(tmp, sessionPath, true); } catch { }
    }
    void Event(string s) { Events.Enqueue(DateTime.UtcNow.ToString("HH:mm:ss.fff") + " " + s); Log.Write(s); }
}
