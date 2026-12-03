namespace MsgHatch.AdminUI;

/// <summary>One outgoing row of the page.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Channel">The channel.</param>
/// <param name="Test">True for the tries of test messages.</param>
/// <param name="PerSecond">The tries per second of each outcome.</param>
public sealed record TrafficOutgoingRow(string MessageType, string Channel, bool Test, IReadOnlyDictionary<string, double> PerSecond);
