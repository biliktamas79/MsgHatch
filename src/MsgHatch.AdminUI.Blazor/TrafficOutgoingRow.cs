namespace MsgHatch.AdminUI.Blazor;

/// <summary>One outgoing row of the page.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Channel">The channel.</param>
/// <param name="Test">True for the tries of test messages.</param>
/// <param name="PerSecond">The tries per second of each outcome.</param>
[Equatable]
internal sealed partial record TrafficOutgoingRow(string MessageType, string Channel, bool Test, [property: EqualityComparer(typeof(ReadOnlyDictionaryComparer<string, double>))] IReadOnlyDictionary<string, double> PerSecond);
