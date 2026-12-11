using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Identity;

namespace ExampleApp.Traffic;

/// <summary>The settings of the traffic simulator, from the section <c>TrafficSimulator</c> (D340).</summary>
public sealed class TrafficSimulatorOptions : IValidatableObject
{
    /// <summary>The configuration section of the options.</summary>
    public const string SectionName = "TrafficSimulator";

    /// <summary>The tenants when <see cref="Tenants"/> is empty.</summary>
    public static IReadOnlyList<string> DefaultTenants { get; } = ["north", "south"];

    /// <summary>True to send simulated events. False by default, so a normal start and the tests get no simulated traffic.</summary>
    public bool Enabled { get; set; }

    /// <summary>The lowest rate of <see cref="EventsPerSecond"/>.</summary>
    public const double MinEventsPerSecond = 0.1;

    /// <summary>The highest rate of <see cref="EventsPerSecond"/>.</summary>
    public const double MaxEventsPerSecond = 100;

    /// <summary>
    /// The simulated events of each second at the start, 0.1 to 100. The operator changes the rate on the page Live
    /// traffic.
    /// </summary>
    [Range(MinEventsPerSecond, MaxEventsPerSecond)]
    public double EventsPerSecond { get; set; } = 2;

    /// <summary>
    /// The weight of each message type A to F in the mix. A key of the configuration changes the weight of its type, and
    /// a weight of 0 leaves the type out.
    /// </summary>
    public Dictionary<string, int> Weights { get; set; } = new(StringComparer.Ordinal) { ["A"] = 5, ["B"] = 1, ["C"] = 2, ["D"] = 2, ["E"] = 1, ["F"] = 1 };

    /// <summary>The tenants of the simulated events. An empty list means <see cref="DefaultTenants"/>.</summary>
    public List<string> Tenants { get; set; } = [];

    /// <summary>The percent of the events with the flag <c>Test</c>, 0 to 100.</summary>
    [Range(0, 100)]
    public int TestShare { get; set; } = 10;

    /// <summary>The tenants that the simulator uses.</summary>
    public IReadOnlyList<string> EffectiveTenants => Tenants.Count > 0 ? Tenants : DefaultTenants;

    /// <inheritdoc/>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Weights.Keys.Any(static type => !TrafficSimulator.MessageTypes.Contains(type)))
        {
            yield return new ValidationResult("Each key of Weights is a message type A to F.", [nameof(Weights)]);
        }

        if (Weights.Values.Any(static weight => weight < 0) || !Weights.Values.Any(static weight => weight > 0))
        {
            yield return new ValidationResult("Each weight is 0 or more, and at least one weight is more than 0.", [nameof(Weights)]);
        }

        if (Tenants.Any(static tenant => TenantId.Create(tenant).IsFailure) || Tenants.Distinct(StringComparer.Ordinal).Count() != Tenants.Count)
        {
            yield return new ValidationResult("Each tenant is a valid tenant id, and no tenant is in the list two times.", [nameof(Tenants)]);
        }
    }
}

/// <summary>The source-generated validator of <see cref="TrafficSimulatorOptions"/>.</summary>
[OptionsValidator]
public sealed partial class TrafficSimulatorOptionsValidator : IValidateOptions<TrafficSimulatorOptions>;
