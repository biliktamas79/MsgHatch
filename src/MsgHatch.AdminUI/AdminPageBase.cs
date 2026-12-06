using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace MsgHatch.AdminUI;

/// <summary>
/// The base class of each routable page of the admin UI packages (D486). Before each set of the parameters, it asks
/// <see cref="IAuthorizationService"/> for the policy <see cref="AdminUIPolicy.Name"/> with the user of
/// <see cref="AuthenticationStateProvider"/>, and keeps no result. Only for a caller that the policy admits does the page
/// run its lifecycle methods. So a caller that the policy refuses gets an empty page, and the page reads no API, also in a
/// host whose router uses a plain <c>RouteView</c>. A host with no authorization services gets an exception of the page.
/// </summary>
public abstract class AdminPageBase : ComponentBase
{
    [Inject]
    private AuthenticationStateProvider AuthenticationState { get; set; } = default!;

    [Inject]
    private IAuthorizationService Authorization { get; set; } = default!;

    /// <summary>
    /// Sets the parameters, and runs the lifecycle methods of the page only when the policy
    /// <see cref="AdminUIPolicy.Name"/> admits the caller.
    /// </summary>
    /// <param name="parameters">The parameters of the page.</param>
    /// <returns>The task of the set.</returns>
    public override async Task SetParametersAsync(ParameterView parameters)
    {
        parameters.SetParameterProperties(this);
        if (await AdmitsCallerAsync())
        {
            await base.SetParametersAsync(ParameterView.Empty);
        }
    }

    private async Task<bool> AdmitsCallerAsync()
    {
        var state = await AuthenticationState.GetAuthenticationStateAsync();
        var result = await Authorization.AuthorizeAsync(state.User, AdminUIPolicy.Name);
        return result.Succeeded;
    }
}
