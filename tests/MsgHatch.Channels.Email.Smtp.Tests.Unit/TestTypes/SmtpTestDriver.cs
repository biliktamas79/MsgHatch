using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Tests.Unit.Contracts;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Smtp.Tests.Unit.TestTypes;

/// <summary>The driver of the SMTP client tests: <see cref="FakeSmtpServer"/> with no TLS and no login as the provider.</summary>
internal sealed class SmtpTestDriver : IEmailClientTestDriver, IAsyncDisposable
{
    public FakeSmtpServer Server { get; } = new(offersAuth: false);

    public FakeLogger<SmtpEmailClient> Logger { get; } = new();

    public SmtpEmailClient NewClient() => new(Options.Create(SmtpTestOptions.For(Server)), Logger);

    public void Accepts(string providerMessageId) => Server.Replies(FakeSmtpServer.End, $"250 2.0.0 Ok: queued as {providerMessageId}");

    public void Fails(FailureType type)
    {
        if (type == FailureTypes.Rejected)
        {
            Server.Replies("RCPT", "550 5.1.1 Unknown user");
        }
        else if (type == FailureTypes.Unavailable)
        {
            Server.Replies("MAIL", "451 4.3.0 Try again later");
        }
        else
        {
            throw new ArgumentOutOfRangeException(nameof(type), type.Name, "The driver has no SMTP reply for this error type.");
        }
    }

    public void WaitsUntilCancelled() => Server.HangsAt(FakeSmtpServer.Greeting);

    public void CanSend()
    {
    }

    public void CannotSend() => Server.Replies("NOOP", "421 4.3.0 Service not available");

    public ValueTask DisposeAsync() => Server.DisposeAsync();
}
