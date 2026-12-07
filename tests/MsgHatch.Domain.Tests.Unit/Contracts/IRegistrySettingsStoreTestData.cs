namespace MsgHatch.Domain.Tests.Unit.Contracts;

/// <summary>
/// What the registry settings store interface cannot do: reset the storage. Test data that owns its storage implements
/// <see cref="IAsyncDisposable"/>, and the contract class disposes it at the end of a test in place of the last reset.
/// </summary>
public interface IRegistrySettingsStoreTestData
{
    ValueTask ResetAsync(CancellationToken ct);
}
