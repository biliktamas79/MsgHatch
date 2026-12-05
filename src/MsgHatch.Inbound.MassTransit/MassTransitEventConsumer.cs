using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MessageContext = MsgHatch.Domain.Delivery.MessageContext;

namespace MsgHatch.Inbound.MassTransit;

/// <summary>
/// The MassTransit consumer of one message type (D417). MassTransit resolves it from the DI scope of each message, so
/// <see cref="INotificationService"/> and the router get the scope of the message.
/// </summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
internal sealed class MassTransitEventConsumer<TEvent>(
    INotificationService notifications,
    ILogger<MassTransitEventConsumer<TEvent>>? logger = null,
    MassTransitTenant<TEvent>? tenant = null) : IConsumer<TEvent>
    where TEvent : class
{
    /// <summary>The key of <see cref="Exception.Data"/> that holds whether the error of a failed consume is transient (D420).</summary>
    public const string TransientKey = "MsgHatch.Transient";

    private const string _tenantHeader = "msghatch-tenant";
    private const string _testHeader = "msghatch-test";
    private static readonly string _eventType = typeof(TEvent).Name;
    private readonly ILogger _logger = logger ?? (ILogger)NullLogger.Instance;

    public async Task Consume(ConsumeContext<TEvent> context)
    {
        var messageContext = MessageContextOf(context);
        if (messageContext.IsError)
        {
            throw Failure(messageContext.Error!, context.MessageId);
        }

        var result = await notifications.ProcessAsync(context.Message, messageContext.Value, context.CancellationToken);
        if (result.IsError)
        {
            throw FailureOfTheCall(result.Error!, context);
        }
    }

    /// <summary>
    /// A cancel of the consume context is a stop of the bus, not a failure of the message, so it gives
    /// <see cref="OperationCanceledException"/> with the token of the consume context (D420).
    /// </summary>
    private static InvalidOperationException FailureOfTheCall(Error error, ConsumeContext context)
    {
        if (error.Type == Errors.OperationCancelled)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
        }

        return Failure(error, context.MessageId);
    }

    private ErrorOr<MessageContext> MessageContextOf(ConsumeContext<TEvent> context)
    {
        if (context.MessageId is not { } messageId)
        {
            _logger.MessageIdMissing(_eventType);
            return new Error(Errors.ValidationFailed, $"A MassTransit message of the event type {_eventType} must have a message id. It has none.");
        }

        var tenantId = TenantOf(context, messageId);
        if (tenantId.IsError)
        {
            return tenantId.Error!;
        }

        var flags = FlagsOf(context, messageId);
        return flags.IsError ? flags.Error! : new MessageContext(messageId, tenantId.Value, flags.Value);
    }

    private ErrorOr<TenantId?> TenantOf(ConsumeContext<TEvent> context, Guid messageId)
    {
        if (tenant is not null)
        {
            return tenant.Of(context.Message);
        }

        var header = HeaderOf(context, _tenantHeader);
        if (header is null)
        {
            return (TenantId?)null;
        }

        var tenantId = TenantId.Create(header);
        return tenantId.IsError ? HeaderInvalid(messageId, _tenantHeader, "a valid tenant id") : tenantId.Value;
    }

    private ErrorOr<MessageFlags> FlagsOf(ConsumeContext<TEvent> context, Guid messageId) =>
        HeaderOf(context, _testHeader) switch
        {
            null => MessageFlags.None,
            var header when header.Equals("true", StringComparison.OrdinalIgnoreCase) => MessageFlags.Test,
            var header when header.Equals("false", StringComparison.OrdinalIgnoreCase) => MessageFlags.None,
            _ => HeaderInvalid(messageId, _testHeader, "true or false"),
        };

    private static string? HeaderOf(ConsumeContext context, string name) =>
        context.Headers.TryGetHeader(name, out var value) ? value?.ToString() ?? "" : null;

    private Error HeaderInvalid(Guid messageId, string header, string rule)
    {
        _logger.HeaderInvalid(messageId, _eventType, header);
        return new Error(Errors.ValidationFailed, $"The header {header} of the MassTransit message {messageId} must hold {rule}. It holds another value.");
    }

    private static InvalidOperationException Failure(Error error, Guid? messageId)
    {
        var exception = new InvalidOperationException(
            $"MsgHatch could not take the MassTransit message {messageId?.ToString() ?? "with no message id"} of the event type {_eventType}, because of the error {error.Type.Name} ({error.Type.Code}).",
            error.Exception);
        exception.Data[TransientKey] = error.Type.IsTransient;
        return exception;
    }
}
