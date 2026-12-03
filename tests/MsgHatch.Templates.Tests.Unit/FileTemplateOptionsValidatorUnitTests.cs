using Microsoft.Extensions.Options;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Tests.Unit;

public sealed class FileTemplateOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<FileTemplateOptions> _validator =
        MsgHatch.Domain.Tests.Unit.TestTypes.OptionsFailures.ValidatorOf<FileTemplateOptions>(static builder => builder.UseFileTemplates());

    private const string _rootPath = nameof(FileTemplateOptions.RootPath);

    public static TheoryData<string?, string[]> RootPathRows => new()
    {
        { null, [_rootPath] },
        { "", [_rootPath] },
        { "   ", [_rootPath] },
        { "templates", [] },
        { "C:\\Ödön\\sablonok & <x>", [] },
    };

    [Theory]
    [MemberData(nameof(RootPathRows))]
    public void Validate_RootPath_FailsWhenItIsMissing(string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new FileTemplateOptions { RootPath = value! };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
