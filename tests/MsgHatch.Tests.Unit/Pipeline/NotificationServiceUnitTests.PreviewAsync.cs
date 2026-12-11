using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Tests.Unit.TestTypes.TestRoutes;

namespace MsgHatch.Tests.Unit.Pipeline;

/// <summary>The test messages and the previews (D82, D84).</summary>
public sealed partial class NotificationServiceUnitTests
{
    [Fact]
    public async Task ProcessAsync_TestFlagInTheContext_GoesToEachOutgoingMessage()
    {
        // Arrange
        _doubles.Routes = [ARoute("u1"), ARoute("u2")];
        await using var provider = _doubles.Build(_time);

        // Act
        await ProcessAsync(provider, AContext(flags: MessageFlags.Test));

        // Assert
        Assert.Equal([MessageFlags.Test, MessageFlags.Test], _doubles.Stored.Select(static m => m.Flags));
        _ = _doubles.Store(TenantKey.None).Received(1).AddAsync(OutgoingMessagesTo("u1", "u2"), Ct);
    }

    [Fact]
    public async Task PreviewAsync_OuterComposerError_ReturnsThatError()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        _doubles.Composer(TenantKey.None).ComposeAsync(default!, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<FailureOr<TestEnvelope>>>>(error));
        var context = AContext();
        await using var provider = _doubles.Build(_time);

        // Act
        var results = await PreviewAsync(provider, context, [ARoute("u1")]);

