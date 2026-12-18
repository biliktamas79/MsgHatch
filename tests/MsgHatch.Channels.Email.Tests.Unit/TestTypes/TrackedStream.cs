namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>A stream of fixed bytes that records its dispose, as the attachment store gives it.</summary>
public sealed class TrackedStream(byte[] content) : MemoryStream(content, writable: false)
{
    public bool IsDisposed { get; private set; }

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }
}
