using System.Text.RegularExpressions;
using System.Text;
using MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.FileSystem.Tests.Unit;

public sealed class FileSystemInboxStoreUnitTests()
    : InboxStoreTestsBase<FileSystemInboxStore>(
        StoreRoles.OfInbox(new FileSystemInboxStore(StoreFolders.New(), new MsgHatchJson(TestContentTypes.ARegistry()))),
        static (store, key) => store.For(key),
        static store => new FileSystemInboxStoreTestData(store))
{
    public static TheoryData<string, string> TenantOfAFileNameOf255CharactersRows => new()
    {
        { "184 small letters", new string('a', 184) },
        { "92 capital letters", new string('A', 92) },
        { "74 capital letters, the example of the review", new string('A', 74) },
    };

    public static TheoryData<string, string> TenantOfAFileNameAbove255CharactersRows => new()
    {
        { "185 small letters", new string('a', 185) },
        { "92 capital letters and a small letter", new string('A', 92) + "a" },
    };

    [Fact]
    public async Task AddAsync_NoRootFolder_GivesUnavailableAndCreatesNoFolder()
    {
        // Arrange
        var rootPath = StoreFolders.Missing(); // the root folder does not exist
        var store = new FileSystemInboxStore(rootPath, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var error = await store.For(TenantKey.None).AddAsync(AMessage(), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, false), (error?.Type, Directory.Exists(rootPath)));
    }

    [Fact]
    public async Task ClaimDueAsync_NoRootFolder_GivesUnavailable()
    {
        // Arrange
        var store = new FileSystemInboxStore(StoreFolders.Missing(), new MsgHatchJson(TestContentTypes.ARegistry())); // the root folder does not exist

        // Act
        var claim = await store.ClaimDueAsync(10, Now, TimeSpan.FromMinutes(1), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, claim.Failure?.Type);
    }

    /// <summary>A path of a marker that leaves the folder <c>inbox</c>. The test replaces <c>{root}</c> with the root folder.</summary>
    public static TheoryData<string, string> MarkerPathOutsideTheFolderRows => new()
    {
        { "a path with ..", "../outside/stopped" },
        { "a path with .. after a folder", "pending/../../outside/stopped" },
        { "a rooted path", "{root}/outside/stopped" },
    };

    /// <summary>The text of a marker that is not 2 paths inside the folder of the add. The paths name the files of <c>StoppedAdds.StopAnAddAt</c>.</summary>
    public static TheoryData<string, string> MarkerTextThatIsNotTwoPathsRows => new()
    {
        { "no line break after the message path", "pending/stopped.tmp\npending/stopped.json" },
        { "a third line", "pending/stopped.tmp\npending/stopped.json\npending/other.json\n" },
        { "one line", "pending/stopped.tmp\n" },
        { "a NUL character in the temporary path", "pending/stopped\0.tmp\npending/stopped.json\n" },
        { "a NUL character in the message path", "pending/stopped.tmp\npending/stopped\0.json\n" },
    };

    public static TheoryData<int> FiftyRounds => [.. Enumerable.Range(1, 50)];

    [Theory]
    [MemberData(nameof(TenantOfAFileNameOf255CharactersRows))]
    public async Task AddAsync_TenantWhoseFileNameHasAtMost255Characters_StoresTheMessage_D385(string row, string tenant)
    {
        // Arrange
        var key = TenantKey.For(new TenantId(tenant));

        // Act
        var error = await TenantStore(key).AddAsync(AMessage(key), Ct);

        // Assert
        Assert.Equal((row, (FailureType?)null, 1), (row, error?.Type, StoreFolders.MessageFiles(Store.RootPath, "inbox").Count()));
    }

    [Theory]
    [MemberData(nameof(TenantOfAFileNameAbove255CharactersRows))]
    public async Task AddAsync_TenantWhoseFileNameHasMoreThan255Characters_GivesValidationFailedAndWritesNoFile_D385(string row, string tenant)
    {
        // Arrange
        var key = TenantKey.For(new TenantId(tenant)); // the message file name has 256 characters

        // Act
        var error = await TenantStore(key).AddAsync(AMessage(key), Ct);

        // Assert
        Assert.Equal((row, (FailureType?)FailureTypes.ValidationFailed, 0), (row, error?.Type, FilesUnder(Store.RootPath)));
    }

    [Fact]
    public async Task CheckHealthAsync_DeletedRootFolder_GivesUnavailable_D441()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        StoreFolders.Delete(Store.RootPath);

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task CheckHealthAsync_EmptyRootFolder_GivesNoErrorAndLeavesNoFile_D441()
    {
        // Arrange
        Directory.CreateDirectory(Store.RootPath);

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(((FailureType?)null, 0), (error?.Type, Directory.EnumerateFiles(Store.RootPath, "*", SearchOption.AllDirectories).Count()));
    }

    [Fact]
    public async Task AddAsync_MessageAndTestMessage_StoresTheTestMessageUnderTheTestFolder()
    {
        // Arrange
        var message = AMessage(T1);
        var testMessage = AMessage(T1, flags: MessageFlags.Test);

        // Act
        await TenantStore(T1).AddAsync(message, Ct);
        await TenantStore(T1).AddAsync(testMessage, Ct);

        // Assert
        Assert.Equal(
            [Path.Combine("inbox", "pending"), Path.Combine("test", "inbox", "pending")],
            StoreFolders.MessageFiles(Store.RootPath, "inbox").Select(path => StoreFolders.RelativeFolderOf(Store.RootPath, path)));
    }

    [Fact]
    public async Task ClaimDueAsync_TwentyMessagesWithTheSameDueTime_ClaimsThemInTheOrderOfTheirAdd()
    {
        // Arrange
        var added = await AddInOrderAsync(20);

        // Act
        var result = await ClaimAsync(maxCount: 20);

        // Assert
        Assert.Equal(added, result.Value.Messages.Select(static message => message.Delivery.Id));
    }

    [Fact]
    public async Task ClaimDueAsync_SecondStoreOnTheSameFolder_ClaimsTheMessageOfTheFirstStore()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var second = new FileSystemInboxStore(Store.RootPath, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await second.ClaimDueAsync(10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task GetAsync_MessageFileThatIsNotJson_GivesTheSentenceWithThePathInsideTheStoreAndThePosition_D499()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var file = Assert.Single(StoreFolders.MessageFiles(Store.RootPath, "inbox"));
        File.WriteAllText(file, "nmarker-7f3a"); // the message file holds no JSON literal

        // Act
        var read = await TenantStore(T1).GetAsync(message.Delivery.Id, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, read.Failure?.Type);
        Assert.Matches(SentenceOf($"inbox/pending/{Path.GetFileName(file)}", "JsonReaderException"), read.Failure?.Message);
    }

    /// <summary>The whole message of a file with invalid JSON (D498, D499): the path inside the store, the fix, and the type and the position.</summary>
    private static string SentenceOf(string file, string exceptionType) =>
        $@"^The file store cannot read the JSON of the file {Regex.Escape(file)}\. Correct the file, or move it out of the folder of the store\. {exceptionType} \(line 0, byte \d+\)$";

    [Fact]
    public async Task ClaimDueAsync_FileThatTheCodeCannotRead_MovesItToTheFailedFolderAndClaimsTheOtherMessage()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        WritePendingFile("20300101000000000_0000000000_unreadable.json", "{ not json");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.Equal(["20300101000030000_0000000000_unreadable.json"], FileNamesIn("failed"));
    }

    [Fact]
    public async Task ClaimDueAsync_NewerVersionThanTheCode_KeepsTheFileClaimedForANewerInstanceAfterTheLease()
    {
        // Arrange
        WritePendingFile("20300101000000000_0000000000_newer.json", NewerVersionOf(AMessage(T1)));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)Now.AddSeconds(30)), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
        Assert.Equal(["20300101000030000_0000000000_newer.json"], FileNamesIn("claimed"));
    }

    [Fact]
    public async Task AddAsync_MessageOfAnUnregisteredType_ReturnsSerializationFailedAndStoresNothing()
    {
        // Arrange
        var message = AMessage(T1) with { Type = new MessageType("Unknown") };

        // Act
        var error = await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, error?.Type);
        Assert.Empty(await TestData.GetStoredAsync(Ct));
    }

    [Fact]
    public async Task AddAsync_RootFolderThatIsAFile_ReturnsUnavailable()
    {
        // Arrange
        StoreFolders.BlockWithAFile(Store.RootPath);

        // Act
        var error = await TenantStore(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task ClaimDueAsync_FileWhoseClaimedNameExistsAlready_SkipsItAndClaimsTheNextFile()
    {
        // Arrange
        var blocked = await AddAsync(AMessage(T1));
        var next = await AddAsync(AMessage(T1));
        WriteFile("claimed", ClaimedNameOf(blocked), "{}");

        // Act
        var result = await ClaimAsync(maxCount: 1);

        // Assert
        Assert.Equal(next.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task ClaimDueAsync_MessageDueHalfAMillisecondLater_ClaimsNothingAndGivesTheNextMillisecondAsNextDue()
    {
        // Arrange
        await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddTicks(5_000)));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)Now.AddMilliseconds(1)), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
    }

    [Fact]
    public async Task AddAsync_IdThatIsAlreadyStored_LeavesNoTemporaryFile()
    {
        // Arrange
        var stored = await AddAsync(AMessage(T1));

        // Act
        await TenantStore(T1).AddAsync(AMessage(T1, id: stored.Delivery.Id), Ct);

        // Assert
        Assert.Empty(Directory.EnumerateFiles(Store.RootPath, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AddAsync_AgainAfterTheRenameOfTheFirstAddFailed_StoresTheMessage()
    {
        // Arrange
        var message = AMessage(T1, id: Guid.Parse("00000000-0000-0000-0000-0000000000d2"));
        var blockedName = Path.Combine(
            Store.RootPath, "inbox", "pending", "20300101000000000_0000000000_00000000-0000-0000-0000-0000000000d2_t1.json");
        Directory.CreateDirectory(blockedName); // a folder with the name of the new file makes the rename fail
        await TenantStore(T1).AddAsync(message, Ct);
        Directory.Delete(blockedName);

        // Act
        await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single((await ClaimAsync()).Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task AddAsync_SameIdForATenantAndForThatTenantWithAFinalDot_StoresBothMessages()
    {
        // Arrange
        var acme = TenantKey.For(new TenantId("acme"));
        var acmeWithADot = TenantKey.For(new TenantId("acme.")); // Windows removes a final dot from a folder name
        var stored = await AddAsync(AMessage(acme));

        // Act
        await TenantStore(acmeWithADot).AddAsync(AMessage(acmeWithADot, id: stored.Delivery.Id), Ct);

        // Assert
        Assert.Equal(2, StoreFolders.MessageFiles(Store.RootPath, "inbox").Count());
    }

    [Fact]
    public async Task AddAsync_MarkerOfAnUnfinishedAddWithItsTemporaryFile_StoresTheMessage()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        StoppedAdds.StopBeforeTheRename(InboxFolder, MarkerOf(message), MessageFileOf(message)); // a stop between the marker and the rename

        // Act
        var error = await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(
            ((FailureType?)null, $"{message.Delivery.Id}", 0L, 0),
            (error?.Type, await StoredIdsAsync(), MarkerLengthOf(message), FilesUnder(Store.RootPath, "*.tmp")));
    }

    [Fact]
    public async Task AddAsync_MarkerOfAnUnfinishedAddWithNoTemporaryFileAndNoMessageFile_StoresTheNewMessage()
    {
        // Arrange
        var message = AMessage(T1);
        StoppedAdds.WriteMarker(MarkerOf(message), StoppedAdds.GoneAdd); // the temporary file and the message file of the marker are gone

        // Act
        var error = await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(
            ((FailureType?)null, $"{message.Delivery.Id}", 0L, 0),
            (error?.Type, await StoredIdsAsync(), MarkerLengthOf(message), FilesUnder(Store.RootPath, "*.stale")));
    }

    [Fact]
    public async Task AddAsync_MarkerOfAnUnfinishedAddWhoseMessageFileExists_KeepsTheStoredMessageAndEmptiesTheMarker()
    {
        // Arrange
        var stored = await AddAsync(AMessage(T1));
        StoppedAdds.StopAfterTheRename(InboxFolder, MarkerOf(stored), MessageFileOf(stored)); // a stop between the rename and the empty marker
        var again = AMessage(T1, id: stored.Delivery.Id, nextTryAtUtc: Now.AddHours(1));

        // Act
        var error = await TenantStore(T1).AddAsync(again, Ct);

        // Assert
        var kept = Assert.Single(await TestData.GetStoredAsync(Ct));
        Assert.Equal(((FailureType?)null, stored.Delivery.NextTryAtUtc, 0L), (error?.Type, kept.Delivery.NextTryAtUtc, MarkerLengthOf(stored)));
    }

    [Fact]
    public async Task AddAsync_NewMessage_LeavesAnEmptyMarkerAndNoTemporaryFile()
    {
        // Arrange
        var message = AMessage(T1);

        // Act
        var error = await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(((FailureType?)null, 0L, 0), (error?.Type, MarkerLengthOf(message), FilesUnder(Store.RootPath, "*.tmp")));
    }

    [Fact]
    public async Task AddAsync_EmptyMarkerOfAnEarlierVersion_IgnoresTheMessage()
    {
        // Arrange
        var message = AMessage(T1);
        StoppedAdds.WriteMarker(MarkerOf(message), string.Empty); // the marker of a stored message of an earlier version

        // Act
        var error = await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(
            ((FailureType?)null, string.Empty, 0L, 0),
            (error?.Type, await StoredIdsAsync(), MarkerLengthOf(message), FilesUnder(Store.RootPath, "*.tmp")));
    }

    [Theory]
    [MemberData(nameof(MarkerPathOutsideTheFolderRows))]
    public async Task AddAsync_MarkerWithAPathOutsideTheFolder_MovesNoFileOutsideTheFolder(string row, string path)
    {
        // Arrange
        var message = AMessage(T1);
        var stopped = StoppedAdds.StopAnAddAt(InboxFolder, MarkerOf(message), path.Replace("{root}", Store.RootPath, StringComparison.Ordinal));

        // Act
        var error = await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(
            (row, (FailureType?)null, true, false, $"{message.Delivery.Id}"),
            (row, error?.Type, File.Exists(stopped.Temporary), File.Exists(stopped.Message), await StoredIdsAsync()));
    }

    [Theory]
    [MemberData(nameof(MarkerTextThatIsNotTwoPathsRows))]
    public async Task AddAsync_MarkerWhoseTextIsNotTwoPathsInsideTheFolder_TakesTheMarkerOverAndKeepsTheFilesOfItsText(string row, string text)
    {
        // Arrange
        var message = AMessage(T1);
        var stopped = StoppedAdds.StopAnAddAt(InboxFolder, MarkerOf(message), "pending/stopped");
        StoppedAdds.WriteMarker(MarkerOf(message), text); // the text names no 2 paths inside the folder, so the add must not finish the files of its text

        // Act
        var error = await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(
            (row, (FailureType?)null, true, false, $"{message.Delivery.Id}"),
            (row, error?.Type, File.Exists(stopped.Temporary), File.Exists(stopped.Message), await StoredIdsAsync()));
    }

    [Fact]
    public async Task AddAsync_MarkerOfAnUnfinishedAddWithNoFileAndAHeldTakeOverLock_GivesUnavailableAndKeepsTheMarker_D535()
    {
        // Arrange
        var message = AMessage(T1);
        StoppedAdds.WriteMarker(MarkerOf(message), StoppedAdds.GoneAdd); // the files of the marker are gone, so each start of the add must take the marker over
        using var held = StoppedAdds.HoldTheTakeOverLock(MarkerOf(message)); // another caller holds the lock of the take-overs

        // Act
        var error = await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(
            ((FailureType?)FailureTypes.Unavailable, string.Empty, StoppedAdds.GoneAdd, 0),
            (error?.Type, await StoredIdsAsync(), File.ReadAllText(MarkerOf(message)), FilesUnder(Store.RootPath, "*.tmp")));
    }

    [Theory]
    [MemberData(nameof(FiftyRounds))]
    public async Task AddAsync_MarkerOfAnUnfinishedAddWithItsTemporaryFileFrom8CallersOfTwoStoreInstances_StoresOneFile(int round)
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        StoppedAdds.StopBeforeTheRename(InboxFolder, MarkerOf(message), MessageFileOf(message)); // a stop between the marker and the rename, so each caller finishes the add

        // Act
        var errors = await AddFrom8CallersOfTwoStoreInstancesAsync(message);

        // Assert
        Assert.Equal(
            (round, 0, $"{message.Delivery.Id}", 0L, 0),
            (round, errors.Count(static error => error is not null), await StoredIdsAsync(), MarkerLengthOf(message),
                FilesUnder(Store.RootPath, "*.tmp") + FilesUnder(Store.RootPath, "*.stale")));
    }

    [Theory]
    [MemberData(nameof(FiftyRounds))]
    public async Task AddAsync_OneIdFrom8CallersOfTwoStoreInstancesOnOneFolder_StoresOneFile(int round)
    {
        // Arrange
        var message = AMessage(T1);

        // Act
        var errors = await AddFrom8CallersOfTwoStoreInstancesAsync(message);

        // Assert
        Assert.Equal(
            (round, 0, $"{message.Delivery.Id}", 0L, 0),
            (round, errors.Count(static error => error is not null), await StoredIdsAsync(), MarkerLengthOf(message),
                FilesUnder(Store.RootPath, "*.tmp") + FilesUnder(Store.RootPath, "*.stale")));
    }

    [Theory]
    [MemberData(nameof(FiftyRounds))]
    public async Task AddAsync_MarkerOfAnUnfinishedAddWithNoFileFrom8CallersOfTwoStoreInstances_StoresOneFile(int round)
    {
        // Arrange
        var message = AMessage(T1);
        StoppedAdds.WriteMarker(MarkerOf(message), StoppedAdds.GoneAdd); // the files of the marker are gone, so each caller takes the marker over

        // Act
        var errors = await AddFrom8CallersOfTwoStoreInstancesAsync(message);

        // Assert
        Assert.Equal(
            (round, 0, $"{message.Delivery.Id}", 0L, 0),
            (round, errors.Count(static error => error is not null), await StoredIdsAsync(), MarkerLengthOf(message),
                FilesUnder(Store.RootPath, "*.tmp") + FilesUnder(Store.RootPath, "*.stale")));
    }

    [Fact]
    public async Task ClaimDueAsync_FileNameWithNoValidTimePrefix_SkipsThatFileAndClaimsTheOtherMessage()
    {
        // Arrange
        const string fileName = "notes.json";
        var message = await AddAsync(AMessage(T1));
        WritePendingFile(fileName, "{ not a message }");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.Equal([fileName], FileNamesIn("pending"));
    }

    [Fact]
    public async Task ClaimDueAsync_TwentyMessagesFailedInTheOtherOrderWithOneNextTryTime_ClaimsThemInTheOrderOfTheirAdd()
    {
        // Arrange
        var added = await AddInOrderAsync(20);
        await FailInTheOtherOrderAsync((await ClaimAsync(maxCount: 20)).Value.Messages, Now.AddSeconds(60));
        Time.Advance(TimeSpan.FromSeconds(60));

        // Act
        var result = await ClaimAsync(maxCount: 20);

        // Assert
        Assert.Equal(added, result.Value.Messages.Select(static message => message.Delivery.Id));
    }

    [Fact]
    public async Task QueryAsync_MessageFileThatAnotherProcessHoldsWithNoSharing_SkipsItAndGivesTheOtherMessage_D385()
    {
        // Arrange
        var held = await AddAsync(AMessage(T1));
        var free = await AddAsync(AMessage(T1));
        await using var holder = StoreFolders.HoldMessageFile(Store.RootPath, "inbox", held.Delivery.Id, FileShare.None);

        // Act
        var page = await TenantStore(T1).QueryAsync(new InboxQuery(), Ct);

        // Assert
        Assert.Equal([free.Delivery.Id], page.Value.Items.Select(static summary => summary.Delivery.Id));
    }

    [Fact]
    public async Task ClaimDueAsync_MessageFileThatAQueryOpensAfterItsRename_ClaimsTheOtherMessage_D385()
    {
        // Arrange
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses the replace of a file that another handle holds open.");
        var held = await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddSeconds(-2)));
        var free = await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddSeconds(-1)));
        await using var holder = StoreFolders.HoldMessageFile(Store.RootPath, "inbox", held.Delivery.Id, FileShare.Read | FileShare.Delete);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal([free.Delivery.Id], result.Value.Messages.Select(static message => message.Delivery.Id));
    }

    private async Task FailInTheOtherOrderAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nextTryAtUtc)
    {
        foreach (var message in messages.Reverse())
        {
            await Store.FailAsync(message, "RateLimited", Now, nextTryAtUtc, Ct);
        }
    }

    private async Task<Guid[]> AddInOrderAsync(int count)
    {
        ReceivedMessage<TestEvent>[] messages = [.. Enumerable.Range(0, count).Select(_ => AMessage(T1))];
        foreach (var message in messages)
        {
            await AddAsync(message);
        }

        return [.. messages.Select(static message => message.Delivery.Id)];
    }

    private void WritePendingFile(string name, string text) => WriteFile("pending", name, text);

    private void WriteFile(string status, string name, string text)
    {
        var folder = Path.Combine(Store.RootPath, "inbox", status);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), text);
    }

    /// <summary>The name that a claim with a lease of 30 seconds gives the file of a message: the lease end replaces the due time.</summary>
    private string ClaimedNameOf(ReceivedMessage message)
    {
        var pending = Path.GetFileName(StoreFolders.MessageFiles(Store.RootPath, "inbox")
            .Single(path => path.Contains(message.Delivery.Id.ToString("D"), StringComparison.Ordinal)));
        return string.Concat("20300101000030000", pending.AsSpan("20300101000000000".Length));
    }

    private string[] FileNamesIn(string status) =>
        [.. Directory.EnumerateFiles(Path.Combine(Store.RootPath, "inbox", status)).Select(static path => Path.GetFileName(path))];

    private static string NewerVersionOf(ReceivedMessage message) =>
        Encoding.UTF8.GetString(new MsgHatchJson(TestContentTypes.ARegistry()).Serialize(message).Value)
            .Replace("\"contentVersion\":2", "\"contentVersion\":3", StringComparison.Ordinal);

    private static int FilesUnder(string rootPath, string pattern = "*") =>
        Directory.Exists(rootPath) ? Directory.GetFiles(rootPath, pattern, SearchOption.AllDirectories).Length : 0;

    private string InboxFolder => Path.Combine(Store.RootPath, "inbox");

    private string MarkerOf(ReceivedMessage message) => Path.Combine(InboxFolder, "ids", "tenants", "t1", message.Delivery.Id.ToString("D"));

    private async Task<Failure?[]> AddFrom8CallersOfTwoStoreInstancesAsync(ReceivedMessage message)
    {
        IInboxStore[] stores = [TenantStore(T1), new FileSystemInboxStore(Store.RootPath, new MsgHatchJson(TestContentTypes.ARegistry())).For(T1)];
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Failure?>[] adds =
        [
            .. Enumerable.Range(0, 8).Select(caller => Task.Run(
                async () =>
                {
                    await start.Task;
                    return await stores[caller % 2].AddAsync(message, Ct);
                },
                Ct)),
        ];
        start.SetResult();
        return await Task.WhenAll(adds);
    }

    private long MarkerLengthOf(ReceivedMessage message) => new FileInfo(MarkerOf(message)).Length;

    private string MessageFileOf(ReceivedMessage message) =>
        StoreFolders.MessageFiles(Store.RootPath, "inbox").Single(path => path.Contains(message.Delivery.Id.ToString("D"), StringComparison.Ordinal));

    private async Task<string> StoredIdsAsync() =>
        string.Join(',', (await TestData.GetStoredAsync(Ct)).Select(static message => message.Delivery.Id));

    [Fact]
    public async Task ClaimDueAsync_NewStoreInstanceOnTheSameStorage_GivesTheClaimCount2()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await ClaimAsync(); // the first instance claims, and ends with no record and no release, as a process that stops
        Time.Advance(TimeSpan.FromSeconds(31));
        var second = new FileSystemInboxStore(Store.RootPath, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var claimed = await second.ClaimDueAsync(10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        var delivery = Assert.Single(claimed.Value.Messages).Delivery;
        Assert.Equal((2, 0), (delivery.ClaimCount, delivery.TryCount));
    }

    [Theory]
    [InlineData("tryCount")]
    [InlineData("claimCount")]
    public async Task ClaimDueAsync_FileWithNoCount_MovesItToTheFailedFolderAndClaimsTheOtherMessage_D602(string count)
    {
        // Arrange
        var unreadable = await AddAsync(AMessage(T1));
        var other = await AddAsync(AMessage(T1));
        StoreFolders.RemoveDeliveryMember(MessageFileOf(unreadable), count); // a required count is missing

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(
            (count, other.Delivery.Id, Path.Combine("inbox", "failed")),
            (count, Assert.Single(result.Value.Messages).Delivery.Id, StoreFolders.RelativeFolderOf(Store.RootPath, MessageFileOf(unreadable))));
    }
}
