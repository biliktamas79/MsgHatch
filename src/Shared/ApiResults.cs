using MsgHatch.Domain.Failures;

namespace MsgHatch;

/// <summary>
/// Maps the result of a generated HTTP call to a domain value with the mapping of a contract record (D228, D236). A null
/// item of a list is a body that the contract does not allow, so it gives <see cref="FailureTypes.SerializationFailed"/>. The
/// client packages compile this file.
/// </summary>
internal static class ApiResults
{
    public static FailureOr<T> One<TBody, T>(FailureOr<TBody> read, Func<TBody, FailureOr<T>> map) => read.IsFailure ? read.Failure : map(read.Value);

    public static FailureOr<IReadOnlyList<T>> All<TBody, T>(FailureOr<IReadOnlyList<TBody>> read, Func<TBody, FailureOr<T>> map)
        where TBody : class
    {
        if (read.IsFailure)
        {
            return read.Failure;
        }

        var values = new T[read.Value.Count];
        for (var index = 0; index < values.Length; index++)
        {
            var value = read.Value[index] is { } body
                ? map(body)
                : new Failure(FailureTypes.SerializationFailed, $"Each item of a list of the response must not be null. The item at index {index} of the {typeof(TBody).Name} list is null.");
            if (value.IsFailure)
            {
                return value.Failure;
            }

            values[index] = value.Value;
        }

        return values;
    }
}
