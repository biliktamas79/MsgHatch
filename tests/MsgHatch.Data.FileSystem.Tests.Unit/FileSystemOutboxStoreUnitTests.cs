using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;
using MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.FileSystem.Tests.Unit;

public sealed class FileSystemOutboxStoreUnitTests()
    : OutboxStoreTestsBase<FileSystemOutboxStore>(
        StoreRoles.OfOutbox(new FileSystemOutboxStore(StoreFolders.New(), new MsgHatchJson(TestContentTypes.ARegistry()))),
        static (store, key) => store.For(key),
        static store => new FileSystemOutboxStoreTestData(store))
{
    private static readonly string _firstStateFile = Path.Combine("states", "0000000001.json");

    public static TheoryData<string, string> TenantOfAMarkerFolderOf255CharactersRows => new()
    {
        { "127 capital letters and a small letter", new string('A', 127) + "a" },
        { "255 small letters", new string('a', 255) },
    };

    public static TheoryData<string, string> TenantOfAMarkerFolderAbove255CharactersRows => new()
    {
        { "128 capital letters", new string('A', 128) },
        { "256 small letters", new string('a', 256) },
    };

    [Fact]
    public async Task AddAsync_NoRootFolder_GivesUnavailableAndCreatesNoFolder()
    {
        // Arrange
        var rootPath = StoreFolders.Missing(); // the root folder does not exist
        var store = new FileSystemOutboxStore(rootPath, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var error = await store.For(TenantKey.None).AddAsync([AMessage()], Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, false), (error?.Type, Directory.Exists(rootPath)));
    }

    [Fact]
    public async Task ClaimDueAsync_NoRootFolder_GivesUnavailable()
    {
        // Arrange
        var store = new FileSystemOutboxStore(StoreFolders.Missing(), new MsgHatchJson(TestContentTypes.ARegistry())); // the root folder does not exist

        // Act
        var claim = await store.ClaimDueAsync(new ChannelId("email"), 10, Now, TimeSpan.FromMinutes(1), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, claim.Failure?.Type);
    }

    /// <summary>A path of a marker that leaves the folder of the channel. The test replaces <c>{root}</c> with the root folder.</summary>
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
    [MemberData(nameof(TenantOfAMarkerFolderOf255CharactersRows))]
    public async Task AddAsync_TenantWhoseMarkerFolderHas255Characters_StoresTheMessage_D385(string row, string tenant)
    {
        // Arrange
        var key = TenantKey.For(new TenantId(tenant));

        // Act
        var error = await TenantStore(key).AddAsync([AMessage(key)], Ct);

        // Assert
        Assert.Equal((row, (FailureType?)null, 1), (row, error?.Type, StoreFolders.MessageFiles(Store.RootPath, "outbox").Count()));
    }

    [Theory]
    [MemberData(nameof(TenantOfAMarkerFolderAbove255CharactersRows))]
    public async Task AddAsync_TenantWhoseMarkerFolderHasMoreThan255Characters_GivesValidationFailedAndWritesNoFile_D385(string row, string tenant)
    {
        // Arrange
        var key = TenantKey.For(new TenantId(tenant)); // the folder of the marker has 256 characters

        // Act
        var error = await TenantStore(key).AddAsync([AMessage(key)], Ct);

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
    public async Task AddAsync_ChannelsThatDifferOnlyInCase_StoresThemInTwoFolders_D385()
    {
        // Arrange
        var upper = AMessage(T1, channel: new ChannelId("Test"));
        var lower = AMessage(T1, channel: new ChannelId("test"));

        // Act
        await AddAsync(upper);
        await AddAsync(lower);

        // Assert
        Assert.Equal(
            [Path.Combine("outbox", "^test", "pending"), Path.Combine("outbox", "test", "pending")],
            StoreFolders.MessageFiles(Store.RootPath, "outbox").Select(path => StoreFolders.RelativeFolderOf(Store.RootPath, path)));
    }

    [Fact]
    public async Task AddAsync_MessageOfTheChannelCon_KeepsTheMessageInTheEscapedFolder_D481()
    {
        // Arrange
        var message = AMessage(T1, channel: new ChannelId("con"));

        // Act
        await AddAsync(message);

        // Assert
        var stored = await TenantStore(T1).GetAsync(message.Delivery.Id, Ct);
        Assert.Equal(
            ((Guid?)message.Delivery.Id, Path.Combine("outbox", "%63on", "pending")),
            (stored.Value?.Message.Delivery.Id, StoreFolders.RelativeFolderOf(Store.RootPath, Assert.Single(StoreFolders.MessageFiles(Store.RootPath, "outbox")))));
    }

    [Fact]
    public async Task AddAsync_MarkerOfAnUnfinishedAddWithItsTemporaryFile_StoresTheMessage()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        StoppedAdds.StopBeforeTheRename(ChannelFolder, MarkerOf(message), MessageFileOf(message)); // a stop between the marker and the rename

        // Act
        var error = await TenantStore(T1).AddAsync([message], Ct);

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
        var error = await TenantStore(T1).AddAsync([message], Ct);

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
        StoppedAdds.StopAfterTheRename(ChannelFolder, MarkerOf(stored), MessageFileOf(stored)); // a stop between the rename and the empty marker
        var again = AMessage(T1, id: stored.Delivery.Id, nextTryAtUtc: Now.AddHours(1));

        // Act
        var error = await TenantStore(T1).AddAsync([again], Ct);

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
        var error = await TenantStore(T1).AddAsync([message], Ct);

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
        var error = await TenantStore(T1).AddAsync([message], Ct);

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
        var stopped = StoppedAdds.StopAnAddAt(ChannelFolder, MarkerOf(message), path.Replace("{root}", Store.RootPath, StringComparison.Ordinal));

        // Act
        var error = await TenantStore(T1).AddAsync([message], Ct);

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
        var stopped = StoppedAdds.StopAnAddAt(ChannelFolder, MarkerOf(message), "pending/stopped");
        StoppedAdds.WriteMarker(MarkerOf(message), text); // the text names no 2 paths inside the folder, so the add must not finish the files of its text

        // Act
        var error = await TenantStore(T1).AddAsync([message], Ct);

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
        var error = await TenantStore(T1).AddAsync([message], Ct);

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
        StoppedAdds.StopBeforeTheRename(ChannelFolder, MarkerOf(message), MessageFileOf(message)); // a stop between the marker and the rename, so each caller finishes the add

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
    public async Task RecordTryAsync_PermanentError_MovesTheFileToTheFailedFolderOfItsChannel()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        await AddAsync(AMessage(T1, channel: TestChannel.SecondId));
        var publishTry = new PublishTry
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = Now,
            FinishedAtUtc = Now.AddSeconds(1),
            Outcome = PublishOutcome.PermanentError,
            ProviderMessageId = null,
            ErrorCode = 403,
            ErrorName = "Rejected",
            ErrorMessage = null,
        };

        // Act
        await Store.RecordTryAsync(message, publishTry, nextTryAtUtc: null, Ct);

        // Assert
        Assert.Equal(
            [Path.Combine("outbox", "^test", "failed"), Path.Combine("outbox", "^second", "pending")],
            StoreFolders.MessageFiles(Store.RootPath, "outbox").Select(path => StoreFolders.RelativeFolderOf(Store.RootPath, path)));
    }

    [Fact]
    public async Task ClaimDueAsync_FileThatTheCodeCannotRead_MovesItToTheFailedFolderOfItsChannelAndClaimsTheOtherMessage()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        WriteChannelFile(Path.Combine("pending", "20300101000000000_0000000000_unreadable.json"), "{ not json");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.True(File.Exists(Path.Combine(Store.RootPath, "outbox", "^test", "failed", "20300101000030000_0000000000_unreadable.json")));
    }

    [Fact]
    public async Task ClaimDueAsync_StateFileThatIsNotJson_ReturnsSerializationFailed()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        WriteChannelFile(_firstStateFile, "{ not json");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
    }

    [Fact]
    public async Task ClaimDueAsync_StateFileThatIsNotJson_GivesTheSentenceWithThePathInsideTheStoreAndThePosition_D499()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        WriteChannelFile(_firstStateFile, "nmarker-7f3a"); // the state file holds no JSON literal

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
        Assert.Matches(SentenceOf("outbox/^test/states/0000000001.json", "JsonReaderException"), result.Failure?.Message);
    }

    /// <summary>The whole message of a file with invalid JSON (D498, D499): the path inside the store, the fix, and the type and the position.</summary>
    private static string SentenceOf(string file, string exceptionType) =>
        $@"^The file store cannot read the JSON of the file {Regex.Escape(file)}\. Correct the file, or move it out of the folder of the store\. {exceptionType} \(line 0, byte \d+\)$";

    [Fact]
    public async Task ClaimDueAsync_SecondStoreOnTheSameFolder_ClaimsTheMessageOfTheFirstStore()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var second = new FileSystemOutboxStore(Store.RootPath, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await second.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task GetDownChannelsAsync_SecondStoreOnTheSameFolder_ReturnsTheDownStateOfTheFirstStore()
    {
        // Arrange
        var down = new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = Now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "maintenance",
        };
        await Store.SetChannelDownAsync(down, Ct);
        var second = new FileSystemOutboxStore(Store.RootPath, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await second.GetDownChannelsAsync(Ct);

        // Assert
        Assert.Equal([down], result.Value);
    }

    [Fact]
    public async Task AddAsync_MessageAndTestMessage_StoresTheTestMessageUnderTheTestFolder()
    {
        // Arrange
        var message = AMessage(T1);
        var testMessage = AMessage(T1, flags: MessageFlags.Test);

        // Act
        await TenantStore(T1).AddAsync([message, testMessage], Ct);

        // Assert
        Assert.Equal(
            [Path.Combine("outbox", "^test", "pending"), Path.Combine("test", "outbox", "^test", "pending")],
            StoreFolders.MessageFiles(Store.RootPath, "outbox").Select(path => StoreFolders.RelativeFolderOf(Store.RootPath, path)));
    }

    [Fact]
    public async Task ClaimDueAsync_NewerVersionThanTheCode_KeepsTheFileClaimedForANewerInstanceAfterTheLease()
    {
        // Arrange
        WriteChannelFile(Path.Combine("pending", "20300101000000000_0000000000_newer.json"), NewerVersionOf(AMessage(T1)));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)Now.AddSeconds(30)), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
        Assert.True(File.Exists(Path.Combine(Store.RootPath, "outbox", "^test", "claimed", "20300101000030000_0000000000_newer.json")));
    }

    [Fact]
    public async Task ClaimDueAsync_StateFileThatAnotherCallerHoldsOpen_ReturnsUnavailable()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await Store.SetChannelDownAsync(ADownOfAPerson(), Ct);
        using var held = HoldTheFirstStateFileOpen();

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task TryStartChannelCheckAsync_StateFileThatAnotherCallerHoldsOpen_ReturnsFalse()
    {
        // Arrange
        await Store.SetChannelDownAsync(
            new ChannelDown
            {
                Channel = TestChannel.Id,
                Reason = ChannelDownReason.Errors,
                SinceUtc = Now,
                NextCheckAtUtc = Now,
                ErrorCode = 503,
                ErrorName = "Unavailable",
                Note = null,
            }, Ct);
        using var held = HoldTheFirstStateFileOpen();

        // Act
        var started = await Store.TryStartChannelCheckAsync(TestChannel.Id, Now, Now.AddSeconds(30), Ct);

        // Assert
        Assert.Equal((true, false), (started.IsSuccess, started.Value));
    }

    [Fact]
    public async Task TryStartChannelCheckAsync_CheckLockThatAnotherCallerHolds_ReturnsFalse_D385()
    {
        // Arrange
        await Store.SetChannelDownAsync(
            new ChannelDown
            {
                Channel = TestChannel.Id,
                Reason = ChannelDownReason.Errors,
                SinceUtc = Now,
                NextCheckAtUtc = Now,
                ErrorCode = 503,
                ErrorName = "Unavailable",
                Note = null,
            }, Ct);
        await using var checkLock = new FileStream(
            Path.Combine(Store.RootPath, "outbox", "^test", "states", "check.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        // Act
        var started = await Store.TryStartChannelCheckAsync(TestChannel.Id, Now, Now.AddSeconds(30), Ct);

        // Assert
        Assert.Equal((true, false), (started.IsSuccess, started.Value));
    }

    [Fact]
    public async Task SetChannelUpAsync_LatestStateFileThatARenameStillHoldsWithDeleteAccess_AddsTheUpRow()
    {
        // Arrange
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows renames a file through a handle with delete access.");
        await Store.SetChannelDownAsync(ADownOfAPerson(), Ct);
        using var renaming = HoldTheFirstStateFileWithDeleteAccess();

        // Act
        var added = await Store.SetChannelUpAsync(TestChannel.Id, reason: null, Now, Ct);

        // Assert
        Assert.Equal(((FailureType?)null, true), (added.Failure?.Type, added.Value));
    }

    [Fact]
    public async Task GetAsync_FileThatIsNotJson_ReturnsSerializationFailed()
    {
        // Arrange
        var id = Guid.NewGuid();
        WriteChannelFile($"failed/20300101000000000_0000000000_{id:D}.json", "not json");

        // Act
        var history = await Store.For(TenantKey.None).GetAsync(id, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, history.Failure?.Type);
    }

    [Fact]
    public async Task GetAsync_MessageFileThatIsNotJson_GivesTheSentenceWithThePathInsideTheStoreAndThePosition_D499()
    {
        // Arrange
        var id = Guid.NewGuid();
        var fileName = $"20300101000000000_0000000000_{id:D}.json";
        WriteChannelFile($"failed/{fileName}", "not json");

        // Act
        var history = await Store.For(TenantKey.None).GetAsync(id, Ct);

        // Assert
        Assert.Matches(SentenceOf($"outbox/^test/failed/{fileName}", "JsonReaderException"), history.Failure?.Message);
    }

    [Fact]
    public async Task GetAsync_FileOfANewerSchemaVersion_NamesThePathInsideTheStoreWithNoRootFolder_D499()
    {
        // Arrange
        var id = Guid.NewGuid();
        var fileName = $"20300101000000000_0000000000_{id:D}.json";
        WriteChannelFile($"failed/{fileName}", """{"schemaVersion":2}"""); // the version 2 is newer than the code

        // Act
        var history = await Store.For(TenantKey.None).GetAsync(id, Ct);

        // Assert
        var message = Assert.IsType<string>(history.Failure?.Message);
        Assert.Equal(FailureTypes.UnsupportedVersion, history.Failure?.Type);
        Assert.Contains($"outbox/^test/failed/{fileName}", message, StringComparison.Ordinal);
        Assert.DoesNotContain(Store.RootPath, message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task QueryAsync_MessageFileThatAnotherProcessHoldsWithNoSharing_SkipsItAndGivesTheOtherMessage_D385()
    {
        // Arrange
        var held = await AddAsync(AMessage(T1));
        var free = await AddAsync(AMessage(T1));
        await using var holder = StoreFolders.HoldMessageFile(Store.RootPath, "outbox", held.Delivery.Id, FileShare.None);

        // Act
        var page = await TenantStore(T1).QueryAsync(new OutboxQuery(), Ct);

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
        await using var holder = StoreFolders.HoldMessageFile(Store.RootPath, "outbox", held.Delivery.Id, FileShare.Read | FileShare.Delete);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal([free.Delivery.Id], result.Value.Messages.Select(static message => message.Delivery.Id));
    }

    [Fact]
    public async Task AddAsync_UnknownDeliveryStatus_ThrowsArgumentOutOfRangeExceptionAndWritesNoFile_D385()
    {
        // Arrange
        var valid = AMessage(T1);
        var message = valid with { Delivery = valid.Delivery with { Status = (DeliveryStatus)99 } }; // a status with no folder

        // Act
        var exception = await Record.ExceptionAsync(() => TenantStore(T1).AddAsync([message], Ct).AsTask());

        // Assert
        Assert.Equal((typeof(ArgumentOutOfRangeException), 0), (exception?.GetType(), FilesUnder(Store.RootPath)));
    }

    [Fact]
    public async Task QueryAsync_FileThatIsNotJson_SkipsItAndGivesTheReadableMessages()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage();
        await Store.For(TenantKey.None).AddAsync([message], Ct);
        WriteChannelFile($"failed/20300101000000000_0000000000_{Guid.NewGuid():D}.json", "not json");

        // Act
        var page = await Store.For(TenantKey.None).QueryAsync(new OutboxQuery(), Ct);

        // Assert
        Assert.Equal([message.Delivery.Id], page.Value.Items.Select(static summary => summary.Delivery.Id));
    }

    [Fact]
    public async Task GetChannelStatesAsync_GoldenSampleOfVersion1_GivesTheSampleRow()
    {
        // Arrange
        WriteChannelFile(Path.Combine("states", "0000000003.json"), ReadSample("ChannelState.v1.json"));

        // Act
        var rows = await Store.GetChannelStatesAsync(DateTime.MinValue, Ct);

        // Assert
        Assert.Equal([TheRowOfTheSample()], rows.Value);
    }

    [Fact]
    public async Task GetChannelStatesAsync_GoldenSampleWithNoSchemaVersion_GivesTheSampleRow_D376()
    {
        // Arrange
        var sample = JsonNode.Parse(ReadSample("ChannelState.v1.json"))!.AsObject();
        sample.Remove("schemaVersion"); // a file of the version 0.15.0
        WriteChannelFile(Path.Combine("states", "0000000003.json"), sample.ToJsonString());

        // Act
        var rows = await Store.GetChannelStatesAsync(DateTime.MinValue, Ct);

        // Assert
        Assert.Equal([TheRowOfTheSample()], rows.Value);
    }

    [Fact]
    public async Task GetChannelStatesAsync_StateFileOfANewerSchemaVersion_GivesUnsupportedVersion_D376()
    {
        // Arrange
        var sample = JsonNode.Parse(ReadSample("ChannelState.v1.json"))!.AsObject();
        sample["schemaVersion"] = 2; // newer than the code
        WriteChannelFile(Path.Combine("states", "0000000003.json"), sample.ToJsonString());

        // Act
        var rows = await Store.GetChannelStatesAsync(DateTime.MinValue, Ct);

        // Assert
        Assert.Equal(FailureTypes.UnsupportedVersion, rows.Failure?.Type);
    }

    [Fact]
    public async Task Serialize_ChannelStateOfTheGoldenSample_GivesTheSameJson()
    {
        // Arrange
        await Store.SetChannelDownAsync(new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Errors,
            SinceUtc = Now,
            NextCheckAtUtc = Now.AddSeconds(30),
            ErrorCode = 503,
            ErrorName = "Unavailable",
            Note = null,
        }, Ct);
        await Store.SetChannelUpAsync(TestChannel.Id, ChannelDownReason.Errors, Now.AddMinutes(10), Ct);
        Time.Advance(TimeSpan.FromHours(1));

        // Act
        await Store.SetChannelDownAsync(ADownOfAPerson(), Ct);

        // Assert
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse(ReadSample("ChannelState.v1.json")),
            JsonNode.Parse(File.ReadAllText(Path.Combine(Store.RootPath, "outbox", "^test", "states", "0000000003.json")))));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    public async Task GetChannelStatesAsync_StateFileThatTheCodeCannotRead_ReturnsSerializationFailed(string text)
    {
        // Arrange
        WriteChannelFile(_firstStateFile, text);

        // Act
        var rows = await Store.GetChannelStatesAsync(DateTime.MinValue, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, rows.Failure?.Type);
    }

    [Fact]
    public async Task SetChannelDownAsync_VersionThatAnotherProcessCreatedFirst_KeepsItsFileAndAddsTheNextVersion()
    {
        // Arrange
        var second = new FileSystemOutboxStore(Store.RootPath, new MsgHatchJson(TestContentTypes.ARegistry()));
        await second.SetChannelDownAsync(ADownOfAPerson(), Ct);
        await second.SetChannelUpAsync(TestChannel.Id, reason: null, Now, Ct);

        // Act
        var added = await Store.SetChannelDownAsync(ADownOfAPerson(), Ct);

        // Assert
        Assert.Equal(
            (true, "0000000001.json,0000000002.json,0000000003.json"),
            (added.Value, string.Join(',', Directory.GetFiles(Path.Combine(Store.RootPath, "outbox", "^test", "states")).Select(Path.GetFileName).Order(StringComparer.Ordinal))));
    }

    private ChannelState TheRowOfTheSample() =>
        new()
        {
            Channel = TestChannel.Id,
            Version = 3,
            Kind = ChannelStateKind.Down,
            SinceUtc = Now.AddHours(1),
            PreviousKind = ChannelStateKind.Up,
            PreviousDuration = TimeSpan.FromMinutes(50),
            Reason = ChannelDownReason.Operator,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "maintenance",
        };

    private static string ReadSample(string fileName)
    {
        using var stream = typeof(FileSystemOutboxStoreUnitTests).Assembly
            .GetManifestResourceStream($"MsgHatch.Data.FileSystem.Tests.Unit.Samples.{fileName}")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private ChannelDown ADownOfAPerson() =>
        new()
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = Now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "maintenance",
        };

    private FileStream HoldTheFirstStateFileOpen() =>
        new(Path.Combine(Store.RootPath, "outbox", "^test", _firstStateFile), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    /// <summary>
    /// Holds the first state file as a rename of Windows holds the file that it just named: with delete access, and shared
    /// with the readers. The handle deletes the file when the test ends.
    /// </summary>
    private SafeFileHandle HoldTheFirstStateFileWithDeleteAccess() =>
        File.OpenHandle(
            Path.Combine(Store.RootPath, "outbox", "^test", _firstStateFile), FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, FileOptions.DeleteOnClose);

    private static string NewerVersionOf(OutgoingMessage message) =>
        Encoding.UTF8.GetString(new MsgHatchJson(TestContentTypes.ARegistry()).Serialize(message).Value)
            .Replace("\"contentVersion\":1", "\"contentVersion\":2", StringComparison.Ordinal);

    private void WriteChannelFile(string relativePath, string text)
    {
        var path = Path.Combine(Store.RootPath, "outbox", "^test", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static int FilesUnder(string rootPath, string pattern = "*") =>
        Directory.Exists(rootPath) ? Directory.GetFiles(rootPath, pattern, SearchOption.AllDirectories).Length : 0;

    private string ChannelFolder => Path.Combine(Store.RootPath, "outbox", "^test");

    private string MarkerOf(OutgoingMessage message) =>
        Path.Combine(Store.RootPath, "outbox", "ids", "tenants", "t1", message.Delivery.Id.ToString("D"));

    private async Task<Failure?[]> AddFrom8CallersOfTwoStoreInstancesAsync(OutgoingMessage message)
    {
        IOutboxStore[] stores = [TenantStore(T1), new FileSystemOutboxStore(Store.RootPath, new MsgHatchJson(TestContentTypes.ARegistry())).For(T1)];
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Failure?>[] adds =
        [
            .. Enumerable.Range(0, 8).Select(caller => Task.Run(
                async () =>
                {
                    await start.Task;
                    return await stores[caller % 2].AddAsync([message], Ct);
                },
                Ct)),
        ];
        start.SetResult();
        return await Task.WhenAll(adds);
    }

    private long MarkerLengthOf(OutgoingMessage message) => new FileInfo(MarkerOf(message)).Length;

    private string MessageFileOf(OutgoingMessage message) =>
        StoreFolders.MessageFiles(Store.RootPath, "outbox").Single(path => path.Contains(message.Delivery.Id.ToString("D"), StringComparison.Ordinal));

    private async Task<string> StoredIdsAsync() =>
        string.Join(',', (await TestData.GetStoredAsync(Ct)).Select(static message => message.Delivery.Id));

    [Fact]
    public async Task ClaimDueAsync_NewStoreInstanceOnTheSameStorage_GivesTheClaimCount2()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await ClaimAsync(); // the first instance claims, and ends with no record and no release, as a process that stops
        Time.Advance(TimeSpan.FromSeconds(31));
        var second = new FileSystemOutboxStore(Store.RootPath, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var claimed = await second.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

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
            (count, other.Delivery.Id, Path.Combine("outbox", "^test", "failed")),
            (count, Assert.Single(result.Value.Messages).Delivery.Id, StoreFolders.RelativeFolderOf(Store.RootPath, MessageFileOf(unreadable))));
    }
}
