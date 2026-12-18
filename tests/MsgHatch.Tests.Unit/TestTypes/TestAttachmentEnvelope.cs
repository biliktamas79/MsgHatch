using MsgHatch.Domain.Attachments;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>A channel envelope with attachment files, as an email has them (D617).</summary>
/// <param name="Files">The attachment files in their order.</param>
public sealed record TestAttachmentEnvelope(IReadOnlyList<TestAttachment> Files) : IAttachmentEnvelope
{
    IReadOnlyList<IAttachmentReference>? IAttachmentEnvelope.Attachments => Files;
}

/// <summary>One attachment file of a <see cref="TestAttachmentEnvelope"/>.</summary>
public sealed record TestAttachment(string FileName, string ContentType, long Length, string Key) : IAttachmentReference;
