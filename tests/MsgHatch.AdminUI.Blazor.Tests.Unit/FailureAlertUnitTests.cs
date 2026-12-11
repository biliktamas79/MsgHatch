using Bunit;
using MsgHatch.Domain.Failures;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

public sealed class FailureAlertUnitTests : BunitContext
{
    [Fact]
    public void Render_NoError_ShowsNothing()
    {
        // Act
        var cut = Render<FailureAlert>();

        // Assert
        Assert.Empty(cut.FindAll(".alert"));
    }

    [Fact]
    public void Render_Unavailable_ShowsTheTextOfUnavailableAndTheCode()
    {
        // Act
        var cut = Render<FailureAlert>(p => p.Add(x => x.Failure, new Failure(FailureTypes.Unavailable, "Connection refused.")));

        // Assert
        var alert = cut.Find(".alert-danger");
        Assert.Equal(AdminErrors.UnavailableText, alert.TextContent);
        Assert.Equal("503", alert.GetAttribute("data-error-code"));
    }

    [Fact]
    public void Render_Class_AddsTheClassesToTheAlert()
    {
        // Act
        var cut = Render<FailureAlert>(p => p.Add(x => x.Failure, new Failure(FailureTypes.Unavailable)).Add(x => x.Class, "mb-0 py-1"));

        // Assert
        Assert.Equal("alert alert-danger mb-0 py-1", cut.Find("[role=alert]").ClassName);
    }

    [Fact]
    public void Render_ConflictWithAText_ShowsTheTextInPlaceOfTheTextOfConflict()
    {
        // Arrange
        const string text = "A duplicate.";

        // Act
        var cut = Render<FailureAlert>(p => p.Add(x => x.Failure, new Failure(FailureTypes.Conflict, text)).Add(x => x.Text, text));

        // Assert
        var alert = cut.Find(".alert-danger");
        Assert.Equal((text, "409"), (alert.TextContent, alert.GetAttribute("data-error-code")));
    }
}
