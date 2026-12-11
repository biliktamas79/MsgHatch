using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Verification;

/// <summary>
/// The recipient directory of one variation of a routing verification: the test profile is the directory result for the
/// test user, and the directory gives the other profiles (section 4.18).
/// </summary>
internal sealed class TestProfileDirectory(IRecipientDirectory directory, UserProfile testProfile) : IRecipientDirectory
{
    public async ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetUsersAsync(IReadOnlyList<UserId> users, CancellationToken ct) =>
        WithTheTestProfile(await directory.GetUsersAsync(users, ct));

    public async ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetCompanyUsersAsync(CompanyId company, CancellationToken ct) =>
        WithTheTestProfile(await directory.GetCompanyUsersAsync(company, ct));

    public ValueTask<FailureOr<IReadOnlyList<CompanyProfile>>> GetCompaniesAsync(IReadOnlyList<CompanyId> companies, CancellationToken ct) =>
        directory.GetCompaniesAsync(companies, ct);

    private FailureOr<IReadOnlyList<UserProfile>> WithTheTestProfile(FailureOr<IReadOnlyList<UserProfile>> users) =>
        users.IsFailure
            ? users.Failure
            : FailureOr<IReadOnlyList<UserProfile>>.ForValue([.. users.Value.Select(user => user.Id == testProfile.Id ? testProfile : user)]);
}
