using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>
/// The driver of the email transport tests: an <see cref="IEmailClient"/> substitute as the provider, and the transport
/// of <c>UseEmailClient</c> with no logging wrapper, because the transport type is internal (D380). By default, the host
/// has an <see cref="IAttachmentStore"/> substitute.
/// </summary>
public sealed class EmailTransportTestDriver : ITransportTestDriver, IDisposable
{
    private readonly ServiceProvider _services;

    public EmailTransportTestDriver(bool withAttachmentStore = true)
    {
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:EnableLogging"] = "false" });
        var builder = services.AddMsgHatch().UseInMemoryStores().UseEmailClient(_ => Client);
        if (withAttachmentStore)
        {
            builder.UseAttachmentStore(_ => Attachments);
        }

        _services = services.Build();
    }

    public IEmailClient Client { get; } = Substitute.For<IEmailClient>();

    public IAttachmentStore Attachments { get; } = Substitute.For<IAttachmentStore>();

    public ITransport Transport => _services.GetRequiredService<ITransport>();

    public void Dispose() => _services.Dispose();

    public OutgoingMessage AMessage() => TestMessages.AnOutgoingEmail();

    public PublishReceipt Succeeds()
    {
        var receipt = new PublishReceipt("ses-1");
        Client.SendAsync(default, default!, default!, default).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<PublishReceipt>>(receipt));
        return receipt;
    }

    public void Fails(FailureType type) =>
        Client.SendAsync(default, default!, default!, default).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<PublishReceipt>>(new Failure(type)));

    public void WaitsUntilCancelled() =>
        Client.SendAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(static call => new ValueTask<FailureOr<PublishReceipt>>(WaitUntilCancelledAsync(call.ArgAt<CancellationToken>(3))));

    private static async Task<FailureOr<PublishReceipt>> WaitUntilCancelledAsync(CancellationToken ct)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return new Failure(FailureTypes.OperationCancelled);
    }
}
