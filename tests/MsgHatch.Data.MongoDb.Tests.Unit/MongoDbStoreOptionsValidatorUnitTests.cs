using Microsoft.Extensions.Options;
using MsgHatch.Data.MongoDb.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Data.MongoDb.Tests.Unit;

/// <summary>The options tests of <see cref="MongoDbStoreOptions"/>. They need no database.</summary>
public sealed class MongoDbStoreOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<MongoDbStoreOptions> _validator =
        OptionsFailures.ValidatorOf<MongoDbStoreOptions>(static builder => builder.UseMongoDbStores());

    private const string _databaseName = nameof(MongoDbStoreOptions.DatabaseName);

    private const string _writeTimeout = nameof(MongoDbStoreOptions.WriteTimeout);

    private const string _server = "mongodb://localhost:27017";

    public static TheoryData<string?, string[]> DatabaseNameRows => new()
    {
        { null, [_databaseName] },
        { "", [_databaseName] },
        { "   ", [_databaseName] },
        { "msghatch", [] },
        { "Msg_Hatch-2", [] },
        { "msg.hatch", [_databaseName] },
        { "msg hatch", [_databaseName] },
        { "msg$hatch", [_databaseName] },
        { "üzenetek", [_databaseName] },
        { new string('a', 62), [] },
        { new string('a', 63), [] },
        { new string('a', 64), [_databaseName] },
    };

    public static TheoryData<TimeSpan, string[]> WriteTimeoutRows => new()
    {
        { TimeSpan.FromMilliseconds(999), [_writeTimeout] },
        { TimeSpan.FromSeconds(1), [] },
        { TimeSpan.FromSeconds(1) + TimeSpan.FromMilliseconds(1), [] },
        { TimeSpan.FromMinutes(10) - TimeSpan.FromMilliseconds(1), [] },
        { TimeSpan.FromMinutes(10), [] },
        { TimeSpan.FromMinutes(10) + TimeSpan.FromMilliseconds(1), [_writeTimeout] },
    };

    [Fact]
    public void Validate_DefaultOptions_HasAWriteTimeoutOf10Seconds_D536()
    {
        // Arrange
        var options = new MongoDbStoreOptions();

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(TimeSpan.FromSeconds(10), options.WriteTimeout);
        Assert.Empty(OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(WriteTimeoutRows))]
    public void Validate_WriteTimeout_FailsBelow1SecondAndAbove10Minutes_D536(TimeSpan value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new MongoDbStoreOptions { ConnectionString = _server, WriteTimeout = value };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Fact]
    public void Validate_DefaultOptions_PassesWithNoConnectionStringAndHasTheDatabaseNameMsghatch_F4()
    {
        // Arrange
        var options = new MongoDbStoreOptions();

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(([], "msghatch"), (OptionsFailures.FailedProperties(result), options.DatabaseName));
    }

    [Theory]
    [MemberData(nameof(DatabaseNameRows))]
    public void Validate_DatabaseName_FailsWhenItIsMissingHasAnotherCharacterOrIsLongerThan63Characters(
        string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = new MongoDbStoreOptions { ConnectionString = _server, DatabaseName = value! };

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }
}
