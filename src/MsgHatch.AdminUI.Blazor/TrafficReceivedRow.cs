namespace MsgHatch.AdminUI.Blazor;

/// <summary>One received row of the page.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Test">True for the test events.</param>
/// <param name="ProcessedPerSecond">The processed events per second.</param>
/// <param name="FailedTries">The failed tries in the bar.</param>
internal sealed record TrafficReceivedRow(string MessageType, bool Test, double ProcessedPerSecond, long FailedTries);
