using Microsoft.CodeAnalysis;

namespace MsgHatch.SourceGeneration.Http;

/// <summary>Reads one interface with <c>[HttpApi]</c>, and gives its client source or its diagnostics (D236).</summary>
internal static class HttpApiModel
{
    private const string _category = "MsgHatch";
    private const string _failures = "MsgHatch.Domain.Failures";
    private static readonly string[] _httpMethods = ["GET", "POST", "PUT", "DELETE", "PATCH"];

    public static readonly DiagnosticDescriptor GenericOrNested = Error(
        "MSGHATCH002", "An HTTP API interface must be neither generic nor nested",
        "The HTTP API interface '{0}' must be neither generic nor nested, so that the generator can write its client. Declare it at the namespace level with no type parameter.");

    public static readonly DiagnosticDescriptor NoJsonContext = Error(
        "MSGHATCH003", "The JSON contexts of an HTTP API must be JsonSerializerContext types",
        "The JSON context '{0}' of the HTTP API '{1}' must derive from JsonSerializerContext. Pass a source-generated request context and response context to the attribute HttpApi.");

    public static readonly DiagnosticDescriptor NoHttpCall = Error(
        "MSGHATCH004", "Each member of an HTTP API must be a method with HttpCall",
        "The member '{0}' of the HTTP API '{1}' must be an instance method with the attribute HttpCall. Add the attribute, or remove the member.");

    public static readonly DiagnosticDescriptor UnknownHttpMethod = Error(
        "MSGHATCH005", "The HTTP method of a call must be GET, POST, PUT, DELETE, or PATCH",
        "The HTTP method of '{1}' must be GET, POST, PUT, DELETE, or PATCH. It is '{0}'.");

    public static readonly DiagnosticDescriptor RouteValueWithNoParameter = Error(
        "MSGHATCH006", "Each route value must have a parameter",
        "The route value '{0}' of '{1}' must have a parameter with its name. Add the parameter '{0}', or remove the route value.");

    public static readonly DiagnosticDescriptor SecondBody = Error(
        "MSGHATCH007", "A method must have at most one body",
        "The method '{1}' must have at most one parameter with the attribute HttpBody. The parameter '{0}' is a second one.");

    public static readonly DiagnosticDescriptor UnsupportedValue = Error(
        "MSGHATCH008", "A route or query value must have a type that the generator can write",
        "The parameter '{0}' of '{1}' must be a string, a Guid, a number, a bool, an enum, or a DateTime, or for a query value an IReadOnlyList of these. A route value must not be nullable, and a CancellationToken must be the last parameter. Its type is '{2}'.");

    public static readonly DiagnosticDescriptor UnsupportedReturn = Error(
        "MSGHATCH009", "A method must return Task<FailureOr<TResponse>> or Task<Failure?>",
        "The method '{0}' must return Task<FailureOr<TResponse>> or Task<Failure?>. It returns '{1}'.");

    public static readonly DiagnosticDescriptor NotInTheJsonContext = Error(
        "MSGHATCH010", "A body type must be in the request context, and a response type in the response context",
        "The type '{0}' of '{1}' must have a JsonTypeInfo property in the JSON context '{2}' of its direction. Add [JsonSerializable(typeof({0}))] to the context.");

    public static HttpApiOutput OutputOf(GeneratorAttributeSyntaxContext context)
    {
        var api = (INamedTypeSymbol)context.TargetSymbol;
        var hintName = api.ToDisplayString() + ".HttpClient.g.cs";
        var diagnostics = new List<EquatableDiagnostic>();
        if (api.IsGenericType || api.ContainingType is not null)
        {
            return new HttpApiOutput(hintName, null, [EquatableDiagnostic.Of(GenericOrNested, api.Locations[0], api.Name)]);
        }

        var arguments = context.Attributes[0].ConstructorArguments;
        if (NotAJsonContext(arguments) is { } name)
        {
            return new HttpApiOutput(hintName, null, [EquatableDiagnostic.Of(NoJsonContext, api.Locations[0], name, api.Name)]);
        }

        var json = new JsonContexts((INamedTypeSymbol)arguments[0].Value!, (INamedTypeSymbol)arguments[1].Value!);

        var calls = new List<string>();
        foreach (var member in api.GetMembers())
        {
            if (CallOf(member, json, diagnostics) is { } call)
            {
                calls.Add(call);
            }
        }

        return diagnostics.Count > 0
            ? new HttpApiOutput(hintName, null, [.. diagnostics])
            : new HttpApiOutput(hintName, HttpApiSource.ClientOf(api, calls), []);
    }

