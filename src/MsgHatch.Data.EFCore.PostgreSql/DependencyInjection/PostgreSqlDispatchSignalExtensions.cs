using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using Npgsql;

namespace MsgHatch.Data.EFCore.PostgreSql.DependencyInjection;

/// <summary>The setup method of the PostgreSQL dispatch signal (section 4.7, D334).</summary>
public static class PostgreSqlDispatchSignalExtensions
{
    /// <summary>
    /// Selects <see cref="PostgreSqlDispatchSignal"/> on the connection string of the PostgreSQL store contexts, with or
    /// without the inbox in the transaction of the host (D334). Each host of the system calls it on the same database, also
    /// on another machine. The startup validation fails when the EF Core stores are not on PostgreSQL, and when
    /// <see cref="DispatchOptions.EnablePolling"/> is false for the inbox or the outbox, because a notification while the
    /// signal does not listen reaches a loop only through its poll (D190).
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <returns>The builder.</returns>
    [RequiresUnreferencedCode(NotTrimSafe.EntityFrameworkCore)]
    [RequiresDynamicCode(NotTrimSafe.EntityFrameworkCore)]
    public static MsgHatchBuilder UsePostgreSqlDispatchSignal(this MsgHatchBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return Use(builder, static services => new PostgreSqlDispatchSignal(ConnectionStringOfTheStores(services), TimeOf(services), LoggerOf(services)));
    }

    /// <summary>
    /// Selects <see cref="PostgreSqlDispatchSignal"/> on a data source of the host, for example one with a password provider,
    /// with the checks of <see cref="UsePostgreSqlDispatchSignal(MsgHatchBuilder)"/> (D385). The data source connects to the
    /// database of the PostgreSQL store contexts. It has no multiplexing, because Npgsql does not wait for notifications in
    /// that mode, and the listening connection has its <c>Keepalive</c>. The host disposes the data source.
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="dataSource">The data source of the database of the stores.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException">The data source has multiplexing.</exception>
    [RequiresUnreferencedCode(NotTrimSafe.EntityFrameworkCore)]
    [RequiresDynamicCode(NotTrimSafe.EntityFrameworkCore)]
    public static MsgHatchBuilder UsePostgreSqlDispatchSignal(this MsgHatchBuilder builder, NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(dataSource);
        if (new NpgsqlConnectionStringBuilder(dataSource.ConnectionString).Multiplexing)
        {
            throw new ArgumentException("The data source of UsePostgreSqlDispatchSignal needs Multiplexing false, because Npgsql does not wait for notifications in that mode.", nameof(dataSource));
        }

        return Use(builder, services => new PostgreSqlDispatchSignal(dataSource, TimeOf(services), LoggerOf(services)));
    }

    private static MsgHatchBuilder Use(MsgHatchBuilder builder, Func<IServiceProvider, PostgreSqlDispatchSignal> signal)
    {
        builder.Services.AddOptions<PostgreSqlDispatchSignalSetupCheck>()
            .Validate<IServiceProvider>(
                static (_, services) => StoresAreOnPostgreSql(services),
                "UsePostgreSqlDispatchSignal needs the EF Core stores on PostgreSQL, for example with UseEntityFrameworkPostgreSqlStores, because the signal listens on their database.")
            .ValidateOnStart();
        RequirePolling<InboxOptions>(builder.Services, "Inbox");
        RequirePolling<OutboxOptions>(builder.Services, "Outbox");
        return builder.UseDispatchSignal(signal, nameof(UsePostgreSqlDispatchSignal));
    }

    private static TimeProvider TimeOf(IServiceProvider services) => services.GetRequiredService<TimeProvider>();

    private static ILogger<PostgreSqlDispatchSignal> LoggerOf(IServiceProvider services) =>
        services.GetService<ILogger<PostgreSqlDispatchSignal>>() ?? NullLogger<PostgreSqlDispatchSignal>.Instance;

    private static bool StoresAreOnPostgreSql(IServiceProvider services)
    {
        if (services.GetService<IDbContextFactory<MsgHatchDbContext>>() is not { } contexts)
        {
            return false;
        }

        using var context = contexts.CreateDbContext();
        return context.Database.IsNpgsql();
    }

    private static string ConnectionStringOfTheStores(IServiceProvider services)
    {
        using var context = services.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContext();
        return context.Database.GetConnectionString()!;
    }

    private static void RequirePolling<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceCollection services, string dispatcher)
        where TOptions : DispatchOptions =>
        services.AddOptions<TOptions>(dispatcher)
            .Validate(
                static options => options.EnablePolling,
                $"UsePostgreSqlDispatchSignal needs EnablePolling true in the dispatch options {dispatcher}, because a notification while the signal does not listen reaches a loop only through its poll (D190).")
            .ValidateOnStart();
}
