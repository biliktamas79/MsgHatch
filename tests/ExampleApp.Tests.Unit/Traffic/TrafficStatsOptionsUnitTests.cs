using ExampleApp.Traffic;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The validation of the default interval of the traffic stats (D338).</summary>
public sealed class TrafficStatsOptionsUnitTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void Validate_DefaultIntervalSeconds_AcceptsOneToTen(int seconds, bool valid)
    {
        // Arrange
        var options = new TrafficStatsOptions { DefaultIntervalSeconds = seconds };

        // Act
        var result = new TrafficStatsOptionsValidator().Validate(name: null, options);

        // Assert
        Assert.Equal(valid, result.Succeeded);
    }
}
