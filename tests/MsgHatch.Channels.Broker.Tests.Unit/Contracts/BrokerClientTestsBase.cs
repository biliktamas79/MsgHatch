using MsgHatch.Channels.Broker.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Broker.Tests.Unit.Contracts;

/// <summary>
/// The use cases of <see cref="IBrokerClient"/> (section 4.6, D134). Each broker client gets them with one subclass that
/// builds the client and its driver.
/// </summary>
/// <typeparam name="TClient">The broker client.</typeparam>
public abstract class BrokerClientTestsBase<TClient>(TClient client, IBrokerClientTestDriver driver)
    where TClient : class, IBrokerClient
{
    protected TClient Client { get; } = client;

    protected IBrokerClientTestDriver Driver { get; } = driver;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PublishAsync_LibraryAcceptsTheMessage_ReturnsTheReceiptOfTheClient()
    {
        // Arrange
        var receipt = Driver.Accepts();

        // Act
        var result = await Client.PublishAsync(APublish(), Ct);

        // Assert
        Assert.Equal(receipt, result.Value);
    }

    [Fact]
    public async Task PublishAsync_Payload_GivesThePayloadWithItsRunTimeTypeToTheLibrary()
    {
        // Arrange
        Driver.Accepts();
        var payload = new TestPayload("text");

        // Act
        await Client.PublishAsync(APublish(payload: payload), Ct);

        // Assert
        Assert.Equal(payload, Driver.Published().Payload);
    }

    [Fact]
    public async Task PublishAsync_Headers_GivesEachHeaderToTheLibrary()
    {
        // Arrange
        const string idHeader = "msghatch-id";
        const string id = "id-1";
        const string sourceHeader = "x-source";
        const string source = "orders";
        Driver.Accepts();
        var headers = new Dictionary<string, string> { [idHeader] = id, [sourceHeader] = source };

        // Act
        await Client.PublishAsync(APublish(headers: headers), Ct);

        // Assert
        Assert.Equal(
            [new KeyValuePair<string, string?>(idHeader, id), new KeyValuePair<string, string?>(sourceHeader, source)],
            Driver.Published().Headers.OrderBy(static header => header.Key, StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(BrokerClientTestRows.TenantRows), MemberType = typeof(BrokerClientTestRows))]
    public async Task PublishAsync_Tenant_GivesTheTenantIdToTheLibrary(string row, string? tenant)
    {
        // Arrange
        Driver.Accepts();

        // Act
        await Client.PublishAsync(APublish(tenant: tenant is null ? null : new TenantId(tenant)), Ct);

        // Assert
        Assert.Equal((row, tenant), (row, Driver.Published().Tenant));
    }

    [Fact]
    public async Task PublishAsync_LibraryGivesATransientError_ReturnsTheErrorAsAValue()
    {
        // Arrange
        Driver.Fails(FailureTypes.Unavailable);

        // Act
        var result = await Client.PublishAsync(APublish(), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task PublishAsync_LibraryGivesAPermanentError_ReturnsTheErrorAsAValue()
    {
        // Arrange
        Driver.Fails(FailureTypes.Rejected);

        // Act
        var result = await Client.PublishAsync(APublish(), Ct);

        // Assert
        Assert.Equal(FailureTypes.Rejected, result.Failure?.Type);
    }

    [Fact]
    public async Task PublishAsync_CancelledToken_ReturnsOperationCancelled()
    {
        // Arrange
        Driver.WaitsUntilCancelled();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await stop.CancelAsync();

        // Act
        var result = await Client.PublishAsync(APublish(), stop.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, result.Failure?.Type);
    }

    protected static BrokerPublish APublish(object? payload = null, TenantId? tenant = null, IReadOnlyDictionary<string, string>? headers = null)
    {
        payload ??= new TestPayload("text");
        return new()
        {
            MessageId = Guid.NewGuid(),
            Tenant = tenant,
            ContentType = BrokerMessages.ContentType,
            Payload = payload,
            PayloadJson = BrokerTestJsonContext.Default.Options.GetTypeInfo(payload.GetType()),
            Headers = headers ?? HeadersOfTheTransport(tenant),
        };
    }

    private static Dictionary<string, string> HeadersOfTheTransport(TenantId? tenant) =>
        tenant is { } value
            ? new() { ["msghatch-id"] = "id-1", ["msghatch-tenant"] = value.Value }
            : new() { ["msghatch-id"] = "id-1" };
}
