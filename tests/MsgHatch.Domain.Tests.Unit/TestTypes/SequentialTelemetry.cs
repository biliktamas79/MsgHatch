using System.Collections.Concurrent;
using System.Diagnostics;

namespace MsgHatch.Domain.Tests.Unit.TestTypes;

/// <summary>
/// The test classes whose tests listen to the spans of MsgHatch. An <see cref="ActivityListener"/> is global, and a
/// span changes the trace context of the messages, so these classes run one after another, and never in parallel.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SequentialTelemetry
{
    public const string Name = "Telemetry";

    public static readonly ActivitySource TestSource = new("MsgHatch.Domain.Tests.Unit.Telemetry");

    public static ActivityListener ListenTo(
        string[] sourceNames, ConcurrentQueue<Activity> stopped, SampleActivity<ActivityContext>? sample = null)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => sourceNames.Contains(source.Name),
            Sample = sample ?? (static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded),
            ActivityStopped = stopped.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    /// <summary>
    /// The decision of the default sampler of the OpenTelemetry SDK: a span with a parent that is not sampled is not
    /// recorded, and each other span is recorded.
    /// </summary>
    public static ActivitySamplingResult SampleAsTheParent(ref ActivityCreationOptions<ActivityContext> options) =>
        options.Parent != default && !options.Parent.TraceFlags.HasFlag(ActivityTraceFlags.Recorded)
            ? ActivitySamplingResult.PropagationData
            : ActivitySamplingResult.AllDataAndRecorded;
}
