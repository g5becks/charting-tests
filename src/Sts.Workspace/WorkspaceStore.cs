using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using ChartEval.Engine;
using Sts.Core;

namespace Sts.Workspace;

public sealed class ChartDoc
{
    public string Id { get; set; } = "";
    public string Symbol { get; set; } = "AAPL";
    public Timeframe Tf { get; set; } = Timeframe.M5;
    public string? Link { get; set; }            // link group (A/B/...): symbol changes propagate across windows
    public int Indicators { get; set; } = 4;
    public bool ShareDrawings { get; set; }       // drawings shared by every chart of the same symbol
    public double? ViewRight { get; set; }       // viewport: right-edge bar time (s) when not live
    public int? ViewBars { get; set; }
    public bool ViewLive { get; set; } = true;
}
public sealed class WorkspaceDoc
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Cols { get; set; } = 2;
    public List<double> ColFr { get; set; } = [];
    public List<double> RowFr { get; set; } = [];
    public List<ChartDoc> Charts { get; set; } = [];   // copy-on-write: replaced, never mutated in place
    public bool SyncTf { get; set; }
    public bool Open { get; set; }                       // had a window when the session was saved
    public PlacementDoc? Placement { get; set; }
}

/// <summary>Application-wide (singleton) workspace state shared by every window/circuit: layouts, chart configuration,
/// link groups. Window-specific runtime state (viewport, scroll) stays in each circuit; layouts persist to disk.</summary>
public sealed class WorkspaceStore
{
    readonly object gate = new();
    readonly Dictionary<string, WorkspaceDoc> ws = new();
    readonly string? path; int saveQueued; int seq;
    public event Action<string>? Changed;
    public long Saves;

    public WorkspaceStore(string? path)
    {
        this.path = path;
        if (path is not null && File.Exists(path))
        {
            try { foreach (var d in JsonSerializer.Deserialize<List<WorkspaceDoc>>(File.ReadAllText(path)) ?? []) ws[d.Id] = d; } catch { }
        }
        seq = ws.Count == 0 ? 0 : ws.Values.SelectMany(w => w.Charts).Select(c => int.TryParse(c.Id.TrimStart('c'), out var n) ? n : 0).DefaultIfEmpty(0).Max();
        if (!ws.ContainsKey("main"))
            ws["main"] = new WorkspaceDoc { Id = "main", Name = "Main", Cols = 2, Charts = [NewChart("AAPL", link: "A"), NewChart("MSFT"), NewChart("NVDA", link: "A", tf: Timeframe.H1), NewChart("SPY")] };
    }
    public ChartDoc NewChart(string symbol, Timeframe tf = Timeframe.M5, string? link = null, int ind = 4) => new() { Id = "c" + Interlocked.Increment(ref seq), Symbol = symbol, Tf = tf, Link = link, Indicators = ind };

    public WorkspaceDoc? Get(string id) { lock (gate) return ws.GetValueOrDefault(id); }
    public IReadOnlyList<WorkspaceDoc> All { get { lock (gate) return ws.Values.ToList(); } }
    public WorkspaceDoc Create(string name, IEnumerable<ChartDoc> charts, int cols = 2)
    {
        WorkspaceDoc d;
        lock (gate) { var id = "ws" + Guid.NewGuid().ToString("N")[..6]; d = new WorkspaceDoc { Id = id, Name = name, Cols = cols, Charts = charts.ToList() }; ws[id] = d; }
        Commit(d.Id); return d;
    }
    public void Update(string id, Action<WorkspaceDoc> f, bool notify = true)
    {
        lock (gate) { if (!ws.TryGetValue(id, out var d)) return; f(d); }
        if (notify) Commit(id); else QueueSave();
    }
    public void UpdateChart(string wsId, string chartId, Action<ChartDoc> f, bool notify = true)
        => Update(wsId, d => d.Charts = d.Charts.Select(c => c.Id == chartId ? Mut(c, f) : c).ToList(), notify);
    static ChartDoc Mut(ChartDoc c, Action<ChartDoc> f) { var n = Clone(c); f(n); return n; }
    static ChartDoc Clone(ChartDoc c) => JsonSerializer.Deserialize<ChartDoc>(JsonSerializer.Serialize(c))!;

