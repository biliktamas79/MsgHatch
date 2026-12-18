using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Health;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Templates;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using NSubstitute;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using OptionsFailures = MsgHatch.Tests.Unit.TestTypes.OptionsFailures;
using HealthReports = MsgHatch.Tests.Unit.TestTypes.HealthReports;

namespace MsgHatch.Channels.Email.Tests.Unit.DependencyInjection;

/// <summary>The setup methods of the email package (section 4.7), and its startup validation rules.</summary>
public sealed partial class EmailExtensionsUnitTests(TemplateFolder folder) : IClassFixture<TemplateFolder>
{
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));

    private static readonly ITemplateEngineFactory _anotherEngine =
        new TestEngineFactory(static (services, _) => ActivatorUtilities.CreateInstance<KeyCapturingEngine>(services));

    public static TheoryData<string, Action<MsgHatchBuilder>> OneEngineRows => new()
    {
        { "two placeholder registrations", static builder => TwoOrderEmails(builder, static p => p.AsEmail("OrderEmail"), static p => p.AsEmail("OtherEmail")) },
        { "one engine factory two times", static builder => TwoOrderEmails(builder, static p => p.AsEmail("OrderEmail", _anotherEngine), static p => p.AsEmail("OtherEmail", _anotherEngine)) },
    };

    public static TheoryData<string, Action<MsgHatchBuilder>> TwoEngineRows => new()
    {
        { "the placeholder engine and another engine", static builder => TwoOrderEmails(builder, static p => p.AsEmail("OrderEmail"), static p => p.AsEmail("OtherEmail", _anotherEngine)) },
        {
            "two engine factories",
            static builder => TwoOrderEmails(
                builder,
                static p => p.AsEmail("OrderEmail", _anotherEngine),
                static p => p.AsEmail("OtherEmail", new TestEngineFactory(static (services, _) => ActivatorUtilities.CreateInstance<KeyCapturingEngine>(services))))
        },
    };

    public static TheoryData<string, Action<MsgHatchBuilder>> TwoSelectionRows => new()
    {
        { "two shared stores", static builder => builder.UseTestTemplates().UseTemplateStore<EmptyTemplateStore>() },
        { "two tenant stores", static builder => builder.UseTenantTemplateStore<KeyCapturingTemplateStore>().UseTenantTemplateStore<KeyCapturingTemplateStore>() },
    };

    public static TheoryData<string, Action<MsgHatchBuilder>> TemplateStoreRows => new()
    {
        { "a shared store", static builder => builder.UseTestTemplates() },
        { "a tenant store", static builder => builder.UseTenantTemplateStore<KeyCapturingTemplateStore>() },
        { "a shared and a tenant store", static builder => builder.UseTestTemplates().UseTenantTemplateStore<KeyCapturingTemplateStore>() },
    };

    public static TheoryData<string, Dictionary<string, string?>, Action<EmailSenderOptions>?, string?, string?> SenderRows => new()
    {
        { "no section", [], null, null, null },
        {
            "the section of all registrations",
            new() { ["MsgHatch:EmailSender:From"] = "All <all@example.com>", ["MsgHatch:EmailSender:ReplyTo"] = "reply-all@example.com" },
            null, "All <all@example.com>", "reply-all@example.com"
        },
        {
            "the section of the registration over the section of all registrations",
            new() { ["MsgHatch:EmailSender:From"] = "all@example.com", ["MsgHatch:EmailSender:ReplyTo"] = "reply-all@example.com", ["MsgHatch:EmailSender:OrderEmail:From"] = "Orders <orders@example.com>" },
            null, "Orders <orders@example.com>", "reply-all@example.com"
        },
        {
            "the section of another registration",
            new() { ["MsgHatch:EmailSender:From"] = "all@example.com", ["MsgHatch:EmailSender:OtherEmail:From"] = "other@example.com" },
            null, "all@example.com", null
        },
        {
            "the sender action over both sections",
            new() { ["MsgHatch:EmailSender:From"] = "all@example.com", ["MsgHatch:EmailSender:OrderEmail:From"] = "orders@example.com", ["MsgHatch:EmailSender:OrderEmail:ReplyTo"] = "reply-orders@example.com" },
            static o => o.From = "Code <code@example.com>", "Code <code@example.com>", "reply-orders@example.com"
        },
    };

    public static TheoryData<string, bool, bool, ProviderDisposal, int, int> DisposableClientRows => new()
    {
        { "logging on, factory, DisposeAsync", true, false, ProviderDisposal.Async, 0, 1 },
        { "logging on, factory, Dispose", true, false, ProviderDisposal.Sync, 1, 0 },
        { "logging on, type, DisposeAsync", true, true, ProviderDisposal.Async, 0, 1 },
        { "logging on, type, Dispose", true, true, ProviderDisposal.Sync, 1, 0 },
        { "logging off, factory, DisposeAsync", false, false, ProviderDisposal.Async, 0, 1 },
        { "logging off, factory, Dispose", false, false, ProviderDisposal.Sync, 1, 0 },
        { "logging off, type, DisposeAsync", false, true, ProviderDisposal.Async, 0, 1 },
        { "logging off, type, Dispose", false, true, ProviderDisposal.Sync, 1, 0 },
    };

    public static TheoryData<string, bool> LoggingRows => new()
    {
        { "logging on", true },
        { "logging off", false },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AsEmail_Registration_AddsTheContentTypeEmailWithItsName()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates().AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var entries = provider.GetRequiredService<IContentTypeRegistry>().Entries;

        // Assert
        Assert.Equal(
            [("Email:OrderEmail", 1, typeof(OutgoingMessage<EmailMessage>)), ("Settings:Email", 1, typeof(EmailChannelSettings))],
            entries.Where(static entry => entry.ContentType.Contains("Email", StringComparison.Ordinal))
                .Select(static entry => (entry.ContentType, entry.Version, entry.ClrType))
                .OrderBy(static entry => entry.ContentType, StringComparer.Ordinal));
    }

    [Fact]
    public async Task AsEmail_TwoRegistrations_AddTheEmailChannelOneTime()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")))
            .AddMessage("OtherTestEvent", 1, TestJsonContext.Default.OtherTestEvent, static m => m
                .WithRouter<TwoEmailRoutesRouter<OtherTestEvent>>()
                .WithPayload<OrderEmail, OtherOrderLoader>(static p => p.AsEmail("OtherEmail")));
        await using var provider = services.Build();

        // Act
        var channels = provider.GetRequiredService<IMessageRegistry>().Channels;

        // Assert
        Assert.Equal([EmailChannel.Id], channels.Select(static channel => channel.Id));
        Assert.Single(provider.GetRequiredService<IContentTypeRegistry>().Entries, static entry => entry.ContentType == "Settings:Email");
        Assert.Single(provider.GetServices<IChannelSettingsValidator>(), static validator => validator.Channel == EmailChannel.Id);
    }

    [Fact]
    public async Task AsEmail_EngineOfAnotherType_CreatesThatEngineWithTheRequestedKey()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores(enableLogging: false)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", _anotherEngine)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var engine = scope.ServiceProvider.GetRequiredKeyedService<ITemplateEngine<OrderEmail>>(_t1);

        // Assert
        Assert.Equal(_t1, Assert.IsType<KeyCapturingEngine>(engine).Key);
    }

    [Fact]
    public async Task UseTemplateStore_StoreType_CreatesOneSharedStoreOfThatType()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseTemplateStore<EmptyTemplateStore>();
        await using var provider = services.Build();
        var first = provider.GetRequiredService<ITemplateStore>();

        // Act
        var second = provider.GetRequiredService<ITemplateStore>();

        // Assert
        Assert.IsType<EmptyTemplateStore>(first);
        Assert.Same(first, second);
    }

    [Fact]
    public async Task UseTenantTemplateStore_StoreType_CreatesTheStoreOfEachKeyWithItsKey()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseTenantTemplateStore<KeyCapturingTemplateStore>();
        await using var provider = services.Build();

        // Act
        var store = provider.GetRequiredKeyedService<ITemplateStore>(_t1);

        // Assert
        Assert.Equal(_t1, Assert.IsType<KeyCapturingTemplateStore>(store).Key);
    }

    [Fact]
    public async Task UseTenantTemplateStore_KeyThatIsNotATenantKey_ThrowsInvalidOperationException()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantTemplateStore<KeyCapturingTemplateStore>();
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(() => provider.GetKeyedService<ITemplateStore>("t1")); // a text, not a TenantKey

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task UseTenantTemplateStore_StoreTypeWithNoTenantKeyParameter_ThrowsInvalidOperationExceptionAtResolution()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTenantTemplateStore<EmptyTemplateStore>();
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(() => provider.GetRequiredKeyedService<ITemplateStore>(_t1));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task UseTenantTemplateStore_AndASharedStore_TheUnkeyedStoreIsTheSharedStore()
    {
        // Arrange
        var shared = Substitute.For<ITemplateStore>();
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseTenantTemplateStore(static (_, _) => Substitute.For<ITemplateStore>())
            .UseTemplateStore(_ => shared);
        await using var provider = services.Build();

        // Act
        var store = provider.GetRequiredService<ITemplateStore>();

        // Assert
        Assert.Same(shared, store);
    }

    [Fact]
    public async Task UseEmbeddedTemplates_AssemblyAndPrefix_FindsTheTemplatesOfTheResources()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTestTemplates();
        await using var provider = services.Build();

        // Act
        var result = await provider.GetRequiredService<ITemplateStore>().FindAsync(new TemplateLookup(new("TestEvent"), "en", Scope: null, "subject", TemplatePartKind.PlainText), Ct);

        // Assert
        Assert.Equal("Order {{OrderNumber}} shipped", result.Value?.Text);
    }

    [Fact]
    public async Task UseFileTemplates_RootPathFromTheConfiguration_FindsTheTemplatesOfThatFolder()
    {
        // Arrange
        await folder.SeedAsync(Ct);
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:FileTemplates:RootPath"] = folder.Root });
        services.AddMsgHatch().UseFileTemplates();
        await using var provider = services.Build();

        // Act
        var result = await provider.GetRequiredService<ITemplateStore>().FindAsync(new TemplateLookup(new("TestEvent"), "en", Scope: null, "subject", TemplatePartKind.PlainText), Ct);

        // Assert
        Assert.Equal("Order {{OrderNumber}} shipped", result.Value?.Text);
    }

    [Fact]
    public async Task UseFileTemplates_RootPathFromCode_WinsOverTheConfiguration()
    {
        // Arrange
        await folder.SeedAsync(Ct);
        var services = TestHost.CreateServices(
            configuration: new Dictionary<string, string?> { ["MsgHatch:FileTemplates:RootPath"] = Path.Combine(folder.Parent, "missing") });
        services.AddMsgHatch().UseFileTemplates(folder.Root);
        await using var provider = services.Build();

        // Act
        var result = await provider.GetRequiredService<ITemplateStore>().FindAsync(new TemplateLookup(new("TestEvent"), "en", Scope: null, "subject", TemplatePartKind.PlainText), Ct);

        // Assert
        Assert.Equal("Order {{OrderNumber}} shipped", result.Value?.Text);
    }

    [Fact]
    public async Task Validate_FileTemplatesWithNoRootPath_ThrowsOptionsValidationException()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseFileTemplates().AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.IsType<OptionsValidationException>(exception);
    }

    [Theory]
    [MemberData(nameof(TemplateStoreRows))]
    public async Task Validate_PlaceholderRegistrationWithATemplateStore_Succeeds(string row, Action<MsgHatchBuilder> templateStores)
    {
        // Arrange
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatchWithStores();
        templateStores(builder);
        builder.AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Equal((row, (Exception?)null), (row, exception));
    }

    [Fact]
    public async Task Validate_PlaceholderRegistrationAndNoTemplateStore_ThrowsOptionsValidationException()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.IsType<OptionsValidationException>(exception);
    }

    [Fact]
    public async Task Validate_PlaceholderRegistrationAndNoTemplateStoreForTheRolePublisher_Succeeds()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Publisher).UseInMemoryStores().UseTransport(static _ => EmailHost.AnEmailTransport())
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task Validate_ConsumerWithARegistrationOfAnotherEngineAndNoTemplateStore_ThrowsOptionsValidationException()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail", _anotherEngine)));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.IsType<OptionsValidationException>(exception);
    }

    [Theory]
    [MemberData(nameof(TwoSelectionRows))]
    public async Task Validate_TwoSelectionsOfATemplateStore_ThrowsOptionsValidationException(string row, Action<MsgHatchBuilder> templateStores)
    {
        // Arrange
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatchWithStores();
        templateStores(builder);
        builder.AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Equal((row, typeof(OptionsValidationException)), (row, exception?.GetType()));
    }

    [Theory]
    [MemberData(nameof(OneEngineRows))]
    public async Task Validate_RegistrationsOfOnePayloadTypeWithOneEngine_Succeeds(string row, Action<MsgHatchBuilder> registrations)
    {
        // Arrange
        var services = TestHost.CreateServices();
        registrations(services.AddMsgHatchWithStores());
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Equal((row, (Exception?)null), (row, exception));
    }

    [Theory]
    [MemberData(nameof(TwoEngineRows))]
    public async Task Validate_RegistrationsOfOnePayloadTypeWithTwoEngines_ThrowsOptionsValidationException(string row, Action<MsgHatchBuilder> registrations)
    {
        // Arrange
        var services = TestHost.CreateServices();
        registrations(services.AddMsgHatchWithStores());
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Equal((row, typeof(OptionsValidationException)), (row, exception?.GetType()));
    }

    [Fact]
    public async Task Validate_RegistrationOfTheMessageTypePartials_ThrowsOptionsValidationException_D363()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddMessage("Partials", 1, TestJsonContext.Default.OtherTestEvent, static m => m // the reserved message type of the partials
                .WithRouter<TwoEmailRoutesRouter<OtherTestEvent>>()
                .WithPayload<OrderEmail, OtherOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var failure = Assert.IsType<OptionsValidationException>(exception);
        Assert.Single(failure.Failures, static message => message.StartsWith("The registration Email:OrderEmail has the message type Partials", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Validate_RegistrationOfTheMessageTypeAttachments_ThrowsOptionsValidationException_D613()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddMessage("Attachments", 1, TestJsonContext.Default.OtherTestEvent, static m => m // the reserved message type of the static files
                .WithRouter<TwoEmailRoutesRouter<OtherTestEvent>>()
                .WithPayload<OrderEmail, OtherOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var failure = Assert.IsType<OptionsValidationException>(exception);
        Assert.Single(failure.Failures, static message => message.StartsWith("The registration Email:OrderEmail has the message type Attachments", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UseEmailClient_ClientFactory_RegistersTheTransportOfTheEmailChannelThatSendsThroughTheClient()
    {
        // Arrange
        var client = Substitute.For<IEmailClient>();
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseEmailClient(_ => client);
        await using var provider = services.Build();
        var transport = Assert.Single(provider.GetServices<ITransport>());
        var message = TestMessages.AnOutgoingEmail();

        // Act
        await transport.SendAsync(message, redirectTo: null, Ct);

        // Assert
        Assert.Equal(EmailChannel.Id, transport.Channel);
        await client.Received(1).SendAsync(message.Delivery.Id, message.Envelope, Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Ct);
    }

    [Fact]
    public async Task UseEmailClient_ClientType_SendsThroughAClientOfThatType()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseEmailClient<FixedReceiptEmailClient>();
        await using var provider = services.Build();

        // Act
        var result = await provider.GetRequiredService<ITransport>().SendAsync(TestMessages.AnOutgoingEmail(), redirectTo: null, Ct);

        // Assert
        Assert.Equal(FixedReceiptEmailClient.Receipt, result.Value);
    }

    [Fact]
    public async Task UseEmailClient_PublisherHostWithNoMessageType_AppliesTheTestDeliveryOfTheConfiguration()
    {
        // Arrange
        var client = Substitute.For<IEmailClient>();
        client.SendAsync(default, default!, default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<PublishReceipt>>(new PublishReceipt("ses-1")));
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:TestDelivery:Email:Mode"] = "Deliver" });
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Publisher).UseInMemoryStores().UseEmailClient(_ => client);
        await using var provider = services.Build();
        var message = TestMessages.AnOutgoingEmail(flags: MessageFlags.Test);
        await provider.GetRequiredService<IOutboxStore>().AddAsync([message], Ct);

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        await client.Received(1).SendAsync(message.Delivery.Id, message.Envelope, Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Validate_TwoEmailClients_ThrowsOptionsValidationException()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseEmailClient<FixedReceiptEmailClient>().UseEmailClient(_ => Substitute.For<IEmailClient>());
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.IsType<OptionsValidationException>(exception);
    }

    [Theory]
    [InlineData("subject", TemplatePartKind.PlainText, null)]
    [InlineData("body", TemplatePartKind.Html, null)]
    [InlineData("body", TemplatePartKind.PlainText, null)]
    [InlineData("subject", TemplatePartKind.Html, 400)]
    [InlineData("text", TemplatePartKind.PlainText, 400)]
    public async Task AsEmail_Registration_DeclaresTheSubjectTheHtmlBodyAndTheTextBody(string part, TemplatePartKind kind, int? expectedCode)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseFileTemplates(folder.Root)
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var lookup = new TemplateLookup(new MessageType("TestEvent"), "en", $"parts-{part}-{kind}", part, kind);

        // Act
        var result = await scope.ServiceProvider.GetRequiredService<MsgHatch.Templates.Management.ITemplateCommands>()
            .SaveTemplateAsync(lookup, "Order of {{Name}}", 0, Ct);

        // Assert
        Assert.Equal(expectedCode, result.Failure?.Type.Code);
    }

    [Theory]
    [MemberData(nameof(SenderRows))]
    public async Task AsEmail_SenderSectionsAndAction_GiveTheSenderOptionsOfTheRegistration_D354(
        string row, Dictionary<string, string?> configuration, Action<EmailSenderOptions>? sender, string? expectedFrom, string? expectedReplyTo)
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: configuration);
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddTestEvent(m => m.WithPayload<OrderEmail, TestOrderLoader>(p => p.AsEmail("OrderEmail", sender: sender)));
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<EmailSenderOptions>>().Get("Email:OrderEmail");

        // Assert
        Assert.Equal((row, expectedFrom, expectedReplyTo), (row, options.From, options.ReplyTo));
    }

    [Theory]
    [InlineData("MsgHatch:EmailSender:From", "a@acme.example, b@acme.example", "From")]
    [InlineData("MsgHatch:EmailSender:OrderEmail:ReplyTo", "not an address", "ReplyTo")]
    [InlineData("MsgHatch:EmailSender:From", "Shop, Example <noreply@example.com>", "From")]
    public async Task Validate_SenderAddressThatIsNotValid_FailsTheValidationOfThatProperty_D355(string key, string value, string property)
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { [key] = value }); // not an address of D355
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();
        var options = provider.GetRequiredService<IOptionsMonitor<EmailSenderOptions>>();

        // Act
        var exception = Record.Exception(() => options.Get("Email:OrderEmail"));

        // Assert
        var failure = Assert.IsType<OptionsValidationException>(exception);
        Assert.Equal("Email:OrderEmail", failure.OptionsName);
        Assert.Equal([property], OptionsFailures.FailedProperties(ValidateOptionsResult.Fail(failure.Failures)));
    }

    [Fact]
    public async Task ProcessAsync_SenderSectionOfTheRegistration_ComposesEachEmailFromThatSender_D354()
    {
        // Arrange
        const string from = "Orders <orders@example.com>";
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["MsgHatch:EmailSender:OrderShippedEmail:From"] = from,
            ["MsgHatch:EmailSender:OtherEmail:From"] = "other@example.com",
        });
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderShippedEmail")), name: "OrderShipped");
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredService<INotificationService>()
            .ProcessAsync(new TestEvent("1001"), new MessageContext(Guid.NewGuid(), Tenant: null, MessageFlags.None), Ct);

        // Assert
        Assert.Equal(
            [from, from],
            provider.GetRequiredService<InMemoryOutboxStore>().GetMessages().Select(static message => ((OutgoingMessage<EmailMessage>)message).Envelope.From?.ToString()));
    }

    [Fact]
    public async Task WithEmailHealthCheck_DownStatusUnhealthy_AddsTheCheckOfTheEmailChannelWithTheOptions_D432()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseEmailClient(static _ => Substitute.For<IEmailClient>()).WithEmailHealthCheck(static o => o.DownStatus = HealthStatus.Unhealthy);
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<ChannelCheckOptions>>().Get(EmailChannel.Id.Name);

        // Assert
        Assert.Equal(("msghatch-channel-Email", HealthStatus.Unhealthy), (options.Name, options.DownStatus));
        Assert.Equal(["msghatch-channel-Email"], HealthReports.Registrations(provider).Select(static registration => registration.Name));
    }

    private static void TwoOrderEmails(
        MsgHatchBuilder builder, Action<PayloadBuilder<TestEvent, OrderEmail>> first, Action<PayloadBuilder<OtherTestEvent, OrderEmail>> second) =>
        builder.UseTestTemplates()
            .AddTestEvent(m => m.WithPayload<OrderEmail, TestOrderLoader>(first))
            .AddMessage("OtherTestEvent", 1, TestJsonContext.Default.OtherTestEvent, m => m
                .WithRouter<TwoEmailRoutesRouter<OtherTestEvent>>()
                .WithPayload<OrderEmail, OtherOrderLoader>(second));

    [Theory]
    [MemberData(nameof(DisposableClientRows))]
    public async Task UseEmailClient_DisposableClientWithLoggingOn_DisposesTheClientOneTimeWithTheProvider_D580(
        string row, bool enableLogging, bool byType, ProviderDisposal disposal, int expectedSync, int expectedAsync)
    {
        // Arrange
        var count = new DisposeCount();
        var services = TestHost.CreateServices();
        services.AddSingleton(count);
        var builder = services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseInMemoryStores();
        _ = byType ? builder.UseEmailClient<DisposableEmailClient>() : builder.UseEmailClient(s => new DisposableEmailClient(s.GetRequiredService<DisposeCount>()));
        var provider = services.Build();
        _ = provider.GetRequiredService<IEmailClient>();

        // Act
        await DisposeAsync(provider, disposal);

        // Assert
        Assert.Equal((row, expectedSync, expectedAsync), (row, count.Sync, count.Async));
    }

    [Theory]
    [MemberData(nameof(LoggingRows))]
    public void UseEmailClient_ClientWithOnlyIAsyncDisposableAndASyncDisposeOfTheProvider_ThrowsInvalidOperationException_D580(string row, bool enableLogging)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddSingleton(new DisposeCount());
        services.AddMsgHatch(o => o.EnableLogging = enableLogging).UseInMemoryStores().UseEmailClient(s => new AsyncOnlyEmailClient(s.GetRequiredService<DisposeCount>()));
        var provider = services.Build();
        _ = provider.GetRequiredService<IEmailClient>();

        // Act
        var exception = Record.Exception(provider.Dispose);

        // Assert
        Assert.Equal((row, typeof(InvalidOperationException)), (row, exception?.GetType()));
    }

    private static ValueTask DisposeAsync(ServiceProvider provider, ProviderDisposal disposal)
    {
        if (disposal == ProviderDisposal.Sync)
        {
            provider.Dispose();
            return ValueTask.CompletedTask;
        }

        return provider.DisposeAsync();
    }
}
