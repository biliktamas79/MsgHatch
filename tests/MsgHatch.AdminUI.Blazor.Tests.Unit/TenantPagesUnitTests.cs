using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using MsgHatch.AdminUI.Blazor.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using NSubstitute;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>The tenant list page with the pages of the cursor (D377, D394), on the substitutes of <see cref="RegistryPageContext"/>.</summary>
public sealed class TenantListPageUnitTests : RegistryPageContext
{
    private static readonly TenantEntry _north = new()
    {
        Tenant = new TenantId("north"),
        DisplayName = "North shops",
        Description = null,
        Revision = 2,
        LastModifiedAtUtc = new DateTime(2029, 12, 31, 0, 0, 0, DateTimeKind.Utc),
    };
    private static readonly TenantEntry _south = new()
    {
        Tenant = new TenantId("a/b"),
        DisplayName = null,
        Description = "South",
        Revision = 1,
        LastModifiedAtUtc = new DateTime(2029, 12, 31, 0, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public void Render_TwoTenants_ShowsARowForEachTenantWithTheEscapedLinkOfItsEditPage()
    {
        // Arrange
        TenantQueries.GetTenantsAsync(default!, Xunit.TestContext.Current.CancellationToken).ReturnsForAnyArgs(Ok(new TenantPage([_south, _north], Next: null)));

        // Act
        var cut = Render<TenantListPage>();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            ["a/b", "north"],
            cut.FindAll("[data-cell=tenant]").Select(static cell => cell.TextContent)));
        Assert.Equal(["msghatch/tenants/a%2Fb/edit", "msghatch/tenants/north/edit"], cut.FindAll("[data-action=edit]").Select(static link => link.GetAttribute("href")));
        TenantQueries.Received(1).GetTenantsAsync(new TenantQuery { Limit = 25, After = null }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickNextAndPrevious_PageWithACursor_ReadsThePageAfterTheCursorAndThenTheFirstPageAgain()
    {
        // Arrange
        TenantQueries.GetTenantsAsync(new TenantQuery { Limit = 25, After = null }, Arg.Any<CancellationToken>()).Returns(Ok(new TenantPage([_north], new TenantId("north"))));
        TenantQueries.GetTenantsAsync(new TenantQuery { Limit = 25, After = new TenantId("north") }, Arg.Any<CancellationToken>()).Returns(Ok(new TenantPage([_south], Next: null)));
        var cut = Render<TenantListPage>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-row]")));

        // Act
        cut.Find("[data-page=older]").Click();
        cut.WaitForAssertion(() => Assert.Equal("a/b", cut.Find("[data-cell=tenant]").TextContent));
        var nextPage = (cut.Find("[data-page=newer]").HasAttribute("disabled"), cut.Find("[data-page=older]").HasAttribute("disabled"));
        cut.Find("[data-page=newer]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal("north", cut.Find("[data-cell=tenant]").TextContent));
        Assert.Equal(((false, true), "Previous", "Next"), (nextPage, cut.Find("[data-page=newer]").TextContent, cut.Find("[data-page=older]").TextContent));
        TenantQueries.Received(2).GetTenantsAsync(new TenantQuery { Limit = 25, After = null }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Render_Prerender_CallsNoApi()
    {
        // Arrange
        Prerender();

        // Act
        Render<TenantListPage>();

        // Assert
        Assert.Equal(0, ApiCalls);
    }
}

/// <summary>The page of a new tenant and the edit page of a tenant (D394, D395), on the substitutes of <see cref="RegistryPageContext"/>.</summary>
public sealed class TenantEditPageUnitTests : RegistryPageContext
{
    private static readonly TenantEntry _stored = new()
    {
        Tenant = new TenantId("north"),
        DisplayName = "North shops",
        Description = null,
        Revision = 2,
        LastModifiedAtUtc = new DateTime(2029, 12, 31, 0, 0, 0, DateTimeKind.Utc),
    };

    public TenantEditPageUnitTests() =>
        TenantQueries.GetTenantAsync(_stored.Tenant, Arg.Any<CancellationToken>()).Returns(Ok(_stored));

    [Fact]
    public void ClickSave_ChangedDisplayName_SavesWithTheRevisionOfTheReadAndShowsSaved()
    {
        // Arrange
        TenantCommands.SaveTenantAsync(Arg.Any<TenantEntry>(), Arg.Any<CancellationToken>()).Returns(static call => Ok(call.Arg<TenantEntry>() with { Revision = 3 }));
        var cut = RenderEdit("north");
        cut.WaitForAssertion(() => Assert.Equal("North shops", cut.Find("[data-field=display-name]").GetAttribute("value")));
        cut.Find("[data-field=display-name]").Input("North");

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-state=saved]")));
        TenantCommands.Received(1).SaveTenantAsync(_stored with { DisplayName = "North", LastModifiedAtUtc = default }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_Conflict_ShowsTheErrorAndReadsTheTenantAgain()
    {
        // Arrange
        TenantCommands.SaveTenantAsync(Arg.Any<TenantEntry>(), Arg.Any<CancellationToken>()).Returns(Fail<TenantEntry>(FailureTypes.Conflict));
        var cut = RenderEdit("north");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-field=revision]")));
        cut.Find("[data-field=display-name]").Input("Other");

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            ("409", AdminErrors.ConflictText, "North shops", 0),
            (cut.Find("[data-actions-middle] .alert-danger").GetAttribute("data-error-code"), cut.Find("[data-actions-middle] .alert-danger").TextContent,
                cut.Find("[data-field=display-name]").GetAttribute("value"), cut.FindAll("[data-state=saved]").Count)));
        TenantQueries.Received(2).GetTenantAsync(_stored.Tenant, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ConfirmDelete_StoredTenant_DeletesItsEntryAndGoesToTheList_D395()
    {
        // Arrange
        TenantCommands.DeleteTenantAsync(default, Xunit.TestContext.Current.CancellationToken).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(null));
        var cut = RenderEdit("north");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-action=delete]")));
        cut.Find("[data-action=delete]").Click();
        var effect = cut.WaitForElement("[data-delete-effect]").TextContent;

        // Act
        cut.Find("[data-action=confirm-delete]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal("http://localhost/msghatch/tenants", Navigation.Uri));
        Assert.Contains("stay in their storage", effect, StringComparison.Ordinal);
        TenantCommands.Received(1).DeleteTenantAsync(_stored.Tenant, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_NewTenant_SavesWithTheRevision0AndGoesToItsEditPageWithNoQuestion()
    {
        // Arrange
        var question = JSInterop.Setup<bool>("confirm", static _ => true);
        TenantCommands.SaveTenantAsync(Arg.Any<TenantEntry>(), Arg.Any<CancellationToken>()).Returns(static call => Ok(call.Arg<TenantEntry>() with { Revision = 1 }));
        var cut = Render<TenantEditPage>();
        cut.Find("[data-field=tenant]").Input("a/b");
        cut.Find("[data-field=display-name]").Input("Shops");

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(("http://localhost/msghatch/tenants/a%2Fb/edit", 0), (Navigation.Uri, question.Invocations.Count)));
        TenantCommands.Received(1).SaveTenantAsync(new TenantEntry
        {
            Tenant = new TenantId("a/b"),
            DisplayName = "Shops",
            Description = null,
            Revision = 0,
            LastModifiedAtUtc = default,
        }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_NewTenantWithAnIdThatExists_ShowsThatTheIdExists()
    {
        // Arrange
        TenantCommands.SaveTenantAsync(Arg.Any<TenantEntry>(), Arg.Any<CancellationToken>()).Returns(Fail<TenantEntry>(FailureTypes.Conflict));
        var cut = Render<TenantEditPage>();
        cut.Find("[data-field=tenant]").Input("north");
        cut.WaitForAssertion(() => Assert.Equal("north", cut.Find("[data-field=tenant]").GetAttribute("value")));

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            ("409", "A tenant with this id exists. Choose another id.", "north", "http://localhost/"),
            (cut.Find("[data-actions-middle] .alert-danger").GetAttribute("data-error-code"), cut.Find("[data-actions-middle] .alert-danger").TextContent,
                cut.Find("[data-field=tenant]").GetAttribute("value"), Navigation.Uri)));
        TenantCommands.Received(1).SaveTenantAsync(Arg.Is<TenantEntry>(static entry => entry.Tenant == new TenantId("north") && entry.Revision == 0), Arg.Any<CancellationToken>());
        TenantQueries.DidNotReceiveWithAnyArgs().GetTenantAsync(default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClickSave_NewTenantWithNoId_ShowsValidationFailedAndCallsNoApi()
    {
        // Arrange
        var cut = Render<TenantEditPage>();
        cut.Find("[data-field=display-name]").Input("Shops"); // no tenant id

        // Act
        cut.Find("[data-action=save]").Click();

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            (FailureTypes.ValidationFailed.Code.ToString(System.Globalization.CultureInfo.InvariantCulture), 0),
            (cut.Find("[data-actions-middle] .alert-danger").GetAttribute("data-error-code"), ApiCalls)));
    }

    [Fact]
    public void Render_UnknownTenant_ShowsNotFoundAndNoSaveButton()
    {
        // Arrange
        TenantQueries.GetTenantAsync(new TenantId("west"), Arg.Any<CancellationToken>()).Returns(Fail<TenantEntry>(FailureTypes.NotFound));

        // Act
        var cut = RenderEdit("west");

        // Assert
        cut.WaitForAssertion(() => Assert.Equal(
            ("404", 0),
            (cut.Find("[role=alert]").GetAttribute("data-error-code"), cut.FindAll("[data-action=save]").Count)));
    }

    private IRenderedComponent<TenantEditPage> RenderEdit(string tenant) =>
        Render<TenantEditPage>(parameters => parameters.Add(static page => page.TenantName, tenant));
}

/// <summary>The addresses of the tenant pages (D394).</summary>
public sealed class TenantAdminRoutesUnitTests
{
    [Fact]
    public void TenantEdit_IdWithASlashAndASpace_GivesTheAddressWithTheIdAsOneEscapedSegment()
    {
        // Arrange
        var tenant = new TenantId("a/b c");

        // Act
        var address = TenantAdminRoutes.TenantEdit(tenant);

        // Assert
        Assert.Equal("/msghatch/tenants/a%2Fb%20c/edit", address);
    }

    [Fact]
    public void Routes_TenantPages_AreTheListTheNewTenantAndTheEditPage()
    {
        // Act
        string[] routes =
        [
            .. typeof(TenantListPage).GetCustomAttributes<RouteAttribute>().Select(static route => route.Template),
            .. typeof(TenantEditPage).GetCustomAttributes<RouteAttribute>().Select(static route => route.Template).Order(StringComparer.Ordinal),
        ];

        // Assert
        Assert.Equal(["/msghatch/tenants", "/msghatch/tenants/new", "/msghatch/tenants/{TenantName}/edit"], routes);
    }
}
