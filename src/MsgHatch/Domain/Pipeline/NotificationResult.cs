namespace MsgHatch.Domain.Pipeline;

/// <summary>
/// The result of the processing of one event. An event with a transient error of a route, or with an outer error of a
/// composer, gives that error and no result, after the store of the messages of its other routes (D505).
/// </summary>
/// <param name="Stored">
/// The number of composed outgoing messages that the pipeline gave to the outbox in this try. It also counts a message that
/// the outbox kept from an earlier try of the same event (D513).
/// </param>
/// <param name="Failed">The number of failed routes.</param>
/// <param name="Failures">The failure of each failed route, in the order of the routes. It is empty when no route failed.</param>
/// <param name="Skipped">The number of routes on a disabled channel (D118). They give no message and no error.</param>
[Equatable]
public sealed partial record NotificationResult(int Stored, int Failed, [property: SequenceEquality] IReadOnlyList<Failures.Failure> Failures, int Skipped = 0);
