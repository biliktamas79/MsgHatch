using System.Text.Json.Serialization;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using NSubstitute;

namespace MsgHatch.Tests.Unit.TestTypes.ReadmeHost;

/// <summary>The domain event of the host of the README: a user placed an order.</summary>
public sealed record OrderPlaced(string OrderId, string UserId);

/// <summary>The envelope of the channel <c>Notices</c> of the host of the README.</summary>
public sealed record OrderNotice(string Text);

/// <summary>The router of the host of the README: one route to the user of the order on the channel <c>Notices</c>.</summary>
public sealed class OrderPlacedRouter : IMessageRouter<OrderPlaced>
{
    public ValueTask<FailureOr<IReadOnlyList<MessageRoute>>> RouteAsync(ReceivedMessage<OrderPlaced> message, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<MessageRoute>>.ForValue([TestRoutes.ARoute(message.Event.UserId, channel: NoticeChannel.Id)]));
}

/// <summary>The composer of the host of the README: one <see cref="OrderNotice"/> for each route.</summary>
public sealed class OrderNoticeComposer : IEnvelopeComposer<OrderPlaced, OrderNotice>
{
    public ValueTask<FailureOr<IReadOnlyList<FailureOr<OrderNotice>>>> ComposeAsync(
        ReceivedMessage<OrderPlaced> message, ReadOnlyMemory<MessageRoute> routes, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<FailureOr<OrderNotice>>>.ForValue(
            [.. routes.ToArray().Select(_ => FailureOr<OrderNotice>.ForValue(new OrderNotice($"Order {message.Event.OrderId} is placed.")))]));
}

/// <summary>The source-generated JSON context of the host of the README.</summary>
[JsonSerializable(typeof(OrderPlaced))]
[JsonSerializable(typeof(OrderNotice))]
public sealed partial class AppJsonContext : JsonSerializerContext;

/// <summary>The channel <c>Notices</c> of the host of the README, with the registration that a channel package does in its setup method.</summary>
public static class NoticeChannel
{
    public static readonly ChannelId Id = new("Notices");

    public static MsgHatchBuilder AddNoticeChannel(this MsgHatchBuilder builder) => builder.AddNoticeChannel(Id);

    /// <summary>The same channel under another id, for a README example that names a channel such as <c>Email</c>.</summary>
    public static MsgHatchBuilder AddNoticeChannel(this MsgHatchBuilder builder, ChannelId id) =>
        builder.AddChannelType(
            new ChannelDescriptor<TestChannelSettings>(id, id.Name, ChannelFeatures.None), 1, TestJsonContext.Default.TestChannelSettings,
            Substitute.For<IChannelSettingsValidator>());
}
