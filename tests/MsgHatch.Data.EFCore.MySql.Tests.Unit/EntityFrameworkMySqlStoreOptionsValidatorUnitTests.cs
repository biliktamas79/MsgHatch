using Microsoft.Extensions.Options;
using MsgHatch.Data.EFCore.MySql.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Data.EFCore.MySql.Tests.Unit;

/// <summary>The options tests of <see cref="EntityFrameworkMySqlStoreOptions"/> (D509, D525). They need no database.</summary>
public sealed class EntityFrameworkMySqlStoreOptionsValidatorUnitTests
{
    private const string _serverVersion = nameof(EntityFrameworkMySqlStoreOptions.ServerVersion);

    private static readonly IValidateOptions<EntityFrameworkMySqlStoreOptions> _validator =
        OptionsFailures.ValidatorOf<EntityFrameworkMySqlStoreOptions>(static builder => builder.UseEntityFrameworkMySqlStores("Server=127.0.0.1;Port=1;Database=setup"));

    public static TheoryData<string?, string[]> ServerVersionRows => new()
    {
        { null, [_serverVersion] },
        { "", [_serverVersion] },
        { "   ", [_serverVersion] },
        { "abc", [_serverVersion] },
        { "8", [_serverVersion] },
        { "mariadb", [_serverVersion] },
        { "8.4", [] },
        { "8.4.0-mysql", [] },
        { "12.3.0-mariadb", [] },
        { "12.3.0-MariaDB", [] },
    };

    [Fact]
    public void Validate_DefaultOptions_HasTheServerVersion840MySql_D525()
    {
        // Arrange
        var options = new EntityFrameworkMySqlStoreOptions();

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(("8.4.0-mysql", []), (options.ServerVersion, OptionsFailures.FailedProperties(result)));
    }

    [Theory]
    [MemberData(nameof(ServerVersionRows))]
    public void Validate_ServerVersion_FailsForAValueThatTheProviderCannotRead_D525(string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new EntityFrameworkMySqlStoreOptions { ServerVersion = value! };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
