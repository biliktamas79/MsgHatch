using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Api.Contracts;
using MsgHatch.Templates.Management;
using static MsgHatch.ErrorProblems;

namespace MsgHatch.Templates.AspNetCore;

/// <summary>
/// The routes of the template administration (section 4.22). An endpoint checks only the values that need a type: the
/// message type, the kind, and the tenant id, which <see cref="TemplateEndpointOptions.CanAccess"/> must allow (D369). The
/// queries and the commands validate the language, the part, and the company id (D222, D231).
/// </summary>
internal static class TemplateRoutes
{
    private static readonly TemplateRequestJson _requests = TemplateRequestJson.Default;
    private static readonly TemplateResponseJson _responses = TemplateResponseJson.Default;
    private const string _octetStream = "application/octet-stream";

    public static void MapTo(RouteGroupBuilder group)
    {
        group.MapGet(TemplateApiRoutes.Templates, GetTemplatesAsync);
        group.MapGet(TemplateApiRoutes.Parts, GetTemplatePartsAsync);
        group.MapGet(TemplateApiRoutes.Template, GetTemplateAsync);
        group.MapPut(TemplateApiRoutes.Template, SaveTemplateAsync);
        group.MapDelete(TemplateApiRoutes.Template, DeleteTemplateAsync);
        group.MapPost(TemplateApiRoutes.Check, CheckTemplateAsync);
        group.MapPost(TemplateApiRoutes.Preview, PreviewTemplateAsync);
    }

    /// <summary>Maps the routes of the static files (D617), which take and give <c>application/octet-stream</c>.</summary>
    public static void MapFilesTo(RouteGroupBuilder group)
    {
        group.MapGet(TemplateApiRoutes.File, GetTemplateFileAsync);
        group.MapPut(TemplateApiRoutes.File, SaveTemplateFileAsync);
        group.MapDelete(TemplateApiRoutes.File, DeleteTemplateFileAsync);
    }

