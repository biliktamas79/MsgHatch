using System.Globalization;
using MsgHatch.Domain.Failures;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Failures;

public sealed class FailureOrUnitTests
{
    [Fact]
    public void ForValue_Value_IsSuccessWithTheValue()
    {
        // Arrange
        const int value = 42;

        // Act
        var result = FailureOr<int>.ForValue(value);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(value, result.Value);
        Assert.Null(result.Failure);
    }

    [Fact]
    public void ImplicitConversion_Value_IsSuccessWithTheValue()
    {
        // Arrange
        const string value = "text";

        // Act
        FailureOr<string> result = value;

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(value, result.Value);
    }

    [Fact]
    public void ForFailure_Failure_IsFailureWithTheSameFailure()
    {
        // Arrange
        var error = new Failure(FailureTypes.NotFound);

        // Act
        var result = FailureOr<int>.ForFailure(error);

        // Assert
        Assert.True(result.IsFailure);
        Assert.False(result.IsSuccess);
        Assert.Same(error, result.Failure);
    }

    [Fact]
    public void ImplicitConversion_Error_IsErrorWithTheSameError()
    {
        // Arrange
        var error = new Failure(FailureTypes.Conflict);

        // Act
        FailureOr<int> result = error;

        // Assert
        Assert.True(result.IsFailure);
        Assert.Same(error, result.Failure);
    }

    [Fact]
    public void ThenIfSuccess_Value_ReturnsTheResultOfTheFunction()
    {
        // Arrange
        FailureOr<int> result = 41;

        // Act
        var next = result.ThenIfSuccess(static v => FailureOr<string>.ForValue((v + 1).ToString(CultureInfo.InvariantCulture)));

        // Assert
        Assert.True(next.IsSuccess);
        Assert.Equal("42", next.Value);
    }

    [Fact]
    public void ThenIfSuccess_Error_ReturnsTheSameErrorAndDoesNotCallTheFunction()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        FailureOr<int> result = error;
        var onSuccess = Substitute.For<Func<int, FailureOr<string>>>();

        // Act
        var next = result.ThenIfSuccess(onSuccess);

        // Assert
        Assert.Same(error, next.Failure);
        onSuccess.DidNotReceiveWithAnyArgs().Invoke(default);
    }

    [Fact]
    public void Default_Value_IsErrorWithUninitialized()
    {
        // Arrange
        var result = default(FailureOr<int>);

        // Act
        var error = result.Failure;

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal(FailureTypes.Uninitialized, error?.Type);
    }

    [Fact]
    public void ThenIfSuccess_ValueResult_AllocatesZeroBytes()
    {
        // Arrange
        Func<int, FailureOr<int>> increment = static v => FailureOr<int>.ForValue(v + 1);
        _ = FailureOr<int>.ForValue(0).ThenIfSuccess(increment);

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        FailureOr<int> result = 41;
        var next = result.ThenIfSuccess(increment);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert
        Assert.Equal(42, next.Value);
        Assert.Equal(0, allocated);
    }
}