    private static string? CallOf(ISymbol member, JsonContexts json, List<EquatableDiagnostic> diagnostics)
    {
        if (member is IMethodSymbol { MethodKind: not MethodKind.Ordinary })
        {
            return null;
        }

        var attribute = member.GetAttributes().FirstOrDefault(static a => a.AttributeClass?.ToDisplayString() == HttpApiSource.CallAttribute);
        if (member is not IMethodSymbol { IsStatic: false } method || attribute is not { ConstructorArguments: { Length: 2 } arguments })
        {
            diagnostics.Add(EquatableDiagnostic.Of(NoHttpCall, member.Locations[0], member.Name, member.ContainingType.Name));
            return null;
        }

        var count = diagnostics.Count;
        var httpMethod = arguments[0].Value as string ?? string.Empty;
        if (!_httpMethods.Contains(httpMethod))
        {
            diagnostics.Add(EquatableDiagnostic.Of(UnknownHttpMethod, method.Locations[0], httpMethod, method.Name));
        }

        var response = ResponseOf(method, json.Response, diagnostics);
        var call = new HttpCall(method, httpMethod, RoutePartsOf(arguments[1].Value as string ?? string.Empty), response);
        CheckParameters(call, json.Request, diagnostics);
        return diagnostics.Count == count ? HttpApiSource.MethodOf(call, json) : null;
    }

    private static string? ResponseOf(IMethodSymbol method, INamedTypeSymbol json, List<EquatableDiagnostic> diagnostics)
    {
        var result = method.ReturnType is INamedTypeSymbol { Name: "Task", Arity: 1 } task
            && task.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks"
                ? task.TypeArguments[0] as INamedTypeSymbol
                : null;
        if (result is { Name: "FailureOr", Arity: 1 } && result.ContainingNamespace.ToDisplayString() == _failures)
        {
            return JsonPropertyOf(json, result.TypeArguments[0], method.Locations[0], method.Name, diagnostics);
        }

        if (result is not { Name: "Failure", Arity: 0, NullableAnnotation: not NullableAnnotation.NotAnnotated }
            || result.ContainingNamespace.ToDisplayString() != _failures)
        {
            diagnostics.Add(EquatableDiagnostic.Of(UnsupportedReturn, method.Locations[0], method.Name, method.ReturnType.ToDisplayString()));
        }

        return null;
    }

    private static void CheckParameters(HttpCall call, INamedTypeSymbol json, List<EquatableDiagnostic> diagnostics)
    {
        foreach (var name in call.Route.Where(static part => part.IsValue).Select(static part => part.Text).Distinct())
        {
            if (!call.Method.Parameters.Any(parameter => parameter.Name == name))
            {
                diagnostics.Add(EquatableDiagnostic.Of(RouteValueWithNoParameter, call.Method.Locations[0], name, call.Method.Name));
            }
        }

        var bodies = 0;
        foreach (var parameter in call.Method.Parameters)
        {
            if (HttpCall.IsBody(parameter))
            {
                bodies++;
                if (bodies > 1)
                {
                    diagnostics.Add(EquatableDiagnostic.Of(SecondBody, parameter.Locations[0], parameter.Name, call.Method.Name));
                }

                JsonPropertyOf(json, parameter.Type, parameter.Locations[0], call.Method.Name, diagnostics);
            }
            else if (!call.IsCancellation(parameter) && !HttpValues.CanWrite(parameter.Type, isQueryValue: !call.IsRouteValue(parameter)))
            {
                diagnostics.Add(EquatableDiagnostic.Of(UnsupportedValue, parameter.Locations[0], parameter.Name, call.Method.Name, parameter.Type.ToDisplayString()));
            }
        }
    }

