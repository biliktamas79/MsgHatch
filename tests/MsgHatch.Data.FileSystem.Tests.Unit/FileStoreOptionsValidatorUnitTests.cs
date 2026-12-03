using Microsoft.Extensions.Options;
using MsgHatch.Data.FileSystem.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Data.FileSystem.Tests.Unit;

public sealed class FileStoreOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<FileStoreOptions> _validator =
        OptionsFailures.ValidatorOf<FileStoreOptions>(static builder => builder.UseFileStores());

    private const string _rootPath = nameof(FileStoreOptions.RootPath);

    public static TheoryData<string?, string[]> RootPathRows => new()
    {
        { null, [_rootPath] },
        { "", [_rootPath] },
        { "   ", [_rootPath] },
        { "data", [] },
        { "C:\\Ödön\\üzenetek & <x>", [] },
    };

    [Theory]
    [MemberData(nameof(RootPathRows))]
    public void Validate_RootPath_FailsWhenItIsMissing(string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new FileStoreOptions { RootPath = value! };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
