using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Data.MongoDb;

/// <summary>The settings of the MongoDB stores (section 4.4, D121).</summary>
public sealed class MongoDbStoreOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:MongoDb</c>, by default
    /// <c>MsgHatch:MongoDb</c>.
    /// </summary>
    public const string SectionKey = "MongoDb";

    /// <summary>The default name of the database.</summary>
    public const string DefaultDatabaseName = "msghatch";

    /// <summary>
    /// The connection string of the MongoDB server, for example <c>mongodb://127.0.0.1:27017</c>. The setup method makes
    /// the <c>IMongoClient</c> from it when the host registers none, and then the startup validation requires a valid
    /// connection string. With a client of the host, the stores do not read it (F-4 of D385).
    /// </summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// The database of the stores, for example <c>msghatch</c>. It contains only ASCII letters, digits, <c>_</c>, and
    /// <c>-</c>, and has at most 63 characters, the limit of the server.
    /// </summary>
    [Required]
    [RegularExpression("^[A-Za-z0-9_-]+$")]
    [MaxLength(63)]
    public string DatabaseName { get; set; } = DefaultDatabaseName;

    /// <summary>
    /// The time that the server waits for the majority of the replica set to confirm a write (<c>wtimeout</c>), from 1
    /// second to 10 minutes. A write that the majority does not confirm in this time gives <c>FailureTypes.Unavailable</c>, and a
    /// claim gives its documents back (D536, D537).
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:01", "00:10:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan WriteTimeout { get; set; } = TimeSpan.FromSeconds(10);
}
