using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>The status of each error type, and the error of a failed response (D233). The test project compiles <c>src/Shared/ErrorProblems.cs</c>, as each package that uses it does.</summary>
public sealed class ErrorProblemsUnitTests
{
    public static TheoryData<string, int> StatusRows => new()
    {
        { nameof(FailureTypes.ValidationFailed), 400 },
        { nameof(FailureTypes.Unauthenticated), 503 },
        { nameof(FailureTypes.Rejected), 403 },
        { nameof(FailureTypes.NotFound), 404 },
        { nameof(FailureTypes.Conflict), 409 },
        { nameof(FailureTypes.Expired), 410 },
        { nameof(FailureTypes.SerializationFailed), 500 },
        { nameof(FailureTypes.TemplateInvalid), 422 },
        { nameof(FailureTypes.CredentialsUnavailable), 503 },
        { nameof(FailureTypes.UnsupportedVersion), 500 },
        { nameof(FailureTypes.RateLimited), 429 },
        { nameof(FailureTypes.OperationCancelled), 499 },
        { nameof(FailureTypes.Uninitialized), 500 },
        { nameof(FailureTypes.Exception), 500 },
        { nameof(FailureTypes.Unavailable), 503 },
        { nameof(FailureTypes.TooManyClaims), 500 },
    };

    public static TheoryData<int, string> NoErrorTypeRows => new()
    {
        { 401, nameof(FailureTypes.Rejected) },
        { 403, nameof(FailureTypes.Rejected) },
        { 429, nameof(FailureTypes.RateLimited) },
        { 408, nameof(FailureTypes.Unavailable) },
        { 502, nameof(FailureTypes.Unavailable) },
        { 503, nameof(FailureTypes.Unavailable) },
        { 504, nameof(FailureTypes.Unavailable) },
        { 400, nameof(FailureTypes.Exception) },
        { 404, nameof(FailureTypes.Exception) },
        { 409, nameof(FailureTypes.Exception) },
        { 500, nameof(FailureTypes.Exception) },
    };

    [Fact]
    public void StatusRows_EachTypeOfErrors_HasARow()
    {
        // Act
        var names = StatusRows.Select(static row => row.Data.Item1);

        // Assert
        Assert.Equal(ErrorTypesOfErrors.All.Select(static type => type.Name).Order(StringComparer.Ordinal), names.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(StatusRows))]
    public void StatusCodeOf_TypeOfErrors_GivesTheStatusOfTheDesign(string name, int expected)
    {
        // Act
        var status = ErrorProblems.StatusCodeOf(ErrorTypesOfErrors.Named(name));

        // Assert
        Assert.Equal((name, expected), (name, status));
    }

    [Fact]
    public void StatusCodeOf_TypeOfTheConsumer_Gives500()
    {
        // Act
        var status = ErrorProblems.StatusCodeOf(new FailureType(600, "OrderLocked", IsTransient: false));

        // Assert
        Assert.Equal(500, status);
    }

    [Theory]
    [MemberData(nameof(StatusRows))]
    public void ErrorOf_StatusAndBodyOfATypeOfErrors_GivesAnErrorEqualToTheOriginal(string name, int status)
    {
        // Arrange
        var original = new Failure(ErrorTypesOfErrors.Named(name), "The detail.");

        // Act
        var error = ErrorProblems.ErrorOf(ErrorProblems.StatusCodeOf(original.Type), FailureTypeBody.From(original.Type), original.Message);

        // Assert
        Assert.Equal((name, status, original), (name, ErrorProblems.StatusCodeOf(original.Type), error));
    }

    [Fact]
    public void ErrorOf_StatusAndBodyOfATypeOfTheConsumer_GivesAnErrorEqualToTheOriginal()
    {
        // Arrange
        const string name = "OrderLocked";
        var original = new Failure(new FailureType(600, name, IsTransient: true), "The order is locked.");

        // Act
        var error = ErrorProblems.ErrorOf(ErrorProblems.StatusCodeOf(original.Type), FailureTypeBody.From(original.Type), original.Message);

        // Assert
        Assert.Equal((original, name, true), (error, error.Type.Name, error.Type.IsTransient));
    }

    [Theory]
    [MemberData(nameof(NoErrorTypeRows))]
    public void ErrorOf_BodyWithNoErrorType_GivesTheTypeOfTheStatus(int status, string expected)
    {
        // Arrange
        const string detail = "The detail of the host.";

        // Act
        var error = ErrorProblems.ErrorOf(status, errorType: null, detail);

        // Assert
        Assert.Equal((status, expected, detail), (status, error.Type.Name, error.Message));
    }
}
