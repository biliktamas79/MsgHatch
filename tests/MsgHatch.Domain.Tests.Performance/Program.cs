using BenchmarkDotNet.Running;
using MsgHatch.Domain.Tests.Performance;

if (args.Contains(TrafficHistoryProbe.Argument))
{
    await TrafficHistoryProbe.RunAsync();
    return;
}

BenchmarkRunner.Run(typeof(DeterministicIdPerfTests).Assembly, args: args);
