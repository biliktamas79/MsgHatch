using Microsoft.Extensions.Options;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Tests.Unit;

/// <summary>The limit of the bytes of one static file of the template administration (D617).</summary>
public sealed class TemplateFileOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<TemplateFileOptions> _validator =
        MsgHatch.Tests.Unit.TestTypes.OptionsFailures.ValidatorOf<TemplateFileOptions>(static builder => builder.UseFileTemplates("Templates"));

    private const string _maxFileBytes = nameof(TemplateFileOptions.MaxFileBytes);

    public static TheoryData<int, string[]> MaxFileBytesRows => new()
    {
        { -1, [_maxFileBytes] },
        { 0, [_maxFileBytes] },
        { 1, [] },
        { 2, [] },
        { 1_073_741_823, [] },
        { 1_073_741_824, [] },
        { 1_073_741_825, [_maxFileBytes] },
    };

    [Fact]
    public void MaxFileBytes_NewOptions_Is10MiB()
    {
        // Act
        var options = new TemplateFileOptions();

        // Assert
        Assert.Equal(10_485_760, options.MaxFileBytes);
    }

    [Theory]
    [MemberData(nameof(MaxFileBytesRows))]
    public void Validate_MaxFileBytes_FailsOutsideOneToOneGiB(int value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new TemplateFileOptions { MaxFileBytes = value };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
