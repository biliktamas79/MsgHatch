using System.Text.Json.Serialization;

namespace MsgHatch.Templates.Liquid.Tests.Performance;

/// <summary>The JSON type information of the event of the Liquid benchmarks, a text.</summary>
[JsonSerializable(typeof(string))]
internal sealed partial class PerfJson : JsonSerializerContext;
