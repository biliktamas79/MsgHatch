using Microsoft.AspNetCore.Http.Metadata;

namespace MsgHatch;

/// <summary>
/// The limit of a request body of a route group, in bytes (D385, D478). The routing applies it before a route reads the
/// body, and a larger body gives 413. The <c>.AspNetCore</c> package of each management API compiles this file.
/// </summary>
/// <param name="bytes">The limit in bytes.</param>
internal sealed class BodySizeLimit(long bytes) : IRequestSizeLimitMetadata
{
    /// <summary>The limit of the delivery, registry, and tenant groups: 1,000 ids of a bulk action have about 39,000 bytes.</summary>
    public const long Management = 64 * 1024;

    /// <summary>The limit of the 2 subscription groups.</summary>
    public const long Subscriptions = 256 * 1024;

    /// <summary>The limit of the template group: 1,000,000 characters of a template, also when JSON escapes each one with 6 bytes.</summary>
    public const long Templates = 8 * 1024 * 1024;

    public long? MaxRequestBodySize => bytes;
}
