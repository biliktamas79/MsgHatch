using System.Diagnostics;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;

namespace MsgHatch.Domain.Telemetry;

/// <summary>
/// The <c>process {MessageType}</c> span (D131, D132): of <c>ProcessAsync</c>, a child of <see cref="Activity.Current"/>,
/// and of the inbox processor, a span with the trace of <see cref="InboxTraceMode"/> (D452): in the link mode, a span in
/// a new trace with a link to the trace context of the received message, and in the parent mode, on the first try, a
/// child of that context. With no span, the outgoing messages of <c>ProcessAsync</c> get the trace context of
/// <see cref="Activity.Current"/>, and the outgoing messages of the inbox processor get the stored trace context of the
/// received message (D455).
/// </summary>
internal readonly struct ProcessSpan : IDisposable
{
    private readonly Activity? _activity;

    private ProcessSpan(Activity? activity, string? callerTraceParent)
    {
        _activity = activity;
        CallerTraceParent = callerTraceParent;
        TraceParent = TraceParents.Of(activity) ?? callerTraceParent;
    }

    public string? CallerTraceParent { get; }

    public string? TraceParent { get; }

    public static ProcessSpan Start(MessageType type, MessageContext context)
    {
        var callerTraceParent = TraceParents.Current();
        var activity = TelemetryNames.Source.HasListeners()
            ? TelemetryNames.Source.StartActivity($"process {type.Name}", ActivityKind.Consumer)
            : null;
        if (activity is { IsAllDataRequested: true })
        {
            SetStartAttributes(activity, type, context);
        }

        return new ProcessSpan(activity, callerTraceParent);
    }

    public static ProcessSpan StartForReceived(ReceivedMessage received, InboxTraceMode mode)
    {
        var activity = IsAChildOfTheStoredContext(received, mode)
            ? TraceParents.StartAsAChild("process", received.Type.Name, ActivityKind.Consumer, received.TraceParent)
            : TraceParents.StartInANewTrace("process", received.Type.Name, ActivityKind.Consumer, received.TraceParent);
        if (activity is { IsAllDataRequested: true })
        {
            SetStartAttributes(activity, received.Type, new MessageContext(received.Delivery.Id, received.Tenant, received.Flags));
        }

        return new ProcessSpan(activity, received.TraceParent);
    }

    public void Finish(FailureOr<NotificationResult> result)
    {
        if (_activity is not { IsAllDataRequested: true })
        {
            return;
        }

        if (result.IsFailure)
        {
            _activity.SetStatus(ActivityStatusCode.Error);
            _activity.SetTag(TelemetryNames.ErrorType, result.Failure.Type.Name);
            return;
        }

        _activity.SetTag(TelemetryNames.Routes, result.Value.Stored + result.Value.Failed + result.Value.Skipped);
        _activity.SetTag(TelemetryNames.Stored, result.Value.Stored);
        _activity.SetTag(TelemetryNames.Failed, result.Value.Failed);
        _activity.SetTag(TelemetryNames.Skipped, result.Value.Skipped);
    }

    public void Dispose() => _activity?.Dispose();

    /// <summary>The first try of a message in the parent mode (D452). A retry starts a new trace, so the hours of the retries do not stretch the trace of the request.</summary>
    private static bool IsAChildOfTheStoredContext(ReceivedMessage received, InboxTraceMode mode) =>
        mode == InboxTraceMode.Parent && received.Delivery.TryCount == 0;

    private static void SetStartAttributes(Activity activity, MessageType type, MessageContext context)
    {
        activity.SetTag(TelemetryNames.MessagingSystem, TelemetryNames.System);
        activity.SetTag(TelemetryNames.MessagingOperationType, TelemetryNames.ProcessOperation);
        activity.SetTag(TelemetryNames.MessagingOperationName, TelemetryNames.ProcessOperation);
        activity.SetTag(TelemetryNames.MessagingDestinationName, type.Name);
        activity.SetTag(TelemetryNames.MessagingMessageId, context.MessageId.ToString());
        activity.SetTag(TelemetryNames.MessageType, type.Name);
        activity.SetTag(TelemetryNames.Test, context.Flags.HasFlag(MessageFlags.Test));
        if (context.Tenant is { } tenant)
        {
            activity.SetTag(TelemetryNames.Tenant, tenant.Value);
        }
    }
}
