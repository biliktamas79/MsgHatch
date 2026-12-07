using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Data.EFCore.DependencyInjection;
using MsgHatch.Data.EFCore.MySql.DependencyInjection;
using MsgHatch.Data.EFCore.MySql.Tests.Unit.TestTypes;
using MsgHatch.Data.EFCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using MySqlConnector;

namespace MsgHatch.Data.EFCore.MySql.Tests.Unit.DependencyInjection;

/// <summary>
/// The server version of the store contexts and of the migration context comes from <see cref="EntityFrameworkMySqlStoreOptions"/>
/// (D509, D525): from the configuration under the root of <c>AddMsgHatch</c>, or from code. No test opens a connection.
/// </summary>
public sealed partial class EntityFrameworkMySqlStoreExtensionsUnitTests
{
    private const string _serverVersionKey = "MsgHatch:EntityFrameworkMySql:ServerVersion";

    public static TheoryData<string, string> ServerVersionRows => new()
    {
        { "12.3.0-mariadb", "12.3.0-mariadb" },
        { "8.0.36-mysql", "8.0.36-mysql" },
        { "8.4", "8.4-mysql" },
    };

    [Fact]
    public async Task UseEntityFrameworkMySqlStores_NoServerVersionInTheConfiguration_GivesTheStoreContextsMySql840_D525()
    {
        // Arrange
        var services = EntityFrameworkTestHost.CreateServices();
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseEntityFrameworkMySqlStores(_connectionString);
        await using var provider = services.Build();
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);

        // Act
        var serverVersion = MySqlLogFragment.ServerVersionOf(context.GetService<IDbContextOptions>());

        // Assert
        Assert.Equal("8.4.0-mysql", serverVersion);
    }

    [Theory]
    [MemberData(nameof(ServerVersionRows))]
    public async Task UseEntityFrameworkMySqlStores_ServerVersionOfTheConfiguration_IsTheServerVersionOfTheStoreContexts_D509(string configured, string expected)
    {
        // Arrange
        var services = EntityFrameworkTestHost.CreateServices(configuration: new Dictionary<string, string?> { [_serverVersionKey] = configured });
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseEntityFrameworkMySqlStores(_connectionString);
        await using var provider = services.Build();
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);

        // Act
        var serverVersion = MySqlLogFragment.ServerVersionOf(context.GetService<IDbContextOptions>());

        // Assert
        Assert.Equal(expected, serverVersion);
    }

    [Fact]
    public async Task UseEntityFrameworkMySqlStores_ConfigSectionPath_BindsTheServerVersionUnderTheRoot_D509()
    {
        // Arrange
        var services = EntityFrameworkTestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:EntityFrameworkMySql:ServerVersion"] = "12.3.0-mariadb",
            [_serverVersionKey] = "8.0.36-mysql",
        });
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer, configSectionPath: "Messaging").UseEntityFrameworkMySqlStores(_connectionString);
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<EntityFrameworkMySqlStoreOptions>>().Value;

        // Assert
        Assert.Equal("12.3.0-mariadb", options.ServerVersion);
    }

    [Fact]
    public async Task UseEntityFrameworkMySqlStores_ServerVersionInCode_IsTheServerVersionOfTheStoreContexts_D509()
    {
        // Arrange
        var services = EntityFrameworkTestHost.CreateServices(configuration: new Dictionary<string, string?> { [_serverVersionKey] = "8.0.36-mysql" });
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseEntityFrameworkMySqlStores(_connectionString);
        services.Configure<EntityFrameworkMySqlStoreOptions>(static o => o.ServerVersion = "12.3.0-mariadb");
        await using var provider = services.Build();
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);

        // Act
        var serverVersion = MySqlLogFragment.ServerVersionOf(context.GetService<IDbContextOptions>());

        // Assert
        Assert.Equal("12.3.0-mariadb", serverVersion);
    }

    [Fact]
    public async Task UseEntityFrameworkMySqlStoresOfTheHost_ServerVersionOfTheConfiguration_IsTheServerVersionOfTheStoreContexts_D509()
    {
        // Arrange
        var services = EntityFrameworkTestHost.CreateServices(configuration: new Dictionary<string, string?> { [_serverVersionKey] = "12.3.0-mariadb" });
        services.AddDbContext<TestHostContext>(static o => o.UseMySql(_connectionString, ServerVersion.Parse("12.3.0-mariadb")));
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseEntityFrameworkMySqlStores<TestHostContext>(_connectionString);
        await using var provider = services.Build();
        await using var context = await provider.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(Ct);

        // Act
        var serverVersion = MySqlLogFragment.ServerVersionOf(context.GetService<IDbContextOptions>());

        // Assert
        Assert.Equal("12.3.0-mariadb", serverVersion);
    }

    [Fact]
    public async Task MigrateMsgHatchAsync_ServerVersionOfTheConfiguration_IsTheServerVersionOfTheMigrationContext_D509()
    {
        // Arrange
        var services = EntityFrameworkTestHost.CreateServices(configuration: new Dictionary<string, string?> { [_serverVersionKey] = "12.3.0-mariadb" });
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseEntityFrameworkMySqlStores(_connectionString);
        await using var provider = services.Build();
        var noServer = TestMySqlExceptions.AMySqlException(MySqlErrorCode.UnableToConnectToHost);
        string? serverVersion = null;

        // Act
        var exception = await Record.ExceptionAsync(() => provider.MigrateMsgHatchAsync(
            o =>
            {
                serverVersion = MySqlLogFragment.ServerVersionOf(o.Options);
                o.AddInterceptors(new FailingConnectionInterceptor(noServer));
            },
            Ct).AsTask());

        // Assert
        Assert.Equal(("12.3.0-mariadb", (Exception)noServer), (serverVersion, exception?.GetBaseException()));
    }

    [Fact]
    public async Task UseEntityFrameworkMySqlStores_ServerVersionThatTheProviderCannotRead_FailsTheStartupValidation_D525()
    {
        // Arrange
        var services = EntityFrameworkTestHost.CreateServices(configuration: new Dictionary<string, string?>(EntityFrameworkTestHost.NoSchemaCheck)
        {
            [_serverVersionKey] = "abc", // not a version
        });
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseEntityFrameworkMySqlStores(_connectionString);
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(() => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        var failure = Assert.IsType<OptionsValidationException>(exception);
        Assert.Equal(typeof(EntityFrameworkMySqlStoreOptions), failure.OptionsType);
        Assert.StartsWith("ServerVersion: ServerVersion must be a version and a server type", Assert.Single(failure.Failures), StringComparison.Ordinal);
    }
}
