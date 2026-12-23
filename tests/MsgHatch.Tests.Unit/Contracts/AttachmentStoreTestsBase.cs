using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Tests.Unit.Contracts;

/// <summary>
/// The use cases of <see cref="IAttachmentStore"/> (section 4.10, D605, D608, D615, D616). Each implementation gets them
/// with one subclass that only builds the store with the clock of the test, and the storage that the base deletes after
/// each test.
/// </summary>
/// <typeparam name="TStore">The store.</typeparam>
public abstract partial class AttachmentStoreTestsBase<TStore>(TStore store, FakeTimeProvider time, IAsyncDisposable? storage = null) : IAsyncLifetime
    where TStore : class, IAttachmentStore
{
    protected static readonly DateTime Day1 = new(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    protected TStore Store { get; } = store;

    /// <summary>The clock of the store, which gives the write time of a static version.</summary>
    protected FakeTimeProvider Time { get; } = time;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected static ReadOnlyMemory<byte> Abc => "abc"u8.ToArray();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return storage?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    [Theory]
    [MemberData(nameof(AttachmentStoreTestRows.KeyRows), MemberType = typeof(AttachmentStoreTestRows))]
    public async Task SaveAsync_TenantOrNoTenant_GivesTheDayTheTenantFolderAndTheHash_D605(string row, string? tenant, string expected)
    {
        // Arrange
        TenantId? tenantId = tenant is null ? null : new TenantId(tenant);

        // Act
        var key = await Store.SaveAsync(Day1, tenantId, Abc, Ct);

        // Assert
        Assert.Equal((row, expected), (row, key.Value));
    }

    [Theory]
    [MemberData(nameof(AttachmentStoreTestRows.DayRows), MemberType = typeof(AttachmentStoreTestRows))]
    public async Task SaveAsync_TimeAtTheEndOfADay_GivesTheUtcDayOfTheTime_D605(string row, DateTime createdAtUtc, string expected)
    {
        // Act
        var key = await Store.SaveAsync(createdAtUtc, null, Abc, Ct);

        // Assert
        Assert.Equal((row, expected), (row, key.Value));
    }

    [Fact]
    public async Task SaveAsync_SameBytesInTwoArrays_GivesOneKey()
    {
        // Arrange
        var first = await Store.SaveAsync(Day1, null, "abc"u8.ToArray(), Ct);

        // Act
        var second = await Store.SaveAsync(Day1, null, "abc"u8.ToArray(), Ct);

        // Assert
        Assert.Equal(first.Value, second.Value);
    }

    [Fact]
    public async Task OpenReadAsync_SavedKey_GivesTheBytes()
    {
        // Arrange
        var key = (await Store.SaveAsync(Day1, new TenantId("acme"), Abc, Ct)).Value;

        // Act
        var stream = await Store.OpenReadAsync(key, Ct);

        // Assert
        Assert.Equal("abc"u8.ToArray(), await BytesOfAsync(stream.Value));
    }

    [Theory]
    [MemberData(nameof(AttachmentStoreTestRows.KeyRows), MemberType = typeof(AttachmentStoreTestRows))]
    public async Task OpenReadAsync_KeyOfTheSaveOfATenant_GivesTheBytes_D605(string row, string? tenant, string key)
    {
        // Arrange
        await Store.SaveAsync(Day1, tenant is null ? null : new TenantId(tenant), Abc, Ct);

        // Act
        var stream = await Store.OpenReadAsync(key, Ct);

        // Assert
        Assert.Equal((row, null), (row, stream.Failure?.Type));
        Assert.Equal("abc"u8.ToArray(), await BytesOfAsync(stream.Value));
    }

    [Theory]
    [MemberData(nameof(AttachmentStoreTestRows.KeyOfAnotherPatternRows), MemberType = typeof(AttachmentStoreTestRows))]
    public async Task OpenReadAsync_KeyOfAnotherPattern_GivesValidationFailed_D605(string row, string key)
    {
        // Act
        var stream = await Store.OpenReadAsync(key, Ct); // the key breaks the pattern of D605

        // Assert
        Assert.Equal((row, FailureTypes.ValidationFailed), (row, stream.Failure?.Type));
    }

    [Fact]
    public async Task OpenReadAsync_KeyOfNoFile_GivesNotFound()
    {
        // Arrange
        await Store.SaveAsync(Day1, null, Abc, Ct);

        // Act
        var stream = await Store.OpenReadAsync($"2030-01-01/no-tenant/{new string('0', 64)}", Ct);

        // Assert
        Assert.Equal(FailureTypes.NotFound, stream.Failure?.Type);
    }

    [Fact]
    public async Task PurgeAsync_DaysAroundTheCutoff_DeletesEachDayThatEndsAtOrBeforeTheCutoff_D608()
    {
        // Arrange
        var day1 = (await Store.SaveAsync(Day1, null, Abc, Ct)).Value;
        var day2 = (await Store.SaveAsync(Day1.AddDays(1), null, Abc, Ct)).Value;
        var day2OfATenant = (await Store.SaveAsync(Day1.AddDays(1), new TenantId("acme"), Abc, Ct)).Value;
        var day3 = (await Store.SaveAsync(Day1.AddDays(2), null, Abc, Ct)).Value;
        var cutoff = new DateTime(2030, 1, 3, 0, 0, 0, DateTimeKind.Utc); // the end of day 2

        // Act
        var deleted = await Store.PurgeAsync(cutoff, Ct);

        // Assert
        Assert.Equal(
            (2, FailureTypes.NotFound, FailureTypes.NotFound, FailureTypes.NotFound, (FailureType?)null),
            (deleted.Value.Days, await ErrorTypeOfAsync(day1), await ErrorTypeOfAsync(day2), await ErrorTypeOfAsync(day2OfATenant), await ErrorTypeOfAsync(day3)));
    }

    [Fact]
    public async Task PurgeAsync_CutoffOneTickBeforeTheEndOfTheDay_KeepsTheDay_D608()
    {
        // Arrange
        var key = (await Store.SaveAsync(Day1, null, Abc, Ct)).Value;
        var cutoff = new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc).AddTicks(-1);

        // Act
        var deleted = await Store.PurgeAsync(cutoff, Ct);

        // Assert
        Assert.Equal((0, (FailureType?)null), (deleted.Value.Days, await ErrorTypeOfAsync(key)));
    }

    [Fact]
    public async Task PurgeAsync_LastDayOfTheCalendar_KeepsTheDay_D608()
    {
        // Arrange
        var key = (await Store.SaveAsync(new DateTime(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc), null, Abc, Ct)).Value; // no DateTime is the end of this day

        // Act
        var deleted = await Store.PurgeAsync(Day1, Ct);

        // Assert
        Assert.Equal((0, (FailureType?)null), (deleted.Value.Days, await ErrorTypeOfAsync(key)));
    }

    [Fact]
    public async Task PurgeAsync_NoFile_GivesZero()
    {
        // Act
        var deleted = await Store.PurgeAsync(Day1, Ct);

        // Assert
        Assert.Equal(new DeletedAttachments(0, 0), deleted.Value);
    }

    protected static async Task<byte[]> BytesOfAsync(Stream stream)
    {
        await using (stream)
        {
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, Ct);
            return copy.ToArray();
        }
    }

    /// <summary>The error type of an open of a key, or null when the file exists. It disposes the stream.</summary>
    protected async Task<FailureType?> ErrorTypeOfAsync(string key)
    {
        var stream = await Store.OpenReadAsync(key, Ct);
        if (stream.IsSuccess)
        {
            await stream.Value.DisposeAsync();
        }

        return stream.Failure?.Type;
    }
}
