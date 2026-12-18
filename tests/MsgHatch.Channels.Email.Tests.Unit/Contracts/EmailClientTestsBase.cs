using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Tests.Unit.Contracts;

/// <summary>
/// The use cases of <see cref="IEmailClient"/> (section 4.6). Each email client gets them with one subclass that builds
/// the client and its driver.
/// </summary>
/// <typeparam name="TClient">The email client.</typeparam>
public abstract class EmailClientTestsBase<TClient>(TClient client, IEmailClientTestDriver driver)
    where TClient : class, IEmailClient
{
    protected TClient Client { get; } = client;

    protected IEmailClientTestDriver Driver { get; } = driver;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SendAsync_ProviderAcceptsTheEmail_ReturnsTheMessageIdOfTheProviderInTheReceipt()
    {
        // Arrange
        const string providerMessageId = "provider-7";
        Driver.Accepts(providerMessageId);

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(providerMessageId, result.Value.ProviderMessageId);
    }

    [Fact]
    public async Task SendAsync_ProviderGivesATransientError_ReturnsTheErrorAsAValue()
    {
        // Arrange
        Driver.Fails(FailureTypes.Unavailable);

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task SendAsync_ProviderGivesAPermanentError_ReturnsTheErrorAsAValue()
    {
        // Arrange
        Driver.Fails(FailureTypes.Rejected);

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Rejected, result.Failure?.Type);
    }

    [Fact]
    public async Task SendAsync_CancelledToken_ReturnsOperationCancelled()
    {
        // Arrange
        Driver.WaitsUntilCancelled();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await stop.CancelAsync();

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], stop.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, result.Failure?.Type);
    }

    [Fact]
    public async Task CheckHealthAsync_ProviderCanSend_ReturnsNull()
    {
        // Arrange
        Driver.CanSend();

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        Assert.Null(error);
    }

    [Fact]
    public async Task CheckHealthAsync_ProviderCannotSend_ReturnsUnavailable()
    {
        // Arrange
        Driver.CannotSend();

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }
}
