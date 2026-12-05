using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace MsgHatch.Channels.Email.Smtp.Tests.Unit.TestTypes;

/// <summary>
/// A scripted SMTP server on a TCP listener of the loopback address in the test process (D330). It answers each command
/// with its default reply, or with the next reply that a test scripts for the verb. It offers STARTTLS, or starts TLS at
/// the connect, with the certificate of the test. It records each connection: the commands, the envelope, the data, the
/// login, and the QUIT. It records a command before its reply, so a client that awaited the reply finds the record.
/// </summary>
internal sealed class FakeSmtpServer : IAsyncDisposable
{
    /// <summary>The verb of the greeting at the connect.</summary>
    public const string Greeting = "GREETING";

    /// <summary>The verb of the reply to the end of the data.</summary>
    public const string End = "END";

    /// <summary>The id in the default reply to the end of the data.</summary>
    public const string QueuedId = "4FQX2";

    private static readonly Dictionary<string, string> _defaultReplies = new(StringComparer.Ordinal)
    {
        [Greeting] = "220 localhost ESMTP fake",
        ["HELO"] = "250 localhost",
        ["STARTTLS"] = "220 2.0.0 Ready to start TLS",
        ["AUTH"] = "235 2.7.0 Authentication successful",
        ["MAIL"] = "250 2.1.0 Ok",
        ["RCPT"] = "250 2.1.5 Ok",
        ["DATA"] = "354 End data with <CR><LF>.<CR><LF>",
        [End] = $"250 2.0.0 Ok: queued as {QueuedId}",
        ["NOOP"] = "250 2.0.0 Ok",
        ["RSET"] = "250 2.0.0 Ok",
        ["QUIT"] = "221 2.0.0 Bye",
    };

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, ConcurrentQueue<Scripted>> _scripts = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<SmtpSession> _sessions = [];
    private readonly ConcurrentBag<Task> _runs = [];
    private readonly Task _accepts;

    public FakeSmtpServer(X509Certificate2? certificate = null, bool implicitTls = false, bool offersStartTls = false, bool offersAuth = true)
    {
        Certificate = certificate;
        ImplicitTls = implicitTls;
        OffersStartTls = offersStartTls;
        OffersAuth = offersAuth;
        _listener.Start();
        _accepts = AcceptEachConnectionAsync();
    }

    public X509Certificate2? Certificate { get; }

    public bool ImplicitTls { get; }

    public bool OffersStartTls { get; }

    public bool OffersAuth { get; }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>The connections in the order of their accept.</summary>
    public IReadOnlyList<SmtpSession> Sessions => [.. _sessions];

    /// <summary>The next reply to the verb, for example <c>RCPT</c> and <c>550 5.1.1 Unknown user</c>.</summary>
    public void Replies(string verb, params string[] replies)
    {
        foreach (var reply in replies)
        {
            ScriptOf(verb).Enqueue(new Scripted(reply, Hold: null, Closes: false, Hang: null));
        }
    }

    /// <summary>At the next command of the verb, the server reads each later line, and never answers, until the client closes the connection.</summary>
    public Hang HangsAt(string verb)
    {
        var hang = new Hang();
        ScriptOf(verb).Enqueue(new Scripted(Reply: null, Hold: null, Closes: false, hang));
        return hang;
    }

    /// <summary>At the next command of the verb, the server closes the connection with no reply.</summary>
    public void ClosesAt(string verb) => ScriptOf(verb).Enqueue(new Scripted(Reply: null, Hold: null, Closes: true, Hang: null));

    /// <summary>At the next command of the verb, the server gives the reply, for example <c>421</c>, and then closes the connection.</summary>
    public void RepliesAndClosesAt(string verb, string reply) => ScriptOf(verb).Enqueue(new Scripted(reply, Hold: null, Closes: true, Hang: null));

    /// <summary>At the next command of the verb, the server waits for <see cref="Hold.Release"/> before its default reply.</summary>
    public Hold HoldsAt(string verb)
    {
        var hold = new Hold();
        ScriptOf(verb).Enqueue(new Scripted(Reply: null, hold, Closes: false, Hang: null));
        return hold;
    }