    /// <summary>
    /// The endpoint filter of the routes of the static files (D617). A <c>PUT</c> with no content type
    /// <c>application/octet-stream</c> gives 415. Each other request goes to <paramref name="next"/>.
    /// </summary>
    /// <param name="context">The context of the route.</param>
    /// <param name="next">The next filter, or the route.</param>
    /// <returns>The 415 problem, or the result of <paramref name="next"/>.</returns>
    public static ValueTask<object?> RequireOctetStreamContentTypeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        return HttpMethods.IsPut(request.Method) && !IsOctetStream(request.ContentType)
            ? ValueTask.FromResult<object?>(TypedResults.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType))
            : next(context);
    }

    private static Task<IResult> GetTemplatesAsync(HttpContext context, string? messageType, string? companyId) =>
        RunAsync(context, async (ITemplateQueries queries) =>
        {
            var type = Optional(messageType, MessageTypeOf);
            return type.IsFailure ? Problem(type.Failure) : Json(
                await queries.GetTemplatesAsync(new TemplateQuery { Type = type.Value, Scope = companyId }, context.RequestAborted),
                static entries => [.. entries.Select(TemplateEntryResponse.From)],
                _responses.IReadOnlyListTemplateEntryResponse);
        });

    private static Task<IResult> GetTemplatePartsAsync(HttpContext context, string? messageType) =>
        RunAsync(context, async (ITemplateQueries queries) =>
        {
            var type = Optional(messageType, MessageTypeOf);
            return type.IsFailure ? Problem(type.Failure) : Json(
                await queries.GetTemplatePartsAsync(type.Value, context.RequestAborted),
                static parts => [.. parts.Select(TemplatePartResponse.From)],
                _responses.IReadOnlyListTemplatePartResponse);
        });

    private static Task<IResult> GetTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        RunAsync(context, async (ITemplateQueries queries) =>
        {
            var lookup = LookupOf(messageType, language, part, kind, companyId);
            return lookup.IsFailure ? Problem(lookup.Failure) : Json(
                await queries.GetTemplateAsync(lookup.Value, context.RequestAborted),
                source => TemplateResponse.From(lookup.Value, source),
                _responses.TemplateResponse);
        });

    private static Task<IResult> SaveTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        RunAsync(context, async (ITemplateCommands commands) =>
        {
            var lookup = LookupOf(messageType, language, part, kind, companyId);
            if (lookup.IsFailure)
            {
                return Problem(lookup.Failure);
            }

            var body = await ReadAsync(context, _requests.TemplateSaveRequest);
            return body.IsFailure ? Problem(body.Failure) : Json(
                await commands.SaveTemplateAsync(lookup.Value, body.Value.Text, body.Value.Version, context.RequestAborted),
                TemplateEntryResponse.From,
                _responses.TemplateEntryResponse);
        });

    private static Task<IResult> CheckTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        RunAsync(context, async (ITemplateQueries queries) =>
        {
            var lookup = LookupOf(messageType, language, part, kind, companyId);
            if (lookup.IsFailure)
            {
                return Problem(lookup.Failure);
            }

            var body = await ReadAsync(context, _requests.TemplateCheckRequest);
            return body.IsFailure ? Problem(body.Failure) : Json(
                await queries.CheckTemplateAsync(lookup.Value, body.Value.Text, context.RequestAborted),
                static issues => [.. issues.Select(TemplateIssueResponse.From)],
                _responses.IReadOnlyListTemplateIssueResponse);
        });

    private static Task<IResult> PreviewTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        RunAsync(context, async (ITemplateQueries queries) =>
        {
            var lookup = LookupOf(messageType, language, part, kind, companyId);
            if (lookup.IsFailure)
            {
                return Problem(lookup.Failure);
            }

            var body = await ReadAsync(context, _requests.TemplatePreviewRequest);
            return body.IsFailure ? Problem(body.Failure) : Json(
                await queries.PreviewTemplateAsync(lookup.Value, body.Value.Text, context.RequestAborted),
                static previews => [.. previews.Select(TemplatePreviewResponse.From)],
                _responses.IReadOnlyListTemplatePreviewResponse);
        });

    private static Task<IResult> DeleteTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        RunAsync(context, async (ITemplateCommands commands) =>
        {
            var lookup = LookupOf(messageType, language, part, kind, companyId);
            if (lookup.IsFailure)
            {
                return Problem(lookup.Failure);
            }

            var error = await commands.DeleteTemplateAsync(lookup.Value, context.RequestAborted);
            return error is null ? TypedResults.NoContent() : Problem(error);
        });

    private static Task<IResult> GetTemplateFileAsync(HttpContext context, string language, string name, string? companyId) =>
        RunAsync(context, async (ITemplateQueries queries) =>
        {
            var file = await queries.GetTemplateFileAsync(FileLookupOf(language, name, companyId), context.RequestAborted);
            return file.IsFailure
                ? Problem(file.Failure)
                : TypedResults.Bytes(file.Value.Content, _octetStream, entityTag: new EntityTagHeaderValue($"\"{file.Value.Key.Version.ToString(CultureInfo.InvariantCulture)}\""));
        });

    private static Task<IResult> SaveTemplateFileAsync(HttpContext context, string language, string name, string? companyId, long? version) =>
        RunAsync(context, async (ITemplateCommands commands) =>
        {
            if (version is not { } expectedVersion)
            {
                return Problem(new Failure(
                    FailureTypes.ValidationFailed,
                    $"A save of a static file must have the query value {TemplateApiRoutes.Version}: the version that the caller read, or 0 for a new file."));
            }

            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, context.RequestAborted);
            return Json(
                await commands.SaveTemplateFileAsync(FileLookupOf(language, name, companyId), body.ToArray(), expectedVersion, context.RequestAborted),
                TemplateEntryResponse.From,
                _responses.TemplateEntryResponse);
        });

    private static Task<IResult> DeleteTemplateFileAsync(HttpContext context, string language, string name, string? companyId) =>
        RunAsync(context, async (ITemplateCommands commands) =>
        {
            var error = await commands.DeleteTemplateFileAsync(FileLookupOf(language, name, companyId), context.RequestAborted);
            return error is null ? TypedResults.NoContent() : Problem(error);
        });

    private static TemplateLookup FileLookupOf(string language, string name, string? companyId) =>
        new(TemplateAttachments.Type, language, companyId, name, TemplatePartKind.File);

    private static bool IsOctetStream(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var type) && type.MediaType.Equals(_octetStream, StringComparison.OrdinalIgnoreCase);

    private static async Task<IResult> RunAsync<TService>(HttpContext context, Func<TService, Task<IResult>> action)
        where TService : notnull
    {
        var key = await TenantRequests.KeyOfAsync(context, CanAccessOf(context));
        return key.IsFailure
            ? Problem(key.Failure)
            : await action(context.RequestServices.GetRequiredKeyedService<TService>(key.Value));
    }

    private static Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>? CanAccessOf(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<TemplateEndpointOptions>()?.CanAccess;

    private static FailureOr<T?> Optional<T>(string? value, Func<string, FailureOr<T>> parse)
        where T : struct
    {
        if (value is null)
        {
            return (T?)null;
        }

        var parsed = parse(value);
        return parsed.IsFailure ? parsed.Failure : parsed.Value;
    }

    private static FailureOr<TemplateLookup> LookupOf(string messageType, string language, string part, string kind, string? companyId)
    {
        var type = MessageTypeOf(messageType);
        var partKind = KindOf(kind);
        var error = type.Failure ?? partKind.Failure;
        return error is not null ? error : new TemplateLookup(type.Value, language, companyId, part, partKind.Value);
    }

    private static FailureOr<MessageType> MessageTypeOf(string name)
    {
        try
        {
            return new MessageType(name);
        }
        catch (ArgumentException exception)
        {
            return new Failure(FailureTypes.ValidationFailed, exception.Message);
        }
    }

    private static FailureOr<TemplatePartKind> KindOf(string kind) =>
        Enum.GetNames<TemplatePartKind>().Contains(kind, StringComparer.Ordinal)
            ? Enum.Parse<TemplatePartKind>(kind)
            : new Failure(FailureTypes.ValidationFailed, $"The kind must be PlainText, Html, or File. It is {kind}.");

    private static async Task<FailureOr<T>> ReadAsync<T>(HttpContext context, JsonTypeInfo<T> typeInfo)
        where T : class
    {
        try
        {
            return await context.Request.ReadFromJsonAsync(typeInfo, context.RequestAborted) is { } request
                ? request
                : new Failure(FailureTypes.ValidationFailed, $"The body must be a JSON object of {typeof(T).Name}. It is the JSON null.");
        }
        catch (JsonException exception)
        {
            return new Failure(FailureTypes.ValidationFailed, exception.Message);
        }
    }

    private static IResult Json<T, TResponse>(FailureOr<T> result, Func<T, TResponse> toResponse, JsonTypeInfo<TResponse> typeInfo) =>
        result.IsFailure ? Problem(result.Failure) : TypedResults.Json(toResponse(result.Value), typeInfo);

}
