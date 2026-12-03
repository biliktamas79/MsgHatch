using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;

namespace MsgHatch.Subscriptions.Tests.Unit.TestTypes;

/// <summary>Shared by the options tests: reads the failed property names, never the failure text.</summary>
public static class OptionsFailures
{
    public static string[] FailedProperties(ValidateOptionsResult result) =>
        [.. (result.Failures ?? []).Select(static failure => failure[..failure.IndexOf(':', StringComparison.Ordinal)])];

    /// <summary>
    /// The validator that the setup registers for the options, found by the name of its type, so a test reaches an
    /// internal validator through the public setup with no <c>InternalsVisibleTo</c> (D380).
    /// </summary>
    public static IValidateOptions<TOptions> ValidatorOf<TOptions>(Action<MsgHatchBuilder> setup)
        where TOptions : class
    {
        var services = new ServiceCollection();
        setup(services.AddMsgHatch());
        using var provider = services.BuildServiceProvider();
        var name = $"{typeof(TOptions).Name}Validator";
        return provider.GetServices<IValidateOptions<TOptions>>().Single(validator => validator.GetType().Name == name);
    }
}
