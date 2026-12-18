using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Data.FileSystem.Tests.Unit.TestTypes;

/// <summary>
/// The test data of the file subscription store: a new temporary root folder, which a reset empties and a dispose deletes.
/// </summary>
public sealed class FileSystemSubscriptionStoreTestData(string rootPath) : ISubscriptionStoreTestData, IAsyncDisposable
{
    /// <summary>A new root folder in the temporary folder <c>msghatch-tests</c>, which exists, because the store never creates its root folder.</summary>
    public static string NewRootPath() => Directory.CreateDirectory(MissingRootPath()).FullName;

    /// <summary>A new path of a root folder that does not exist, for example a volume that is not mounted.</summary>
    public static string MissingRootPath() => Path.Combine(Path.GetTempPath(), "msghatch-tests", Guid.NewGuid().ToString("N"));

    /// <summary>Gives the store of each tenant key on one root folder.</summary>
    public static Func<TenantKey, FileSystemSubscriptionStore> StoresOn(string rootPath) =>
        key => new FileSystemSubscriptionStore(rootPath, key, ScenarioContentTypes.SettingsJson);

    public ValueTask ResetAsync(CancellationToken ct)
    {
        Delete();
        Directory.CreateDirectory(rootPath);
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Delete();
        return ValueTask.CompletedTask;
    }

    private void Delete()
    {
        if (Directory.Exists(rootPath))
        {
            Directory.Delete(rootPath, recursive: true);
        }
    }
}
