namespace MsgHatch.Channels.Email.Smtp.Tests.Unit.TestTypes;

/// <summary>Valid options of the SMTP client for one fake server: no TLS, no login, and the sender of the shop.</summary>
internal static class SmtpTestOptions
{
    public const string SenderEmail = "noreply@example.com";

    public const string SenderName = "Example Shop";

    public static SmtpOptions For(FakeSmtpServer server, Action<SmtpOptions>? configure = null)
    {
        var options = new SmtpOptions
        {
            Host = "127.0.0.1",
            Port = server.Port,
            Tls = SmtpTls.None,
            SenderEmail = SenderEmail,
            SenderName = SenderName,
            Timeout = TimeSpan.FromSeconds(10),
        };
        configure?.Invoke(options);
        return options;
    }
}
