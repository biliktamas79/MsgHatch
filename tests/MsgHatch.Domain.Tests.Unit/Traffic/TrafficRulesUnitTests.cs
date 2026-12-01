using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Domain.Tests.Unit.Traffic;

/// <summary>The rule of the ids of a traffic watch (D344), which the hub and the client run before a call.</summary>
public sealed class TrafficRulesUnitTests
{
    public static TheoryData<string, string?, string?, bool> ScopeRows => new()
    {
        { "no tenant and no company", null, null, true },
        { "a tenant", "north", null, true },
        { "a tenant with an accented letter", "nörth", "100", true },
        { "a company of no tenant", null, "100", true },
        { "a white space tenant", " ", null, true },
        { "an empty tenant", "", null, false },
        { "a tenant with a control character", "no\u0001rth", null, false },
        { "a tenant of 256 characters", new string('t', 256), null, true },
        { "a tenant of 257 characters", new string('t', 257), null, false },
        { "an empty company", "north", "", false },
        { "a company of 257 characters", "north", new string('c', 257), false },
    };

    [Theory]
    [MemberData(nameof(ScopeRows))]
    public void CheckScope_Ids_GivesValidationFailedForAnIdThatIsNotValid(string row, string? tenant, string? company, bool valid)
    {
        // Act
        var error = TrafficRules.CheckScope(tenant, company);

        // Assert
        Assert.Equal((row, valid ? null : Errors.ValidationFailed), (row, error?.Type));
    }
}
