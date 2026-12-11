using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Tests.Unit.TestTypes.TestRoutes;

namespace MsgHatch.Tests.Unit.Pipeline;

/// <summary>
/// The store of the routes that succeeded before the pipeline gives a transient error of a route or an outer error of a
/// composer (D505, D513).
/// </summary>
public sealed partial class NotificationServiceUnitTests
{


    [Fact]
    public async Task ProcessAsync_TransientErrorOfOneOfThreeRoutes_StoresTheOtherTwoAndFailsTheEventWithThatError()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        _doubles.Routes = [ARoute("u1"), ARoute("u2"), ARoute("u3")];
        _doubles.Composer(TenantKey.None).ComposeAsync(default!, default, Ct)
            .ReturnsForAnyArgs(Envelopes(new TestEnvelope("first"), error, new TestEnvelope("third")));
        var signal = Substitute.For<IDispatchSignal>();
        await using var provider = _doubles.Build(_time, more: b => b.UseDispatchSignal(_ => signal));

        // Act
        var result = await ProcessAsync(provider, AContext());

        // Assert
        Assert.Same(error, result.Failure);
        Assert.Equal(["u1", "u3"], _doubles.Stored.Select(static m => m.Target.Id));
        _ = _doubles.Store(TenantKey.None).Received(1).AddAsync(OutgoingMessagesTo("u1", "u3"), Ct);
        _ = signal.Received(1).NotifyAsync(DispatchTopic.ForChannel(TestChannel.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessAsync_SecondTryAfterATransientErrorOfOneRoute_AddsOnlyTheRouteThatFailedBefore()
    {
        // Arrange
        var composer = Substitute.For<IEnvelopeComposer<TestEvent, TestEnvelope>>();
        composer.ComposeAsync(default!, default, Ct).ReturnsForAnyArgs(
            Envelopes(new TestEnvelope("first"), new Failure(FailureTypes.Unavailable), new TestEnvelope("third")),
            Envelopes(new TestEnvelope("first again"), new TestEnvelope("second"), new TestEnvelope("third again")));
        MessageRoute[] routes = [ARoute("u1"), ARoute("u2"), ARoute("u3")];
        await using var provider = BuildWithInMemoryStores(routes, composer);
        var context = AContext();
        var firstTryAtUtc = _time.GetUtcNow().UtcDateTime;
        var first = await ProcessAsync(provider, context);
        _time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var second = await ProcessAsync(provider, context);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 3), (first.Failure?.Type, second.Value.Stored));
        Assert.Equal(
            [
                ("u1", (object)new TestEnvelope("first"), firstTryAtUtc),
                ("u2", new TestEnvelope("second"), firstTryAtUtc.AddMinutes(1)),
                ("u3", new TestEnvelope("third"), firstTryAtUtc),
            ],
            provider.GetRequiredService<InMemoryOutboxStore>().GetMessages()
                .OrderBy(static m => m.Target.Id, StringComparer.Ordinal)
                .Select(static m => (m.Target.Id, m.Content, m.Delivery.CreatedAtUtc)));
    }

