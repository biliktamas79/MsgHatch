using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Tests.Unit.Contracts;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>
/// The driver of the email transport tests: an <see cref="IEmailClient"/> substitute as the provider, and the transport
/// of <c>UseEmailClient</c> with no logging wrapper, because the transport type is internal (D380).
/// </summary>
public sealed class EmailTransportTestDriver : ITransportTestDriver, IDisposable
{
    private readonly ServiceProvider _services;

    public EmailTransportTestDriver()
    {
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:EnableLogging"] = "false" });
        services.AddMsgHatch().UseInMemoryStores().UseEmailClient(_ => Client);
        _services = services.Build();
    }

    public IEmailClient Client { get; } = Substitute.For<IEmailClient>();

    public ITransport Transport => _services.GetRequiredService<ITransport>();

    public void Dispose() => _services.Dispose();

    public OutgoingMessage AMessage() => TestMessages.AnOutgoingEmail();

    public PublishReceipt Succeeds()
    {
        var receipt = new PublishReceipt("ses-1");
        Client.SendAsync(default, default!, default).ReturnsForAnyArgs(ValueTask.FromResult<ErrorOr<PublishReceipt>>(receipt));
        return receipt;
    }

    public void Fails(ErrorType type) =>
        Client.SendAsync(default, default!, default).ReturnsForAnyArgs(ValueTask.FromResult<ErrorOr<PublishReceipt>>(new Error(type)));

    public void WaitsUntilCancelled() =>
        Client.SendAsync(default, default!, default)
            .ReturnsForAnyArgs(static call => new ValueTask<ErrorOr<PublishReceipt>>(WaitUntilCancelledAsync(call.ArgAt<CancellationToken>(2))));

    private static async Task<ErrorOr<PublishReceipt>> WaitUntilCancelledAsync(CancellationToken ct)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return new Error(Errors.OperationCancelled);
    }
}
