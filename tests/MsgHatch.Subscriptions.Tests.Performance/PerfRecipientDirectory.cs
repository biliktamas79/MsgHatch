using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Tests.Performance;

/// <summary>
/// The recipient directory of the benchmarks: Acme with its user 1. Each read gives a result that the directory made one
/// time, so the directory allocates nothing.
/// </summary>
public sealed class PerfRecipientDirectory : IRecipientDirectory
{
    private static readonly ValueTask<FailureOr<IReadOnlyList<UserProfile>>> _users =
        ValueTask.FromResult(FailureOr<IReadOnlyList<UserProfile>>.ForValue(PerfSubscriptions.UsersOf(1)));

    private static readonly ValueTask<FailureOr<IReadOnlyList<CompanyProfile>>> _companies =
        ValueTask.FromResult(FailureOr<IReadOnlyList<CompanyProfile>>.ForValue(PerfSubscriptions.Companies));

    public ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetUsersAsync(IReadOnlyList<UserId> users, CancellationToken ct) => _users;

    public ValueTask<FailureOr<IReadOnlyList<UserProfile>>> GetCompanyUsersAsync(CompanyId company, CancellationToken ct) => _users;

    public ValueTask<FailureOr<IReadOnlyList<CompanyProfile>>> GetCompaniesAsync(IReadOnlyList<CompanyId> companies, CancellationToken ct) => _companies;
}
