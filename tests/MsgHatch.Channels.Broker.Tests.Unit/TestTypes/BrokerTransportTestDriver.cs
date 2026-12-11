using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Broker.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Channels.Broker.Tests.Unit.TestTypes;

/// <summary>
/// The driver of the broker transport tests: a broker client substitute as the provider, and a registry with the entry of
/// the content type of <see cref="BrokerMessages"/>, and the transport of <c>UseBrokerClient</c> with no logging wrapper,
/// because the transport type is internal (D380).
/// </summary>
public sealed class BrokerTransportTestDriver : ITransportTestDriver, IDisposable
{
    private readonly ServiceProvider _services;

    public BrokerTransportTestDriver()
    {
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:EnableLogging"] = "false" });
        services.AddMsgHatch().UseInMemoryStores().UseBrokerClient(_ => Client).AddContentTypeOfBrokerMessages();
        _services = services.Build();
    }

    public IBrokerClient Client { get; } = Substitute.For<IBrokerClient>();

    public ITransport Transport => _services.GetRequiredService<ITransport>();

    public void Dispose() => _services.Dispose();

    public OutgoingMessage AMessage() => BrokerMessages.AnOutgoingMessage();

    public PublishReceipt Succeeds()
    {
        var receipt = new PublishReceipt("broker-1");
        Client.PublishAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<PublishReceipt>>(receipt));
        return receipt;
    }

    public void Fails(FailureType type) =>
        Client.PublishAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<PublishReceipt>>(new Failure(type)));

    public void WaitsUntilCancelled() =>
        Client.PublishAsync(default, default)
            .ReturnsForAnyArgs(static call => new ValueTask<FailureOr<PublishReceipt>>(WaitUntilCancelledAsync(call.ArgAt<CancellationToken>(1))));

    private static async Task<FailureOr<PublishReceipt>> WaitUntilCancelledAsync(CancellationToken ct)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return new Failure(FailureTypes.OperationCancelled);
    }
}
