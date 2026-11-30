using ExampleApp.Channels;
using ExampleApp.Traffic;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The registration of the traffic wrappers (D337).</summary>
public sealed class TrafficSetupUnitTests : IDisposable
{
    private readonly Dictionary<string, string?> _database = TestDatabases.NewSection();

    public void Dispose() => _database.Delete();

    [Fact]
    public void AddTrafficStores_AfterTheSqliteStores_ResolvesTheTrafficWrappers()
    {
        // Arrange
        var services = CreateServices(_database);
        services.AddExampleMsgHatch().UseEmailClient<LogEmailClient>();
        services.AddTrafficStores();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        // Act
        var stores = (provider.GetRequiredService<IInboxDispatchStore>(), provider.GetRequiredService<IOutboxDispatchStore>());

        // Assert
        Assert.Equal((typeof(TrafficInboxDispatchStore), typeof(TrafficOutboxDispatchStore)), (stores.Item1.GetType(), stores.Item2.GetType()));
    }

    [Fact]
    public void AddTrafficStores_NoDispatchStore_ThrowsInvalidOperationException()
    {
        // Arrange
        var services = CreateServices(_database); // no setup method of the stores

        // Act
        var exception = Record.Exception(() => services.AddTrafficStores());

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }
}
