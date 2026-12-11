using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Api.Client.DependencyInjection;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Api.Client;

/// <summary>
/// The traffic queries over the traffic hub (D347). <see cref="GetScopesAsync"/> uses a connection for one call. Each
/// watch has its own connection and stream. When the connection ends, the watch gives <see cref="FailureTypes.Unavailable"/> one
/// time, connects again after 1, 2, and 5 seconds and then each 10 seconds, and starts a new watch. It skips each second
/// that it gave before, so the kept seconds of the server fill the gap of the disconnect.
/// </summary>
internal sealed class HubTrafficQueries(TrafficApiClientOptions options, Action<HttpConnectionOptions>? configureConnection, TimeProvider time)
    : ITrafficQueries
{
    private const string _hubExceptionPrefix = "HubException: ";

    private static readonly TimeSpan[] _retryDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

    private static readonly FailureType[] _knownTypes =
    [
        FailureTypes.ValidationFailed, FailureTypes.Rejected, FailureTypes.NotFound, FailureTypes.Conflict, FailureTypes.Expired, FailureTypes.SerializationFailed,
        FailureTypes.TemplateInvalid, FailureTypes.UnsupportedVersion, FailureTypes.RateLimited, FailureTypes.OperationCancelled, FailureTypes.Uninitialized,
        FailureTypes.Exception, FailureTypes.Unavailable,
    ];

    public async ValueTask<FailureOr<IReadOnlyList<TrafficScope>>> GetScopesAsync(CancellationToken ct)
    {
        try
        {
            var connection = Connect();
            await using var connectionDisposal = connection.ConfigureAwait(false);
            await connection.StartAsync(ct).ConfigureAwait(false);
            return ScopesOf(await connection.InvokeAsync<IReadOnlyList<TrafficScopeResponse>?>(TrafficHubNames.GetScopes, ct).ConfigureAwait(false));
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    public async IAsyncEnumerable<FailureOr<TrafficSecond>> WatchAsync(
        string? tenant, string? company, [EnumeratorCancellation] CancellationToken ct)
    {
        if (TrafficRules.CheckScope(tenant, company) is { } invalid)
        {
            yield return invalid;
            yield break;
        }

        DateTime? lastGiven = null;
        var failedConnects = 0;
        var outageGiven = false;
        while (true)
        {
            var connection = Connect();
            await using var connectionDisposal = connection.ConfigureAwait(false);
            var failure = await StartAsync(connection, ct).ConfigureAwait(false);
            if (failure is null)
            {
                var seconds = connection.StreamAsync<TrafficSecondResponse>(TrafficHubNames.Watch, tenant, company, ct).GetAsyncEnumerator(ct);
                await using var secondsDisposal = seconds.ConfigureAwait(false);
                (TrafficSecond? Second, Failure? Failure) next;
                while ((next = await NextAsync(seconds, ct).ConfigureAwait(false)).Second is { } second)
                {
                    (failedConnects, outageGiven) = (0, false);
                    if (lastGiven is null || second.SecondUtc > lastGiven)
                    {
                        lastGiven = second.SecondUtc;
                        yield return second;
                    }
                }

                failure = next.Failure;
            }

            if (ct.IsCancellationRequested)
            {
                yield break;
            }

            if (failure is { Type.IsTransient: false })
            {
                yield return failure;
                yield break;
            }

            if (!outageGiven)
            {
                outageGiven = true;
                yield return failure ?? new Failure(FailureTypes.Unavailable, "The traffic hub ended the watch.");
            }

            if (!await WaitToConnectAgainAsync(failedConnects++, ct).ConfigureAwait(false))
            {
                yield break;
            }
        }
    }

    private HubConnection Connect() =>
        new HubConnectionBuilder()
            .WithUrl(
                new Uri(ApiClientSetup.WithTrailingSlash(options.BaseAddress!), options.HubPath.TrimStart('/')),
                connection =>
                {
                    connection.AccessTokenProvider = options.AccessTokenProvider;
                    configureConnection?.Invoke(connection);
                })
            .AddJsonProtocol(static json => json.PayloadSerializerOptions.TypeInfoResolverChain.Insert(0, TrafficHubJson.Default))
            .Build();

    /// <summary>
    /// Maps the scopes of the hub to the domain type (D550). A null list or a null item is an answer that the contract of the
    /// hub does not allow (H-17 of D385).
    /// </summary>
    private static FailureOr<IReadOnlyList<TrafficScope>> ScopesOf(IReadOnlyList<TrafficScopeResponse>? scopes) =>
        scopes is null
            ? new Failure(FailureTypes.SerializationFailed, "The traffic hub must give a list of scopes with no null item. It gave the JSON null.")
            : ApiResults.All(FailureOr<IReadOnlyList<TrafficScopeResponse>>.ForValue(scopes), static scope => scope.ToScope());

    private static async ValueTask<Failure?> StartAsync(HubConnection connection, CancellationToken ct)
    {
        try
        {
            await connection.StartAsync(ct).ConfigureAwait(false);
            return null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <summary>
    /// Reads the next second and maps it to the domain type (D550), or gives the error that ended the stream or a second that
    /// the contract does not allow, or neither at the end of the stream.
    /// </summary>
    private static async ValueTask<(TrafficSecond? Second, Failure? Failure)> NextAsync(IAsyncEnumerator<TrafficSecondResponse> seconds, CancellationToken ct)
    {
        try
        {
            if (!await seconds.MoveNextAsync().ConfigureAwait(false))
            {
                return (null, null);
            }

            var second = seconds.Current?.ToSecond() ?? new Failure(FailureTypes.SerializationFailed, "The traffic hub must give a second, not the JSON null.");
            return second.IsFailure ? (null, second.Failure) : (second.Value, null);
        }
        catch (Exception exception)
        {
            return (null, ErrorOf(exception, ct));
        }
    }

    private async ValueTask<bool> WaitToConnectAgainAsync(int failedConnects, CancellationToken ct)
    {
        try
        {
            await Task.Delay(_retryDelays[Math.Min(failedConnects, _retryDelays.Length - 1)], time, ct).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>
    /// Gives the error of a failed call (D233): the type of the name in a hub error, <see cref="FailureTypes.Rejected"/> for 401
    /// and 403, <see cref="FailureTypes.OperationCancelled"/> for a cancel, and <see cref="FailureTypes.Unavailable"/> for each other
    /// failure of the connection.
    /// </summary>
    private static Failure ErrorOf(Exception exception, CancellationToken ct) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Failure(FailureTypes.OperationCancelled),
        HubException hub when TypeOfHubError(hub.Message) is { } type => new Failure(type),
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => new Failure(FailureTypes.Rejected, exception.Message),
        _ => new Failure(FailureTypes.Unavailable, exception.Message),
    };

    /// <summary>The hub sends the name of the error type after <c>HubException: </c> of its message.</summary>
    private static FailureType? TypeOfHubError(string message)
    {
        var start = message.LastIndexOf(_hubExceptionPrefix, StringComparison.Ordinal);
        return start < 0 ? null : Array.Find(_knownTypes, type => message.AsSpan(start + _hubExceptionPrefix.Length).SequenceEqual(type.Name));
    }
}
