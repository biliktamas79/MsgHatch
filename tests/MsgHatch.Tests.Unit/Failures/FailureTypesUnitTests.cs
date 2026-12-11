using MsgHatch.Domain.Failures;

namespace MsgHatch.Tests.Unit.Failures;

public sealed class FailureTypesUnitTests
{
    [Fact]
    public void Fields_EachField_HasTheCodeNameAndTransientFlagOfTheDesign()
    {
        // Arrange
        FailureType[] expected =
        [
            new(400, "ValidationFailed", false),
            new(401, "Unauthenticated", true),
            new(403, "Rejected", false),
            new(404, "NotFound", false),
            new(409, "Conflict", false),
            new(410, "Expired", false),
            new(415, "SerializationFailed", false),
            new(422, "TemplateInvalid", false),
            new(424, "CredentialsUnavailable", true),
            new(426, "UnsupportedVersion", true),
            new(429, "RateLimited", true),
            new(460, "OperationCancelled", true),
            new(499, "Uninitialized", false),
            new(500, "Exception", true),
            new(503, "Unavailable", true),
            new(508, "TooManyClaims", false),
        ];

        // Act
        FailureType[] actual =
        [
            FailureTypes.ValidationFailed,
            FailureTypes.Unauthenticated,
            FailureTypes.Rejected,
            FailureTypes.NotFound,
            FailureTypes.Conflict,
            FailureTypes.Expired,
            FailureTypes.SerializationFailed,
            FailureTypes.TemplateInvalid,
            FailureTypes.CredentialsUnavailable,
            FailureTypes.UnsupportedVersion,
            FailureTypes.RateLimited,
            FailureTypes.OperationCancelled,
            FailureTypes.Uninitialized,
            FailureTypes.Exception,
            FailureTypes.Unavailable,
            FailureTypes.TooManyClaims,
        ];

        // Assert
        Assert.Equal(expected.Select(Describe), actual.Select(Describe));
    }

    [Fact]
    public void Find_CodeOfEachField_GivesTheSameInstance()
    {
        // Arrange
        FailureType[] fields = [.. typeof(FailureTypes).GetFields().Select(static field => (FailureType)field.GetValue(null)!)];

        // Act
        FailureType?[] found = [.. fields.Select(static type => FailureTypes.Find(type.Code))];

        // Assert
        Assert.Equal((16, true), (fields.Length, fields.Zip(found).All(static pair => ReferenceEquals(pair.First, pair.Second))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(402)]
    [InlineData(1000)]
    public void Find_UnknownCode_GivesNull(int code)
    {
        // Act
        var type = FailureTypes.Find(code);

        // Assert
        Assert.Null(type);
    }

    private static (int Code, string Name, bool IsTransient) Describe(FailureType type) => (type.Code, type.Name, type.IsTransient);
}
