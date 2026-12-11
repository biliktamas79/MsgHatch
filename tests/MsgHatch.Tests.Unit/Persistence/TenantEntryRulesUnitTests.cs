using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Persistence;

/// <summary>The stateless rules of a tenant entry (D391, D394), with the lengths of D171.</summary>
public sealed class TenantEntryRulesUnitTests
{
    public static TheoryData<string, string?, string?, int, bool> EntryRows => new()
    {
        { "no texts", null, null, 0, true },
        { "texts with accented letters", "Észak ő", "A leírás ű", 0, true },
        { "display name of 200 characters", new string('d', 200), null, 0, true },
        { "display name of 201 characters", new string('d', 201), null, 0, false },
        { "empty display name", "", null, 0, false },
        { "display name with only white space", "   ", null, 0, false },
        { "description of 2,000 characters", null, new string('d', 2000), 0, true },
        { "description of 2,001 characters", null, new string('d', 2001), 0, false },
        { "empty description", null, "", 0, false },
        { "description with only white space", null, " \t ", 0, false },
        { "revision 1", null, null, 1, true },
        { "revision -1", null, null, -1, false },
    };

    [Theory]
    [MemberData(nameof(EntryRows))]
    public void Check_Entry_GivesValidationFailedOnlyForAnEntryThatBreaksARule(string row, string? displayName, string? description, int revision, bool valid)
    {
        // Arrange
        var entry = new TenantEntry
        {
            Tenant = new TenantId("north"),
            DisplayName = displayName,
            Description = description,
            Revision = revision,
            LastModifiedAtUtc = TestHost.Start.UtcDateTime,
        };

        // Act
        var error = TenantEntryRules.Check(entry);

        // Assert
        Assert.Equal((row, valid ? null : FailureTypes.ValidationFailed), (row, error?.Type));
    }

    [Fact]
    public void Check_EntryOfTheDefaultTenant_GivesValidationFailed()
    {
        // Arrange
        var entry = new TenantEntry
        {
            Tenant = default,
            DisplayName = "North",
            Description = null,
            Revision = 0,
            LastModifiedAtUtc = TestHost.Start.UtcDateTime,
        }; // default(TenantId)

        // Act
        var error = TenantEntryRules.Check(entry);

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, error?.Type);
    }

    [Fact]
    public void Check_DefaultTenant_GivesValidationFailed()
    {
        // Arrange
        var tenant = default(TenantId); // no text

        // Act
        var error = TenantEntryRules.Check(tenant);

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, error?.Type);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(500, true)]
    [InlineData(501, false)]
    [InlineData(-1, false)]
    public void Check_QueryLimit_GivesValidationFailedOutside1To500(int limit, bool valid)
    {
        // Arrange
        var query = new TenantQuery { Limit = limit };

        // Act
        var error = TenantEntryRules.Check(query);

        // Assert
        Assert.Equal((limit, valid ? null : FailureTypes.ValidationFailed), (limit, error?.Type));
    }

    [Fact]
    public void Check_QueryAfterTheDefaultId_GivesValidationFailed()
    {
        // Arrange
        var query = new TenantQuery { After = default(TenantId) }; // an id with no text

        // Act
        var error = TenantEntryRules.Check(query);

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, error?.Type);
    }

    [Fact]
    public void Check_NullEntry_ThrowsArgumentNullException()
    {
        // Arrange
        TenantEntry entry = null!;

        // Act
        var exception = Record.Exception(() => TenantEntryRules.Check(entry));

        // Assert
        Assert.Equal("entry", Assert.IsType<ArgumentNullException>(exception).ParamName);
    }
}
