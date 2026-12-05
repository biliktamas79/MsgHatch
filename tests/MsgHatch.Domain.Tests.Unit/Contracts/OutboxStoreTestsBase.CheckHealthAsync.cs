namespace MsgHatch.Domain.Tests.Unit.Contracts;

public abstract partial class OutboxStoreTestsBase<TStore>
{
    [Fact]
    public async Task CheckHealthAsync_StoreThatStoredAMessage_GivesNoError()
    {
        // Arrange
        await AddAsync(AMessage(T1));

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Null(error);
    }

    [Fact]
    public async Task CheckHealthAsync_MessagesOfTwoTenants_ChangesNoMessage()
    {
        // Arrange
        var ofT1 = await AddAsync(AMessage(T1));
        var ofT2 = await AddAsync(AMessage(T2));

        // Act
        await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal([ofT1, ofT2], await TestData.GetStoredAsync(Ct));
    }
}
