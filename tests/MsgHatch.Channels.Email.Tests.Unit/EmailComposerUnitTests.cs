using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Templates;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestRoutes;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The email composer (section 4.8, step 4), with a loader and an engine substitute.</summary>
public sealed partial class EmailComposerUnitTests
{
    private const string _unique = "Each address of To, Cc, and Bcc must be unique, with no regard to case.";

    private static readonly MessageType _type = new("TestEvent");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ComposerDoubles _doubles = new();

    [Fact]
    public async Task ComposeAsync_ThreeRoutes_CallsTheLoaderOneTimeWithAllRoutes()
    {
        // Arrange
        MessageRoute[] routes = [AnEmailRoute("u1"), AnEmailRoute("u2", "hu"), AnEmailRoute("u3")];

        // Act
        await _doubles.ComposeAsync(routes);

        // Assert
        Assert.Equal([routes], _doubles.LoadCalls);
    }

    [Fact]
    public async Task ComposeAsync_RoutesOfTwoLanguagesAndTwoScopes_CallsPrepareOneTimeForEachGroupInTheOrderOfItsFirstRoute()
    {
        // Arrange
        const string english = "en";
        const string hungarian = "hu";
        const string scope = "acme";
        MessageRoute[] routes =
        [
            AnEmailRoute("u1", english), AnEmailRoute("u2", hungarian), AnEmailRoute("u3", english), AnEmailRoute("u4", english, templateScope: scope),
        ];

        // Act
        await _doubles.ComposeAsync(routes);

        // Assert
        Assert.Equal(
            [(english, null), (hungarian, null), (english, scope)],
            _doubles.Prepares.Select(static request => (request.Language, request.Scope)).Distinct());
        Assert.Equal(9, _doubles.Prepares.Count);
    }

    [Fact]
    public async Task ComposeAsync_OneGroup_PreparesTheSubjectTheHtmlBodyAndTheOptionalTextBody()
    {
        // Act
        await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"));

        // Assert
        Assert.Equal(
            [
                new TemplateRequest(_type, "en", null, "subject", TemplatePartKind.PlainText),
                new TemplateRequest(_type, "en", null, "body", TemplatePartKind.Html),
                new TemplateRequest(_type, "en", null, "body", TemplatePartKind.PlainText, Optional: true),
            ],
            _doubles.Prepares);
    }

    [Fact]
    public async Task ComposeAsync_HtmlBodyFoundInTheDefaultLanguageWithNoScope_PreparesTheOptionalTextBodyInThatLanguageAndScope()
    {
        // Arrange
        const string defaultLanguage = "en";
        const string language = "hu";
        const string scope = "acme";
        _doubles.LookupOf = static request => request.Kind == TemplatePartKind.Html
            ? new TemplateLookup(request.Type, defaultLanguage, Scope: null, request.Part, request.Kind)
            : new TemplateLookup(request.Type, request.Language, request.Scope, request.Part, request.Kind);

        // Act
        await _doubles.ComposeAsync(AnEmailRoute("u1", language, templateScope: scope));

        // Assert
        Assert.Equal(
            [
                new TemplateRequest(_type, language, scope, "subject", TemplatePartKind.PlainText),
                new TemplateRequest(_type, language, scope, "body", TemplatePartKind.Html),
                new TemplateRequest(_type, defaultLanguage, null, "body", TemplatePartKind.PlainText, Optional: true),
            ],
            _doubles.Prepares);
    }

    [Fact]
    public async Task ComposeAsync_TwoRoutes_GivesAnEmailToTheAddressOfEachRouteWithItsRenderedParts()
    {
        // Arrange
        const string firstAddress = "client1@example.com";
        const string secondAddress = "client2@example.com";
        MessageRoute[] routes = [AnEmailRoute("u1", address: firstAddress), AnEmailRoute("u2", address: secondAddress)];

        // Act
        var result = await _doubles.ComposeAsync(routes);

        // Assert
        Assert.Equal(
            [
                EmailValue.Of(new EmailMessage { To = [An(firstAddress)], Subject = "Subject u1", HtmlBody = "<p>u1</p>", TextBody = "Text u1" }),
                EmailValue.Of(new EmailMessage { To = [An(secondAddress)], Subject = "Subject u2", HtmlBody = "<p>u2</p>", TextBody = "Text u2" }),
            ],
            result.Value.Select(static email => EmailValue.Of(email.Value)));
    }

