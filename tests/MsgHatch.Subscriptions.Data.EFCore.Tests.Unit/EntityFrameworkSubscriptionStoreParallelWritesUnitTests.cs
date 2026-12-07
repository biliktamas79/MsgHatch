using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Data.EFCore.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;

namespace MsgHatch.Subscriptions.Data.EFCore.Tests.Unit;

/// <summary>The parallel writes of the EF Core subscription store on the SQLite provider (D385, D523).</summary>
public sealed class EntityFrameworkSubscriptionStoreParallelWritesUnitTests : ParallelSubscriptionWritesTestsBase<EntityFrameworkSubscriptionStore>
{
    public EntityFrameworkSubscriptionStoreParallelWritesUnitTests()
        : this(EntityFrameworkSubscriptionStoreTestData.StoresOnANewFile()(TenantKey.None))
    {
    }

    private EntityFrameworkSubscriptionStoreParallelWritesUnitTests(EntityFrameworkSubscriptionStore store)
        : base(store, EntityFrameworkSubscriptionStoreTestData.Of(store))
    {
    }
}
