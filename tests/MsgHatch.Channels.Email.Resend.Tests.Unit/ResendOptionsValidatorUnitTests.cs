using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Resend.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using DomainOptionsFailures = MsgHatch.Tests.Unit.TestTypes.OptionsFailures;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Resend.Tests.Unit;

public sealed class ResendOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<ResendOptions> _validator =
        DomainOptionsFailures.ValidatorOf<ResendOptions>(static builder => builder.UseResend());

    private const string _apiKey = nameof(ResendOptions.ApiKey);
    private const string _senderEmail = nameof(ResendOptions.SenderEmail);
    private const string _senderName = nameof(ResendOptions.SenderName);
    private const string _timeout = nameof(ResendOptions.Timeout);

    public static TheoryData<string?, string[]> ApiKeyRows => new()
    {
        { null, [_apiKey] },
        { "", [_apiKey] },
        { "   ", [_apiKey] },
        { "re_123", [] },
    };

    public static TheoryData<string?, string[]> SenderEmailRows => new()
    {
        { null, [_senderEmail] },
        { "", [_senderEmail] },
        { "   ", [_senderEmail] },
        { "noreply.example.com", [_senderEmail] },
        { "noreply@example.com", [] },
        { "Example <noreply@example.com>", [] },
    };

    public static TheoryData<int, string[]> SenderNameRows => new()
    {
        { 99, [] },
        { 100, [] },
        { 101, [_senderName] },
    };

    public static TheoryData<string, string[]> SenderNameTextRows => new()
    {
        { "Example Shop", [] },
        { "Példa Kft.", [] },
        { "Smith, John", [] },
        { "Example\r\nBcc: other@example.com", [_senderName] },
        { "Example\tShop", [_senderName] },
        { "Example\u007F", [_senderName] },
        { "Example\u0085", [_senderName] },
    };

    public static TheoryData<string, string[]> TimeoutRows => new()
    {
        { "00:00:00.999", [_timeout] },
        { "00:00:01", [] },
        { "00:05:00", [] },
        { "00:05:00.001", [_timeout] },
    };

    [Theory]
    [MemberData(nameof(ApiKeyRows))]
    public void Validate_ApiKey_FailsWhenItIsMissing(string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(apiKey: value!);

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(SenderEmailRows))]
    public void Validate_SenderEmail_FailsWhenItIsMissingOrHasNoAt(string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(senderEmail: value!);

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(SenderNameRows))]
    public void Validate_SenderNameLength_FailsAbove100(int length, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(senderName: new string('n', length));

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(SenderNameTextRows))]
    public void Validate_SenderNameWithAControlCharacter_Fails_D385(string value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(senderName: value); // G-5: a control character can start another header

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(TimeoutRows))]
    public void Validate_Timeout_FailsOutsideOneSecondToFiveMinutes(string value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions();
        options.Timeout = TimeSpan.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    private static ResendOptions AnOptions(string apiKey = "re_123", string senderEmail = "noreply@example.com", string? senderName = null) =>
        new() { ApiKey = apiKey, SenderEmail = senderEmail, SenderName = senderName };
}