    [Fact]
    public async Task ComposeAsync_RoutesOfTwoLanguages_RendersEachRouteWithItsPayloadAndTheCultureOfItsLanguage()
    {
        // Arrange
        const string english = "en";
        const string hungarian = "hu-HU";
        MessageRoute[] routes = [AnEmailRoute("u1", english), AnEmailRoute("u2", hungarian), AnEmailRoute("u3", english)];

        // Act
        await _doubles.ComposeAsync(routes);

        // Assert
        Assert.Equal(
            [("u1", english), ("u3", english), ("u2", hungarian)],
            _doubles.Renders.Select(static render => (render.Payload.Name, render.Culture.Name)).Distinct());
    }

    [Fact]
    public async Task ComposeAsync_RouteWithNoAddress_FailsThatRouteWithValidationFailedAndGivesTheOthersTheirEmails()
    {
        // Arrange
        MessageRoute[] routes = [AnEmailRoute("u1"), AnEmailRoute("u2", address: null), AnEmailRoute("u3", address: " ")];

        // Act
        var result = await _doubles.ComposeAsync(routes);

        // Assert
        Assert.Equal([0, 400, 400], result.Value.Select(CodeOf));
    }

    [Fact]
    public async Task ComposeAsync_RouteAddressAndToListOfTheSettings_SendsToTheRouteAddressAndThenToTheListInItsOrder_D351()
    {
        // Arrange
        const string routeAddress = "client1@example.com";
        var settings = new EmailChannelSettings(To: [An("Ödön Űr <odon@example.com>"), An("second@example.com")]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1", address: routeAddress, settings: settings));

        // Assert
        Assert.Equal([An(routeAddress), .. settings.To!], Assert.Single(result.Value).Value.To);
    }

    [Fact]
    public async Task ComposeAsync_NoRouteAddressAndAToList_SendsToTheListOnly_D351()
    {
        // Arrange
        var settings = new EmailChannelSettings(To: [An("first@example.com"), An("second@example.com")]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1", address: null, settings: settings));

        // Assert
        Assert.Equal(settings.To!, Assert.Single(result.Value).Value.To);
    }

    [Fact]
    public async Task ComposeAsync_NoRouteAddressAndAnEmptyToList_FailsThatRouteWithValidationFailed()
    {
        // Arrange
        var settings = new EmailChannelSettings(To: []); // no address at all

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1", address: null, settings: settings));

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, Assert.Single(result.Value).Failure?.Type);
    }

    [Fact]
    public async Task ComposeAsync_CcAndBccOfTheSettings_SendsTheCopiesOfTheSettings()
    {
        // Arrange
        var settings = new EmailChannelSettings(Cc: [An("cc1@example.com"), An("cc2@example.com")], Bcc: [An("bcc1@example.com"), An("bcc2@example.com")]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1", settings: settings));

        // Assert
        var email = Assert.Single(result.Value).Value;
        Assert.Equal((settings.Cc, settings.Bcc), (email.Cc, email.Bcc));
    }

    [Fact]
    public async Task ComposeAsync_ReplyToOfTheSettingsAndOfTheSenderOptions_SendsTheReplyToOfTheSettings_D354()
    {
        // Arrange
        _doubles.Sender = new EmailSenderOptions { ReplyTo = "options@example.com" };
        var settings = new EmailChannelSettings(ReplyTo: [An("acme@example.com"), An("Acme Help <help@example.com>")]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1", settings: settings));

        // Assert
        Assert.Equal(settings.ReplyTo!, Assert.Single(result.Value).Value.ReplyTo!);
    }

    [Fact]
    public async Task ComposeAsync_NoReplyToInTheSettings_SendsTheReplyToOfTheSenderOptions_D354()
    {
        // Arrange
        const string replyTo = "Support <support@example.com>";
        _doubles.Sender = new EmailSenderOptions { ReplyTo = replyTo };

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal([An(replyTo)], Assert.Single(result.Value).Value.ReplyTo!);
    }

    [Fact]
    public async Task ComposeAsync_SenderOptionsWithAFrom_SendsFromThatAddress_D354()
    {
        // Arrange
        const string from = "Példa Kft. <noreply@example.com>";
        _doubles.Sender = new EmailSenderOptions { From = from };

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(An(from), Assert.Single(result.Value).Value.From);
    }

    [Fact]
    public async Task ComposeAsync_NoSenderOptions_SendsNoFromAndNoReplyTo()
    {
        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        var email = Assert.Single(result.Value).Value;
        Assert.Equal(((EmailAddress?)null, (IReadOnlyList<EmailAddress>?)null), (email.From, email.ReplyTo));
    }

    [Fact]
    public async Task ComposeAsync_BadAddressOfTheDirectoryForOneRoute_FailsOnlyThatRouteWithValidationFailed_D355()
    {
        // Arrange
        MessageRoute[] routes = [AnEmailRoute("u1"), AnEmailRoute("u2", address: "a@acme.example, b@acme.example"), AnEmailRoute("u3", address: "client3@example.com")];

        // Act
        var result = await _doubles.ComposeAsync(routes);

        // Assert
        Assert.Equal([0, 400, 0], result.Value.Select(CodeOf));
        Assert.DoesNotContain(_doubles.Renders, static render => render.Payload.Name == "u2");
    }

    [Fact]
    public async Task ComposeAsync_RouteAddressThatIsAlsoInTheToList_FailsThatRouteWithValidationFailed_D355()
    {
        // Arrange
        var settings = new EmailChannelSettings(To: [An("CLIENT1@example.com")]); // the route address in other letter case

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1", address: "client1@example.com", settings: settings));

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, Assert.Single(result.Value).Failure?.Type);
    }

    public static TheoryData<string, DeliveryTarget, string?, EmailChannelSettings, string> BadAddressSourceRows => new()
    {
        {
            "a bad address of the directory", new DeliveryTarget(DeliveryTargetKind.User, "u1"), "a@acme.example, b@acme.example", new EmailChannelSettings(),
            "Address 1 of To must have no at sign in its display name. Address 1 of To is the address of user u1, and the other addresses come from the email settings of the route."
        },
        {
            "a duplicate of the settings with no route address", new DeliveryTarget(DeliveryTargetKind.User, "u1"), null, DuplicateSecondTo(),
            $"{_unique} Address 2 of To is the same as address 1 of To. The addresses come from the email settings of the route to user u1."
        },
        {
            "a duplicate of the settings with an address of a company", new DeliveryTarget(DeliveryTargetKind.Company, "c1"), "client1@example.com", DuplicateSecondTo(),
            $"{_unique} Address 3 of To is the same as address 2 of To. Address 1 of To is the address of company c1, and the other addresses come from the email settings of the route."
        },
        {
            "a tenant target", new DeliveryTarget(DeliveryTargetKind.Tenant, ""), null, DuplicateSecondTo(),
            $"{_unique} Address 2 of To is the same as address 1 of To. The addresses come from the email settings of the route to the tenant."
        },
        {
            "an address target with a name", new DeliveryTarget(DeliveryTargetKind.Addresses, "Sales"), null, DuplicateSecondTo(),
            $"{_unique} Address 2 of To is the same as address 1 of To. The addresses come from the email settings of the route to the address lists Sales."
        },
        {
            "an address target with no name", new DeliveryTarget(DeliveryTargetKind.Addresses, ""), null, DuplicateSecondTo(),
            $"{_unique} Address 2 of To is the same as address 1 of To. The addresses come from the email settings of the route to the address lists."
        },
    };

    [Theory]
    [MemberData(nameof(BadAddressSourceRows))]
    public async Task ComposeAsync_BadAddress_NamesItsSourceAndTheTargetAndNoAddress_D355(
        string row, DeliveryTarget target, string? address, EmailChannelSettings settings, string expectedMessage)
    {
        // Arrange
        var route = AnEmailRoute("u1", address: address, settings: settings) with { Target = target };

        // Act
        var result = await _doubles.ComposeAsync(route);

        // Assert
        var error = Assert.Single(result.Value).Failure;
        Assert.Equal((row, 400, expectedMessage, false), (row, error?.Type.Code, error?.Message, error?.Message?.Contains('@', StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ComposeAsync_LoaderError_IsTheOuterError()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        _doubles.LoadResult = _ => error;

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"));

        // Assert
        Assert.Same(error, result.Failure);
        await _doubles.Engine.DidNotReceiveWithAnyArgs().PrepareAsync(default!, Ct);
    }

    [Fact]
    public async Task ComposeAsync_LoaderGivesAnotherNumberOfPayloads_FailsWithAnOuterValidationFailed()
    {
        // Arrange
        _doubles.LoadResult = static _ => FailureOr<IReadOnlyList<TestPayload>>.ForValue([new TestPayload("u1")]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"));

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, result.Failure?.Type);
        await _doubles.Engine.DidNotReceiveWithAnyArgs().PrepareAsync(default!, Ct);
    }

    [Fact]
    public async Task ComposeAsync_LoaderGivesANullPayload_FailsThatRouteWithValidationFailed()
    {
        // Arrange
        _doubles.LoadResult = static _ => FailureOr<IReadOnlyList<TestPayload>>.ForValue([new TestPayload("u1"), null!]);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"));

        // Assert
        Assert.Equal([0, 400], result.Value.Select(CodeOf));
    }

    [Fact]
    public async Task ComposeAsync_MissingTemplateOfOneGroup_FailsOnlyTheMessagesOfThatGroupWithNotFound()
    {
        // Arrange
        _doubles.PrepareResult = request => request.Language == "hu" ? new Failure(FailureTypes.NotFound) : _doubles.TheTemplate(request);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1", "en"), AnEmailRoute("u2", "hu"), AnEmailRoute("u3", "en"), AnEmailRoute("u4", "hu"));

        // Assert
        Assert.Equal([0, 404, 0, 404], result.Value.Select(CodeOf));
        await _doubles.Engine.Received(1).PrepareAsync(new TemplateRequest(_type, "hu", null, "subject", TemplatePartKind.PlainText), Ct);
        await _doubles.Engine.DidNotReceive().PrepareAsync(Arg.Is<TemplateRequest>(static request => request.Language == "hu" && request.Part == "body"), Ct);
    }

    [Theory]
    [InlineData("xx-unknown")]
    [InlineData("hu-hu")] // D576: a predefined culture in another case
    [InlineData("HU")] // D576
    [InlineData("hu_hu")] // D576: the name of the culture of the form of ICU, with an underscore
    [InlineData("")] // D576: the name of the invariant culture, which a directory can give
    public async Task ComposeAsync_UnknownLanguage_FailsOnlyTheMessagesOfThatGroupWithValidationFailedAndPreparesNoTemplateForIt(string language)
    {
        // Arrange
        MessageRoute[] routes = [AnEmailRoute("u1", "en"), AnEmailRoute("u2", language)];

        // Act
        var result = await _doubles.ComposeAsync(routes);

        // Assert
        Assert.Equal([0, 400], result.Value.Select(CodeOf));
        Assert.Equal(["en"], _doubles.Prepares.Select(static request => request.Language).Distinct());
    }

    [Fact]
    public async Task ComposeAsync_LanguageInAnotherCaseBeforeTheNameOfItsCulture_FailsOnlyTheRouteInAnotherCase_D576()
    {
        // Arrange
        MessageRoute[] routes = [AnEmailRoute("u1", "hu-hu"), AnEmailRoute("u2", "hu-HU")]; // D576: hu-hu is the culture hu-HU in another case

        // Act
        var result = await _doubles.ComposeAsync(routes);

        // Assert
        Assert.Equal([400, 0], result.Value.Select(CodeOf));
        Assert.Equal(["hu-HU"], _doubles.Prepares.Select(static request => request.Language).Distinct());
    }

    [Fact]
    public async Task ComposeAsync_RenderErrorForOneRoute_FailsOnlyThatRoute()
    {
        // Arrange
        _doubles.RenderResult = static (_, payload) => payload.Name == "u2" ? new Failure(FailureTypes.TemplateInvalid) : "part";

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2"));

        // Assert
        Assert.Equal([0, 422], result.Value.Select(CodeOf));
    }

    [Theory]
    [InlineData("Your order\n", "Your order", "a final line break of the subject file")]
    [InlineData("Your order\r\nBcc: other@example.com", "Your order Bcc: other@example.com", "a CR LF in a payload value")]
    [InlineData("First\rSecond\u2028Third", "First Second Third", "a CR and a line separator")]
    public async Task ComposeAsync_SubjectWithALineBreak_GivesTheSubjectOnOneLine_G1(string rendered, string expected, string row)
    {
        // Arrange
        var parts = _doubles.RenderResult;
        _doubles.RenderResult = (request, payload) => request.Part == "subject" ? rendered : parts(request, payload);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal((row, expected), (row, Assert.Single(result.Value).Value.Subject));
    }

    [Fact]
    public async Task ComposeAsync_PlainTextFormat_GivesOnlyTheTextBody()
    {
        // Arrange
        var route = AnEmailRoute("u1", format: EmailFormat.PlainText);

        // Act
        var result = await _doubles.ComposeAsync(route);

        // Assert
        Assert.Equal(EmailValue.Of(new EmailMessage
        {
            To = [An("client1@example.com")],
            Subject = "Subject u1",
            HtmlBody = null,
            TextBody = "Text u1",
        }), EmailValue.Of(Assert.Single(result.Value).Value));
        Assert.DoesNotContain(_doubles.Renders, static render => render.Request.Kind == TemplatePartKind.Html);
    }

    [Fact]
    public async Task ComposeAsync_HtmlFormatAndNoTextPart_GivesOnlyTheHtmlBody()
    {
        // Arrange
        _doubles.PrepareResult = NoTextPart;

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal(EmailValue.Of(new EmailMessage
        {
            To = [An("client1@example.com")],
            Subject = "Subject u1",
            HtmlBody = "<p>u1</p>",
            TextBody = null,
        }), EmailValue.Of(Assert.Single(result.Value).Value));
    }

    [Fact]
    public async Task ComposeAsync_PlainTextFormatAndNoTextPart_FailsThatRouteWithTemplateInvalid()
    {
        // Arrange
        _doubles.PrepareResult = NoTextPart;

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"), AnEmailRoute("u2", format: EmailFormat.PlainText));

        // Assert
        Assert.Equal([0, 422], result.Value.Select(CodeOf));
    }

    [Theory]
    [InlineData("subject", TemplatePartKind.PlainText)]
    [InlineData("body", TemplatePartKind.Html)]
    [InlineData("body", TemplatePartKind.PlainText)]
    public async Task ComposeAsync_RenderErrorOfOnePart_FailsTheRouteWithThatError(string part, TemplatePartKind kind)
    {
        // Arrange
        var defaultRender = _doubles.RenderResult;
        _doubles.RenderResult = (request, payload) =>
            request.Part == part && request.Kind == kind ? new Failure(FailureTypes.TemplateInvalid) : defaultRender(request, payload);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal([422], result.Value.Select(CodeOf));
    }

    [Theory]
    [InlineData("subject", TemplatePartKind.PlainText)]
    [InlineData("body", TemplatePartKind.Html)]
    public async Task ComposeAsync_MissingRequiredPart_FailsTheGroupWithNotFound(string part, TemplatePartKind kind)
    {
        // Arrange
        _doubles.PrepareResult = request => request.Part == part && request.Kind == kind ? new Failure(FailureTypes.NotFound) : _doubles.TheTemplate(request);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal([404], result.Value.Select(CodeOf));
        await _doubles.Engine.Received(1).PrepareAsync(new TemplateRequest(_type, "en", null, part, kind), Ct);
        await _doubles.Engine.DidNotReceive().PrepareAsync(Arg.Is<TemplateRequest>(static request => request.Optional), Ct);
    }

    [Fact]
    public async Task ComposeAsync_TextPartWithAnErrorThatIsNotNotFound_FailsTheGroupWithThatError()
    {
        // Arrange
        _doubles.PrepareResult = request => request.Part == "body" && request.Kind == TemplatePartKind.PlainText
            ? new Failure(FailureTypes.Unavailable)
            : _doubles.TheTemplate(request);

        // Act
        var result = await _doubles.ComposeAsync(AnEmailRoute("u1"));

        // Assert
        Assert.Equal([FailureTypes.Unavailable.Code], result.Value.Select(CodeOf));
    }

    private FailureOr<ITemplate<TestPayload>> NoTextPart(TemplateRequest request) =>
        request.Part == "body" && request.Kind == TemplatePartKind.PlainText ? new Failure(FailureTypes.NotFound) : _doubles.TheTemplate(request);

    private static int CodeOf(FailureOr<EmailMessage> email) => email.IsFailure ? email.Failure.Type.Code : 0;

    private static EmailChannelSettings DuplicateSecondTo() => new(To: [An("client2@example.com"), An("CLIENT2@example.com")]);
}
