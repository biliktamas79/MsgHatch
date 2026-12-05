using Microsoft.Extensions.Options;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.DependencyInjection;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit;

public sealed class MassTransitInboundOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<MassTransitInboundOptions> _validator =
        OptionsFailures.ValidatorOf<MassTransitInboundOptions>(static builder => builder.UseMassTransitInbound());

    public static TheoryData<MassTransitInboundMode, string[]> ModeRows => new()
    {
        { MassTransitInboundMode.Process, [] },
        { MassTransitInboundMode.Accept, [] },
        { (MassTransitInboundMode)2, [nameof(MassTransitInboundOptions.Mode)] },
        { (MassTransitInboundMode)(-1), [nameof(MassTransitInboundOptions.Mode)] },
    };

    [Theory]
    [MemberData(nameof(ModeRows))]
    public void Validate_Mode_FailsForAValueThatTheEnumDoesNotDefine(MassTransitInboundMode mode, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new MassTransitInboundOptions { Mode = mode };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
