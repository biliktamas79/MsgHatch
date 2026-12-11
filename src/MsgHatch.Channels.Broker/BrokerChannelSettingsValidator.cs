using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Channels.Broker;

/// <summary>
/// Checks the settings of a broker route (D77, D385): the settings type, the count of the headers, and each header. A
/// route has at most 10 headers. A header name is not empty, has at most 256 characters, and does not start with
/// <c>msghatch-</c>, because the broker transport uses these names. A header value is not null, and has at most 1,024
/// characters.
/// </summary>
internal sealed class BrokerChannelSettingsValidator : IChannelSettingsValidator
{
    private const string _libraryPrefix = "msghatch-";
    private const int _maxHeaders = 10;
    private const int _maxNameLength = 256;
    private const int _maxValueLength = 1_024;

    /// <inheritdoc/>
    public ChannelId Channel => BrokerChannel.Id;

    /// <inheritdoc/>
    public Failure? Validate(ChannelSettings settings, ChannelFeatures features) => settings switch
    {
        BrokerChannelSettings { Headers: { } headers } => HeadersError(headers),
        BrokerChannelSettings => null,
        _ => Failed($"The settings of a broker route must be {nameof(BrokerChannelSettings)}. They are {settings.GetType().Name}."),
    };

    private static Failure? HeadersError(IReadOnlyDictionary<string, string> headers)
    {
        if (headers.Count > _maxHeaders)
        {
            return Failed($"A broker route must have at most {_maxHeaders} headers. It has {headers.Count}. Remove {headers.Count - _maxHeaders} of them.");
        }

        foreach (var (name, value) in headers)
        {
            if ((NameError(name) ?? ValueError(name, value)) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private static Failure? NameError(string name) => name switch
    {
        _ when string.IsNullOrWhiteSpace(name) => Failed("A header name of a broker route must not be empty or white space."),
        { Length: > _maxNameLength } => Failed(
            $"A header name of a broker route must have at most {_maxNameLength} characters. A name has {name.Length} characters."),
        _ when name.StartsWith(_libraryPrefix, StringComparison.OrdinalIgnoreCase) => Failed(
            $"A header name of a broker route must not start with {_libraryPrefix}, because the broker transport uses these names. The header {name} starts with it."),
        _ => null,
    };

    private static Failure? ValueError(string name, string? value) => value switch
    {
        null => Failed($"The header {name} of a broker route must have a value. Its value is null."),
        { Length: > _maxValueLength } => Failed(
            $"The value of the header {name} of a broker route must have at most {_maxValueLength} characters. It has {value.Length} characters."),
        _ => null,
    };

    private static Failure Failed(string description) => new(FailureTypes.ValidationFailed, description);
}
