using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using MsgHatch.Tests.RabbitMq;

[assembly: AssemblyFixture(typeof(RabbitMqContainer))]

namespace MsgHatch.Tests.RabbitMq;

/// <summary>
/// One RabbitMQ broker for the test assembly (D592): the broker of <see cref="RabbitMqIntegrationSettings"/>, for
/// example the local container dev-rabbit, or else a container of <see cref="Image"/> through Testcontainers. The
/// integration tests of the 3 RabbitMQ projects link this file. A machine with no image of the Ryuk container of
/// Testcontainers sets <c>TESTCONTAINERS_RYUK_DISABLED=true</c> for its run (D177).
/// </summary>
public sealed class RabbitMqContainer : IAsyncLifetime
{
    public const string Image = "rabbitmq:4.3-management@sha256:4e628d3cbc61ef45c5918e19bb9844874410d96d4ced897ced7d072d63ad555c";

    private const ushort _amqpPort = 5672;

    private IContainer? _container;

    /// <summary>The AMQP URI of the broker.</summary>
    public Uri Uri { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var settings = RabbitMqIntegrationSettings.Load();
        if (string.IsNullOrWhiteSpace(settings.Uri))
        {
            _container = new ContainerBuilder(Image)
                .WithPortBinding(_amqpPort, assignRandomHostPort: true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"))
                .Build();
            await _container.StartAsync(TestContext.Current.CancellationToken);
            Uri = new UriBuilder("amqp", _container.Hostname, _container.GetMappedPublicPort(_amqpPort)).Uri;
        }
        else
        {
            Uri = new Uri(settings.Uri);
        }

        TestContext.Current.SendDiagnosticMessage($"RabbitMQ from {(_container is null ? "RabbitMqIntegration:Uri" : Image)}.");
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}

/// <summary>
/// The settings of the RabbitMQ broker of the integration tests, from the section <c>RabbitMqIntegration</c> of
/// <c>appsettings.json</c> and of <c>appsettings.Local.json</c>, which git ignores. <c>appsettings.json</c> describes
/// each value.
/// </summary>
public sealed class RabbitMqIntegrationSettings
{
    public const string SectionName = "RabbitMqIntegration";

    public string? Uri { get; set; }

    public static RabbitMqIntegrationSettings Load() =>
        new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Local.json", optional: true)
            .Build()
            .GetSection(SectionName)
            .Get<RabbitMqIntegrationSettings>() ?? new RabbitMqIntegrationSettings();
}
