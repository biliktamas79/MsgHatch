using Microsoft.EntityFrameworkCore.Infrastructure;

namespace MsgHatch.Data.EFCore.Tests.Unit.TestTypes;

/// <summary>
/// The server version of the MySQL provider in the options of a context. The provider keeps the version in a type of its
/// internal API, so the test reads the log fragment of its options extension, which is public API of EF Core, for example
/// <c>ServerVersion=12.3.0-mariadb</c>.
/// </summary>
public static class MySqlLogFragment
{
    private const string _serverVersion = "ServerVersion=";

    public static string ServerVersionOf(IDbContextOptions options) =>
        options.Extensions.OfType<RelationalOptionsExtension>().Single().Info.LogFragment
            .Split(' ').Single(static part => part.StartsWith(_serverVersion, StringComparison.Ordinal))[_serverVersion.Length..];
}
