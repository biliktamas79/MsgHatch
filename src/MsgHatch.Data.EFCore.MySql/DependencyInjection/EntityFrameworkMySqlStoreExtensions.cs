using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.Data.EFCore.DependencyInjection;
using MsgHatch.Data.EFCore.Providers;
using MsgHatch.Domain.DependencyInjection;

namespace MsgHatch.Data.EFCore.MySql.DependencyInjection;

/// <summary>The setup method of the EF Core stores on MySQL (section 4.7, D60, D318, D320, D325).</summary>
public static class EntityFrameworkMySqlStoreExtensions
{
    /// <summary>
    /// Selects the EF Core stores on MySQL in one call: <c>UseEntityFrameworkStores</c> with <c>UseMySql</c> of
    /// <c>Microting.EntityFrameworkCore.MySql</c>, the dialect <see cref="MySqlStoreDialect"/>, and the migrations of
    /// <see cref="MsgHatchDbContext"/> in this package. <c>MigrateMsgHatchAsync</c> applies them. The tables have the prefix
    /// <c>MsgHatch</c> in the database of the connection, and the option <c>Schema</c> keeps its default (D326). Each time is
    /// a <c>datetime(6)</c>, which keeps microseconds (D319). The options bind from the section
    /// <c>EntityFramework</c> under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:EntityFramework</c>, and a
    /// value from code wins. The server version of the provider comes from <see cref="EntityFrameworkMySqlStoreOptions"/>,
    /// from the section <c>EntityFrameworkMySql</c>, by default <c>MsgHatch:EntityFrameworkMySql</c> (D509). The hook
    /// <paramref name="configureMySql"/> has the type <c>MySqlDbContextOptionsBuilder</c> of the provider, the one type of
    /// the provider in the public API (E-12 of D385, D325).
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="connectionString">The connection string of the MySQL database.</param>
    /// <param name="configureOptions">An optional change of the options of the stores in code.</param>
    /// <param name="configureMySql">An optional change of the MySQL options, for example a retry on a transient failure.</param>
    /// <returns>The builder.</returns>
    [RequiresUnreferencedCode(NotTrimSafe.EntityFrameworkCore)]
    [RequiresDynamicCode(NotTrimSafe.EntityFrameworkCore)]
    public static MsgHatchBuilder UseEntityFrameworkMySqlStores(
        this MsgHatchBuilder builder, string connectionString, Action<EntityFrameworkStoreOptions>? configureOptions = null,
        Action<MySqlDbContextOptionsBuilder>? configureMySql = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        return builder.UseEntityFrameworkStores(UseMySql(builder, connectionString, typeof(MySqlStoreDialect).Assembly, configureMySql), configureOptions);
    }

    /// <summary>
    /// Selects the EF Core stores on MySQL as <see cref="UseEntityFrameworkMySqlStores(MsgHatchBuilder, string, Action{EntityFrameworkStoreOptions}?, Action{MySqlDbContextOptionsBuilder}?)"/>
    /// does, with the inbox in the transaction of the context <typeparamref name="TContext"/> of the host (D331, D332). The
    /// host registers the context on the same database, for example with <c>AddDbContext</c>, and maps the inbox in its
    /// model with <c>modelBuilder.MapMsgHatchInbox(this)</c>. The context gets the dialect and the MsgHatch options of the
    /// store contexts, and the inbox table has the prefix <c>MsgHatch</c>. The migrations of the host never contain the
    /// inbox table, so <c>MigrateMsgHatchAsync</c> still creates it (D320).
    /// </summary>
    /// <typeparam name="TContext">The context of the host.</typeparam>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="connectionString">The connection string of the store contexts. It names the MySQL database of the context of the host.</param>
    /// <param name="configureOptions">An optional change of the options of the stores in code.</param>
    /// <param name="configureMySql">An optional change of the MySQL options of the store contexts.</param>
    /// <returns>The builder.</returns>
    [RequiresUnreferencedCode(NotTrimSafe.EntityFrameworkCore)]
    [RequiresDynamicCode(NotTrimSafe.EntityFrameworkCore)]
    public static MsgHatchBuilder UseEntityFrameworkMySqlStores<TContext>(
        this MsgHatchBuilder builder, string connectionString, Action<EntityFrameworkStoreOptions>? configureOptions = null,
        Action<MySqlDbContextOptionsBuilder>? configureMySql = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        return builder.UseEntityFrameworkStores<TContext>(
            UseMySql(builder, connectionString, typeof(MySqlStoreDialect).Assembly, configureMySql), configureOptions);
    }

    /// <summary>
    /// Binds <see cref="EntityFrameworkMySqlStoreOptions"/> from the section <c>EntityFrameworkMySql</c> under the root of
    /// <c>AddMsgHatch</c> with its startup validation (D329), and gives the MySQL options of a MsgHatch context of a MySQL
    /// package: the connection, the server version of the options, the migrations in the assembly of the package, the
    /// dialect, and the character set of <see cref="MySqlStoreModelCustomizer"/>. The setup sets the server version,
    /// because the detection of the provider opens a connection, and the setup and the startup validation open none.
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="connectionString">The connection string.</param>
    /// <param name="migrationsAssembly">The assembly of the migrations of the context.</param>
    /// <param name="configureMySql">An optional change of the MySQL options.</param>
    /// <returns>The provider setup of the contexts.</returns>
    internal static Action<DbContextOptionsBuilder> UseMySql(
        MsgHatchBuilder builder, string connectionString, Assembly migrationsAssembly,
        Action<MySqlDbContextOptionsBuilder>? configureMySql = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(migrationsAssembly);
        builder.Services.AddOptions<EntityFrameworkMySqlStoreOptions>()
            .BindConfiguration(builder.SectionPathOf(EntityFrameworkMySqlStoreOptions.SectionKey)).ValidateOnStart();
        builder.Services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<EntityFrameworkMySqlStoreOptions>, EntityFrameworkMySqlStoreOptionsValidator>());
        return options => options.UseMySql(connectionString, ServerVersionOf(options), mysql =>
            {
                mysql.MigrationsAssembly(migrationsAssembly);
                configureMySql?.Invoke(mysql);
            })
            .UseEntityFrameworkStoreDialect(MySqlStoreDialect.Instance)
            .ReplaceService<IModelCustomizer, MySqlStoreModelCustomizer>();
    }

    /// <summary>
    /// The server version of <see cref="EntityFrameworkMySqlStoreOptions"/> in the services of the host, which the options
    /// of each MsgHatch context carry as their application service provider.
    /// </summary>
    private static ServerVersion ServerVersionOf(DbContextOptionsBuilder options)
    {
        var services = options.Options.FindExtension<CoreOptionsExtension>()?.ApplicationServiceProvider
            ?? throw new InvalidOperationException(
                "The MySQL setup reads EntityFrameworkMySqlStoreOptions from the application service provider of the context options, and these options have none.");
        return ServerVersion.Parse(services.GetRequiredService<IOptions<EntityFrameworkMySqlStoreOptions>>().Value.ServerVersion);
    }
}
