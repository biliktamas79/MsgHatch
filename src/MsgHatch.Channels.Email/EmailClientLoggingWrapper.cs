using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The logging wrapper of an email client (section 4.15). It logs the outgoing message id, and the count and the total
/// bytes of the attachments, and never an address, the subject, a body, or a file name of the email (D611).
/// </summary>
internal sealed class EmailClientLoggingWrapper(IEmailClient inner, ILogger<EmailClientLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), IEmailClient
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<PublishReceipt>> SendAsync(
        Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SendAsync(messageId, message, attachments, ct);
        LogSend(messageId, attachments.Count, BytesOf(message.Attachments), result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> CheckHealthAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.CheckHealthAsync(ct);
        LogCheckHealth(error, time.GetElapsedTime(started).TotalMilliseconds);
        return error;
    }

    private void LogSend(Guid messageId, int attachmentCount, long attachmentBytes, FailureOr<PublishReceipt> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.SendFailed(
                level, messageId, attachmentCount, attachmentBytes, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.SendSucceeded(messageId, attachmentCount, attachmentBytes, elapsedMs);
        }
    }

    private static long BytesOf(IReadOnlyList<EmailAttachment>? files)
    {
        var bytes = 0L;
        for (var index = 0; index < (files?.Count ?? 0); index++)
        {
            bytes += files![index].Length;
        }

        return bytes;
    }

    private void LogCheckHealth(Failure? error, double elapsedMs)
    {
        if (error is null)
        {
            logger.CheckHealthSucceeded(elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.CheckHealthFailed(level, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
        }
    }
}