    [Theory]
    [InlineData("a transient error", 503)]
    [InlineData("a permanent error", 400)]
    public async Task ProcessAsync_OuterErrorOfTheComposerOfOneOfTwoChannels_StoresTheMessagesOfTheOtherChannelAndGivesThatError(
        string row, int errorCode)
    {
        // Arrange
        var error = new Failure(FailureTypes.Find(errorCode)!);
        _doubles.Routes = RoutesOfTwoChannels();
        _doubles.Composer(TenantKey.None).ComposeAsync(default!, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<FailureOr<TestEnvelope>>>>(error));
        var context = AContext();
        await using var provider = _doubles.Build(_time);

        // Act
        var result = await ProcessAsync(provider, context);

        // Assert
        Assert.Same(error, result.Failure);
        Assert.Equal((row, "u2"), (row, TargetIdsOf(_doubles.Stored)));
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id == 1013);
        _ = _doubles.Composer(TenantKey.None).Received(1).ComposeAsync(ReceivedMessageOf(context), RoutesTo("u1", "u3"), Ct);
        _ = _doubles.SecondComposer(TenantKey.None).Received(1).ComposeAsync(ReceivedMessageOf(context), RoutesTo("u2"), Ct);
        _ = _doubles.Store(TenantKey.None).Received(1).AddAsync(OutgoingMessagesTo("u2"), Ct);
    }

    [Fact]
    public async Task ProcessAsync_OuterErrorOfTheComposerOfTheSecondOfTwoChannels_StoresTheMessagesOfTheFirstChannelAndGivesThatError()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        _doubles.Routes = RoutesOfTwoChannels();
        _doubles.SecondComposer(TenantKey.None).ComposeAsync(default!, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<FailureOr<OtherTestEnvelope>>>>(error));
        await using var provider = _doubles.Build(_time);

        // Act
        var result = await ProcessAsync(provider, AContext());

        // Assert
        Assert.Same(error, result.Failure);
        Assert.Equal("u1,u3", TargetIdsOf(_doubles.Stored));
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id == 1013);
        _ = _doubles.Store(TenantKey.None).Received(1).AddAsync(OutgoingMessagesTo("u1", "u3"), Ct);
    }

    [Fact]
    public async Task ProcessAsync_OuterErrorOfTheOnlyChannelAndARouteThatFailsItsCheck_StoresNothingAndGivesThatErrorWithNoRecordOfARoute()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        _doubles.Routes = [ARoute("u1"), ARoute("u9", channel: new ChannelId("Unregistered"))]; // the second route fails its check, so one channel composes
        _doubles.Composer(TenantKey.None).ComposeAsync(default!, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<FailureOr<TestEnvelope>>>>(error));
        await using var provider = _doubles.Build(_time);

        // Act
        var result = await ProcessAsync(provider, AContext());

        // Assert
        Assert.Same(error, result.Failure);
        Assert.Empty(_doubles.Stored);
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id == 1013);
        _ = _doubles.Store(TenantKey.None).DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task PreviewAsync_OuterErrorOfOneChannel_GivesThatError()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        _doubles.Composer(TenantKey.None).ComposeAsync(default!, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<FailureOr<TestEnvelope>>>>(error));
        MessageRoute[] routes = [ARoute("u1"), ARoute("u2", channel: TestChannel.SecondId, settings: new OtherTestChannelSettings())];
        var context = AContext();
        await using var provider = _doubles.Build(_time);

        // Act
        var results = await PreviewAsync(provider, context, routes);

        // Assert
        Assert.Same(error, results.Failure);
        _ = _doubles.SecondComposer(TenantKey.None).Received(1).ComposeAsync(ReceivedMessageOf(context), RoutesTo("u2"), Ct);
        _ = _doubles.Store(TenantKey.None).DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task ProcessAsync_ErrorOfTheOutboxAndATransientErrorOfARoute_GivesTheErrorOfTheOutbox()
    {
        // Arrange
        var errorOfTheOutbox = new Failure(FailureTypes.Rejected);
        _doubles.Routes = [ARoute("u1"), ARoute("u2")];
        _doubles.Composer(TenantKey.None).ComposeAsync(default!, default, Ct)
            .ReturnsForAnyArgs(Envelopes(new TestEnvelope("first"), new Failure(FailureTypes.Unavailable)));
        _doubles.Store(TenantKey.None).AddAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(errorOfTheOutbox));
        await using var provider = _doubles.Build(_time);

        // Act
        var result = await ProcessAsync(provider, AContext());

        // Assert
        Assert.Same(errorOfTheOutbox, result.Failure);
        _ = _doubles.Store(TenantKey.None).Received(1).AddAsync(OutgoingMessagesTo("u1"), Ct);
    }

    [Fact]
    public async Task ProcessAsync_OuterErrorOfOneChannelAndATransientErrorOfARouteOfTheOtherChannel_GivesTheOuterError()
    {
        // Arrange
        var outerError = new Failure(FailureTypes.Rejected);
        _doubles.Routes = RoutesOfTwoChannels();
        _doubles.Composer(TenantKey.None).ComposeAsync(default!, default, Ct)
            .ReturnsForAnyArgs(Envelopes(new TestEnvelope("first"), new Failure(FailureTypes.Unavailable)));
        _doubles.SecondComposer(TenantKey.None).ComposeAsync(default!, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<FailureOr<OtherTestEnvelope>>>>(outerError));
        await using var provider = _doubles.Build(_time);

        // Act
        var result = await ProcessAsync(provider, AContext());

        // Assert
        Assert.Same(outerError, result.Failure);
        Assert.Equal("u1", TargetIdsOf(_doubles.Stored));
        _ = _doubles.Store(TenantKey.None).Received(1).AddAsync(OutgoingMessagesTo("u1"), Ct);
    }

    /// <summary>The routes u1 and u3 on the test channel, and the route u2 on the second test channel between them.</summary>
    private static MessageRoute[] RoutesOfTwoChannels() =>
    [
        ARoute("u1"),
        ARoute("u2", channel: TestChannel.SecondId, settings: new OtherTestChannelSettings()),
        ARoute("u3"),
    ];

    private static ValueTask<FailureOr<IReadOnlyList<FailureOr<TestEnvelope>>>> Envelopes(params FailureOr<TestEnvelope>[] envelopes) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<FailureOr<TestEnvelope>>>.ForValue(envelopes));

    private ServiceProvider BuildWithInMemoryStores(MessageRoute[] routes, IEnvelopeComposer<TestEvent, TestEnvelope> composer)
    {
        var services = TestHost.CreateServices(_time);
        services.AddMsgHatch()
            .AddTestChannel()
            .UseInMemoryStores()
            .AddMessage("TestEvent", 2, TestJsonContext.Default.TestEvent, m => m
                .WithRouter((_, _) => PipelineDoubles.RouterGiving<TestEvent>(() => routes))
                .AsChannel(TestChannel.Id, "TestEnvelope", 1, TestJsonContext.Default.TestEnvelope, (_, _) => composer));
        return services.Build();
    }
}
