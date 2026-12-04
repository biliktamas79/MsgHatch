namespace MsgHatch.Channels.Email.Smtp;

/// <summary>The TLS of the connection to the SMTP server (D404). No value falls back to plain text when the server has no TLS.</summary>
public enum SmtpTls
{
    /// <summary>The connection starts with no TLS, and the client starts TLS with STARTTLS before the login. The default port is 587.</summary>
    StartTls,

    /// <summary>The connection starts with TLS (implicit TLS). The default port is 465.</summary>
    Implicit,

    /// <summary>No TLS, for a local test server or a relay on the same machine. The default port is 25. A login is not allowed.</summary>
    None,
}
