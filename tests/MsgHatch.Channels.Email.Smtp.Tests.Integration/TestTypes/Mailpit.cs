using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace MsgHatch.Channels.Email.Smtp.Tests.Integration.TestTypes;

/// <summary>
/// A Mailpit of the SMTP integration tests (D410): a container of <see cref="Image"/> through Testcontainers, or the
/// Mailpit of <see cref="MailpitIntegration"/> for the plain tests. The tests read each received email through the REST
/// API of Mailpit. A machine with no image of the Ryuk container of Testcontainers sets
/// <c>TESTCONTAINERS_RYUK_DISABLED=true</c> for its run (D177).
/// </summary>
/// <param name="certificate">The certificate of TLS, or null for no TLS.</param>
/// <param name="environment">The start options of Mailpit as environment variables.</param>
/// <param name="takesTheSettings">Whether the Mailpit of <see cref="MailpitIntegration"/> takes the place of a container.</param>
public abstract class Mailpit(MailpitCertificate? certificate, Dictionary<string, string> environment, bool takesTheSettings = false) : IAsyncLifetime
{
    public const string Image = "axllent/mailpit:v1.34.1@sha256:1c0beb8db617aa61841cfcbb166529a6c246f606059038e3b0bf08d609fbfb3d";

    private const ushort _smtpContainerPort = 1025;
    private const ushort _apiContainerPort = 8025;
    private const string _certificateFile = "/certs/cert.pem";
    private const string _keyFile = "/certs/key.pem";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private IContainer? _container;
    private HttpClient? _api;

    public MailpitCertificate? Certificate => certificate;

    public string Host { get; private set; } = string.Empty;

    public int SmtpPort { get; private set; }

    private HttpClient Api => _api ?? throw new InvalidOperationException("The Mailpit has not started.");

    public async ValueTask InitializeAsync()
    {
        Uri apiAddress;
        if (takesTheSettings && MailpitIntegration.IsConfigured)
        {
            apiAddress = new Uri(MailpitIntegration.Settings.ApiAddress!);
            Host = apiAddress.Host;
            SmtpPort = MailpitIntegration.Settings.SmtpPort!.Value;
        }
        else
        {
            _container = NewContainer();
            await _container.StartAsync(TestContext.Current.CancellationToken);
            Host = _container.Hostname;
            SmtpPort = _container.GetMappedPublicPort(_smtpContainerPort);
            apiAddress = new UriBuilder(Uri.UriSchemeHttp, Host, _container.GetMappedPublicPort(_apiContainerPort)).Uri;
        }

        _api = new HttpClient { BaseAddress = apiAddress };
        TestContext.Current.SendDiagnosticMessage($"{GetType().Name} from {(_container is null ? "MailpitIntegration" : Image)}.");
    }

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        _api?.Dispose();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>The received email whose header Message-ID has the id, with no angle brackets.</summary>
    public async Task<MailpitMessage> MessageAsync(string messageId, CancellationToken ct)
    {
        var search = await Api.GetFromJsonAsync<MailpitSearch>($"api/v1/search?query={Uri.EscapeDataString($"message-id:{messageId}")}", _json, ct);
        return (await Api.GetFromJsonAsync<MailpitMessage>($"api/v1/message/{search!.Messages.Single().Id}", _json, ct))!;
    }

    /// <summary>The bytes of a MIME part of a received email, for example of an attachment.</summary>
    public Task<byte[]> PartAsync(string id, string partId, CancellationToken ct) => Api.GetByteArrayAsync($"api/v1/message/{id}/part/{partId}", ct);

    /// <summary>Sets the triggers of Chaos. Each trigger that the dictionary does not have gets the probability 0.</summary>
    public async Task SetChaosAsync(Dictionary<string, MailpitTrigger> triggers, CancellationToken ct)
    {
        using var response = await Api.PutAsJsonAsync("api/v1/chaos", triggers, _json, ct);
        response.EnsureSuccessStatusCode();
    }

    private IContainer NewContainer()
    {
        var builder = new ContainerBuilder(Image)
            .WithPortBinding(_smtpContainerPort, assignRandomHostPort: true)
            .WithPortBinding(_apiContainerPort, assignRandomHostPort: true)
            .WithEnvironment(environment)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(_apiContainerPort).ForPath("/readyz")));
        if (certificate is not null)
        {
            builder = builder
                .WithResourceMapping(Encoding.ASCII.GetBytes(certificate.CertificatePem), FilePath.Of(_certificateFile))
                .WithResourceMapping(Encoding.ASCII.GetBytes(certificate.KeyPem), FilePath.Of(_keyFile))
                .WithEnvironment("MP_SMTP_TLS_CERT", _certificateFile)
                .WithEnvironment("MP_SMTP_TLS_KEY", _keyFile);
        }

        return builder.Build();
    }
}

/// <summary>A Mailpit with no TLS and no login: the Mailpit of the settings, or else a container.</summary>
public sealed class PlainMailpit() : Mailpit(certificate: null, [], takesTheSettings: true);

/// <summary>A Mailpit that requires STARTTLS with a test certificate, and accepts each login.</summary>
public sealed class StartTlsMailpit() : Mailpit(
    MailpitCertificate.Create(), new() { ["MP_SMTP_REQUIRE_STARTTLS"] = "true", ["MP_SMTP_AUTH_ACCEPT_ANY"] = "true" });

/// <summary>A Mailpit that requires TLS from the connect, with a test certificate.</summary>
public sealed class ImplicitTlsMailpit() : Mailpit(MailpitCertificate.Create(), new() { ["MP_SMTP_REQUIRE_TLS"] = "true" });

/// <summary>A Mailpit as <see cref="StartTlsMailpit"/> with Chaos, whose triggers a test sets through the API.</summary>
public sealed class ChaosMailpit() : Mailpit(
    MailpitCertificate.Create(),
    new() { ["MP_SMTP_REQUIRE_STARTTLS"] = "true", ["MP_SMTP_AUTH_ACCEPT_ANY"] = "true", ["MP_ENABLE_CHAOS"] = "true" });

/// <summary>A trigger of Chaos: the reply code and the probability in percent.</summary>
public sealed record MailpitTrigger(int ErrorCode, int Probability);

/// <summary>The result of a search of the REST API.</summary>
public sealed record MailpitSearch(MailpitSummary[] Messages);

/// <summary>The summary of a received email.</summary>
public sealed record MailpitSummary(string Id);

/// <summary>A received email of the REST API.</summary>
public sealed record MailpitMessage(
    string Id,
    string MessageId,
    MailpitAddress From,
    MailpitAddress[] To,
    MailpitAddress[] Cc,
    MailpitAddress[] Bcc,
    MailpitAddress[] ReplyTo,
    string Subject,
    string Text,
    string Html,
    string Username,
    MailpitAttachment[] Attachments);

/// <summary>An attachment of a received email, with the id of its MIME part.</summary>
public sealed record MailpitAttachment(string PartID, string FileName, string ContentType, long Size);

/// <summary>An address of a received email.</summary>
public sealed record MailpitAddress(string Name, string Address);
