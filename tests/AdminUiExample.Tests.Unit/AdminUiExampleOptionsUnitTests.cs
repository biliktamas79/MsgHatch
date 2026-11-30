namespace AdminUiExample.Tests.Unit;

/// <summary>The settings of the admin UI example: the address of ExampleApp and the token of the live traffic page (D341).</summary>
public sealed class AdminUiExampleOptionsUnitTests
{
    [Fact]
    public void Validate_NoExampleAppAddress_FailsOnTheAddress()
    {
        // Arrange
        var options = new AdminUiExampleOptions { ApiToken = "token" }; // no ExampleAppAddress

        // Act
        var result = new AdminUiExampleOptionsValidator().Validate(name: null, options);

        // Assert
        Assert.Equal((true, true), (result.Failed, result.FailureMessage!.Contains(nameof(AdminUiExampleOptions.ExampleAppAddress), StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(null, "api")]
    [InlineData("", "api")]
    [InlineData(" ", "api")]
    [InlineData("traffic", "traffic")]
    public void TrafficTokenOrApiToken_TrafficToken_GivesTheTrafficTokenOrElseTheApiToken(string? trafficToken, string expected)
    {
        // Arrange
        var options = new AdminUiExampleOptions { ApiToken = "api", TrafficToken = trafficToken };

        // Act
        var token = options.TrafficTokenOrApiToken;

        // Assert
        Assert.Equal(expected, token);
    }
}
