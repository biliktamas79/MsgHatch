using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>
/// The recipients of a subscription (D89, D351). For <see cref="RecipientKind.ScopeUsers"/>, <see cref="RecipientKind.Company"/>,
/// and <see cref="RecipientKind.Addresses"/>, <see cref="Users"/> is empty. Two values are equal when their kinds are equal and
/// their users are equal in the same order, so that a subscription read back from a store is equal to the stored one.
/// </summary>
/// <param name="Kind">The kind of the recipients.</param>
/// <param name="Users">
/// The named users, 1 to 100 different user ids, for <see cref="RecipientKind.NamedUsers"/>. The value keeps a copy of the list.
/// </param>
/// <exception cref="ArgumentNullException">The list of the users is null.</exception>
public sealed record SubscriptionRecipients(RecipientKind Kind, IReadOnlyList<UserId> Users)
{
    private readonly IReadOnlyList<UserId> _users = CopyOf(Users);

    /// <summary>The scope users of the owner.</summary>
    public static SubscriptionRecipients ScopeUsers { get; } = new(RecipientKind.ScopeUsers, []);

    /// <summary>The company that the event concerns.</summary>
    public static SubscriptionRecipients Company { get; } = new(RecipientKind.Company, []);

    /// <summary>The fixed address lists of the channel settings.</summary>
    public static SubscriptionRecipients Addresses { get; } = new(RecipientKind.Addresses, []);

    /// <summary>Gives named users, in their order.</summary>
    /// <param name="users">The users. The value keeps a copy of the list.</param>
    /// <returns>The recipients.</returns>
    /// <exception cref="ArgumentNullException">The list of the users is null.</exception>
    public static SubscriptionRecipients ForUsers(IReadOnlyList<UserId> users) => new(RecipientKind.NamedUsers, users);

    /// <summary>The named users. A <c>with</c> also keeps a copy of the list (C-12, D385).</summary>
    /// <exception cref="ArgumentNullException">The list of the users is null.</exception>
    public IReadOnlyList<UserId> Users
    {
        get => _users;
        init => _users = CopyOf(value);
    }

    /// <inheritdoc />
    public bool Equals(SubscriptionRecipients? other) =>
        other is not null && Kind == other.Kind && Users.SequenceEqual(other.Users);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        foreach (var user in Users)
        {
            hash.Add(user);
        }

        return hash.ToHashCode();
    }

    private static UserId[] CopyOf(IReadOnlyList<UserId> users)
    {
        ArgumentNullException.ThrowIfNull(users, nameof(Users));
        return [.. users];
    }
}
