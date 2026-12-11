using MsgHatch.Domain.Failures;

namespace MsgHatch.Api.Contracts.Tests.Unit;

/// <summary>Each error type of <see cref="FailureTypes"/>, for the rows of the tests.</summary>
public static class ErrorTypesOfErrors
{
    public static IReadOnlyList<FailureType> All { get; } = [.. typeof(FailureTypes).GetFields().Select(static field => (FailureType)field.GetValue(null)!)];

    public static FailureType Named(string name) => All.Single(type => type.Name == name);
}
