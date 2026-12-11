using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Data.EFCore.PostgreSql.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using Npgsql;

namespace MsgHatch.Data.EFCore.PostgreSql.Tests.Unit;

/// <summary>
/// The PostgreSQL dispatch signal with no server (D334): a listener closes each connection, so each connect fails, or a
/// silent listener keeps the connect in the handshake of Npgsql. One open of Npgsql can make several TCP connections, one
/// for each SSL mode that it tries, so a test compares the count of connections with the count after the first listen.
/// The connection string turns off the GSSAPI encryption: with its default <c>Prefer</c>, Npgsql on a machine with GSSAPI
/// credentials first opens a connection with it, closes the connection, and opens a second one, so the count of
/// connections depends on the machine.
/// The tests wait for the connect with real time and <see cref="TestHost.HangGuard"/>, and end the pause with the fake
/// clock. The integration tests cover the notifications between signals on a server.
/// </summary>
public sealed class PostgreSqlDispatchSignalUnitTests : IDisposable
{
    private const int _notListening = 3300;

    private static readonly DispatchTopic _topic = DispatchTopic.ForChannel(TestChannel.Id);
    private static readonly TimeSpan _pauseBeforeTheNextListen = TimeSpan.FromSeconds(5);

    /// <summary>A real time in which the signal can connect to the listener many times, so a missing pause shows.</summary>
    private static readonly TimeSpan _timeForManyConnects = TimeSpan.FromMilliseconds(300);

    /// <summary>A real time in which a warning that the signal logs after its second failed connect shows.</summary>
    private static readonly TimeSpan _timeForALateWarning = TimeSpan.FromMilliseconds(300);

    /// <summary>A real time between two notifications, so the writer of the signal can try a write.</summary>
    private static readonly TimeSpan _timeForAWrite = TimeSpan.FromMilliseconds(20);

    /// <summary>More than the connect timeout of 5 seconds of the signal (D461, D467), and less than the default timeout of Npgsql, 15 seconds.</summary>
    private static readonly TimeSpan _moreThanTheListenTimeout = TimeSpan.FromSeconds(10);

    /// <summary>More than a timeout of 1 second in the connection string, and less than the listen timeout of 5 seconds.</summary>
    private static readonly TimeSpan _moreThanATimeoutOf1Second = TimeSpan.FromSeconds(3);

    private readonly ClosingListener _database = new();
    private readonly FakeTimeProvider _time = TestHost.NewFakeTime();
    private readonly DispatchSignalHost _host;
    private readonly IDispatchSignal _signal;

    public PostgreSqlDispatchSignalUnitTests()
    {
        _host = HostOn(ConnectionStringOf(_database.Port), _time);
        _signal = _host.Signal;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _host.Dispose();
        _database.Dispose();
    }

    [Fact]
    public void UsePostgreSqlDispatchSignal_UnknownKeyInTheConnectionStringOfTheStores_ThrowsArgumentExceptionAtTheResolve()
    {
        // Arrange
        using var host = HostOn("Host=127.0.0.1;Unknown=1", _time); // a key that Npgsql does not know

        // Act
        var exception = Record.Exception(() => host.Signal);

        // Assert
        Assert.IsAssignableFrom<ArgumentException>(exception);
    }

