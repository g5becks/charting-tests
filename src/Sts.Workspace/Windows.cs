using System.Text.Json.Serialization;
using Microsoft.JSInterop;

namespace Sts.Workspace;

/// <summary>Global desktop rectangle, top-left origin, y down (the shell converts from native coordinates).</summary>
public readonly record struct Rect(int X, int Y, int W, int H)
{
    [JsonIgnore] public int Right => X + W;
    [JsonIgnore] public int Bottom => Y + H;
    public long Overlap(Rect o) { long w = Math.Min(Right, o.Right) - Math.Max(X, o.X), h = Math.Min(Bottom, o.Bottom) - Math.Max(Y, o.Y); return w > 0 && h > 0 ? w * h : 0; }
    public override string ToString() => $"{X},{Y} {W}x{H}";
}
public sealed record DisplayInfo(int Index, string Key, bool Primary, Rect Bounds, Rect WorkArea, double Scale);
public sealed record WindowInfo(string Id, string Route, string Title, string? Key, Rect Frame, int Display, string State, DateTime Opened);
public sealed record WindowRequest(string Route, string? Title = null, string? Key = null, int? Display = null, Rect? Frame = null);

/// <summary>Native window management as seen by the shared Razor UI. Implemented by the desktop shell (outside the
/// Razor libraries) and, as a fallback, by the browser (window.open). The UI never touches a native API.</summary>
public interface IWindowHost
{
    bool IsNative { get; }
    Task<string?> OpenAsync(WindowRequest request);
    Task CloseAsync(string windowId);
    Task FocusAsync(string windowId);
    Task MoveToDisplayAsync(string windowId, int display);
    IReadOnlyList<WindowInfo> Windows { get; }
    IReadOnlyList<DisplayInfo> Displays { get; }
    event Action? Changed;
}

public sealed class BrowserWindowHost(IJSRuntime js) : IWindowHost
{
    public bool IsNative => false;
    public async Task<string?> OpenAsync(WindowRequest r)
    {
        var id = "b" + Guid.NewGuid().ToString("N")[..6]; var sep = r.Route.Contains('?') ? '&' : '?';
        var f = r.Frame ?? new Rect(80, 80, 1400, 900);
        await js.InvokeVoidAsync("open", r.Route + sep + "win=" + id, r.Key ?? id, $"popup,left={f.X},top={f.Y},width={f.W},height={f.H}");
        return id;
    }
    public Task CloseAsync(string windowId) => Task.CompletedTask;
    public Task FocusAsync(string windowId) => Task.CompletedTask;
    public Task MoveToDisplayAsync(string windowId, int display) => Task.CompletedTask;
    public IReadOnlyList<WindowInfo> Windows => [];
    public IReadOnlyList<DisplayInfo> Displays => [];
    public event Action? Changed { add { } remove { } }
}

/// <summary>Saved window placement: the display it was on (identity + geometry at save time) and the frame relative to that display.</summary>
public sealed class PlacementDoc
{
    public string? DisplayKey { get; set; }
    public int DisplayIndex { get; set; }
    public Rect DisplayBounds { get; set; }
    public Rect Relative { get; set; }      // frame relative to DisplayBounds origin
    public string State { get; set; } = "Normal";
}

