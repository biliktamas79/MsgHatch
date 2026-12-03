using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Tests.Unit.TestTypes;

/// <summary>The parts that a public setup method registers, so a test reaches an internal type with no <c>InternalsVisibleTo</c> (D380).</summary>
public static class SetupParts
{
    /// <summary>The one channel settings validator of a setup that registers one channel type.</summary>
    public static IChannelSettingsValidator SettingsValidatorOf(Action<MsgHatchBuilder> setup)
    {
        var services = new ServiceCollection();
        setup(services.AddMsgHatch());
        using var provider = services.BuildServiceProvider();
        return provider.GetServices<IChannelSettingsValidator>().Single();
    }
}
