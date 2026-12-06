using Microsoft.Extensions.Options;
using MsgHatch.Templates;
using MsgHatch.Templates.Placeholders;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Tests.Unit;

/// <summary>The limit of the entries of each parse cache (D500).</summary>
public sealed class TemplateCacheOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<TemplateCacheOptions> _validator =
        MsgHatch.Domain.Tests.Unit.TestTypes.OptionsFailures.ValidatorOf<TemplateCacheOptions>(
            static builder => builder.AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>));

    private const string _maxEntries = nameof(TemplateCacheOptions.MaxEntries);

    public static TheoryData<int, string[]> MaxEntriesRows => new()
    {
        { -1, [_maxEntries] },
        { 0, [_maxEntries] },
        { 1, [] },
        { 2, [] },
        { 999_999, [] },
        { 1_000_000, [] },
        { 1_000_001, [_maxEntries] },
    };

    [Fact]
    public void MaxEntries_NewOptions_Is1024()
    {
        // Act
        var options = new TemplateCacheOptions();

        // Assert
        Assert.Equal(1_024, options.MaxEntries);
    }

    [Theory]
    [MemberData(nameof(MaxEntriesRows))]
    public void Validate_MaxEntries_FailsOutsideOneToOneMillion(int value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TemplateCacheOptions { MaxEntries = value };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
