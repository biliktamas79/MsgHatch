using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace MsgHatch.AdminUI.Blazor;

/// <summary>
/// The base class of each routable page of the admin UI packages (D486). Before each set of the parameters, it asks
/// <see cref="IAuthorizationService"/> for the policy <see cref="AdminUIPolicy.Name"/> with the user of
/// <see cref="AuthenticationStateProvider"/>, and keeps no result. Only for a caller that the policy admits does the page
/// run its lifecycle methods. So a caller that the policy refuses gets an empty page, and the page reads no API, also in a
/// host whose router uses a plain <c>RouteView</c>. A host with no authorization services gets an exception of the page.
/// At each change of the authentication state, it asks the policy again with the user of the new state. A caller that the
/// policy refuses gets a forced load of the address of the page, so the check of the new load gives the empty page (D501).
/// The page keeps the result of its last check only for this decision: it forces a load only when its last check admitted
/// the caller, so a page that is already empty for a refused caller gets no more load. After its dispose, the page does
/// nothing for a change, also for a state that was pending at the dispose (D528). A page with its own dispose overrides
/// <see cref="Dispose(bool)"/> and calls the base method.
/// </summary>
public abstract class AdminPageBase : ComponentBase, IDisposable
{
    private bool _listens;
    private bool _disposed;
    private bool _lastCheckAdmitted;

    [Inject]
    private AuthenticationStateProvider AuthenticationState { get; set; } = default!;

    [Inject]
    private IAuthorizationService Authorization { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    /// <summary>
    /// Sets the parameters, and runs the lifecycle methods of the page only when the policy
    /// <see cref="AdminUIPolicy.Name"/> admits the caller.
    /// </summary>
    /// <param name="parameters">The parameters of the page.</param>
    /// <returns>The task of the set.</returns>
    public override async Task SetParametersAsync(ParameterView parameters)
    {
        parameters.SetParameterProperties(this);
        ListenToTheChangesOfTheAuthenticationState();
        if (await AdmitsAsync(await AuthenticationState.GetAuthenticationStateAsync()))
        {
            await base.SetParametersAsync(ParameterView.Empty);
        }
    }

    /// <summary>Stops the reaction to the changes of the authentication state.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Removes the handler of the changes of the authentication state. A page with its own dispose calls this method.</summary>
    /// <param name="disposing">True for a call of <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _disposed = true;
        if (_listens)
        {
            AuthenticationState.AuthenticationStateChanged -= OnAuthenticationStateChanged;
            _listens = false;
        }
    }

    private void ListenToTheChangesOfTheAuthenticationState()
    {
        if (!_listens)
        {
            AuthenticationState.AuthenticationStateChanged += OnAuthenticationStateChanged;
            _listens = true;
        }
    }

    private void OnAuthenticationStateChanged(Task<AuthenticationState> newState) => _ = InvokeAsync(() => LoadAgainWhenRefusedAsync(newState));

    private async Task LoadAgainWhenRefusedAsync(Task<AuthenticationState> newState)
    {
        try
        {
            var state = await newState;
            if (_disposed)
            {
                return;
            }

            var showedThePage = _lastCheckAdmitted;
            if (!await AdmitsAsync(state) && showedThePage && !_disposed)
            {
                Navigation.NavigateTo(Navigation.Uri, forceLoad: true);
            }
        }
        catch (Exception exception)
        {
            await DispatchExceptionAsync(exception);
        }
    }

    private async Task<bool> AdmitsAsync(AuthenticationState state) =>
        _lastCheckAdmitted = (await Authorization.AuthorizeAsync(state.User, AdminUIPolicy.Name)).Succeeded;
}
