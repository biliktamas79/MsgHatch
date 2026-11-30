using ExampleApp.Traffic;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The validation of the kept history of the traffic stats (D338).</summary>
public sealed class TrafficStatsOptionsUnitTests
{
    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(600, true)]
    [InlineData(3600, true)]
    [InlineData(3601, false)]
    public void Validate_HistorySeconds_AcceptsSixtyToThreeThousandSixHundred(int seconds, bool valid)
    {
        // Arrange
        var options = new TrafficStatsOptions { HistorySeconds = seconds };

        // Act
        var result = new TrafficStatsOptionsValidator().Validate(name: null, options);

        // Assert
        Assert.Equal(valid, result.Succeeded);
    }
}
