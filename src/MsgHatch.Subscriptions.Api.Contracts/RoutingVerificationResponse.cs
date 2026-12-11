using System.Text.Json;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Resolution;
using MsgHatch.Subscriptions.Verification;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>The body of the response of <c>POST {prefix}/verification</c>: the report of a routing verification (section 4.18).</summary>
[Equatable]
public sealed partial record RoutingVerificationResponse
{
    /// <summary>The rows.</summary>
    [SequenceEquality]
    public required IReadOnlyList<RoutingCheckResponse> Checks { get; init; }

    /// <summary>The number of passed rows.</summary>
    public required int Passed { get; init; }

    /// <summary>The number of failed rows. A test job can fail when it is greater than 0.</summary>
    public required int Failed { get; init; }

    /// <summary>The number of skipped rows.</summary>
    public required int Skipped { get; init; }

    /// <summary>Gives the body of a report (D228).</summary>
    /// <param name="report">The report.</param>
    /// <param name="registry">The content type registry, which gives the JSON of the trace type.</param>
    /// <returns>The body.</returns>
    public static RoutingVerificationResponse From(RoutingVerificationReport report, IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(registry);
        return new RoutingVerificationResponse
        {
            Checks = [.. report.Checks.Select(check => RoutingCheckResponse.From(check, registry))],
            Passed = report.Passed,
            Failed = report.Failed,
            Skipped = report.Skipped,
        };
    }

    /// <summary>
    /// Gives the report of the body, with its rows. The counts come from the rows. A value that is not valid gives
    /// <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <param name="registry">The content type registry, which gives the trace type <c>Trace:Subscription</c>.</param>
    /// <returns>The report, or an error.</returns>
    public FailureOr<RoutingVerificationReport> ToReport(IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var checks = new RoutingCheck[(Checks ?? []).Count];
        for (var index = 0; index < checks.Length; index++)
        {
            var check = Checks![index].ToCheck(registry);
            if (check.IsFailure)
            {
                return check.Failure;
            }

            checks[index] = check.Value;
        }

        return new RoutingVerificationReport(checks);
    }
}

/// <summary>One row of a routing verification report, with the owner fields of <see cref="SubscriptionResponse"/>.</summary>
public sealed record RoutingCheckResponse
{
    /// <summary>The message type.</summary>
    public required string MessageType { get; init; }

    /// <summary>The test case, or null for a skipped row.</summary>
    public required string? TestCase { get; init; }

    /// <summary>The level of the owner, or null for no owner.</summary>
    public required SubscriptionLevel? Level { get; init; }

    /// <summary>The company of a company owner, else null.</summary>
    public required string? CompanyId { get; init; }

    /// <summary>The user of a user owner, else null.</summary>
    public required string? UserId { get; init; }

    /// <summary>The kind of the target of the route, or null when the row has no route.</summary>
    public required DeliveryTargetKind? TargetKind { get; init; }

    /// <summary>The id of the target of the route, or null when the row has no route.</summary>
    public required string? TargetId { get; init; }

    /// <summary>The channel, or null.</summary>
    public required string? Channel { get; init; }

    /// <summary>The language, or null for a skipped row.</summary>
    public required string? Language { get; init; }

    /// <summary>The outcome.</summary>
    public required RoutingCheckOutcome Outcome { get; init; }

    /// <summary>The error code of a failed row, else null.</summary>
    public required int? ErrorCode { get; init; }

    /// <summary>The error name of a failed row, else null.</summary>
    public required string? ErrorName { get; init; }

    /// <summary>The resolution trace as the JSON of the trace type <c>Trace:Subscription</c>, or null.</summary>
    public required JsonElement? Trace { get; init; }

    private const string _traceContentType = "Trace:Subscription";

    /// <summary>Gives the body of one row (D228).</summary>
    /// <param name="check">The row.</param>
    /// <param name="registry">The content type registry, which gives the JSON of the trace type.</param>
    /// <returns>The body.</returns>
    public static RoutingCheckResponse From(RoutingCheck check, IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(registry);
        return new RoutingCheckResponse
        {
            MessageType = check.Type.Name,
            TestCase = check.TestCase,
            Level = check.Owner?.Level,
            CompanyId = check.Owner?.Company?.Value,
            UserId = check.Owner?.User?.Value,
            TargetKind = check.Target?.Kind,
            TargetId = check.Target?.Id,
            Channel = check.Channel?.Name,
            Language = check.Language,
            Outcome = check.Outcome,
            ErrorCode = check.ErrorCode,
            ErrorName = check.ErrorName,
            Trace = check.Trace is null ? null : SettingsJson.Write(registry, check.Trace),
        };
    }

    /// <summary>
    /// Gives the row of the body. The trace needs the trace type <c>Trace:Subscription</c> of <c>UseSubscriptions</c> in the
    /// registry of the host, and a host with no such entry gets the row with no trace. A value that is not valid gives
    /// <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <param name="registry">The content type registry, which gives the trace type.</param>
    /// <returns>The row, or an error.</returns>
    public FailureOr<RoutingCheck> ToCheck(IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var type = WireValues.MessageTypeOf(MessageType);
        var owner = OwnerOf();
        var target = TargetOf();
        var channel = WireValues.OptionalChannelOf(Channel);
        var trace = TraceOf(registry);
        var error = type.Failure ?? owner.Failure ?? target.Failure ?? channel.Failure ?? trace.Failure;
        return error is not null
            ? error
            : new RoutingCheck(type.Value, TestCase, owner.Value, target.Value, channel.Value, Language, Outcome, ErrorCode, ErrorName, trace.Value);
    }

    private FailureOr<SubscriptionOwner?> OwnerOf()
    {
        if (Level is not { } level)
        {
            return CompanyId is null && UserId is null ? (SubscriptionOwner?)null : WireValues.Invalid("A row with a companyId or a userId must have the field level of the owner. The field level is null.");
        }

        var owner = WireValues.OwnerOf(level, CompanyId, UserId);
        return owner.IsFailure ? owner.Failure : owner.Value;
    }

    private FailureOr<DeliveryTarget?> TargetOf() =>
        (TargetKind, TargetId) switch
        {
            (null, null) => (DeliveryTarget?)null,
            ({ } kind, { Length: > 0 } id) => new DeliveryTarget(kind, id),
            ({ } kind, null or "") when kind is not (DeliveryTargetKind.User or DeliveryTargetKind.Company) => new DeliveryTarget(kind, ""),
            _ => WireValues.Invalid(
                $"A row must have a targetKind and a targetId, or neither. A target that is not a User or a Company target can have no targetId. It has the targetKind {TargetKind?.ToString() ?? "null"} and {(string.IsNullOrEmpty(TargetId) ? "no" : "a")} targetId."),
        };

    private FailureOr<ResolutionTrace?> TraceOf(IContentTypeRegistry registry)
    {
        if (Trace is not { } json
            || registry.Entries.Where(static entry => entry.ContentType == _traceContentType).MaxBy(static entry => entry.Version) is not { } newest)
        {
            return (ResolutionTrace?)null;
        }

        try
        {
            return json.Deserialize(newest.ContentJsonTypeInfo) is ResolutionTrace trace ? trace : WireValues.Invalid($"The field trace must hold a resolution trace of {_traceContentType}. It holds the JSON null.");
        }
        catch (JsonException exception)
        {
            return WireValues.Invalid(exception.Message);
        }
    }
}
