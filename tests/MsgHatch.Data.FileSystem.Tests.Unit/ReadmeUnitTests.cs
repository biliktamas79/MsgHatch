using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Data.FileSystem.DependencyInjection;
using MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Data.FileSystem.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests : IDisposable
{
    private readonly string _rootPath = StoreFolders.New();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => StoreFolders.Delete(_rootPath);

    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() => ReadmeCheck.AssertOptionsTables(typeof(FileStoreOptions), typeof(FileAttachmentStoreOptions));

    [Fact]
    public async Task UseFileStores_SettingsOfTheReadme_ResolvesTheOutboxStore()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("options.json"));

        // Act
        #region readme:setup
        services.AddMsgHatch()
            .UseFileStores();
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.NotNull(provider.GetRequiredService<IOutboxStore>());
        Assert.Equal("data/msghatch", provider.GetRequiredService<IOptions<FileStoreOptions>>().Value.RootPath);
    }

    [Fact]
    public async Task UseFileStores_FolderInCode_UsesTheValueOfTheCode()
    {
        // Arrange
        var services = TestHost.CreateServices();

        // Act
        #region readme:setup-code
        services.AddMsgHatch()
            .UseFileStores("data/msghatch");
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.Equal("data/msghatch", provider.GetRequiredService<IOptions<FileStoreOptions>>().Value.RootPath);
    }

    [Fact]
    public async Task UseFileAttachmentStore_FolderInCode_SavesUnderTheFolder()
    {
        // Arrange
        var services = TestHost.CreateServices();

        // Act
        #region readme:attachments-setup
        services.AddMsgHatch()
            .UseFileStores("data/msghatch")
            .UseFileAttachmentStore("data/attachments");
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.Equal("data/attachments", provider.GetRequiredService<IOptions<FileAttachmentStoreOptions>>().Value.RootPath);
    }

    [Fact]
    public async Task UseFileAttachmentStore_SettingsOfTheReadme_BindsTheRootPath()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("attachment-options.json"));
        services.AddMsgHatch().UseFileAttachmentStore();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<FileAttachmentStoreOptions>>().Value;

        // Assert
        Assert.Equal("data/attachments", options.RootPath);
    }

    /// <summary>The crash rule of the README: the next add of the same id finishes the add that a stop of the process cut (D519).</summary>
    [Fact]
    public async Task UseFileStores_AddAgainAfterAStopBetweenTheIdMarkerAndTheRename_StoresTheMessage_D519()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch()
            .AddTestChannel()
            .UseFileStores(_rootPath)
            .AddMessage("TestEvent", 2, TestJsonContext.Default.TestEvent, static m => m
                .WithRouter(static (_, _) => Substitute.For<IMessageRouter<TestEvent>>())
                .AsChannel<TestEnvelope, TestEnvelopeComposer>(TestChannel.Id, "TestEnvelope", 1, TestJsonContext.Default.TestEnvelope));
        await using var provider = services.Build();
        var outbox = provider.GetRequiredService<IOutboxStore>();
        var message = TestMessages.AnOutgoingMessage(channel: TestChannel.Id);
        await outbox.AddAsync([message], Ct);
        StoppedAdds.StopBeforeTheRename(
            Path.Combine(_rootPath, "outbox", "^test"),
            Path.Combine(_rootPath, "outbox", "ids", "no-tenant", message.Delivery.Id.ToString("D")),
            Assert.Single(StoreFolders.MessageFiles(_rootPath, "outbox"))); // the process stopped between the id marker and the rename

        // Act
        var error = await outbox.AddAsync([message], Ct);

        // Assert
        var claimed = await provider.GetRequiredService<IOutboxDispatchStore>()
            .ClaimDueAsync(TestChannel.Id, 10, TestHost.Start.UtcDateTime, TimeSpan.FromSeconds(30), Ct);
        Assert.Equal(((FailureType?)null, message.Delivery.Id), (error?.Type, Assert.Single(claimed.Value.Messages).Delivery.Id));
    }
}
