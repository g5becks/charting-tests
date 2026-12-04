using System.Text.Json.Serialization;
namespace Sts.Engine;
[JsonSerializable(typeof(Dictionary<string, object?>))]
[JsonSerializable(typeof(Dictionary<string, double[]>))]
[JsonSerializable(typeof(double[]))]
[JsonSerializable(typeof(long))] [JsonSerializable(typeof(int))] [JsonSerializable(typeof(double))] [JsonSerializable(typeof(bool))] [JsonSerializable(typeof(string))]
internal partial class MetricsJson : JsonSerializerContext { }
