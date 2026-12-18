using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Smtp.DependencyInjection;
using MsgHatch.Channels.Email.Smtp.Tests.Unit.TestTypes;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using OptionsFailures = MsgHatch.Tests.Unit.TestTypes.OptionsFailures;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Smtp.Tests.Unit.DependencyInjection;

/// <summary><c>UseSmtp</c> alone registers all parts of the package (section 4.7, D60), with the options of the section <c>{root}:Smtp</c>.</summary>
public sealed class SmtpExtensionsUnitTests : IAsyncDisposable
{
    private readonly FakeSmtpServer _server = new(offersAuth: false);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<SmtpTls, int> DefaultPortRows => new()
    {
        { SmtpTls.StartTls, 587 },
        { SmtpTls.Implicit, 465 },
        { SmtpTls.None, 25 },
    };

    public static TheoryData<string, string?, string?, string[]> TokenSourceLoginRows => new()
    {
        { "a password with a token source", "shop", "secret", [nameof(SmtpOptions.Password)] },
        { "no user name with a token source", null, null, [nameof(SmtpOptions.UserName)] },
    };

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task UseSmtp_ConfigSectionPath_BindsTheOptionsUnderTheRoot()
    {
        // Arrange
        const string host = "smtp.root.example";
        const string senderEmail = "root@example.com";
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:Smtp:Host"] = host,
            ["Messaging:Smtp:SenderEmail"] = senderEmail,
            ["MsgHatch:Smtp:SenderName"] = "Default",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseSmtp();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>().Value;

        // Assert
        Assert.Equal((host, senderEmail, (string?)null), (options.Host, options.SenderEmail, options.SenderName));
    }

    [Fact]
    public async Task UseSmtp_ValueInCodeAndInTheConfiguration_UsesTheValueOfTheCode()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["MsgHatch:Smtp:Host"] = "smtp.config.example",
            ["MsgHatch:Smtp:SenderEmail"] = "config@example.com",
        });
        services.AddMsgHatch().UseSmtp(static o => o.Host = "smtp.code.example");
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>().Value;

        // Assert
        Assert.Equal(("smtp.code.example", "config@example.com"), (options.Host, options.SenderEmail));
    }

    [Theory]
    [MemberData(nameof(DefaultPortRows))]
    public async Task UseSmtp_NoPort_GivesTheDefaultPortOfTheTls_D404(SmtpTls tls, int expected)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseSmtp(o => { o.Host = "smtp.example.com"; o.SenderEmail = "noreply@example.com"; o.Tls = tls; });
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>().Value;

        // Assert
        Assert.Equal(expected, options.Port);
    }

    [Fact]
    public async Task UseSmtp_PortInTheConfiguration_KeepsThePort()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:Smtp:Port"] = "2525" });
        services.AddMsgHatch().UseSmtp(static o => { o.Host = "smtp.example.com"; o.SenderEmail = "noreply@example.com"; });
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>().Value;

        // Assert
        Assert.Equal(2525, options.Port);
    }

    [Fact]
    public async Task UseSmtp_Alone_SendsThroughTheLoggingWrapperAroundTheSmtpClient()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseSmtp(o => Configure(o, _server));
        await using var provider = services.Build();
        var client = provider.GetRequiredService<IEmailClient>();

        // Act
        await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.IsNotType<SmtpEmailClient>(client);
        Assert.Single(provider.LogRecords(), static record => record.Id.Id == 2004);
        Assert.Single(Assert.Single(_server.Sessions).Data);
    }

    [Fact]
    public async Task UseSmtp_Alone_RegistersTheTransportOfTheEmailChannel()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseSmtp(o => Configure(o, _server));
        await using var provider = services.Build();

        // Act
        var transport = Assert.Single(provider.GetServices<ITransport>());

        // Assert
        Assert.Equal(EmailChannel.Id, transport.Channel);
    }

    [Fact]
    public async Task UseSmtp_DisposeAsyncOfTheProvider_ClosesTheIdleConnectionWithQuit_D406()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseSmtp(o => Configure(o, _server));
        var provider = services.Build();
        await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Act
        await provider.DisposeAsync();

        // Assert
        Assert.True(Assert.Single(_server.Sessions).Quit);
    }

    [Fact]
    public async Task UseSmtp_DisposeOfTheProvider_ClosesTheIdleConnectionWithQuitAndNoException_D406()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseSmtp(o => Configure(o, _server));
        var provider = services.Build();
        await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Act
        var exception = Record.Exception(provider.Dispose);

        // Assert
        Assert.Equal(((Exception?)null, true), (exception, Assert.Single(_server.Sessions).Quit));
    }

    [Fact]
    public async Task Validate_NoHost_ThrowsOptionsValidationExceptionForTheHost()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseSmtp(static o => o.SenderEmail = "noreply@example.com"); // no host
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var validation = Assert.IsType<OptionsValidationException>(exception);
        var failure = Assert.Single(validation.Failures);
        Assert.Equal((typeof(SmtpOptions), nameof(SmtpOptions.Host)), (validation.OptionsType, failure[..failure.IndexOf(':', StringComparison.Ordinal)]));
    }

    [Fact]
    public async Task UseSmtp_TokenSource_LogsInWithTheTokenOfTheRegisteredSource_D408()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, offersStartTls: true);
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseSmtp<FixedTokenSource>(o =>
        {
            Configure(o, server);
            o.Tls = SmtpTls.StartTls;
            o.ServerCertificateThumbprint = TestCertificates.ThumbprintOf(certificate);
            o.UserName = "shop";
        });
        await using var provider = services.Build();

        // Act
        await provider.GetRequiredService<IEmailClient>().SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal($"XOAUTH2 user=shop\u0001auth=Bearer {FixedTokenSource.AccessToken}\u0001\u0001", Assert.Single(server.Sessions).Login);
    }

    [Fact]
    public async Task UseSmtp_TokenSourceAndAUserNameWithNoPassword_PassesTheStartupValidation_D408()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseSmtp<FixedTokenSource>(static o => WithServer(o, userName: "shop", password: null));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Null(exception);
    }

    [Theory]
    [MemberData(nameof(TokenSourceLoginRows))]
    public async Task UseSmtp_TokenSourceWithAPasswordOrWithNoUserName_FailsTheStartupValidation_D408(
        string row, string? userName, string? password, string[] expectedFailedProperties)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseSmtp<FixedTokenSource>(o => WithServer(o, userName, password));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var validation = Assert.IsType<OptionsValidationException>(exception);
        Assert.Equal(
            (row, string.Join(',', expectedFailedProperties)),
            (row, string.Join(',', OptionsFailures.FailedProperties(ValidateOptionsResult.Fail(validation.Failures)))));
    }

    private static void WithServer(SmtpOptions options, string? userName, string? password)
    {
        options.Host = "smtp.example.com";
        options.SenderEmail = "noreply@example.com";
        options.UserName = userName;
        options.Password = password;
    }

    private static void Configure(SmtpOptions options, FakeSmtpServer server)
    {
        options.Host = "127.0.0.1";
        options.Port = server.Port;
        options.Tls = SmtpTls.None;
        options.SenderEmail = "noreply@example.com";
    }
}
