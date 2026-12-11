using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Tests.Unit.Identity;

public sealed class ChannelIdUnitTests
{
    [Fact]
    public void Equals_SameName_AreEqual()
    {
        // Arrange
        var first = new ChannelId("Email");
        var second = new ChannelId("Email");

        // Act
        var equal = first == second;

        // Assert
        Assert.True(equal);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Equals_DifferentNames_AreNotEqual()
    {
        // Arrange
        var first = new ChannelId("Email");
        var second = new ChannelId("SignalR");

        // Act
        var equal = first == second;

        // Assert
        Assert.False(equal);
    }

    [Theory]
    [MemberData(nameof(MessageTypeUnitTests.InvalidNames), MemberType = typeof(MessageTypeUnitTests))]
    public void Constructor_InvalidName_ThrowsArgumentException(string? name)
    {
        // Act
        var exception = Record.Exception(() => new ChannelId(name!));

        // Assert
        Assert.IsAssignableFrom<ArgumentException>(exception);
    }

    [Theory]
    [MemberData(nameof(MessageTypeUnitTests.ValidNames), MemberType = typeof(MessageTypeUnitTests))]
    public void Create_ValidName_GivesTheIdWithTheName_B8(string name)
    {
        // Act
        var channel = ChannelId.Create(name);

        // Assert
        Assert.Equal(name, channel.Value.Name);
    }

    [Theory]
    [MemberData(nameof(MessageTypeUnitTests.InvalidNames), MemberType = typeof(MessageTypeUnitTests))]
    public void Create_InvalidName_GivesValidationFailed_B8(string? name)
    {
        // Act
        var channel = ChannelId.Create(name);

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, channel.Failure?.Type);
    }
}
