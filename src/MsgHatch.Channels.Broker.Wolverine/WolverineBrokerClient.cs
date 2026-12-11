using System.Text.Json;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using Wolverine;
using Wolverine.Runtime.Routing;
using Wolverine.Transports;
using Wolverine.Transports.Sending;

namespace MsgHatch.Channels.Broker.Wolverine;

/// <summary>
/// The broker client of Wolverine (D134). It sends the payload with <see cref="IMessageBus.SendAsync{T}"/>, which
/// routes by the run-time type of the payload, with the headers and the tenant id in <see cref="DeliveryOptions"/>.
/// A payload type with no Wolverine route gives the permanent <see cref="FailureTypes.NotFound"/>, because
/// <see cref="IMessageBus.PublishAsync{T}"/> would drop the message with no error. An exception that a retry cannot fix
/// gives the permanent <see cref="FailureTypes.Rejected"/>: a message that the transport refuses, a message that is too large,
/// and a serialization failure. So the outbox does not retry them.
/// Wolverine gives no message id, so the receipt has no provider id. Wolverine writes the id of
/// <see cref="System.Diagnostics.Activity.Current"/>, the <c>send</c> span of MsgHatch, into its header <c>parent-id</c>.
/// </summary>
public sealed class WolverineBrokerClient : IBrokerClient
{
    private readonly Func<IMessageBus> _bus;

    /// <summary>Creates the client. Only the setup method of the package calls it.</summary>
    /// <param name="bus">
    /// The factory of the message bus of one publish. <c>UseWolverineBroker</c> gives a new <c>MessageBus</c> on the
    /// runtime of the host, because Wolverine registers <see cref="IMessageBus"/> as a scoped service.
    /// </param>
    /// <param name="classifiers">
    /// The exception classifiers of the host, for example for the exceptions of its Wolverine transport package (D141). The
    /// client asks them before its built-in mapping. Null means none.
    /// </param>
    internal WolverineBrokerClient(Func<IMessageBus> bus, IEnumerable<IExceptionClassifier<WolverineBrokerClient>>? classifiers = null)
    {
        _bus = bus;
        _classifiers = [.. classifiers ?? []];
    }

    private readonly IExceptionClassifier<WolverineBrokerClient>[] _classifiers;

    /// <inheritdoc />
    public async ValueTask<FailureOr<PublishReceipt>> PublishAsync(BrokerPublish publish, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            await _bus().SendAsync(publish.Payload, OptionsOf(publish)).AsTask().WaitAsync(ct);
            return new PublishReceipt(ProviderMessageId: null);
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <summary>Returns null, because Wolverine has no general health check of a transport (section 4.9).</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null.</returns>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);

    private static DeliveryOptions OptionsOf(BrokerPublish publish)
    {
        var options = new DeliveryOptions { TenantId = publish.Tenant?.Value };
        foreach (var (name, value) in publish.Headers)
        {
            options.Headers[name] = value;
        }

        return options;
    }

    private Failure ErrorOf(Exception exception, CancellationToken ct) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Failure(FailureTypes.OperationCancelled),
        _ when _classifiers.Classify(exception) is { } type => WolverineError(type, exception),
        IndeterminateRoutesException => WolverineError(FailureTypes.NotFound, exception),
        SendRejectedException or MessageTooLargeException or WolverineSerializationException or JsonException or NotSupportedException =>
            WolverineError(FailureTypes.Rejected, exception),
        _ => WolverineError(FailureTypes.Unavailable, exception),
    };

    private static Failure WolverineError(FailureType type, Exception exception) =>
        new(type, $"Wolverine: {exception.GetType().Name}", exception);
}
