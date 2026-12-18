using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Management;
using MsgHatch.Templates.Placeholders;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Templates.Tests.Unit.Contracts;

/// <summary>
/// The use cases of <see cref="ITemplateQueries"/> (D222, D231): the validation of a request, the read and the list of a
/// store, the store of each tenant key, and a store that cannot list. A file store on a temporary folder and the
/// placeholder engine are the storage and the engine. Each test method uses a message type of its own, with the name of
/// the method. Each implementation gets them with one subclass that only builds it.
/// </summary>
/// <typeparam name="T">The implementation.</typeparam>
/// <param name="folder">The temporary template folder of the test class.</param>
public abstract partial class TemplateQueriesTestsBase<T>(TemplateFolder folder) : IClassFixture<TemplateFolder>
    where T : class, ITemplateQueries
{
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));

    private readonly MessageType _type = new(TestContext.Current.TestMethod!.MethodName);

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(TemplateManagementTestRows.InvalidLookupRows), MemberType = typeof(TemplateManagementTestRows))]
    public async Task GetAndCheckTemplateAsync_InvalidLookup_GiveValidationFailedAndCallNoStore(string row, string language, string? scope, string part)
    {
        // Arrange
        var store = Substitute.For<ITemplateStore, ITemplateWriter>();
        await using var host = await StartAsync(ManagerHost.Services(b => b
            .UseTemplateStore(_ => store).AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>, _type.Name)));
        var lookup = new TemplateLookup(_type, language, scope, part, TemplatePartKind.PlainText);

        // Act
        var read = await host.Service(TenantKey.None).GetTemplateAsync(lookup, Ct);
        var check = await host.Service(TenantKey.None).CheckTemplateAsync(lookup, "Text", Ct);

        // Assert
        Assert.Equal((row, 400, 400, 0), (row, read.Failure?.Type.Code, check.Failure?.Type.Code, store.ReceivedCalls().Count()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("acme\u0001")]
    public async Task GetTemplatesAsync_InvalidCompanyId_GivesValidationFailed(string scope)
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var result = await host.Service(TenantKey.None).GetTemplatesAsync(new TemplateQuery { Type = _type, Scope = scope }, Ct);

        // Assert
        Assert.Equal(400, result.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetTemplateAsync_SavedTemplate_GivesItsTextAndVersion()
    {
        // Arrange
        const string text = "Order of {{Name}}";
        await using var host = await AHostAsync();
        var entry = await SaveOnTheServerAsync(host, TenantKey.None, ALookup(), text);

        // Act
        var source = await host.Service(TenantKey.None).GetTemplateAsync(ALookup(), Ct);

        // Assert
        Assert.Equal((text, entry.Version), (source.Value.Text, source.Value.Key.Version));
    }

    [Fact]
    public async Task GetTemplateAndGetTemplatesAsync_SavedTemplate_GiveTheVersionTextOfTheStore()
    {
        // Arrange
        await using var host = await AHostAsync();
        var entry = await SaveOnTheServerAsync(host, TenantKey.None, ALookup(), "Order of {{Name}}");
        var expected = new DateTime(entry.Version, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);

        // Act
        var source = await host.Service(TenantKey.None).GetTemplateAsync(ALookup(), Ct);
        var entries = await host.Service(TenantKey.None).GetTemplatesAsync(new TemplateQuery { Type = _type }, Ct);

        // Assert
        Assert.Equal((expected, expected), (source.Value.VersionText, Assert.Single(entries.Value).VersionText));
    }

    [Fact]
    public async Task GetTemplateAsync_MissingTemplate_GivesNotFound()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var source = await host.Service(TenantKey.None).GetTemplateAsync(ALookup(language: "hu"), Ct);

        // Assert
        Assert.Equal(404, source.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetTemplateAsync_StoreError_GivesTheErrorOfTheStore()
    {
        // Arrange
        var store = Substitute.For<ITemplateStore>();
        store.FindAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<TemplateSource?>>(new Failure(FailureTypes.Unavailable)));
        await using var host = await StartAsync(ManagerHost.Services(b => b
            .UseTemplateStore(_ => store).AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>, _type.Name)));

        // Act
        var source = await host.Service(TenantKey.None).GetTemplateAsync(ALookup(), Ct);

        // Assert
        Assert.Equal(503, source.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetTemplatesAsync_SavedTemplates_GivesTheirEntries()
    {
        // Arrange
        await using var host = await AHostAsync();
        var subject = await SaveOnTheServerAsync(host, TenantKey.None, ALookup(), "Subject");
        var body = await SaveOnTheServerAsync(host, TenantKey.None, ALookup(part: "body", kind: TemplatePartKind.Html), "<p>Body</p>");

        // Act
        var entries = await host.Service(TenantKey.None).GetTemplatesAsync(new TemplateQuery { Type = _type }, Ct);

        // Assert
        Assert.Equal([body, subject], entries.Value);
    }

    [Fact]
    public async Task GetTemplateAndGetTemplatesAsync_EmbeddedStore_ReadsButCannotList()
    {
        // Arrange
        await using var host = await StartAsync(ManagerHost.Services(static b => b
            .UseEmbeddedTemplates(Assembly.GetExecutingAssembly(), EmbeddedTemplateFiles.Prefix)
            .AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>)));
        var queries = host.Service(TenantKey.None);
        var lookup = new TemplateLookup(new MessageType("TestEvent"), "en", Scope: null, "subject", TemplatePartKind.PlainText);

        // Act
        var read = await queries.GetTemplateAsync(lookup, Ct);
        var list = await queries.GetTemplatesAsync(new TemplateQuery(), Ct);

        // Assert
        Assert.Equal(("Order {{OrderNumber}} shipped", 400), (read.Value?.Text, list.Failure?.Type.Code));
    }

    [Fact]
    public async Task GetTemplateAsync_QueriesOfATenant_ReadOnlyTheStoreOfTheTenant()
    {
        // Arrange
        const string tenantText = "Tenant text";
        await using var host = await AHostAsync();
        await SaveOnTheServerAsync(host, _t1, ALookup(), tenantText);

        // Act
        var tenant = await host.Service(_t1).GetTemplateAsync(ALookup(), Ct);
        var shared = await host.Service(TenantKey.None).GetTemplateAsync(ALookup(), Ct);

        // Assert
        Assert.Equal((tenantText, 404), (tenant.Value?.Text, shared.Failure?.Type.Code));
    }

    [Fact]
    public async Task GetTemplateAndGetTemplatesAsync_TenantWithNoTemplateStore_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(ManagerHost.Services(b => b
            .UseFileTemplates(folder.Root).AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>, _type.Name)));
        var queries = host.Service(_t1);

        // Act
        var list = await queries.GetTemplatesAsync(new TemplateQuery(), Ct);
        var read = await queries.GetTemplateAsync(ALookup(), Ct);

        // Assert
        Assert.Equal((404, 404), (list.Failure?.Type.Code, read.Failure?.Type.Code));
    }

    [Fact]
    public async Task GetTemplatePartsAsync_TwoRegistrationsOfOneMessageType_GivesEachDeclaredPartWithTheNamesOfItsEngines()
    {
        // Arrange
        await using var host = await StartAsync(ManagerHost.Services(b => b
            .AddMessage(_type.Name, 1, TestJsonContext.Default.TestEvent, m => m
                .WithPayload<OrderEmail>(
                    static (_, _) => Substitute.For<IPayloadLoader<TestEvent, OrderEmail>>(),
                    p => p.AddTemplateEngine("Email:Orders", PlaceholderTemplates.EngineName, TemplateEngineRegistrations.EmailParts, PlaceholderTemplates.Engine<OrderEmail>))
                .WithPayload<string>(
                    static (_, _) => Substitute.For<IPayloadLoader<TestEvent, string>>(),
                    p => p.AddTemplateEngine(
                        "Sms:Notes", "notes", [new TemplatePart("subject", TemplatePartKind.PlainText), new TemplatePart("sms", TemplatePartKind.PlainText)],
                        (_, _) => Substitute.For<ITemplateEngine<string>>())))
            .AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>, "OtherType")));

        // Act
        var parts = await host.Service(TenantKey.None).GetTemplatePartsAsync(_type, Ct);

        // Assert
        Assert.Equal(
            ["subject PlainText: placeholder, notes", "body Html: placeholder", "body PlainText: placeholder", "sms PlainText: notes"],
            parts.Value.Select(part => $"{part.Part.Name} {part.Part.Kind}: {string.Join(", ", part.Engines)}{(part.Type == _type ? "" : " of another type")}"));
    }

    [Fact]
    public async Task GetTemplatePartsAsync_RegistrationsWithAndWithNoSample_GivesHasSampleOfEachPart()
    {
        // Arrange
        await using var host = await StartAsync(ManagerHost.Services(b => b
            .AddMessage(_type.Name, 1, TestJsonContext.Default.TestEvent, m => m
                .WithPayload<OrderEmail>(
                    static (_, _) => Substitute.For<IPayloadLoader<TestEvent, OrderEmail>>(),
                    p => p.AddTemplateEngine(
                        "Email:Orders", PlaceholderTemplates.EngineName, [new TemplatePart("subject", TemplatePartKind.PlainText)], PlaceholderTemplates.Engine<OrderEmail>))
                .WithPayload<string>(
                    static (_, _) => Substitute.For<IPayloadLoader<TestEvent, string>>(),
                    p => p.AddTemplateEngine("Sms:Notes", "notes", [new TemplatePart("sms", TemplatePartKind.PlainText)], (_, _) => Substitute.For<ITemplateEngine<string>>())
                        .WithTemplateSample("A note")))
            .AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>, "OtherType", samples: [TemplateEngineRegistrations.ASample()])));

        // Act
        var parts = await host.Service(TenantKey.None).GetTemplatePartsAsync(_type, Ct);

        // Assert
        Assert.Equal(["subject: False", "sms: True"], parts.Value.Select(static part => $"{part.Part.Name}: {part.HasSample}"));
    }

    [Fact]
    public async Task GetTemplatePartsAsync_NoMessageType_GivesThePartsOfEachMessageType()
    {
        // Arrange
        await using var host = await StartAsync(ManagerHost.Services(b => b
            .AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>, _type.Name)
            .AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>, "OtherType", [new TemplatePart("subject", TemplatePartKind.PlainText)])));

        // Act
        var parts = await host.Service(TenantKey.None).GetTemplatePartsAsync(type: null, Ct);

        // Assert
        Assert.Equal(
            [$"{_type.Name} subject", $"{_type.Name} body", $"{_type.Name} body", "OtherType subject"],
            parts.Value.Select(static part => $"{part.Type.Name} {part.Part.Name}"));
    }

    [Theory]
    [InlineData("Order of {{Name}}", 0)]
    [InlineData("Order of {{Nmae}}", 1)]
    [InlineData("Order of {{Name", 1)]
    public async Task CheckTemplateAsync_Text_GivesTheIssuesOfThePlaceholderEngineAndStoresNothing(string text, int expectedIssues)
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var issues = await host.Service(TenantKey.None).CheckTemplateAsync(ALookup(), text, Ct);

        // Assert
        Assert.Equal((text, expectedIssues, 0), (text, issues.Value.Count, Directory.EnumerateFiles(folder.Root, $"{_type.Name}.*").Count()));
    }

    [Fact]
    public async Task CheckTemplateAsync_TwoEnginesReadThePart_GivesTheIssuesOfEachEngine()
    {
        // Arrange
        var orderIssue = new TemplateIssue("The order is not valid.", 1, 2);
        var noteIssue = new TemplateIssue("The note is not valid.", Line: null, Column: null);
        var orders = Substitute.For<ITemplateEngine<OrderEmail>>();
        orders.CheckAsync(default, default!, Ct).ReturnsForAnyArgs(Issues(orderIssue));
        var notes = Substitute.For<ITemplateEngine<string>>();
        notes.CheckAsync(default, default!, Ct).ReturnsForAnyArgs(Issues(noteIssue));
        await using var host = await StartAsync(ManagerHost.Services(b => b.AddMessage(_type.Name, 1, TestJsonContext.Default.TestEvent, m => m
            .WithPayload<OrderEmail>(
                static (_, _) => Substitute.For<IPayloadLoader<TestEvent, OrderEmail>>(),
                p => p.AddTemplateEngine("Email:Orders", "orders", [new TemplatePart("subject", TemplatePartKind.PlainText)], (_, _) => orders))
            .WithPayload<string>(
                static (_, _) => Substitute.For<IPayloadLoader<TestEvent, string>>(),
                p => p.AddTemplateEngine("Sms:Notes", "notes", [new TemplatePart("subject", TemplatePartKind.PlainText)], (_, _) => notes)))));

        // Act
        var issues = await host.Service(TenantKey.None).CheckTemplateAsync(ALookup(), "Text", Ct);

        // Assert
        Assert.Equal([orderIssue, noteIssue], issues.Value);
    }

    [Fact]
    public async Task CheckTemplateAsync_ErrorOfAnEngine_GivesThatError()
    {
        // Arrange
        var engine = Substitute.For<ITemplateEngine<OrderEmail>>();
        engine.CheckAsync(default, default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<IReadOnlyList<TemplateIssue>>>(new Failure(FailureTypes.Unavailable)));
        await using var host = await StartAsync(ManagerHost.Services(b => b.AddOrderEmailEngine((_, _) => engine, _type.Name)));

        // Act
        var issues = await host.Service(TenantKey.None).CheckTemplateAsync(ALookup(), "Text", Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable.Code, issues.Failure?.Type.Code);
    }

    [Theory]
    [InlineData("subject", TemplatePartKind.Html, 400)]
    [InlineData("footer", TemplatePartKind.PlainText, 400)]
    public async Task CheckTemplateAsync_PartAndKindThatNoRegistrationDeclares_GivesValidationFailed(string part, TemplatePartKind kind, int expectedCode)
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var issues = await host.Service(TenantKey.None).CheckTemplateAsync(ALookup(part: part, kind: kind), "Text", Ct);

        // Assert
        Assert.Equal(expectedCode, issues.Failure?.Type.Code);
    }

    [Fact]
    public async Task CheckTemplateAsync_MessageTypeWithNoRegistration_GivesNotFound()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var issues = await host.Service(TenantKey.None).CheckTemplateAsync(ALookup() with { Type = new("Unregistered") }, "Text", Ct);

        // Assert
        Assert.Equal(404, issues.Failure?.Type.Code);
    }

    [Fact]
    public async Task PreviewTemplateAsync_RegistrationsWithAndWithNoSample_GivesAPreviewOfEachRegistrationWithASampleAndStoresNothing()
    {
        // Arrange
        const string email = "Email:Orders";
        const string push = "Push:Orders";
        var notes = Substitute.For<ITemplateEngine<string>>();
        await using var host = await StartAsync(ManagerHost.Services(b => b
            .UseFileTemplates(folder.Root)
            .AddMessage(_type.Name, 1, TestJsonContext.Default.TestEvent, m => m
                .WithPayload<OrderEmail>(
                    static (_, _) => Substitute.For<IPayloadLoader<TestEvent, OrderEmail>>(),
                    p => p.AddTemplateEngine(email, PlaceholderTemplates.EngineName, TemplateEngineRegistrations.EmailParts, PlaceholderTemplates.Engine<OrderEmail>)
                        .AddTemplateEngine(push, PlaceholderTemplates.EngineName, TemplateEngineRegistrations.EmailParts, PlaceholderTemplates.Engine<OrderEmail>)
                        .WithTemplateSample(TemplateEngineRegistrations.ASample("Sample <client>")))
                .WithPayload<string>(
                    static (_, _) => Substitute.For<IPayloadLoader<TestEvent, string>>(),
                    p => p.AddTemplateEngine("Sms:Notes", "notes", TemplateEngineRegistrations.EmailParts, (_, _) => notes)))));

        // Act
        var previews = await host.Service(TenantKey.None).PreviewTemplateAsync(ALookup(part: "body", kind: TemplatePartKind.Html), "<p>Order of {{Name}}</p>", Ct);

        // Assert
        Assert.Equal(
            [new TemplatePreview(email, "<p>Order of Sample &lt;client&gt;</p>"), new TemplatePreview(push, "<p>Order of Sample &lt;client&gt;</p>")],
            previews.Value);
        Assert.Equal((0, 0), (notes.ReceivedCalls().Count(), Directory.EnumerateFiles(folder.Root, $"{_type.Name}.*").Count()));
    }

    [Fact]
    public async Task PreviewTemplateAsync_PartWithNoSample_GivesAnEmptyList()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var previews = await host.Service(TenantKey.None).PreviewTemplateAsync(ALookup(), "Order of {{Name}}", Ct);

        // Assert
        Assert.Empty(previews.Value);
    }

    [Theory]
    [InlineData("Order of {{Name")]
    [InlineData("Order of {{Nmae}}")]
    public async Task PreviewTemplateAsync_TextThatDoesNotRender_GivesTemplateInvalid(string text)
    {
        // Arrange
        await using var host = await AHostAsync(TemplateEngineRegistrations.ASample());

        // Act
        var previews = await host.Service(TenantKey.None).PreviewTemplateAsync(ALookup(), text, Ct);

        // Assert
        Assert.Equal((text, 422), (text, previews.Failure?.Type.Code));
    }

    [Theory]
    [MemberData(nameof(TemplateManagementTestRows.InvalidLookupRows), MemberType = typeof(TemplateManagementTestRows))]
    public async Task PreviewTemplateAsync_InvalidLookup_GivesValidationFailedAndCallsNoEngine(string row, string language, string? scope, string part)
    {
        // Arrange
        var engine = Substitute.For<ITemplateEngine<OrderEmail>>();
        await using var host = await StartAsync(ManagerHost.Services(b => b
            .UseFileTemplates(folder.Root).AddOrderEmailEngine((_, _) => engine, _type.Name, samples: [TemplateEngineRegistrations.ASample()])));
        var lookup = new TemplateLookup(_type, language, scope, part, TemplatePartKind.PlainText);

        // Act
        var previews = await host.Service(TenantKey.None).PreviewTemplateAsync(lookup, "Text", Ct);

        // Assert
        Assert.Equal((row, 400, 0), (row, previews.Failure?.Type.Code, engine.ReceivedCalls().Count()));
    }

    [Theory]
    [InlineData("Unregistered", "subject", 404)]
    [InlineData(null, "footer", 400)]
    public async Task PreviewTemplateAsync_MessageTypeOrPartWithNoRegistration_GivesTheErrorOfTheCheck(string? type, string part, int expectedCode)
    {
        // Arrange
        await using var host = await AHostAsync(TemplateEngineRegistrations.ASample());
        var lookup = ALookup(part: part) with { Type = type is null ? _type : new MessageType(type) };

        // Act
        var previews = await host.Service(TenantKey.None).PreviewTemplateAsync(lookup, "Text", Ct);
        var issues = await host.Service(TenantKey.None).CheckTemplateAsync(lookup, "Text", Ct);

        // Assert
        Assert.Equal((expectedCode, issues.Failure), (previews.Failure?.Type.Code, previews.Failure));
    }

    [Fact]
    public async Task GetAndCheckTemplateAsync_UnknownLanguageAndAPartThatIsNotAName_GiveTheErrorOfThePart()
    {
        // Arrange
        await using var host = await AHostAsync();
        var lookup = ALookup(language: "xx", part: "sub ject");

        // Act
        var read = await host.Service(TenantKey.None).GetTemplateAsync(lookup, Ct);
        var check = await host.Service(TenantKey.None).CheckTemplateAsync(lookup, "Text", Ct);

        // Assert
        var rule = TemplateLookupRules.Check(lookup);
        Assert.Equal((true, rule, rule), (rule is not null, read.Failure, check.Failure));
    }

    [Fact]
    public async Task GetTemplatesAndCheckTemplateAsync_NullArgument_ThrowArgumentNullException()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var list = await Record.ExceptionAsync(async () => await host.Service(TenantKey.None).GetTemplatesAsync(null!, Ct));
        var check = await Record.ExceptionAsync(async () => await host.Service(TenantKey.None).CheckTemplateAsync(ALookup(), null!, Ct));
        var preview = await Record.ExceptionAsync(async () => await host.Service(TenantKey.None).PreviewTemplateAsync(ALookup(), null!, Ct));

        // Assert
        Assert.Equal(
            (typeof(ArgumentNullException), typeof(ArgumentNullException), typeof(ArgumentNullException)),
            (list?.GetType(), check?.GetType(), preview?.GetType()));
    }

    /// <summary>Starts a host of the implementation on the services of a test.</summary>
    /// <param name="addServices">Adds the services of the host with the template stores and the engines.</param>
    /// <returns>The started host.</returns>
    protected abstract ValueTask<IManagementTestHost<T>> StartAsync(Action<IServiceCollection> addServices);

    private static async Task<TemplateEntry> SaveOnTheServerAsync(IManagementTestHost<T> host, TenantKey key, TemplateLookup lookup, string text)
    {
        var saved = await host.Server.GetRequiredKeyedService<ITemplateCommands>(key).SaveTemplateAsync(lookup, text, 0, Ct);
        Assert.False(saved.IsFailure);
        return saved.Value;
    }

    private static ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>> Issues(params TemplateIssue[] issues) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateIssue>>.ForValue(issues));

    private ValueTask<IManagementTestHost<T>> AHostAsync(params OrderEmail[] samples) =>
        StartAsync(ManagerHost.Services(b => b
            .UseFileTemplates(folder.Root)
            .UseTenantTemplateStore((_, key) => new FileSystemTemplateStore(Directory.CreateDirectory(Path.Combine(folder.Parent, "tenants", key.Tenant!.Value.Value)).FullName))
            .AddOrderEmailEngine(PlaceholderTemplates.Engine<OrderEmail>, _type.Name, samples: samples)));

    private TemplateLookup ALookup(
        string language = "en", string? scope = null, string part = "subject", TemplatePartKind kind = TemplatePartKind.PlainText) =>
        new(_type, language, scope, part, kind);
}
