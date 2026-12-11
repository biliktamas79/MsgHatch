using MsgHatch.Domain.Routing;

namespace MsgHatch.Tests.Unit.TestTypes;

public sealed record TestChannelSettings(string? Language = null) : ChannelSettings;