        // Assert
        Assert.Same(error, results.Failure);
        _ = _doubles.Composer(TenantKey.None).Received(1).ComposeAsync(ReceivedMessageOf(context), RoutesTo("u1"), Ct);
        _ = _doubles.Router(TenantKey.None).DidNotReceiveWithAnyArgs().RouteAsync(default!, Ct);
    }

    [Fact]
    public async Task PreviewAsync_Routes_StoresNothingCallsNoRouterAndReturnsOneResultForEachRouteInOrder()
    {
        // Arrange
        MessageRoute[] routes = [ARoute("u1"), ARoute("u2", channel: TestChannel.SecondId, settings: new OtherTestChannelSettings()), ARoute("u3")];
        var context = AContext();
        await using var provider = _doubles.Build(_time);

        // Act
        var results = await PreviewAsync(provider, context, routes);

        // Assert
        Assert.Equal(routes, results.Value.Select(static r => r.Route));
        Assert.Empty(_doubles.Stored);
        _ = _doubles.Composer(TenantKey.None).Received(1).ComposeAsync(ReceivedMessageOf(context), RoutesTo("u1", "u3"), Ct);
        _ = _doubles.SecondComposer(TenantKey.None).Received(1).ComposeAsync(ReceivedMessageOf(context), RoutesTo("u2"), Ct);
        _ = _doubles.Router(TenantKey.None).DidNotReceiveWithAnyArgs().RouteAsync(default!, Ct);
        _ = _doubles.Store(TenantKey.None).DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task PreviewAsync_Routes_EachResultHasTheOutgoingMessageThatProcessAsyncStoresWithTheTestFlag()
    {
        // Arrange
        MessageRoute[] routes = [ARoute("u1", trace: new TestTrace("first")), ARoute("u2", address: "client2@example.com")];
        _doubles.Routes = routes;
        var context = AContext(_tenant);
        await using var provider = _doubles.Build(_time);
        await ProcessAsync(provider, context with { Flags = MessageFlags.Test });

        // Act
        var results = await PreviewAsync(provider, context, routes);

        // Assert
        Assert.Equal(_doubles.Stored, results.Value.Select(static r => r.Message));
        Assert.Equal([MessageFlags.Test, MessageFlags.Test], results.Value.Select(static r => r.Message!.Flags));
        _ = _doubles.Router(_t1).Received(1).RouteAsync(ReceivedMessageOf(context), Ct);
        _ = _doubles.Composer(_t1).Received(2).ComposeAsync(ReceivedMessageOf(context), RoutesTo("u1", "u2"), Ct);
        _ = _doubles.Store(_t1).Received(1).AddAsync(OutgoingMessagesTo("u1", "u2"), Ct);
    }

    [Fact]
    public async Task PreviewAsync_RouteThatFailsACheck_GivesAResultWithItsError()
    {
        // Arrange
        MessageRoute[] routes = [ARoute("u1"), ARoute("u1", address: "second@example.com")]; // the second route has the same target and channel
        var context = AContext();
        await using var provider = _doubles.Build(_time);

        // Act
        var results = await PreviewAsync(provider, context, routes);

        // Assert
        Assert.Equal(
            [(true, (int?)null), (false, 409)],
            results.Value.Select(static r => (r.Message is not null, r.Failure?.Type.Code)));
        _ = _doubles.Composer(TenantKey.None).Received(1).ComposeAsync(
            ReceivedMessageOf(context), Arg.Is<ReadOnlyMemory<MessageRoute>>(r => r.ToArray().SequenceEqual(new[] { routes[0] })), Ct);
        _ = _doubles.Store(TenantKey.None).DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task PreviewAsync_RouteWithANullTargetId_GivesTheErrorInItsRouteResult()
    {
        // Arrange
        MessageRoute[] routes = [ARoute("u1"), ARoute("u2") with { Target = default }, ARoute("u3")]; // the second target has a null id
        var context = AContext();
        await using var provider = _doubles.Build(_time);

        // Act
        var results = await PreviewAsync(provider, context, routes);

        // Assert
        Assert.Equal(
            [(true, (int?)null), (false, FailureTypes.ValidationFailed.Code), (true, (int?)null)],
            results.Value.Select(static r => (r.Message is not null, r.Failure?.Type.Code)));
        _ = _doubles.Store(TenantKey.None).DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task PreviewAsync_NullRoutes_CallsTheRouterOneTimeAndReturnsItsRoutes()
    {
        // Arrange
        MessageRoute[] routes = [ARoute("u1"), ARoute("u2")];
        _doubles.Routes = routes;
        var context = AContext();
        await using var provider = _doubles.Build(_time);

        // Act
        var results = await PreviewAsync(provider, context, routes: null);

        // Assert
        Assert.Equal(routes, results.Value.Select(static r => r.Route));
        Assert.Empty(_doubles.Stored);
        _ = _doubles.Router(TenantKey.None).Received(1).RouteAsync(
            Arg.Is<ReceivedMessage<TestEvent>>(m => m.Delivery.Id == context.MessageId && m.Flags == MessageFlags.Test), Ct);
        _ = _doubles.Store(TenantKey.None).DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task PreviewAsync_UnregisteredEventType_ReturnsNotFound()
    {
        // Arrange
        await using var provider = _doubles.Build(_time);
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<INotificationService>();

        // Act
        var results = await service.PreviewAsync(new OtherTestEvent("text"), AContext(), routes: null, Ct);

        // Assert
        Assert.Equal(FailureTypes.NotFound, results.Failure?.Type);
        _ = _doubles.Router(TenantKey.None).DidNotReceiveWithAnyArgs().RouteAsync(default!, Ct);
    }

    public static TheoryData<string> PositionRows => new() { "OneChannelAsAnArray", "OneChannelAsAList", "TwoChannelsInTurns", "FailedRouteInTheMiddle" };

    [Theory]
    [MemberData(nameof(PositionRows))]
    public async Task PreviewAsync_Routes_EachOutcomeKeepsThePositionOfItsRouteAndEachComposerGetsTheRoutesOfItsChannelInOrder(string row)
    {
        // Arrange
        var routes = PositionRoutes(row);
        await using var provider = _doubles.Build(_time);

        // Act
        var results = await PreviewAsync(provider, AContext(), routes);

        // Assert
        Assert.Equal(
            routes.Select(static route => (route, route.Channel == TestChannel.ThirdId ? null : route.Target.Id)),
            results.Value.Select(static result => (result.Route, result.Message?.Target.Id)));
        Assert.Equal(ExpectedComposerCalls(routes, TestChannel.Id), ComposerCalls(_doubles.Composer(TenantKey.None)));
        Assert.Equal(ExpectedComposerCalls(routes, TestChannel.SecondId), ComposerCalls(_doubles.SecondComposer(TenantKey.None)));
    }

    [Fact]
    public async Task PreviewAsync_RoutesOnThreeChannelsInTurns_EachOutcomeKeepsThePositionOfItsRouteAndEachComposerGetsItsRoutesInOrder()
    {
        // Arrange
        var third = PipelineDoubles.EchoComposer<TestEvent, BaseTestEnvelope>(static route => new BaseTestEnvelope(route.Target.Id));
        var services = TestHost.CreateServices(_time);
        services.AddMsgHatch().AddTestChannel().AddSecondTestChannel().AddThirdTestChannel().UseInMemoryStores()
            .AddMessage("TestEvent", 2, TestJsonContext.Default.TestEvent, m => m
                .WithRouter((_, key) => _doubles.Router(key))
                .AsChannel(TestChannel.Id, "TestEnvelope", 1, TestJsonContext.Default.TestEnvelope, (_, key) => _doubles.Composer(key))
                .AsChannel(TestChannel.SecondId, "OtherEnvelope", 1, TestJsonContext.Default.OtherTestEnvelope, (_, key) => _doubles.SecondComposer(key))
                .AsChannel(TestChannel.ThirdId, "BaseEnvelope", 1, TestJsonContext.Default.BaseTestEnvelope, (_, _) => third));
        await using var provider = services.Build();
        MessageRoute[] routes =
        [
            ARoute("u1"), SecondChannelRoute("u2"), ARoute("u3", channel: TestChannel.ThirdId), ARoute("u4"),
            ARoute("u5", channel: TestChannel.ThirdId), SecondChannelRoute("u6"),
        ];

        // Act
        var results = await PreviewAsync(provider, AContext(), routes);

        // Assert
        Assert.Equal(
            ("u1:u1 u2:u2 u3:u3 u4:u4 u5:u5 u6:u6", "u1,u4", "u2,u6", "u3,u5"),
            (string.Join(" ", results.Value.Select(static result => $"{result.Route.Target.Id}:{result.Message?.Target.Id}")),
                string.Join(" ", ComposerCalls(_doubles.Composer(TenantKey.None))), string.Join(" ", ComposerCalls(_doubles.SecondComposer(TenantKey.None))),
                string.Join(" ", ComposerCalls(third))));
    }

    [Fact]
    public async Task PreviewAsync_SecondRouteForTheSameTargetAmongThreeRoutes_GivesConflictAtItsPosition()
    {
        // Arrange
        MessageRoute[] routes = [ARoute("u1"), ARoute("u2"), ARoute("u1", address: "second@example.com")];
        var context = AContext();
        await using var provider = _doubles.Build(_time);

        // Act
        var results = await PreviewAsync(provider, context, routes);

        // Assert
        Assert.Equal([null, null, 409], results.Value.Select(static result => result.Failure?.Type.Code));
        _ = _doubles.Composer(TenantKey.None).Received(1).ComposeAsync(
            ReceivedMessageOf(context), Arg.Is<ReadOnlyMemory<MessageRoute>>(r => r.ToArray().SequenceEqual(new[] { routes[0], routes[1] })), Ct);
    }

    [Fact]
    public async Task PreviewAsync_OneRoute_GivesNoConflict()
    {
        // Arrange
        var context = AContext();
        await using var provider = _doubles.Build(_time);

        // Act
        var results = await PreviewAsync(provider, context, [ARoute("u1")]);

        // Assert
        Assert.Null(Assert.Single(results.Value).Failure);
        _ = _doubles.Composer(TenantKey.None).Received(1).ComposeAsync(ReceivedMessageOf(context), RoutesTo("u1"), Ct);
    }

    private static IReadOnlyList<MessageRoute> PositionRoutes(string row) => row switch
    {
        "OneChannelAsAnArray" => (MessageRoute[])[ARoute("u1"), ARoute("u2"), ARoute("u3")],
        "OneChannelAsAList" => (List<MessageRoute>)[ARoute("u1"), ARoute("u2"), ARoute("u3")],
        "TwoChannelsInTurns" => (MessageRoute[])[ARoute("u1"), SecondChannelRoute("u2"), ARoute("u3"), SecondChannelRoute("u4")],
        _ => (MessageRoute[])[ARoute("u1"), SecondChannelRoute("u2"), ARoute("u3", channel: TestChannel.ThirdId), ARoute("u4"), SecondChannelRoute("u5")],
    };

    private static MessageRoute SecondChannelRoute(string userId) => ARoute(userId, channel: TestChannel.SecondId, settings: new OtherTestChannelSettings());

    private static string[] ExpectedComposerCalls(IReadOnlyList<MessageRoute> routes, ChannelId channel) =>
        routes.Any(route => route.Channel == channel) ? [string.Join(",", routes.Where(route => route.Channel == channel).Select(static route => route.Target.Id))] : [];

    private static string[] ComposerCalls(object composer) =>
        [.. composer.ReceivedCalls().Select(static call => string.Join(",", ((ReadOnlyMemory<MessageRoute>)call.GetArguments()[1]!).ToArray().Select(static route => route.Target.Id)))];

    private static async Task<FailureOr<IReadOnlyList<RouteResult>>> PreviewAsync(
        IServiceProvider provider, MessageContext context, IReadOnlyList<MessageRoute>? routes)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<INotificationService>()
            .PreviewAsync(new TestEvent("text"), context, routes, Ct);
    }
}
