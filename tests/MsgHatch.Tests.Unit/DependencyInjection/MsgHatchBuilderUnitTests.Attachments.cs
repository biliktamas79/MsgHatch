using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.DependencyInjection;

/// <summary>The selection of the attachment store, and the startup validation of a content type with attachments (D604, D609).</summary>
public sealed partial class MsgHatchBuilderUnitTests
{
    private const string _attachmentContentType = "Test:TestEnvelope";

    [Fact]
    public async Task AddAttachmentContentType_ExpiryAndAStore_PassesTheStartupValidation_D609()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseInMemoryStores().UseInMemoryAttachmentStore()
            .AddAttachmentContentType(_attachmentContentType);
        services.Configure<RetryOptions>(_attachmentContentType, static o => o.Expiry = TimeSpan.FromDays(2));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task AddAttachmentContentType_NoExpiry_FailsTheStartupValidationWithTheContentTypeAndTheKey_D609()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseInMemoryStores().UseInMemoryAttachmentStore()
            .AddAttachmentContentType(_attachmentContentType); // no Expiry in the retry options of the content type
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        var failure = Assert.Single(Assert.IsType<OptionsValidationException>(exception).Failures);
        Assert.Equal(
            (true, true),
            (failure.StartsWith("The content type Test:TestEnvelope can attach files, so its retry options must have an Expiry", StringComparison.Ordinal),
                failure.Contains("Set MsgHatch:Retry:Test:TestEnvelope:Expiry", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AddAttachmentContentType_NoAttachmentStore_FailsTheStartupValidation_D604()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseInMemoryStores()
            .AddAttachmentContentType(_attachmentContentType); // no attachment store
        services.Configure<RetryOptions>(_attachmentContentType, static o => o.Expiry = TimeSpan.FromDays(2));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.StartsWith(
            "The content types Test:TestEnvelope can attach files, so a setup method must select an IAttachmentStore (D604).",
            Assert.Single(Assert.IsType<OptionsValidationException>(exception).Failures),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task UseAttachmentStore_SecondSelection_NamesBothSetupMethods_D62()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.Roles = MsgHatchRoles.Consumer).UseInMemoryStores().UseInMemoryAttachmentStore()
            .UseAttachmentStore(static _ => new InMemoryAttachmentStore(TestHost.NewFakeTime()));
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.StartsWith(
            "UseInMemoryAttachmentStore and UseAttachmentStore select an implementation of IAttachmentStore.",
            Assert.Single(Assert.IsType<OptionsValidationException>(exception).Failures),
            StringComparison.Ordinal);
    }
}
