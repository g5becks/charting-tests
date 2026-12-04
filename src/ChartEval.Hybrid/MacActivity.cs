using System.Runtime.InteropServices;
namespace ChartEval.Hybrid;

/// <summary>Opts the process out of App Nap / timer throttling (benchmark hygiene; not needed in a real app).</summary>
static class MacActivity
{
    const string Objc = "/usr/lib/libobjc.A.dylib";
    [DllImport(Objc)] static extern IntPtr objc_getClass(string name);
    [DllImport(Objc)] static extern IntPtr sel_registerName(string name);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr r, IntPtr s);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern IntPtr SendStr(IntPtr r, IntPtr s, string a);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern IntPtr SendActivity(IntPtr r, IntPtr s, ulong options, IntPtr reason);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern void SendBool(IntPtr r, IntPtr s, bool b);
    static IntPtr token;

    /// <summary>Bring the app to the foreground (as when a user launches it); WebKit throttles rAF in inactive apps.</summary>
    public static void Activate()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var app = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
        SendBool(app, sel_registerName("activateIgnoringOtherApps:"), true);
    }

    public static void Begin()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var pi = Send(objc_getClass("NSProcessInfo"), sel_registerName("processInfo"));
        var reason = SendStr(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), "chart benchmark");
        // NSActivityUserInitiated (0x00FFFFFF) | NSActivityLatencyCritical (0xFF00000000)
        token = SendActivity(pi, sel_registerName("beginActivityWithOptions:reason:"), 0x00FFFFFFUL | 0xFF00000000UL, reason);
    }
}
