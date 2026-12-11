using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Pipeline;

/// <summary>
/// The steps 1 to 6 of the processing of one event (section 4.8): accept into the inbox, or route, check, compose,
/// build the outgoing messages, and store them. Each step resolves its tenant services with the tenant key of the
/// event (D126). After a store, it notifies the dispatch signal, and a notify error only logs a warning (D102). Before the
/// first keyed resolve, it checks the tenant of an event against the tenant source of the host (D479, D492).
/// </summary>
internal sealed class NotificationPipeline(
    IServiceProvider services, IMessageRegistry registry, IOptionsMonitor<RetryOptions> retryOptions, TimeProvider time,
    MsgHatchMetrics metrics, IDispatchSignal signal, IOptions<TelemetryOptions> telemetry, IOptionsMonitor<InboxOptions> inboxOptions)
{
    private const int _oneProcessingInMemory = 1;

    private readonly InboxTraceMode _inboxTrace = telemetry.Value.InboxTrace;

    /// <summary>The outcome of a checked route until the composer of its channel writes the outgoing message or the error.</summary>
    private static readonly Failure _waitsForItsComposer = new(FailureTypes.Uninitialized, "The route passed the check, and waits for the composer of its channel.");

    private ILogger? _logger;

    /// <summary>The logger, which the pipeline resolves at its first record, so a scope with no record makes no lookup.</summary>
    private ILogger Logger => _logger ??= Loggers.For<NotificationPipeline>(services);

    public async ValueTask<FailureOr<Guid>> AcceptAsync<TEvent>(TEvent domainEvent, MessageContext context, CancellationToken ct)
    {
        var found = FindRegistration<TEvent>(context);
        if (found.IsFailure)
        {
            return found.Failure;
        }

        if (await CheckTenantAsync(found.Value.Type, context, ct) is { } unknownTenant)
        {
            return unknownTenant;
        }

        var inbox = services.GetKeyedService<IInboxStore>(TenantKeyBoxes.Of(TenantKey.For(context.Tenant)));
        if (inbox is null)
        {
            return new Failure(FailureTypes.NotFound, "No setup method selects an IInboxStore. Call UseInMemoryStores, UseSqliteStores, or another store setup method.");
        }

        metrics.RecordReceived(found.Value.Type, context.Flags);
        var received = found.Value.Receive(
            domainEvent, context, time.GetUtcNowDateTime(), retryOptions.Get(OptionNames.Inbox).MaxTryCount, TraceParents.Current());
        var error = await inbox.AddAsync(received, ct);
        if (error is not null)
        {
            return error;
        }

        await NotifyAsync(DispatchTopic.Inbox, received, ct);
        return context.MessageId;
    }

    public async ValueTask<FailureOr<NotificationResult>> ProcessAsync<TEvent>(
        TEvent domainEvent, MessageContext context, CancellationToken ct)
    {
        var found = FindRegistration<TEvent>(context);
        if (found.IsFailure)
        {
            return found.Failure;
        }

        if (await CheckTenantAsync(found.Value.Type, context, ct) is { } unknownTenant)
        {
            return unknownTenant;
        }

        var registration = found.Value;
        var started = time.GetTimestamp();
        using var span = ProcessSpan.Start(registration.Type, context);
        metrics.RecordReceived(registration.Type, context.Flags);
        var nowUtc = time.GetUtcNowDateTime();
        var received = registration.Receive(domainEvent, context, nowUtc, _oneProcessingInMemory, span.CallerTraceParent);
        return await MeasureAsync(registration, received, nowUtc, started, span, ct);
    }

    /// <summary>
    /// Runs the steps 2 to 6 for a received message that the inbox processor claimed (section 4.8), in a
    /// <c>process</c> span with the trace of <see cref="TelemetryOptions.InboxTrace"/>: in the link mode, a span of a new
    /// trace with a link to the trace context of the message (D132), and in the parent mode, on the first try, a child of
    /// that context (D452).
    /// </summary>
    public async ValueTask<FailureOr<NotificationResult>> ProcessReceivedAsync<TEvent>(
        MessageRegistration<TEvent> registration, ReceivedMessage<TEvent> received, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        using var span = ProcessSpan.StartForReceived(received, _inboxTrace);
        return await MeasureAsync(registration, received, time.GetUtcNowDateTime(), started, span, ct);
    }

    private async ValueTask<FailureOr<NotificationResult>> MeasureAsync<TEvent>(
        MessageRegistration<TEvent> registration, ReceivedMessage<TEvent> received, DateTime nowUtc, long started, ProcessSpan span,
        CancellationToken ct)
    {
        FailureOr<NotificationResult> result = default;
        try
        {
            result = await ProcessInSpanAsync(registration, received, nowUtc, span.TraceParent, ct);
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            result = new Failure(FailureTypes.OperationCancelled);
            throw;
        }
        catch (Exception)
        {
            result = new Failure(FailureTypes.Exception);
            throw;
        }
        finally
        {
            span.Finish(result);
            metrics.RecordProcessed(registration.Type, received.Flags, result.Failure, time.GetElapsedTime(started));
        }
    }

    /// <summary>
    /// Runs the steps 2 to 6 with the registry settings (D118): a disabled message type stores nothing and calls no
    /// router, and a route on a disabled channel is skipped. A preview ignores the settings (D169).
    /// </summary>
    private async ValueTask<FailureOr<NotificationResult>> ProcessInSpanAsync<TEvent>(
        MessageRegistration<TEvent> registration, ReceivedMessage<TEvent> received, DateTime nowUtc, string? outgoingTraceParent,
        CancellationToken ct)
    {
        await WaitForTheFirstRegistryReadAsync(ct);
        var descriptor = registry.FindMessageType(registration.Type);
        if (descriptor is { Enabled: false })
        {
            Logger.MessageTypeDisabled(
                received.Delivery.Id, registration.Type.Name, received.Tenant?.Value, received.Flags);
            return new NotificationResult(0, 0, []);
        }

        var composed = await RouteAndComposeAsync(
            registration, received, nowUtc, givenRoutes: null, outgoingTraceParent, skipDisabledChannels: true, descriptor, ct);
        if (composed.IsFailure)
        {
            return composed.Failure;
        }

        RecordFailedRoutes(received, composed.Value.Routes, composed.Value.Outcomes);
        var stored = await StoreAsync(registration, received, composed.Value.Key, composed.Value.Outcomes, composed.Value.Skipped, ct);
        return stored.IsFailure ? stored
            : composed.Value.OuterError is { } outerError ? outerError
            : FirstTransientError(composed.Value.Outcomes) is { } transient ? transient
            : stored;
    }

    /// <summary>Waits for the first read of the stored registry, so that its settings apply after a restart too (D168).</summary>
    private ValueTask WaitForTheFirstRegistryReadAsync(CancellationToken ct) =>
        registry is StoredRegistry { FirstRead.IsCompleted: false } stored ? new ValueTask(stored.FirstRead.WaitAsync(ct)) : ValueTask.CompletedTask;

    /// <summary>The routes that are not on a disabled channel. With no skipped route, it gives the same list and allocates nothing.</summary>
    private IReadOnlyList<MessageRoute> EnabledRoutes(MessageTypeDescriptor? type, ReceivedMessage received, IReadOnlyList<MessageRoute> routes)
    {
        List<MessageRoute>? enabled = null;
        for (var position = 0; position < routes.Count; position++)
        {
            var route = routes[position];
            if (IsOnADisabledChannel(type, route))
            {
                enabled ??= [.. routes.Take(position)];
                var target = TargetLogIds.Of(route.Target);
                Logger.RouteSkipped(
                    received.Delivery.Id, received.Type.Name, received.Tenant?.Value, received.Flags, target.UserId, target.CompanyId,
                    route.Channel.Name);
            }
            else
            {
                enabled?.Add(route);
            }
        }

        return enabled ?? routes;
    }

    private bool IsOnADisabledChannel(MessageTypeDescriptor? type, MessageRoute route) =>
        registry.FindChannel(route.Channel) is { Enabled: false } || type?.DisabledChannels?.Contains(route.Channel) == true;

    private void RecordFailedRoutes(ReceivedMessage received, IReadOnlyList<MessageRoute> routes, FailureOr<OutgoingMessage>[] outcomes)
    {
        for (var position = 0; position < outcomes.Length; position++)
        {
            var outcome = outcomes[position];
            if (outcome.IsFailure && !PassedTheCheck(outcome))
            {
                var (route, error) = (routes[position], outcome.Failure!);
                var target = TargetLogIds.Of(route.Target);
                metrics.RecordRouteFailed(received.Type, route.Channel, error);
                Logger.RouteOfAChannelFailed(
                    received.Delivery.Id, received.Type.Name, received.Tenant?.Value, received.Flags, target.UserId, target.CompanyId,
                    route.Channel.Name, error.Type.Code, error.Type.Name, error.Message);
            }
        }
    }

    /// <summary>
    /// The first transient error of a route, for example <see cref="FailureTypes.Unavailable"/> of a template store. It fails the
    /// event after the store of the routes that succeeded, so the inbox tries the event again, and the next try adds only the
    /// routes that failed before (D505).
    /// </summary>
    private static Failure? FirstTransientError(FailureOr<OutgoingMessage>[] outcomes)
    {
        foreach (var outcome in outcomes)
        {
            if (outcome.IsFailure && outcome.Failure!.Type.IsTransient)
            {
                return outcome.Failure;
            }
        }

        return null;
    }

    private void RecordStored(OutgoingMessage[] messages)
    {
        foreach (var message in messages)
        {
            metrics.RecordStored(message.Type, message.Channel, message.Flags);
        }
    }

    public async ValueTask<FailureOr<IReadOnlyList<RouteResult>>> PreviewAsync<TEvent>(
        TEvent domainEvent, MessageContext context, IReadOnlyList<MessageRoute>? routes, CancellationToken ct)
    {
        var found = FindRegistration<TEvent>(context);
        if (found.IsFailure)
        {
            return found.Failure;
        }

        var nowUtc = time.GetUtcNowDateTime();
        var received = found.Value.Receive(domainEvent, AsTestMessage(context), nowUtc, _oneProcessingInMemory, traceParent: null);
        var composed = await RouteAndComposeAsync(
            found.Value, received, nowUtc, routes, outgoingTraceParent: null, skipDisabledChannels: false, descriptor: null, ct);
        return composed.IsFailure ? composed.Failure
            : composed.Value.OuterError is { } outerError ? outerError
            : FailureOr<IReadOnlyList<RouteResult>>.ForValue(ToRouteResults(composed.Value.Routes, composed.Value.Outcomes));
    }

    /// <summary>
    /// Finds the registration of the event type of an entry point. A context with the message id <see cref="Guid.Empty"/> or the
    /// tenant <c>default(TenantId)</c> gives <see cref="FailureTypes.ValidationFailed"/> first (D385).
    /// </summary>
    private FailureOr<MessageRegistration<TEvent>> FindRegistration<TEvent>(MessageContext context) =>
        context.MessageId == Guid.Empty ? new Failure(FailureTypes.ValidationFailed, "MessageId of the MessageContext must not be Guid.Empty (D385).")
        : context.Tenant is { Value: null }
            ? new Failure(FailureTypes.ValidationFailed, "Tenant of the MessageContext must not be default(TenantId) (D385). Give null for no tenant.")
        : services.GetService<MessageRegistration<TEvent>>() is { } registration
            ? registration
            : new Failure(FailureTypes.NotFound, $"The event type {typeof(TEvent).Name} is not registered. Register it with AddMessage.");

    /// <summary>
    /// Checks the tenant of an event against the tenant source of the host (D479, D492). An event with no tenant and a host
    /// with no <see cref="ITenantSource"/> get no check, so they allocate nothing here.
    /// </summary>
    private ValueTask<Failure?> CheckTenantAsync(MessageType type, MessageContext context, CancellationToken ct) =>
        context.Tenant is { } tenant && services.GetService<ITenantSource>() is { } source
            ? CheckTenantAsync(type, context, tenant, source, ct)
            : ValueTask.FromResult<Failure?>(null);

    /// <summary>
    /// Goes on only with <see cref="UnknownTenantHandling.Store"/>: an unknown tenant then logs the event 1014, and an error of
    /// the source goes on, because the logging wrapper of the source logs it. Each other value refuses an unknown tenant with
    /// <see cref="FailureTypes.NotFound"/>, and ends the call at an error of the source, so the event path fails closed.
    /// </summary>
    private async ValueTask<Failure?> CheckTenantAsync(MessageType type, MessageContext context, TenantId tenant, ITenantSource source, CancellationToken ct)
    {
        var known = await source.ContainsAsync(tenant, ct);
        var stores = inboxOptions.Get(OptionNames.Inbox).UnknownTenant == UnknownTenantHandling.Store;
        if (known.IsFailure || known.Value)
        {
            return known.IsFailure && !stores ? known.Failure : null;
        }

        if (!stores)
        {
            return new Failure(FailureTypes.NotFound, $"The tenant source of the host has no tenant {tenant.Value}.");
        }

        Logger.UnknownTenantStored(context.MessageId, type.Name, tenant.Value, context.Flags);
        return null;
    }

    private async ValueTask<FailureOr<ComposedEvent>> RouteAndComposeAsync<TEvent>(
        MessageRegistration<TEvent> registration, ReceivedMessage<TEvent> received, DateTime nowUtc,
        IReadOnlyList<MessageRoute>? givenRoutes, string? outgoingTraceParent, bool skipDisabledChannels, MessageTypeDescriptor? descriptor,
        CancellationToken ct)
    {
        var key = TenantKey.For(received.Tenant);
        var routes = givenRoutes is null
            ? await RouteAsync(registration, received, key, ct)
            : FailureOr<IReadOnlyList<MessageRoute>>.ForValue(givenRoutes);
        if (routes.IsFailure)
        {
            return routes.Failure;
        }

        var selected = skipDisabledChannels ? EnabledRoutes(descriptor, received, routes.Value) : routes.Value;
        var composed = await ComposeAsync(
            registration, received, selected, key, new OutgoingDefaults(nowUtc, outgoingTraceParent, retryOptions), ct);
        return composed.IsFailure
            ? composed.Failure
            : new ComposedEvent(key, selected, composed.Value.Outcomes, routes.Value.Count - selected.Count, composed.Value.OuterError);
    }

    private static MessageContext AsTestMessage(MessageContext context) => context with { Flags = context.Flags | MessageFlags.Test };

    private static RouteResult[] ToRouteResults(IReadOnlyList<MessageRoute> routes, FailureOr<OutgoingMessage>[] outcomes) =>
        [.. routes.Select((route, position) =>
        {
            var outcome = outcomes[position];
            return new RouteResult(route, outcome.IsSuccess ? outcome.Value : null, outcome.Failure);
        })];

    private ValueTask<FailureOr<IReadOnlyList<MessageRoute>>> RouteAsync<TEvent>(
        MessageRegistration<TEvent> registration, ReceivedMessage<TEvent> received, TenantKey key, CancellationToken ct)
    {
        var router = services.GetKeyedService<IMessageRouter<TEvent>>(TenantKeyBoxes.Of(key));
        return router is null
            ? ValueTask.FromResult<FailureOr<IReadOnlyList<MessageRoute>>>(
                new Failure(FailureTypes.NotFound, $"The message type {registration.Type.Name} has no router. Select one with WithRouter or UseRouter."))
            : router.RouteAsync(received, ct);
    }

    /// <summary>
    /// Composes the routes of each channel. An outer error of the composer of the only channel is the error of the call,
    /// because no other route has a message. With more than one channel, the first outer error does not stop the composers
    /// of the other channels: the call gives their outcomes with that error, and the routes of a channel with an outer error
    /// keep <see cref="_waitsForItsComposer"/> (D513).
    /// </summary>
    private async ValueTask<FailureOr<ComposedRoutes>> ComposeAsync<TEvent>(
        MessageRegistration<TEvent> registration, ReceivedMessage<TEvent> received, IReadOnlyList<MessageRoute> routes,
        TenantKey key, OutgoingDefaults defaults, CancellationToken ct)
    {
        var outcomes = new FailureOr<OutgoingMessage>[routes.Count];
        var channels = Check(registration, routes, outcomes);
        if (channels.HasOneChannelFor(routes.Count) && routes is MessageRoute[] routesOfTheRouter)
        {
            var error = await channels[0].Channel.ComposeAsync(
                services, key, received, routesOfTheRouter, positions: ReadOnlyMemory<int>.Empty, outcomes, defaults, ct);
            return error is null ? new ComposedRoutes(outcomes, OuterError: null) : error;
        }

        if (channels.Count == 0)
        {
            return new ComposedRoutes(outcomes, OuterError: null);
        }

        var (grouped, positions) = GroupByChannel(routes, outcomes, channels);
        var start = 0;
        Failure? firstOuterError = null;
        for (var index = 0; index < channels.Count; index++)
        {
            var (channel, count) = channels[index];
            var error = await channel.ComposeAsync(
                services, key, received, grouped.AsMemory(start, count), positions.AsMemory(start, count), outcomes, defaults, ct);
            if (error is not null && channels.Count == 1)
            {
                return error;
            }

            firstOuterError ??= error;
            start += count;
        }

        return new ComposedRoutes(outcomes, firstOuterError);
    }

    /// <summary>
    /// Checks each route. A failed route gets its error in <paramref name="outcomes"/>, and a checked route gets
    /// <see cref="_waitsForItsComposer"/>. One route needs no set of the targets.
    /// </summary>
    private EventChannels<TEvent> Check<TEvent>(
        MessageRegistration<TEvent> registration, IReadOnlyList<MessageRoute> routes, FailureOr<OutgoingMessage>[] outcomes)
    {
        var channels = new EventChannels<TEvent>();
        var targetsOnChannels = routes.Count > 1 ? new HashSet<(DeliveryTarget, ChannelId)>(routes.Count) : null;
        for (var position = 0; position < routes.Count; position++)
        {
            var channel = CheckRoute(registration, routes[position], targetsOnChannels);
            if (channel.IsFailure)
            {
                outcomes[position] = channel.Failure;
            }
            else
            {
                outcomes[position] = _waitsForItsComposer;
                channels.Add(channel.Value);
            }
        }

        return channels;
    }

    /// <summary>
    /// Gives one array with the checked routes of all channels, in groups by channel and in the order of the router, and
    /// the position of each of these routes in the outcomes.
    /// </summary>
    private static (MessageRoute[] Routes, int[] Positions) GroupByChannel<TEvent>(
        IReadOnlyList<MessageRoute> routes, FailureOr<OutgoingMessage>[] outcomes, EventChannels<TEvent> channels)
    {
        var grouped = new MessageRoute[channels.RouteCount];
        var positions = new int[grouped.Length];
        var next = 0;
        for (var index = 0; index < channels.Count; index++)
        {
            var channel = channels[index].Channel.Channel;
            for (var position = 0; position < routes.Count; position++)
            {
                var route = routes[position];
                if (route.Channel == channel && PassedTheCheck(outcomes[position]))
                {
                    grouped[next] = route;
                    positions[next++] = position;
                }
            }
        }

        return (grouped, positions);
    }

    private static bool PassedTheCheck(FailureOr<OutgoingMessage> outcome) => ReferenceEquals(outcome.Failure, _waitsForItsComposer);

    private FailureOr<IChannelRegistration<TEvent>> CheckRoute<TEvent>(
        MessageRegistration<TEvent> registration, MessageRoute route, HashSet<(DeliveryTarget, ChannelId)>? targetsOnChannels)
    {
        var descriptor = registry.FindChannel(route.Channel);
        var channel = registration.FindChannel(route.Channel);
        if (descriptor is null || channel is null)
        {
            return new Failure(FailureTypes.NotFound, $"The message type {registration.Type.Name} has no registration on the channel {route.Channel.Name}.");
        }

        if (route.Settings?.GetType() != descriptor.SettingsType)
        {
            return new Failure(
                FailureTypes.ValidationFailed,
                $"The settings of a route on the channel {route.Channel.Name} must be of the type {descriptor.SettingsType.Name}. They are {route.Settings?.GetType().Name ?? "null"}.");
        }

        if (CheckTarget(route.Target, route.Channel) is { } targetError)
        {
            return targetError;
        }

        return targetsOnChannels is null || targetsOnChannels.Add((route.Target, route.Channel))
            ? FailureOr<IChannelRegistration<TEvent>>.ForValue(channel)
            : new Failure(
                FailureTypes.Conflict,
                $"A target must have at most one route on each channel. The router gave a second route for a target of the kind {route.Target.Kind} on the channel {route.Channel.Name}.");
    }

    private static Failure? CheckTarget(DeliveryTarget target, ChannelId channel) => target.Kind switch
    {
        DeliveryTargetKind.User or DeliveryTargetKind.Company => target.Id switch
        {
            null => NullTargetId(target.Kind, channel),
            "" => EmptyTargetId(target.Kind, channel),
            _ => null,
        },
        DeliveryTargetKind.Tenant or DeliveryTargetKind.Addresses => target.Id is null ? NullTargetId(target.Kind, channel) : null,
        _ => UnknownTargetKind(target.Kind, channel),
    };

    private static Failure UnknownTargetKind(DeliveryTargetKind kind, ChannelId channel) => new(
        FailureTypes.ValidationFailed,
        $"The kind of a route target must be User, Company, Tenant, or Addresses. The router gave the value {((int)kind).ToString(CultureInfo.InvariantCulture)} on the channel {channel.Name}.");

    private static Failure NullTargetId(DeliveryTargetKind kind, ChannelId channel) => new(
        FailureTypes.ValidationFailed,
        $"The id of a route target must not be null. The router gave a target of the kind {kind} with a null id on the channel {channel.Name}.");

    private static Failure EmptyTargetId(DeliveryTargetKind kind, ChannelId channel) => new(
        FailureTypes.ValidationFailed,
        $"The id of a route target of the kind {kind} must not be empty. The router gave an empty id on the channel {channel.Name}.");

    private async ValueTask<FailureOr<NotificationResult>> StoreAsync<TEvent>(
        MessageRegistration<TEvent> registration, ReceivedMessage received, TenantKey key, FailureOr<OutgoingMessage>[] outcomes, int skipped,
        CancellationToken ct)
    {
        var (messages, errors) = SplitByOutcome(outcomes);
        if (messages.Length > 0)
        {
            var error = await services.GetRequiredKeyedService<IOutboxStore>(TenantKeyBoxes.Of(key)).AddAsync(messages, ct);
            if (error is not null)
            {
                return error;
            }

            RecordStored(messages);
            await NotifyEachChannelOneTimeAsync(registration, received, messages, ct);
        }

        return new NotificationResult(messages.Length, errors.Length, errors, skipped);
    }

    /// <summary>Gives the outgoing messages and the errors of the outcomes, in the order of the routes, each in an array of its exact size.</summary>
    private static (OutgoingMessage[] Messages, Failure[] FailureTypes) SplitByOutcome(FailureOr<OutgoingMessage>[] outcomes)
    {
        var failed = 0;
        foreach (var outcome in outcomes)
        {
            failed += outcome.IsFailure ? 1 : 0;
        }

        OutgoingMessage[] messages = failed == outcomes.Length ? [] : new OutgoingMessage[outcomes.Length - failed];
        Failure[] errors = failed == 0 ? [] : new Failure[failed];
        var (nextMessage, nextError) = (0, 0);
        foreach (var outcome in outcomes)
        {
            if (outcome.IsFailure)
            {
                errors[nextError++] = outcome.Failure!;
            }
            else
            {
                messages[nextMessage++] = outcome.Value;
            }
        }

        return (messages, errors);
    }

    /// <summary>Notifies the topic of each channel with a stored message one time, in the order of the first stored message of the channel.</summary>
    private async ValueTask NotifyEachChannelOneTimeAsync<TEvent>(
        MessageRegistration<TEvent> registration, ReceivedMessage received, OutgoingMessage[] messages, CancellationToken ct)
    {
        var first = messages[0].Channel;
        List<ChannelId>? others = null;
        await NotifyAsync(registration.FindChannel(first)!.Topic, received, ct);
        foreach (var message in messages)
        {
            if (message.Channel == first || others?.Contains(message.Channel) == true)
            {
                continue;
            }

            (others ??= []).Add(message.Channel);
            await NotifyAsync(registration.FindChannel(message.Channel)!.Topic, received, ct);
        }
    }

    /// <summary>
    /// Notifies one topic. The outgoing messages are already stored, so a signal that fails or throws only writes a log record,
    /// and the dispatcher finds the messages with its next poll (D102, A-18).
    /// </summary>
    private async ValueTask NotifyAsync(DispatchTopic topic, ReceivedMessage received, CancellationToken ct)
    {
        Failure? error;
        try
        {
            error = await signal.NotifyAsync(topic, ct);
        }
        catch (Exception exception)
        {
            error = Boundary.FailureOf(exception);
        }

        if (error is not null)
        {
            Logger.NotifyFailed(
                topic.Name, received.Delivery.Id, received.Type.Name, received.Tenant?.Value, received.Flags, error.Type.Code, error.Type.Name,
                error.Message);
        }
    }

    /// <summary>The outcomes of the routes, and the first outer error of a composer of an event with more than one channel (D513).</summary>
    private readonly record struct ComposedRoutes(FailureOr<OutgoingMessage>[] Outcomes, Failure? OuterError);

    private readonly record struct ComposedEvent(
        TenantKey Key, IReadOnlyList<MessageRoute> Routes, FailureOr<OutgoingMessage>[] Outcomes, int Skipped, Failure? OuterError);
}
