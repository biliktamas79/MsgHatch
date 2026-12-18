using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Features;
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
/// <see cref="NotJsonRowsOf"/> gives the requests with no readable JSON content type of each route with a body (D487).
/// <see cref="BodyOfSize"/> gives a JSON body of an exact size for the body limit of a group (D478), which only a host on
/// Kestrel applies. The <c>.AspNetCore</c> unit test projects compile this file.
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

    private RouteGroupHost(WebApplication app, HttpClient client)
    {
        _app = app;
        Client = client;
    }

    public HttpClient Client { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Starts the host. The default policy refuses each signed-in caller, or with <paramref name="admitEachCaller"/> admits
    /// each signed-in caller. With <paramref name="onKestrel"/>, the host listens on a free port of <c>127.0.0.1</c> in place
    /// of a <see cref="TestServer"/>, because only Kestrel applies the body limit of a route.
    /// </summary>
    public static async Task<RouteGroupHost> StartAsync(
        Action<IEndpointRouteBuilder> map, Action<IServiceCollection>? services = null, bool admitEachCaller = false, bool onKestrel = false)
    {
        var builder = WebApplication.CreateSlimBuilder();
        if (onKestrel)
        {
            builder.WebHost.UseUrls("http://127.0.0.1:0");
        }
        else
        {
            builder.WebHost.UseTestServer();
        }

        services?.Invoke(builder.Services);
        builder.Services.AddTestSignIn(authorization: admitEachCaller ? null : TestSignIn.RefuseEachCaller);
        var app = builder.Build();
        map(app);
        await app.StartAsync(Ct);
        return new RouteGroupHost(app, onKestrel ? new HttpClient { BaseAddress = new Uri(app.Urls.Single()) } : app.GetTestClient());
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

    /// <summary>Gives each distinct body limit of the routes that <paramref name="map"/> adds, or null for a route with no limit (D478).</summary>
    public static IReadOnlyList<long?> BodyLimitsOf(Action<IEndpointRouteBuilder> map, Action<IServiceCollection>? services = null) =>
        [.. EndpointsOf(map, services).Select(static route => route.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize).Distinct()];

    /// <summary>A request with the body <c>{}</c> as <see cref="TextBody"/>, or with <see cref="NoBody"/>.</summary>
    public static HttpRequestMessage NotJsonRequestOf(string method, string path, string body) => new(new HttpMethod(method), path)
    {
        Content = body == TextBody ? new StringContent("{}", Encoding.UTF8, TextBody) : null,
    };

    /// <summary>
    /// A JSON request of exactly <paramref name="bytes"/> bytes: <paramref name="start"/>, spaces, and <c>}</c>. The request
    /// has the header <c>Expect: 100-continue</c>, because with no header Kestrel on Linux closes the connection while the
    /// client still sends, and the client gets no 413.
    /// </summary>
    public static HttpRequestMessage BodyOfSize(string method, string path, string start, int bytes) => new(new HttpMethod(method), path)
    {
        Content = new StringContent(start + new string(' ', bytes - start.Length - 1) + "}", Encoding.UTF8, "application/json"),
        Headers = { ExpectContinue = true },
    };

    /// <summary>
    /// Sends a request with no body on a server with no <see cref="IHttpRequestBodyDetectionFeature"/>, so the filter of a
    /// group does not know if the request can have a body (D487). Gives the status of the response.
    /// </summary>
    public async Task<int> SendWithNoBodyDetectionAsync(string method, string path)
    {
        var context = await _app.GetTestServer().SendAsync(
            request =>
            {
                request.Request.Method = method;
                request.Request.Path = path;
                request.Features.Set<IHttpRequestBodyDetectionFeature>(null);
            },
            Ct);
        return context.Response.StatusCode;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync(Ct);
        await _app.DisposeAsync();
    }

    private static IEnumerable<(string Method, string Path)> RoutesOf(Action<IEndpointRouteBuilder> map, Action<IServiceCollection>? services) =>
        EndpointsOf(map, services).SelectMany(static route => (route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
            .Select(method => (method, PathOf(route.RoutePattern))));

    private static List<RouteEndpoint> EndpointsOf(Action<IEndpointRouteBuilder> map, Action<IServiceCollection>? services)
    {
        var builder = WebApplication.CreateSlimBuilder();
        services?.Invoke(builder.Services);
        using var app = builder.Build();
        map(app);
        return [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(static source => source.Endpoints).OfType<RouteEndpoint>()];
    }

    private static string PathOf(RoutePattern pattern) =>
        "/" + string.Join('/', pattern.PathSegments.Select(static segment => string.Concat(segment.Parts.Select(TextOf))));

    private static string TextOf(RoutePatternPart part) => part switch
    {
        RoutePatternLiteralPart literal => literal.Content,
        RoutePatternSeparatorPart separator => separator.Content,
        RoutePatternParameterPart parameter => parameter.ParameterPolicies.Any(static policy => policy.Content == "guid") ? _guidValue
            : parameter.ParameterPolicies.Any(static policy => policy.Content == "int") ? "0"
            : _textValue,
        _ => throw new ArgumentOutOfRangeException(nameof(part), part.PartKind, "The route pattern has a part kind that the test host does not know."),
    };
}
