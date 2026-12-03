using System.Globalization;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Verification;

namespace MsgHatch.Subscriptions.Tests.Unit.Verification;

/// <summary>The rules of a routing verification request that need no state (D248, D377), with a row for each rule.</summary>
public sealed class RoutingVerificationRulesUnitTests
{
    public static TheoryData<string, RoutingVerificationRequest, int?> RequestRows => new()
    {
        { "a valid request", new RoutingVerificationRequest([new UserId("1")], ["en", "hu"]), null },
        { "no test users and no languages", new RoutingVerificationRequest([], []), null },
        { "an empty language", new RoutingVerificationRequest([new UserId("1")], ["en", ""]), 400 },
        { "a language of white space", new RoutingVerificationRequest([new UserId("1")], ["\t"]), 400 },
        { "a null language", new RoutingVerificationRequest([new UserId("1")], [null!]), 400 },
        { "no list of languages", new RoutingVerificationRequest([new UserId("1")], null!), 400 },
        { "no list of test users", new RoutingVerificationRequest(null!, ["en"]), 400 },
        { "X8: 100 test users and 20 languages", new RoutingVerificationRequest(Users(100), Languages(20)), null },
        { "X8: 101 test users", new RoutingVerificationRequest(Users(101), ["en"]), 400 },
        { "X8: 21 languages", new RoutingVerificationRequest([new UserId("1")], Languages(21)), 400 },
        { "B-13: a default test user", new RoutingVerificationRequest([new UserId("1"), default], ["en"]), 400 },
        { "B-13: the default message type", new RoutingVerificationRequest([new UserId("1")], ["en"], default(MessageType)), 400 },
    };

    [Theory]
    [MemberData(nameof(RequestRows))]
    public void Check_Request_GivesTheCodeOfTheRule(string row, RoutingVerificationRequest request, int? expected)
    {
        // Act
        var error = RoutingVerificationRules.Check(request);

        // Assert
        Assert.Equal((row, expected), (row, error?.Type.Code));
    }

    [Fact]
    public void Check_NullRequest_ThrowsArgumentNullException()
    {
        // Act
        var exception = Record.Exception(static () => RoutingVerificationRules.Check(null!));

        // Assert
        Assert.Equal("request", Assert.IsType<ArgumentNullException>(exception).ParamName);
    }

    private static UserId[] Users(int count) => [.. Enumerable.Range(1, count).Select(static id => new UserId(id.ToString(CultureInfo.InvariantCulture)))];

    private static string[] Languages(int count) => [.. Enumerable.Range(1, count).Select(static index => string.Create(CultureInfo.InvariantCulture, $"l{index}"))];
}
