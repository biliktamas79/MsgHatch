using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace MsgHatch.Data.EFCore.Tests.Integration.TestTypes;

/// <summary>The names of the indexes of the model of <see cref="MsgHatchDbContext"/> and of a migrated database, in the ordinal order (D375).</summary>
public static class ModelIndexes
{
    /// <summary>The names of the indexes of the design-time model of the stores of the services.</summary>
    public static async Task<string[]> OfModelAsync(IServiceProvider services, CancellationToken ct)
    {
        await using var context = await services.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>().CreateDbContextAsync(ct);
        return
        [
            .. context.GetService<IDesignTimeModel>().Model.GetEntityTypes()
                .SelectMany(static type => type.GetIndexes())
                .Select(static index => index.GetDatabaseName()!)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>The first column of the rows of a query of the index names, in the ordinal order.</summary>
    public static string[] Names(IEnumerable<string?[]> rows) => [.. rows.Select(static row => row[0]!).Order(StringComparer.Ordinal)];
}
