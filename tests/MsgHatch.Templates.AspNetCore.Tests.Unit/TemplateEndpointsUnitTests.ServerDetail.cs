using System.Reflection;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates.Management;
using NSubstitute;
using NSubstitute.Extensions;

namespace MsgHatch.Templates.AspNetCore.Tests.Unit;

/// <summary>The status of an error decides the fixed detail (D483, D488): a status of 500 or more never shows the message.</summary>
public sealed partial class TemplateEndpointsUnitTests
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
    public async Task GetTemplate_CredentialOrStateError_GivesTheFixedDetailAndNoMarker_D488(int errorCode)
    {
        // Arrange
        AGetTemplateError(new Failure(FailureTypes.Find(errorCode)!, _marker));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("GET", _path, null), Ct);

        // Assert
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal((errorCode, _serverErrorDetail, false), (errorCode, (await ProblemOf(response)).Detail, body.Contains(_marker, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task GetTemplate_OperationCancelled_Gives499WithTheMessage_D483()
    {
        // Arrange
        AGetTemplateError(new Failure(FailureTypes.OperationCancelled, _marker));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("GET", _path, null), Ct);

        // Assert
        Assert.Equal((499, _marker), ((int)response.StatusCode, (await ProblemOf(response)).Detail));
    }

    [Fact]
    public async Task GetTemplate_StoreErrorWithAnExceptionAndAStatusBelow500_GivesTheFixedDetail()
    {
        // Arrange
        AGetTemplateError(new Failure(FailureTypes.ValidationFailed, _marker, new PathTooLongException(_marker))); // a store error of status 400 with its exception

        // Act
        var response = await _host.Client.SendAsync(RequestOf("GET", _path, null), Ct);

        // Assert
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal((400, _serverErrorDetail, false), ((int)response.StatusCode, (await ProblemOf(response)).Detail, body.Contains(_marker, StringComparison.Ordinal)));
    }

    [Theory]
    [MemberData(nameof(EachErrorTypeRows))]
    public async Task GetTemplate_ErrorOfEachType_GivesTheFixedDetailOnlyForAStatusOf500OrMore_D488(int errorCode)
    {
        // Arrange
        AGetTemplateError(new Failure(FailureTypes.Find(errorCode)!, _marker));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("GET", _path, null), Ct);

        // Assert
        Assert.Equal(
            (errorCode, (int)response.StatusCode >= 500 ? _serverErrorDetail : _marker),
            (errorCode, (await ProblemOf(response)).Detail));
    }

    private void AGetTemplateError(Failure error) =>
        _host.Manager.Configure().GetTemplateAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateSource>.ForFailure(error)));
}
