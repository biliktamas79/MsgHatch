using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace MsgHatch.Channels.Email.Smtp.Tests.Integration.TestTypes;

/// <summary>
/// A self-signed server certificate of <c>localhost</c> and <c>127.0.0.1</c> in the PEM files that Mailpit reads, with its
/// SHA-256 thumbprint for <see cref="SmtpOptions.ServerCertificateThumbprint"/> (D405). No trust store has it.
/// </summary>
public sealed record MailpitCertificate(string CertificatePem, string KeyPem, string Thumbprint)
{
    /// <summary>Makes a certificate that is valid from one day before now to one day after now.</summary>
    public static MailpitCertificate Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));
        var now = TimeProvider.System.GetUtcNow();
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        return new MailpitCertificate(certificate.ExportCertificatePem(), key.ExportPkcs8PrivateKeyPem(), certificate.GetCertHashString(HashAlgorithmName.SHA256));
    }
}
