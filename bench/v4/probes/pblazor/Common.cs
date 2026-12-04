using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
namespace Probe;
public sealed class Shared { public string Id { get; } = Guid.NewGuid().ToString("N")[..6]; }
public sealed record WindowName(string Name);
public sealed class PerScope { public string Id { get; } = Guid.NewGuid().ToString("N")[..6]; }
public static class Log
{
    public static readonly ConcurrentQueue<string> Events = new();
    public static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    public static void W(string s) { var l = $"{Clock.ElapsedMilliseconds,6} {s}"; Events.Enqueue(l); Console.WriteLine(l); }
}
public sealed class Hello : ComponentBase
{
    [Parameter] public string Name { get; set; } = "?";
    [Inject] public Shared S { get; set; } = default!;
    [Inject] public PerScope P { get; set; } = default!;
    [Inject] public IServiceProvider Sp { get; set; } = default!;
    protected override void OnInitialized() { if (Name == "?" && Sp.GetService(typeof(WindowName)) is WindowName w) Name = w.Name; }
    int ticks;
    protected override void BuildRenderTree(RenderTreeBuilder b) { b.OpenElement(0, "h3"); b.AddContent(1, $"{Name} shared={S.Id} scoped={P.Id} ticks={ticks}"); b.CloseElement(); }
    protected override void OnAfterRender(bool first) { if (first) { Log.W($"RENDERED {Name} shared={S.Id} scoped={P.Id} thread={Environment.CurrentManagedThreadId}"); _ = Tick(); } }
    async Task Tick() { while (true) { await Task.Delay(1000); ticks++; await InvokeAsync(StateHasChanged); if (ticks % 3 == 0) Log.W($"ALIVE {Name} ticks={ticks}"); } }
}
