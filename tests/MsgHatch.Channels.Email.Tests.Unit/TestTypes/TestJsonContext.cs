using System.Text.Json.Serialization;

namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TestEvent))]
[JsonSerializable(typeof(OtherTestEvent))]
[JsonSerializable(typeof(EmailAddress))]
[JsonSerializable(typeof(string))]
public sealed partial class TestJsonContext : JsonSerializerContext;
