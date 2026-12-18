using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>
/// The startup validation of the setup (section 4.7): the outbox stores, one root of the configuration sections (D328),
/// one selection for each interface (D62), one value in code for each shared options class (D150), a registry settings
/// store for the stored registry (section 4.20), a tenant source for a storage for each tenant (D393), a tenant registry store for the stored tenants (D391), a dispatch store for each health check that reads one and a registered channel for each channel check (D432), one transport for each channel (D129), unique content types, unique message type names, and the rules of the channel
/// registrations and the payload loaders of each message type (D135). With the role
/// <see cref="MsgHatchRoles.Consumer"/>, a router for each message type (D95), and with the role
/// <see cref="MsgHatchRoles.Publisher"/>, at least one transport (D105). With no role, no message type and no outbox store
/// (D230).
/// </summary>
internal sealed class MsgHatchSetupValidator(IServiceProvider services, MsgHatchSetup setup) : IValidateOptions<MsgHatchSetupCheck>
{
    public ValidateOptionsResult Validate(string? name, MsgHatchSetupCheck options)
    {
        var roles = services.GetRequiredService<IOptions<MsgHatchOptions>>().Value.Roles;
        string[] failures =
        [
            .. roles == MsgHatchRoles.None ? MessageTypesOfAHostWithNoRole() : MissingOutboxStores(),
            .. MissingRegistrySettingsStore(),
            .. MissingTenantSource(),
            .. MissingTenantRegistryStore(),
            .. HealthChecksWithNoStore(),
            .. HealthChecksOfUnknownChannels(),
            .. AttachmentContentTypesWithNoExpiry(),
            .. MissingAttachmentStore(),
            .. OtherConfigSectionPaths(),
            .. Duplicates(setup.Selections, "select an implementation of", "Only one setup method may select the implementation of an interface (D62)."),
            .. Duplicates(setup.SharedOptionsValues, "give a value in code to", "Only one setup method may give a value in code to a shared options class (D150)."),
            .. DuplicateTransports(),
            .. DuplicateContentTypes(),
            .. DuplicateMessageTypes(),
            .. setup.Messages.SelectMany(static message => message.RegistrationFailures()),
            .. roles.HasFlag(MsgHatchRoles.Consumer) ? MessageTypesWithNoRouter() : [],
            .. roles.HasFlag(MsgHatchRoles.Publisher) ? MissingTransport() : [],
        ];
        return failures.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private IEnumerable<string> MissingTransport() =>
        services.GetServices<ITransport>().Any()
            ? []
            : ["A host with the role Publisher must have at least one transport (D105), but no setup method registers a transport. Call a transport setup method, for example UseAmazonSes, or remove Publisher from Roles of MsgHatchOptions."];

    private IEnumerable<string> MessageTypesOfAHostWithNoRole() =>
        setup.Messages.Select(static message =>
            $"A host with no role must register no message type, because it only calls the API clients (D230). It registers the message type {message.Descriptor.Type.Name}.");

    private IEnumerable<string> MissingOutboxStores() =>
        new[] { typeof(IOutboxStore), typeof(IOutboxDispatchStore) }
            .Where(store => !setup.Selections.Exists(selection => selection.Service == store))
            .Select(static store => $"No setup method selects an {store.Name}. Call UseInMemoryStores, UseSqliteStores, or another store setup method.");

    private IEnumerable<string> MissingRegistrySettingsStore() =>
        IsSelected(typeof(IRegistryWriter)) && !IsSelected(typeof(IRegistrySettingsStore))
            ? ["UseStoredRegistry needs a registry settings store, but no setup method selects an IRegistrySettingsStore. Call UseInMemoryStores, UseFileStores, UseSqliteStores, or UseRegistrySettingsStore."]
            : [];

    private IEnumerable<string> MissingTenantSource() =>
        setup.StorageForEachTenantMethod is { } method && !IsSelected(typeof(ITenantSource))
            ? [$"{method} needs a tenant source, because it keeps one storage for each tenant (D393), but no setup method selects an ITenantSource. Call UseTenantSource, UseConfiguredTenants, or UseStoredTenants."]
            : [];

    private IEnumerable<string> MissingTenantRegistryStore() =>
        IsSelected(typeof(ITenantRegistryStore))
            ? []
            : setup.TenantCacheMethods.Select(static method =>
                $"{method} needs a tenant registry store (D391, D412), but no setup method selects an ITenantRegistryStore. Call a store setup method that registers one, for example UseInMemoryStores, or call UseTenantRegistryStore.");

    private IEnumerable<string> HealthChecksWithNoStore() =>
        setup.HealthChecks.Values
            .Where(check => check.Store is { } store && !IsSelected(store))
            .Select(static check =>
                $"{check.SetupMethod} needs an {check.Store!.Name} (D432), but no setup method selects one. Call UseInMemoryStores, UseSqliteStores, or another store setup method, or remove the call of {check.SetupMethod}.")
            .Distinct(StringComparer.Ordinal);

    private IEnumerable<string> HealthChecksOfUnknownChannels() =>
        setup.HealthChecks.Values
            .Where(check => check.Channel is { } channel && !setup.Channels.Exists(descriptor => descriptor.Id == channel))
            .Select(static check =>
                $"{check.SetupMethod} adds a check of the channel {check.Channel!.Value.Name}, but the registry has no channel {check.Channel.Value.Name} (D432). Register the channel, for example with its channel setup method, or remove the call of {check.SetupMethod}.");

    private IEnumerable<string> AttachmentContentTypesWithNoExpiry()
    {
        var retryOptions = services.GetRequiredService<IOptionsMonitor<RetryOptions>>();
        return setup.AttachmentContentTypes
            .Where(contentType => retryOptions.Get(contentType).Expiry is null)
            .Select(contentType =>
                $"The content type {contentType} can attach files, so its retry options must have an Expiry, because the purge deletes the files by age (D609). Set {setup.SectionPathOf(RetryOptions.SectionKey)}:{contentType}:Expiry, or set Expiry with WithRetry of the registration.");
    }

    private IEnumerable<string> MissingAttachmentStore() =>
        setup.AttachmentContentTypes.Count == 0 || IsSelected(typeof(IAttachmentStore))
            ? []
            : [$"The content types {string.Join(", ", setup.AttachmentContentTypes)} can attach files, so a setup method must select an IAttachmentStore (D604). Call UseFileAttachmentStore, or UseInMemoryAttachmentStore for tests."];

    private IEnumerable<string> OtherConfigSectionPaths() =>
        setup.OtherConfigSectionPaths.Count == 0
            ? []
            : [$"Each call of AddMsgHatch must give the root of the first call, or null, as configSectionPath (D328). The calls give the roots {string.Join(" and ", [setup.ConfigSectionPath, .. setup.OtherConfigSectionPaths.Distinct(StringComparer.OrdinalIgnoreCase)])}. Pass {setup.ConfigSectionPath} or null in the later calls."];

    private bool IsSelected(Type service) => setup.Selections.Exists(selection => selection.Service == service);

    private static IEnumerable<string> Duplicates(List<ImplementationSelection> selections, string effect, string rule) =>
        selections
            .GroupBy(static selection => selection.Service)
            .Where(static group => group.Count() > 1)
            .Select(group => $"{string.Join(" and ", group.Select(static selection => selection.SetupMethod))} {effect} {group.Key.Name}. {rule} Keep one of these calls.");

    private IEnumerable<string> DuplicateTransports() =>
        services.GetServices<ITransport>()
            .GroupBy(static transport => transport.Channel)
            .Where(static group => group.Count() > 1)
            .Select(static group => $"The channel {group.Key.Name} must have one transport (D129). It has {group.Count()}.");

    private IEnumerable<string> DuplicateContentTypes() =>
        setup.ContentTypes
            .GroupBy(static entry => entry.Discriminator, StringComparer.Ordinal)
            .Where(static group => group.Count() > 1)
            .Select(static group => $"Each content type and version must have one registration. The content type {group.Key} has {group.Count()}.");

    private IEnumerable<string> DuplicateMessageTypes() =>
        setup.Messages
            .GroupBy(static message => message.Descriptor.Type)
            .Where(static group => group.Count() > 1)
            .Select(static group => $"Each message type must have one registration. The message type {group.Key.Name} has {group.Count()}.");

    private IEnumerable<string> MessageTypesWithNoRouter()
    {
        using var scope = services.CreateScope();
        return [.. setup.Messages.Select(message => message.RouterFailure(scope.ServiceProvider)).OfType<string>()];
    }
}
