using System.Net;
using MsgHatch.Channels.Email.Tests.Unit.Contracts;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Resend.Tests.Unit.TestTypes;

/// <summary>The driver of the Resend client tests: <see cref="FakeResendApi"/> as the provider.</summary>
public sealed class ResendTestDriver : IEmailClientTestDriver
{
    public FakeResendApi Api { get; } = new();

    public void Accepts(string providerMessageId) =>
        Api.RespondsWith(HttpStatusCode.OK, $$"""{"id":"{{providerMessageId}}"}""");

    public void Fails(FailureType type) =>
        Api.RespondsWith((HttpStatusCode)StatusOf(type), FakeResendApi.ErrorBody(StatusOf(type), NameOf(type), "The request failed."));

    public void WaitsUntilCancelled() => Api.WaitsUntilCancelled();

    public void CanSend() => Api.RespondsWith(HttpStatusCode.OK, """{"object":"list","data":[]}""");

    public void CannotSend() =>
        Api.RespondsWith(HttpStatusCode.ServiceUnavailable, FakeResendApi.ErrorBody(503, "service_unavailable", "API is temporarily unavailable"));

    private static int StatusOf(FailureType type) =>
        type == FailureTypes.Rejected ? 422
        : type == FailureTypes.Unavailable ? 503
        : throw new ArgumentOutOfRangeException(nameof(type), type.Name, "The driver has no Resend response for this error type.");

    private static string NameOf(FailureType type) => type == FailureTypes.Rejected ? "missing_required_field" : "service_unavailable";
}
