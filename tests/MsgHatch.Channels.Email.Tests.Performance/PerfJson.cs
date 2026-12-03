using System.Text.Json.Serialization;

namespace MsgHatch.Channels.Email.Tests.Performance;

/// <summary>The JSON type information of the event of the email benchmarks, a text.</summary>
[JsonSerializable(typeof(string))]
internal sealed partial class PerfJson : JsonSerializerContext;
