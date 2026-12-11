using System.Text.Json;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>The wire form of an error type (D233) and its identity by the code (D238).</summary>
public sealed class FailureTypeBodyUnitTests
{
    public static TheoryData<string> ErrorsRows => [.. ErrorTypesOfErrors.All.Select(static type => type.Name)];

    [Theory]
    [MemberData(nameof(ErrorsRows))]
    public void ToFailureType_BodyOfATypeOfFailureTypes_GivesTheSameInstance(string name)
    {
        // Arrange
        var type = ErrorTypesOfErrors.Named(name);

        // Act
        var roundTrip = FailureTypeBody.From(type).ToFailureType();

        // Assert
        Assert.Same(type, roundTrip);
    }

    [Fact]
    public void ToFailureType_KnownCodeWithAnotherName_GivesTheTypeOfFailureTypesWithItsLocalName()
    {
        // Arrange
        var body = new FailureTypeBody { Code = 404, Name = "NotFoundOfAnotherVersion", IsTransient = true };

        // Act
        var type = body.ToFailureType();

        // Assert
        Assert.Same(FailureTypes.NotFound, type);
    }

    [Fact]
    public void ToFailureType_TypeOfTheConsumer_GivesAnEqualTypeWithTheNameAndTheFlagOfTheBody()
    {
        // Arrange
        const int code = 600;
        const string name = "OrderLocked";
        var consumerType = new FailureType(code, name, IsTransient: true);

        // Act
        var type = FailureTypeBody.From(consumerType).ToFailureType();

        // Assert
        Assert.Equal((consumerType, code, name, true), (type, type.Code, type.Name, type.IsTransient));
    }

    [Fact]
    public void From_NullType_ThrowsArgumentNullException()
    {
        // Act
        var exception = Record.Exception(static () => FailureTypeBody.From(null!));

        // Assert
        Assert.Equal("type", Assert.IsType<ArgumentNullException>(exception).ParamName);
    }

    [Fact]
    public void ApiErrorJson_Body_WritesCamelCaseNamesAndReadsThemBack()
    {
        // Arrange
        var body = FailureTypeBody.From(FailureTypes.Unavailable);

        // Act
        var json = JsonSerializer.Serialize(body, ApiErrorJson.Default.FailureTypeBody);
        var read = JsonSerializer.Deserialize(json, ApiErrorJson.Default.FailureTypeBody);

        // Assert
        Assert.Equal(("""{"code":503,"name":"Unavailable","isTransient":true}""", body), (json, read));
    }

    [Fact]
    public void ContractsAssembly_ReferencesAndPublicTypes_HaveNoHttpConcernAndNoException()
    {
        // Arrange
        var assembly = typeof(FailureTypeBody).Assembly;

        // Act
        string[] httpReferences =
        [
            .. assembly.GetReferencedAssemblies().Select(static reference => reference.Name!)
                .Where(static name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || name == "System.Net.Http"),
        ];
        string[] exceptions = [.. assembly.GetExportedTypes().Where(static type => typeof(Exception).IsAssignableFrom(type)).Select(static type => type.Name)];

        // Assert
        Assert.Equal((0, 0, true), (httpReferences.Length, exceptions.Length, assembly.GetExportedTypes().Length > 0));
    }

    [Theory]
    [InlineData("""{"code":503,"name":"Unavailable"}""")]
    [InlineData("""{"code":503,"name":null,"isTransient":true}""")]
    public void ApiErrorJson_BodyWithAMissingOrNullValue_ThrowsJsonException(string json)
    {
        // Act
        var exception = Record.Exception(() => JsonSerializer.Deserialize(json, ApiErrorJson.Default.FailureTypeBody));

        // Assert
        Assert.IsType<JsonException>(exception);
    }
}
