using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Tests.Unit.Persistence;

/// <summary>The default <see cref="ITenantSource.ContainsAsync"/>, on a source that implements only the list (D370).</summary>
public sealed class TenantSourceUnitTests
{
    public static TheoryData<string, string, bool> ContainsRows => new()
    {
        { "the first tenant of the list", "t1", true },
        { "the last tenant of the list", "t2", true },
        { "a tenant that the list does not have", "t3", false },
        { "a tenant that differs only in case", "T2", false },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(ContainsRows))]
    public async Task ContainsAsync_SourceWithOnlyTheList_GivesWhetherTheListHasTheTenant_D370(string row, string tenant, bool expected)
    {
        // Arrange
        ITenantSource source = new ListSource([new TenantId("t1"), new TenantId("t2")]);

        // Act
        var contains = await source.ContainsAsync(new TenantId(tenant), Ct);

        // Assert
        Assert.Equal((row, false, expected), (row, contains.IsFailure, contains.Value));
    }

    [Fact]
    public async Task ContainsAsync_SourceWhoseListFails_GivesTheErrorOfTheList_D370()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable, "The tenant database is down.");
        ITenantSource source = new ListSource(error);

        // Act
        var contains = await source.ContainsAsync(new TenantId("t1"), Ct);

        // Assert
        Assert.Equal(error, contains.Failure);
    }

    /// <summary>A source of the consumer with no lookup of its own, so the default of the interface runs.</summary>
    private sealed class ListSource(FailureOr<IReadOnlyList<TenantId>> tenants) : ITenantSource
    {
        public ListSource(IReadOnlyList<TenantId> tenants)
            : this(FailureOr<IReadOnlyList<TenantId>>.ForValue(tenants))
        {
        }

        public ValueTask<FailureOr<IReadOnlyList<TenantId>>> GetTenantsAsync(CancellationToken ct) => ValueTask.FromResult(tenants);
    }
}
