using System.Diagnostics;
using System.Runtime.InteropServices;
using CoreAnimation;
using Fin.Core;
using Fin.UI;
using Foundation;
namespace Fin.Maui;

/// <summary>Display-frame clock backed by CADisplayLink (fires once per screen refresh).</summary>
public sealed class DisplayLinkClock : IFrameClock
{
    CADisplayLink? link; readonly List<TaskCompletionSource> waiters = new();
    public static int Timeouts;
    public async Task NextFrameAsync()
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            waiters.Add(tcs);
            if (link is null) { link = CADisplayLink.Create(Tick); link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common); }
            link.Paused = false;
        });
        if (await Task.WhenAny(tcs.Task, Task.Delay(500)) != tcs.Task) { Timeouts++; Fin.Core.Trace.Write("FRAMECLOCK timeout"); }
    }
    void Tick()
    {
        if (waiters.Count == 0) { link!.Paused = true; return; }
        var w = waiters.ToArray(); waiters.Clear();
        foreach (var t in w) t.TrySetResult();
    }
}

public sealed class MauiChartPlatform : IChartPlatform
{
    public string Name => "maccatalyst";
    public string Renderer => "native";
    public Type ChartComponent => typeof(Components.NativeChartSlot);
    public IFrameClock Clock { get; } = new DisplayLinkClock();
    public double CpuMs() { using var p = Process.GetCurrentProcess(); return p.TotalProcessorTime.TotalMilliseconds; }
    public double SinceStartMs() { using var p = Process.GetCurrentProcess(); return (DateTime.Now - p.StartTime).TotalMilliseconds; }

    [DllImport("/usr/lib/libproc.dylib")] static extern int proc_pid_rusage(int pid, int flavor, byte[] buffer);
    public object? MemoryExtras()
    {
        var buf = new byte[512];
        if (proc_pid_rusage(Environment.ProcessId, 2 /* RUSAGE_INFO_V2 */, buf) != 0) return null;
        // rusage_info_v2: uuid[16], user_time, system_time, pkg_idle_wkups, interrupt_wkups, pageins, wired_size, resident_size, phys_footprint
        return new Dictionary<string, object?> { ["frameClockTimeouts"] = DisplayLinkClock.Timeouts, ["residentBytes"] = BitConverter.ToUInt64(buf, 16 + 6 * 8), ["physFootprintBytes"] = BitConverter.ToUInt64(buf, 16 + 7 * 8) };
    }

    public async Task WriteResultAsync(string name, string json)
    {
        var dir = Environment.GetEnvironmentVariable("CHARTEVAL_RESULTS") ?? Path.Combine(FileSystem.AppDataDirectory, "results");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, name + ".json"), json);
        Console.WriteLine("RESULT " + Path.Combine(dir, name + ".json"));
    }

    public void Done()
    {
        if (Environment.GetEnvironmentVariable("CHARTEVAL_EXIT") == "1")
            _ = Task.Run(async () => { await Task.Delay(1000); Environment.Exit(0); });
    }
}
