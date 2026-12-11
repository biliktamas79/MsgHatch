using System.Text.Json.Serialization;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the messages of the traffic hub, with camelCase names and the outcome of a try as its name
/// (D347). It is a response context (D549): the read ignores an unknown member, and gives -1 for an unknown name of an
/// outcome. An outcome as an integer is invalid JSON. The outcome has the tolerant converter on its member, so each host
/// writes it as its name, also with the default JSON protocol of SignalR (D564). The client puts the context first in the
/// resolver chain of its JSON protocol. A host with no reflection, for example a Native AOT host, puts it first in the
/// <c>PayloadSerializerOptions</c> of its own JSON protocol of SignalR.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TrafficSecondResponse))]
[JsonSerializable(typeof(IReadOnlyList<TrafficScopeResponse>))]
[JsonSerializable(typeof(string))]
public sealed partial class TrafficHubJson : JsonSerializerContext;
