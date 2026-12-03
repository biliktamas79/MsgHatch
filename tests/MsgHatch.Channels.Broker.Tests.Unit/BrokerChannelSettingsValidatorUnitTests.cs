using MsgHatch.Channels.Broker.DependencyInjection;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Channels.Broker.Tests.Unit;

/// <summary>The settings validator of the broker channel (section 4.4): the header names that the library reserves, and the limits of the headers (D385).</summary>
public sealed class BrokerChannelSettingsValidatorUnitTests
{
    private const ChannelFeatures _brokerFeatures = ChannelFeatures.RawData | ChannelFeatures.GroupDelivery;

    public static TheoryData<string, ChannelSettings, int?> SettingsRows => new()
    {
        { "defaults", new BrokerChannelSettings(), null },
        { "the header x-source", Settings("x-source"), null },
        { "a header name with accented characters", Settings("x-forrás"), null },
        { "an empty header name", Settings(""), 400 },
        { "a header name of only whitespace", Settings(" "), 400 },
        { "the header msghatch-x", Settings("msghatch-x"), 400 },
        { "the header MsgHatch-X", Settings("MsgHatch-X"), 400 },
        { "the settings of another channel", new OtherTestChannelSettings(), 400 },
        { "10 headers", HeadersOf(10), null },
        { "11 headers", HeadersOf(11), 400 },
        { "a header name of 256 characters", Settings(new string('n', 256)), null },
        { "a header name of 257 characters", Settings(new string('n', 257)), 400 },
        { "a header value of 1,024 characters", Settings("x-long", new string('v', 1_024)), null },
        { "a header value of 1,025 characters", Settings("x-long", new string('v', 1_025)), 400 },
        { "a null header value", Settings("x-null", null!), 400 },
    };

    [Fact]
    public void Channel_Validator_IsForTheBrokerChannel()
    {
        // Arrange
        var validator = SetupParts.SettingsValidatorOf(static builder => builder.UseBrokerClient(static _ => Substitute.For<IBrokerClient>()));

        // Act
        var channel = validator.Channel;

        // Assert
        Assert.Equal(BrokerChannel.Id, channel);
    }

    [Theory]
    [MemberData(nameof(SettingsRows))]
    public void Validate_Settings_GivesTheErrorCodeOfTheRule(string row, ChannelSettings settings, int? expectedCode)
    {
        // Arrange
        var validator = SetupParts.SettingsValidatorOf(static builder => builder.UseBrokerClient(static _ => Substitute.For<IBrokerClient>()));

        // Act
        var error = validator.Validate(settings, _brokerFeatures);

        // Assert
        Assert.Equal((row, expectedCode), (row, error?.Type.Code));
    }

    private static BrokerChannelSettings Settings(string headerName, string value = "value") =>
        new(new Dictionary<string, string> { ["x-other"] = "1", [headerName] = value });

    private static BrokerChannelSettings HeadersOf(int count) =>
        new(Enumerable.Range(1, count).ToDictionary(static index => $"x-header-{index}", static index => $"{index}"));
}
