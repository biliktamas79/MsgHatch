using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Tests.Unit.Routing;

public sealed class InMemoryRegistrySettingsStoreUnitTests()
    : RegistrySettingsStoreTestsBase<InMemoryRegistrySettingsStore>(
        new InMemoryRegistrySettingsStore(),
        static _ => new InMemoryRegistrySettingsStoreTestData());
