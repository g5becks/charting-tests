using Microsoft.JSInterop;
namespace Fin.Maui;
public static class JsBridge
{
    [JSInvokable("JsLog")] public static void JsLog(string msg) => Fin.Core.Trace.Write("JS " + msg);
}
