using System.Text.Json.Serialization;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the messages of the traffic hub, with camelCase names and enum values as strings (D347).
/// The client puts it first in the resolver chain of its JSON protocol. A host with no reflection, for example a Native
/// AOT host, puts it first in the <c>PayloadSerializerOptions</c> of its own JSON protocol of SignalR. The client also
/// reads an outcome as a number, which the default JSON protocol of a host writes.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(TrafficSecond))]
[JsonSerializable(typeof(IReadOnlyList<TrafficScope>))]
[JsonSerializable(typeof(string))]
public sealed partial class TrafficHubJson : JsonSerializerContext;
