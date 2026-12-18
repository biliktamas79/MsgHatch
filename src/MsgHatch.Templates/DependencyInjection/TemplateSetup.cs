using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates.DependencyInjection;

/// <summary>
/// What the template setup methods registered: one instance in the service collection, for the startup validation of
/// the template stores and the template engines (section 4.7, D62).
/// </summary>
internal sealed class TemplateSetup
{
    public List<string> SharedStoreSelections { get; } = [];

    public List<string> TenantStoreSelections { get; } = [];

    public List<EngineSelection> EngineSelections { get; } = [];

    public List<TemplateSample> Samples { get; } = [];

    /// <summary>Gets or sets a value indicating whether a registration of a template engine bound <c>TemplateCacheOptions</c> (D500).</summary>
    public bool BindsTheCacheOptions { get; set; }

    /// <summary>Gets or sets a value indicating whether a setup of the template manager bound <c>TemplateFileOptions</c> (D617).</summary>
    public bool BindsTheFileOptions { get; set; }

    public object? SampleOf(MessageType type, Type payloadType) =>
        Samples.Find(sample => sample.Type == type && sample.PayloadType == payloadType)?.Sample;

    public static TemplateSetup Of(IServiceCollection services) =>
        services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(TemplateSetup))?.ImplementationInstance as TemplateSetup
        ?? Add(services);

    private static TemplateSetup Add(IServiceCollection services)
    {
        var setup = new TemplateSetup();
        services.AddSingleton(setup);
        services.AddOptions<TemplateSetupCheck>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TemplateSetupCheck>, TemplateSetupValidator>());
        return setup;
    }
}

/// <summary>The options type of the startup validation of the template setup (section 4.7). It holds no setting.</summary>
internal sealed class TemplateSetupCheck;

/// <summary>
/// The startup validation of the template setup (section 4.7): one selection of the shared template store, one of the
/// template store of each tenant, one engine factory for each payload type, no registration of the reserved message type
/// <c>Partials</c> (D363) and <c>Attachments</c> (D613), one sample for each payload type of a message type (D62, D254), and with the role
/// <see cref="MsgHatchRoles.Consumer"/>, a template store for each registration of a template engine.
/// </summary>
internal sealed class TemplateSetupValidator(IServiceProvider services, TemplateSetup setup) : IValidateOptions<TemplateSetupCheck>
{
    public ValidateOptionsResult Validate(string? name, TemplateSetupCheck options)
    {
        var roles = services.GetRequiredService<IOptions<MsgHatchOptions>>().Value.Roles;
        string[] failures =
        [
            .. DuplicateSelections(setup.SharedStoreSelections, "the shared ITemplateStore"),
            .. DuplicateSelections(setup.TenantStoreSelections, "the ITemplateStore of each tenant"),
            .. TwoEnginesForOnePayloadType(),
            .. RegistrationsOfThePartials(),
            .. RegistrationsOfTheAttachments(),
            .. TwoSamplesForOnePayloadType(),
            .. roles.HasFlag(MsgHatchRoles.Consumer) ? RegistrationsWithNoTemplateStore() : [],
        ];
        return failures.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static IEnumerable<string> DuplicateSelections(List<string> selections, string service) =>
        selections.Count > 1
            ? [$"{string.Join(" and ", selections)} select an implementation of {service}. Only one setup method may select the implementation of an interface (D62). Keep one of these calls."]
            : [];

    private IEnumerable<string> TwoEnginesForOnePayloadType() =>
        setup.EngineSelections
            .GroupBy(static selection => selection.PayloadType)
            .Where(static payload => payload.Select(static selection => selection.Engine).Distinct().Skip(1).Any())
            .Select(static payload =>
                $"{string.Join(" and ", payload.Select(static selection => selection.Registration))} select two template engines for the payload type {payload.Key.Name}. Give each registration of one payload type the same engine factory.");

    private IEnumerable<string> RegistrationsOfThePartials() =>
        setup.EngineSelections
            .Where(static selection => selection.Type == TemplatePartials.Type)
            .Select(static selection =>
                $"The registration {selection.Registration} has the message type {TemplatePartials.Type.Name}, which the template store reserves for the partials of the template engines. Give the message type another name.");

    private IEnumerable<string> RegistrationsOfTheAttachments() =>
        setup.EngineSelections
            .Where(static selection => selection.Type == TemplateAttachments.Type)
            .Select(static selection =>
                $"The registration {selection.Registration} has the message type {TemplateAttachments.Type.Name}, which the template store reserves for the static attachment files. Give the message type another name.");

    private IEnumerable<string> TwoSamplesForOnePayloadType() =>
        setup.Samples
            .GroupBy(static sample => (sample.Type, sample.PayloadType))
            .Where(static samples => samples.Skip(1).Any())
            .Select(static samples =>
                $"WithTemplateSample gives the payload type {samples.Key.PayloadType.Name} of the message type {samples.Key.Type.Name} two samples. Give each payload type of a message type one sample.");

    private IEnumerable<string> RegistrationsWithNoTemplateStore() =>
        setup.SharedStoreSelections.Count + setup.TenantStoreSelections.Count > 0
            ? []
            : setup.EngineSelections.Select(static selection =>
                $"The registration {selection.Registration} uses a template engine, so a host with the role Consumer must select a template store. No setup method selects one. Call UseEmbeddedTemplates, UseFileTemplates, UseTenantFileTemplates, or another template store setup method.");
}

/// <summary>
/// One registration of a template engine (D62, D220, D240): its payload type, its name, the name of its engine, its
/// engine factory, its message type, the parts that it reads, the check of a text with the engine of the payload type
/// of a tenant key (D219, D241), and the render of a text with a sample payload of that type (D255, D256).
/// </summary>
internal sealed record EngineSelection(
    Type PayloadType,
    string Registration,
    string EngineName,
    Delegate Engine,
    MessageType Type,
    IReadOnlyList<TemplatePart> Parts,
    Func<IServiceProvider, TemplateLookup, string, CancellationToken, ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>>> Check,
    Func<IServiceProvider, TemplateLookup, string, object, CancellationToken, ValueTask<FailureOr<string>>> Render);

/// <summary>The sample payload of the template registrations of one payload type and one message type (D254).</summary>
internal sealed record TemplateSample(MessageType Type, Type PayloadType, object Sample);
