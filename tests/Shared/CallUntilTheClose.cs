using MsgHatch.Domain.Failures;
using NSubstitute;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// A doubled API call of an admin page that ends only when its token cancels, so that a test closes the page during the
/// call (D384). The call ends in the cancel of its token, so the page continues before its close returns.
/// <see cref="Token"/> is the token that the page gave to the call, or null before the call.
/// </summary>
internal sealed class CallUntilTheClose
{
    private static readonly TimeSpan _hangGuard = TimeSpan.FromSeconds(30);

    public CancellationToken? Token { get; private set; }

    /// <summary>The call ends with <see cref="FailureTypes.OperationCancelled"/>, as a call of the HTTP client ends.</summary>
    public static CallUntilTheClose Of<T>(ValueTask<FailureOr<T>> call) => Of(call, FailureOr<T>.ForFailure(new Failure(FailureTypes.OperationCancelled)));

    /// <summary>The call ends with <paramref name="result"/>, as a call ends that did its work before the close.</summary>
    public static CallUntilTheClose Of<T>(ValueTask<T> call, T result)
    {
        var record = new CallUntilTheClose();
        call.Returns(info => record.EndAtTheClose(result, info.Arg<CancellationToken>()));
        return record;
    }

    /// <summary>Waits until an event handler of a closed page ends, so that a test asserts what the handler did after the close.</summary>
    public static Task EndOf(Task handler) => handler.WaitAsync(_hangGuard, TimeProvider.System, TestContext.Current.CancellationToken);

    private ValueTask<T> EndAtTheClose<T>(T result, CancellationToken ct)
    {
        Token = ct;
        var end = new TaskCompletionSource<T>();
        _ = ct.Register(() => end.SetResult(result));
        return new ValueTask<T>(end.Task);
    }
}
