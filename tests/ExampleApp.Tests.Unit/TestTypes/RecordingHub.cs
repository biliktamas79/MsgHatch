using System.Collections.Concurrent;
using ExampleApp.Traffic;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;

namespace ExampleApp.Tests.Unit.TestTypes;

/// <summary>A hub context of <see cref="TrafficHub"/> that records each closed second that the publisher sends to a group.</summary>
public sealed class RecordingHub
{
    private readonly ConcurrentQueue<(string Group, TrafficSecond Second)> _sent = new();
    private readonly HashSet<string> _failingGroups = [];

    public RecordingHub()
    {
        var clients = Substitute.For<IHubClients>();
        clients.Group(Arg.Any<string>()).Returns(call => new RecordingProxy(this, call.Arg<string>()));
        Context = Substitute.For<IHubContext<TrafficHub>>();
        Context.Clients.Returns(clients);
    }

    public IHubContext<TrafficHub> Context { get; }

    /// <summary>The seconds of one group, in the order of the sends.</summary>
    public IReadOnlyList<TrafficSecond> SentTo(string group) => [.. _sent.Where(sent => sent.Group == group).Select(static sent => sent.Second)];

    /// <summary>The groups of the sends, in their order.</summary>
    public IReadOnlyList<string> Groups => [.. _sent.Select(static sent => sent.Group)];

    /// <summary>Makes the next send to a group throw, one time.</summary>
    public void FailNextSendTo(string group) => _failingGroups.Add(group);

    private sealed class RecordingProxy(RecordingHub hub, string group) : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            if (hub._failingGroups.Remove(group))
            {
                throw new HubException("send");
            }

            hub._sent.Enqueue((group, (TrafficSecond)args[0]!));
            return Task.CompletedTask;
        }
    }
}
