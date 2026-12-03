using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Domain.Tests.Unit.Traffic;

/// <summary>The settings of the traffic monitoring (D343): the range of the kept seconds, and the section of the setup.</summary>
public sealed class TrafficOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<TrafficOptions> _validator =
        OptionsFailures.ValidatorOf<TrafficOptions>(static builder => builder.UseTrafficMonitoring());

    private const string _historySeconds = nameof(TrafficOptions.HistorySeconds);

    public static TheoryData<int, string[]> HistorySecondsRows => new()
    {
        { 0, [_historySeconds] },
        { 59, [_historySeconds] },
        { 60, [] },
        { 600, [] },
        { 3600, [] },
        { 3601, [_historySeconds] },
    };

    [Theory]
    [MemberData(nameof(HistorySecondsRows))]
    public void Validate_HistorySeconds_FailsOutsideTheRange(int value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TrafficOptions { HistorySeconds = value };

        // Act
        var result = _validator.Validate(name: null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Fact]
    public async Task UseTrafficMonitoring_ConfigSectionPath_BindsTheOptionsUnderTheRoot()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:Traffic:HistorySeconds"] = "120",
            ["MsgHatch:Traffic:HistorySeconds"] = "900",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseTrafficMonitoring();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TrafficOptions>>().Value;

        // Assert
        Assert.Equal(120, options.HistorySeconds);
    }

    [Fact]
    public async Task UseTrafficMonitoring_HistorySecondsOutsideTheRange_FailsTheStartupValidation()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["MsgHatch:Traffic:HistorySeconds"] = "59", // below the minimum of 60
        });
        services.AddMsgHatch().UseTrafficMonitoring();
        await using var provider = services.Build();

        // Act
        var error = Record.Exception(() => provider.GetRequiredService<IOptions<TrafficOptions>>().Value);

        // Assert
        Assert.Equal(typeof(TrafficOptions), Assert.IsType<OptionsValidationException>(error).OptionsType);
    }
}
