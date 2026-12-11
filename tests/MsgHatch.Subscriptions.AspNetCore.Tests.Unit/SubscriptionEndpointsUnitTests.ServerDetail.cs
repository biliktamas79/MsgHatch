using System.Reflection;
using MsgHatch.Domain.Failures;
using MsgHatch.Subscriptions.AspNetCore.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.AspNetCore.Tests.Unit;

/// <summary>The status of an error decides the fixed detail (D483, D488): a status of 500 or more never shows the message.</summary>
public sealed partial class SubscriptionEndpointsUnitTests
{
    private const string _serverErrorDetail = "The request failed on the server. The log of the server has the cause.";
    private const string _marker = "marker-7f3a";

    public static TheoryData<int> EachErrorTypeRows =>
        [.. typeof(FailureTypes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(static member => member.GetValue(null)).OfType<FailureType>()
            .Select(static type => type.Code)];

    [Theory]
    [InlineData(401)]
    [InlineData(424)]
    [InlineData(426)]
    [InlineData(499)]
    public async Task GetSubscription_CredentialOrStateError_GivesTheFixedDetailAndNoMarker_D488(int errorCode)
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        host.Manager.GetSubscriptionAsync(default, Ct).ReturnsForAnyArgs(ErrorOf(new Failure(FailureTypes.Find(errorCode)!, _marker)));

        // Act
        var response = await host.GetAsync($"/subscriptions/{_anId}");

        // Assert
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal(
            (errorCode, _serverErrorDetail, false),
            (errorCode, (await EndpointHost.ProblemWithErrorTypeOf(response)).Detail, body.Contains(_marker, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task GetSubscription_OperationCancelled_Gives499WithTheMessage_D483()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        host.Manager.GetSubscriptionAsync(default, Ct).ReturnsForAnyArgs(ErrorOf(new Failure(FailureTypes.OperationCancelled, _marker)));

        // Act
        var problem = await EndpointHost.ProblemWithErrorTypeOf(await host.GetAsync($"/subscriptions/{_anId}"));

        // Assert
        Assert.Equal((499, _marker), (problem.Status, problem.Detail));
    }

    [Fact]
    public async Task GetSubscription_StoreErrorWithAnExceptionAndAStatusBelow500_GivesTheFixedDetail()
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        var error = new Failure(FailureTypes.ValidationFailed, _marker, new PathTooLongException(_marker)); // a store error of status 400 with its exception
        host.Manager.GetSubscriptionAsync(default, Ct).ReturnsForAnyArgs(ErrorOf(error));

        // Act
        var response = await host.GetAsync($"/subscriptions/{_anId}");

        // Assert
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal(
            (400, _serverErrorDetail, false),
            ((int)response.StatusCode, (await EndpointHost.ProblemWithErrorTypeOf(response)).Detail, body.Contains(_marker, StringComparison.Ordinal)));
    }

    [Theory]
    [MemberData(nameof(EachErrorTypeRows))]
    public async Task GetSubscription_ErrorOfEachType_GivesTheFixedDetailOnlyForAStatusOf500OrMore_D488(int errorCode)
    {
        // Arrange
        await using var host = await EndpointHost.StartAsync();
        host.Manager.GetSubscriptionAsync(default, Ct).ReturnsForAnyArgs(ErrorOf(new Failure(FailureTypes.Find(errorCode)!, _marker)));

        // Act
        var problem = await EndpointHost.ProblemWithErrorTypeOf(await host.GetAsync($"/subscriptions/{_anId}"));

        // Assert
        Assert.Equal((errorCode, problem.Status >= 500 ? _serverErrorDetail : _marker), (errorCode, problem.Detail));
    }

    private static ValueTask<FailureOr<Subscription>> ErrorOf(Failure error) => ValueTask.FromResult(FailureOr<Subscription>.ForFailure(error));
}
