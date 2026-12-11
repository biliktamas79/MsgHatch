using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MessageContext = MsgHatch.Domain.Delivery.MessageContext;

namespace MsgHatch.Inbound.MassTransit;

/// <summary>
/// The MassTransit consumer of one message type (D417). MassTransit resolves it from the DI scope of each message, so
/// <see cref="INotificationService"/> and the router get the scope of the message. The mode of the options selects
/// <c>ProcessAsync</c> or <c>AcceptAsync</c> (D418).
/// </summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
internal sealed class MassTransitEventConsumer<TEvent>(
    INotificationService notifications,
    IOptions<MassTransitInboundOptions> options,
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
        if (messageContext.IsFailure)
        {
            throw Failure(messageContext.Failure!, context.MessageId);
        }

        var error = options.Value.Mode == MassTransitInboundMode.Accept
            ? await AcceptAsync(context, messageContext.Value)
            : await ProcessAsync(context, messageContext.Value);
        if (error is not null)
        {
            throw FailureOfTheCall(error, context);
        }
    }

    private async ValueTask<Failure?> ProcessAsync(ConsumeContext<TEvent> context, MessageContext messageContext)
    {
        var result = await notifications.ProcessAsync(context.Message, messageContext, context.CancellationToken);
        return result.IsFailure ? result.Failure : null;
    }

    private async ValueTask<Failure?> AcceptAsync(ConsumeContext<TEvent> context, MessageContext messageContext)
    {
        var inboxId = await notifications.AcceptAsync(context.Message, messageContext, context.CancellationToken);
        return inboxId.IsFailure ? inboxId.Failure : null;
    }

    /// <summary>
    /// A cancel of the consume context is a stop of the bus, not a failure of the message, so it gives
    /// <see cref="OperationCanceledException"/> with the token of the consume context (D420).
    /// </summary>
    private static InvalidOperationException FailureOfTheCall(Failure error, ConsumeContext context)
    {
        if (error.Type == FailureTypes.OperationCancelled)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
        }

        return Failure(error, context.MessageId);
    }

    private FailureOr<MessageContext> MessageContextOf(ConsumeContext<TEvent> context)
    {
        if (context.MessageId is not { } messageId)
        {
            _logger.MessageIdMissing(_eventType);
            return new Failure(FailureTypes.ValidationFailed, $"A MassTransit message of the event type {_eventType} must have a message id. It has none.");
        }

        var tenantId = TenantOf(context, messageId);
        if (tenantId.IsFailure)
        {
            return tenantId.Failure!;
        }

        var flags = FlagsOf(context, messageId);
        return flags.IsFailure ? flags.Failure! : new MessageContext(messageId, tenantId.Value, flags.Value);
    }

    private FailureOr<TenantId?> TenantOf(ConsumeContext<TEvent> context, Guid messageId)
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
        return tenantId.IsFailure ? HeaderInvalid(messageId, _tenantHeader, "a valid tenant id") : tenantId.Value;
    }

    private FailureOr<MessageFlags> FlagsOf(ConsumeContext<TEvent> context, Guid messageId) =>
        HeaderOf(context, _testHeader) switch
        {
            null => MessageFlags.None,
            var header when header.Equals("true", StringComparison.OrdinalIgnoreCase) => MessageFlags.Test,
            var header when header.Equals("false", StringComparison.OrdinalIgnoreCase) => MessageFlags.None,
            _ => HeaderInvalid(messageId, _testHeader, "true or false"),
        };

    private static string? HeaderOf(ConsumeContext context, string name) =>
        context.Headers.TryGetHeader(name, out var value) ? value?.ToString() ?? "" : null;

    private Failure HeaderInvalid(Guid messageId, string header, string rule)
    {
        _logger.HeaderInvalid(messageId, _eventType, header);
        return new Failure(FailureTypes.ValidationFailed, $"The header {header} of the MassTransit message {messageId} must hold {rule}. It holds another value.");
    }

    private static InvalidOperationException Failure(Failure error, Guid? messageId)
    {
        var exception = new InvalidOperationException(
            $"MsgHatch could not take the MassTransit message {messageId?.ToString() ?? "with no message id"} of the event type {_eventType}, because of the error {error.Type.Name} ({error.Type.Code}).",
            error.Exception);
        exception.Data[TransientKey] = error.Type.IsTransient;
        return exception;
    }
}
