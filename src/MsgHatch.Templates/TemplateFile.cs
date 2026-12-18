namespace MsgHatch.Templates;

/// <summary>The bytes of one static file in a template store, for example <c>terms.pdf</c> (D613).</summary>
/// <param name="Key">The identity of this version of the file: its id in its store, and its version.</param>
/// <param name="Content">The bytes of the file.</param>
public sealed record TemplateFile(TemplateKey Key, ReadOnlyMemory<byte> Content);
