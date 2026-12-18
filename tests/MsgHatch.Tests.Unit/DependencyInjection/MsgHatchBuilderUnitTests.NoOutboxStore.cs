using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.DependencyInjection;

/// <summary>The in-process management interfaces of a host with no outbox store, for example an admin host with no role (D230, D385).</summary>
public sealed partial class MsgHatchBuilderUnitTests
{
    public static TheoryData<string> ManagementMemberRows =>
    [
        "IDeliveryQueries.GetChannelsAsync",
        "IDeliveryQueries.GetTrafficAsync",
        "IDeliveryQueries.GetReceivedMessagesAsync",
        "IDeliveryQueries.GetOutgoingMessagesAsync",
        "IDeliveryQueries.GetOutgoingMessageAsync",
        "IDeliveryQueries.GetReceivedContentAsync",
        "IDeliveryQueries.GetOutgoingContentAsync",
        "IDeliveryQueries.GetOutgoingAttachmentAsync",
        "IDeliveryCommands.PauseChannelAsync",
        "IDeliveryCommands.ResumeChannelAsync",
        "IDeliveryCommands.RetryReceivedAsync",
        "IDeliveryCommands.CancelReceivedAsync",
        "IDeliveryCommands.RetryOutgoingAsync",
        "IDeliveryCommands.CancelOutgoingAsync",
        "IDeliveryCommands.DeleteTestDataAsync",
        "IDeliveryCommands.PurgeAsync",
        "IRegistryQueries.GetChannelsAsync",
        "IRegistryQueries.GetChannelHistoryAsync",
        "IRegistryQueries.GetMessageTypesAsync",
        "IRegistryCommands.CheckChannelAsync",
        "IRegistryCommands.SaveChannelAsync",
        "IRegistryCommands.SaveMessageTypeAsync",
        "IRegistryCommands.ResetChannelAsync",
        "IRegistryCommands.ResetMessageTypeAsync",
    ];

    [Theory]
    [MemberData(nameof(ManagementMemberRows))]
    public async Task AddMsgHatch_HostWithNoRoleAndNoOutboxStore_GivesNotFoundAtEachCallOfTheInProcessManagers_D385(string member)
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static options => options.Roles = MsgHatchRoles.None); // no setup method selects an outbox store
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var error = await ErrorOfAsync(scope.ServiceProvider, member);

        // Assert
        Assert.Equal(FailureTypes.NotFound, error?.Type);
    }

    private static async ValueTask<Failure?> ErrorOfAsync(IServiceProvider services, string member)
    {
        var delivery = services.GetRequiredKeyedService<IDeliveryQueries>(TenantKey.None);
        var deliveryCommands = services.GetRequiredKeyedService<IDeliveryCommands>(TenantKey.None);
        var registry = services.GetRequiredKeyedService<IRegistryQueries>(TenantKey.None);
        var registryCommands = services.GetRequiredKeyedService<IRegistryCommands>(TenantKey.None);
        var id = Guid.NewGuid();
        var type = new MessageType("TestEvent");
        return member switch
        {
            "IDeliveryQueries.GetChannelsAsync" => (await delivery.GetChannelsAsync(Ct)).Failure,
            "IDeliveryQueries.GetTrafficAsync" => (await delivery.GetTrafficAsync(new TrafficQuery(), Ct)).Failure,
            "IDeliveryQueries.GetReceivedMessagesAsync" => (await delivery.GetReceivedMessagesAsync(new InboxQuery(), Ct)).Failure,
            "IDeliveryQueries.GetOutgoingMessagesAsync" => (await delivery.GetOutgoingMessagesAsync(new OutboxQuery(), Ct)).Failure,
            "IDeliveryQueries.GetOutgoingMessageAsync" => (await delivery.GetOutgoingMessageAsync(id, Ct)).Failure,
            "IDeliveryQueries.GetReceivedContentAsync" => (await delivery.GetReceivedContentAsync(id, Ct)).Failure,
            "IDeliveryQueries.GetOutgoingContentAsync" => (await delivery.GetOutgoingContentAsync(id, Ct)).Failure,
            "IDeliveryQueries.GetOutgoingAttachmentAsync" => (await delivery.GetOutgoingAttachmentAsync(id, 0, Ct)).Failure,
            "IDeliveryCommands.PauseChannelAsync" => await deliveryCommands.PauseChannelAsync(TestChannel.Id, "maintenance", Ct),
            "IDeliveryCommands.ResumeChannelAsync" => await deliveryCommands.ResumeChannelAsync(TestChannel.Id, Ct),
            "IDeliveryCommands.RetryReceivedAsync" => (await deliveryCommands.RetryReceivedAsync(new InboxQuery(), Ct)).Failure,
            "IDeliveryCommands.CancelReceivedAsync" => (await deliveryCommands.CancelReceivedAsync(new InboxQuery(), Ct)).Failure,
            "IDeliveryCommands.RetryOutgoingAsync" => (await deliveryCommands.RetryOutgoingAsync(new OutboxQuery(), Ct)).Failure,
            "IDeliveryCommands.CancelOutgoingAsync" => (await deliveryCommands.CancelOutgoingAsync(new OutboxQuery(), Ct)).Failure,
            "IDeliveryCommands.DeleteTestDataAsync" => (await deliveryCommands.DeleteTestDataAsync(Ct)).Failure,
            "IDeliveryCommands.PurgeAsync" => (await deliveryCommands.PurgeAsync(TestHost.Start.UtcDateTime, 100, Ct)).Failure,
            "IRegistryQueries.GetChannelsAsync" => (await registry.GetChannelsAsync(Ct)).Failure,
            "IRegistryQueries.GetChannelHistoryAsync" => (await registry.GetChannelHistoryAsync(TestChannel.Id, Ct)).Failure,
            "IRegistryQueries.GetMessageTypesAsync" => (await registry.GetMessageTypesAsync(Ct)).Failure,
            "IRegistryCommands.CheckChannelAsync" => (await registryCommands.CheckChannelAsync(TestChannel.Id, Ct)).Failure,
            "IRegistryCommands.SaveChannelAsync" => (await registryCommands.SaveChannelAsync(
                new ChannelEntry(TestChannel.Id, null, null, Enabled: false, Revision: 0, default), Ct)).Failure,
            "IRegistryCommands.SaveMessageTypeAsync" => (await registryCommands.SaveMessageTypeAsync(
                new MessageTypeEntry(type, null, null, Enabled: false, [], Revision: 0, default), Ct)).Failure,
            "IRegistryCommands.ResetChannelAsync" => await registryCommands.ResetChannelAsync(TestChannel.Id, Ct),
            "IRegistryCommands.ResetMessageTypeAsync" => await registryCommands.ResetMessageTypeAsync(type, Ct),
            _ => throw new ArgumentOutOfRangeException(nameof(member), member, "The row names no member."),
        };
    }
}