    [Fact]
    public async Task WaitAsync_ConnectFails_ReturnsUnavailable()
    {
        // Act
        var error = await CompletedAsync(_signal.WaitAsync(_topic, Ct));

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task WaitAsync_InThePauseAfterAFailedConnect_ReturnsUnavailableAtOnceWithNoConnect()
    {
        // Arrange
        await CompletedAsync(_signal.WaitAsync(_topic, Ct));
        var connectsOfTheFirstListen = _database.Connections;
        await Task.Delay(_timeForManyConnects, TimeProvider.System, Ct);

        // Act
        var wait = _signal.WaitAsync(_topic, Ct);

        // Assert
        Assert.True(wait.IsCompleted);
        Assert.Equal((FailureTypes.Unavailable, connectsOfTheFirstListen), ((await wait)?.Type, _database.Connections));
    }

    [Fact]
    public async Task WaitAsync_PauseAfterAFailedConnectIsOver_ConnectsAgainAndLogsOneWarningForTheOutage()
    {
        // Arrange
        await CompletedAsync(_signal.WaitAsync(_topic, Ct));
        var connectsOfTheFirstListen = _database.Connections;

        // Act
        _time.Advance(_pauseBeforeTheNextListen);
        await UntilAsync(() => _database.Connections > connectsOfTheFirstListen);
        var error = await CompletedAsync(_signal.WaitAsync(_topic, Ct));
        await Task.Delay(_timeForALateWarning, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
        Assert.Equal([(_notListening, LogLevel.Warning)], [.. _host.LogRecords.Select(static record => (record.Id.Id, record.Level))]);
    }

    [Fact]
    public async Task WaitAsync_NotificationOfTheOwnProcessWhileItConnects_CompletesTheWaitAndNotifyReturnsNoError()
    {
        // Arrange
        using var database = new SilentListener();
        using var host = HostOn(ConnectionStringOf(database.Port), TestHost.NewFakeTime());
        var signal = host.Signal;
        var wait = signal.WaitAsync(_topic, Ct);

        // Act
        var notify = await signal.NotifyAsync(_topic, Ct);

        // Assert
        Assert.Equal(((FailureType?)null, (FailureType?)null), (notify?.Type, (await CompletedAsync(wait))?.Type));
    }

    [Fact]
    public async Task DisposeAsync_WhileItConnects_ClosesTheConnectionBeforeItReturns_F13()
    {
        // Arrange
        using var database = new SilentListener();
        var host = HostOn(ConnectionStringOf(database.Port), TestHost.NewFakeTime());
        await StartTheListenAsync(host.Signal);
        await UntilAsync(() => database.Connections == 1);

        // Act
        await host.DisposeAsync();

        // Assert
        Assert.True(database.EachConnectionIsClosed());
    }

    [Fact]
    public async Task WaitAsync_SignalIsDisposedDuringTheWait_ReturnsUnavailable()
    {
        // Arrange
        using var database = new SilentListener();
        var host = HostOn(ConnectionStringOf(database.Port), TestHost.NewFakeTime());
        var wait = host.Signal.WaitAsync(_topic, Ct);
        await UntilAsync(() => database.Connections == 1);

        // Act
        await host.DisposeAsync();

        // Assert
        Assert.Equal(FailureTypes.Unavailable, (await CompletedAsync(wait))?.Type);
    }

    [Fact]
    public async Task WaitAsync_SilentDatabaseAndNoTimeoutInTheConnectionString_ReturnsUnavailableAfterTheListenTimeout_D461()
    {
        // Arrange
        using var database = new SilentListener();
        using var host = HostOn(ConnectionStringOf(database.Port), TestHost.NewFakeTime());

        // Act
        var error = await host.Signal.WaitAsync(_topic, Ct).AsTask().WaitAsync(_moreThanTheListenTimeout, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task WaitAsync_SilentDatabaseAndATimeoutInTheConnectionString_KeepsTheTimeoutOfTheConnectionString_D461()
    {
        // Arrange
        using var database = new SilentListener();
        using var host = HostOn($"{ConnectionStringOf(database.Port)};Timeout=1", TestHost.NewFakeTime());

        // Act
        var error = await host.Signal.WaitAsync(_topic, Ct).AsTask().WaitAsync(_moreThanATimeoutOf1Second, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task NotifyAsync_SilentDatabaseAndNoTimeoutInTheConnectionString_ReturnsUnavailableAfterTheWriteTimeout_D467()
    {
        // Arrange
        using var database = new SilentListener();
        using var host = HostOn(ConnectionStringOf(database.Port), TestHost.NewFakeTime());

        // Act
        var error = await NotifyUntilAnErrorAsync(host.Signal, _moreThanTheListenTimeout);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error.Type);
    }

    [Fact]
    public async Task NotifyAsync_SilentDatabaseAndATimeoutInTheConnectionString_KeepsTheTimeoutOfTheConnectionString_D467()
    {
        // Arrange
        using var database = new SilentListener();
        using var host = HostOn($"{ConnectionStringOf(database.Port)};Timeout=1", TestHost.NewFakeTime());

        // Act
        var error = await NotifyUntilAnErrorAsync(host.Signal, _moreThanATimeoutOf1Second);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error.Type);
    }

    [Fact]
    public async Task WaitAsync_CallerCancelsWhileItConnects_ReturnsOperationCancelled()
    {
        // Arrange
        using var database = new SilentListener();
        using var host = HostOn(ConnectionStringOf(database.Port), TestHost.NewFakeTime());
        var signal = host.Signal;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var wait = signal.WaitAsync(_topic, cancel.Token);

        // Act
        await cancel.CancelAsync();

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, (await CompletedAsync(wait))?.Type);
    }

    [Fact]
    public async Task NotifyAsync_AfterAFailedWrite_ReturnsUnavailable()
    {
        // Act
        var error = await NotifyUntilAnErrorAsync(_signal, TestHost.HangGuard);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error.Type);
    }

    [Fact]
    public async Task WaitAsync_DataSource_ListensThroughTheDataSourceAndNotOnTheConnectionStringOfTheStores_D385()
    {
        // Arrange
        using var stores = new ClosingListener();
        await using var dataSource = NpgsqlDataSource.Create(ConnectionStringOf(_database.Port));
        using var host = HostOn(dataSource, ConnectionStringOf(stores.Port), _time);

        // Act
        var error = await CompletedAsync(host.Signal.WaitAsync(_topic, Ct));

        // Assert
        Assert.Equal((FailureTypes.Unavailable, true, 0), (error?.Type, _database.Connections > 0, stores.Connections));
    }

    [Fact]
    public async Task NotifyAsync_DataSource_WritesThroughTheDataSourceAndNotOnTheConnectionStringOfTheStores_D385()
    {
        // Arrange
        using var stores = new ClosingListener();
        await using var dataSource = NpgsqlDataSource.Create(ConnectionStringOf(_database.Port));
        using var host = HostOn(dataSource, ConnectionStringOf(stores.Port), _time);

        // Act
        var error = await NotifyUntilAnErrorAsync(host.Signal, TestHost.HangGuard);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, true, 0), (error.Type, _database.Connections > 0, stores.Connections));
    }

