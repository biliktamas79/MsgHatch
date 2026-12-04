using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Caching;

/// <summary>The rules of <see cref="TenantCacheOptions"/> (D412), through the validator that <c>UseStoredTenants</c> registers.</summary>
public sealed class TenantCacheOptionsValidatorUnitTests
{
    [Theory]
    [InlineData("00:00:00.999", false)]
    [InlineData("00:00:01", true)]
    [InlineData("01:00:00", true)]
    [InlineData("01:00:01", false)]
    public void Validate_Expiration_FailsOutsideOneSecondToOneHour(string expiration, bool valid)
    {
        // Arrange
        var options = new TenantCacheOptions { Expiration = TimeSpan.Parse(expiration, System.Globalization.CultureInfo.InvariantCulture) };

        // Act
        var result = ValidatorOf().Validate(name: null, options);

        // Assert
        Assert.Equal((expiration, valid ? "" : nameof(TenantCacheOptions.Expiration)), (expiration, string.Join(' ', OptionsFailures.FailedProperties(result))));
    }

    [Theory]
    [InlineData("msghatch:tenants", true)]
    [InlineData("app_1:tenants-a", true)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData("app tenants", false)]
    [InlineData("app:tenänts", false)]
    public void Validate_KeyPrefix_AllowsOnlyLettersDigitsAndColonUnderscoreHyphen(string keyPrefix, bool valid)
    {
        // Arrange
        var options = new TenantCacheOptions { KeyPrefix = keyPrefix };

        // Act
        var result = ValidatorOf().Validate(name: null, options);

        // Assert
        Assert.Equal((keyPrefix, valid ? "" : nameof(TenantCacheOptions.KeyPrefix)), (keyPrefix, string.Join(' ', OptionsFailures.FailedProperties(result))));
    }

    private static Microsoft.Extensions.Options.IValidateOptions<TenantCacheOptions> ValidatorOf() =>
        OptionsFailures.ValidatorOf<TenantCacheOptions>(static builder => builder.UseStoredTenants());
}
