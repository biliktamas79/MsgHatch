using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// A web application on a <see cref="TestServer"/> for the authorization tests of a route group (D474): the test sign-in,
/// a default policy that refuses each signed-in caller, the services of a test, and the mapping of a test.
/// <see cref="RowsOf"/> gives the method and a path of each route of a mapping as test rows, so a new route is a new row.
/// The <c>.AspNetCore</c> unit test projects compile this file.
/// </summary>
internal sealed class RouteGroupHost : IAsyncDisposable
{
    private const string _guidValue = "00000000-0000-0000-0000-000000000001";
    private const string _textValue = "x";

    private readonly WebApplication _app;

    private RouteGroupHost(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    public HttpClient Client { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<RouteGroupHost> StartAsync(Action<IEndpointRouteBuilder> map, Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        services?.Invoke(builder.Services);
        builder.Services.AddTestSignIn(authorization: TestSignIn.RefuseEachCaller);
        var app = builder.Build();
        map(app);
        await app.StartAsync(Ct);
        return new RouteGroupHost(app);
    }

    /// <summary>
    /// Gives the method and a path of each route that <paramref name="map"/> adds. A route value is <c>x</c>, or a fixed GUID
    /// for the constraint <c>guid</c>. A route with no method metadata gives the method <c>GET</c>.
    /// </summary>
    public static TheoryData<string, string> RowsOf(Action<IEndpointRouteBuilder> map, Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        services?.Invoke(builder.Services);
        using var app = builder.Build();
        map(app);
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(static source => source.Endpoints).OfType<RouteEndpoint>();
        TheoryData<string, string> rows = [];
        foreach (var route in routes)
        {
            foreach (var method in route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
            {
                rows.Add(method, PathOf(route.RoutePattern));
            }
        }

        return rows;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync(Ct);
        await _app.DisposeAsync();
    }

    private static string PathOf(RoutePattern pattern) =>
        "/" + string.Join('/', pattern.PathSegments.Select(static segment => string.Concat(segment.Parts.Select(TextOf))));

    private static string TextOf(RoutePatternPart part) => part switch
    {
        RoutePatternLiteralPart literal => literal.Content,
        RoutePatternSeparatorPart separator => separator.Content,
        RoutePatternParameterPart parameter => parameter.ParameterPolicies.Any(static policy => policy.Content == "guid") ? _guidValue : _textValue,
        _ => throw new ArgumentOutOfRangeException(nameof(part), part.PartKind, "The route pattern has a part kind that the test host does not know."),
    };
}