    /// <summary>Moves a chart (with its configuration and viewport) between workspaces. The chart's series stays
    /// subscribed through the engine's shared source; only the UI instance moves.</summary>
    public bool MoveChart(string chartId, string toWs)
    {
        string? from = null;
        lock (gate)
        {
            if (!ws.TryGetValue(toWs, out var to)) return false;
            var src = ws.Values.FirstOrDefault(w => w.Charts.Any(c => c.Id == chartId)); if (src is null || src == to) return false;
            var c = src.Charts.First(x => x.Id == chartId);
            src.Charts = src.Charts.Where(x => x.Id != chartId).ToList(); to.Charts = [.. to.Charts, c]; from = src.Id;
        }
        Commit(from!); Commit(toWs); return true;
    }
    public string? Detach(string chartId)
    {
        var c = All.SelectMany(w => w.Charts).FirstOrDefault(x => x.Id == chartId); if (c is null) return null;
        var d = Create(c.Symbol + " (detached)", [], cols: 1);
        MoveChart(chartId, d.Id); return d.Id;
    }
    public void Delete(string id) { lock (gate) ws.Remove(id); Commit(id); }
    /// <summary>Link group: every chart in group g, in any workspace/window, follows the symbol (and optionally timeframe).</summary>
    public int PublishLink(string group, string symbol, Timeframe? tf)
    {
        var touched = new List<string>(); int n = 0;
        lock (gate)
            foreach (var d in ws.Values)
                if (d.Charts.Any(c => c.Link == group))
                {
                    d.Charts = d.Charts.Select(c => c.Link == group ? Mut(c, x => { x.Symbol = symbol; if (tf is { } t && d.SyncTf) x.Tf = t; n++; }) : c).ToList();
                    touched.Add(d.Id);
                }
        foreach (var id in touched) Commit(id);
        return n;
    }
    void Commit(string id) { QueueSave(); Changed?.Invoke(id); }
    void QueueSave()
    {
        if (path is null || Interlocked.Exchange(ref saveQueued, 1) == 1) return;
        _ = Task.Run(async () => { await Task.Delay(300); Interlocked.Exchange(ref saveQueued, 0); SaveNow(); });
    }
    public void SaveNow()
    {
        if (path is null) return;
        string json; lock (gate) json = JsonSerializer.Serialize(ws.Values.ToList(), new JsonSerializerOptions { WriteIndented = true });
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp"; File.WriteAllText(tmp, json); File.Move(tmp, path, true); Interlocked.Increment(ref Saves);
    }
}

/// <summary>User drawings by scope: "chart:{id}:{symbol}" (private to a chart, survives moves between windows) or
/// "sym:{symbol}" (shared by every chart of that symbol that opts in).</summary>
public sealed class DrawingStore
{
    readonly ConcurrentDictionary<string, ConcurrentDictionary<string, Annotation>> m = new();
    public event Action<string, string, Annotation?, string>? Changed;   // scope, id, item (null = removed), source chart
    public IReadOnlyCollection<Annotation> Get(string scope) => m.TryGetValue(scope, out var d) ? d.Values.ToList() : [];
    public void Put(string scope, Annotation a, string source) { m.GetOrAdd(scope, _ => new())[a.Id] = a; Changed?.Invoke(scope, a.Id, a, source); }
    public void Remove(string scope, string id, string source) { if (m.TryGetValue(scope, out var d) && d.TryRemove(id, out _)) Changed?.Invoke(scope, id, null, source); }
}

/// <summary>Diagnostics/test hooks: each window reports what it shows; the test scenario can send a window a command
/// that the page executes through its normal (Razor) code path.</summary>
public sealed class UiProbe
{
    public ConcurrentDictionary<string, JsonObject> Reports { get; } = new();
    public event Action<string, string, string>? Command;
    public void Report(string win, JsonObject r) { r["at"] = DateTime.UtcNow.ToString("O"); Reports[win] = r; }
    public void Forget(string win) => Reports.TryRemove(win, out _);
    public void Send(string win, string cmd, string arg = "") => Command?.Invoke(win, cmd, arg);
}
