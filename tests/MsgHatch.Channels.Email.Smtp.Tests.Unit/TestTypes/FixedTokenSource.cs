using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Smtp.Tests.Unit.TestTypes;

/// <summary>A token source of the host for the setup tests: it gives the same access token for each new connection.</summary>
internal sealed class FixedTokenSource : ISmtpAccessTokenSource
{
    public const string AccessToken = "token-of-the-host";

    public ValueTask<FailureOr<string>> GetAccessTokenAsync(CancellationToken ct) => ValueTask.FromResult<FailureOr<string>>(AccessToken);
}
