using Bunit;
using MsgHatch.Subscriptions.AdminUI.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.AdminUI.Tests.Unit;

/// <summary>
/// The policy check of each routable page of the package before its first read (D486): a caller that the policy refuses
/// gets an empty page, and the page calls no query, no command, and no verification.
/// </summary>
public sealed class AdminPageBaseUnitTests : SubscriptionPageContext
{
    public static TheoryData<Type> PageRows { get; } =
    [
        typeof(SubscriptionListPage),
        typeof(SubscriptionEditPage),
        typeof(RoutingVerificationPage),
    ];

    [Theory]
    [MemberData(nameof(PageRows))]
    public void Render_CallerThatThePolicyRefuses_RendersNothingAndCallsNoApi(Type page)
    {
        // Arrange
        Caller.SetPolicies(); // signed in, but the policy refuses the caller

        // Act
        var cut = Render(builder =>
        {
            builder.OpenComponent(0, page);
            builder.CloseComponent();
        });

        // Assert
        Assert.Equal((string.Empty, 0), (cut.Markup, ApiCalls));
    }
}
