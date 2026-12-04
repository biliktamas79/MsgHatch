using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// The dispatch signal of a public setup method, and its log records, because the signal type of a package is internal
/// (D380). The host disposes the signal, synchronously or asynchronously. Each test project of the PostgreSQL and the
/// MongoDB signal links this file.
/// </summary>
internal sealed class DispatchSignalHost : IDisposable, IAsyncDisposable
{
    private readonly ServiceProvider _services;

    public DispatchSignalHost(IServiceCollection services, Action<MsgHatchBuilder> setup)
    {
        setup(services.AddMsgHatch());
        _services = services.BuildServiceProvider();
    }

    public IDispatchSignal Signal => _services.GetRequiredService<IDispatchSignal>();

    /// <summary>The log records of the signal, with no record of another category, for example of EF Core.</summary>
    public IReadOnlyList<FakeLogRecord> LogRecords =>
        [.. _services.LogRecords().Where(record => record.Category == Signal.GetType().FullName)];

    public void Dispose() => _services.Dispose();

    public ValueTask DisposeAsync() => _services.DisposeAsync();
}
