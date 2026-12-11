using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Channels.Email;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Verification;
using NSubstitute;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

/// <summary>
/// The verification examples X1 to X7 of <c>docs/subscription-domain.md</c> on the scenario, with substitutes for the store
/// and the directory, the in-memory outbox, and the embedded test templates, and the rules D160 and D161. A row has the
/// form <c>type / test case / owner / target / channel / language / outcome</c>, and a failed row ends with the error code
/// and name. Each implementation of <see cref="IRoutingVerifier"/> gets them with one subclass that only builds it (D231).
/// </summary>
/// <typeparam name="T">The implementation.</typeparam>
public abstract class RoutingVerifierTestsBase<T>
    where T : class, IRoutingVerifier
{
    private const string _hungarianOnlyA = "MsgHatch.Subscriptions.Tests.Unit.TemplateFilesHungarianA";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(RoutingVerifierTestRows.ExampleRows), MemberType = typeof(RoutingVerifierTestRows))]
    public async Task VerifyAsync_ScenarioAndOneMessageTypeForTestUser1_GivesTheRowsOfTheExample(string example, string type, string[] expected)
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var report = await VerifyAsync(host, ["1"], type);

        // Assert
        Assert.StartsWith("X", example, StringComparison.Ordinal);
        Assert.Equal(expected, Rows(report.Value));
    }

    [Fact]
    public async Task VerifyAsync_TemplateOfAOnlyInHungarian_GivesAFailedEnglishRowWithNotFound_X4()
    {
        // Arrange
        await using var host = await AHostAsync(templatePrefix: _hungarianOnlyA);

        // Act
        var report = await VerifyAsync(host, ["1"], "A");

        // Assert
        Assert.Equal(
            ["A / basic / Default / u:1 / Email / en / Failed 404 NotFound", "A / basic / Default / u:1 / Email / hu / Passed"],
            Rows(report.Value));
    }

    [Fact]
    public async Task VerifyAsync_MessageTypeWithNoTestCase_GivesOneSkippedRowForTheType_X6()
    {
        // Arrange
        await using var host = await AHostAsync(testEventTypes: "ABDE");

        // Act
        var report = await VerifyAsync(host, ["1"], "C");

        // Assert
        Assert.Equal(["C / none / none / none / none / none / Skipped"], Rows(report.Value));
    }

    [Fact]
    public async Task VerifyAsync_AllTypesForTestUsers1And3_StoresNothingAndFailsNoCheck_X7()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var report = await VerifyAsync(host, ["1", "3"], type: null);

        // Assert
        Assert.Equal(
            (0, 0, true),
            (report.Value.Failed, host.Server.GetRequiredService<InMemoryOutboxStore>().GetMessages().Count, report.Value.Passed > 0));
    }

    [Fact]
    public async Task VerifyAsync_TestUserThatTheDirectoryDoesNotKnow_GivesAFailedRowWithNotFoundForEachLanguage_D160()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var report = await VerifyAsync(host, ["99"], "A");

        // Assert
        Assert.Equal(
            ["A / basic / none / none / none / en / Failed 404 NotFound", "A / basic / none / none / none / hu / Failed 404 NotFound"],
            Rows(report.Value));
    }

    [Fact]
    public async Task VerifyAsync_DirectoryErrorInTheRouting_GivesAFailedRowForEachVariationAndContinues_D161()
    {
        // Arrange
        var directory = ScenarioDoubles.AScenarioDirectory();
        directory.GetCompaniesAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<CompanyProfile>>.ForFailure(new Failure(FailureTypes.Unavailable))));
        await using var host = await AHostAsync(directory: directory);

        // Act
        var report = await VerifyAsync(host, ["1"], "B");

        // Assert
        var unavailable = $"Failed {FailureTypes.Unavailable.Code} Unavailable";
        Assert.Equal(
            [
                $"B / basic / none / none / none / en / {unavailable}", $"B / basic / none / none / none / hu / {unavailable}",
                "B / none / Default / none / Email / none / Skipped", "B / none / Company Acme / none / none / none / Skipped",
                "B / none / User 1 / none / Email / none / Skipped", "B / none / Company Acme / none / Email / none / Skipped",
            ],
            Rows(report.Value));
    }

    [Fact]
    public async Task VerifyAsync_StoreErrorInTheRouting_GivesThatErrorAfterOneRead_D495()
    {
        // Arrange
        var store = Substitute.For<ISubscriptionStore>();
        store.FindForDeliveryAsync(default, default!, default!, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<Subscription>>.ForFailure(new Failure(FailureTypes.Unavailable))));
        await using var host = await StartAsync(services => services.AddTestServices().AddScenarioHost(
            _ => store, static _ => ScenarioDoubles.AScenarioDirectory(), "ABCDE", SubscriptionHost.TemplatePrefix));

        // Act
        var report = await VerifyAsync(host, ["1"], "B");

        // Assert
        Assert.Equal((FailureTypes.Unavailable.Code, 1), (report.Failure?.Type.Code, CallsOf(store, nameof(ISubscriptionStore.FindForDeliveryAsync))));
    }

    [Fact]
    public async Task VerifyAsync_ErrorOfTheWholePreview_GivesAFailedRowWithThatError_D161()
    {
        // Arrange
        await using var host = await AHostWithOnlyAAsync(static m => m
            .WithTestEvent("basic", static user => new EventA([user.Value]))
            .WithPayload<NoticeEmail, FailingNoticeEmailLoader<EventA>>(static p => p.AsEmail("AEmail")));

        // Act
        var report = await VerifyAsync(host, ["1"], "A", ["en"]);

        // Assert
        Assert.Equal(
            [$"A / basic / none / none / none / en / Failed {FailureTypes.Unavailable.Code} Unavailable", "A / none / Default / none / Email / none / Skipped"],
            Rows(report.Value));
    }

    [Fact]
    public async Task VerifyAsync_CancellationInTheRouting_ReturnsOperationCancelled_D161()
    {
        // Arrange
        var directory = ScenarioDoubles.AScenarioDirectory();
        directory.GetCompaniesAsync(default!, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<CompanyProfile>>.ForFailure(new Failure(FailureTypes.OperationCancelled))));
        await using var host = await AHostAsync(directory: directory);

        // Act
        var report = await VerifyAsync(host, ["1"], "B");

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled.Code, report.Failure?.Type.Code);
    }

    [Fact]
    public async Task VerifyAsync_DirectoryErrorForTheTestUsers_ReturnsThatError()
    {
        // Arrange
        var directory = Substitute.For<IRecipientDirectory>();
        directory.GetUsersAsync(default!, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<UserProfile>>.ForFailure(new Failure(FailureTypes.Unavailable))));
        await using var host = await AHostAsync(directory: directory);

        // Act
        var report = await VerifyAsync(host, ["1"], "A");

        // Assert
        Assert.Equal(FailureTypes.Unavailable.Code, report.Failure?.Type.Code);
    }

    [Fact]
    public async Task VerifyAsync_TestEventWithACompanyScope_GivesTheTestProfileAsTheProfileOfTheTestUserInTheCompany()
    {
        // Arrange
        await using var host = await AHostWithOnlyAAsync(static m => m
            .WithTestEvent("company", static _ => new EventA(Company: "100"))
            .WithPayload<NoticeEmail, NoticeEmailLoader<EventA>>(static p => p.AsEmail("AEmail")));

        // Act
        var report = await VerifyAsync(host, ["1"], "A", ["hu"]);

        // Assert
        Assert.Equal(
            [
                "A / company / Default / u:1 / Email / hu / Passed", "A / company / Default / u:2 / Email / hu / Passed",
                $"A / company / Default / u:5 / Email / hu / Failed {FailureTypes.ValidationFailed.Code} ValidationFailed",
            ],
            Rows(report.Value));
    }

    [Fact]
    public async Task VerifyAsync_TenantWith10000OtherSubscriptions_GivesTheReportOfTheTenantWithNone()
    {
        // Arrange
        var store = ScenarioDoubles.AStore([.. OtherCompaniesForA(10_000), .. Scenario.Subscriptions]);
        await using var host = await StartAsync(services => services.AddTestServices().AddScenarioHost(
            _ => store, static _ => ScenarioDoubles.AScenarioDirectory(), "ABCDE", SubscriptionHost.TemplatePrefix));

        // Act
        var report = await VerifyAsync(host, ["1"], "A");

        // Assert
        Assert.Equal(
            ("A / basic / Default / u:1 / Email / en / Passed|A / basic / Default / u:1 / Email / hu / Passed", 0, true),
            (string.Join('|', Rows(report.Value)), CallsOf(store, nameof(ISubscriptionStore.QueryAsync)),
                CallsOf(store, nameof(ISubscriptionStore.FindForDeliveryAsync)) <= 2)); // at most one read for each of the 2 variations
    }

    [Theory]
    [InlineData(77, 13, true)]
    [InlineData(50, 20, false)]
    public async Task VerifyAsync_MoreThan1000Variations_GivesValidationFailedAndReadsNothing(int users, int languages, bool refused)
    {
        // Arrange
        var (store, directory) = (ScenarioDoubles.AScenarioStore(), ScenarioDoubles.AScenarioDirectory());
        await using var host = await StartAsync(services => services.AddTestServices().AddScenarioHost(
            _ => store, _ => directory, "ABCDE", SubscriptionHost.TemplatePrefix));
        var request = new RoutingVerificationRequest
        {
            TestUsers = [.. Enumerable.Range(1, users).Select(static id => new UserId(id.ToString(CultureInfo.InvariantCulture)))],
            Languages = [.. Enumerable.Range(1, languages).Select(static index => string.Create(CultureInfo.InvariantCulture, $"l{index}"))],
            Type = new MessageType("A"),
        }; // 1 test case times 77 users times 13 languages is 1,001 variations, and 50 times 20 is 1,000

        // Act
        var report = await host.Service(TenantKey.None).VerifyAsync(request, Ct);

        // Assert
        Assert.Equal(
            (users, refused, refused),
            (users, report.Failure?.Type == FailureTypes.ValidationFailed, store.ReceivedCalls().Count() + directory.ReceivedCalls().Count() == 0));
    }

    [Fact]
    public async Task VerifyAsync_TestEventWithTheScopeOfAnotherCompany_UsesTheSubscriptionsOfThatCompany()
    {
        // Arrange
        var globex = TestSubscriptions.A(
            new Guid("00000000-0000-0000-0001-000000000001"), SubscriptionOwner.ForCompany(Scenario.Globex), channel: EmailChannel.Id,
            settings: new EmailChannelSettings());
        await using var host = await AHostWithOnlyAAsync(
            static m => m
                .WithTestEvent("globex", static _ => new EventA(Company: "200"))
                .WithPayload<NoticeEmail, NoticeEmailLoader<EventA>>(static p => p.AsEmail("AEmail")),
            ScenarioDoubles.AStore([.. Scenario.Subscriptions, globex]));

        // Act
        var report = await VerifyAsync(host, ["1"], "A", ["hu"]);

        // Assert
        Assert.Equal(["A / globex / Company Globex / u:3 / Email / en / Passed"], Rows(report.Value));
    }

    [Fact]
    public async Task VerifyAsync_101TestUsers_GivesTheErrorOfTheRuleAndReadsNoStore_X8()
    {
        // Arrange
        var store = Substitute.For<ISubscriptionStore>();
        await using var host = await StartAsync(services => services.AddTestServices().AddScenarioHost(
            _ => store, static _ => ScenarioDoubles.AScenarioDirectory(), "ABCDE", SubscriptionHost.TemplatePrefix));
        var request = new RoutingVerificationRequest
        {
            TestUsers = [.. Enumerable.Range(1, 101).Select(static id => new UserId(id.ToString(CultureInfo.InvariantCulture)))],
            Languages = ["en"],
        }; // more than 100 test users

        // Act
        var report = await host.Service(TenantKey.None).VerifyAsync(request, Ct);

        // Assert
        Assert.Equal((400, 0), (report.Failure?.Type.Code, store.ReceivedCalls().Count()));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task VerifyAsync_EmptyLanguage_GivesTheErrorOfTheRuleAndReadsNoStore_D248(string language)
    {
        // Arrange
        var store = Substitute.For<ISubscriptionStore>();
        await using var host = await StartAsync(services => services.AddTestServices().AddScenarioHost(
            _ => store, static _ => ScenarioDoubles.AScenarioDirectory(), "ABCDE", SubscriptionHost.TemplatePrefix));
        var request = new RoutingVerificationRequest { TestUsers = [new UserId("1")], Languages = ["en", language] };

        // Act
        var report = await host.Service(TenantKey.None).VerifyAsync(request, Ct);

        // Assert
        Assert.Equal((RoutingVerificationRules.Check(request), 0), (report.Failure, store.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task VerifyAsync_NullRequest_ThrowsArgumentNullException()
    {
        // Arrange
        await using var host = await AHostAsync();

        // Act
        var exception = await Record.ExceptionAsync(async () => await host.Service(TenantKey.None).VerifyAsync(null!, Ct));

        // Assert
        Assert.IsType<ArgumentNullException>(exception);
    }

    /// <summary>Starts a host of the implementation on the services of a test.</summary>
    /// <param name="addServices">Adds the services of the host with the store, the directory, the templates, and the outbox.</param>
    /// <returns>The started host.</returns>
    protected abstract ValueTask<IManagementTestHost<T>> StartAsync(Action<IServiceCollection> addServices);

    /// <summary>Subscriptions of A for other companies, whose ids come before each id of the scenario.</summary>
    private static IEnumerable<Subscription> OtherCompaniesForA(int count) =>
        Enumerable.Range(1, count).Select(static index => TestSubscriptions.A(
            new Guid(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-0000-0000-{index:x12}")),
            SubscriptionOwner.ForCompany(new CompanyId(string.Create(CultureInfo.InvariantCulture, $"other-{index}"))),
            channel: EmailChannel.Id, settings: new EmailChannelSettings()));

    private ValueTask<IManagementTestHost<T>> AHostAsync(
        string testEventTypes = "ABCDE", string templatePrefix = SubscriptionHost.TemplatePrefix, IRecipientDirectory? directory = null) =>
        StartAsync(services => services.AddTestServices().AddScenarioHost(
            static _ => ScenarioDoubles.AScenarioStore(), _ => directory ?? ScenarioDoubles.AScenarioDirectory(), testEventTypes, templatePrefix));

    private static int CallsOf(ISubscriptionStore store, string member) =>
        store.ReceivedCalls().Count(call => call.GetMethodInfo().Name == member);

    private ValueTask<IManagementTestHost<T>> AHostWithOnlyAAsync(
        Func<MessageBuilder<EventA>, MessageBuilder<EventA>> testCaseAndPayload, ISubscriptionStore? store = null) =>
        StartAsync(services => services.AddTestServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer)
            .UseSubscriptions()
            .UseInMemoryStores()
            .UseSubscriptionStore((_, _) => store ?? ScenarioDoubles.AScenarioStore())
            .UseRecipientDirectory(static (_, _) => ScenarioDoubles.AScenarioDirectory())
            .UseEmbeddedTemplates(typeof(SubscriptionHost).Assembly, SubscriptionHost.TemplatePrefix)
            .AddMessage("A", 1, SubscriptionTestJson.Default.EventA, m =>
                testCaseAndPayload(m.WithScope(static e => ScenarioEvents.ScopeOf(e.Users, e.Company)))));

    private static async Task<FailureOr<RoutingVerificationReport>> VerifyAsync(
        IManagementTestHost<T> host, string[] testUsers, string? type, string[]? languages = null)
    {
        var request = new RoutingVerificationRequest
        {
            TestUsers = [.. testUsers.Select(static user => new UserId(user))],
            Languages = languages ?? ["en", "hu"],
            Type = type is null ? null : new MessageType(type),
        };
        return await host.Service(TenantKey.None).VerifyAsync(request, Ct);
    }

    private static string[] Rows(RoutingVerificationReport report) => [.. report.Checks.Select(Describe)];

    private static string Describe(RoutingCheck check) =>
        $"{check.Type.Name} / {check.TestCase ?? "none"} / {OwnerOf(check.Owner)} / {TargetOf(check.Target)} / {check.Channel?.Name ?? "none"} / "
        + $"{check.Language ?? "none"} / {check.Outcome}" + (check.ErrorCode is { } code ? $" {code} {check.ErrorName}" : string.Empty);

    private static string OwnerOf(SubscriptionOwner? owner) =>
        owner is not { } known ? "none"
        : known.Company is { } company ? (company == Scenario.Acme ? "Company Acme" : "Company Globex")
        : known.User is { } user ? $"User {user.Value}"
        : "Default";

    private static string TargetOf(DeliveryTarget? target) =>
        target is { } known ? $"{(known.Kind == DeliveryTargetKind.User ? "u" : "c")}:{known.Id}" : "none";
}
