using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Smtp;

/// <summary>
/// The source of the OAuth2 access token of the SMTP login with XOAUTH2 (D408), which <c>UseSmtp&lt;TTokenSource&gt;</c>
/// registers as a singleton. The host gets the token, for example with <c>Azure.Identity</c>. The client asks for a token
/// for each new connection, and keeps no token.
/// </summary>
public interface ISmtpAccessTokenSource
{
    /// <summary>Gives an access token that is valid for the login of a new connection.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The access token, or the error. An error or an exception gives <c>Unavailable</c> to the send (D407).</returns>
    ValueTask<FailureOr<string>> GetAccessTokenAsync(CancellationToken ct);
}