    private static DispatchSignalHost HostOn(string connectionString, FakeTimeProvider time) =>
        new(EntityFrameworkTestHost.CreateServices(time), builder => builder.UseEntityFrameworkPostgreSqlStores(connectionString).UsePostgreSqlDispatchSignal());

    private static DispatchSignalHost HostOn(NpgsqlDataSource dataSource, string connectionStringOfTheStores, FakeTimeProvider time) =>
        new(EntityFrameworkTestHost.CreateServices(time), builder => builder.UseEntityFrameworkPostgreSqlStores(connectionStringOfTheStores).UsePostgreSqlDispatchSignal(dataSource));

    /// <summary>Starts the listening connection: a wait with a cancelled token starts it, and returns at once.</summary>
    private static async Task StartTheListenAsync(IDispatchSignal signal) => _ = await signal.WaitAsync(_topic, new CancellationToken(canceled: true));

    private static string ConnectionStringOf(int port) => $"Host=127.0.0.1;Port={port};Database=signal;GssEncryptionMode=Disable";

    private static Task<Failure?> CompletedAsync(ValueTask<Failure?> wait) =>
        wait.AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, guard.Token);
        }
    }

    /// <summary>
    /// Notifies until a notification returns an error, for at most <paramref name="limit"/> of real time. The signal writes
    /// the notifications in the background, and only the result of the next notification shows that a write failed.
    /// </summary>
    private static async Task<Failure> NotifyUntilAnErrorAsync(IDispatchSignal signal, TimeSpan limit)
    {
        using var hang = new CancellationTokenSource(limit, TimeProvider.System);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        Failure? error;
        while ((error = await signal.NotifyAsync(_topic, guard.Token)) is null)
        {
            await Task.Delay(_timeForAWrite, TimeProvider.System, guard.Token);
        }

        return error;
    }
}
