using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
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
    private static readonly TemplateEndpointJson _json = TemplateEndpointJson.Default;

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

    private static Task<IResult> GetTemplatesAsync(HttpContext context, string? messageType, string? companyId) =>
        RunAsync(context, async (ITemplateQueries queries) =>
        {
            var type = Optional(messageType, MessageTypeOf);
            return type.IsError ? Problem(type.Error) : Json(
                await queries.GetTemplatesAsync(new TemplateQuery(type.Value, companyId), context.RequestAborted),
                static entries => [.. entries.Select(TemplateEntryResponse.From)],
                _json.IReadOnlyListTemplateEntryResponse);
        });

    private static Task<IResult> GetTemplatePartsAsync(HttpContext context, string? messageType) =>
        RunAsync(context, async (ITemplateQueries queries) =>
        {
            var type = Optional(messageType, MessageTypeOf);
            return type.IsError ? Problem(type.Error) : Json(
                await queries.GetTemplatePartsAsync(type.Value, context.RequestAborted),
                static parts => [.. parts.Select(TemplatePartResponse.From)],
                _json.IReadOnlyListTemplatePartResponse);
        });

    private static Task<IResult> GetTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        RunAsync(context, async (ITemplateQueries queries) =>
        {
            var lookup = LookupOf(messageType, language, part, kind, companyId);
            return lookup.IsError ? Problem(lookup.Error) : Json(
                await queries.GetTemplateAsync(lookup.Value, context.RequestAborted),
                source => TemplateResponse.From(lookup.Value, source),
                _json.TemplateResponse);
        });

    private static Task<IResult> SaveTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        !context.Request.HasReadableJsonContentType()
            ? Task.FromResult<IResult>(TypedResults.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType))
            : RunAsync(context, async (ITemplateCommands commands) =>
            {
                var lookup = LookupOf(messageType, language, part, kind, companyId);
                if (lookup.IsError)
                {
                    return Problem(lookup.Error);
                }

                var body = await ReadAsync(context, _json.TemplateSaveRequest);
                return body.IsError ? Problem(body.Error) : Json(
                    await commands.SaveTemplateAsync(lookup.Value, body.Value.Text, body.Value.Version, context.RequestAborted),
                    TemplateEntryResponse.From,
                    _json.TemplateEntryResponse);
            });

    private static Task<IResult> CheckTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        !context.Request.HasReadableJsonContentType()
            ? Task.FromResult<IResult>(TypedResults.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType))
            : RunAsync(context, async (ITemplateQueries queries) =>
            {
                var lookup = LookupOf(messageType, language, part, kind, companyId);
                if (lookup.IsError)
                {
                    return Problem(lookup.Error);
                }

                var body = await ReadAsync(context, _json.TemplateCheckRequest);
                return body.IsError ? Problem(body.Error) : Json(
                    await queries.CheckTemplateAsync(lookup.Value, body.Value.Text, context.RequestAborted),
                    static issues => [.. issues.Select(TemplateIssueResponse.From)],
                    _json.IReadOnlyListTemplateIssueResponse);
            });

    private static Task<IResult> PreviewTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        !context.Request.HasReadableJsonContentType()
            ? Task.FromResult<IResult>(TypedResults.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType))
            : RunAsync(context, async (ITemplateQueries queries) =>
            {
                var lookup = LookupOf(messageType, language, part, kind, companyId);
                if (lookup.IsError)
                {
                    return Problem(lookup.Error);
                }

                var body = await ReadAsync(context, _json.TemplatePreviewRequest);
                return body.IsError ? Problem(body.Error) : Json(
                    await queries.PreviewTemplateAsync(lookup.Value, body.Value.Text, context.RequestAborted),
                    static previews => [.. previews.Select(TemplatePreviewResponse.From)],
                    _json.IReadOnlyListTemplatePreviewResponse);
            });

    private static Task<IResult> DeleteTemplateAsync(
        HttpContext context, string messageType, string language, string part, string kind, string? companyId) =>
        RunAsync(context, async (ITemplateCommands commands) =>
        {
            var lookup = LookupOf(messageType, language, part, kind, companyId);
            if (lookup.IsError)
            {
                return Problem(lookup.Error);
            }

            var error = await commands.DeleteTemplateAsync(lookup.Value, context.RequestAborted);
            return error is null ? TypedResults.NoContent() : Problem(error);
        });

    private static async Task<IResult> RunAsync<TService>(HttpContext context, Func<TService, Task<IResult>> action)
        where TService : notnull
    {
        var key = await TenantRequests.KeyOfAsync(context, CanAccessOf(context));
        return key.IsError
            ? Problem(key.Error)
            : await action(context.RequestServices.GetRequiredKeyedService<TService>(key.Value));
    }

    private static Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>? CanAccessOf(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<TemplateEndpointOptions>()?.CanAccess;

    private static ErrorOr<T?> Optional<T>(string? value, Func<string, ErrorOr<T>> parse)
        where T : struct
    {
        if (value is null)
        {
            return (T?)null;
        }

        var parsed = parse(value);
        return parsed.IsError ? parsed.Error : parsed.Value;
    }

    private static ErrorOr<TemplateLookup> LookupOf(string messageType, string language, string part, string kind, string? companyId)
    {
        var type = MessageTypeOf(messageType);
        var partKind = KindOf(kind);
        var error = type.Error ?? partKind.Error;
        return error is not null ? error : new TemplateLookup(type.Value, language, companyId, part, partKind.Value);
    }

    private static ErrorOr<MessageType> MessageTypeOf(string name)
    {
        try
        {
            return new MessageType(name);
        }
        catch (ArgumentException exception)
        {
            return new Error(Errors.ValidationFailed, exception.Message);
        }
    }

    private static ErrorOr<TemplatePartKind> KindOf(string kind) =>
        Enum.GetNames<TemplatePartKind>().Contains(kind, StringComparer.Ordinal)
            ? Enum.Parse<TemplatePartKind>(kind)
            : new Error(Errors.ValidationFailed, $"The kind must be PlainText or Html. It is {kind}.");

    private static async Task<ErrorOr<T>> ReadAsync<T>(HttpContext context, JsonTypeInfo<T> typeInfo)
        where T : class
    {
        try
        {
            return await context.Request.ReadFromJsonAsync(typeInfo, context.RequestAborted) is { } request
                ? request
                : new Error(Errors.ValidationFailed, $"The body must be a JSON object of {typeof(T).Name}. It is the JSON null.");
        }
        catch (JsonException exception)
        {
            return new Error(Errors.ValidationFailed, exception.Message);
        }
    }

    private static IResult Json<T, TResponse>(ErrorOr<T> result, Func<T, TResponse> toResponse, JsonTypeInfo<TResponse> typeInfo) =>
        result.IsError ? Problem(result.Error) : TypedResults.Json(toResponse(result.Value), typeInfo);

}
