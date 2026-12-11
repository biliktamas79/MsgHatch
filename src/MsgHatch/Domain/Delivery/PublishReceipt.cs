namespace MsgHatch.Domain.Delivery;

/// <summary>The receipt of a transport for a sent message.</summary>
/// <param name="ProviderMessageId">The message id of the provider, or null when the provider gives none.</param>
public readonly record struct PublishReceipt(string? ProviderMessageId)
{
    /// <summary>
    /// The text of the reply of the provider to the send, with no status code, for example <c>2.0.0 Ok: queued as 4FQX2</c>
    /// of an SMTP server, or null when the transport gives none (D409).
    /// </summary>
    public string? ProviderResponse { get; init; }
}
