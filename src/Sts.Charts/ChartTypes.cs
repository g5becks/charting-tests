using System.Text.Json.Serialization;
namespace Sts.Charts;

public readonly record struct ChartWindowState(bool Live, int Start, int Count, int Total);

[JsonSerializable(typeof(string[]))]
internal partial class StsJson : JsonSerializerContext { }
