using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// A web application on a <see cref="TestServer"/> for the tests of a route group: the test sign-in, a default policy that
/// refuses each signed-in caller (D474) or admits it, the services of a test, and the mapping of a test.
/// <see cref="RowsOf"/> gives the method and a path of each route of a mapping as test rows, so a new route is a new row.
/// <see cref="NotJsonRowsOf"/> gives the requests with no readable JSON content type of each route with a body (D487). The
/// <c>.AspNetCore</c> unit test projects compile this file.
/// </summary>
internal sealed class RouteGroupHost : IAsyncDisposable
{
    /// <summary>A request body with the content type <c>text/plain</c>.</summary>
    public const string TextBody = "text/plain";

    /// <summary>A request with no body and no content type.</summary>
    public const string NoBody = "no body";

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

    /// <summary>
    /// Starts the host. The default policy refuses each signed-in caller, or with <paramref name="admitEachCaller"/> admits
    /// each signed-in caller.
    /// </summary>
    public static async Task<RouteGroupHost> StartAsync(
        Action<IEndpointRouteBuilder> map, Action<IServiceCollection>? services = null, bool admitEachCaller = false)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        services?.Invoke(builder.Services);
        builder.Services.AddTestSignIn(authorization: admitEachCaller ? null : TestSignIn.RefuseEachCaller);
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
        TheoryData<string, string> rows = [];
        foreach (var (method, path) in RoutesOf(map, services))
        {
            rows.Add(method, path);
        }

        return rows;
    }

    /// <summary>
    /// Gives 2 rows for each <c>POST</c> and each <c>PUT</c> route that <paramref name="map"/> adds: one with
    /// <see cref="TextBody"/>, and one with <see cref="NoBody"/>.
    /// </summary>
    public static TheoryData<string, string, string> NotJsonRowsOf(Action<IEndpointRouteBuilder> map, Action<IServiceCollection>? services = null)
    {
        TheoryData<string, string, string> rows = [];
        foreach (var (method, path) in RoutesOf(map, services).Where(static route => route.Method is "POST" or "PUT"))
        {
            rows.Add(method, path, TextBody);
            rows.Add(method, path, NoBody);
        }

        return rows;
    }

    /// <summary>A request with the body <c>{}</c> as <see cref="TextBody"/>, or with <see cref="NoBody"/>.</summary>
    public static HttpRequestMessage NotJsonRequestOf(string method, string path, string body) => new(new HttpMethod(method), path)
    {
        Content = body == TextBody ? new StringContent("{}", Encoding.UTF8, TextBody) : null,
    };

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync(Ct);
        await _app.DisposeAsync();
    }

    private static IEnumerable<(string Method, string Path)> RoutesOf(Action<IEndpointRouteBuilder> map, Action<IServiceCollection>? services)
    {
        var builder = WebApplication.CreateSlimBuilder();
        services?.Invoke(builder.Services);
        using var app = builder.Build();
        map(app);
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(static source => source.Endpoints).OfType<RouteEndpoint>();
        return [.. routes.SelectMany(static route => (route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
            .Select(method => (method, PathOf(route.RoutePattern))))];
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
