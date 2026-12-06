using System.Data.Common;

namespace MsgHatch.Data.EFCore.Tests.Unit.TestTypes;

/// <summary>A database exception of a provider with a SQLSTATE, for the text of a store error (D490).</summary>
/// <param name="message">The text of the exception.</param>
/// <param name="sqlState">The SQLSTATE, or null.</param>
public sealed class TestDbException(string message, string? sqlState) : DbException(message)
{
    public override string? SqlState { get; } = sqlState;
}
