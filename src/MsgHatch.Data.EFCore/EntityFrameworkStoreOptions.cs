using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Data.EFCore;

/// <summary>The settings of the EF Core stores (section 4.4, D120, D318).</summary>
public sealed class EntityFrameworkStoreOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:EntityFramework</c>, by default
    /// <c>MsgHatch:EntityFramework</c>.
    /// </summary>
    public const string SectionKey = "EntityFramework";

    /// <summary>The default schema of the tables.</summary>
    public const string DefaultSchema = "msghatch";

    /// <summary>
    /// The database schema of the tables of the stores, for example <c>msghatch</c>. It starts with an ASCII letter or
    /// <c>_</c>, and contains only ASCII letters, digits, and <c>_</c>.
    /// </summary>
    [Required]
    [RegularExpression("^[A-Za-z_][A-Za-z0-9_]*$")]
    public string Schema { get; set; } = DefaultSchema;

    /// <summary>
    /// The collation of each text column, so of each id and name, for example <c>Latin1_General_100_BIN2</c>. With no
    /// value, the collation comes from the dialect of the provider package, or else from the database. It contains only
    /// ASCII letters, digits, <c>_</c>, <c>.</c>, and <c>-</c>.
    /// </summary>
    [MinLength(1)]
    [RegularExpression("^[A-Za-z0-9_.-]+$")]
    public string? TextCollation { get; set; }

    /// <summary>
    /// The type of each JSON column, for example <c>json</c>, <c>jsonb</c>, or <c>nvarchar(max)</c> (D323). With no value,
    /// the type comes from the dialect of the provider package, or else it is the text type of the provider. It starts with
    /// an ASCII letter, contains only ASCII letters, digits, and <c>_</c>, and can end with a size in parentheses.
    /// </summary>
    [MinLength(1)]
    [RegularExpression(@"^[A-Za-z][A-Za-z0-9_]*(\([A-Za-z0-9]+\))?$")]
    public string? JsonColumnType { get; set; }

    /// <summary>
    /// Whether the start of the host fails when a migration of a MsgHatch context is not applied (D320). The check reads
    /// only the history tables of the migrations, so it needs no right to change the schema. The default is true, so a host
    /// whose schema is behind fails at its start and not at its first message (D385).
    /// </summary>
    public bool RequireCurrentSchema { get; set; } = true;
}
