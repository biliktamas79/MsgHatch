using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Smtp.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Smtp.Tests.Unit;

/// <summary>The rules of the SMTP options (D404, D405, D406, D408), each one with the values below, at, and above its limits.</summary>
public sealed class SmtpOptionsValidatorUnitTests
{
    private static readonly IValidateOptions<SmtpOptions> _validator =
        OptionsFailures.ValidatorOf<SmtpOptions>(static builder => builder.UseSmtp());

    private const string _thumbprint = "0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789ABCDEF";
    private const string _host = nameof(SmtpOptions.Host);
    private const string _port = nameof(SmtpOptions.Port);
    private const string _userName = nameof(SmtpOptions.UserName);
    private const string _password = nameof(SmtpOptions.Password);
    private const string _serverCertificateThumbprint = nameof(SmtpOptions.ServerCertificateThumbprint);
    private const string _senderEmail = nameof(SmtpOptions.SenderEmail);
    private const string _senderName = nameof(SmtpOptions.SenderName);
    private const string _timeout = nameof(SmtpOptions.Timeout);
    private const string _maxConnections = nameof(SmtpOptions.MaxConnections);
    private const string _idleTimeout = nameof(SmtpOptions.IdleTimeout);

    public static TheoryData<string?, string[]> HostRows => new()
    {
        { null, [_host] },
        { "", [_host] },
        { "   ", [_host] },
        { "smtp.office365.com", [] },
    };

    public static TheoryData<int?, string[]> PortRows => new()
    {
        { null, [] },
        { -1, [_port] },
        { 0, [_port] },
        { 1, [] },
        { 65535, [] },
        { 65536, [_port] },
    };

    public static TheoryData<string, SmtpTls, string?, string?, string[]> LoginRows => new()
    {
        { "no login with no TLS", SmtpTls.None, null, null, [] },
        { "a login with STARTTLS", SmtpTls.StartTls, "shop", "secret", [] },
        { "a login with implicit TLS", SmtpTls.Implicit, "shop", "secret", [] },
        { "D404: a login with no TLS", SmtpTls.None, "shop", "secret", [_userName] },
        { "D408: a password with no user name", SmtpTls.StartTls, null, "secret", [_userName] },
        { "D408: a user name with no password", SmtpTls.StartTls, "shop", null, [_password] },
    };

    public static TheoryData<string?, string[]> ThumbprintRows => new()
    {
        { null, [] },
        { _thumbprint, [] },
        { _thumbprint[..63], [_serverCertificateThumbprint] },
        { $"{_thumbprint}0", [_serverCertificateThumbprint] },
        { $"{_thumbprint[..63]}g", [_serverCertificateThumbprint] },
        { new string(' ', 64), [_serverCertificateThumbprint] },
        { string.Join(':', _thumbprint.Chunk(2).Select(static pair => new string(pair)))[..64], [_serverCertificateThumbprint] },
    };

    public static TheoryData<string?, string[]> SenderEmailRows => new()
    {
        { null, [_senderEmail] },
        { "", [_senderEmail] },
        { "   ", [_senderEmail] },
        { "noreply.example.com", [_senderEmail] },
        { "noreply@example.com", [] },
    };

    public static TheoryData<int, string[]> SenderNameRows => new()
    {
        { 99, [] },
        { 100, [] },
        { 101, [_senderName] },
    };

    public static TheoryData<string, string[]> SenderNameTextRows => new()
    {
        { "Example Shop", [] },
        { "Példa Kft.", [] },
        { "Smith, John", [] },
        { "Example\r\nBcc: other@example.com", [_senderName] },
        { "Example\tShop", [_senderName] },
    };

    public static TheoryData<string, string[]> TimeoutRows => new()
    {
        { "-00:00:01", [_timeout] },
        { "00:00:00", [_timeout] },
        { "00:00:00.999", [_timeout] },
        { "00:00:01", [] },
        { "00:05:00", [] },
        { "00:05:00.001", [_timeout] },
    };

    public static TheoryData<int, string[]> MaxConnectionsRows => new()
    {
        { -1, [_maxConnections] },
        { 0, [_maxConnections] },
        { 1, [] },
        { 100, [] },
        { 101, [_maxConnections] },
    };

    public static TheoryData<string, string[]> IdleTimeoutRows => new()
    {
        { "00:00:00", [_idleTimeout] },
        { "00:00:00.999", [_idleTimeout] },
        { "00:00:01", [] },
        { "00:10:00", [] },
        { "00:10:00.001", [_idleTimeout] },
    };

    [Theory]
    [MemberData(nameof(HostRows))]
    public void Validate_Host_FailsWhenItIsMissing(string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => o.Host = value!);

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(PortRows))]
    public void Validate_Port_FailsOutsideOneTo65535(int? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => o.Port = value);

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(LoginRows))]
    public void Validate_Login_FailsWithNoTlsOrWithoutItsOtherHalf(string row, SmtpTls tls, string? userName, string? password, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => { o.Tls = tls; o.UserName = userName; o.Password = password; });

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal((row, string.Join(' ', expectedFailedProperties)), (row, string.Join(' ', OptionsFailures.FailedProperties(result))));
    }

    [Theory]
    [MemberData(nameof(ThumbprintRows))]
    public void Validate_ServerCertificateThumbprint_FailsWhenItIsNot64HexadecimalCharacters_D405(string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => o.ServerCertificateThumbprint = value);

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(SenderEmailRows))]
    public void Validate_SenderEmail_FailsWhenItIsMissingOrHasNoAt(string? value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => o.SenderEmail = value!);

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(SenderNameRows))]
    public void Validate_SenderNameLength_FailsAbove100(int length, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => o.SenderName = new string('n', length));

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(SenderNameTextRows))]
    public void Validate_SenderNameWithAControlCharacter_Fails_D385(string value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => o.SenderName = value); // a control character can start another header

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(TimeoutRows))]
    public void Validate_Timeout_FailsOutsideOneSecondToFiveMinutes(string value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => o.Timeout = TimeSpan.Parse(value, System.Globalization.CultureInfo.InvariantCulture));

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(MaxConnectionsRows))]
    public void Validate_MaxConnections_FailsOutsideOneTo100_D406(int value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => o.MaxConnections = value);

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    [Theory]
    [MemberData(nameof(IdleTimeoutRows))]
    public void Validate_IdleTimeout_FailsOutsideOneSecondToTenMinutes_D406(string value, string[] expectedFailedProperties)
    {
        // Arrange
        var options = AnOptions(o => o.IdleTimeout = TimeSpan.Parse(value, System.Globalization.CultureInfo.InvariantCulture));

        // Act
        var result = _validator.Validate(null, options);

        // Assert
        Assert.Equal(expectedFailedProperties, OptionsFailures.FailedProperties(result));
    }

    private static SmtpOptions AnOptions(Action<SmtpOptions> change)
    {
        var options = new SmtpOptions { Host = "smtp.example.com", SenderEmail = "noreply@example.com" };
        change(options);
        return options;
    }
}
