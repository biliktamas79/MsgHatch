using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Domain.Failures;

/// <summary>
/// The result of an operation: a value or a <see cref="Failures.Failure"/>.
/// A <c>default</c> value is an error with <see cref="FailureTypes.Uninitialized"/>, so a forgotten value never looks like a success.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
public readonly struct FailureOr<T>
{
    private readonly T _value;
    private readonly Failure? _error;
    private readonly bool _hasValue;

    private FailureOr(T value)
    {
        _value = value;
        _error = null;
        _hasValue = true;
    }

    private FailureOr(Failure error)
    {
        _value = default!;
        _error = error;
        _hasValue = false;
    }

    /// <summary>The value. It is the default of <typeparamref name="T"/> when <see cref="IsFailure"/> is true.</summary>
    public T Value => _value;

    /// <summary>The error, or null for a success. The error of a <c>default</c> value is a new <see cref="FailureTypes.Uninitialized"/> error.</summary>
    public Failure? Failure => _hasValue ? null : _error ?? new Failure(FailureTypes.Uninitialized);

    /// <summary>True when the result is an error.</summary>
    [MemberNotNullWhen(true, nameof(Failure))]
    public bool IsFailure => !_hasValue;

    /// <summary>True when the result is a value.</summary>
    public bool IsSuccess => _hasValue;

    /// <summary>Makes a successful result.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The result with the value.</returns>
    [SuppressMessage("Design", "CA1000", Justification = "Section 4.4 of the design fixes FailureOr<T>.ForValue.")]
    public static FailureOr<T> ForValue(T value) => new(value);

    /// <summary>Makes a failed result.</summary>
    /// <param name="failure">The failure.</param>
    /// <returns>The result with the failure.</returns>
    [SuppressMessage("Design", "CA1000", Justification = "Section 4.4 of the design fixes FailureOr<T>.ForFailure.")]
    public static FailureOr<T> ForFailure(Failure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return new(failure);
    }

    /// <summary>Makes a successful result.</summary>
    /// <param name="value">The value.</param>
    public static implicit operator FailureOr<T>(T value) => ForValue(value);

    /// <summary>Makes a failed result.</summary>
    /// <param name="failure">The failure.</param>
    public static implicit operator FailureOr<T>(Failure failure) => ForFailure(failure);

    /// <summary>
    /// Calls <paramref name="onSuccess"/> with the value of a success, or gives the error of a failure unchanged.
    /// Give a static lambda, so that no closure is allocated.
    /// </summary>
    /// <typeparam name="T2">The type of the next value.</typeparam>
    /// <param name="onSuccess">The function for the value.</param>
    /// <returns>The result of <paramref name="onSuccess"/>, or the error.</returns>
    public FailureOr<T2> ThenIfSuccess<T2>(Func<T, FailureOr<T2>> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        return IsFailure ? FailureOr<T2>.ForFailure(Failure) : onSuccess(_value);
    }
}
