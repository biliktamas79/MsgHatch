using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace MsgHatch.Data.MongoDb.DependencyInjection;

/// <summary>
/// Checks <see cref="MongoDbStoreOptions.ConnectionString"/> only when the setup makes the <see cref="IMongoClient"/>, so
/// a host with a client of its own needs no connection string (F-4 of D385). The setup makes the client when the last
/// registration of <see cref="IMongoClient"/> is the one of the setup, also when the host registers its client after the
/// setup. The check parses the connection string with no network call, and its failure has no part of the string.
/// </summary>
/// <param name="services">The registrations of the host, which the check reads at the validation.</param>
/// <param name="clientOfTheSetup">The factory of the client that the setup registers.</param>
internal sealed class MongoDbClientValidator(IServiceCollection services, Func<IServiceProvider, IMongoClient> clientOfTheSetup)
    : IValidateOptions<MongoDbStoreOptions>
{
    public ValidateOptionsResult Validate(string? name, MongoDbStoreOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !TheSetupMakesTheClient() || IsConnectionString(options.ConnectionString)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                "ConnectionString: ConnectionString must be a MongoDB connection string when the host registers no IMongoClient. Set it, or register an IMongoClient.");
    }

    private bool TheSetupMakesTheClient() =>
        ReferenceEquals(services.LastOrDefault(static service => service.ServiceType == typeof(IMongoClient))?.ImplementationFactory, clientOfTheSetup);

    private static bool IsConnectionString(string? text)
    {
        try
        {
            _ = new MongoUrl(text);
            return true;
        }
        catch (Exception exception) when (exception is MongoConfigurationException or ArgumentException)
        {
            return false;
        }
    }
}
