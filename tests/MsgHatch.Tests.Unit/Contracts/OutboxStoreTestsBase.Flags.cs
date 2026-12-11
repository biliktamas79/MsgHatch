using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Contracts;

public abstract partial class OutboxStoreTestsBase<TStore>
{
    /// <summary>A bit that no member of <see cref="MessageFlags"/> has yet, as a later flag sets it (D375).</summary>
    private const MessageFlags _laterFlag = (MessageFlags)2;

    [Fact]
    public async Task AddAsync_FlagsWithTheBitOfALaterFlag_KeepsEachBit_D375()
    {
        // Arrange
        var message = AMessage(T1, flags: MessageFlags.Test | _laterFlag);

        // Act
        await TenantStore(T1).AddAsync([message], Ct);

        // Assert
        Assert.Equal([message], await TestData.GetStoredAsync(Ct));
    }

    [Fact]
    public async Task QueryAsync_IncludeTestFalse_LeavesOutEachMessageWithTheTestBit_D375()
    {
        // Arrange
        var real = await AddAsync(AMessage(T1));
        var later = await AddAsync(AMessage(T1, flags: _laterFlag));
        await AddAsync(AMessage(T1, flags: MessageFlags.Test | _laterFlag));

        // Act
        var page = await TenantStore(T1).QueryAsync(new OutboxQuery { IncludeTest = false }, Ct);

        // Assert
        Assert.Equal(
            new[] { real.Delivery.Id, later.Delivery.Id }.Order(),
            page.Value.Items.Select(static summary => summary.Delivery.Id).Order());
    }

    [Fact]
    public async Task CountAsync_TestBitWithTheBitOfALaterFlag_CountsTheMessageAsTest_D375()
    {
        // Arrange
        var due = Now.AddMinutes(1);
        await AddAsync(AMessage(T1, flags: MessageFlags.Test | _laterFlag, nextTryAtUtc: due));

        // Act
        var counts = await ChannelStates.CountAsync(new TrafficQuery { IncludeTest = true }, Ct);

        // Assert
        Assert.Equal([new MessageCount
        {
            Type = _type,
            Channel = TestChannel.Id,
            Status = DeliveryStatus.Pending,
            Test = true,
            Count = 1,
            OldestDueAtUtc = due,
        }], counts.Value);
    }

    [Fact]
    public async Task DeleteTestDataAsync_TestBitWithTheBitOfALaterFlag_DeletesOnlyTheMessagesWithTheTestBit_D375()
    {
        // Arrange
        var later = await AddAsync(AMessage(T1, flags: _laterFlag));
        await AddAsync(AMessage(T1, flags: MessageFlags.Test | _laterFlag));

        // Act
        var deleted = await Housekeeping.DeleteTestDataAsync(Ct);

        // Assert
        Assert.Equal(1, deleted.Value);
        Assert.Equal([later], await TestData.GetStoredAsync(Ct));
    }
}
