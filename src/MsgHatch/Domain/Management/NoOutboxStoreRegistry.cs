using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The in-process registry queries and commands of a host with no outbox store, for example an admin host with no role
/// (D230, D385): each call gives <see cref="Errors.NotFound"/>, and the error names the setup method of the API client.
/// </summary>
internal sealed class NoOutboxStoreRegistry : IRegistryQueries, IRegistryCommands
{
    private static readonly Error _notFound = new(
        Errors.NotFound, "No setup method selects an IOutboxStore, so the host has no in-process registry management. A host with no outbox store must call UseRegistryApiClient to manage the registry of another host.");

    public static NoOutboxStoreRegistry Instance { get; } = new();

    public ValueTask<ErrorOr<IReadOnlyList<RegistryChannel>>> GetChannelsAsync(CancellationToken ct) => NotFound<IReadOnlyList<RegistryChannel>>();

    public ValueTask<ErrorOr<IReadOnlyList<ChannelState>>> GetChannelHistoryAsync(ChannelId channel, CancellationToken ct) =>
        NotFound<IReadOnlyList<ChannelState>>();

    public ValueTask<ErrorOr<IReadOnlyList<RegistryMessageType>>> GetMessageTypesAsync(CancellationToken ct) => NotFound<IReadOnlyList<RegistryMessageType>>();

    public ValueTask<ErrorOr<ChannelCheck>> CheckChannelAsync(ChannelId channel, CancellationToken ct) => NotFound<ChannelCheck>();

    public ValueTask<ErrorOr<ChannelEntry>> SaveChannelAsync(ChannelEntry entry, CancellationToken ct) => NotFound<ChannelEntry>();

    public ValueTask<ErrorOr<MessageTypeEntry>> SaveMessageTypeAsync(MessageTypeEntry entry, CancellationToken ct) => NotFound<MessageTypeEntry>();

    public ValueTask<Error?> ResetChannelAsync(ChannelId channel, CancellationToken ct) => ValueTask.FromResult<Error?>(_notFound);

    public ValueTask<Error?> ResetMessageTypeAsync(MessageType type, CancellationToken ct) => ValueTask.FromResult<Error?>(_notFound);

    private static ValueTask<ErrorOr<T>> NotFound<T>() => ValueTask.FromResult(ErrorOr<T>.ForError(_notFound));
}
