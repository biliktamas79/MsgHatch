using System.Text.Json.Serialization;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;

/// <summary>A domain event of the host: a class with a namespace and settable properties, as MassTransit needs.</summary>
public sealed class OrderPlaced
{
    public string OrderId { get; set; } = "";

    public string? Tenant { get; set; }
}

/// <summary>A second domain event of the host, for the tests that need two message types.</summary>
public sealed class OrderShipped
{
    public string OrderId { get; set; } = "";
}

[JsonSerializable(typeof(OrderPlaced))]
[JsonSerializable(typeof(OrderShipped))]
public sealed partial class InboundJsonContext : JsonSerializerContext;
