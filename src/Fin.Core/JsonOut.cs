using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace Fin.Core;

/// <summary>Trim/AOT-safe result serialisation (no reflection): dictionaries, lists, primitives and PhaseResult only.
/// Reflection-based JsonSerializer on anonymous types fails in trimmed Mac Catalyst / WASM builds
/// ("ConstructorContainsNullParameterNames").</summary>
public static class JsonOut
{
    public static string Write(object? o) => ToNode(o)?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "null";

    public static JsonNode? ToNode(object? o) => o switch
    {
        null => null,
        JsonNode n => n,
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        double d => double.IsFinite(d) ? JsonValue.Create(d) : JsonValue.Create(d.ToString()),
        float f => JsonValue.Create((double)f),
        int i => JsonValue.Create(i),
        long l => JsonValue.Create(l),
        ulong ul => JsonValue.Create(ul),
        PhaseResult p => new JsonObject
        {
            ["name"] = p.Name, ["ms"] = new JsonArray(p.Ms.Select(x => (JsonNode?)JsonValue.Create(Math.Round(x, 3))).ToArray()),
            ["summary"] = ToNode(p.Summary.ToDictionary(k => k.Key, k => (object?)k.Value)),
            ["rendered"] = ToNode(PhaseResult.Stats(p.RenderedMs).ToDictionary(k => k.Key, k => (object?)k.Value)),
            ["cost"] = ToNode(PhaseResult.Stats(p.CostMs).ToDictionary(k => k.Key, k => (object?)k.Value)), ["allocBytes"] = p.AllocBytes, ["gen0"] = p.Gen0, ["gen2"] = p.Gen2,
            ["gcPauseMs"] = p.GcPauseMs, ["cpuMs"] = p.CpuMs, ["wallMs"] = p.WallMs, ["startEpochMs"] = p.StartEpochMs, ["extra"] = ToNode(p.Extra),
        },
        IDictionary dict => Obj(dict),
        IEnumerable e => new JsonArray(e.Cast<object?>().Select(ToNode).ToArray()),
        _ => JsonValue.Create(o.ToString()),
    };

    static JsonObject Obj(IDictionary d)
    {
        var o = new JsonObject();
        foreach (DictionaryEntry kv in d) o[kv.Key.ToString()!] = ToNode(kv.Value);
        return o;
    }
}
