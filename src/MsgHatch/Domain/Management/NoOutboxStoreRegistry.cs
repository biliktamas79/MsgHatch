using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The in-process registry queries and commands of a host with no outbox store, for example an admin host with no role
/// (D230, D385): each call gives <see cref="FailureTypes.NotFound"/>, and the error names the setup method of the API client.
/// </summary>
internal sealed class NoOutboxStoreRegistry : IRegistryQueries, IRegistryCommands
{
    private static readonly Failure _notFound = new(
        FailureTypes.NotFound, "No setup method selects an IOutboxStore, so the host has no in-process registry management. A host with no outbox store must call UseRegistryApiClient to manage the registry of another host.");

    public static NoOutboxStoreRegistry Instance { get; } = new();

    public ValueTask<FailureOr<IReadOnlyList<RegistryChannel>>> GetChannelsAsync(CancellationToken ct) => NotFound<IReadOnlyList<RegistryChannel>>();

    public ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelHistoryAsync(ChannelId channel, CancellationToken ct) =>
        NotFound<IReadOnlyList<ChannelState>>();

    public ValueTask<FailureOr<IReadOnlyList<RegistryMessageType>>> GetMessageTypesAsync(CancellationToken ct) => NotFound<IReadOnlyList<RegistryMessageType>>();

    public ValueTask<FailureOr<ChannelCheck>> CheckChannelAsync(ChannelId channel, CancellationToken ct) => NotFound<ChannelCheck>();

    public ValueTask<FailureOr<ChannelEntry>> SaveChannelAsync(ChannelEntry entry, CancellationToken ct) => NotFound<ChannelEntry>();

    public ValueTask<FailureOr<MessageTypeEntry>> SaveMessageTypeAsync(MessageTypeEntry entry, CancellationToken ct) => NotFound<MessageTypeEntry>();

    public ValueTask<Failure?> ResetChannelAsync(ChannelId channel, CancellationToken ct) => ValueTask.FromResult<Failure?>(_notFound);

    public ValueTask<Failure?> ResetMessageTypeAsync(MessageType type, CancellationToken ct) => ValueTask.FromResult<Failure?>(_notFound);

    private static ValueTask<FailureOr<T>> NotFound<T>() => ValueTask.FromResult(FailureOr<T>.ForFailure(_notFound));
}
