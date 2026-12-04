using Microsoft.Extensions.Options;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Persistence;

/// <summary>The rules of the configured tenants (D392): valid tenant ids, each id one time, and an empty list.</summary>
public sealed class ConfiguredTenantOptionsValidatorUnitTests
{
    private const string _ids = nameof(ConfiguredTenantOptions.Ids);

    private static readonly IValidateOptions<ConfiguredTenantOptions> _validator =
        OptionsFailures.ValidatorOf<ConfiguredTenantOptions>(static builder => builder.UseConfiguredTenants());

    public static TheoryData<string, string?[], string[]> IdsRows => new()
    {
        { "empty list", [], [] },
        { "one id", ["north"], [] },
        { "two ids", ["north", "south"], [] },
        { "accented id", ["Zürich"], [] },
        { "ids that differ only in case", ["north", "North"], [] },
        { "id of 256 characters", [new string('a', 256)], [] },
        { "id of 257 characters", [new string('a', 257)], [_ids] },
        { "empty id", [""], [_ids] },
        { "null id", [null], [_ids] },
        { "id with a control character", ["no\u0001rth"], [_ids] },
        { "duplicate id", ["north", "south", "north"], [_ids] },
        { "empty id and a duplicate id", ["", "north", "north"], [_ids, _ids] },
    };

    [Theory]
    [MemberData(nameof(IdsRows))]
    public void Validate_Ids_FailsForAnIdThatIsNotValidOrNotUnique(string row, string?[] ids, string[] expectedFailedProperties)
    {
        // Arrange
        var options = OptionsWith(ids);

        // Act
        var result = _validator.Validate(name: null, options);

        // Assert
        Assert.Equal((row, string.Join(' ', expectedFailedProperties)), (row, string.Join(' ', OptionsFailures.FailedProperties(result))));
    }

    private static ConfiguredTenantOptions OptionsWith(string?[] ids)
    {
        var options = new ConfiguredTenantOptions();
        foreach (var id in ids)
        {
            options.Ids.Add(id!);
        }

        return options;
    }
}
