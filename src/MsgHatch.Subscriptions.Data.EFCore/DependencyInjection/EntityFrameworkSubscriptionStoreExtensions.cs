using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Data.EFCore;
using MsgHatch.Data.EFCore.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Subscriptions.DependencyInjection;

namespace MsgHatch.Subscriptions.Data.EFCore.DependencyInjection;

/// <summary>The setup method of the EF Core subscription store (section 4.7, D60).</summary>
public static class EntityFrameworkSubscriptionStoreExtensions
{
    /// <summary>
    /// Selects <see cref="EntityFrameworkSubscriptionStore"/>, with its logging wrapper, one instance for each tenant key,
    /// on a pooled <see cref="IDbContextFactory{TContext}"/> of <see cref="MsgHatchSubscriptionDbContext"/> with the
    /// options of <paramref name="configure"/> on a relational EF Core provider, for example
    /// <c>o =&gt; o.UseSqlite(connectionString)</c> (D318). It shares the
    /// <see cref="EntityFrameworkStoreOptions"/> of <c>UseEntityFrameworkStores</c> (D59): the options bind from the
    /// section <c>EntityFramework</c> under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:EntityFramework</c>.
    /// Only <c>MigrateMsgHatchAsync</c> changes the schema, with the migrations of a provider package or of the host,
    /// and the history table <c>__SubscriptionMigrations</c>, or
    /// <c>__MsgHatchSubscriptionMigrations</c> on a database with no schemas (D320, D326). The startup validation fails for a
    /// provider that is not relational (D182).
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">The options of the contexts, with the provider and its connection.</param>
    /// <returns>The builder.</returns>
    [RequiresUnreferencedCode(NotTrimSafe.EntityFrameworkCore)]
    [RequiresDynamicCode(NotTrimSafe.EntityFrameworkCore)]
    public static MsgHatchBuilder UseEntityFrameworkSubscriptionStore(this MsgHatchBuilder builder, Action<DbContextOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        EntityFrameworkStoreExtensions.AddOptions(builder, nameof(UseEntityFrameworkSubscriptionStore), configure: null);
        EntityFrameworkStoreExtensions.AddContexts<MsgHatchSubscriptionDbContext>(
            builder.Services, nameof(UseEntityFrameworkSubscriptionStore), configure, "SubscriptionMigrations");
        return builder.UseSubscriptionStore(
            static (services, key) => new EntityFrameworkSubscriptionStore(
                services.GetRequiredService<IDbContextFactory<MsgHatchSubscriptionDbContext>>(), key, services.GetRequiredService<ChannelSettingsJson>(),
                services.GetRequiredService<TimeProvider>(),
                services.GetServices<IExceptionClassifier<MsgHatchSubscriptionDbContext>>()),
            nameof(UseEntityFrameworkSubscriptionStore));
    }
}
