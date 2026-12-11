using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Channels.SignalR;

/// <summary>
/// The transport of the SignalR channel (D129). It sends the payload of each <see cref="ISignalREnvelope"/>, with the
/// message type name as the method name, to the SignalR user, company group, or tenant group of the target
/// (<see cref="SignalRUsers"/>, <see cref="SignalRGroups"/>), or to the group of a redirect (section 4.8). SignalR has no delivery guarantee, so a
/// receipt means that SignalR accepted the message, and it has no provider id.
/// </summary>
/// <typeparam name="THub">The hub of the host.</typeparam>
public sealed class SignalRTransport<THub> : ITransport
    where THub : Hub
{
    private readonly IHubContext<THub> _hub;

    /// <summary>Creates the transport. Only the setup method of the package calls it.</summary>
    /// <param name="hub">The hub context.</param>
    /// <param name="classifiers">
    /// The exception classifiers of the host (D141). The transport asks them before its built-in mapping. Null means none.
    /// </param>
    internal SignalRTransport(IHubContext<THub> hub, IEnumerable<IExceptionClassifier<SignalRTransport<THub>>>? classifiers = null)
    {
        _hub = hub;
        _classifiers = [.. classifiers ?? []];
    }

    private readonly IExceptionClassifier<SignalRTransport<THub>>[] _classifiers;

    /// <inheritdoc />
    public ChannelId Channel => SignalRChannel.Id;

    /// <inheritdoc />
    public async ValueTask<FailureOr<PublishReceipt>> SendAsync(OutgoingMessage message, string? redirectTo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Content is not ISignalREnvelope envelope)
        {
            return new Failure(
                FailureTypes.ValidationFailed,
                $"The content of a SignalR message must be an {nameof(ISignalREnvelope)}. It is {message.Content?.GetType().Name ?? "null"}.");
        }

        var clients = redirectTo is null
            ? ClientsOf(message.Tenant, message.Target)
            : FailureOr<IClientProxy>.ForValue(_hub.Clients.Group(redirectTo));
        if (clients.IsFailure)
        {
            return clients.Failure;
        }

        try
        {
            await clients.Value.SendAsync(message.Type.Name, envelope.Payload, ct);
            return new PublishReceipt(ProviderMessageId: null);
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <summary>Returns null, because SignalR has nothing to check (section 4.9).</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null.</returns>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);

    private FailureOr<IClientProxy> ClientsOf(TenantId? tenant, DeliveryTarget target) => target.Kind switch
    {
        DeliveryTargetKind.User => UserId.Create(target.Id)
            .ThenIfSuccess(user => FailureOr<IClientProxy>.ForValue(_hub.Clients.User(SignalRUsers.ForUser(tenant, user)))),
        DeliveryTargetKind.Company => CompanyId.Create(target.Id)
            .ThenIfSuccess(company => FailureOr<IClientProxy>.ForValue(_hub.Clients.Group(SignalRGroups.ForCompany(tenant, company)))),
        DeliveryTargetKind.Tenant => target.Id.Length == 0
            ? FailureOr<IClientProxy>.ForValue(_hub.Clients.Group(SignalRGroups.ForTenant(tenant)))
            : new Failure(FailureTypes.ValidationFailed, $"A tenant target must have an empty id. It has the id {target.Id}."),
        _ => new Failure(FailureTypes.ValidationFailed, $"The target kind of a SignalR message must be User, Company, or Tenant. It is {target.Kind}."),
    };

    private Failure ErrorOf(Exception exception, CancellationToken ct) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Failure(FailureTypes.OperationCancelled),
        _ when _classifiers.Classify(exception) is { } type => SignalRError(type, exception),
        JsonException or NotSupportedException => SignalRError(FailureTypes.Rejected, exception),
        _ => SignalRError(FailureTypes.Unavailable, exception),
    };

    private static Failure SignalRError(FailureType type, Exception exception) =>
        new(type, $"SignalR: {exception.GetType().Name}", exception);
}
