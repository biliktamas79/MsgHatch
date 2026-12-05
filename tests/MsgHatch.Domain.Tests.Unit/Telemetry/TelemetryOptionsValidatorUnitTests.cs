using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Telemetry;

public sealed class TelemetryOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<TelemetryOptions> _validator =
        OptionsFailures.ValidatorOf<TelemetryOptions>(static builder => builder.ConfigureTelemetry(static _ => { }));

    private const string _inboxTrace = nameof(TelemetryOptions.InboxTrace);

    public static TheoryData<InboxTraceMode, string[]> InboxTraceRows => new()
    {
        { InboxTraceMode.Link, [] },
        { InboxTraceMode.Parent, [] },
        { (InboxTraceMode)2, [_inboxTrace] }, // not a defined mode
    };

    [Fact]
    public void Validate_Defaults_SucceedWithTheModeLink()
    {
        // Arrange
        var options = new TelemetryOptions();

        // Act
        var result = _validator.Validate(Options.DefaultName, options);

        // Assert
        Assert.Equal((true, InboxTraceMode.Link), (result.Succeeded, options.InboxTrace));
    }

    [Theory]
    [MemberData(nameof(InboxTraceRows))]
    public void Validate_InboxTrace_FailsForAModeThatIsNotDefined(InboxTraceMode mode, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TelemetryOptions { InboxTrace = mode };

        // Act
        var result = _validator.Validate(Options.DefaultName, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Fact]
    public async Task ConfigureTelemetry_ValueInCodeAndInTheSection_TheValueInCodeWins()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:Telemetry:InboxTrace"] = "Parent" });
        services.AddMsgHatch().ConfigureTelemetry(static o => o.InboxTrace = InboxTraceMode.Link);
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TelemetryOptions>>().Value;

        // Assert
        Assert.Equal(InboxTraceMode.Link, options.InboxTrace);
    }

    [Fact]
    public async Task ConfigureTelemetry_SecondAddMsgHatchCallAfterIt_KeepsTheValueInCode()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:Telemetry:InboxTrace"] = "Link" });
        services.AddMsgHatch().ConfigureTelemetry(static o => o.InboxTrace = InboxTraceMode.Parent);
        services.AddMsgHatch();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TelemetryOptions>>().Value;

        // Assert
        Assert.Equal(InboxTraceMode.Parent, options.InboxTrace);
    }

    [Fact]
    public async Task AddMsgHatch_UndefinedInboxTraceInTheSection_FailsTheStartupValidation()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:Telemetry:InboxTrace"] = "2" }); // not a defined mode
        services.AddMsgHatch(static options => options.Roles = MsgHatchRoles.None);
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var validation = Assert.IsType<OptionsValidationException>(exception);
        Assert.Equal(typeof(TelemetryOptions), validation.OptionsType);
    }

    [Fact]
    public void ConfigureTelemetry_NullAction_ThrowsArgumentNullException()
    {
        // Arrange
        var builder = TestHost.CreateServices().AddMsgHatch();

        // Act
        var exception = Record.Exception(() => builder.ConfigureTelemetry(null!));

        // Assert
        Assert.IsType<ArgumentNullException>(exception);
    }
}
