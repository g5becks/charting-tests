using System.Text.Json;
using System.Text.Json.Serialization;
namespace ChartEval.Charts.Bench;
public static class Json
{
    static readonly JsonSerializerOptions Opts = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
    public static string Serialize(object o) => JsonSerializer.Serialize(o, Opts);
}
