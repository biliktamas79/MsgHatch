namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>Shared by the email tests: an email address from its text, so that a row or a factory keeps the text of D389.</summary>
public static class TestAddresses
{
    /// <summary>Gives the address of a valid text. A text that is not an address throws, because the row is wrong.</summary>
    public static EmailAddress An(string text) =>
        EmailAddress.Create(text) is { IsFailure: false } address ? address.Value : throw new ArgumentException("The text of a test address is not valid.", nameof(text));
}
