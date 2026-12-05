using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Domain.Health;

/// <summary>The rule of the tags of a health check (D435), and the tags of each registration of MsgHatch (D432).</summary>
internal static class HealthCheckTags
{
    public const string MsgHatch = "msghatch";

    public static IEnumerable<ValidationResult> Validate(IList<string> tags)
    {
        for (var index = 0; index < tags.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(tags[index]))
            {
                yield return new ValidationResult(
                    $"Tags must have no empty tag and no tag of white space only. The tag at the index {index} breaks this rule.", ["Tags"]);
            }
        }
    }

    /// <summary>The tags of the host, with <c>msghatch</c> and the tag of the kind of the check.</summary>
    public static string[] Of(IList<string> tags, string kind) => [.. tags, MsgHatch, kind];
}
