using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.DependencyInjection;

public sealed class MsgHatchOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<MsgHatchOptions> _validator =
        OptionsFailures.ValidatorOf<MsgHatchOptions>(static _ => { });

    private const string _defaultLanguage = nameof(MsgHatchOptions.DefaultLanguage);

    public static TheoryData<string?, string[]> DefaultLanguageRows => new()
    {
        { (string?)null, [_defaultLanguage] },
        { "", [_defaultLanguage] },
        { "  ", [_defaultLanguage] },
        { "en", [] },
        { "hu-HU", [] },
        { "en-US", [] },
        { "EN", [_defaultLanguage] }, // not the name of its culture
        { "en-us", [_defaultLanguage] }, // not the name of its culture
        { "EN-US", [_defaultLanguage] }, // not the name of its culture
        { "en_us", [_defaultLanguage] }, // the name of the culture of the form of ICU, with an underscore
        { "xx-YY", [_defaultLanguage] }, // not a known culture
        { "Ősz", [_defaultLanguage] }, // accented characters
    };

    [Fact]
    public void Validate_Defaults_Succeeds()
    {
        // Arrange
        var options = new MsgHatchOptions();

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.True(result.Succeeded);
    }

    [Theory]
    [MemberData(nameof(DefaultLanguageRows))]
    public void Validate_DefaultLanguage_FailsForAMissingOrUnknownCulture(string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new MsgHatchOptions { DefaultLanguage = value! };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    public static TheoryData<MsgHatchRoles, string[]> RolesRows => new()
    {
        { MsgHatchRoles.None, [] },
        { MsgHatchRoles.Consumer, [] },
        { MsgHatchRoles.Publisher, [] },
        { MsgHatchRoles.Consumer | MsgHatchRoles.Publisher, [] },
    };

    [Fact]
    public void Roles_Default_IsBothRoles()
    {
        // Act
        var options = new MsgHatchOptions();

        // Assert
        Assert.Equal(MsgHatchRoles.Consumer | MsgHatchRoles.Publisher, options.Roles);
    }

    [Theory]
    [MemberData(nameof(RolesRows))]
    public void Validate_Roles_AcceptsEachRoleAndNoRole(MsgHatchRoles value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new MsgHatchOptions { Roles = value };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
