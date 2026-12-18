namespace MsgHatch.Tests.Unit.Contracts;

/// <summary>The rows of <see cref="AttachmentStoreTestsBase{TStore}"/>, in a class with no type parameter (CA1000).</summary>
public static class AttachmentStoreTestRows
{
    /// <summary>The SHA-256 of the UTF-8 bytes of <c>abc</c>.</summary>
    public const string AbcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    public static TheoryData<string, string?, string> KeyRows => new()
    {
        { "no tenant", null, $"2030-01-01/no-tenant/{AbcHash}" },
        { "a tenant with a capital letter", "Acme", $"2030-01-01/tenants/^acme/{AbcHash}" },
        { "a tenant with a dot", "a.b", $"2030-01-01/tenants/a%2Eb/{AbcHash}" },
    };

    public static TheoryData<string, DateTime, string> DayRows => new()
    {
        { "the last tick of a day", new DateTime(2030, 1, 1, 23, 59, 59, DateTimeKind.Utc).AddTicks(9_999_999), $"2030-01-01/no-tenant/{AbcHash}" },
        { "the start of the next day", new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc), $"2030-01-02/no-tenant/{AbcHash}" },
    };

    public static TheoryData<string, string> KeyOfAnotherPatternRows => new()
    {
        { "empty", string.Empty },
        { "a parent folder", $"2030-01-01/no-tenant/../{AbcHash}" },
        { "a parent folder as the tenant", $"2030-01-01/tenants/../{AbcHash}" },
        { "a rooted key", $"/2030-01-01/no-tenant/{AbcHash}" },
        { "a drive", $"C:/2030-01-01/no-tenant/{AbcHash}" },
        { "a backslash", $"2030-01-01\\no-tenant\\{AbcHash}" },
        { "a day that is no date", $"2030-13-01/no-tenant/{AbcHash}" },
        { "a hash with capital letters", $"2030-01-01/no-tenant/{AbcHash.ToUpperInvariant()}" },
        { "a hash of 63 letters", $"2030-01-01/no-tenant/{AbcHash[1..]}" },
        { "a tenant folder with a capital letter", $"2030-01-01/tenants/Acme/{AbcHash}" },
        { "an extra folder", $"2030-01-01/tenants/acme/x/{AbcHash}" },
    };
}
