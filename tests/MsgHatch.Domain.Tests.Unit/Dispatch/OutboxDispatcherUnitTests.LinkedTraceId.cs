using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static MsgHatch.Domain.Tests.Unit.TestTypes.OutboxDispatchDoubles;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

/// <summary>The logger scope <c>LinkedTraceId</c> of each send (D454).</summary>
public sealed partial class OutboxDispatcherUnitTests
{
    private const string _linkedTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
    private static readonly EventId _transportEvent = new(9001, "TransportSend");

    private static readonly Action<MsgHatchBuilder> _withLogging = static b => b.Services.Configure<MsgHatchOptions>(static o => o.EnableLogging = true);

    public static TheoryData<string?, string[]> LinkedTraceRows => new()
    {
        { "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", ["LinkedTraceId=4bf92f3577b34da6a3ce929d0e0e4736"] },
        { "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00", ["LinkedTraceId=4bf92f3577b34da6a3ce929d0e0e4736"] },
        { "cc-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", ["LinkedTraceId=4bf92f3577b34da6a3ce929d0e0e4736"] },
        { null, [] },
        { "", [] },
        { "ff-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", [] },
        { "0g-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", [] },
        { "00-00000000000000000000000000000000-00f067aa0ba902b7-01", [] },
        { "00-4bf92f3577b34da6a3ce929d0e0e4736-0000000000000000-01", [] },
        { "00-4BF92F3577B34DA6A3CE929D0E0E4736-00f067aa0ba902b7-01", [] },
        { "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-0g", [] },
        { "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-001", [] },
    };

    [Theory]
    [MemberData(nameof(LinkedTraceRows))]
    public async Task DispatchPendingAsync_TraceContextOfTheMessage_GivesTheRecordOfTheTransportTheScopeOfAValidContextOnly_D454(
        string? traceParent, string[] expectedScope)
    {
        // Arrange
        var message = AMessage() with { TraceParent = traceParent };
        _doubles.ClaimsGive(TestChannel.Id, Claim(message));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(transports: transport);
        LogsEachSend(transport, provider);

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal(expectedScope, LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id == _transportEvent)));
    }

    [Fact]
    public async Task DispatchPendingAsync_TraceContextOfTheMessage_GivesTheRecordOfTheTryTheLinkedTraceId_D454()
    {
        // Arrange
        _doubles.ClaimsGive(TestChannel.Id, Claim(AMessage() with { TraceParent = _messageTraceParent }));
        await using var provider = _doubles.Build(more: _withLogging, transports: TestTransports.For(TestChannel.Id));

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LinkedTrace.Of(_linkedTraceId), LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1306)));
    }

    [Fact]
    public async Task DispatchPendingAsync_TraceContextAndATransportThatThrows_GivesTheEvent1400TheLinkedTraceId_D454()
    {
        // Arrange
        _doubles.ClaimsGive(TestChannel.Id, Claim(AMessage() with { TraceParent = _messageTraceParent }));
        var transport = TestTransports.For(TestChannel.Id);
        transport.SendAsync(default!, default, Ct).ThrowsAsyncForAnyArgs(new InvalidOperationException("defective transport"));
        await using var provider = _doubles.Build(transports: transport);

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LinkedTrace.Of(_linkedTraceId), LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1400)));
    }

    [Fact]
    public async Task DispatchPendingAsync_TraceContextAndAStoreThatThrowsAtTheRecord_GivesTheEvent1400TheLinkedTraceId_D454()
    {
        // Arrange
        var message = AMessage() with { TraceParent = _messageTraceParent };
        _doubles.ClaimsGive(TestChannel.Id, Claim(message));
        _doubles.Store.RecordTryAsync(Arg.Is<OutgoingMessage>(m => m == message), Arg.Any<PublishTry>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("defective store"));
        await using var provider = _doubles.Build(transports: TestTransports.For(TestChannel.Id));

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LinkedTrace.Of(_linkedTraceId), LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1400)));
    }

    [Fact]
    public async Task DispatchPendingAsync_TraceContext_GivesTheScopeTheTextOfAProviderThatWritesAScopeAsText_D454()
    {
        // Arrange
        _doubles.ClaimsGive(TestChannel.Id, Claim(AMessage() with { TraceParent = _messageTraceParent }));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(transports: transport);
        LogsEachSend(transport, provider);

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        var scope = Assert.Single(Assert.Single(provider.LogRecords(), static r => r.Id == _transportEvent).Scopes);
        Assert.Equal($"LinkedTraceId:{_linkedTraceId}", scope?.ToString());
    }

    public static TheoryData<PublishOutcome> NoSendRows => new() { PublishOutcome.Expired, PublishOutcome.Suppressed };

    [Theory]
    [MemberData(nameof(NoSendRows))]
    public async Task DispatchPendingAsync_TraceContextAndATryWithNoSend_GivesTheRecordOfTheTryTheLinkedTraceId_D454(PublishOutcome outcome)
    {
        // Arrange
        var message = outcome == PublishOutcome.Expired
            ? AMessage(expiresAtUtc: _doubles.Now.AddMinutes(-1))
            : AMessage(flags: MessageFlags.Test); // the default test delivery is Suppress
        _doubles.ClaimsGive(TestChannel.Id, Claim(message with { TraceParent = _messageTraceParent }));
        var transport = TestTransports.For(TestChannel.Id);
        await using var provider = _doubles.Build(more: _withLogging, transports: transport);

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LinkedTrace.Of(_linkedTraceId), LinkedTrace.ScopeOf(Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1306)));
        _ = transport.DidNotReceiveWithAnyArgs().SendAsync(default!, default, Ct);
    }

    private static void LogsEachSend(ITransport transport, IServiceProvider provider)
    {
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Host.Transport");
        transport.SendAsync(default!, default, Ct).ReturnsForAnyArgs(_ =>
        {
            logger.Log(LogLevel.Information, _transportEvent, "Sent", null, static (state, _) => state);
            return ValueTask.FromResult<ErrorOr<PublishReceipt>>(new PublishReceipt("provider-1"));
        });
    }
}