/// <summary>Pure placement logic (unit-tested without hardware).</summary>
public static class PlacementMath
{
    public static string KeyOf(Rect bounds, double scale) => $"{bounds.X},{bounds.Y},{bounds.W}x{bounds.H}@{scale:0.##}";
    public static DisplayInfo? DisplayOf(Rect frame, IReadOnlyList<DisplayInfo> ds)
    {
        DisplayInfo? best = null; long bestA = 0;
        foreach (var d in ds) { long a = frame.Overlap(d.Bounds); if (a > bestA) { bestA = a; best = d; } }
        return best;
    }
    /// <summary>A window is reachable if a usable part of its title bar lies inside some display's work area.</summary>
    public static bool Reachable(Rect frame, IReadOnlyList<DisplayInfo> ds, int titleBar = 28, int minVisible = 120)
    {
        var bar = new Rect(frame.X, frame.Y, frame.W, titleBar);
        foreach (var d in ds) { var w = d.WorkArea; int vis = Math.Min(bar.Right, w.Right) - Math.Max(bar.X, w.X); if (vis >= minVisible && bar.Y >= w.Y && bar.Y + titleBar / 2 <= w.Bottom) return true; }
        return false;
    }
    public static Rect Clamp(Rect f, Rect work)
    {
        int w = Math.Min(f.W, work.W), h = Math.Min(f.H, work.H);
        return new Rect(Math.Clamp(f.X, work.X, work.Right - w), Math.Clamp(f.Y, work.Y, work.Bottom - h), w, h);
    }
    public static PlacementDoc Capture(Rect frame, IReadOnlyList<DisplayInfo> ds, string state)
    {
        var d = DisplayOf(frame, ds) ?? ds.FirstOrDefault(x => x.Primary) ?? ds[0];
        return new PlacementDoc { DisplayKey = d.Key, DisplayIndex = d.Index, DisplayBounds = d.Bounds, Relative = new Rect(frame.X - d.Bounds.X, frame.Y - d.Bounds.Y, frame.W, frame.H), State = state };
    }
    /// <summary>Same display (by identity, then by geometry) if still connected; otherwise the primary display, keeping the
    /// relative position scaled into its work area. The result is always reachable.</summary>
    public static (Rect frame, DisplayInfo display, string how) Restore(PlacementDoc p, IReadOnlyList<DisplayInfo> ds)
    {
        var d = ds.FirstOrDefault(x => x.Key == p.DisplayKey);
        string how = "same-display";
        if (d is null) { d = ds.FirstOrDefault(x => x.Bounds == p.DisplayBounds); how = "same-geometry"; }
        if (d is null)
        {
            d = ds.FirstOrDefault(x => x.Primary) ?? ds[0]; how = "fallback-primary";
            double sx = p.DisplayBounds.W > 0 ? (double)d.Bounds.W / p.DisplayBounds.W : 1, sy = p.DisplayBounds.H > 0 ? (double)d.Bounds.H / p.DisplayBounds.H : 1;
            var r = p.Relative; var scaled = new Rect(d.Bounds.X + (int)(r.X * sx), d.Bounds.Y + (int)(r.Y * sy), r.W, r.H);
            return (Clamp(scaled, d.WorkArea), d, how);
        }
        var f = new Rect(d.Bounds.X + p.Relative.X, d.Bounds.Y + p.Relative.Y, p.Relative.W, p.Relative.H);
        return (Reachable(f, ds) ? f : Clamp(f, d.WorkArea), d, how);
    }
    // ---- macOS: Cocoa global coordinates (origin bottom-left of the primary display, y up) <-> top-down global ----
    public static Rect FromCocoa(Rect cocoa, int primaryHeight) => new(cocoa.X, primaryHeight - (cocoa.Y + cocoa.H), cocoa.W, cocoa.H);
    /// <summary>PhotinoX (macOS) reports a window's Top relative to the top edge of the screen the window is on.</summary>
    public static int TopDownYFromScreenRelative(int yRel, Rect screenCocoa, int primaryHeight) => yRel + primaryHeight - screenCocoa.Y - screenCocoa.H;
    public static int ScreenRelativeYFromTopDown(int yTd, Rect screenCocoa, int primaryHeight) => yTd - primaryHeight + screenCocoa.Y + screenCocoa.H;
    public static Rect DefaultOn(DisplayInfo d, int index = 0)
    {
        var w = d.WorkArea; int ww = (int)(w.W * 0.75), hh = (int)(w.H * 0.8); int off = (index % 6) * 30;
        return Clamp(new Rect(w.X + (w.W - ww) / 2 + off, w.Y + (w.H - hh) / 2 + off, ww, hh), w);
    }
}
