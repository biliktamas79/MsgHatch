using System.Text;
using Fluid;

namespace MsgHatch.Templates.Liquid;

/// <summary>
/// The output of one Liquid render, with a limit of its length (D361). A write past the limit throws a
/// <see cref="FluidException"/>, so the render gives <c>Errors.TemplateInvalid</c>.
/// </summary>
/// <param name="maxLength">The most characters of the output.</param>
internal sealed class LimitedOutput(int maxLength) : TextWriter
{
    private readonly StringBuilder _text = new();

    public override Encoding Encoding => Encoding.Unicode;

    public override void Write(char value)
    {
        Reserve(1);
        _text.Append(value);
    }

    public override void Write(char[] buffer, int index, int count) => Write(buffer.AsSpan(index, count));

    public override void Write(ReadOnlySpan<char> buffer)
    {
        Reserve(buffer.Length);
        _text.Append(buffer);
    }

    public override void Write(string? value) => Write(value.AsSpan());

    public override string ToString() => _text.ToString();

    private void Reserve(int count)
    {
        if (_text.Length + count > maxLength)
        {
            throw new FluidException($"The output of the template is longer than {maxLength} characters.");
        }
    }
}
