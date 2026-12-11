using System.Reflection;
using MsgHatch.Domain.Failures;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The status of an error decides the fixed detail (D483, D488): a status of 500 or more never shows the message.</summary>
public sealed partial class DeliveryEndpointsUnitTests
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
    public async Task Resume_CredentialOrStateError_GivesTheFixedDetailAndNoMarker_D488(int errorCode)
    {
        // Arrange
        _host.Commands.ResumeChannelAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Find(errorCode)!, _marker)));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", "/delivery/channels/Test/resume", "{}"), Ct);

        // Assert
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal((errorCode, _serverErrorDetail, false), (errorCode, (await ProblemOf(response)).Detail, body.Contains(_marker, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Resume_OperationCancelled_Gives499WithTheMessage_D483()
    {
        // Arrange
        _host.Commands.ResumeChannelAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.OperationCancelled, _marker)));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", "/delivery/channels/Test/resume", "{}"), Ct);

        // Assert
        Assert.Equal((499, _marker), ((int)response.StatusCode, (await ProblemOf(response)).Detail));
    }

    [Fact]
    public async Task Resume_StoreErrorWithAnExceptionAndAStatusBelow500_GivesTheFixedDetail()
    {
        // Arrange
        var error = new Failure(FailureTypes.ValidationFailed, _marker, new PathTooLongException(_marker)); // a store error of status 400 with its exception
        _host.Commands.ResumeChannelAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(error));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", "/delivery/channels/Test/resume", "{}"), Ct);

        // Assert
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal((400, _serverErrorDetail, false), ((int)response.StatusCode, (await ProblemOf(response)).Detail, body.Contains(_marker, StringComparison.Ordinal)));
    }

    [Theory]
    [MemberData(nameof(EachErrorTypeRows))]
    public async Task Resume_ErrorOfEachType_GivesTheFixedDetailOnlyForAStatusOf500OrMore_D488(int errorCode)
    {
        // Arrange
        _host.Commands.ResumeChannelAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Find(errorCode)!, _marker)));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", "/delivery/channels/Test/resume", "{}"), Ct);

        // Assert
        Assert.Equal(
            (errorCode, (int)response.StatusCode >= 500 ? _serverErrorDetail : _marker),
            (errorCode, (await ProblemOf(response)).Detail));
    }
}
