using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Tests.Unit.Failures;

/// <summary>The log level of a failed call of a logging wrapper (section 4.15).</summary>
public sealed class FailureLogLevelsUnitTests
{
    [Theory]
    [InlineData(460, "OperationCancelled", true, LogLevel.Information)]
    [InlineData(503, "Unavailable", true, LogLevel.Warning)]
    [InlineData(404, "NotFound", false, LogLevel.Error)]
    public void For_ErrorType_GivesTheLevelOfTheDesign(int code, string name, bool isTransient, LogLevel expected)
    {
        // Arrange
        var error = new Failure(new FailureType(code, name, isTransient));

        // Act
        var level = FailureLogLevels.For(error);

        // Assert
        Assert.Equal(expected, level);
    }
}
