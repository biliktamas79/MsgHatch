using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Channels.Email.Resend.DependencyInjection;
using MsgHatch.Channels.Email.Resend.Tests.Unit.TestTypes;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using ResendConflictClassifier = MsgHatch.Tests.Unit.TestTypes.ConflictClassifier<MsgHatch.Channels.Email.Resend.ResendEmailClient>;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Resend.Tests.Unit.DependencyInjection;

/// <summary>
/// <c>UseResend</c> alone registers all parts of the package (section 4.7, D60). Each test puts <see cref="FakeResendApi"/>
/// under the HTTP client of the package, so no request leaves the process.
/// </summary>
public sealed class ResendExtensionsUnitTests : IDisposable
{
    private const string _apiKey = "re_test_123";
    private const string _senderEmail = "noreply@example.com";

    private readonly FakeResendApi _api = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string?, string?, string> MissingOptionRows => new()
    {
        { null, _senderEmail, nameof(ResendOptions.ApiKey) },
        { _apiKey, null, nameof(ResendOptions.SenderEmail) },
    };

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task UseResend_ConfigSectionPath_BindsTheOptionsUnderTheRoot()
    {
        // Arrange
        const string apiKey = "re_root";
        const string senderEmail = "root@example.com";
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:Resend:ApiKey"] = apiKey,
            ["Messaging:Resend:SenderEmail"] = senderEmail,
            ["MsgHatch:Resend:SenderName"] = "Default",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseResend();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<ResendOptions>>().Value;

        // Assert
        Assert.Equal((apiKey, senderEmail, (string?)null), (options.ApiKey, options.SenderEmail, options.SenderName));
    }

    [Fact]
    public async Task UseResend_Alone_ResolvesTheEmailClientAsTheLoggingWrapperAroundTheResendClient()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseResend(static o => { o.ApiKey = _apiKey; o.SenderEmail = _senderEmail; });
        await using var provider = WithTheFakeApi(services).Build();
        var client = provider.GetRequiredService<IEmailClient>();

        // Act
        await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.IsNotType<ResendEmailClient>(client);
        Assert.Single(provider.LogRecords(), static record => record.Id.Id == 2004);
        Assert.Single(_api.Requests);
    }

    [Fact]
    public async Task UseResend_ExceptionClassifierOfTheClient_GivesItsErrorType()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseResend(static o => { o.ApiKey = _apiKey; o.SenderEmail = _senderEmail; })
            .AddExceptionClassifier<ResendEmailClient, ResendConflictClassifier>();
        await using var provider = WithTheFakeApi(services).Build();
        _api.Throws(new HttpRequestException());

        // Act
        var result = await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Conflict, result.Failure?.Type);
    }

    [Fact]
    public async Task UseResend_Alone_RegistersTheTransportOfTheEmailChannel()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseResend(static o => { o.ApiKey = _apiKey; o.SenderEmail = _senderEmail; });
        await using var provider = WithTheFakeApi(services).Build();

        // Act
        var transport = Assert.Single(provider.GetServices<ITransport>());

        // Assert
        Assert.Equal(EmailChannel.Id, transport.Channel);
    }

    [Fact]
    public async Task UseResend_OptionsInTheConfiguration_SendsWithTheApiKeyAndFromTheSenderOfTheConfiguration()
    {
        // Arrange
        const string apiKey = "re_config";
        const string senderEmail = "config@example.com";
        var configuration = new Dictionary<string, string?> { ["MsgHatch:Resend:ApiKey"] = apiKey, ["MsgHatch:Resend:SenderEmail"] = senderEmail };
        var services = TestHost.CreateServices(configuration: configuration);
        services.AddMsgHatch().UseResend();
        await using var provider = WithTheFakeApi(services).Build();

        // Act
        await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        var request = Assert.Single(_api.Requests);
        Assert.Equal(
            ($"Bearer {apiKey}", senderEmail),
            (request.Header("Authorization"), request.Json?["from"]?.GetValue<string>()));
    }

    [Fact]
    public async Task UseResend_SenderEmailInCodeAndInTheConfiguration_SendsFromTheAddressOfTheCode()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:Resend:SenderEmail"] = "config@example.com" });
        services.AddMsgHatch().UseResend(static o => { o.ApiKey = _apiKey; o.SenderEmail = _senderEmail; });
        await using var provider = WithTheFakeApi(services).Build();

        // Act
        await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(_senderEmail, Assert.Single(_api.Requests).Json?["from"]?.GetValue<string>());
    }

    [Theory]
    [MemberData(nameof(MissingOptionRows))]
    public async Task Validate_MissingRequiredOption_ThrowsOptionsValidationExceptionForThatOption(string? apiKey, string? senderEmail, string expectedProperty)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseResend(o => { o.ApiKey = apiKey!; o.SenderEmail = senderEmail!; });
        await using var provider = WithTheFakeApi(services).Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var validation = Assert.IsType<OptionsValidationException>(exception);
        var failure = Assert.Single(validation.Failures);
        Assert.Equal((typeof(ResendOptions), expectedProperty), (validation.OptionsType, failure[..failure.IndexOf(':', StringComparison.Ordinal)]));
    }

    [Theory]
    [InlineData(null, 30)]
    [InlineData("00:02:00", 120)]
    public async Task UseResend_Timeout_SetsTheTimeoutOfTheNamedClient(string? configured, int expectedSeconds)
    {
        // Arrange
        var configuration = new Dictionary<string, string?> { ["MsgHatch:Resend:Timeout"] = configured };
        var services = TestHost.CreateServices(configuration: configuration);
        services.AddMsgHatch().UseResend(static o => { o.ApiKey = _apiKey; o.SenderEmail = _senderEmail; });
        await using var provider = services.Build();

        // Act
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ResendEmailClient.HttpClientName);

        // Assert
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), client.Timeout);
    }

    private IServiceCollection WithTheFakeApi(IServiceCollection services)
    {
        services.AddHttpClient(ResendEmailClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _api);
        return services;
    }
}
