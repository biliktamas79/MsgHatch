using MsgHatch.Domain.Failures;
using Npgsql;

namespace MsgHatch.Data.EFCore.PostgreSql.Tests.Unit.TestTypes;

#region readme:classifier-type
public sealed class PostgreSqlReadOnlyClassifier : IExceptionClassifier<MsgHatchDbContext>
{
    public FailureType? Classify(Exception exception) =>
        exception.GetBaseException() is PostgresException { SqlState: PostgresErrorCodes.ReadOnlySqlTransaction } ? FailureTypes.Rejected : null;
}
#endregion
