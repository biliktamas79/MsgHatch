using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Management;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using OptionsFailures = MsgHatch.Tests.Unit.TestTypes.OptionsFailures;

namespace MsgHatch.Channels.Email.Tests.Unit.DependencyInjection;

/// <summary>The attachments of an email registration in the setup (D607, D609, D610).</summary>
public sealed partial class EmailExtensionsUnitTests
{
    public static TheoryData<string, Action<EmailAttachmentBuilder<OrderEmail>>> AttachmentRows => new()
    {
        { "files of the host", static a => a.WithAttachments(static _ => null) },
        { "a rendered part", static a => a.WithRenderedAttachment("invite", "invite.ics", "text/calendar") },
        { "static files", static a => a.WithStaticAttachments() },
    };

    public static TheoryData<string, Action<EmailAttachmentBuilder<OrderEmail>>> InvalidRenderedAttachmentRows => new()
    {
        { "the part subject", static a => a.WithRenderedAttachment("subject", "invite.ics", "text/calendar") },
        { "the part body", static a => a.WithRenderedAttachment("body", "invite.ics", "text/calendar") },
        { "the part attachments of the static files", static a => a.WithRenderedAttachment("attachments", "invite.ics", "text/calendar") },
        { "a second part of one name", static a => a.WithRenderedAttachment("invite", "a.ics", "text/calendar").WithRenderedAttachment("invite", "b.ics", "text/calendar") },
        { "a file name with a slash", static a => a.WithRenderedAttachment("invite", "a/b.ics", "text/calendar") },
        { "a content type with no slash", static a => a.WithRenderedAttachment("invite", "invite.ics", "calendar") },
    };

    [Theory]
    [MemberData(nameof(AttachmentRows))]
    public async Task AsEmail_AttachmentsAndNoExpiry_FailsTheStartupValidationWithTheContentType_D609(
        string row, Action<EmailAttachmentBuilder<OrderEmail>> attachments)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates().UseInMemoryAttachmentStore()
            .AddTestEvent(m => m.WithPayload<OrderEmail, TestOrderLoader>(p => p.AsEmail("OrderEmail", attachments: attachments))); // no Expiry
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Equal(
            (row, true),
            (row, Assert.IsType<OptionsValidationException>(exception).Failures.Any(static failure =>
                failure.StartsWith("The content type Email:OrderEmail can attach files", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task AsEmail_AttachmentsAndAnExpiry_PassesTheStartupValidation_D609()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:Retry:Email:OrderEmail:Expiry"] = "2.00:00:00" });
        services.AddMsgHatchWithStores().UseTestTemplates().UseInMemoryAttachmentStore()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail(
                "OrderEmail", attachments: static a => a.WithAttachments(static _ => null))));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task AsEmail_RenderedAttachment_DeclaresAnOptionalPlainTextPartForTheTemplateQueries_D607()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail(
                "OrderEmail", attachments: static a => a.WithRenderedAttachment("invite", "invite.ics", "text/calendar"))));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var parts = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplatePartsAsync(new MessageType("TestEvent"), Ct);

        // Assert
        Assert.Equal(
            "subject PlainText; body Html; body PlainText; invite PlainText",
            string.Join("; ", parts.Value.Select(static part => $"{part.Part.Name} {part.Part.Kind}")));
    }

    [Fact]
    public async Task AsEmail_StaticAttachments_DeclaresTheOptionalPlainTextPartAttachmentsForTheTemplateQueries_D614()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatchWithStores().UseTestTemplates()
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail(
                "OrderEmail", attachments: static a => a.WithStaticAttachments())));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var parts = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplatePartsAsync(new MessageType("TestEvent"), Ct);

        // Assert
        Assert.Equal(
            "subject PlainText; body Html; body PlainText; attachments PlainText",
            string.Join("; ", parts.Value.Select(static part => $"{part.Part.Name} {part.Part.Kind}")));
    }

    [Theory]
    [MemberData(nameof(InvalidRenderedAttachmentRows))]
    public void WithRenderedAttachment_ArgumentThatBreaksARule_ThrowsArgumentException(string row, Action<EmailAttachmentBuilder<OrderEmail>> attachments)
    {
        // Arrange
        var services = TestHost.CreateServices();
        var builder = services.AddMsgHatchWithStores();

        // Act
        var exception = Record.Exception(() => builder.AddTestEvent(m => m.WithPayload<OrderEmail, TestOrderLoader>(p => p.AsEmail("OrderEmail", attachments: attachments))));

        // Assert
        Assert.Equal((row, typeof(ArgumentException)), (row, exception?.GetType()));
    }

    [Fact]
    public async Task AsEmail_AttachmentsAndTheSectionEmailAttachments_BindsTheLimits_D610()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["MsgHatch:EmailAttachments:MaxCount"] = "3",
            ["MsgHatch:EmailAttachments:MaxTotalBytes"] = "1000",
        });
        services.AddMsgHatchWithStores().AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail(
            "OrderEmail", attachments: static a => a.WithAttachments(static _ => null))));
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<EmailAttachmentOptions>>().Value;

        // Assert
        Assert.Equal((3, 1000), (options.MaxCount, options.MaxTotalBytes));
    }

    public static TheoryData<string, EmailAttachmentOptions, string[]> LimitOptionsRows => new()
    {
        { "MaxCount 1", new EmailAttachmentOptions { MaxCount = 1 }, [] },
        { "MaxCount 100", new EmailAttachmentOptions { MaxCount = 100 }, [] },
        { "MaxCount 0", new EmailAttachmentOptions { MaxCount = 0 }, ["MaxCount"] },
        { "MaxCount 101", new EmailAttachmentOptions { MaxCount = 101 }, ["MaxCount"] },
        { "MaxTotalBytes 1", new EmailAttachmentOptions { MaxTotalBytes = 1 }, [] },
        { "MaxTotalBytes 0", new EmailAttachmentOptions { MaxTotalBytes = 0 }, ["MaxTotalBytes"] },
    };

    [Theory]
    [MemberData(nameof(LimitOptionsRows))]
    public void Validate_LimitAtAndOutsideItsRange_FailsOnlyOutsideTheRange_D610(string row, EmailAttachmentOptions options, string[] expected)
    {
        // Arrange
        var validator = OptionsFailures.ValidatorOf<EmailAttachmentOptions>(static builder => builder
            .AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail(
                "OrderEmail", attachments: static a => a.WithAttachments(static _ => null)))));

        // Act
        var result = validator.Validate(null, options);

        // Assert
        Assert.Equal((row, string.Join(',', expected)), (row, string.Join(',', OptionsFailures.FailedProperties(result))));
    }
}
