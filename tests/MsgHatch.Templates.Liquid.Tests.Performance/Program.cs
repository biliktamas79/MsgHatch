using BenchmarkDotNet.Running;
using MsgHatch.Templates.Liquid.Tests.Performance;

BenchmarkRunner.Run(typeof(LiquidTemplateEnginePerfTests).Assembly, args: args);
