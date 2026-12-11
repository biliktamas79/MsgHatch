using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates;

/// <summary>The filters of a list of templates (D218). A null filter matches each value.</summary>
public sealed record TemplateQuery
{
    /// <summary>The message type.</summary>
    public MessageType? Type { get; init; }

    /// <summary>The template scope. Null matches each scope, and also the templates with no scope.</summary>
    public string? Scope { get; init; }
}
