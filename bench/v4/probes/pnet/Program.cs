using System.Collections.Concurrent;
using Photino.NET;

// Original Photino.NET 4.0.16 (no Blazor): can a thin shell open/close windows at runtime? Each page posts "alive".
static class Program
{
    static readonly ConcurrentQueue<string> L = new(); static readonly System.Diagnostics.Stopwatch C = System.Diagnostics.Stopwatch.StartNew();
    static void W(string s) { var l = $"{C.ElapsedMilliseconds,6} {s}"; L.Enqueue(l); Console.WriteLine(l); }
    static string Page(string n) => "<html><body><h3>" + n + "</h3><script>let i=0;setInterval(()=>window.external.sendMessage('" + n + " alive '+(++i)),1000);</script></body></html>";
    static PhotinoWindow Make(PhotinoWindow? parent, string n)
    {
        var w = (parent is null ? new PhotinoWindow() : new PhotinoWindow(parent)).SetTitle(n).SetSize(420, 260).SetLeft(100 + n.Length * 30).SetTop(120).SetLogVerbosity(0);
        w.RegisterWebMessageReceivedHandler((_, m) => { if (m.EndsWith("3") || m.EndsWith("6") || m.EndsWith("9")) W(m); });
        w.RegisterWindowClosingHandler((_, _) => { W("CLOSING " + n); return false; });
        w.LoadRawString(Page(n)); return w;
    }
    [STAThread]
    static void Main()
    {
        var main = Make(null, "main");
        main.RegisterWindowCreatedHandler((_, _) => _ = Task.Run(async () =>
        {
            await Task.Delay(2000);
            W("OPEN ui-thread-child (Invoke)");
            try { main.Invoke(() => { var c = Make(main, "ui-thread-child"); c.WaitForClose(); W("WaitForClose returned for child"); }); } catch (Exception ex) { W("EXC " + ex.Message); }
            await Task.Delay(3000);
            if (Environment.GetEnvironmentVariable("PROBE_BG") == "1") { W("OPEN bg-thread-child"); try { var c = Make(main, "bg-thread-child"); c.WaitForClose(); } catch (Exception ex) { W("EXC " + ex.Message); } }
            await Task.Delay(3000);
            W("CLOSE main"); try { main.Invoke(() => main.Close()); } catch (Exception ex) { W("EXC " + ex.Message); }
            await Task.Delay(5000);
            File.WriteAllLines(Environment.GetEnvironmentVariable("PROBE_OUT") ?? "probe.log", L); Environment.Exit(0);
        }));
        main.WaitForClose();
        W("MAIN WaitForClose RETURNED");
        Thread.Sleep(5000);
        File.WriteAllLines(Environment.GetEnvironmentVariable("PROBE_OUT") ?? "probe.log", L);
    }
}
