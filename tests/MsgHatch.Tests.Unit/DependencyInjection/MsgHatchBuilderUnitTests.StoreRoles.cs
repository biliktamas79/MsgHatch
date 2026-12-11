using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.DependencyInjection;

/// <summary>The roles of the dispatch stores in the setup (D551): the type test of the store of a factory, and one instance for each role.</summary>
public sealed partial class MsgHatchBuilderUnitTests
{
    public static TheoryData<string, Type[], string> MissingOutboxRoleRows => new()
    {
        { "only the dispatch role", [typeof(IOutboxDispatchStore)], "IOutboxHousekeepingStore, IChannelStateStore, and IStoreHealthCheck" },
        { "no channel state and no health role", [typeof(IOutboxDispatchStore), typeof(IOutboxHousekeepingStore)], "IChannelStateStore and IStoreHealthCheck" },
    };

    [Fact]
    public async Task UseOutboxDispatchStore_FactoryStoreWithNoChannelStateRole_ThrowsAtTheFirstResolveAndNamesTheMissingRoles()
    {
        // Arrange
        var store = AnOutboxStoreWithNoChannelStateRole();
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseOutboxDispatchStore(_ => store);
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(() => provider.GetRequiredService<IOutboxDispatchStore>());

        // Assert
        AssertNamesTheMissingRoles(exception, "IChannelStateStore");
    }

    [Theory]
    [MemberData(nameof(MissingOutboxRoleRows))]
    public async Task UseOutboxDispatchStore_FactoryStoreWithMissingRoles_NamesEachMissingRole(string row, Type[] roles, string missing)
    {
        // Arrange
        var store = (IOutboxDispatchStore)Substitute.For(roles, []);
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseOutboxDispatchStore(_ => store);
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(() => provider.GetRequiredService<IChannelStateStore>());

        // Assert
        Assert.Equal((row, $"It does not implement {missing}."), (row, MissingRolesSentenceOf(exception)));
    }

    [Fact]
    public async Task UseInboxDispatchStore_FactoryStoreWithNoHealthRole_ThrowsAtTheFirstResolveAndNamesTheMissingRoles()
    {
        // Arrange
        var store = Substitute.For<IInboxDispatchStore, IInboxHousekeepingStore>(); // no IStoreHealthCheck
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInboxDispatchStore(_ => store);
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(() => provider.GetRequiredService<IInboxDispatchStore>());

        // Assert
        AssertNamesTheMissingRoles(exception, "IStoreHealthCheck");
    }

    [Fact]
    public async Task UseStorageForEachTenant_FactoryStoreWithNoChannelStateRole_ThrowsAtTheFirstResolveAndNamesTheMissingRoles()
    {
        // Arrange
        var store = AnOutboxStoreWithNoChannelStateRole();
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseStorageForEachTenant(
            static _ => ATenantSourceOfT1(),
            static (_, key) => new InMemoryInboxStore().For(key),
            static (_, _) => new InMemoryInboxStore(),
            static (_, key) => new InMemoryOutboxStore().For(key),
            (_, _) => store);
        await using var provider = services.Build();
        var composite = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        var exception = await Record.ExceptionAsync(async () => await composite.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct));

        // Assert
        AssertNamesTheMissingRoles(exception, "IChannelStateStore");
    }

    [Theory]
    [InlineData(typeof(IOutboxHousekeepingStore))]
    [InlineData(typeof(IChannelStateStore))]
    public async Task UseOutboxDispatchStore_EachRoleInterface_ResolvesTheSameWrappedInstance(Type role)
    {
        // Arrange
        var inner = Substitute.For<IEachOutboxRole>();
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseOutboxDispatchStore(_ => inner);
        await using var provider = services.Build();
        var dispatch = provider.GetRequiredService<IOutboxDispatchStore>();

        // Act
        var resolved = provider.GetRequiredService(role);

        // Assert
        Assert.Equal((true, false), (ReferenceEquals(dispatch, resolved), ReferenceEquals(inner, resolved)));
    }

    [Theory]
    [InlineData(typeof(IInboxHousekeepingStore))]
    public async Task UseInboxDispatchStore_EachRoleInterface_ResolvesTheSameWrappedInstance(Type role)
    {
        // Arrange
        var inner = Substitute.For<IEachInboxRole>();
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInboxDispatchStore(_ => inner);
        await using var provider = services.Build();
        var dispatch = provider.GetRequiredService<IInboxDispatchStore>();

        // Act
        var resolved = provider.GetRequiredService(role);

        // Assert
        Assert.Equal((true, false), (ReferenceEquals(dispatch, resolved), ReferenceEquals(inner, resolved)));
    }

    [Fact]
    public async Task ResolveAll_IStoreHealthCheck_GivesNoService()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores();
        await using var provider = services.Build();

        // Act
        var checks = provider.GetServices<IStoreHealthCheck>();

        // Assert
        Assert.Empty(checks);
    }

    private static IOutboxDispatchStore AnOutboxStoreWithNoChannelStateRole() =>
        Substitute.For<IOutboxDispatchStore, IOutboxHousekeepingStore, IStoreHealthCheck>();

    private static void AssertNamesTheMissingRoles(Exception? exception, string missing) =>
        Assert.Equal($"It does not implement {missing}.", MissingRolesSentenceOf(exception));

    /// <summary>The last sentence of the setup failure of D551, which names the missing roles.</summary>
    private static string MissingRolesSentenceOf(Exception? exception)
    {
        var message = Assert.IsType<InvalidOperationException>(exception).Message;
        return message[message.LastIndexOf("It does not implement ", StringComparison.Ordinal)..];
    }
}
