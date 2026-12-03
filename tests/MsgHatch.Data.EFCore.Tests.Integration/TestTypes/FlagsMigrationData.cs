using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Data.EFCore.Tests.Integration.TestTypes;

/// <summary>The rows of a test of the migration <c>FlagsAsNumber</c> of a provider package (D375).</summary>
public static class FlagsMigrationData
{
    /// <summary>Adds a normal message and a test message to the inbox and to the outbox, through the stores of the services.</summary>
    public static async Task AddANormalAndATestMessageAsync(IServiceProvider services, CancellationToken ct)
    {
        var contexts = services.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>();
        var json = new MsgHatchJson(TestContentTypes.ARegistry());
        var inbox = new EntityFrameworkInboxStore(contexts, json).For(TenantKey.None);
        await inbox.AddAsync(TestMessages.AReceivedMessage(new TestEvent("normal")), ct);
        await inbox.AddAsync(TestMessages.AReceivedMessage(new TestEvent("test"), flags: MessageFlags.Test), ct);
        await new EntityFrameworkOutboxStore(contexts, json).For(TenantKey.None)
            .AddAsync([TestMessages.AnOutgoingMessage(), TestMessages.AnOutgoingMessage(flags: MessageFlags.Test)], ct);
    }
}
