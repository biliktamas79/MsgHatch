using System.ComponentModel.DataAnnotations;
using ProviderServerVersion = Microsoft.EntityFrameworkCore.ServerVersion;

namespace MsgHatch.Data.EFCore.MySql;

/// <summary>
/// The settings of the MySQL packages of the EF Core stores and of the subscription store (D509, D525). The class has no
/// type of the provider, so D325 holds.
/// </summary>
public sealed class EntityFrameworkMySqlStoreOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:EntityFrameworkMySql</c>, by default
    /// <c>MsgHatch:EntityFrameworkMySql</c>.
    /// </summary>
    public const string SectionKey = "EntityFrameworkMySql";

    /// <summary>
    /// The server version that the provider uses: a version and a server type, for example <c>8.4.0-mysql</c> or
    /// <c>12.3.0-mariadb</c>. The setup gives it to the provider, because the detection of the provider opens a connection,
    /// and the setup and the startup validation open none.
    /// </summary>
    [Required]
    public string ServerVersion { get; set; } = "8.4.0-mysql";

    /// <inheritdoc/>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(ServerVersion) && !ProviderServerVersion.TryParse(ServerVersion, out _))
        {
            yield return new ValidationResult(
                $"ServerVersion must be a version and a server type, for example 8.4.0-mysql or 12.3.0-mariadb. It is {ServerVersion}.",
                [nameof(ServerVersion)]);
        }
    }
}