    /// <summary>Closes each open connection, as a server that ends an idle connection.</summary>
    public void CloseConnections()
    {
        foreach (var session in _sessions)
        {
            session.Connection.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Dispose();
        CloseConnections();
        await Task.WhenAll([_accepts, .. _runs]);
        _stop.Dispose();
    }

    private ConcurrentQueue<Scripted> ScriptOf(string verb) => _scripts.GetOrAdd(verb, static _ => []);

    private async Task AcceptEachConnectionAsync()
    {
        try
        {
            while (true)
            {
                var connection = await _listener.AcceptTcpClientAsync(_stop.Token);
                var session = new SmtpSession(_sessions.Count + 1, connection);
                _sessions.Enqueue(session);
                _runs.Add(RunAsync(session));
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }

    private async Task RunAsync(SmtpSession session)
    {
        try
        {
            Stream stream = session.Connection.GetStream();
            if (ImplicitTls)
            {
                stream = await StartTlsAsync(stream);
                session.Tls = true;
            }

            await AnswerEachCommandAsync(session, stream);
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException or OperationCanceledException or System.Security.Authentication.AuthenticationException)
        {
        }
        finally
        {
            session.Connection.Dispose();
            session.Close();
        }
    }

    private async Task AnswerEachCommandAsync(SmtpSession session, Stream stream)
    {
        if (!await AnswerAsync(stream, Greeting, _defaultReplies[Greeting]))
        {
            return;
        }

        while (await ReadLineAsync(stream) is { } line)
        {
            var verb = VerbOf(line);
            session.Commands.Enqueue(verb == "AUTH" ? $"AUTH {MechanismOf(line)}" : line);
            switch (verb)
            {
                case "EHLO":
                    await WriteAsync(stream, EhloReply(session));
                    break;
                case "STARTTLS":
                    if (!await AnswerAsync(stream, verb, _defaultReplies[verb]))
                    {
                        return;
                    }

                    stream = await StartTlsAsync(stream);
                    session.Tls = true;
                    break;
                case "AUTH":
                    session.Login = await ReadLoginAsync(stream, line);
                    if (!await AnswerAsync(stream, verb, _defaultReplies[verb]))
                    {
                        return;
                    }

                    break;
                case "MAIL":
                    session.MailFrom = line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim();
                    if (!await AnswerAsync(stream, verb, _defaultReplies[verb]))
                    {
                        return;
                    }

                    break;
                case "RCPT":
                    session.Recipients.Enqueue(line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim());
                    if (!await AnswerAsync(stream, verb, _defaultReplies[verb]))
                    {
                        return;
                    }

                    break;
                case "DATA":
                    if (!await AnswerDataAsync(session, stream))
                    {
                        return;
                    }

                    break;
                case "QUIT":
                    session.Quit = true;
                    await AnswerAsync(stream, verb, _defaultReplies[verb]);
                    return;
                default:
                    if (!await AnswerAsync(stream, verb, _defaultReplies.GetValueOrDefault(verb, "502 5.5.2 Error: command not recognized")))
                    {
                        return;
                    }

                    break;
            }
        }
    }

    private async Task<bool> AnswerDataAsync(SmtpSession session, Stream stream)
    {
        if (!await AnswerAsync(stream, "DATA", _defaultReplies["DATA"], out var reply) || reply?.StartsWith("354", StringComparison.Ordinal) != true)
        {
            return reply is not null;
        }

        var data = new StringBuilder();
        while (await ReadLineAsync(stream) is { } line && line != ".")
        {
            data.Append(line.StartsWith("..", StringComparison.Ordinal) ? line[1..] : line).Append("\r\n");
        }

        session.Data.Enqueue(data.ToString());
        return await AnswerAsync(stream, End, _defaultReplies[End]);
    }

    private Task<bool> AnswerAsync(Stream stream, string verb, string defaultReply) => AnswerAsync(stream, verb, defaultReply, out _);

    private Task<bool> AnswerAsync(Stream stream, string verb, string defaultReply, out string? reply)
    {
        var scripted = ScriptOf(verb).TryDequeue(out var next) ? next : null;
        reply = scripted is null || scripted.Hold is not null ? defaultReply : scripted.Reply;
        return scripted switch
        {
            { Hang: { } hang } => HangAsync(stream, hang),
            { Closes: true, Reply: { } last } => CloseAfterAsync(stream, last),
            { Closes: true } => Task.FromResult(false),
            { Hold: { } hold } => ReplyAfterAsync(stream, hold, defaultReply),
            _ => ReplyAsync(stream, reply!),
        };
    }

    private static async Task<bool> ReplyAsync(Stream stream, string reply)
    {
        await WriteAsync(stream, reply);
        return true;
    }

    private static async Task<bool> CloseAfterAsync(Stream stream, string reply)
    {
        await WriteAsync(stream, reply);
        return false;
    }

    private async Task<bool> ReplyAfterAsync(Stream stream, Hold hold, string reply)
    {
        hold.Reach();
        await hold.Released.WaitAsync(_stop.Token);
        return await ReplyAsync(stream, reply);
    }

    private static async Task<bool> HangAsync(Stream stream, Hang hang)
    {
        hang.Reach();
        while (await ReadLineAsync(stream) is not null)
        {
        }

        return false;
    }

    private string EhloReply(SmtpSession session)
    {
        List<string> lines = ["localhost"];
        if (OffersStartTls && !session.Tls)
        {
            lines.Add("STARTTLS");
        }

        if (OffersAuth)
        {
            lines.Add("AUTH PLAIN LOGIN XOAUTH2");
        }

        lines.Add("8BITMIME");
        return string.Join("\r\n", lines.Select((line, index) => $"250{(index == lines.Count - 1 ? ' ' : '-')}{line}"));
    }

    private static async Task<string> ReadLoginAsync(Stream stream, string line)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var mechanism = parts[1].ToUpperInvariant();
        var first = parts.Length > 2 ? parts[2] : await AskAsync(stream, mechanism == "LOGIN" ? "VXNlcm5hbWU6" : string.Empty);
        if (mechanism == "LOGIN")
        {
            var password = await AskAsync(stream, "UGFzc3dvcmQ6");
            return $"LOGIN {Decoded(first)}\u0000{Decoded(password)}";
        }

        return $"{mechanism} {Decoded(first)}";
    }

    private static async Task<string> AskAsync(Stream stream, string challenge)
    {
        await WriteAsync(stream, $"334 {challenge}");
        return await ReadLineAsync(stream) ?? string.Empty;
    }

    private async Task<Stream> StartTlsAsync(Stream stream)
    {
        var tls = new SslStream(stream, leaveInnerStreamOpen: false);
        await tls.AuthenticateAsServerAsync(Certificate!, clientCertificateRequired: false, checkCertificateRevocation: false).WaitAsync(_stop.Token);
        return tls;
    }

    private static string Decoded(string base64) => Encoding.UTF8.GetString(Convert.FromBase64String(base64));

    private static string VerbOf(string line) => line.Split(' ', 2)[0].ToUpperInvariant();

    private static string MechanismOf(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, var mechanism, ..] ? mechanism.ToUpperInvariant() : string.Empty;

    private static async Task WriteAsync(Stream stream, string reply)
    {
        await stream.WriteAsync(Encoding.UTF8.GetBytes($"{reply}\r\n"));
        await stream.FlushAsync();
    }

    private static async Task<string?> ReadLineAsync(Stream stream)
    {
        var line = new List<byte>();
        var next = new byte[1];
        while (await stream.ReadAsync(next) == 1)
        {
            if (next[0] == '\n' && line is [.., (byte)'\r'])
            {
                return Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(line)[..^1]);
            }

            line.Add(next[0]);
        }

        return null;
    }

    private sealed record Scripted(string? Reply, Hold? Hold, bool Closes, Hang? Hang);

    /// <summary>A held reply: <see cref="Reached"/> completes when the command arrives, and the reply goes after <see cref="Release"/>.</summary>
    internal sealed class Hold
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task;

        public Task Released => _released.Task;

        public void Release() => _released.TrySetResult();

        public void Reach() => _reached.TrySetResult();
    }
}

/// <summary>A command that the server never answers: <see cref="Reached"/> completes when the command arrives.</summary>
internal sealed class Hang
{
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Reached => _reached.Task;

    public void Reach() => _reached.TrySetResult();
}

/// <summary>One connection of <see cref="FakeSmtpServer"/>.</summary>
internal sealed class SmtpSession(int number, TcpClient connection)
{
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int Number { get; } = number;

    /// <summary>Completes when the server ends the connection, for example after the client closed it.</summary>
    public Task Closed => _closed.Task;

    public TcpClient Connection { get; } = connection;

    /// <summary>Each command line in its order, with only the mechanism of an AUTH line.</summary>
    public ConcurrentQueue<string> Commands { get; } = [];

    public ConcurrentQueue<string> Recipients { get; } = [];

    /// <summary>The data of each email, with no dot stuffing.</summary>
    public ConcurrentQueue<string> Data { get; } = [];

    public string? MailFrom { get; set; }

    /// <summary>The mechanism of the last login and its decoded text, for example <c>XOAUTH2 user=...</c>.</summary>
    public string? Login { get; set; }

    public bool Tls { get; set; }

    public bool Quit { get; set; }

    public void Close() => _closed.TrySetResult();
}