    private static string? JsonPropertyOf(INamedTypeSymbol json, ITypeSymbol type, Location location, string method, List<EquatableDiagnostic> diagnostics)
    {
        var property = json.GetMembers().OfType<IPropertySymbol>().FirstOrDefault(property =>
            property is { IsStatic: false, Type: INamedTypeSymbol { Name: "JsonTypeInfo", Arity: 1 } info }
            && info.ContainingNamespace.ToDisplayString() == "System.Text.Json.Serialization.Metadata"
            && SymbolEqualityComparer.Default.Equals(info.TypeArguments[0], type));
        if (property is null)
        {
            diagnostics.Add(EquatableDiagnostic.Of(NotInTheJsonContext, location, type.ToDisplayString(), method, json.Name));
        }

        return property?.Name;
    }

    /// <summary>Gives the name of the first argument that is not a JSON context, or "null" for a wrong number of arguments.</summary>
    private static string? NotAJsonContext(System.Collections.Immutable.ImmutableArray<TypedConstant> arguments)
    {
        if (arguments.Length != 2)
        {
            return "null";
        }

        foreach (var argument in arguments)
        {
            if (argument.Value is not INamedTypeSymbol json || !IsJsonContext(json))
            {
                return argument.Value is ITypeSymbol type ? type.ToDisplayString() : "null";
            }
        }

        return null;
    }

    private static bool IsJsonContext(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() == "System.Text.Json.Serialization.JsonSerializerContext")
            {
                return true;
            }
        }

        return false;
    }

    private static List<RoutePart> RoutePartsOf(string route)
    {
        var parts = new List<RoutePart>();
        var index = 0;
        while (index < route.Length)
        {
            var open = route.IndexOf('{', index);
            var close = open < 0 ? -1 : route.IndexOf('}', open);
            if (close < 0)
            {
                parts.Add(new RoutePart(route.Substring(index), IsValue: false));
                break;
            }

            if (open > index)
            {
                parts.Add(new RoutePart(route.Substring(index, open - index), IsValue: false));
            }

            parts.Add(new RoutePart(NameOfRouteValue(route.Substring(open + 1, close - open - 1)), IsValue: true));
            index = close + 1;
        }

        return parts;
    }

    private static string NameOfRouteValue(string routeValue)
    {
        var end = routeValue.IndexOfAny([':', '=', '?']);
        return end < 0 ? routeValue : routeValue.Substring(0, end);
    }

    private static DiagnosticDescriptor Error(string id, string title, string message) =>
        new(id, title, message, _category, DiagnosticSeverity.Error, isEnabledByDefault: true);
}

/// <summary>The request context, which writes each request body, and the response context, which reads each response (D549).</summary>
internal sealed record JsonContexts(INamedTypeSymbol Request, INamedTypeSymbol Response);

/// <summary>One literal part or one route value of a route.</summary>
internal sealed record RoutePart(string Text, bool IsValue);

/// <summary>One method of an HTTP API with its HTTP method, its route, and the JSON property of its response, or null for <c>Failure?</c>.</summary>
internal sealed record HttpCall(IMethodSymbol Method, string HttpMethod, List<RoutePart> Route, string? ResponseProperty)
{
    public static bool IsBody(IParameterSymbol parameter) =>
        parameter.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == HttpApiSource.BodyAttribute);

    public bool IsCancellation(IParameterSymbol parameter) =>
        SymbolEqualityComparer.Default.Equals(parameter, Method.Parameters.LastOrDefault())
        && parameter.Type.ToDisplayString() == "System.Threading.CancellationToken";

    public bool IsRouteValue(IParameterSymbol parameter) => Route.Any(part => part.IsValue && part.Text == parameter.Name);

    public IParameterSymbol? Cancellation => Method.Parameters.LastOrDefault() is { } last && IsCancellation(last) ? last : null;
}
