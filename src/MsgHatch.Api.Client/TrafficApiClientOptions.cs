using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Api.Client;

/// <summary>The settings of the client of the traffic hub (D347).</summary>
public sealed class TrafficApiClientOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:TrafficApiClient</c>, by default
    /// <c>MsgHatch:TrafficApiClient</c>.
    /// </summary>
    public const string SectionKey = "TrafficApiClient";

    /// <summary>
    /// The absolute URI of the host of the hub, for example <c>https://api.example.com/</c>. It has no default. It uses
    /// <c>https</c>, or <c>http</c> only for a loopback address, for example <c>http://localhost:5080/</c>, so a bearer token
    /// never goes as clear text over a network (D385).
    /// </summary>
    [Required]
    public Uri? BaseAddress { get; set; }

    /// <summary>
    /// The path of <c>MapMsgHatchTraffic</c> on the host, under <see cref="BaseAddress"/>. The default is <c>/hubs/traffic</c>,
    /// the default of the method.
    /// </summary>
    [Required]
    public string HubPath { get; set; } = "/hubs/traffic";

    /// <summary>
    /// Gives the access token of each connection, which the client sends in the header <c>Authorization</c>, or null for no
    /// token. Only code sets it, because the configuration holds no function.
    /// </summary>
    public Func<Task<string?>>? AccessTokenProvider { get; set; }

    /// <summary>Checks that <see cref="BaseAddress"/> is an absolute URI with <c>https</c>, or with <c>http</c> for a loopback address.</summary>
    /// <param name="validationContext">The validation context.</param>
    /// <returns>The failures.</returns>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (BaseAddress is { IsAbsoluteUri: false })
        {
            yield return new ValidationResult("BaseAddress must be an absolute URI, for example https://api.example.com/.", [nameof(BaseAddress)]);
        }
        else if (BaseAddress is { } address && address.Scheme != Uri.UriSchemeHttps && !(address.Scheme == Uri.UriSchemeHttp && address.IsLoopback))
        {
            yield return new ValidationResult(
                $"BaseAddress must use https. Http is only allowed for a loopback address, for example http://localhost:5080/, so that a bearer token never goes as clear text over a network (D385). The scheme is {address.Scheme}.",
                [nameof(BaseAddress)]);
        }
    }
}
