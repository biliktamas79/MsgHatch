using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Traffic;

/// <summary>
/// The selection of <see cref="ITrafficQueries"/> in place of the default of <c>AddMsgHatch</c>, its logging wrapper, and
/// the default with no traffic monitoring (D344).
/// </summary>
public sealed class TrafficQueriesLoggingWrapperUnitTests
{
    private static readonly TrafficSecond _second = new()
    {
        Tenant = "north",
        Company = null,
        SecondUtc = TestHost.Start.UtcDateTime,
        Received = [],
        Outgoing = [],
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetScopesAsync_InnerScopes_ReturnsTheSameScopesAndLogsTheCount()
    {
        // Arrange
        IReadOnlyList<TrafficScope> expected = [new TrafficScope { Tenant = "north", CanWatchTenant = true, Companies = [] }, new TrafficScope
        {
            Tenant = "south",
            CanWatchTenant = true,
            Companies = [],
        }];
        var inner = Substitute.For<ITrafficQueries>();
        inner.GetScopesAsync(Ct).Returns(FailureOr<IReadOnlyList<TrafficScope>>.ForValue(expected));
        await using var provider = BuildWith(inner);

        // Act
        var scopes = await provider.GetRequiredService<ITrafficQueries>().GetScopesAsync(Ct);

        // Assert
        Assert.Same(expected, scopes.Value);
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Debug, 3401), (record.Level, record.Id.Id));
    }

    [Fact]
    public async Task GetScopesAsync_TransientError_ReturnsTheSameErrorAndLogsAWarning()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var inner = Substitute.For<ITrafficQueries>();
        inner.GetScopesAsync(Ct).Returns(FailureOr<IReadOnlyList<TrafficScope>>.ForFailure(expected));
        await using var provider = BuildWith(inner);

        // Act
        var scopes = await provider.GetRequiredService<ITrafficQueries>().GetScopesAsync(Ct);

        // Assert
        Assert.Same(expected, scopes.Failure);
        var record = Assert.Single(provider.LogRecords());
        Assert.Equal((LogLevel.Warning, 3402), (record.Level, record.Id.Id));
    }

    [Fact]
    public async Task WatchAsync_SecondAndError_GivesTheSameItemsAndLogsTheStartTheErrorAndTheEnd()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        var inner = Substitute.For<ITrafficQueries>();
        inner.WatchAsync("north", "100", Ct).Returns(ItemsOf(_second, error, Ct));
        await using var provider = BuildWith(inner);

        // Act
        var items = await ReadAllAsync(provider.GetRequiredService<ITrafficQueries>().WatchAsync("north", "100", Ct));

        // Assert
        Assert.Equal([(object)_second, error], items.Select(static item => item.IsFailure ? (object)item.Failure : item.Value));
        Assert.Equal(
            [(LogLevel.Debug, 3403), (LogLevel.Warning, 3402), (LogLevel.Debug, 3404)],
            provider.LogRecords().Select(static record => (record.Level, record.Id.Id)));
    }

    [Fact]
    public async Task WatchAsync_ErrorOfACompany_LogsTheTenantAndTheCompany_D37()
    {
        // Arrange
        const string tenant = "north";
        const string company = "100";
        var inner = Substitute.For<ITrafficQueries>();
        inner.WatchAsync(tenant, company, Ct).Returns(ItemsOf(_second, new Failure(FailureTypes.Unavailable), Ct));
        await using var provider = BuildWith(inner);

        // Act
        await ReadAllAsync(provider.GetRequiredService<ITrafficQueries>().WatchAsync(tenant, company, Ct));

        // Assert
        var record = Assert.Single(provider.LogRecords(), static record => record.Id.Id == 3402);
        Assert.Equal((tenant, company), (record.GetStructuredStateValue("Tenant"), record.GetStructuredStateValue("Company")));
    }

    [Fact]
    public async Task UseTrafficQueries_Selection_ReplacesTheDefaultForEachTenantKey()
    {
        // Arrange
        var inner = Substitute.For<ITrafficQueries>();
        inner.GetScopesAsync(Ct).Returns(FailureOr<IReadOnlyList<TrafficScope>>.ForValue([]));
        await using var provider = BuildWith(inner);

        // Act
        await provider.GetRequiredKeyedService<ITrafficQueries>(TenantKey.For(new TenantId("north"))).GetScopesAsync(Ct);

        // Assert
        _ = inner.Received(1).GetScopesAsync(Ct);
    }

    [Fact]
    public async Task UseTrafficQueries_SecondSelection_NamesBothSetupMethods()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch()
            .UseTrafficQueries(static (_, _) => Substitute.For<ITrafficQueries>(), "UseFirstTrafficClient")
            .UseTrafficQueries(static (_, _) => Substitute.For<ITrafficQueries>());
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Contains(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            failure => failure.StartsWith($"UseFirstTrafficClient and {nameof(MsgHatchBuilder.UseTrafficQueries)} select an implementation of {nameof(ITrafficQueries)}.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetScopesAsync_NoTrafficMonitoring_GivesValidationFailed()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch();
        await using var provider = services.Build();

        // Act
        var scopes = await provider.GetRequiredService<ITrafficQueries>().GetScopesAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, scopes.Failure?.Type);
    }

    [Fact]
    public async Task WatchAsync_NoTrafficMonitoring_GivesOneValidationFailed()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch();
        await using var provider = services.Build();

        // Act
        var items = await ReadAllAsync(provider.GetRequiredService<ITrafficQueries>().WatchAsync("north", null, Ct));

        // Assert
        Assert.Equal([FailureTypes.ValidationFailed], items.Select(static item => item.Failure?.Type));
    }

    private static ServiceProvider BuildWith(ITrafficQueries inner)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseTrafficQueries((_, _) => inner);
        return services.Build();
    }

    private static async IAsyncEnumerable<FailureOr<TrafficSecond>> ItemsOf(
        TrafficSecond second, Failure error, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.Yield();
        yield return second;
        yield return error;
    }

    private static async Task<List<FailureOr<TrafficSecond>>> ReadAllAsync(IAsyncEnumerable<FailureOr<TrafficSecond>> items)
    {
        List<FailureOr<TrafficSecond>> all = [];
        await foreach (var item in items)
        {
            all.Add(item);
        }

        return all;
    }
}
