using MsgHatch.Domain.Failures;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The wire form of a <see cref="FailureType"/>: the extension member <c>errorType</c> of the problem details of an HTTP
/// API (D233). The code is the identity of the type (D238).
/// </summary>
public sealed record FailureTypeBody
{
    /// <summary>The code of the type.</summary>
    public required int Code { get; init; }

    /// <summary>The name of the type.</summary>
    public required string Name { get; init; }

    /// <summary>True when a later try of the same operation can succeed.</summary>
    public required bool IsTransient { get; init; }

    /// <summary>Gives the wire form of a type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The type is null.</exception>
    public static FailureTypeBody From(FailureType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return new FailureTypeBody { Code = type.Code, Name = type.Name, IsTransient = type.IsTransient };
    }

    /// <summary>
    /// Gives the type of <see cref="FailureTypes.Find"/> for a known code, so <c>body.ToFailureType() == FailureTypes.NotFound</c> is
    /// true with the local name and flag, and a new type of the body for an unknown code, for example a type of the
    /// consumer (D238).
    /// </summary>
    /// <returns>The type.</returns>
    public FailureType ToFailureType() => FailureTypes.Find(Code) ?? new FailureType(Code, Name, IsTransient);
}
