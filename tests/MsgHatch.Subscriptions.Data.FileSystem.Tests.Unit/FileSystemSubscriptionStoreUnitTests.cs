using System.Text.RegularExpressions;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Data.FileSystem.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Data.FileSystem.Tests.Unit;

public sealed class FileSystemSubscriptionStoreUnitTests(FileSystemAcmeAndGlobexScenario scenario)
    : SubscriptionStoreTestsBase<FileSystemSubscriptionStore>(
        FileSystemSubscriptionStoreTestData.StoresOn(FileSystemSubscriptionStoreTestData.NewRootPath()),
        static store => new FileSystemSubscriptionStoreTestData(store.RootPath),
        scenario),
      IClassFixture<FileSystemAcmeAndGlobexScenario>
{
    [Fact]
    public async Task AddAsync_NoRootFolder_GivesUnavailableAndCreatesNoFolder()
    {
        // Arrange
        var rootPath = FileSystemSubscriptionStoreTestData.MissingRootPath(); // the root folder does not exist
        var store = FileSystemSubscriptionStoreTestData.StoresOn(rootPath)(TenantKey.None);

        // Act
        var error = await store.AddAsync(TestSubscriptions.A(), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, false), (error?.Type, Directory.Exists(rootPath)));
    }

    [Fact]
    public async Task FindForDeliveryAsync_NoRootFolder_GivesUnavailable()
    {
        // Arrange
        var store = FileSystemSubscriptionStoreTestData.StoresOn(FileSystemSubscriptionStoreTestData.MissingRootPath())(TenantKey.None); // the root folder does not exist

        // Act
        var subscriptions = await store.FindForDeliveryAsync(new MessageType("A"), [], [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, subscriptions.Failure?.Type);
    }
    public static TheoryData<string, string, string, int> BrokenFileRows => new()
    {
        { "invalid JSON", "\"id\":", "\"id:", 415 },
        { "JSON null", @"(?s)\A.*\z", "null", 415 },
        { "missing property", "\"mandatory\": false,", "", 415 },
        { "owner that does not match its level", "\"level\": \"User\"", "\"level\": \"Company\"", 415 },
        { "invalid message type name", "\"type\": \"B\"", "\"type\": \"B B\"", 415 },
        { "newer schema version", "\"schemaVersion\": 1", "\"schemaVersion\": 2", 426 },
        { "newer settings version", "\"settingsVersion\": 1", "\"settingsVersion\": 2", 426 },
    };

    public static TheoryData<string, string> UserOfAFolderNameOf255CharactersRows => new()
    {
        { "127 capital letters and a small letter", new string('A', 127) + "a" },
        { "255 small letters", new string('a', 255) },
    };

    public static TheoryData<string, string> UserOfAFolderNameAbove255CharactersRows => new()
    {
        { "128 capital letters", new string('A', 128) },
        { "256 small letters", new string('a', 256) },
    };

    [Theory]
    [MemberData(nameof(UserOfAFolderNameOf255CharactersRows))]
    public async Task AddAsync_UserWhoseFolderNameHas255Characters_StoresTheSubscription_D385(string row, string user)
    {
        // Arrange
        var subscription = Scenario.S6 with { Owner = SubscriptionOwner.ForUser(new UserId(user)) };

        // Act
        var error = await Store.AddAsync(subscription, Ct);

        // Assert
        Assert.Equal((row, (int?)null, subscription), (row, CodeOf(error), (await Store.GetAsync(subscription.Id, Ct)).Value));
    }

    [Theory]
    [MemberData(nameof(UserOfAFolderNameAbove255CharactersRows))]
    public async Task AddAsync_UserWhoseFolderNameHasMoreThan255Characters_GivesValidationFailedAndWritesNoFile_D385(string row, string user)
    {
        // Arrange
        var subscription = Scenario.S6 with { Owner = SubscriptionOwner.ForUser(new UserId(user)) }; // the folder name has 256 characters

        // Act
        var error = await Store.AddAsync(subscription, Ct);

        // Assert
        Assert.Equal((row, (int?)400, 0), (row, CodeOf(error), FilesUnder(Store.RootPath)));
    }

    [Fact]
    public async Task FindForDeliveryAsync_TypesThatDifferOnlyInCase_GivesOnlyTheSubscriptionOfTheType_D385()
    {
        // Arrange
        var lower = Scenario.S7 with { Id = new Guid("5b0d7c1e-2f4a-4c8b-9e6d-3a1f0b7c2d94"), Type = new MessageType("e") };
        await Store.AddAsync(Scenario.S7, Ct);

        // Act
        var error = await Store.AddAsync(lower, Ct);
        var found = await Store.FindForDeliveryAsync(Scenario.S7.Type, [], [new UserId("1")], Ct);

        // Assert
        Assert.Equal(((int?)null, Scenario.S7), (CodeOf(error), Assert.Single(found.Value)));
    }

    [Fact]
    public async Task AddAsync_SettingsOfAnUnregisteredChannel_GivesSerializationFailedAndStoresNothing()
    {
        // Arrange
        var subscription = Scenario.S6 with { Channel = TestSubscriptions.TestChannel, Settings = new TestChannelSettings() };

        // Act
        var error = await Store.AddAsync(subscription, Ct);

        // Assert
        Assert.Equal(((int?)415, (Subscription?)null), (CodeOf(error), (await Store.GetAsync(subscription.Id, Ct)).Value));
    }

    [Fact]
    public async Task AddAsync_UserWithCharactersThatAFileNameCannotHave_StoresTheFileUnderTheEscapedNameAndFindsItAgain()
    {
        // Arrange
        var subscription = Scenario.S6 with { Owner = SubscriptionOwner.ForUser(new UserId("auth0|abc")) };
        await Store.AddAsync(subscription, Ct);

        // Act
        var found = await Store.FindForDeliveryAsync(subscription.Type, [], [new UserId("auth0|abc")], Ct);

        // Assert
        Assert.Equal(
            (Path.Combine("subscriptions", "no-tenant", "^b", "user", "auth0%7^cabc", $"{subscription.Id:D}.json"), subscription),
            (Path.GetRelativePath(Store.RootPath, Assert.Single(SubscriptionFiles())), Assert.Single(found.Value)));
    }

    [Fact]
    public async Task AddAsync_CompanyAux_StoresTheFileUnderTheEscapedNameAndFindsItAgain_D481()
    {
        // Arrange
        var aux = new CompanyId("aux");
        var subscription = Scenario.S6 with { Owner = SubscriptionOwner.ForCompany(aux) };
        await Store.AddAsync(subscription, Ct);

        // Act
        var found = await Store.FindForDeliveryAsync(subscription.Type, [aux], [], Ct);

        // Assert
        Assert.Equal(
            (Path.Combine("subscriptions", "no-tenant", "^b", "company", "%61ux", $"{subscription.Id:D}.json"), subscription),
            (Path.GetRelativePath(Store.RootPath, Assert.Single(SubscriptionFiles())), Assert.Single(found.Value)));
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    public async Task QueryAsync_TenantIdThatNamesAFolderOfDots_FindsNoSubscriptionOfAnotherTenant(string tenantId)
    {
        // Arrange
        await StoreOf(T2).AddAsync(Scenario.S6, Ct);
        var dotsStore = StoreOf(TenantKey.For(new TenantId(tenantId)));

        // Act
        var found = await dotsStore.QueryAsync(new SubscriptionQuery(), Ct);

        // Assert
        Assert.Empty(found.Value.Items);
    }

    [Fact]
    public async Task AddAsync_TenantAndUserIdsWithDots_StoresTheFileUnderNamesWithEscapedDots()
    {
        // Arrange
        var subscription = Scenario.S6 with { Owner = SubscriptionOwner.ForUser(new UserId("bob.")) };
        var dotsStore = StoreOf(TenantKey.For(new TenantId("..")));

        // Act
        await dotsStore.AddAsync(subscription, Ct);

        // Assert
        Assert.Equal(
            Path.Combine("subscriptions", "tenants", "%2E%2E", "^b", "user", "bob%2E", $"{subscription.Id:D}.json"),
            Path.GetRelativePath(Store.RootPath, Assert.Single(SubscriptionFiles())));
    }

    [Fact]
    public async Task GetAsync_SubscriptionFileThatIsNotJson_GivesTheSentenceWithThePathInsideTheStoreAndThePosition_D499()
    {
        // Arrange
        await Store.AddAsync(Scenario.S6, Ct);
        File.WriteAllText(Assert.Single(SubscriptionFiles()), "nmarker-7f3a"); // the subscription file holds no JSON literal

        // Act
        var read = await Store.GetAsync(Scenario.S6.Id, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, read.Failure?.Type);
        Assert.Matches(SentenceOf($"subscriptions/no-tenant/^b/user/1/{Scenario.S6.Id:D}.json", "JsonException"), read.Failure?.Message);
    }

    [Fact]
    public async Task AddAsync_FileOfTheOwnerThatIsNotJson_GivesTheSentenceWithThePathInsideTheStoreAndThePosition_D499()
    {
        // Arrange
        await Store.AddAsync(Scenario.S6, Ct);
        File.WriteAllText(Assert.Single(SubscriptionFiles()), "nmarker-7f3a"); // the file of the owner holds no JSON literal
        var secondOfTheOwner = Scenario.S6 with { Id = Guid.NewGuid() };

        // Act
        var error = await Store.AddAsync(secondOfTheOwner, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, error?.Type);
        Assert.Matches(SentenceOf($"subscriptions/no-tenant/^b/user/1/{Scenario.S6.Id:D}.json", "JsonException"), error?.Message);
    }

    /// <summary>The whole message of a file with invalid JSON (D498, D499): the path inside the store, the fix, and the type and the position.</summary>
    private static string SentenceOf(string file, string exceptionType) =>
        $@"^The file store cannot read the JSON of the file {Regex.Escape(file)}\. Correct the file, or move it out of the folder of the store\. {exceptionType} \(line 0, byte \d+\)$";

    [Fact]
    public async Task UpdateAsync_AnotherOwner_MovesTheFileToTheFolderOfTheNewOwner()
    {
        // Arrange
        await Store.AddAsync(Scenario.S6, Ct);
        var moved = Scenario.S6 with { Revision = 2, Owner = SubscriptionOwner.ForUser(new UserId("2")) };
        Assert.Null(await Store.UpdateAsync(moved, 1, Ct));

        // Act
        var files = SubscriptionFiles();

        // Assert
        Assert.Equal(
            Path.Combine("subscriptions", "no-tenant", "^b", "user", "2", $"{moved.Id:D}.json"),
            Path.GetRelativePath(Store.RootPath, Assert.Single(files)));
    }

    [Fact]
    public async Task AddAsync_AnotherCallerHoldsTheLockOfTheOwnerFolder_GivesUnavailable()
    {
        // Arrange
        var ownerFolder = Path.Combine(Store.RootPath, "subscriptions", "no-tenant", "^b", "user", "1");
        Directory.CreateDirectory(ownerFolder);
        await using var heldLock = new FileStream(Path.Combine(ownerFolder, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        // Act
        var error = await Store.AddAsync(Scenario.S6, Ct);

        // Assert
        Assert.Equal(503, CodeOf(error));
    }

    [Theory]
    [MemberData(nameof(BrokenFileRows))]
    public async Task GetAsync_FileThatAPersonBroke_GivesTheErrorOfTheRow(string row, string pattern, string replacement, int expectedCode)
    {
        // Arrange
        await Store.AddAsync(Scenario.S6, Ct);
        var path = Assert.Single(SubscriptionFiles());
        await File.WriteAllTextAsync(path, Regex.Replace(await File.ReadAllTextAsync(path, Ct), pattern, replacement), Ct);

        // Act
        var stored = await Store.GetAsync(Scenario.S6.Id, Ct);

        // Assert
        Assert.Equal((row, (int?)expectedCode), (row, stored.Failure?.Type.Code));
    }

    [Fact]
    public async Task FindForDeliveryAsync_FileWithANewerSchemaVersion_GivesUnsupportedVersion()
    {
        // Arrange
        await Store.AddAsync(Scenario.S6, Ct);
        var path = Assert.Single(SubscriptionFiles());
        await File.WriteAllTextAsync(path, (await File.ReadAllTextAsync(path, Ct)).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2", StringComparison.Ordinal), Ct);

        // Act
        var found = await Store.FindForDeliveryAsync(Scenario.S6.Type, [], [new UserId("1")], Ct);

        // Assert
        Assert.Equal(426, found.Failure?.Type.Code);
    }

    private string[] SubscriptionFiles() => Directory.GetFiles(Store.RootPath, "*.json", SearchOption.AllDirectories);

    private static int FilesUnder(string rootPath) =>
        Directory.Exists(rootPath) ? Directory.GetFiles(rootPath, "*", SearchOption.AllDirectories).Length : 0;
}
